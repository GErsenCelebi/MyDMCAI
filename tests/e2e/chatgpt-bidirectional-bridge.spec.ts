import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M11 Track B (#75): ChatGPT Bi-Directional Bridge & AI Governance Studio', () => {
  test('TC-M11B-06: Enterprise AI Governance Studio mints key, stages proposal via key, approves via human JWT, and runs benchmark suite', async ({ page, request }) => {
    // 1. Verify anonymous OpenAPI 3.1 schema is served & compact (< 90 KB)
    const oasRes = await request.get(`${BASE_URL}/api/ai-bridge/openapi.json`);
    expect(oasRes.status()).toBe(200);
    const oasText = await oasRes.text();
    expect(oasText.length).toBeLessThan(90_000);
    const oasJson = JSON.parse(oasText);
    expect(oasJson.openapi).toBe('3.1.0');

    // 2. Login as Admin in UI
    await page.goto(`${BASE_URL}/uno-dmc/login`);
    await page.locator('input[type="text"], input[type="email"]').first().fill('gersencelebi@gmail.com');
    await page.locator('input[type="password"]').fill('FenerliErsen@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });

    // 3. Open AI Workspace Governance Studio
    await page.goto(`${BASE_URL}/settings/ai-workspace`);
    await expect(page.getByTestId('ai-governance-studio')).toBeVisible({ timeout: 15_000 });

    // 4. Mint scoped bridge API key
    await page.getByTestId('studio-tab-keys').click();
    await page.getByTestId('mint-bridge-key-btn').click();
    await expect(page.getByTestId('minted-bridge-key-banner')).toBeVisible({ timeout: 10_000 });
    const rawKey = (await page.getByTestId('minted-bridge-key-banner').innerText()).match(/mydmc_brg_[A-Za-z0-9_-]+/)?.[0];
    expect(rawKey).toBeTruthy();

    // 5. Verify bridge API key can read capabilities & stage Pending proposal, BUT is BLOCKED (403) from human governance endpoints
    const capRes = await request.get(`${BASE_URL}/api/ai-bridge/capabilities`, {
      headers: { Authorization: `Bearer ${rawKey}`, 'X-Tenant-Slug': 'uno-dmc' }
    });
    expect(capRes.status()).toBe(200);

    const propRes = await request.post(`${BASE_URL}/api/ai-bridge/proposals`, {
      headers: { Authorization: `Bearer ${rawKey}`, 'X-Tenant-Slug': 'uno-dmc' },
      data: {
        proposalType: 'KB_NEW_SOP',
        classification: 'MISSING_IN_ERP',
        title: `E2E Bridge Proposal ${Date.now()}`,
        proposedContentJson: JSON.stringify({
          questionPattern: 'E2E hotel cancellation deadline?',
          keywords: 'e2e, cancellation, hotel',
          answerMarkdown: 'Standard group hotel cancellation cutoff is 30 days before arrival.',
          category: 'Governance'
        }),
        externalRationale: 'Playwright M11 verification'
      }
    });
    expect(propRes.status()).toBe(201);
    const createdProp = await propRes.json();

    // Bridge key MUST receive 403 on human approve endpoint
    const illegalApprove = await request.post(`${BASE_URL}/api/ai-bridge/proposals/${createdProp.id}/approve`, {
      headers: { Authorization: `Bearer ${rawKey}`, 'X-Tenant-Slug': 'uno-dmc' },
      data: { reviewNote: 'self-approve attempt' }
    });
    expect(illegalApprove.status()).toBe(403);

    // 6. Human Admin approves proposal inside Governance Studio
    await page.getByTestId('studio-tab-proposals').click();
    await page.reload();
    await expect(page.getByTestId('ai-governance-studio')).toBeVisible({ timeout: 15_000 });
    await page.getByTestId(`proposal-row-${createdProp.id}`).click();
    await page.getByTestId('approve-proposal-btn').click();
    await expect(page.getByTestId('ai-workspace-notice')).toContainText('Approved proposal');

    // 7. Run dry-run benchmark suite
    await page.getByTestId('studio-tab-evaluations').click();
    await page.getByTestId('run-benchmark-suite-btn').click();
    await expect(page.getByTestId('ai-workspace-notice')).toContainText('Executed 3-domain');
  });
});
