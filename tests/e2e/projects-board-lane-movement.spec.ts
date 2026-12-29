import { test, expect, Page } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';
const DEMO_EMAIL = 'admin@demo-dmc.com';
const DEMO_PASSWORD = 'Demo@MyDmc2027!';

async function loginDemoDmc(page: Page) {
  await page.goto(`${BASE_URL}/demo-dmc/login`, { waitUntil: 'networkidle' });
  await page.locator('input[type="text"]').first().fill(DEMO_EMAIL);
  await page.locator('input[type="password"]').fill(DEMO_PASSWORD);
  await page.locator('button[type="submit"]').click();
  await page.waitForURL('**/dashboard**', { timeout: 20_000 });
}

test.describe.serial('Projects Board Kanban Lane Movement', () => {
  let projectId: number;
  let originalStatusId: number;
  let targetStatusId: number;
  let secondTargetStatusId: number;

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: DEMO_EMAIL, password: DEMO_PASSWORD, tenantSlug: 'demo-dmc' },
    });
    expect(loginRes.ok()).toBeTruthy();
    const { token } = await loginRes.json();
    const headers = { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'demo-dmc' };

    const [projRes, statusRes] = await Promise.all([
      request.get(`${BASE_URL}/api/projects`, { headers }),
      request.get(`${BASE_URL}/api/projectstatuses`, { headers }),
    ]);
    expect(projRes.ok()).toBeTruthy();
    expect(statusRes.ok()).toBeTruthy();

    const projects = await projRes.json();
    const statuses = (await statusRes.json()).sort((a: any, b: any) => a.orderIndex - b.orderIndex);
    expect(projects.length).toBeGreaterThan(0);
    expect(statuses.length).toBeGreaterThanOrEqual(3);

    projectId = projects[0].id;
    originalStatusId = projects[0].projectStatusId;
    const otherStatuses = statuses.filter((s: any) => s.id !== originalStatusId);
    targetStatusId = otherStatuses[0].id;
    secondTargetStatusId = otherStatuses[1].id;
  });

  test('TC-PRJ-LANE-01: Move project via "Move to…" dropdown persists across reload', async ({ page }) => {
    await loginDemoDmc(page);
    await page.goto(`${BASE_URL}/projects`, { waitUntil: 'networkidle' });

    const sourceLane = page.getByTestId(`project-lane-${originalStatusId}`);
    const targetLane = page.getByTestId(`project-lane-${targetStatusId}`);
    await expect(sourceLane.getByTestId(`project-card-${projectId}`)).toBeVisible();

    await page.getByTestId(`project-move-trigger-${projectId}`).click();
    const option = page.getByTestId(`project-move-option-${projectId}-${targetStatusId}`);
    await expect(option).toBeVisible();

    const [patchRes] = await Promise.all([
      page.waitForResponse(
        (res) => res.url().includes(`/api/projects/${projectId}/status`) && res.request().method() === 'PATCH'
      ),
      option.click(),
    ]);
    expect(patchRes.status()).toBe(200);

    await expect(targetLane.getByTestId(`project-card-${projectId}`)).toBeVisible();
    await expect(page.getByTestId('project-move-error')).toHaveCount(0);

    await page.reload({ waitUntil: 'networkidle' });
    await expect(page.getByTestId(`project-lane-${targetStatusId}`).getByTestId(`project-card-${projectId}`)).toBeVisible();
  });

  test('TC-PRJ-LANE-02: Move project via Drag-and-Drop persists across reload', async ({ page }) => {
    await loginDemoDmc(page);
    await page.goto(`${BASE_URL}/projects`, { waitUntil: 'networkidle' });

    const card = page.getByTestId(`project-card-${projectId}`);
    const targetLane = page.getByTestId(`project-lane-${secondTargetStatusId}`);
    await expect(card).toBeVisible();
    await expect(targetLane).toBeVisible();

    const [patchRes] = await Promise.all([
      page.waitForResponse(
        (res) => res.url().includes(`/api/projects/${projectId}/status`) && res.request().method() === 'PATCH'
      ),
      card.dragTo(targetLane),
    ]);
    expect(patchRes.status()).toBe(200);

    await expect(targetLane.getByTestId(`project-card-${projectId}`)).toBeVisible();
    await expect(page.getByTestId('project-move-error')).toHaveCount(0);

    await page.reload({ waitUntil: 'networkidle' });
    await expect(page.getByTestId(`project-lane-${secondTargetStatusId}`).getByTestId(`project-card-${projectId}`)).toBeVisible();
  });

  test('TC-PRJ-LANE-03: Reject cross-tenant status ID with 400 and restore original lane', async ({ request, page }) => {
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: DEMO_EMAIL, password: DEMO_PASSWORD, tenantSlug: 'demo-dmc' },
    });
    expect(loginRes.ok()).toBeTruthy();
    const { token } = await loginRes.json();
    const headers = { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'demo-dmc' };

    // Uno DMC status ID 1 must be rejected for demo-dmc tenant
    const invalidRes = await request.patch(`${BASE_URL}/api/projects/${projectId}/status`, {
      headers,
      data: { projectStatusId: 1 },
    });
    expect(invalidRes.status()).toBe(400);

    // Restore original status
    const restoreRes = await request.patch(`${BASE_URL}/api/projects/${projectId}/status`, {
      headers,
      data: { projectStatusId: originalStatusId },
    });
    expect(restoreRes.status()).toBe(200);

    await loginDemoDmc(page);
    await page.goto(`${BASE_URL}/projects`, { waitUntil: 'networkidle' });
    await expect(page.getByTestId(`project-lane-${originalStatusId}`).getByTestId(`project-card-${projectId}`)).toBeVisible();
  });
});
