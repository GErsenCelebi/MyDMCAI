import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8001';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
const SQL_SERVER = '(localdb)\\MSSQLLocalDB';

function runSql(sql: string) {
  const tmpFile = path.join(os.tmpdir(), `mydmc_e2e_${Date.now()}_${Math.random().toString(36).slice(2)}.sql`);
  fs.writeFileSync(tmpFile, sql, 'utf-8');
  try {
    return execSync(`sqlcmd -S "${SQL_SERVER}" -E -d ${DB_NAME} -b -i "${tmpFile}"`, {
      encoding: 'utf-8',
    });
  } finally {
    try { fs.unlinkSync(tmpFile); } catch {}
  }
}

test.describe('Sprint M1 (#5): Multi-Tenant Auth & 4-Ring Isolation E2E', () => {
  const runSuffix = Date.now().toString(36);
  const t2Slug = `nordic-dmc-${runSuffix}`;
  const t2Host = `${t2Slug}.mydmc.ai`;
  const t2Email = 'ops@nordic-e2e.co.uk';
  const t2Pass = 'NordicE2E@2027!';
  const t2ProjectCode = 'NORD-E2E-ISO-01';

  test.beforeAll(() => {
    runSql(`
IF NOT EXISTS (SELECT 1 FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${t2Slug}')
BEGIN
  INSERT INTO [dbo].[Platform_Tenants]
    ([Slug],[DisplayName],[LegalName],[PlanTier],[Status],[IsPrimaryDefault],[DefaultCurrency],[DefaultTimezone],[DefaultLocale],[LegacyStorageFallbackEnabled],[BrandingJson],[PublishedConfigVersion],[CreatedAtUtc],[UpdatedAtUtc])
  VALUES
    (N'${t2Slug}', N'Nordic & UK DMC', N'Nordic Travel Ltd', N'Growth', N'Active', 0, N'GBP', N'Europe/Stockholm', N'en', 0,
     N'{"appTitle":"Nordic DMC Ops","brandName":"Nordic DMC","subtitle":"Scandinavia & UK Group Operations","logoUrl":"/logo.png","primaryColor":"#059669","accentColor":"#10b981","sidebarBg":"#064e3b","isUnoClassic":false}',
     1, GETUTCDATE(), GETUTCDATE());
END;
DECLARE @T2Id INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${t2Slug}');
IF NOT EXISTS (SELECT 1 FROM [dbo].[Platform_TenantDomains] WHERE [Hostname] = N'${t2Host}')
  INSERT INTO [dbo].[Platform_TenantDomains] ([TenantId],[Hostname],[DomainType],[IsPrimary],[IsVerified],[CreatedAtUtc])
  VALUES (@T2Id, N'${t2Host}', N'Subdomain', 1, 1, GETUTCDATE());
IF NOT EXISTS (SELECT 1 FROM [dbo].[Users] WHERE [TenantId] = @T2Id AND [Email] = N'${t2Email}')
  INSERT INTO [dbo].[Users] ([TenantId],[Email],[Password],[Name],[Role],[IsActive],[CreatedAt])
  VALUES (@T2Id, N'${t2Email}', N'${t2Pass}', N'Nordic Admin', N'Administrator', 1, GETUTCDATE());
IF NOT EXISTS (SELECT 1 FROM [dbo].[Clients] WHERE [TenantId] = @T2Id AND [Name] = N'Nordic E2E Client')
  INSERT INTO [dbo].[Clients] ([TenantId],[Name],[Location],[AvatarUrl],[ContactName],[ContactRole],[Email],[Phone],[DefaultCurrency],[PaymentTermsDays],[DepositPct],[DepositDueDaysBeforeArrival],[BalanceDueDaysBeforeArrival])
  VALUES (@T2Id, N'Nordic E2E Client', N'Stockholm', N'', N'Nordic Contact', N'Ops', N'client@nordic-e2e.co.uk', N'+46-8-000-000', N'GBP', 14, 30, 30, 7);
IF NOT EXISTS (SELECT 1 FROM [dbo].[ProjectStatuses] WHERE [TenantId] = @T2Id AND [Name] = N'Draft')
  INSERT INTO [dbo].[ProjectStatuses] ([TenantId],[Name],[OrderIndex]) VALUES (@T2Id, N'Draft', 1);
`);
  });

  test.afterAll(() => {
    runSql(`
DECLARE @T2Id INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${t2Slug}');
IF @T2Id IS NOT NULL
BEGIN
  DELETE FROM [dbo].[AuditLogs] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Projects] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[ProjectStatuses] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Clients] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Users] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Platform_TenantDomains] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Platform_TenantConfigurations] WHERE [TenantId] = @T2Id;
  DELETE FROM [dbo].[Platform_Tenants] WHERE [Id] = @T2Id;
END;
`);
  });

  test('Bootstrap differentiates Tenant #001 (UNO Classic) vs Tenant #002 (White-Label Nordic DMC)', async ({ request }) => {
    const unoRes = await request.get(`${BASE_URL}/api/tenant/bootstrap`);
    expect(unoRes.ok()).toBeTruthy();
    const uno = await unoRes.json();
    expect(uno.tenantId).toBe(1);
    expect(uno.slug).toBe('uno-dmc');
    expect(uno.isUnoClassic).toBe(true);

    const t2Res = await request.get(`${BASE_URL}/api/tenant/bootstrap`, {
      headers: { 'X-Tenant-Host': t2Host },
    });
    expect(t2Res.ok()).toBeTruthy();
    const t2 = await t2Res.json();
    expect(t2.tenantId).toBeGreaterThan(1);
    expect(t2.slug).toBe(t2Slug);
    expect(t2.isUnoClassic).toBe(false);
    expect(t2.branding.brandName).toBe('Nordic DMC');
    expect(t2.defaultCurrency).toBe('GBP');

    const unknownRes = await request.get(`${BASE_URL}/api/tenant/bootstrap`, {
      headers: { 'X-Tenant-Host': 'ghost-unknown-999.mydmc.ai' },
    });
    expect(unknownRes.status()).toBe(404);
  });

  test('JWT tid anti-spoof guard blocks cross-tenant token with HTTP 403 TenantBoundaryViolation', async ({ request }) => {
    // Login on Tenant #1 (default UNO host)
    const loginT1 = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' },
    });
    expect(loginT1.ok()).toBeTruthy();
    const t1Body = await loginT1.json();
    expect(t1Body.token).toBeTruthy();
    expect(t1Body.user.tenantId).toBe(1);

    // Attempt to reuse Tenant #1 token against Tenant #2 host -> MUST return 403 TenantBoundaryViolation
    const spoofRes = await request.get(`${BASE_URL}/api/projects`, {
      headers: {
        Authorization: `Bearer ${t1Body.token}`,
        'X-Tenant-Host': t2Host,
      },
    });
    expect(spoofRes.status()).toBe(403);
    const spoofJson = await spoofRes.json();
    expect(spoofJson.code).toBe('TenantBoundaryViolation');
  });

  test('Projects created by Tenant #002 are 100% invisible to Tenant #001 (and vice versa)', async ({ request }) => {
    const loginT1 = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' },
    });
    const t1Token = (await loginT1.json()).token;

    const loginT2 = await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Host': t2Host },
      data: { email: t2Email, password: t2Pass },
    });
    expect(loginT2.ok()).toBeTruthy();
    const t2Body = await loginT2.json();
    const t2Token = t2Body.token;
    expect(t2Body.user.tenantSlug).toBe(t2Slug);

    // Tenant #2 creates a client-linked project
    const c2Res = await request.post(`${BASE_URL}/api/clients`, {
      headers: {
        Authorization: `Bearer ${t2Token}`,
        'X-Tenant-Host': t2Host,
      },
      data: {
        name: 'Nordic Canary Agency',
        email: 'agency@nordic-canary.co.uk',
      },
    });
    expect(c2Res.ok()).toBeTruthy();
    const c2Client = await c2Res.json();

    const t2Statuses = await (await request.get(`${BASE_URL}/api/projectstatuses`, {
      headers: { Authorization: `Bearer ${t2Token}`, 'X-Tenant-Host': t2Host },
    })).json();
    expect(t2Statuses.length).toBeGreaterThanOrEqual(1);

    const createRes = await request.post(`${BASE_URL}/api/projects`, {
      headers: {
        Authorization: `Bearer ${t2Token}`,
        'X-Tenant-Host': t2Host,
      },
      data: {
        projectCode: t2ProjectCode,
        clientId: c2Client.id,
        description: 'Nordic Isolation Canary Project',
        baseCurrency: 'GBP',
        startDate: '2027-05-01T00:00:00Z',
        endDate: '2027-05-10T00:00:00Z',
        approxBudget: 25000,
        projectStatusId: t2Statuses[0].id,
      },
    });
    expect(createRes.ok()).toBeTruthy();
    const createdT2Project = await createRes.json();

    // Tenant #1 queries /api/projects -> MUST NOT see Tenant #2 project
    const t1ListRes = await request.get(`${BASE_URL}/api/projects`, {
      headers: { Authorization: `Bearer ${t1Token}` },
    });
    expect(t1ListRes.ok()).toBeTruthy();
    const t1Projects = await t1ListRes.json();
    expect(t1Projects.some((p: any) => p.projectCode === t2ProjectCode)).toBe(false);

    // Tenant #1 queries Tenant #2 project by direct ID -> MUST NOT see it
    const directReadRes = await request.get(`${BASE_URL}/api/projects/${createdT2Project.id}`, {
      headers: { Authorization: `Bearer ${t1Token}` },
    });
    expect(directReadRes.status()).toBe(404);

    // Tenant #2 queries /api/projects -> MUST see only its own project, NOT UNO projects
    const t2ListRes = await request.get(`${BASE_URL}/api/projects`, {
      headers: {
        Authorization: `Bearer ${t2Token}`,
        'X-Tenant-Host': t2Host,
      },
    });
    expect(t2ListRes.ok()).toBeTruthy();
    const t2Projects = await t2ListRes.json();
    expect(t2Projects.length).toBe(1);
    expect(t2Projects[0].projectCode).toBe(t2ProjectCode);
  });
});
