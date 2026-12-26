import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m4_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M4 (#40): JSON Service Maps, Itinerary Rules & Dynamic Metadata', () => {
  const slug = `m4-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'M4Pass@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[TenantCatalogItems] WHERE [TenantId] = @TId;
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

  test('Tenant #2 custom ServiceMap & Metadata field isolate cleanly from Tenant #1', async ({ request }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'M4 Coach DMC', planTier: 'Growth', adminEmail: email, adminPassword: pass },
    });

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': host }, data: { email, password: pass } })).json();
    const h2 = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    const draft = await (await request.post(`${BASE_URL}/api/tenant/configurations/Metadata/draft`, {
      headers: h2,
      data: { patchJson: JSON.stringify({ customFields: { Hotel: [{ key: 'CoachParkingBay', label: 'Coach Bay', dataType: 'string', required: true }] } }) },
    })).json();
    await request.post(`${BASE_URL}/api/tenant/configurations/Metadata/publish/${draft.version}`, { headers: h2 });

    const invalid = await request.post(`${BASE_URL}/api/metadata/validate/Hotel`, { headers: h2, data: { customFieldsJson: '{}' } });
    expect(invalid.status()).toBe(400);

    const valid = await request.post(`${BASE_URL}/api/metadata/validate/Hotel`, { headers: h2, data: { customFieldsJson: '{"CoachParkingBay":"B12"}' } });
    expect(valid.ok()).toBeTruthy();

    const cat = await request.post(`${BASE_URL}/api/metadata/catalogs`, { headers: h2, data: { catalogKey: 'DietaryTier', itemCode: 'VEGAN', label: 'Vegan Menu' } });
    expect(cat.ok()).toBeTruthy();

    // Tenant #1 must not see Tenant #2's catalog or validation rule
    const uno = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' } })).json();
    const unoH = { Authorization: `Bearer ${uno.token}` };
    expect((await request.post(`${BASE_URL}/api/metadata/validate/Hotel`, { headers: unoH, data: { customFieldsJson: '{}' } })).ok()).toBeTruthy();
    const unoCats = await (await request.get(`${BASE_URL}/api/metadata/catalogs/DietaryTier`, { headers: unoH })).json();
    expect(unoCats.length).toBe(0);
  });

  test('Service Maps & Metadata Studio UI pages render cleanly', async ({ page }) => {
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/settings/service-maps`);
    await expect(page.getByText('Service Map & Itinerary Rules Studio')).toBeVisible();

    await page.goto(`${BASE_URL}/settings/metadata`);
    await expect(page.getByText('Dynamic Metadata & Custom Fields Builder')).toBeVisible();
  });
});
