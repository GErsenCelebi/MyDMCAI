import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M11 Track C (#78): Per-Tenant WebsiteLive Public Landing Page Gate', () => {
  let adminToken = '';

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Slug': 'uno-dmc' },
      data: { email: 'gersencelebi@gmail.com', password: 'FenerliErsen@1907' }
    });
    if (loginRes.ok()) {
      const body = await loginRes.json();
      adminToken = body.token || '';
    }
  });

  test.afterAll(async ({ request }) => {
    // STRICT CLEANUP: Always restore WebsiteLive = false after test completes
    if (adminToken) {
      await request.put(`${BASE_URL}/api/tenant/website-live`, {
        headers: { Authorization: `Bearer ${adminToken}`, 'X-Tenant-Slug': 'uno-dmc' },
        data: { enabled: false }
      });
    }
  });

  test('TC-M11C-04..05: Default OFF redirects to login; toggling ON serves white-label homepage with ERP Login CTA', async ({ page, request }) => {
    // Ensure default OFF
    await request.put(`${BASE_URL}/api/tenant/website-live`, {
      headers: { Authorization: `Bearer ${adminToken}`, 'X-Tenant-Slug': 'uno-dmc' },
      data: { enabled: false }
    });

    const cfgOff = await (await request.get(`${BASE_URL}/api/public/landing-config?slug=uno-dmc`)).json();
    expect(cfgOff.websiteLive).toBe(false);

    // Unauthenticated "/" redirects to login when WebsiteLive is OFF
    await page.goto(`${BASE_URL}/`);
    await page.waitForURL('**/login**', { timeout: 15_000 });

    // Toggle WebsiteLive ON via API (same endpoint used by Settings -> Organization toggle)
    const toggleOnRes = await request.put(`${BASE_URL}/api/tenant/website-live`, {
      headers: { Authorization: `Bearer ${adminToken}`, 'X-Tenant-Slug': 'uno-dmc' },
      data: { enabled: true }
    });
    expect(toggleOnRes.status()).toBe(200);

    // Unauthenticated "/" now renders the white-label public homepage with ERP Login CTA
    await page.goto(`${BASE_URL}/`);
    await expect(page.getByTestId('public-website-homepage')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('public-landing-erp-login-btn')).toBeVisible();

    // Clicking ERP Login CTA navigates to login
    await page.getByTestId('public-landing-erp-login-btn').click();
    await page.waitForURL('**/login**', { timeout: 15_000 });
  });
});
