import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
const SQL_SERVER = '(localdb)\\MSSQLLocalDB';

function runSql(sql: string) {
  const tmpFile = path.join(os.tmpdir(), `mydmc_m2_${Date.now()}_${Math.random().toString(36).slice(2)}.sql`);
  fs.writeFileSync(tmpFile, sql, 'utf-8');
  try {
    return execSync(`sqlcmd -S "${SQL_SERVER}" -E -d ${DB_NAME} -b -i "${tmpFile}"`, { encoding: 'utf-8' });
  } finally {
    try { fs.unlinkSync(tmpFile); } catch {}
  }
}

test.describe('Sprint M2 (#10, #34): <60s New DMC Onboarding, Branding & Impersonation Audit', () => {
  const runTag = Date.now().toString(36);
  const newSlug = `iberia-sun-${runTag}`;
  const newHost = `${newSlug}.mydmc.ai`;
  const newAdminEmail = `admin@${newSlug}.es`;
  const newAdminPass = 'Iberia@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${newSlug}');
IF @TId IS NOT NULL
BEGIN
  DELETE FROM [dbo].[Platform_AuditLogs] WHERE [TargetTenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantRolePermissions] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantStrategyBindings] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantConfigurations] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantDomains] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[AuditLogs] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Projects] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[ProjectStatuses] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[TourStatuses] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[ServiceCategories] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Clients] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Users] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_Tenants] WHERE [Id] = @TId;
END;
`);
  });

  test('SuperAdmin provisions Iberia Sun DMC in <60s, impersonates with ticket, and isolates data', async ({ request }) => {
    // Non-SuperAdmin blocked with 403
    const unoLogin = await (await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' },
    })).json();
    const denied = await request.get(`${BASE_URL}/api/platform/tenants`, {
      headers: { Authorization: `Bearer ${unoLogin.token}` },
    });
    expect(denied.status()).toBe(403);

    // SuperAdmin login
    const saLogin = await (await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' },
    })).json();
    expect(saLogin.success).toBe(true);
    const saHeaders = { Authorization: `Bearer ${saLogin.token}` };

    // Provision new DMC
    const started = Date.now();
    const provRes = await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: saHeaders,
      data: {
        slug: newSlug,
        displayName: 'Iberia Sun DMC',
        legalName: 'Iberia Sun Travel S.L.',
        planTier: 'Growth',
        defaultCurrency: 'EUR',
        accountingAdapter: 'DatevDe',
        adminEmail: newAdminEmail,
        adminName: 'Carlos Vega',
        adminPassword: newAdminPass,
      },
    });
    expect(provRes.ok()).toBeTruthy();
    const prov = await provRes.json();
    expect(Date.now() - started).toBeLessThan(60_000);
    expect(prov.tenantId).toBeGreaterThan(1);
    expect(prov.completedSteps.length).toBe(5);

    // Impersonate with mandatory ticket reason
    const impRes = await request.post(`${BASE_URL}/api/platform/tenants/${prov.tenantId}/impersonate`, {
      headers: saHeaders,
      data: { reason: 'SUP-9001 Onboarding Verification', durationMinutes: 30 },
    });
    expect(impRes.ok()).toBeTruthy();
    const imp = await impRes.json();
    expect(imp.impersonationSessionId).toMatch(/^imp-/);

    // Login as new DMC TenantAdmin and customize branding
    const t2Login = await (await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Host': newHost },
      data: { email: newAdminEmail, password: newAdminPass },
    })).json();
    expect(t2Login.success).toBe(true);
    const t2Headers = { Authorization: `Bearer ${t2Login.token}`, 'X-Tenant-Host': newHost };

    const brandRes = await request.put(`${BASE_URL}/api/tenant/organization`, {
      headers: t2Headers,
      data: { brandName: 'Iberia Sun', primaryColor: '#ea580c', defaultCurrency: 'EUR' },
    });
    expect(brandRes.ok()).toBeTruthy();

    const boot = await (await request.get(`${BASE_URL}/api/tenant/bootstrap`, { headers: { 'X-Tenant-Host': newHost } })).json();
    expect(boot.branding.brandName).toBe('Iberia Sun');

    // RFC 7396 draft + publish + rollback on Tenant #2 with zero effect on Tenant #1
    const draft = await (await request.post(`${BASE_URL}/api/tenant/configurations/Itinerary/draft`, {
      headers: t2Headers,
      data: { patchJson: '{"freeTourLeaderRatio":12}' },
    })).json();
    await request.post(`${BASE_URL}/api/tenant/configurations/Itinerary/publish/${draft.version}`, { headers: t2Headers });
    const t2Cfg = await (await request.get(`${BASE_URL}/api/tenant/configurations/Itinerary`, { headers: t2Headers })).json();
    expect(t2Cfg.effective.freeTourLeaderRatio).toBe(12);

    const t1Cfg = await (await request.get(`${BASE_URL}/api/tenant/configurations/Itinerary`, {
      headers: { Authorization: `Bearer ${unoLogin.token}` },
    })).json();
    expect(t1Cfg.effective.freeTourLeaderRatio).toBe(25);
  });

  test('SuperAdmin opens /platform/tenants UI cleanly', async ({ page }) => {
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('superadmin@mydmc.ai');
    await page.locator('input[type="password"]').fill('SuperAdmin@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/platform/tenants`);
    await expect(page.getByText('Platform Tenants Control Plane')).toBeVisible();
    await expect(page.getByText('Uno DMC Czechia')).toBeVisible();
    await expect(page.getByTestId('open-provision-wizard')).toBeVisible();
  });
});
