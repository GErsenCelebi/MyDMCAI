using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Workflows
{
    public static class TourTaskDeadlineCalculator
    {
        public static DateTime CalculateDueUtc(
            string ruleType, int offsetValue, DateTime transitionTimestampUtc, DateTime tourStartDate, DateTime tourEndDate)
        {
            return (ruleType ?? "HoursAfterStatusChange").Trim() switch
            {
                "HoursAfterStatusChange" => transitionTimestampUtc.AddHours(offsetValue),
                "DaysAfterStatusChange" => transitionTimestampUtc.AddDays(offsetValue),
                "DaysBeforeArrival" => DateTime.SpecifyKind(tourStartDate.Date, DateTimeKind.Utc).AddDays(-Math.Abs(offsetValue)),
                "DaysAfterReturn" => DateTime.SpecifyKind(tourEndDate.Date, DateTimeKind.Utc).AddDays(Math.Abs(offsetValue)),
                _ => transitionTimestampUtc.AddHours(Math.Max(1, offsetValue))
            };
        }
    }

    /// <summary>
    /// Hooks into Sprint M5 WorkflowStateMachineEngine post-transition outbox to idempotently spawn role tasks.
    /// </summary>
    public class TourStatusChangedTaskAssignmentHandler : IPostTransitionOutboxHandler
    {
        private readonly MyDmcDbContext _db;

        public TourStatusChangedTaskAssignmentHandler(MyDmcDbContext db)
        {
            _db = db;
        }

        public async Task<int> HandleTransitionAsync(TransitionOutboxContext context, CancellationToken ct = default)
        {
            if (!string.Equals(context.EntityType, "Tour", StringComparison.OrdinalIgnoreCase)) return 0;

            var templates = await _db.TourPhaseTaskTemplates
                .Where(t => t.IsActive && t.TourStatusCode.ToUpper() == context.ToCode.ToUpper())
                .OrderBy(t => t.SortOrder)
                .ToListAsync(ct);

            if (templates.Count == 0) return 0;

            var tour = await _db.Tours.AsNoTracking()
                .Include(t => t.TourServices)
                .FirstOrDefaultAsync(t => t.Id == context.EntityId, ct);
            if (tour == null) return 0;

            var existingTemplateIds = await _db.TourTaskInstances.AsNoTracking()
                .Where(i => i.TourId == tour.Id && i.TourStatusCode == context.ToCode && i.TemplateId != null && i.Status != "Skipped")
                .Select(i => i.TemplateId!.Value)
                .ToListAsync(ct);
            var existingSet = existingTemplateIds.ToHashSet();

            // Resolve Guide user if strategy == TourAssignedGuide
            int? assignedGuideUserId = null;
            var guideId = tour.TourServices.FirstOrDefault(s => s.GuideId.HasValue)?.GuideId;
            if (guideId.HasValue)
            {
                var guide = await _db.Guides.AsNoTracking().FirstOrDefaultAsync(g => g.Id == guideId.Value, ct);
                if (guide != null && !string.IsNullOrWhiteSpace(guide.Name))
                {
                    assignedGuideUserId = await _db.Users.AsNoTracking()
                        .Where(u => u.Name.ToLower() == guide.Name.ToLower() && u.IsActive)
                        .Select(u => (int?)u.Id)
                        .FirstOrDefaultAsync(ct);
                }
            }

            int spawned = 0;
            foreach (var tpl in templates)
            {
                if (existingSet.Contains(tpl.Id)) continue; // Idempotency guard against status bounce

                var due = TourTaskDeadlineCalculator.CalculateDueUtc(
                    tpl.DeadlineRuleType, tpl.DeadlineOffsetValue, context.TransitionTimestampUtc, tour.ArrivalDate, tour.EndDate);

                int? assigneeId = tpl.AssignmentStrategy switch
                {
                    "TourAssignedGuide" => assignedGuideUserId,
                    _ => null // RoleQueue sits unclaimed until claimed by a matching role user
                };

                _db.TourTaskInstances.Add(new TourTaskInstance
                {
                    TenantId = context.TenantId,
                    TourId = tour.Id,
                    ProjectId = tour.ProjectId,
                    TemplateId = tpl.Id,
                    TourStatusCode = context.ToCode,
                    Title = tpl.Title,
                    Description = tpl.Description,
                    AssignedRoleKey = tpl.AssignedRoleKey,
                    AssignedUserId = assigneeId,
                    Status = "Open",
                    Priority = tpl.Priority,
                    OriginalDueAtUtc = due,
                    DueAtUtc = due,
                    IsDeadlineEditable = tpl.IsDeadlineEditable,
                    IsMandatoryForNextTransition = tpl.IsMandatoryForNextTransition,
                    TransitionCorrelationId = context.CorrelationId,
                    CreatedAtUtc = context.TransitionTimestampUtc,
                    UpdatedAtUtc = context.TransitionTimestampUtc
                });
                spawned++;
            }

            if (spawned > 0) await _db.SaveChangesAsync(ct);
            return spawned;
        }
    }

    /// <summary>
    /// Sprint M5 composable guard plugin: blocks advancing when mandatory phase tasks remain incomplete.
    /// </summary>
    public class MandatoryPhaseTasksTransitionGuard : IWorkflowTransitionGuard
    {
        private readonly MyDmcDbContext _db;

        public MandatoryPhaseTasksTransitionGuard(MyDmcDbContext db)
        {
            _db = db;
        }

        public string GuardType => "ALL_MANDATORY_PHASE_TASKS_COMPLETED";

        public async Task<TransitionBlockerDto?> EvaluateAsync(
            int tenantId, string entityType, int entityId, string fromCode, string toCode, WorkflowGuardDto guard, CancellationToken ct = default)
        {
            if (!string.Equals(entityType, "Tour", StringComparison.OrdinalIgnoreCase)) return null;
            if (guard.Required == false) return null;

            var openMandatory = await _db.TourTaskInstances.AsNoTracking()
                .Where(t => t.TourId == entityId &&
                            t.TourStatusCode == fromCode &&
                            t.IsMandatoryForNextTransition &&
                            t.Status != "Completed" &&
                            t.Status != "Skipped")
                .Select(t => $"#{t.Id}: {t.Title}")
                .ToListAsync(ct);

            if (openMandatory.Count == 0) return null;

            return new TransitionBlockerDto(
                GuardType,
                "MANDATORY_PHASE_TASKS_OPEN",
                $"Complete {openMandatory.Count} mandatory phase task(s) before transitioning {fromCode} -> {toCode}.",
                openMandatory);
        }
    }

    public sealed record PersonalTaskSummaryKpis(
        int TotalOpen,
        int OverdueCount,
        int DueTodayCount,
        int DueNext7DaysCount,
        int BlockedCount,
        int UnclaimedRoleQueueCount,
        int CompletedLast7DaysCount);

    public sealed record PersonalTaskItemDto(
        int Id,
        int TourId,
        string TourCode,
        string Destination,
        int ProjectId,
        string TourStatusCode,
        string Title,
        string Description,
        string AssignedRoleKey,
        int? AssignedUserId,
        string Status,
        string Priority,
        DateTime OriginalDueAtUtc,
        DateTime DueAtUtc,
        bool IsOverdue,
        bool IsDeadlineEditable,
        bool IsMandatoryForNextTransition,
        string? DeadlineOverrideReason,
        string DeepLinkUrl);

    public sealed record PersonalTaskDashboardDto(
        int UserId,
        string Role,
        string Scope,
        PersonalTaskSummaryKpis SummaryKpis,
        IReadOnlyList<PersonalTaskItemDto> MyAssignedTasks,
        IReadOnlyList<PersonalTaskItemDto> MyRoleQueueTasks,
        IReadOnlyList<PersonalTaskItemDto> TeamOversightTasks);

    public interface IPersonalTaskDashboardService
    {
        Task<(bool Allowed, PersonalTaskDashboardDto? Data)> BuildDashboardAsync(
            int tenantId, int userId, string role, string scope = "mine", string? urgency = null, string? search = null, CancellationToken ct = default);
    }

    public class PersonalTaskDashboardService : IPersonalTaskDashboardService
    {
        private readonly MyDmcDbContext _db;

        public PersonalTaskDashboardService(MyDmcDbContext db)
        {
            _db = db;
        }

        public async Task<(bool Allowed, PersonalTaskDashboardDto? Data)> BuildDashboardAsync(
            int tenantId, int userId, string role, string scope = "mine", string? urgency = null, string? search = null, CancellationToken ct = default)
        {
            var normalizedScope = (scope ?? "mine").Trim().ToLowerInvariant();
            bool isManagerOrAdmin = role is "Administrator" or "SuperAdmin" or "OperationsManager" or "Manager";

            if (normalizedScope == "team" && !isManagerOrAdmin)
            {
                return (false, null);
            }

            var now = DateTime.UtcNow;
            var todayEnd = now.Date.AddDays(1);
            var weekEnd = now.Date.AddDays(7);
            var sevenDaysAgo = now.AddDays(-7);

            // Load tours lookup for context enrichment
            var tours = await _db.Tours.AsNoTracking()
                .Select(t => new { t.Id, t.TourCode, t.Destination, t.ProjectId })
                .ToDictionaryAsync(t => t.Id, ct);

            // For Guide role: strictly scope to assigned guide's tours or directly assigned tasks
            HashSet<int>? guideTourIds = null;
            if (string.Equals(role, "Guide", StringComparison.OrdinalIgnoreCase))
            {
                var userName = await _db.Users.AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.Name)
                    .FirstOrDefaultAsync(ct);

                var guideId = !string.IsNullOrWhiteSpace(userName)
                    ? await _db.Guides.AsNoTracking()
                        .Where(g => g.Name.ToLower() == userName.ToLower())
                        .Select(g => (int?)g.Id)
                        .FirstOrDefaultAsync(ct)
                    : null;

                if (guideId.HasValue)
                {
                    var ids = await _db.TourServices.AsNoTracking()
                        .Where(s => s.GuideId == guideId.Value)
                        .Select(s => s.TourId)
                        .Distinct()
                        .ToListAsync(ct);
                    guideTourIds = ids.ToHashSet();
                }
                else
                {
                    guideTourIds = new HashSet<int>();
                }
            }

            var allRows = await _db.TourTaskInstances.AsNoTracking()
                .OrderBy(t => t.DueAtUtc)
                .ToListAsync(ct);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLowerInvariant();
                allRows = allRows.Where(t =>
                    t.Title.ToLowerInvariant().Contains(s) ||
                    (tours.TryGetValue(t.TourId, out var tr) && (tr.TourCode.ToLowerInvariant().Contains(s) || tr.Destination.ToLowerInvariant().Contains(s)))).ToList();
            }

            PersonalTaskItemDto ToDto(TourTaskInstance t)
            {
                tours.TryGetValue(t.TourId, out var tr);
                bool overdue = t.Status != "Completed" && t.Status != "Skipped" && t.DueAtUtc < now;
                return new PersonalTaskItemDto(
                    t.Id, t.TourId, tr?.TourCode ?? $"T-{t.TourId}", tr?.Destination ?? "",
                    t.ProjectId, t.TourStatusCode, t.Title, t.Description,
                    t.AssignedRoleKey, t.AssignedUserId, t.Status, t.Priority,
                    t.OriginalDueAtUtc, t.DueAtUtc, overdue, t.IsDeadlineEditable,
                    t.IsMandatoryForNextTransition, t.DeadlineOverrideReason,
                    $"/projects/{t.ProjectId}/tours/{t.TourId}?tab=tasks");
            }

            var myAssigned = allRows
                .Where(t => t.AssignedUserId == userId)
                .ToList();

            var myQueue = allRows
                .Where(t => t.AssignedUserId == null &&
                            t.Status != "Completed" &&
                            t.Status != "Skipped" &&
                            string.Equals(t.AssignedRoleKey, role, StringComparison.OrdinalIgnoreCase))
                .Where(t => guideTourIds == null || guideTourIds.Contains(t.TourId))
                .ToList();

            var teamOversight = isManagerOrAdmin
                ? allRows.Where(t => t.Status != "Skipped").ToList()
                : new List<TourTaskInstance>();

            // Urgency filter applied to returned lists
            bool MatchesUrgency(TourTaskInstance t) => (urgency ?? "all").ToLowerInvariant() switch
            {
                "overdue" => t.Status != "Completed" && t.DueAtUtc < now,
                "today" => t.Status != "Completed" && t.DueAtUtc >= now && t.DueAtUtc < todayEnd,
                "week" => t.Status != "Completed" && t.DueAtUtc >= now && t.DueAtUtc <= weekEnd,
                _ => true
            };

            var relevantForKpi = myAssigned.Concat(myQueue).GroupBy(t => t.Id).Select(g => g.First()).ToList();
            var kpis = new PersonalTaskSummaryKpis(
                TotalOpen: relevantForKpi.Count(t => t.Status is "Open" or "InProgress" or "Blocked"),
                OverdueCount: relevantForKpi.Count(t => t.Status != "Completed" && t.Status != "Skipped" && t.DueAtUtc < now),
                DueTodayCount: relevantForKpi.Count(t => t.Status != "Completed" && t.DueAtUtc >= now && t.DueAtUtc < todayEnd),
                DueNext7DaysCount: relevantForKpi.Count(t => t.Status != "Completed" && t.DueAtUtc >= now && t.DueAtUtc <= weekEnd),
                BlockedCount: relevantForKpi.Count(t => t.Status == "Blocked"),
                UnclaimedRoleQueueCount: myQueue.Count,
                CompletedLast7DaysCount: relevantForKpi.Count(t => t.Status == "Completed" && t.CompletedAtUtc >= sevenDaysAgo));

            return (true, new PersonalTaskDashboardDto(
                userId, role, normalizedScope, kpis,
                myAssigned.Where(MatchesUrgency).Select(ToDto).ToList(),
                myQueue.Where(MatchesUrgency).Select(ToDto).ToList(),
                teamOversight.Where(MatchesUrgency).Select(ToDto).ToList()));
        }
    }
}
