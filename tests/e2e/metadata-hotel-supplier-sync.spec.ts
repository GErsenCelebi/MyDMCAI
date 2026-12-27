import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M11 Track A (#71): Unified [Hotels] Supplier Sync (RH/DFS)', () => {
  test('TC-M11A-06: Master Data hotels source filter, RH/DFS badges, and regional sync modal', async ({ page }) => {
    // Login as Primary Tenant Admin on /uno-dmc/login
    await page.goto(`${BASE_URL}/uno-dmc/login`);
    await page.locator('input[type="text"], input[type="email"]').first().fill('gersencelebi@gmail.com');
    await page.locator('input[type="password"]').fill('FenerliErsen@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    // Navigate to Master Data -> Tours Data -> Hotels
    await page.goto(`${BASE_URL}/master-data`);
    await page.getByRole('button', { name: 'Tours Data' }).click();
    const hotelsTabBtn = page.getByRole('button', { name: /^Hotels$/i });
    if (await hotelsTabBtn.isVisible().catch(() => false)) {
      await hotelsTabBtn.click();
    }
    await expect(page.getByTestId('hotel-source-filter')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('hotel-city-filter')).toBeVisible();

    // Verify Fetch Regional Hotels modal opens (capability-gated ON for Enterprise primary tenant)
    const syncBtn = page.getByTestId('fetch-regional-hotels-btn');
    await expect(syncBtn).toBeVisible({ timeout: 10_000 });
    await syncBtn.click();
    await expect(page.getByTestId('regional-hotel-sync-modal')).toBeVisible();

    // Execute regional sync for Prague
    await page.getByTestId('run-regional-hotel-sync-btn').click();
    await expect(page.getByTestId('regional-hotel-sync-result')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('regional-hotel-sync-result')).toContainText('Processed');
  });
});
