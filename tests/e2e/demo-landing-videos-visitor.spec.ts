import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Demo Tenant Landing Videos (EN & TR) & Visitor Manager Login', () => {
  test('renders EN & TR videos, direct streaming links, and pre-login Visitor Manager credentials on /demo-dmc/welcome', async ({ page }) => {
    await page.goto(`${BASE_URL}/demo-dmc/welcome`, { waitUntil: 'domcontentloaded' });

    await expect(page.getByTestId('public-website-homepage')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('landing-demo-videos-section')).toBeVisible();
    await expect(page.getByTestId('visitor-demo-login-card')).toBeVisible();

    // Verify Visitor Manager credentials displayed before login
    await expect(page.getByTestId('visitor-email-value')).toContainText('manager@demo-dmc.com');
    await expect(page.getByTestId('visitor-password-value')).toContainText('Demo@MyDmc2027!');

    // Verify inline video player & direct EN link
    const videoEl = page.getByTestId('landing-video-player');
    await expect(videoEl).toBeVisible();
    await expect(videoEl).toHaveAttribute('src', /DMSAgent_AI_Flagship_Demo_1080p\.mp4/);
    await expect(page.getByTestId('active-video-direct-link')).toHaveAttribute('href', /DMSAgent_AI_Flagship_Demo_1080p\.mp4/);

    // Switch to Turkish filter and verify Turkish videos appear
    await page.getByTestId('video-filter-tr').click();
    await expect(page.getByTestId('video-card-dmsagent-flagship-tr')).toBeVisible();
    await expect(page.getByTestId('video-card-dmsagent-teaser-tr')).toBeVisible();
    await expect(videoEl).toHaveAttribute('src', /DMSAgent_AI_Flagship_Demo_TR_1080p\.mp4/);
    await expect(page.getByTestId('active-video-direct-link')).toHaveAttribute('href', /DMSAgent_AI_Flagship_Demo_TR_1080p\.mp4/);

    // Switch to English filter and verify English videos appear
    await page.getByTestId('video-filter-en').click();
    await expect(page.getByTestId('video-card-dmsagent-flagship-en')).toBeVisible();
    await expect(page.getByTestId('video-card-demo-dmc-showcase-en')).toBeVisible();

    // Click "Sign In as Visitor" CTA -> navigates to /demo-dmc/login?visitor=1 with pre-filled Manager credentials
    await page.getByTestId('visitor-demo-signin-cta').click();
    await page.waitForURL('**/demo-dmc/login?visitor=1**', { timeout: 15_000 });
    await expect(page.getByTestId('login-visitor-demo-card')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('login-watch-demo-videos-link')).toBeVisible();

    const emailInput = page.locator('input[type="text"]').first();
    const passInput = page.locator('input[type="password"], input[autocomplete="current-password"]').first();
    await expect(emailInput).toHaveValue('manager@demo-dmc.com');
    await expect(passInput).toHaveValue('Demo@MyDmc2027!');

    // Sign in as Visitor Manager and confirm entry into /dashboard without Admin Settings link
    await page.getByRole('button', { name: /sign in/i }).click();
    await page.waitForURL('**/dashboard**', { timeout: 15_000 });
    await expect(page.locator('a[href="/settings/workflows"]')).toHaveCount(0);
    await expect(page.locator('a[href="/settings/organization"]')).toHaveCount(0);
  });

  test('supports /?slug=demo-dmc query parameter link', async ({ page }) => {
    await page.goto(`${BASE_URL}/?slug=demo-dmc`, { waitUntil: 'domcontentloaded' });
    await expect(page.getByTestId('public-website-homepage')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByTestId('landing-demo-videos-section')).toBeVisible();
    await expect(page.getByTestId('visitor-demo-login-card')).toBeVisible();
  });
});
