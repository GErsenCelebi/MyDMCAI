import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_brand_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('MyDMC.ai Rebrand, Login Tenant Selector & Per-Tenant Logo Isolation', () => {
  const slug = `alpine-${Date.now().toString(36)}`;
  const email = `admin@${slug}.io`;
  const pass = 'BrandPass@2027!';

  test.afterAll(() => {
    runSql(`
SET QUOTED_IDENTIFIER ON;
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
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
    try {
      fs.rmSync(path.join(process.cwd(), '..', '..', 'MyDmc.Api', 'App_Data', 'Tenants', slug), { recursive: true, force: true });
    } catch {}
  });

  test('Login removes UNO text, shows Tenant Instance selector, and isolates per-tenant uploaded logos', async ({ request, page }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'Alpine DMC Tours', planTier: 'Growth', adminEmail: email, adminPassword: pass },
    });

    // Login as Tenant #2 using X-Tenant-Slug and upload its own custom SVG logo
    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Slug': slug },
      data: { email, password: pass },
    })).json();
    const customSvg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"><title>ALPINE_LOGO_${slug}</title><rect width="32" height="32" fill="#0d9488"/></svg>`;
    const uploadRes = await request.post(`${BASE_URL}/api/tenant/organization/logo`, {
      headers: { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Slug': slug },
      multipart: {
        file: { name: 'alpine-logo.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(customSvg, 'utf-8') }
      }
    });
    expect(uploadRes.ok()).toBeTruthy();
    const { logoUrl } = await uploadRes.json();
    expect(logoUrl).toContain(`/api/tenant/logo/${slug}`);

    // Verify logo endpoint serves Tenant #2's unique SVG
    const served = await request.get(`${BASE_URL}/api/tenant/logo/${slug}`);
    expect(served.ok()).toBeTruthy();
    expect(await served.text()).toContain(`ALPINE_LOGO_${slug}`);

    // Visit /login — zero UNO ERP text, Tenant Instance selector lists both tenants
    await page.goto(`${BASE_URL}/login`);
    await expect(page.getByText('Sign In to MyDMC.ai')).toBeVisible();
    await expect(page.locator('body')).not.toContainText('UNO ERP');
    await expect(page.locator('body')).not.toContainText('evren@uno-dmc.cz');
    await expect(page.locator('body')).not.toContainText('DMC & Group Tours');

    const selector = page.getByTestId('tenant-instance-select');
    await expect(selector).toBeVisible();
    await expect(selector).toContainText('Uno DMC Czechia');
    await expect(selector).toContainText('Alpine DMC Tours');

    // Select Tenant #2 and log in cleanly via UI
    await selector.selectOption(slug);
    await expect(page.getByTestId('login-tenant-logo')).toHaveAttribute('src', new RegExp(`/api/tenant/logo/${slug}`));

    await page.locator('input[type="text"]').first().fill(email);
    await page.locator('input[type="password"]').fill(pass);
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    // Sidebar displays MyDMC.ai + Tenant #2's own workspace label and logo
    await expect(page.locator('aside').getByText('MyDMC.ai').first()).toBeVisible();
    await expect(page.locator('aside').getByText('Alpine DMC Tours').first()).toBeVisible();
    await expect(page.getByTestId('sidebar-tenant-logo')).toHaveAttribute('src', new RegExp(`/api/tenant/logo/${slug}`));
  });
});
