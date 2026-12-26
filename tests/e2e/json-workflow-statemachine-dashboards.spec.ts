import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m5_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M5 (#45): JSON State Machine, Transition Guards & Dynamic Dashboards', () => {
  const slug = `m5-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'M5Pass@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[DomainEventOutboxMessages] WHERE [TenantId] = @TId;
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

  test('Dynamic workflow status customization updates Tenant #2 funnel without affecting Tenant #1', async ({ request }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'M5 Workflow DMC', planTier: 'Growth', adminEmail: email, adminPassword: pass },
    });

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': host }, data: { email, password: pass } })).json();
    const h2 = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    const patch = {
      tourStatuses: [
        { id: 1, code: 'LEAD_IN', label: 'Lead Received', orderIndex: 1, semanticStage: 'PRE_SALES', color: '#0ea5e9', editable: true, locksFinancials: false, includeInArAp: false, includeInCalendar: true },
        { id: 2, code: 'LOCKED_GO', label: 'Locked Departure', orderIndex: 2, semanticStage: 'COMMITTED', color: '#10b981', editable: true, locksFinancials: false, includeInArAp: true, includeInCalendar: true },
      ]
    };
    const draft = await (await request.post(`${BASE_URL}/api/tenant/configurations/Workflow/draft`, {
      headers: h2,
      data: { patchJson: JSON.stringify(patch) },
    })).json();
    await request.post(`${BASE_URL}/api/tenant/configurations/Workflow/publish/${draft.version}`, { headers: h2 });

    const dyn2 = await (await request.get(`${BASE_URL}/api/dashboard/dynamic`, { headers: h2 })).json();
    const labels2 = dyn2.statusFunnel.tours.map((x: any) => x.label);
    expect(labels2).toContain('Lead Received');
    expect(labels2).toContain('Locked Departure');

    const uno = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' } })).json();
    const dyn1 = await (await request.get(`${BASE_URL}/api/dashboard/dynamic`, { headers: { Authorization: `Bearer ${uno.token}` } })).json();
    const labels1 = dyn1.statusFunnel.tours.map((x: any) => x.label);
    expect(labels1).toContain('Confirmed');
    expect(labels1).not.toContain('Lead Received');
  });

  test('Workflow & Dynamic Dashboard Studio UI pages render cleanly', async ({ page }) => {
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/settings/workflows`);
    await expect(page.getByText('Workflow & Status Transition Studio')).toBeVisible();

    await page.goto(`${BASE_URL}/settings/dashboards`);
    await expect(page.getByText('Dynamic Dashboard Layout Composer')).toBeVisible();
    await expect(page.getByText('Live Tour Status Funnel')).toBeVisible();
  });
});
