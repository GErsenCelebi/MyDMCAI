export const COMPLETED_TOUR_STATUS_ID = 5;
export const CANCELLED_TOUR_STATUS_ID = 6;
export const DEFAULT_COMPLETED_RETENTION_DAYS = 30;

export interface RetentionAwareTour {
  id: number;
  tourStatusId: number;
  endDate?: string | null;
  arrivalDate?: string | null;
  startDate?: string | null;
  isArchived?: boolean;
  tourStatus?: { id?: number; name?: string } | null;
}

export function isArchivableStatus(statusId?: number, statusName?: string): boolean {
  if (statusId === COMPLETED_TOUR_STATUS_ID || statusId === CANCELLED_TOUR_STATUS_ID) {
    return true;
  }
  const normalized = (statusName || '').trim().toLowerCase();
  return normalized === 'completed' || normalized === 'cancelled' || normalized === 'canceled';
}

/**
 * Determines whether a Completed or Cancelled tour is older than `maxAgeDays` (default 30 days)
 * using the canonical date cascade: COALESCE(endDate, arrivalDate, startDate) < now - maxAgeDays.
 */
export function isTourArchivedByAge(
  tour: RetentionAwareTour,
  statusName?: string,
  maxAgeDays: number = DEFAULT_COMPLETED_RETENTION_DAYS,
  nowMs: number = Date.now()
): boolean {
  if (!isArchivableStatus(tour.tourStatusId, statusName || tour.tourStatus?.name)) {
    return false;
  }

  const candidates = [tour.endDate, tour.arrivalDate, tour.startDate];
  for (const raw of candidates) {
    if (!raw) continue;
    const parsed = new Date(raw);
    if (!Number.isNaN(parsed.getTime()) && parsed.getUTCFullYear() >= 2000) {
      const cutoffMs = nowMs - maxAgeDays * 24 * 60 * 60 * 1000;
      return parsed.getTime() < cutoffMs;
    }
  }

  return Boolean(tour.isArchived);
}
