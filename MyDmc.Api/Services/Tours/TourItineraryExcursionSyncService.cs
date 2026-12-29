using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Tours
{
    public sealed record ScheduleExcursionRequest(
        int DayNumber,
        DateTime? ScheduledDate = null,
        string? TimeSlotType = null, // DayTrip | NightProgramme
        int? ExcursionId = null,
        int? ExcursionPackageId = null,
        string? ExcursionName = null);

    public sealed record OperatingDaySlotDto(
        int DayNumber,
        string DateIso,
        string DisplayLabel,
        string OvernightCity,
        string RouteSegment,
        bool DayTripOccupied,
        string? DayTripName,
        int? DayTripScheduleId,
        bool NightProgrammeOccupied,
        string? NightProgrammeName,
        int? NightProgrammeScheduleId);

    public sealed record ScheduleExcursionResult(
        bool Success,
        int StatusCode,
        string? ErrorCode,
        string? ErrorMessage,
        TourExcursionSchedule? Schedule = null,
        string? ConflictingExcursionName = null);

    public interface ITourItineraryExcursionSyncService
    {
        string ClassifyTimeSlotType(Excursion? exc, string? explicitSlot, string? fallbackText = null);
        Task<int> SyncItineraryExcursionsToSchedulesAsync(int tourId, CancellationToken ct = default);
        Task<List<OperatingDaySlotDto>> GetOperatingDaysAsync(int tourId, CancellationToken ct = default);
        Task<List<TourExcursionSchedule>> GetSchedulesAsync(int tourId, CancellationToken ct = default);
        Task<ScheduleExcursionResult> ScheduleExcursionAsync(int tourId, ScheduleExcursionRequest req, string actorEmail, CancellationToken ct = default);
        Task<bool> RemoveScheduleAsync(int tourId, int scheduleId, CancellationToken ct = default);
    }

    /// <summary>
    /// Sprint M12B (#85): Bi-Directional Guide Excursion Sales &lt;=&gt; Operating Itinerary Day-Slot Sync.
    /// Enforces max 1 DayTrip + max 1 NightProgramme per tour operating day (HTTP 409 ExcursionSlotClash).
    /// </summary>
    public class TourItineraryExcursionSyncService : ITourItineraryExcursionSyncService
    {
        private readonly MyDmcDbContext _db;

        private static readonly Regex NightKeywordsRegex = new(
            @"(night|dinner|evening|sunset|cruising|gece|\bgec\.|ortacag|ortaçağ|cigan|çigan|folklor|aksam|akşam|gala|cabaret|show|illuminated|dinner cruise)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public TourItineraryExcursionSyncService(MyDmcDbContext db)
        {
            _db = db;
        }

        public string ClassifyTimeSlotType(Excursion? exc, string? explicitSlot, string? fallbackText = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitSlot))
            {
                var norm = explicitSlot.Trim();
                if (norm.Equals("NightProgramme", StringComparison.OrdinalIgnoreCase) ||
                    norm.Equals("Night", StringComparison.OrdinalIgnoreCase))
                    return "NightProgramme";
                if (norm.Equals("DayTrip", StringComparison.OrdinalIgnoreCase) ||
                    norm.Equals("Day", StringComparison.OrdinalIgnoreCase))
                    return "DayTrip";
            }

            if (exc != null && !string.IsNullOrWhiteSpace(exc.TimeSlotType) &&
                exc.TimeSlotType.Equals("NightProgramme", StringComparison.OrdinalIgnoreCase))
            {
                return "NightProgramme";
            }

            var text = $"{exc?.Name} {exc?.Type} {fallbackText}";
            if (NightKeywordsRegex.IsMatch(text)) return "NightProgramme";
            return "DayTrip";
        }

        private static int ComputeTotalTourDays(Tour tour)
        {
            var start = tour.ArrivalDate.Date;
            var end = tour.EndDate.Date;
            if (end < start) return 1;
            return Math.Clamp((int)(end - start).TotalDays + 1, 1, 60);
        }

        public async Task<int> SyncItineraryExcursionsToSchedulesAsync(int tourId, CancellationToken ct = default)
        {
            var tour = await _db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return 0;

            var totalDays = ComputeTotalTourDays(tour);
            var start = tour.ArrivalDate.Date;
            var end = tour.EndDate.Date < start ? start : tour.EndDate.Date;

            var excServices = await _db.TourServices.AsNoTracking()
                .Where(s => s.TourId == tourId &&
                            (s.ServiceCategoryId == 6 || s.ExcursionId.HasValue || s.ExcursionPackageId.HasValue) &&
                            s.ServiceDate.HasValue)
                .ToListAsync(ct);

            if (excServices.Count == 0) return 0;

            var existingSchedules = await _db.TourExcursionSchedules
                .Where(s => s.TourId == tourId)
                .ToListAsync(ct);

            var excIds = excServices.Where(s => s.ExcursionId.HasValue).Select(s => s.ExcursionId!.Value).Distinct().ToList();
            var excMap = excIds.Count > 0
                ? await _db.Excursions.AsNoTracking().Where(e => excIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct)
                : new Dictionary<int, Excursion>();

            int added = 0;
            foreach (var svc in excServices)
            {
                var svcDate = svc.ServiceDate!.Value.Date;
                if (svcDate < start || svcDate > end) continue;
                var dayNum = (int)(svcDate - start).TotalDays + 1;
                if (dayNum < 1 || dayNum > totalDays) continue;

                excMap.TryGetValue(svc.ExcursionId ?? -1, out var exc);
                var slot = ClassifyTimeSlotType(exc, svc.TimeOfDay, svc.Description);

                var alreadyHasSlot = existingSchedules.Any(sc => sc.DayNumber == dayNum &&
                    sc.TimeSlotType.Equals(slot, StringComparison.OrdinalIgnoreCase));
                if (alreadyHasSlot) continue;

                var schedule = new TourExcursionSchedule
                {
                    TenantId = tour.TenantId,
                    TourId = tourId,
                    DayNumber = dayNum,
                    ScheduledDate = svcDate,
                    TimeSlotType = slot,
                    ExcursionId = svc.ExcursionId,
                    ExcursionPackageId = svc.ExcursionPackageId,
                    ExcursionName = exc?.Name ?? svc.Description,
                    Source = "Itinerary",
                    UpdatedBy = "ItinerarySync",
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.TourExcursionSchedules.Add(schedule);
                existingSchedules.Add(schedule);
                added++;
            }

            if (added > 0) await _db.SaveChangesAsync(ct);
            return added;
        }

        public async Task<List<TourExcursionSchedule>> GetSchedulesAsync(int tourId, CancellationToken ct = default) =>
            await _db.TourExcursionSchedules.AsNoTracking()
                .Where(s => s.TourId == tourId)
                .OrderBy(s => s.DayNumber)
                .ThenBy(s => s.TimeSlotType)
                .ToListAsync(ct);

        public async Task<List<OperatingDaySlotDto>> GetOperatingDaysAsync(int tourId, CancellationToken ct = default)
        {
            var tour = await _db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return new List<OperatingDaySlotDto>();

            var totalDays = ComputeTotalTourDays(tour);
            var start = tour.ArrivalDate.Date;

            var plans = await _db.TourDailyPlans.AsNoTracking()
                .Where(p => p.TourId == tourId)
                .ToListAsync(ct);

            var schedules = await _db.TourExcursionSchedules.AsNoTracking()
                .Where(s => s.TourId == tourId)
                .ToListAsync(ct);

            var result = new List<OperatingDaySlotDto>(totalDays);
            for (int d = 1; d <= totalDays; d++)
            {
                var date = start.AddDays(d - 1);
                var plan = plans.FirstOrDefault(p => p.DayNumber == d);
                var daySlot = schedules.FirstOrDefault(s => s.DayNumber == d && s.TimeSlotType.Equals("DayTrip", StringComparison.OrdinalIgnoreCase));
                var nightSlot = schedules.FirstOrDefault(s => s.DayNumber == d && s.TimeSlotType.Equals("NightProgramme", StringComparison.OrdinalIgnoreCase));

                result.Add(new OperatingDaySlotDto(
                    DayNumber: d,
                    DateIso: date.ToString("yyyy-MM-dd"),
                    DisplayLabel: $"Day {d} · {date:dd MMM}",
                    OvernightCity: plan?.OvernightCity ?? (tour.Destination ?? string.Empty),
                    RouteSegment: plan?.RouteSegment ?? string.Empty,
                    DayTripOccupied: daySlot != null,
                    DayTripName: daySlot?.ExcursionName,
                    DayTripScheduleId: daySlot?.Id,
                    NightProgrammeOccupied: nightSlot != null,
                    NightProgrammeName: nightSlot?.ExcursionName,
                    NightProgrammeScheduleId: nightSlot?.Id));
            }
            return result;
        }

        public async Task<ScheduleExcursionResult> ScheduleExcursionAsync(
            int tourId,
            ScheduleExcursionRequest req,
            string actorEmail,
            CancellationToken ct = default)
        {
            var tour = await _db.Tours.FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null)
                return new ScheduleExcursionResult(false, 404, "TourNotFound", $"Tour #{tourId} not found.");

            if (!req.ExcursionId.HasValue && !req.ExcursionPackageId.HasValue)
                return new ScheduleExcursionResult(false, 400, "MissingExcursion", "Either ExcursionId or ExcursionPackageId is required.");

            var totalDays = ComputeTotalTourDays(tour);
            var start = tour.ArrivalDate.Date;
            var end = tour.EndDate.Date < start ? start : tour.EndDate.Date;

            var dayNum = req.DayNumber;
            DateTime scheduledDate;
            if (req.ScheduledDate.HasValue)
            {
                scheduledDate = req.ScheduledDate.Value.Date;
                if (scheduledDate < start || scheduledDate > end)
                    return new ScheduleExcursionResult(false, 400, "OutOfTourDateRange",
                        $"Scheduled date {scheduledDate:yyyy-MM-dd} is outside tour dates ({start:yyyy-MM-dd} to {end:yyyy-MM-dd}).");
                dayNum = (int)(scheduledDate - start).TotalDays + 1;
            }
            else
            {
                if (dayNum < 1 || dayNum > totalDays)
                    return new ScheduleExcursionResult(false, 400, "OutOfTourDateRange",
                        $"Day {dayNum} is outside tour operating days (1 to {totalDays}).");
                scheduledDate = start.AddDays(dayNum - 1);
            }

            Excursion? exc = null;
            string excName = req.ExcursionName ?? string.Empty;
            if (req.ExcursionId.HasValue)
            {
                exc = await _db.Excursions.AsNoTracking().FirstOrDefaultAsync(e => e.Id == req.ExcursionId.Value, ct);
                if (exc != null && string.IsNullOrWhiteSpace(excName)) excName = exc.Name;
            }
            if (string.IsNullOrWhiteSpace(excName) && req.ExcursionPackageId.HasValue)
            {
                var pkg = await _db.ExcursionPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.ExcursionPackageId.Value, ct);
                excName = pkg?.Name ?? $"Package #{req.ExcursionPackageId.Value}";
            }
            if (string.IsNullOrWhiteSpace(excName)) excName = $"Excursion #{req.ExcursionId}";

            var slotType = ClassifyTimeSlotType(exc, req.TimeSlotType, excName);

            // Check Daily Slot Clash Guard (max 1 DayTrip + max 1 NightProgramme per DayNumber)
            var conflict = await _db.TourExcursionSchedules
                .FirstOrDefaultAsync(s => s.TourId == tourId && s.DayNumber == dayNum && s.TimeSlotType == slotType, ct);

            var isSameExcursion = conflict != null &&
                ((req.ExcursionId.HasValue && conflict.ExcursionId == req.ExcursionId) ||
                 (req.ExcursionPackageId.HasValue && conflict.ExcursionPackageId == req.ExcursionPackageId));

            if (conflict != null && !isSameExcursion)
            {
                return new ScheduleExcursionResult(
                    Success: false,
                    StatusCode: 409,
                    ErrorCode: "ExcursionSlotClash",
                    ErrorMessage: $"Day {dayNum} already has a {slotType} scheduled ('{conflict.ExcursionName}'). Move it or pick a different day/slot.",
                    ConflictingExcursionName: conflict.ExcursionName);
            }

            // If same excursion was previously scheduled on another day, move it cleanly
            var previousRows = await _db.TourExcursionSchedules
                .Where(s => s.TourId == tourId &&
                            ((req.ExcursionId.HasValue && s.ExcursionId == req.ExcursionId) ||
                             (req.ExcursionPackageId.HasValue && s.ExcursionPackageId == req.ExcursionPackageId)))
                .ToListAsync(ct);

            foreach (var prev in previousRows.Where(p => conflict == null || p.Id != conflict.Id))
            {
                _db.TourExcursionSchedules.Remove(prev);
            }

            TourExcursionSchedule saved;
            if (conflict != null && isSameExcursion)
            {
                conflict.ScheduledDate = scheduledDate;
                conflict.ExcursionName = excName;
                conflict.Source = "SalesPortal";
                conflict.UpdatedBy = actorEmail;
                conflict.UpdatedAtUtc = DateTime.UtcNow;
                saved = conflict;
            }
            else
            {
                saved = new TourExcursionSchedule
                {
                    TenantId = tour.TenantId,
                    TourId = tourId,
                    DayNumber = dayNum,
                    ScheduledDate = scheduledDate,
                    TimeSlotType = slotType,
                    ExcursionId = req.ExcursionId,
                    ExcursionPackageId = req.ExcursionPackageId,
                    ExcursionName = excName,
                    Source = "SalesPortal",
                    UpdatedBy = actorEmail,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.TourExcursionSchedules.Add(saved);
            }

            // 2-Way Sync: Update Tour.SelectedExcursionIdsJson / SelectedPackageIdsJson
            if (req.ExcursionId.HasValue)
            {
                var ids = ParseIdSet(tour.SelectedExcursionIdsJson);
                ids.Add(req.ExcursionId.Value);
                tour.SelectedExcursionIdsJson = JsonSerializer.Serialize(ids.OrderBy(i => i).ToList());
            }
            if (req.ExcursionPackageId.HasValue)
            {
                var ids = ParseIdSet(tour.SelectedPackageIdsJson);
                ids.Add(req.ExcursionPackageId.Value);
                tour.SelectedPackageIdsJson = JsonSerializer.Serialize(ids.OrderBy(i => i).ToList());
            }

            // 2-Way Sync: Reflect on TourDailyPlans (Calendar / Itinerary)
            var plan = await _db.TourDailyPlans.FirstOrDefaultAsync(p => p.TourId == tourId && p.DayNumber == dayNum, ct);
            var tag = slotType == "NightProgramme" ? $"🌙 {excName}" : $"☀️ {excName}";
            if (plan == null)
            {
                _db.TourDailyPlans.Add(new TourDailyPlan
                {
                    TenantId = tour.TenantId,
                    TourId = tourId,
                    DayNumber = dayNum,
                    PlanDate = scheduledDate,
                    RouteSegment = tour.Destination ?? $"Day {dayNum}",
                    OvernightCity = tour.Destination ?? string.Empty,
                    ProgramContent = tag,
                    ActivityType = slotType == "NightProgramme" ? "Evening Programme" : "Excursion",
                    MatchMode = "Manual",
                    IsManuallyEdited = true,
                    UpdatedBy = actorEmail,
                    UpdatedAtUtc = DateTime.UtcNow
                });
            }
            else if (!(plan.ProgramContent ?? string.Empty).Contains(excName, StringComparison.OrdinalIgnoreCase))
            {
                plan.ProgramContent = string.IsNullOrWhiteSpace(plan.ProgramContent)
                    ? tag
                    : $"{plan.ProgramContent}\n{tag}";
                plan.IsManuallyEdited = true;
                plan.UpdatedBy = actorEmail;
                plan.UpdatedAtUtc = DateTime.UtcNow;
            }

            // 2-Way Sync: Mirror date & TimeOfDay onto matching Category-6 TourServices
            var matchingServices = await _db.TourServices
                .Where(s => s.TourId == tourId &&
                            ((req.ExcursionId.HasValue && s.ExcursionId == req.ExcursionId) ||
                             (req.ExcursionPackageId.HasValue && s.ExcursionPackageId == req.ExcursionPackageId)))
                .ToListAsync(ct);

            foreach (var ms in matchingServices)
            {
                ms.ServiceDate = scheduledDate;
                ms.StartDate = scheduledDate;
                ms.EndDate = scheduledDate;
                ms.ServiceEndDate = scheduledDate;
                ms.TimeOfDay = slotType == "NightProgramme" ? "Night" : "Day";
            }

            await _db.SaveChangesAsync(ct);
            return new ScheduleExcursionResult(true, 200, null, null, saved);
        }

        public async Task<bool> RemoveScheduleAsync(int tourId, int scheduleId, CancellationToken ct = default)
        {
            var row = await _db.TourExcursionSchedules.FirstOrDefaultAsync(s => s.TourId == tourId && s.Id == scheduleId, ct);
            if (row == null) return false;
            _db.TourExcursionSchedules.Remove(row);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        private static HashSet<int> ParseIdSet(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new HashSet<int>();
            try
            {
                return (JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>()).Where(i => i > 0).ToHashSet();
            }
            catch
            {
                return new HashSet<int>();
            }
        }
    }
}
