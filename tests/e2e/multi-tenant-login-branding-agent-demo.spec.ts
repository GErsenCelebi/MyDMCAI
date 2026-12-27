import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';

function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m10_${Date.now()}_${Math.random().toString(36).slice(2)}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try {
    return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' });
  } finally {
    try { fs.unlinkSync(f); } catch {}
  }
}

test.describe('Sprint M10 (#58-#67): White-Label Onboarding, Unique Login URLs, Dynamic Smart Agent, Logo-Only Header & Demo Tenant', () => {
  const abcSlug = 'abc-m10-e2e';
  const abcAdminEmail = 'admin@abc-m10.example';
  const abcAdminPass = 'AbcM10Pass@2027!';
  const abcSvg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 120 36"><title>ABC_LOGO_E2E</title><rect width="36" height="36" rx="8" fill="#0d9488"/><text x="44" y="24" font-family="sans-serif" font-size="16" font-weight="800" fill="#0d9488">ABC</text></svg>`;

  test.afterAll(() => {
    runSql(`
SET QUOTED_IDENTIFIER ON;
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${abcSlug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[Ai_VectorIndex] WHERE [TenantId] = @TId;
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
      fs.rmSync(path.join(process.cwd(), '..', '..', 'MyDmc.Api', 'App_Data', 'Tenants', abcSlug), { recursive: true, force: true });
    } catch {}
  });

  test('TC-MT-01..08 & TC-MT-12: Platform onboarding, white-label /{slug}/login, 404, tenant lock, logo-only top-right header, dynamic smart agent & mobile', async ({ page, request }) => {
    // TC-MT-01: SuperAdmin logs in at /platform/login and provisions ABC Travel DMC with logo
    await page.goto(`${BASE_URL}/platform/login`);
    await expect(page.getByTestId('platform-login-page')).toBeVisible();
    await page.locator('input[type="text"]').first().fill('superadmin@mydmc.ai');
    await page.locator('input[type="password"]').fill('SuperAdmin@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/platform/tenants**', { timeout: 20_000 });

    await page.getByTestId('open-provision-wizard').click();
    await page.getByTestId('wizard-display-name').fill('ABC Travel DMC');
    await page.getByTestId('wizard-slug').fill(abcSlug);
    await expect(page.getByTestId('wizard-smart-agent')).toHaveValue('ABC Smart Agent');

    const tmpLogo = path.join(os.tmpdir(), `${abcSlug}.svg`);
    fs.writeFileSync(tmpLogo, abcSvg, 'utf-8');
    await page.getByTestId('wizard-logo-input').setInputFiles(tmpLogo);

    await page.getByRole('button', { name: 'Next Step' }).click();
    await page.getByRole('button', { name: 'Next Step' }).click();
    await page.getByRole('button', { name: 'Next Step' }).click();

    await page.getByTestId('wizard-admin-email').fill(abcAdminEmail);
    await page.getByTestId('wizard-admin-password').fill(abcAdminPass);
    await page.getByTestId('wizard-submit-btn').click();

    await expect(page.getByTestId('provisioned-login-url')).toContainText(`/${abcSlug}/login`);
    try { fs.unlinkSync(tmpLogo); } catch {}

    // Log out of platform session
    await page.evaluate(() => {
      localStorage.clear();
      sessionStorage.clear();
      document.cookie = 'mydmc_session=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT';
      document.cookie = 'mydmc_token=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT';
    });

    // TC-MT-03: Unknown slug -> clean 404 card
    await page.goto(`${BASE_URL}/nonexistent-org-xyz/login`);
    await expect(page.getByTestId('org-not-found-card')).toBeVisible();
    await expect(page.locator('body')).toContainText('404');

    // TC-MT-02: /{abcSlug}/login shows ONLY ABC branding, NO dropdown, ZERO MyDMC.ai / UNO text
    await page.goto(`${BASE_URL}/${abcSlug}/login`);
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await expect(page.getByTestId('tenant-instance-select')).toHaveCount(0);
    await expect(page.getByTestId('login-tenant-logo')).toHaveAttribute('src', new RegExp(`/api/tenant/logo/${abcSlug}`));
    await expect(page.locator('body')).not.toContainText(/MyDMC\.ai/i);
    await expect(page.locator('body')).not.toContainText(/UNO ERP/i);

    // TC-MT-04: Cross-tenant rejection (UNO user on ABC login URL)
    const crossRes = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907', tenantSlug: abcSlug }
    });
    expect(crossRes.status()).toBe(401);

    // Valid ABC login via UI
    await page.locator('input[type="text"]').first().fill(abcAdminEmail);
    await page.locator('input[type="password"]').fill(abcAdminPass);
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    // TC-MT-05: Logo-Only Top-Right Header, zero MyDMC.ai text in topbar/sidebar
    const topbar = page.getByTestId('workspace-topbar');
    await expect(topbar).toBeVisible();
    await expect(page.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', new RegExp(`/api/tenant/logo/${abcSlug}`));
    await expect(topbar).not.toContainText(/MyDMC\.ai/i);
    await expect(topbar).not.toContainText('ABC Travel DMC');
    await expect(page.locator('aside')).not.toContainText(/MyDMC\.ai/i);

    // TC-MT-07: Dynamic Smart Agent trigger & drawer
    const agentTrigger = page.getByTestId('smart-agent-trigger');
    await expect(agentTrigger).toBeVisible();
    await expect(agentTrigger).toContainText('ABC Smart Agent');
    await expect(agentTrigger).not.toContainText(/Uno/i);
    await agentTrigger.click();
    await expect(page.getByTestId('smart-agent-title')).toContainText('ABC Smart Agent');
    await expect(page.getByTestId('smart-agent-logo')).toHaveAttribute('src', new RegExp(`/api/tenant/logo/${abcSlug}`));
    await page.getByTitle('Close chat').click();

    // TC-MT-08: Rename Smart Agent & remove logo in /settings/organization
    await page.goto(`${BASE_URL}/settings/organization`);
    await page.getByTestId('smart-agent-name-input').fill('ABC Concierge AI');
    await page.getByTestId('org-save-btn').click();
    await expect(page.getByTestId('smart-agent-trigger')).toContainText('ABC Concierge AI');

    await page.getByTestId('remove-logo-btn').click();
    await expect(page.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/dmsagent-ai-icon-badge\.png/);

    // TC-MT-12: Mobile viewport 390x844 clean (no horizontal overflow)
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${BASE_URL}/dashboard`);
    await page.waitForLoadState('networkidle');
    await expect(page.getByTestId('topbar-tenant-logo')).toBeVisible();
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow).toBeLessThanOrEqual(2);
  });

  test('TC-MT-06: UNO DMC also uses Logo-Only Top-Right Header with zero MyDMC.ai text', async ({ page }) => {
    await page.goto(`${BASE_URL}/uno-dmc/login`);
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await expect(page.locator('body')).not.toContainText(/MyDMC\.ai/i);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    const topbar = page.getByTestId('workspace-topbar');
    await expect(topbar).toBeVisible();
    await expect(page.getByTestId('topbar-tenant-logo')).toBeVisible();
    await expect(topbar).not.toContainText(/MyDMC\.ai/i);
    await expect(page.locator('aside')).not.toContainText(/MyDMC\.ai/i);
  });

  test('TC-MT-09..10: Canonical demo-dmc workspace has 4 projects, 22 tours, Demo Smart Agent & isolated data', async ({ page, request }) => {
    await page.goto(`${BASE_URL}/demo-dmc/login`);
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await expect(page.getByTestId('login-tenant-logo')).toHaveAttribute('src', /\/api\/tenant\/logo\/demo-dmc/);
    await expect(page.locator('body')).not.toContainText(/MyDMC\.ai/i);
    await expect(page.locator('body')).not.toContainText(/UNO/i);

    await page.locator('input[type="text"]').first().fill('admin@demo-dmc.com');
    await page.locator('input[type="password"]').fill('Demo@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await expect(page.getByTestId('smart-agent-trigger')).toContainText('Demo Smart Agent');
    await expect(page.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/api\/tenant\/logo\/demo-dmc/);

    const loginJson = await (await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'admin@demo-dmc.com', password: 'Demo@MyDmc2027!', tenantSlug: 'demo-dmc' }
    })).json();
    const headers = { Authorization: `Bearer ${loginJson.token}`, 'X-Tenant-Slug': 'demo-dmc' };
    const projects = await (await request.get(`${BASE_URL}/api/projects`, { headers })).json();
    const tours = await (await request.get(`${BASE_URL}/api/tours`, { headers })).json();
    const kbDocs = await (await request.get(`${BASE_URL}/api/ai/kb/tenant-documents`, { headers })).json();

    expect(projects.length).toBe(4);
    expect(tours.length).toBe(22);
    expect(kbDocs.length).toBeGreaterThanOrEqual(8);
  });

  test('TC-MT-13: Login error persistence, tenant title, password toggle, cross-tenant switch & SuperAdmin platform login after visiting /demo-dmc/login', async ({ page, request }) => {
    // 1. Open /demo-dmc/login and assert title matches Demo DMC (not Uno DMC)
    await page.goto(`${BASE_URL}/demo-dmc/login`, { waitUntil: 'networkidle' });
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await expect(page).toHaveTitle(/Demo DMC/i);
    await expect(page).not.toHaveTitle(/Uno DMC/i);

    // 2. Submit wrong password -> error banner persists, email input preserved, URL stays on /demo-dmc/login
    const emailInput = page.locator('input[type="text"]').first();
    const passInput = page.locator('input[type="password"], input[type="text"]').nth(1);
    await emailInput.fill('admin@demo-dmc.com');
    await passInput.fill('WrongPassword!');
    await page.locator('button[type="submit"]').click();
    await expect(page.getByTestId('login-error-banner')).toBeVisible({ timeout: 10_000 });
    await expect(page.getByTestId('login-error-banner')).toContainText(/Invalid credentials/i);
    await expect(emailInput).toHaveValue('admin@demo-dmc.com');
    expect(page.url()).toContain('/demo-dmc/login');

    // 3. Toggle password visibility button
    await expect(passInput).toHaveAttribute('type', 'password');
    await page.getByTestId('toggle-password-visibility').click();
    await expect(passInput).toHaveAttribute('type', 'text');
    await page.getByTestId('toggle-password-visibility').click();
    await expect(passInput).toHaveAttribute('type', 'password');

    // 4. Navigate to /platform/login right after /demo-dmc/login (mydmc_selected_tenant_slug was 'demo-dmc')
    //    and confirm SuperAdmin is NOT kicked out with ?tenantMismatch=1 and official DMSAgent.AI logos load
    const favRes = await request.get(`${BASE_URL}/favicon.ico`);
    expect(favRes.status()).toBe(200);
    await page.goto(`${BASE_URL}/platform/login`, { waitUntil: 'networkidle' });
    await expect(page.getByTestId('platform-login-page')).toBeVisible();
    const loginLogo = page.getByTestId('platform-login-logo');
    await expect(loginLogo).toHaveAttribute('src', /\/dmsagent-ai-horizontal-dark\.png/);
    expect(await loginLogo.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
    await page.locator('input[type="text"]').first().fill('superadmin@mydmc.ai');
    await page.locator('input[type="password"]').fill('SuperAdmin@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/platform/tenants**', { timeout: 20_000 });
    await page.waitForTimeout(2000);
    expect(page.url()).toContain('/platform/tenants');
    expect(page.url()).not.toContain('tenantMismatch');
    const platformTopLogo = page.getByTestId('topbar-tenant-logo');
    await expect(platformTopLogo).toHaveAttribute('src', /\/dmsagent-ai-horizontal-(dark|light)\.png/);
    expect(await platformTopLogo.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
    const platformAgentTrigger = page.getByTestId('smart-agent-trigger');
    await expect(platformAgentTrigger).toContainText('DMSAgent.AI Smart Agent');
    await expect(platformAgentTrigger).not.toContainText(/Uno/i);
    await expect(page.locator('body')).toContainText('Demo DMC');

    // Verify scrollable sidebar with visible split between User Menu and Admin & SuperAdmin sections
    await page.setViewportSize({ width: 1280, height: 720 });
    const sidebarNav = page.getByTestId('sidebar-scroll-nav');
    await expect(sidebarNav).toBeVisible();
    const overflowY = await sidebarNav.evaluate((el) => getComputedStyle(el).overflowY);
    expect(['auto', 'scroll']).toContain(overflowY);
    await expect(sidebarNav.getByTestId('sidebar-section-user')).toContainText('User Menu');
    await expect(sidebarNav.getByTestId('sidebar-section-admin')).toContainText('Admin & SuperAdmin');
    await expect(sidebarNav.getByRole('link', { name: 'Platform Tenants' })).toBeVisible();
    const userAccountsLink = sidebarNav.getByRole('link', { name: 'User Accounts' });
    await userAccountsLink.scrollIntoViewIfNeeded();
    await expect(userAccountsLink).toBeVisible();

    // 4b. Verify Platform Organization settings show DMSAgent.AI Platform data (NOT Uno DMC)
    await page.goto(`${BASE_URL}/settings/organization`, { waitUntil: 'networkidle' });
    await expect(page.getByTestId('org-login-url')).toContainText('/platform/login');
    await expect(page.getByTestId('org-login-url')).not.toContainText('uno-dmc');
    await expect(page.getByTestId('smart-agent-name-input')).toHaveValue('DMSAgent.AI Smart Agent');
    await expect(page.locator('main')).toContainText('DMSAgent.AI Platform');
    await expect(page.locator('main')).not.toContainText(/Uno DMC|uno-dmc/i);

    // 5. While signed in as SuperAdmin, navigate directly to /demo-dmc/login (must NOT hijack back to /platform/tenants)
    //    and log in with mixed-case / whitespace email
    await page.goto(`${BASE_URL}/demo-dmc/login`, { waitUntil: 'networkidle' });
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await page.locator('input[type="text"]').first().fill(' ADMIN@DEMO-DMC.COM ');
    await page.locator('input[type="password"]').fill('Demo@MyDmc2027!');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });
    await expect(page.getByTestId('smart-agent-trigger')).toContainText('Demo Smart Agent');
    await expect(page.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/api\/tenant\/logo\/demo-dmc/);
  });

  test('TC-MT-14: Concurrent multi-tab sessions across Demo DMC, UNO DMC & Platform SuperAdmin remain 100% isolated across reloads and logout', async ({ context }) => {
    const tabDemo = await context.newPage();
    const tabUno = await context.newPage();
    const tabPlatform = await context.newPage();

    // 1. Log in to Demo DMC in Tab 1
    await tabDemo.goto(`${BASE_URL}/demo-dmc/login`, { waitUntil: 'networkidle' });
    await tabDemo.locator('input[type="text"]').first().fill('admin@demo-dmc.com');
    await tabDemo.locator('input[type="password"]').fill('Demo@MyDmc2027!');
    await tabDemo.locator('button[type="submit"]').click();
    await tabDemo.waitForURL('**/dashboard**', { timeout: 20_000 });
    await expect(tabDemo.getByTestId('smart-agent-trigger')).toContainText('Demo Smart Agent');
    await expect(tabDemo.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/api\/tenant\/logo\/demo-dmc/);

    // 2. Log in to UNO DMC in Tab 2 (same browser context!)
    await tabUno.goto(`${BASE_URL}/uno-dmc/login`, { waitUntil: 'networkidle' });
    await tabUno.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await tabUno.locator('input[type="password"]').fill('FenerliDerya@1907');
    await tabUno.locator('button[type="submit"]').click();
    await tabUno.waitForURL('**/dashboard**', { timeout: 20_000 });
    await expect(tabUno.getByTestId('smart-agent-trigger')).toContainText('Uno Smart Agent');

    // 3. Log in to Platform Control Plane in Tab 3 (same browser context!)
    await tabPlatform.goto(`${BASE_URL}/platform/login`, { waitUntil: 'networkidle' });
    await tabPlatform.locator('input[type="text"]').first().fill('superadmin@mydmc.ai');
    await tabPlatform.locator('input[type="password"]').fill('SuperAdmin@MyDmc2027!');
    await tabPlatform.locator('button[type="submit"]').click();
    await tabPlatform.waitForURL('**/platform/tenants**', { timeout: 20_000 });
    await expect(tabPlatform.getByTestId('smart-agent-trigger')).toContainText('DMSAgent.AI Smart Agent');
    await expect(tabPlatform.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/dmsagent-ai-horizontal-(dark|light)\.png/);

    // 4. Reload Tab 1 (Demo DMC) — must stay Demo DMC & load DEMO-PRJ-01
    await tabDemo.reload({ waitUntil: 'networkidle' });
    await expect(tabDemo.getByTestId('smart-agent-trigger')).toContainText('Demo Smart Agent');
    await expect(tabDemo.getByTestId('topbar-tenant-logo')).toHaveAttribute('src', /\/api\/tenant\/logo\/demo-dmc/);
    await expect(tabDemo.locator('aside')).toContainText('Alex Demo');
    await tabDemo.goto(`${BASE_URL}/projects`, { waitUntil: 'networkidle' });
    await expect(tabDemo.locator('body')).toContainText('DEMO-PRJ-01');

    // 5. Reload Tab 2 (UNO DMC) — must stay UNO DMC
    await tabUno.reload({ waitUntil: 'networkidle' });
    await expect(tabUno.getByTestId('smart-agent-trigger')).toContainText('Uno Smart Agent');
    await expect(tabUno.locator('aside')).toContainText('Evren');

    // 6. Reload Tab 3 (Platform) — must stay Platform SuperAdmin
    await tabPlatform.reload({ waitUntil: 'networkidle' });
    await expect(tabPlatform.getByTestId('smart-agent-trigger')).toContainText('DMSAgent.AI Smart Agent');
    await expect(tabPlatform.locator('body')).toContainText('Demo DMC');
    await expect(tabPlatform.locator('body')).toContainText('Uno DMC Czechia');

    // 7. Log out Tab 1 — Tabs 2 and 3 must stay signed in across reloads!
    await tabDemo.getByTitle('Log out').click();
    await tabDemo.waitForURL('**/demo-dmc/login**', { timeout: 20_000 });

    await tabUno.reload({ waitUntil: 'networkidle' });
    await expect(tabUno.getByTestId('smart-agent-trigger')).toContainText('Uno Smart Agent');
    await expect(tabUno.locator('aside')).toContainText('Evren');

    await tabPlatform.reload({ waitUntil: 'networkidle' });
    await expect(tabPlatform.getByTestId('smart-agent-trigger')).toContainText('DMSAgent.AI Smart Agent');
    await expect(tabPlatform.locator('body')).toContainText('Demo DMC');

    await tabDemo.close();
    await tabUno.close();
    await tabPlatform.close();
  });
});
