/**
 * Pure, DST-safe and timezone-safe date utilities for UNO_ERP.
 * Avoids `.toISOString()` on local midnight Date instances which shifts dates -1 day in UTC+1/+2/+3.
 */

export interface DateOnlyParts {
  y: number;
  m: number; // 1-12
  d: number; // 1-31
}

/**
 * Formats a Date object as YYYY-MM-DD using local calendar fields (never UTC `.toISOString()`).
 */
export function toLocalDateStr(d: Date): string {
  if (!(d instanceof Date) || isNaN(d.getTime())) return '';
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

/**
 * Extracts pure calendar year/month/day parts from a date string without timezone shift.
 */
export function parseDateOnly(str: string | null | undefined): DateOnlyParts | null {
  if (!str) return null;
  const trimmed = String(str).trim();
  if (!trimmed) return null;

  const isoPrefix = trimmed.match(/^(\d{4})-(\d{2})-(\d{2})/);
  if (isoPrefix) {
    const y = parseInt(isoPrefix[1], 10);
    const m = parseInt(isoPrefix[2], 10);
    const d = parseInt(isoPrefix[3], 10);
    if (y >= 1900 && m >= 1 && m <= 12 && d >= 1 && d <= 31) {
      return { y, m, d };
    }
  }

  const parsed = new Date(trimmed);
  if (isNaN(parsed.getTime())) return null;
  return {
    y: parsed.getFullYear(),
    m: parsed.getMonth() + 1,
    d: parsed.getDate(),
  };
}

/**
 * Extracts a canonical YYYY-MM-DD date string from a Date or ISO/date string without timezone shift.
 */
export function extractDateStr(input: string | Date | null | undefined): string {
  if (!input) return '';
  if (input instanceof Date) return toLocalDateStr(input);
  const parts = parseDateOnly(input);
  if (!parts) return '';
  return `${String(parts.y).padStart(4, '0')}-${String(parts.m).padStart(2, '0')}-${String(parts.d).padStart(2, '0')}`;
}

/**
 * Adds a whole number of calendar days to a YYYY-MM-DD (or ISO) string using UTC-noon arithmetic.
 * 100% immune to DST spring-forward/fall-back and UTC+N offsets.
 */
export function addCalendarDays(dateStr: string, days: number): string {
  const parts = parseDateOnly(dateStr);
  if (!parts) return '';
  const utcNoon = new Date(Date.UTC(parts.y, parts.m - 1, parts.d + days, 12, 0, 0));
  const y = utcNoon.getUTCFullYear();
  const m = String(utcNoon.getUTCMonth() + 1).padStart(2, '0');
  const d = String(utcNoon.getUTCDate()).padStart(2, '0');
  return `${String(y).padStart(4, '0')}-${m}-${d}`;
}

/**
 * Computes exact whole calendar days between startStr and endStr (end - start) using UTC-noon arithmetic.
 */
export function diffCalendarDays(startStr: string | null | undefined, endStr: string | null | undefined): number {
  const s = parseDateOnly(startStr);
  const e = parseDateOnly(endStr);
  if (!s || !e) return 0;
  const sMs = Date.UTC(s.y, s.m - 1, s.d, 12, 0, 0);
  const eMs = Date.UTC(e.y, e.m - 1, e.d, 12, 0, 0);
  return Math.round((eMs - sMs) / 86400000);
}

/**
 * Formats a date input as a timezone-neutral ISO local string (`YYYY-MM-DDT00:00:00` or `YYYY-MM-DDTHH:mm:00`)
 * for ASP.NET Core DateTime model binding, never shifting dates via `.toISOString()`.
 */
export function toDateOnlyIso(
  dateInput: string | Date | null | undefined,
  explicitTime?: string | null
): string | null {
  if (!dateInput) return null;
  const datePart = extractDateStr(dateInput);
  if (!datePart) return null;

  if (explicitTime) {
    const tMatch = String(explicitTime).trim().match(/^(\d{1,2}):(\d{2})(?::(\d{2}))?/);
    if (tMatch) {
      const hh = tMatch[1].padStart(2, '0');
      const mm = tMatch[2].padStart(2, '0');
      const ss = (tMatch[3] || '00').padStart(2, '0');
      return `${datePart}T${hh}:${mm}:${ss}`;
    }
  }

  if (typeof dateInput === 'string') {
    const embeddedTime = dateInput.match(/T(\d{2}:\d{2})(?::(\d{2}))?/);
    if (embeddedTime) {
      return `${datePart}T${embeddedTime[1]}:${embeddedTime[2] || '00'}`;
    }
  }

  return `${datePart}T00:00:00`;
}
