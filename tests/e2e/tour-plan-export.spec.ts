import { test, expect, Page } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';
const UNO_EMAIL = 'evren@uno-dmc.cz';
const UNO_PASSWORD = 'FenerliDerya@1907';

async function loginUno(page: Page) {
  await page.goto(`${BASE_URL}/uno-dmc/login`, { waitUntil: 'networkidle' });
  await page.locator('input[type="text"]').first().fill(UNO_EMAIL);
  await page.locator('input[type="password"]').fill(UNO_PASSWORD);
  await page.locator('button[type="submit"]').click();
  await page.waitForURL('**/dashboard**', { timeout: 20_000 });
}

function assertValidPng(buf: Buffer, expectedWidth: number) {
  const sig = buf.subarray(0, 8);
  expect(sig.equals(Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]))).toBeTruthy();
  const width = buf.readUInt32BE(16);
  const height = buf.readUInt32BE(20);
  expect(width).toBe(expectedWidth);
  expect(height).toBeGreaterThan(600);
  expect(buf.length).toBeGreaterThan(40_000);
}

test.describe('Tour Plan PDF & High-Res PNG Export', () => {
  test('TC-EXP-01: Clean multi-page iframe PDF and 2800px Canvas PNG work in both Cards and Table modes', async ({ page, request }) => {
    // Pick a real tour with operating days from uno-dmc
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      data: { email: UNO_EMAIL, password: UNO_PASSWORD, tenantSlug: 'uno-dmc' },
    });
    expect(loginRes.ok()).toBeTruthy();
    const { token } = await loginRes.json();
    const tours = await (
      await request.get(`${BASE_URL}/api/tours`, {
        headers: { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' },
      })
    ).json();
    expect(tours.length).toBeGreaterThan(0);
    const tour = tours[0];

    // Hook hidden print iframe cleanly BEFORE the 150ms timer calls iframeWin.print()
    // so headless Chromium does not block on the native OS print dialog.
    await page.addInitScript(() => {
      const topWin = window.top as any;
      if (window === window.top) {
        topWin.__printCalled = 0;
        topWin.__lastPrintHtml = '';
        topWin.__pngCount = 0;
        topWin.__lastPngBase64 = '';
      }

      const origCreateObjectURL = URL.createObjectURL.bind(URL);
      URL.createObjectURL = (obj: Blob | MediaSource) => {
        if (obj instanceof Blob && obj.type === 'image/png') {
          obj.arrayBuffer().then((buf) => {
            const bytes = new Uint8Array(buf);
            let binary = '';
            const chunkSize = 0x8000;
            for (let i = 0; i < bytes.length; i += chunkSize) {
              binary += String.fromCharCode(...bytes.subarray(i, i + chunkSize));
            }
            topWin.__lastPngBase64 = btoa(binary);
            topWin.__pngCount += 1;
          });
        }
        return origCreateObjectURL(obj);
      };

      const patchIframeWin = (doc: Document) => {
        try {
          const win = doc.defaultView as any;
          const fe = win?.frameElement as HTMLIFrameElement | null;
          if (win && fe && fe.id === 'mydmc-tour-plan-print-iframe') {
            win.print = () => {
              topWin.__printCalled += 1;
              topWin.__lastPrintHtml = doc.documentElement?.outerHTML || '';
            };
          }
        } catch {
          // ignore cross-origin
        }
      };

      const origClose = Document.prototype.close;
      Document.prototype.close = function (...args: any[]) {
        const ret = origClose.apply(this, args as any);
        patchIframeWin(this);
        return ret;
      };

      const origPrint = window.print;
      window.print = function () {
        if (window.frameElement && window.frameElement.id === 'mydmc-tour-plan-print-iframe') {
          topWin.__printCalled += 1;
          topWin.__lastPrintHtml = document.documentElement?.outerHTML || '';
          return;
        }
        return origPrint.apply(this, arguments as any);
      };
    });

    await loginUno(page);
    await page.goto(`${BASE_URL}/projects/${tour.projectId}/tours/${tour.id}?tab=calendar`, {
      waitUntil: 'networkidle',
    });

    await page.getByRole('button', { name: /Export Tour Plan/i }).click();
    const modal = page.getByTestId('tour-plan-export-modal');
    await expect(modal).toBeVisible();

    // Count operating days shown in modal header subtitle e.g. "(6 Operating Days)"
    const subtitle = await modal.locator('p').first().innerText();
    const daysMatch = subtitle.match(/\((\d+)\s+Operating Days\)/i);
    expect(daysMatch).toBeTruthy();
    const operatingDays = Number(daysMatch![1]);
    expect(operatingDays).toBeGreaterThan(0);

    // 1. PDF Export — Cards Mode
    await page.getByTestId('export-mode-cards').click();
    await page.getByTestId('export-pdf-btn').click();
    await page.waitForFunction(() => (window as any).__printCalled === 1, { timeout: 10_000 });

    const cardsHtml: string = await page.evaluate(() => (window as any).__lastPrintHtml);
    expect(cardsHtml).toContain('class="doc-header"');
    expect(cardsHtml).toContain('UNO DMC');
    expect(cardsHtml).not.toContain('Extract Client Tour Plan');
    expect(cardsHtml).not.toContain('Export as High-Res Image');
    expect(cardsHtml).not.toContain('<input');
    const cardCount = (cardsHtml.match(/class="day-card"/g) || []).length;
    expect(cardCount).toBe(operatingDays);

    // 2. PDF Export — Table Mode
    await page.getByTestId('export-mode-table').click();
    await page.getByTestId('export-pdf-btn').click();
    await page.waitForFunction(() => (window as any).__printCalled === 2, { timeout: 10_000 });

    const tableHtml: string = await page.evaluate(() => (window as any).__lastPrintHtml);
    expect(tableHtml).toContain('class="sched-table"');
    expect(tableHtml).not.toContain('Extract Client Tour Plan');
    expect(tableHtml).not.toContain('<input');
    const tbodyMatch = tableHtml.match(/<tbody>([\s\S]*?)<\/tbody>/);
    expect(tbodyMatch).toBeTruthy();
    const rowCount = (tbodyMatch![1].match(/<tr/g) || []).length;
    expect(rowCount).toBe(operatingDays);

    // 3. PNG Export — Cards Mode (2800px wide)
    await page.getByTestId('export-mode-cards').click();
    const [cardsDownload] = await Promise.all([
      page.waitForEvent('download', { timeout: 15_000 }),
      page.getByTestId('export-png-btn').click(),
    ]);
    expect(cardsDownload.suggestedFilename()).toMatch(/_Client_Tour_Plan\.png$/);
    await page.waitForFunction(() => (window as any).__pngCount === 1, { timeout: 10_000 });
    const cardsB64: string = await page.evaluate(() => (window as any).__lastPngBase64);
    assertValidPng(Buffer.from(cardsB64, 'base64'), 2800);
    await expect(page.getByTestId('export-png-success')).toBeVisible();

    // 4. PNG Export — Table Mode (2800px wide)
    await page.getByTestId('export-mode-table').click();
    const [tableDownload] = await Promise.all([
      page.waitForEvent('download', { timeout: 15_000 }),
      page.getByTestId('export-png-btn').click(),
    ]);
    expect(tableDownload.suggestedFilename()).toMatch(/_Client_Tour_Plan\.png$/);
    await page.waitForFunction(() => (window as any).__pngCount === 2, { timeout: 10_000 });
    const tableB64: string = await page.evaluate(() => (window as any).__lastPngBase64);
    assertValidPng(Buffer.from(tableB64, 'base64'), 2800);
  });
});
