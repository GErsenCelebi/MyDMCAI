/**
 * Shared Numeric Input Utilities (Fix #82 / Issue #118 / GAP-12).
 *
 * Prevents sticky leading-zero artifacts when users clear a numeric field that
 * defaults to `0` and type a new value (e.g. typing `33` into `0` yields `'33'`,
 * never `'033'`), while preserving valid intermediate keyboard states such as
 * `''`, `'-'`, `'0'`, `'-0'`, `'0.'`, and `'0.25'`.
 */

export function sanitizeNumericInput(raw: string, allowDecimal: boolean = true): string {
  if (raw === null || raw === undefined) return '';

  // Normalize whitespace and comma decimal separator when decimals are allowed
  let cleaned = String(raw).trim();
  if (cleaned === '') return '';

  if (allowDecimal) {
    cleaned = cleaned.replace(/,/g, '.');
  }

  // Preserve optional leading minus sign
  const isNegative = cleaned.startsWith('-');
  let body = isNegative ? cleaned.slice(1) : cleaned;

  if (allowDecimal) {
    // Keep only digits and the first decimal point
    body = body.replace(/[^0-9.]/g, '');
    const firstDot = body.indexOf('.');
    if (firstDot !== -1) {
      const intPart = body.slice(0, firstDot);
      const fracPart = body.slice(firstDot + 1).replace(/\./g, '');
      // Strip redundant leading zeros on integer part (keep single '0' before '.')
      const normalizedInt = intPart === '' ? '0' : intPart.replace(/^0+(?=\d)/, '');
      return `${isNegative ? '-' : ''}${normalizedInt}.${fracPart}`;
    }
  } else {
    body = body.replace(/[^0-9]/g, '');
  }

  if (body === '') {
    return isNegative ? '-' : '';
  }

  // Strip leading zeros when followed by another digit ('033' -> '33', '00' -> '0')
  const normalized = body.replace(/^0+(?=\d)/, '');
  return `${isNegative ? '-' : ''}${normalized}`;
}

/**
 * Safely parses a numeric string or number into a finite JS number,
 * returning `fallback` (default `0`) for empty, partial (`'-'`, `'.'`), or invalid values.
 */
export function parseSafeNumber(raw: string | number | null | undefined, fallback: number = 0): number {
  if (typeof raw === 'number') {
    return Number.isFinite(raw) ? raw : fallback;
  }
  if (raw === null || raw === undefined) {
    return fallback;
  }
  const trimmed = String(raw).trim().replace(/,/g, '.');
  if (trimmed === '' || trimmed === '-' || trimmed === '.' || trimmed === '-.') {
    return fallback;
  }
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : fallback;
}
