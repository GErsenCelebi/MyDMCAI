import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M1 (#32): UNO Production Invisible-Cutover Golden-Snapshot Parity', () => {
  test('Health & golden API endpoints return Day-1 UNO Tenant #001 parity payloads', async ({ request }) => {
    const healthRes = await request.get(`${BASE_URL}/api/health`);
    expect(healthRes.ok()).toBeTruthy();
    const health = await healthRes.json();
    expect(health.status).toBe('Healthy');
    expect(health.database).toBe('Connected');
    expect(['Rings1To3', 'Rings1To4']).toContain(health.isolationRingsActive);

    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: 'evren@uno-dmc.cz', password: 'FenerliDerya@1907' },
    });
    expect(loginRes.ok()).toBeTruthy();
    const { token, user } = await loginRes.json();
    expect(user.tenantId).toBe(1);
    expect(user.tenantSlug).toBe('uno-dmc');

    const headers = { Authorization: `Bearer ${token}` };

    const projStatuses = await (await request.get(`${BASE_URL}/api/projectstatuses`, { headers })).json();
    expect(projStatuses.length).toBeGreaterThanOrEqual(6);

    const tourStatuses = await (await request.get(`${BASE_URL}/api/tourstatuses`, { headers })).json();
    expect(tourStatuses.length).toBeGreaterThanOrEqual(6);

    const categories = await (await request.get(`${BASE_URL}/api/servicecategories`, { headers })).json();
    expect(categories.length).toBeGreaterThanOrEqual(11);

    const projects = await (await request.get(`${BASE_URL}/api/projects`, { headers })).json();
    expect(projects.length).toBeGreaterThanOrEqual(3);

    const tours = await (await request.get(`${BASE_URL}/api/tours`, { headers })).json();
    expect(tours.length).toBeGreaterThanOrEqual(22);

    const flagsResp = await (await request.get(`${BASE_URL}/api/featureflags`, { headers })).json();
    expect(flagsResp.flags['Accounting.PohodaXmlAdapter']).toBe(true);
    expect(Array.isArray(flagsResp.allItems)).toBe(true);
    expect(flagsResp.allItems.some((f: any) => f.key === 'Accounting.PohodaXmlAdapter' && f.isEnabled === true)).toBe(true);
  });

  test('User logs in via /uno-dmc/login and sees Logo-Only Top-Right Header + preserved data', async ({ page }) => {
    await page.goto(`${BASE_URL}/uno-dmc/login`);
    await expect(page.getByTestId('tenant-login-page')).toBeVisible();
    await expect(page.locator('body')).not.toContainText('UNO ERP');
    await expect(page.locator('body')).not.toContainText('MyDMC.ai');
    await expect(page.locator('body')).not.toContainText('evren@uno-dmc.cz');
    await expect(page.getByTestId('tenant-instance-select')).toHaveCount(0);

    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();

    await page.waitForURL('**/dashboard**', { timeout: 20_000 });
    await expect(page.locator('aside')).toBeVisible();
    await expect(page.getByTestId('topbar-tenant-logo')).toBeVisible();

    // Familiar UNO navigation links preserved
    for (const navLabel of ['Dashboard', 'Projects', 'Tours', 'Master Data', 'User Accounts']) {
      await expect(page.locator('aside').getByText(navLabel, { exact: false }).first()).toBeVisible();
    }

    // Check mobile viewport (390x844) Project Detail page has no horizontal overflow (204dee2 parity)
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${BASE_URL}/projects`);
    await page.waitForLoadState('networkidle');
    const bodyOverflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(bodyOverflow).toBeLessThanOrEqual(2);
  });
});
