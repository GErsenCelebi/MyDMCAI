import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m7a_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M7 (#25): Multi-Tenant AI Workspace, BYOK Vault & Private KB Isolation', () => {
  const slug = `m7a-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'M7Pass@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[Ai_TenantAiUsageLedger] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantAiQuotaBudgets] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantAiConfigurations] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantSkillOverlays] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_VectorIndex] WHERE [TenantId] = @TId AND [VisibilityScope] = 'TenantPrivate';
  DELETE FROM [dbo].[Platform_TenantRolePermissions] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantStrategyBindings] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantConfigurations] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantDomains] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_AuditLogs] WHERE [TargetTenantId] = @TId;
  DELETE FROM [dbo].[ProjectStatuses] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[TourStatuses] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[ServiceCategories] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Users] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_Tenants] WHERE [Id] = @TId;
END;`);
  });

  test('Private SOP vector isolation & AI Workspace UI work cleanly', async ({ request, page }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'M7 AI DMC', planTier: 'Growth', adminEmail: email, adminPassword: pass },
    });

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': host }, data: { email, password: pass } })).json();
    const h2 = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    const docRes = await request.post(`${BASE_URL}/api/ai/kb/tenant-documents`, {
      headers: h2,
      data: { namespace: 'SOP', sourceKey: 'nordic-vip', title: 'Nordic Secret SOP', content: 'SECRET_TOKEN_NORDIC_8842' }
    });
    expect(docRes.ok()).toBeTruthy();
    expect((await docRes.json()).vectorBytes).toBe(1536);

    // Tenant #1 must NOT see Tenant #2 private SOP
    const uno = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' } })).json();
    const unoHits = await (await request.post(`${BASE_URL}/api/ai/kb/search`, {
      headers: { Authorization: `Bearer ${uno.token}` },
      data: { query: 'SECRET_TOKEN_NORDIC_8842', topK: 5 }
    })).json();
    expect(unoHits.some((h: any) => h.contentSnippet?.includes('SECRET_TOKEN_NORDIC_8842'))).toBeFalsy();

    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });
    await page.goto(`${BASE_URL}/settings/ai-workspace`);
    await expect(page.getByText('Tenant AI Workspace & FinOps Vault')).toBeVisible();
  });
});
