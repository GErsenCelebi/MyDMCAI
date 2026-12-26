import { test, expect } from '@playwright/test';
import { execSync } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8011';
const DB_NAME = process.env.MYDMC_DB || 'MyDmcDb';
function runSql(sql: string) {
  const f = path.join(os.tmpdir(), `mydmc_m7b_${Date.now()}.sql`);
  fs.writeFileSync(f, sql, 'utf-8');
  try { return execSync(`sqlcmd -S "(localdb)\\MSSQLLocalDB" -E -d ${DB_NAME} -b -i "${f}"`, { encoding: 'utf-8' }); }
  finally { try { fs.unlinkSync(f); } catch {} }
}

test.describe('Sprint M7 (#49): Shared 7 Skills, Hydrated YAML & Live AI Overlay Hotfix', () => {
  const slug = `m7b-dmc-${Date.now().toString(36)}`;
  const host = `${slug}.mydmc.ai`;
  const email = `admin@${slug}.io`;
  const pass = 'M7Pass@2027!';

  test.afterAll(() => {
    runSql(`
DECLARE @TId INT = (SELECT [Id] FROM [dbo].[Platform_Tenants] WHERE [Slug] = N'${slug}');
IF @TId IS NOT NULL BEGIN
  DELETE FROM [dbo].[Ai_TenantAiUsageLedger] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantAiQuotaBudgets] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantAiConfigurations] WHERE [TenantId] = @TId;
  DELETE FROM [dbo].[Ai_TenantSkillOverlays] WHERE [TenantId] = @TId;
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
  });

  test('All 7 shared skills, <260-token hydrator & isolated overlay rollback work live', async ({ request, page }) => {
    const sa = await (await request.post(`${BASE_URL}/api/auth/login`, { data: { email: 'superadmin@mydmc.ai', password: 'SuperAdmin@MyDmc2027!' } })).json();
    await request.post(`${BASE_URL}/api/platform/tenants/provision`, {
      headers: { Authorization: `Bearer ${sa.token}` },
      data: { slug, displayName: 'M7 Overlay DMC', planTier: 'Enterprise', adminEmail: email, adminPassword: pass },
    });

    const t2 = await (await request.post(`${BASE_URL}/api/auth/login`, { headers: { 'X-Tenant-Host': host }, data: { email, password: pass } })).json();
    const h2 = { Authorization: `Bearer ${t2.token}`, 'X-Tenant-Host': host };

    const skills = await (await request.get(`${BASE_URL}/api/ai/skills`, { headers: h2 })).json();
    expect(skills.length).toBe(7);

    const hy = await (await request.get(`${BASE_URL}/api/ai/workspace/hydrated-context`, { headers: h2 })).json();
    expect(hy.estimatedTokenCount).toBeLessThan(260);

    const v1 = await (await request.post(`${BASE_URL}/api/ai/overlays/WorkflowStatusAdvisor`, {
      headers: h2,
      data: { systemPromptAppend: 'M7_HOTFIX_V1' }
    })).json();
    const v2 = await (await request.post(`${BASE_URL}/api/ai/overlays/WorkflowStatusAdvisor`, {
      headers: h2,
      data: { systemPromptAppend: 'M7_HOTFIX_V2' }
    })).json();

    const execV2 = await (await request.post(`${BASE_URL}/api/ai/skills/WorkflowStatusAdvisor/execute`, {
      headers: h2,
      data: { skillKey: 'WorkflowStatusAdvisor', prompt: 'status', dryRun: true }
    })).json();
    expect(execV2.answer).toContain('M7_HOTFIX_V2');

    await request.post(`${BASE_URL}/api/ai/overlays/WorkflowStatusAdvisor/rollback/${v1.version}`, { headers: h2 });
    const execV1 = await (await request.post(`${BASE_URL}/api/ai/skills/WorkflowStatusAdvisor/execute`, {
      headers: h2,
      data: { skillKey: 'WorkflowStatusAdvisor', prompt: 'status', dryRun: true }
    })).json();
    expect(execV1.answer).toContain('M7_HOTFIX_V1');

    // UI smoke check for /settings/ai-overlays
    await page.goto(`${BASE_URL}/login`);
    await page.locator('input[type="text"]').first().fill('evren@uno-dmc.cz');
    await page.locator('input[type="password"]').fill('FenerliDerya@1907');
    await page.locator('button[type="submit"]').click();
    await page.waitForURL('**/dashboard**', { timeout: 20_000 });
    await page.goto(`${BASE_URL}/settings/ai-overlays`);
    await expect(page.getByText('AI Skill Overlay Studio & Prompt Sandbox')).toBeVisible();
  });
});
