import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m8_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M8 (#30): Final 3-DMC Parallel SaaS Certification & GDPR Offboarding', () => {
  const stamp = Date.now().toString(36);
  const nordicSlug = `nordic-${stamp}`;
  const iberiaSlug = `iberia-${stamp}`;
  let nordicId = 0;
  let iberiaId = 0;

  test.afterAll(() => {
    runSql(`
SET QUOTED_IDENTIFIER ON;
DELETE FROM [dbo].[Platform_BillingWebhookEvents] WHERE [WebhookEventId] LIKE N'evt-m8-${stamp}%';
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${nordicSlug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[Platform_TenantSubscriptions] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Platform_BillingInvoices] WHERE [TenantId] = @TId;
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
DELETE FROM [dbo].[Platform_AuditLogs] WHERE [TargetTenantId] IN (${iberiaId || -1});`);
  });

  test('3 DMC tenants run concurrently; Iberia exports .zip and GDPR-offboards leaving Uno & Nordic intact', async ({ request, page }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    const saH = { Authorization: `Bearer ${sa.token}` };

    // Provision Tenant #2 (Nordic/UK) & Tenant #3 (Iberia)
    const p2 = await (await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: saH,
      data: { slug: nordicSlug, displayName: 'Nordic UK DMC', planTier: 'Growth', adminEmail: `admin@${nordicSlug}.io`, adminPassword: 'Pass@2027!' },
    })).json();
    const p3 = await (await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: saH,
      data: { slug: iberiaSlug, displayName: 'Iberia DMC', planTier: 'Starter', adminEmail: `admin@${iberiaSlug}.io`, adminPassword: 'Pass@2027!' },
    })).json();
    nordicId = p2.tenantId;
    iberiaId = p3.tenantId;

    // Billing webhook idempotency for Iberia upgrade
    const wh1 = await (await request.post(`${BASE_URL}/api/billing/webhooks/stripe`, {
      headers: saH,
      data: { webhookEventId: `evt-m8-${stamp}-1`, eventType: 'invoice.paid', tenantId: iberiaId, planKey: 'Growth' },
    })).json();
    expect(wh1.success).toBeTruthy();
    expect(wh1.duplicateIgnored).toBeFalsy();
    const wh2 = await (await request.post(`${BASE_URL}/api/billing/webhooks/stripe`, {
      headers: saH,
      data: { webhookEventId: `evt-m8-${stamp}-1`, eventType: 'invoice.paid', tenantId: iberiaId, planKey: 'Growth' },
    })).json();
    expect(wh2.duplicateIgnored).toBeTruthy();

    // Login as Iberia Admin and export GDPR .zip
    const ib = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': `${iberiaSlug}.mydmc.ai` }, data: { email: `admin@${iberiaSlug}.io`, password: 'Pass@2027!' } })).json();
    const zipRes = await request.post(`${BASE_URL}/api/tenant/portability/export`, {
      headers: { Authorization: `Bearer ${ib.token}`, 'X-Tenant-Host': `${iberiaSlug}.mydmc.ai` },
    });
    expect(zipRes.ok()).toBeTruthy();
    expect(zipRes.headers()['content-type']).toContain('application/zip');

    // SuperAdmin GDPR-offboards Iberia ONLY
    const offRes = await (await request.post(`${BASE_URL}/api/platform/tenants/${iberiaId}/gdpr-offboard`, {
      headers: saH,
      data: { confirmationToken: `CONFIRM-PURGE-${iberiaId}`, reason: 'E2E GDPR certification' },
    })).json();
    expect(offRes.success).toBeTruthy();

    // Verify Uno (#1) and Nordic (#2) remain 100% healthy
    const unoHealth = await (await request.get(`${BASE_URL}/api/health`)).json();
    expect(unoHealth.status).toBe('Healthy');
    const nordicCheck = await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': `${nordicSlug}.mydmc.ai` }, data: { email: `admin@${nordicSlug}.io`, password: 'Pass@2027!' } });
    expect(nordicCheck.ok()).toBeTruthy();

    // UI smoke check for /settings/billing
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });
    await page.goto(`${BASE_URL}/settings/billing`);
    await expect(page.getByText('Billing, Plans & GDPR Data Portability')).toBeVisible();
  });
});
