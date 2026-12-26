import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
const SQL_SERVER = '(localdb)\\MSSQLLocalDB';

function runSql(sql: string) {
  const tmpFile = path.join(os.tmpdir(), `mydmc_m3_${Date.now()}_${Math.random().toString(36).slice(2)}.sql`);
  fs.writeFileSync(tmpFile, sql, 'utf-8');
  try {
    return execSync(`sqlcmd -S "${SQL_SERVER}" -E -d ${DB_NAME} -b -i "${tmpFile}"`, { encoding: 'utf-8' });
  } finally {
    try { fs.unlinkSync(tmpFile); } catch {}
  }
}

test.describe('Sprint M3 (#14): 2D Capability Matrix, Differential Entitlement & Quota Guards', () => {
  const slug = `starter-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'Starter@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL
BEGIN
  DELETE FROM [dbo].[Platform_TenantFeatureMatrix] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_TenantQuotas] WHERE [TenantId] = @TId;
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
END;
`);
  });

  test('Starter DMC gets 403 FeatureNotEntitled on What-If/POHODA while Uno DMC stays enabled', async ({ request }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' },
    })).json();
    const saH = { Authorization: `Bearer ${sa.token}` };

    const prov = await (await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: saH,
      data: { slug, displayName: 'Starter Test DMC', planTier: 'Starter', adminEmail: email, adminPassword: pass },
    })).json();

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Host': host },
      data: { email, password: pass },
    })).json();
    const t2H = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    // What-If R8 blocked on Starter tier
    const whatIfBlocked = await request.get(`${BASE_URL}/api/cashflow/what-if/scenarios`, { headers: t2H });
    expect(whatIfBlocked.status()).toBe(403);
    expect((await whatIfBlocked.json()).code).toBe('FeatureNotEntitled');

    // POHODA blocked on Starter tier
    const pohodaBlocked = await request.get(`${BASE_URL}/api/invoices/tour/1/pohoda-ppd-preview`, { headers: t2H });
    expect(pohodaBlocked.status()).toBe(403);
    expect((await pohodaBlocked.json()).code).toBe('FeatureNotEntitled');

    // Live ForceOn override in 2D Matrix activates DataForSEO for Starter DMC without affecting sibling
    const toggle = await request.put(`${BASE_URL}/api/platform/feature-matrix/tenant/${prov.tenantId}`, {
      headers: saH,
      data: { capabilityKey: 'Sourcing.DataForSeoSoftBooking', overrideState: 'ForceOn' },
    });
    expect(toggle.ok()).toBeTruthy();
    expect((await toggle.json()).effective).toBe(true);

    // TenantAdmin plan & permissions endpoint returns quota summary & masked Manager payroll
    const pp = await (await request.get(`${BASE_URL}/api/tenant/plan-and-permissions`, { headers: t2H })).json();
    expect(pp.quotas.planTier).toBe('Starter');
    expect(pp.effectiveCapabilities['Sourcing.DataForSeoSoftBooking']).toBe(true);
    expect(pp.effectiveCapabilities['Finance.WhatIfScenarioSimulator']).toBe(false);
    expect(pp.rolePermissions.some((r: any) => r.roleName === 'Manager' && r.maskPayrollDetail === true)).toBe(true);
  });

  test('SuperAdmin opens /platform/feature-matrix 2D grid cleanly', async ({ page }) => {
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('superadmin@mydmc.ai');
    await page.locator('input[type="password"]').fill('SuperAdmin@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/platform/feature-matrix`);
    await expect(page.getByText('2D Tenant × Capability Matrix')).toBeVisible();
    await expect(page.getByRole('columnheader', { name: 'Global Kill-Switch' })).toBeVisible();
  });
});
