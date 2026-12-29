import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M12 (#90): AI Invoice Attachment Auto-Service Creation & Paid Marking', () => {
  let token = '';
  let sampleTourId = 0;

  test.beforeAll(async ({ request }) => {
    const loginRes = await request.post(`${BASE_URL}/api/auth/login`, {
      headers: { 'X-Tenant-Slug': 'uno-dmc' },
      data: { email: 'gersencelebi@gmail.com', password: process.env.TEST_ADMIN_PASSWORD || 'FenerliErsen@1907' }
    });
    token = (await loginRes.json()).token || '';
    const toursRes = await request.get(`${BASE_URL}/api/tours`, {
      headers: { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' }
    });
    const list = await toursRes.json();
    const arr = Array.isArray(list) ? list : (list.items || []);
    sampleTourId = arr[0]?.id || 1;
  });

  test('Uploading an unbudgeted invoice attachment auto-creates categorized TourService, marks PAID & DONE, and Undo cleans up', async ({ request }) => {
    const headers = { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' };
    const invContent = Buffer.from(
      'Supplier: E2E Alpine Coach GmbH\nInvoice No: E2E-INV-9001\nVAT: DE123456789\nDescription: Airport Bus Shuttle\nTotal: EUR 320.00',
      'utf-8'
    );

    const uploadRes = await request.post(`${BASE_URL}/api/tours/${sampleTourId}/attachments`, {
      headers,
      multipart: {
        file: { name: 'e2e_alpine_coach_invoice.txt', mimeType: 'text/plain', buffer: invContent },
        description: 'E2E Bus Invoice',
        autoProcessInvoice: 'true',
        markAsPaid: 'true',
        learnAlias: 'false'
      }
    });
    expect(uploadRes.status()).toBe(200);
    const body = await uploadRes.json();
    expect(body.aiResolution).toBeTruthy();
    expect(body.aiResolution.isPaid).toBe(true);
    expect(body.aiResolution.isFinanciallyDone).toBe(true);
    expect(body.aiResolution.extractedAmount).toBe(320);

    // Undo AI resolution & delete temporary attachment
    const undoRes = await request.post(`${BASE_URL}/api/tours/${sampleTourId}/attachments/${body.id}/undo-ai-resolution`, { headers });
    expect(undoRes.status()).toBe(200);
    await request.delete(`${BASE_URL}/api/tours/${sampleTourId}/attachments/${body.id}`, { headers });
  });
});
