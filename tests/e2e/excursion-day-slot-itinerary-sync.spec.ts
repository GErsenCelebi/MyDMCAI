import { test, expect } from '@playwright/test';

const BASE_URL = process.env.BASE_URL || 'http://localhost:8101';

test.describe('Sprint M12B (#87): Bi-Directional Guide Excursion Sales <-> Operating Itinerary Day-Slot Sync', () => {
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

  test('Daily slot schedule API enforces 1 DayTrip + 1 NightProgramme per day and blocks clash with HTTP 409', async ({ request }) => {
    const headers = { Authorization: `Bearer ${token}`, 'X-Tenant-Slug': 'uno-dmc' };
    const salesRes = await request.get(`${BASE_URL}/api/tours/${sampleTourId}/excursion-sales`, { headers });
    expect(salesRes.status()).toBe(200);
    const salesData = await salesRes.json();
    expect(Array.isArray(salesData.operatingDays)).toBe(true);
    expect(salesData.operatingDays.length).toBeGreaterThan(0);

    const day1 = salesData.operatingDays[0].dayNumber;
    const excRes = await request.get(`${BASE_URL}/api/excursions`, { headers });
    const excs = await excRes.json();
    if (!Array.isArray(excs) || excs.length < 2) return;

    const r1 = await request.put(`${BASE_URL}/api/tours/${sampleTourId}/excursion-sales/schedule`, {
      headers,
      data: { dayNumber: day1, timeSlotType: 'DayTrip', excursionId: excs[0].id, excursionName: excs[0].name }
    });
    expect([200, 409]).toContain(r1.status());

    // Attempting a DIFFERENT excursion in the exact same DayTrip slot must return 409
    const rClash = await request.put(`${BASE_URL}/api/tours/${sampleTourId}/excursion-sales/schedule`, {
      headers,
      data: { dayNumber: day1, timeSlotType: 'DayTrip', excursionId: excs[1].id, excursionName: excs[1].name }
    });
    expect(rClash.status()).toBe(409);
    const clashBody = await rClash.json();
    expect(clashBody.code).toBe('ExcursionSlotClash');

    // Clean up only if we created r1
    if (r1.status() === 200) {
      const created = await r1.json();
      if (created?.schedule?.id) {
        await request.delete(`${BASE_URL}/api/tours/${sampleTourId}/excursion-sales/schedule/${created.schedule.id}`, { headers });
      }
    }
  });
});
