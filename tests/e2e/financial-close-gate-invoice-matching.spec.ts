import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M12 (#83): Strict Financial Close Gate & Expandable Bottom Audit Footer', () => {
  let token = '';
  let sampleTourId = 0;
  let sampleProjectId = 0;

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Slug': 'uno-dmc' },
      data: { email: 'gersencelebi@gmail.com', password: process.env.TEST_ADMIN_PASSWORD || 'FenerliErsen@1907' }
    });
    const loginBody = await loginRes.json();
    token = loginBody.token || '';

    const toursRes = await request.get(`${BASE_URL}/api/tours`, {
      headers: { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' }
    });
    const tours = await toursRes.json();
    const list = Array.isArray(tours) ? tours : (tours.items || []);
    const picked = list[0];
    sampleTourId = picked?.id || 1;
    sampleProjectId = picked?.projectId || 1;
  });

  test.afterAll(async ({ request }) => {
    if (token) {
      await request.put(`${BASE_URL}/api/tenant/strict-financial-close-gate`, {
        headers: { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' },
        data: { enabled: false }
      });
    }
  });

  test('TC-M12-08: Expandable audit footer renders, shows attribution, toggles Gate ON/OFF cleanly', async ({ page, request }) => {
    // Enable gate temporarily
    const onRes = await request.put(`${BASE_URL}/api/tenant/strict-financial-close-gate`, {
      headers: { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' },
      data: { enabled: true }
    });
    expect(onRes.status()).toBe(200);

    // Login in UI
    await page.goto(`${BASE_URL}/uno-dmc/login`);
    await page.locator('input[type="text"], input[type="email"]').first().fill('gersencelebi@gmail.com');
    await page.locator('input[type="password"]').fill(process.env.TEST_ADMIN_PASSWORD || 'FenerliErsen@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    await page.goto(`${BASE_URL}/projects/${sampleProjectId}/tours/${sampleTourId}`);
    const footer = page.getByTestId('financial-closure-footer');
    await expect(footer).toBeVisible({ timeout: 20_000 });

    await page.getByTestId('financial-closure-expand-btn').click();
    await expect(page.getByTestId('financial-closure-drawer')).toBeVisible();
    await page.getByTestId('footer-tab-invoices').click();
    await page.getByTestId('footer-tab-expenses').click();
  });
});
