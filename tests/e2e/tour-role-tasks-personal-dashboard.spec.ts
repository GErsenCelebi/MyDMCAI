import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m9_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M9 (#57): Tour Phase Tasks, Auto-Assignment & Personal Role Dashboards', () => {
  const slug = `m9-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'M9Pass@2027!';

  test.afterAll(() => {
    runSql(`
SET QUOTED_IDENTIFIER ON;
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[Tour_TaskInstances] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Tour_PhaseTaskTemplates] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[AuditLogs] WHERE [TenantId] = @TId;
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

  test('TC-M9-01/13/14: Admin seeds & creates task template isolated per tenant', async ({ request }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'M9 Tasks DMC', planTier: 'Growth', adminEmail: email, adminPassword: pass },
    });

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': host }, data: { email, password: pass } })).json();
    const h2 = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    const bad = await request.post(`${BASE_URL}/api/settings/tour-task-templates`, {
      headers: h2,
      data: { tourStatusCode: 'NON_EXISTENT', title: 'Bad', assignedRoleKey: 'BackOffice' }
    });
    expect(bad.status()).toBe(400);

    const created = await request.post(`${BASE_URL}/api/settings/tour-task-templates`, {
      headers: h2,
      data: { tourStatusCode: 'CONFIRMED', title: 'M9 Hotel Allotment Check', assignedRoleKey: 'BackOffice', deadlineRuleType: 'HoursAfterStatusChange', deadlineOffsetValue: 48, isDeadlineEditable: true }
    });
    expect(created.ok()).toBeTruthy();

    const uno = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' } })).json();
    const unoTpls = await (await request.get(`${BASE_URL}/api/settings/tour-task-templates`, { headers: { Authorization: `Bearer ${uno.token}` } })).json();
    expect(unoTpls.some((t: any) => t.title === 'M9 Hotel Allotment Check')).toBeFalsy();
  });

  test('TC-M9-15/16: Tour Tasks Studio & My Dashboard render cleanly including mobile viewport', async ({ page }) => {
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/settings/tour-tasks`);
    await expect(page.getByText('Tour Phase Task Template Studio')).toBeVisible();

    await page.goto(`${BASE_URL}/my-dashboard`);
    await expect(page.getByText('My Role Dashboard')).toBeVisible();

    // Mobile Guide viewport (390x844) no horizontal overflow
    await page.setViewportSize({ width: 390, height: 844 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 1);
    expect(overflow).toBeFalsy();
  });
});
