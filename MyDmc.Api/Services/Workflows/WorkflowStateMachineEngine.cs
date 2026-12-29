using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Platform;

namespace MyDmc.Api.Services.Workflows
{
    public sealed record WorkflowStatusNodeDto(
        int Id,
        string Code,
        string Label,
        int OrderIndex,
        string SemanticStage,
        string Color,
        bool Editable,
        bool LocksFinancials,
        bool IncludeInArAp,
        bool IncludeInCalendar);

    public sealed record WorkflowGuardDto(
        string Type,
        IReadOnlyList<string>? Fields = null,
        IReadOnlyList<string>? Services = null,
        decimal? Value = null,
        bool? Required = null);

    public sealed record WorkflowTransitionDto(
        string Entity,
        string From,
        string To,
        IReadOnlyList<string> AllowedRoles,
        IReadOnlyList<WorkflowGuardDto> PreConditionGuards,
        IReadOnlyList<string> PostTransitionEvents);

    public sealed record WorkflowSlaRuleDto(
        string Key,
        string Label,
        int? DaysBeforeArrival,
        int? DaysAfterReturn,
        string Severity);

    public sealed record WorkflowStateMachineDto(
        int TenantId,
        int PublishedVersion,
        IReadOnlyList<WorkflowStatusNodeDto> ProjectStatuses,
        IReadOnlyList<WorkflowStatusNodeDto> TourStatuses,
        IReadOnlyList<WorkflowTransitionDto> Transitions,
        IReadOnlyList<WorkflowSlaRuleDto> SlaWarningRules);

    public sealed record TransitionBlockerDto(
        string GuardType,
        string Code,
        string Message,
        IReadOnlyList<string>? MissingItems = null);

    public sealed record TransitionEvaluationResult(
        bool Allowed,
        string EntityType,
        int EntityId,
        string FromCode,
        string ToCode,
        bool RoleAllowed,
        IReadOnlyList<TransitionBlockerDto> Blockers,
        IReadOnlyList<string> PostTransitionEvents);

    public sealed record TransitionExecutionResult(
        bool Success,
        string Message,
        TransitionEvaluationResult Evaluation,
        int? NewStatusId,
        string? CorrelationId,
        int SpawnedTasksCount = 0);

    public sealed record SlaWarningItemDto(
        int TourId,
        string TourCode,
        string Destination,
        string RuleKey,
        string Label,
        string Severity,
        int DaysOffset,
        DateTime ReferenceDateUtc);

    public sealed record TransitionOutboxContext(
        int TenantId,
        string EntityType,
        int EntityId,
        string FromCode,
        string ToCode,
        string ActorEmail,
        string CorrelationId,
        DateTime TransitionTimestampUtc,
        IReadOnlyList<string> PostTransitionEvents);

    public interface IWorkflowTransitionGuard
    {
        string GuardType { get; }
        Task<TransitionBlockerDto?> EvaluateAsync(
            int tenantId,
            string entityType,
            int entityId,
            string fromCode,
            string toCode,
            WorkflowGuardDto guard,
            CancellationToken ct = default);
    }

    public interface IPostTransitionOutboxHandler
    {
        Task<int> HandleTransitionAsync(TransitionOutboxContext context, CancellationToken ct = default);
    }

    public interface IWorkflowStateMachineEngine
    {
        Task<WorkflowStateMachineDto> GetStateMachineAsync(int tenantId, CancellationToken ct = default);
        Task<TransitionEvaluationResult> EvaluateTransitionAsync(
            int tenantId, string entityType, int entityId, string toStatusCode, string actorRole, CancellationToken ct = default);
        Task<TransitionExecutionResult> ExecuteTransitionAsync(
            int tenantId, string entityType, int entityId, string toStatusCode, string actorRole, string actorEmail, string? actorName = null, CancellationToken ct = default);
        Task<IReadOnlyList<SlaWarningItemDto>> EvaluateSlaWarningsAsync(int tenantId, CancellationToken ct = default);
        string ResolveStatusCode(IReadOnlyList<WorkflowStatusNodeDto> nodes, int statusId, string? statusName);
    }

    public class WorkflowStateMachineEngine : IWorkflowStateMachineEngine
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantConfigurationComposer _composer;
        private readonly IEnumerable<IWorkflowTransitionGuard> _customGuards;
        private readonly IEnumerable<IPostTransitionOutboxHandler> _outboxHandlers;
        private readonly ITenantCapabilityService? _capabilities;
        private readonly IFeatureFlagService? _featureFlags;

        public WorkflowStateMachineEngine(
            MyDmcDbContext db,
            ITenantConfigurationComposer composer,
            IEnumerable<IWorkflowTransitionGuard> customGuards,
            IEnumerable<IPostTransitionOutboxHandler> outboxHandlers,
            ITenantCapabilityService? capabilities = null,
            IFeatureFlagService? featureFlags = null)
        {
            _db = db;
            _composer = composer;
            _customGuards = customGuards;
            _outboxHandlers = outboxHandlers;
            _capabilities = capabilities;
            _featureFlags = featureFlags;
        }

        public async Task<WorkflowStateMachineDto> GetStateMachineAsync(int tenantId, CancellationToken ct = default)
        {
            var cfg = await _composer.GetEffectiveConfigAsync(tenantId, "Workflow", ct);
            using var doc = JsonDocument.Parse(cfg.EffectiveJson);
            var root = doc.RootElement;

            var projectStatuses = ParseStatusNodes(root, "projectStatuses");
            var tourStatuses = ParseStatusNodes(root, "tourStatuses");
            var transitions = ParseTransitions(root);
            var slaRules = ParseSlaRules(root);

            return new WorkflowStateMachineDto(
                tenantId,
                cfg.PublishedVersion,
                projectStatuses,
                tourStatuses,
                transitions,
                slaRules);
        }

        public string ResolveStatusCode(IReadOnlyList<WorkflowStatusNodeDto> nodes, int statusId, string? statusName)
        {
            if (!string.IsNullOrWhiteSpace(statusName))
            {
                var normalized = NormalizeCode(statusName);
                var byCode = nodes.FirstOrDefault(n =>
                    string.Equals(NormalizeCode(n.Code), normalized, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(NormalizeCode(n.Label), normalized, StringComparison.OrdinalIgnoreCase));
                if (byCode != null) return byCode.Code;
            }

            var byId = nodes.FirstOrDefault(n => n.Id == statusId);
            if (byId != null) return byId.Code;

            return nodes.FirstOrDefault()?.Code ?? "DRAFT";
        }

        public async Task<TransitionEvaluationResult> EvaluateTransitionAsync(
            int tenantId, string entityType, int entityId, string toStatusCode, string actorRole, CancellationToken ct = default)
        {
            var sm = await GetStateMachineAsync(tenantId, ct);
            var isTour = string.Equals(entityType, "Tour", StringComparison.OrdinalIgnoreCase);
            var normalizedEntity = isTour ? "Tour" : "Project";
            var targetCode = toStatusCode.Trim().ToUpperInvariant();

            string fromCode;
            Tour? tour = null;
            Project? project = null;

            if (isTour)
            {
                tour = await _db.Tours.AsNoTracking()
                    .Include(t => t.TourStatus)
                    .Include(t => t.TourServices)
                    .Include(t => t.Invoices)
                    .FirstOrDefaultAsync(t => t.Id == entityId, ct);
                if (tour == null)
                {
                    return new TransitionEvaluationResult(false, normalizedEntity, entityId, "UNKNOWN", targetCode, false,
                        new[] { new TransitionBlockerDto("ENTITY", "NOT_FOUND", $"Tour {entityId} not found.") }, Array.Empty<string>());
                }
                fromCode = ResolveStatusCode(sm.TourStatuses, tour.TourStatusId, tour.TourStatus?.Name);
            }
            else
            {
                project = await _db.Projects.AsNoTracking()
                    .Include(p => p.ProjectStatus)
                    .FirstOrDefaultAsync(p => p.Id == entityId, ct);
                if (project == null)
                {
                    return new TransitionEvaluationResult(false, normalizedEntity, entityId, "UNKNOWN", targetCode, false,
                        new[] { new TransitionBlockerDto("ENTITY", "NOT_FOUND", $"Project {entityId} not found.") }, Array.Empty<string>());
                }
                fromCode = ResolveStatusCode(sm.ProjectStatuses, project.ProjectStatusId, project.ProjectStatus?.Name);
            }

            var nodes = isTour ? sm.TourStatuses : sm.ProjectStatuses;
            if (!nodes.Any(n => string.Equals(n.Code, targetCode, StringComparison.OrdinalIgnoreCase)))
            {
                return new TransitionEvaluationResult(false, normalizedEntity, entityId, fromCode, targetCode, false,
                    new[] { new TransitionBlockerDto("STATUS", "INVALID_TARGET_STATUS", $"Status '{targetCode}' is not defined in tenant Workflow JSON.") }, Array.Empty<string>());
            }

            var rule = sm.Transitions.FirstOrDefault(t =>
                string.Equals(t.Entity, normalizedEntity, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.From, fromCode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.To, targetCode, StringComparison.OrdinalIgnoreCase));

            var blockers = new List<TransitionBlockerDto>();
            bool roleAllowed = true;
            IReadOnlyList<string> postEvents = new[] { "WRITE_AUDIT_TRAIL" };

            if (rule != null)
            {
                postEvents = rule.PostTransitionEvents.Count > 0 ? rule.PostTransitionEvents : postEvents;
                if (rule.AllowedRoles.Count > 0 &&
                    !string.Equals(actorRole, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                    !rule.AllowedRoles.Any(r => string.Equals(r, actorRole, StringComparison.OrdinalIgnoreCase)))
                {
                    roleAllowed = false;
                    blockers.Add(new TransitionBlockerDto(
                        "RBAC",
                        "ROLE_NOT_ALLOWED",
                        $"Role '{actorRole}' cannot transition {normalizedEntity} from {fromCode} to {targetCode}. Allowed: {string.Join(", ", rule.AllowedRoles)}."));
                }

                // Built-in + extensible guard evaluation
                Dictionary<int, string>? categoryLookup = null;
                if (isTour && tour != null && rule.PreConditionGuards.Any(g => string.Equals(g.Type, "REQUIRED_SERVICE_TYPES", StringComparison.OrdinalIgnoreCase)))
                {
                    categoryLookup = await _db.ServiceCategories.AsNoTracking()
                        .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
                }

                foreach (var guard in rule.PreConditionGuards)
                {
                    var customGuard = _customGuards.FirstOrDefault(g =>
                        string.Equals(g.GuardType, guard.Type, StringComparison.OrdinalIgnoreCase));
                    if (customGuard != null)
                    {
                        var cb = await customGuard.EvaluateAsync(tenantId, normalizedEntity, entityId, fromCode, targetCode, guard, ct);
                        if (cb != null) blockers.Add(cb);
                        continue;
                    }

                    var b = isTour && tour != null
                        ? EvaluateTourGuard(guard, tour, categoryLookup)
                        : EvaluateProjectGuard(guard, project!);
                    if (b != null) blockers.Add(b);
                }
            }

            return new TransitionEvaluationResult(
                Allowed: roleAllowed && blockers.Count == 0,
                EntityType: normalizedEntity,
                EntityId: entityId,
                FromCode: fromCode,
                ToCode: targetCode,
                RoleAllowed: roleAllowed,
                Blockers: blockers,
                PostTransitionEvents: postEvents);
        }

        public async Task<TransitionExecutionResult> ExecuteTransitionAsync(
            int tenantId, string entityType, int entityId, string toStatusCode, string actorRole, string actorEmail, string? actorName = null, CancellationToken ct = default)
        {
            var eval = await EvaluateTransitionAsync(tenantId, entityType, entityId, toStatusCode, actorRole, ct);
            if (!eval.Allowed)
            {
                return new TransitionExecutionResult(false, "Transition blocked by workflow guards or role policy.", eval, null, null);
            }

            var sm = await GetStateMachineAsync(tenantId, ct);
            var isTour = string.Equals(eval.EntityType, "Tour", StringComparison.OrdinalIgnoreCase);
            var nodes = isTour ? sm.TourStatuses : sm.ProjectStatuses;
            var targetNode = nodes.First(n => string.Equals(n.Code, eval.ToCode, StringComparison.OrdinalIgnoreCase));
            var correlationId = Guid.NewGuid().ToString("N");
            var nowUtc = DateTime.UtcNow;
            int newStatusId;

            if (isTour)
            {
                var tour = await _db.Tours.FirstAsync(t => t.Id == entityId, ct);
                var dbStatus = await _db.TourStatuses
                    .FirstOrDefaultAsync(s => s.Name.ToLower() == targetNode.Label.ToLower() || s.Name.ToLower() == targetNode.Code.ToLower(), ct);
                if (dbStatus == null)
                {
                    dbStatus = new TourStatus { TenantId = tenantId, Name = targetNode.Label, OrderIndex = targetNode.OrderIndex };
                    _db.TourStatuses.Add(dbStatus);
                    await _db.SaveChangesAsync(ct);
                }
                tour.TourStatusId = dbStatus.Id;
                newStatusId = dbStatus.Id;
            }
            else
            {
                var project = await _db.Projects.FirstAsync(p => p.Id == entityId, ct);
                var dbStatus = await _db.ProjectStatuses
                    .FirstOrDefaultAsync(s => s.Name.ToLower() == targetNode.Label.ToLower() || s.Name.ToLower() == targetNode.Code.ToLower(), ct);
                if (dbStatus == null)
                {
                    dbStatus = new ProjectStatus { TenantId = tenantId, Name = targetNode.Label, OrderIndex = targetNode.OrderIndex };
                    _db.ProjectStatuses.Add(dbStatus);
                    await _db.SaveChangesAsync(ct);
                }
                project.ProjectStatusId = dbStatus.Id;
                newStatusId = dbStatus.Id;
            }

            var eventType = isTour ? "TOUR_STATUS_TRANSITIONED" : "PROJECT_STATUS_TRANSITIONED";
            var payloadJson = JsonSerializer.Serialize(new
            {
                entityType = eval.EntityType,
                entityId = eval.EntityId,
                fromCode = eval.FromCode,
                toCode = eval.ToCode,
                actorEmail,
                correlationId,
                postTransitionEvents = eval.PostTransitionEvents
            });

            _db.AuditLogs.Add(new AuditLog
            {
                TenantId = tenantId,
                UserEmail = actorEmail,
                UserName = string.IsNullOrWhiteSpace(actorName) ? actorEmail : actorName,
                UserRole = actorRole,
                Action = "WorkflowTransition",
                EntityName = eval.EntityType,
                EntityId = entityId.ToString(),
                Summary = $"{eval.EntityType} #{entityId} transitioned {eval.FromCode} -> {eval.ToCode}",
                OldValuesJson = JsonSerializer.Serialize(new { statusCode = eval.FromCode }),
                NewValuesJson = JsonSerializer.Serialize(new { statusCode = eval.ToCode, correlationId }),
                Timestamp = nowUtc
            });

            _db.DomainEventOutboxMessages.Add(new DomainEventOutboxMessage
            {
                TenantId = tenantId,
                EventType = eventType,
                AggregateTourId = isTour ? entityId : null,
                CorrelationId = correlationId,
                PayloadJson = payloadJson,
                OccurredOnUtc = nowUtc,
                ProcessedOnUtc = nowUtc,
                Status = "Processed"
            });

            await _db.SaveChangesAsync(ct);

            var outboxCtx = new TransitionOutboxContext(
                tenantId, eval.EntityType, eval.EntityId, eval.FromCode, eval.ToCode,
                actorEmail, correlationId, nowUtc, eval.PostTransitionEvents);

            int spawned = 0;
            foreach (var handler in _outboxHandlers)
            {
                spawned += await handler.HandleTransitionAsync(outboxCtx, ct);
            }

            return new TransitionExecutionResult(true, $"Transitioned {eval.FromCode} -> {eval.ToCode}.", eval, newStatusId, correlationId, spawned);
        }

        public async Task<IReadOnlyList<SlaWarningItemDto>> EvaluateSlaWarningsAsync(int tenantId, CancellationToken ct = default)
        {
            var sm = await GetStateMachineAsync(tenantId, ct);
            var closedCodes = sm.TourStatuses
                .Where(s => s.SemanticStage is "CLOSED" or "CANCELLED")
                .Select(s => s.Code)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var tours = await _db.Tours.AsNoTracking()
                .Include(t => t.TourStatus)
                .Include(t => t.TourServices)
                .ToListAsync(ct);

            var now = DateTime.UtcNow.Date;
            var warnings = new List<SlaWarningItemDto>();

            foreach (var tour in tours)
            {
                var code = ResolveStatusCode(sm.TourStatuses, tour.TourStatusId, tour.TourStatus?.Name);
                if (closedCodes.Contains(code)) continue;

                foreach (var rule in sm.SlaWarningRules)
                {
                    if (rule.DaysBeforeArrival.HasValue)
                    {
                        var daysUntil = (tour.ArrivalDate.Date - now).Days;
                        if (daysUntil >= 0 && daysUntil <= rule.DaysBeforeArrival.Value)
                        {
                            warnings.Add(new SlaWarningItemDto(
                                tour.Id, tour.TourCode, tour.Destination,
                                rule.Key, rule.Label, rule.Severity, daysUntil, tour.ArrivalDate));
                        }
                    }
                    else if (rule.DaysAfterReturn.HasValue)
                    {
                        var daysSince = (now - tour.EndDate.Date).Days;
                        if (daysSince >= 0 && daysSince >= rule.DaysAfterReturn.Value && !tour.AccountingClosed)
                        {
                            warnings.Add(new SlaWarningItemDto(
                                tour.Id, tour.TourCode, tour.Destination,
                                rule.Key, rule.Label, rule.Severity, daysSince, tour.EndDate));
                        }
                    }
                }
            }

            return warnings
                .OrderByDescending(w => string.Equals(w.Severity, "ROSE", StringComparison.OrdinalIgnoreCase))
                .ThenBy(w => w.DaysOffset)
                .ToList();
        }

        private static TransitionBlockerDto? EvaluateTourGuard(
            WorkflowGuardDto guard, Tour tour, Dictionary<int, string>? categoryLookup)
        {
            var type = guard.Type.Trim().ToUpperInvariant();
            switch (type)
            {
                case "REQUIRED_FIELDS":
                {
                    var missing = new List<string>();
                    foreach (var field in guard.Fields ?? Array.Empty<string>())
                    {
                        var ok = field.ToLowerInvariant() switch
                        {
                            "projectid" => tour.ProjectId > 0,
                            "destination" => !string.IsNullOrWhiteSpace(tour.Destination),
                            "arrivaldate" => tour.ArrivalDate > DateTime.MinValue,
                            "enddate" => tour.EndDate >= tour.ArrivalDate && tour.EndDate > DateTime.MinValue,
                            "arrivalflight" => !string.IsNullOrWhiteSpace(tour.ArrivalFlight),
                            "departureflight" => !string.IsNullOrWhiteSpace(tour.DepartureFlight),
                            "tourcode" => !string.IsNullOrWhiteSpace(tour.TourCode),
                            "pax" => tour.Pax > 0,
                            _ => true
                        };
                        if (!ok) missing.Add(field);
                    }
                    return missing.Count == 0 ? null :
                        new TransitionBlockerDto(type, "MISSING_REQUIRED_FIELDS", $"Missing required fields: {string.Join(", ", missing)}.", missing);
                }

                case "REQUIRED_SERVICE_TYPES":
                {
                    var services = tour.TourServices ?? Array.Empty<TourService>();
                    var missing = new List<string>();
                    foreach (var reqSvc in guard.Services ?? Array.Empty<string>())
                    {
                        var found = services.Any(s =>
                        {
                            var catName = categoryLookup != null && categoryLookup.TryGetValue(s.ServiceCategoryId, out var nm) ? nm : string.Empty;
                            return MatchesServiceType(reqSvc, s, catName);
                        });
                        if (!found) missing.Add(reqSvc);
                    }
                    return missing.Count == 0 ? null :
                        new TransitionBlockerDto(type, "MISSING_REQUIRED_SERVICES", $"Missing required service types: {string.Join(", ", missing)}.", missing);
                }

                case "ITINERARY_APPROVED":
                {
                    if (guard.Required == false) return null;
                    return tour.OriginItineraryId.HasValue ? null :
                        new TransitionBlockerDto(type, "ITINERARY_NOT_APPROVED", "An approved origin itinerary must be linked before this transition.");
                }

                case "MIN_PACKAGE_REVENUE":
                {
                    var minVal = guard.Value ?? 0m;
                    var revenue = Math.Max(tour.TotalFee, (tour.TourServices ?? Array.Empty<TourService>()).Where(s => s.IsRevenue == true).Sum(s => s.TotalAmount));
                    return revenue >= minVal ? null :
                        new TransitionBlockerDto(type, "BELOW_MIN_PACKAGE_REVENUE", $"Package revenue ({revenue:F2}) is below minimum threshold ({minVal:F2}).");
                }

                case "MIN_DEPOSIT_SETTLED_PCT":
                {
                    var minPct = guard.Value ?? 0m;
                    if (minPct <= 0) return null;
                    var total = tour.TotalFee > 0 ? tour.TotalFee : (tour.TourServices ?? Array.Empty<TourService>()).Where(s => s.IsRevenue == true).Sum(s => s.TotalAmount);
                    var settled = (tour.Invoices ?? Array.Empty<Invoice>())
                        .Where(i => i.Type == InvoiceType.ClientSalesAR)
                        .Sum(i => i.PaidAmount);
                    var pct = total > 0 ? (settled / total) * 100m : 0m;
                    return pct >= minPct ? null :
                        new TransitionBlockerDto(type, "DEPOSIT_THRESHOLD_NOT_MET", $"Settled deposit ({pct:F1}%) is below required {minPct:F1}%.");
                }

                case "ALL_SUPPLIER_COSTS_RECONCILED":
                {
                    if (guard.Required != true) return null;
                    var bad = (tour.TourServices ?? Array.Empty<TourService>())
                        .Where(s => s.IsRevenue != true && s.TotalAmount < 0)
                        .Select(s => s.Description)
                        .ToList();
                    return bad.Count == 0 ? null :
                        new TransitionBlockerDto(type, "UNRECONCILED_SUPPLIER_COSTS", "Supplier costs require reconciliation before closing.", bad);
                }

                case "ACCOUNTING_CLOSED":
                {
                    if (guard.Required != true) return null;
                    return tour.AccountingClosed ? null :
                        new TransitionBlockerDto(type, "ACCOUNTING_NOT_CLOSED", "Tour accounting period must be closed before this transition.");
                }

                case "ALL_FINANCIAL_ITEMS_SETTLED":
                {
                    var openLines = (tour.TourServices ?? Array.Empty<TourService>())
                        .Where(s => !string.Equals(s.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(s.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase))
                        .Select(s => $"{s.Description} (€{s.TotalAmount:F2})")
                        .ToList();
                    return openLines.Count == 0 ? null :
                        new TransitionBlockerDto(type, "UNSETTLED_FINANCIAL_ITEMS", $"{openLines.Count} financial item(s) remain Open.", openLines);
                }

                default:
                    return null;
            }
        }

        private static TransitionBlockerDto? EvaluateProjectGuard(WorkflowGuardDto guard, Project project)
        {
            if (string.Equals(guard.Type, "REQUIRED_FIELDS", StringComparison.OrdinalIgnoreCase))
            {
                var missing = new List<string>();
                foreach (var field in guard.Fields ?? Array.Empty<string>())
                {
                    var ok = field.ToLowerInvariant() switch
                    {
                        "projectcode" => !string.IsNullOrWhiteSpace(project.ProjectCode),
                        "description" => !string.IsNullOrWhiteSpace(project.Description),
                        "startdate" => project.StartDate > DateTime.MinValue,
                        "enddate" => project.EndDate >= project.StartDate,
                        _ => true
                    };
                    if (!ok) missing.Add(field);
                }
                return missing.Count == 0 ? null :
                    new TransitionBlockerDto("REQUIRED_FIELDS", "MISSING_REQUIRED_FIELDS", $"Missing required fields: {string.Join(", ", missing)}.", missing);
            }
            return null;
        }

        private static bool MatchesServiceType(string requiredType, TourService svc, string catName)
        {
            var token = requiredType.Trim().ToUpperInvariant();
            var desc = $"{catName} {svc.Description}".ToUpperInvariant();
            return token switch
            {
                "ACCOMMODATION" or "HOTEL" => svc.HotelId.HasValue || desc.Contains("HOTEL") || desc.Contains("ACCOM"),
                "COACH_TRANSPORT" or "TRANSPORT" or "BUS" => svc.TransportCompanyId.HasValue || svc.DriverId.HasValue || desc.Contains("TRANSPORT") || desc.Contains("COACH") || desc.Contains("BUS") || desc.Contains("TRANSFER"),
                "GUIDE" => svc.GuideId.HasValue || desc.Contains("GUIDE"),
                "FLIGHT" => !string.IsNullOrWhiteSpace(svc.FlightNo) || desc.Contains("FLIGHT"),
                "EXCURSION" or "ENTRANCE" => svc.ExcursionId.HasValue || desc.Contains("EXCURSION") || desc.Contains("TICKET") || desc.Contains("ENTRANCE"),
                "RESTAURANT" or "MEAL" => desc.Contains("RESTAURANT") || desc.Contains("DINNER") || desc.Contains("LUNCH") || desc.Contains("MEAL"),
                _ => desc.Contains(token.Replace("_", " ")) || desc.Contains(token)
            };
        }

        private static string NormalizeCode(string value)
            => value.Trim().ToUpperInvariant().Replace(" ", "_").Replace("-", "_");

        private static List<WorkflowStatusNodeDto> ParseStatusNodes(JsonElement root, string propName)
        {
            var list = new List<WorkflowStatusNodeDto>();
            if (!root.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array) return list;

            int idx = 1;
            foreach (var el in arr.EnumerateArray())
            {
                list.Add(new WorkflowStatusNodeDto(
                    Id: el.TryGetProperty("id", out var idP) && idP.TryGetInt32(out var idVal) ? idVal : idx,
                    Code: el.TryGetProperty("code", out var cP) ? (cP.GetString() ?? $"STATUS_{idx}").ToUpperInvariant() : $"STATUS_{idx}",
                    Label: el.TryGetProperty("label", out var lP) ? (lP.GetString() ?? $"Status {idx}") : $"Status {idx}",
                    OrderIndex: el.TryGetProperty("orderIndex", out var oP) && oP.TryGetInt32(out var oVal) ? oVal : idx,
                    SemanticStage: el.TryGetProperty("semanticStage", out var sP) ? (sP.GetString() ?? "QUOTED") : "QUOTED",
                    Color: el.TryGetProperty("color", out var colP) ? (colP.GetString() ?? "#64748b") : "#64748b",
                    Editable: !el.TryGetProperty("editable", out var edP) || edP.GetBoolean(),
                    LocksFinancials: el.TryGetProperty("locksFinancials", out var lfP) && lfP.GetBoolean(),
                    IncludeInArAp: el.TryGetProperty("includeInArAp", out var arP) && arP.GetBoolean(),
                    IncludeInCalendar: !el.TryGetProperty("includeInCalendar", out var calP) || calP.GetBoolean()));
                idx++;
            }
            return list.OrderBy(n => n.OrderIndex).ToList();
        }

        private static List<WorkflowTransitionDto> ParseTransitions(JsonElement root)
        {
            var list = new List<WorkflowTransitionDto>();
            if (!root.TryGetProperty("transitions", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;

            foreach (var el in arr.EnumerateArray())
            {
                var roles = el.TryGetProperty("allowedRoles", out var rp) && rp.ValueKind == JsonValueKind.Array
                    ? rp.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                    : new List<string>();

                var guards = new List<WorkflowGuardDto>();
                if (el.TryGetProperty("preConditionGuards", out var gp) && gp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var g in gp.EnumerateArray())
                    {
                        var gType = g.TryGetProperty("type", out var tp) ? (tp.GetString() ?? "") : "";
                        if (string.IsNullOrWhiteSpace(gType)) continue;
                        var fields = g.TryGetProperty("fields", out var fp) && fp.ValueKind == JsonValueKind.Array
                            ? fp.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                            : null;
                        var services = g.TryGetProperty("services", out var sp) && sp.ValueKind == JsonValueKind.Array
                            ? sp.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                            : null;
                        decimal? val = g.TryGetProperty("value", out var vp) && vp.TryGetDecimal(out var dv) ? dv : null;
                        bool? req = g.TryGetProperty("required", out var rqp) && (rqp.ValueKind == JsonValueKind.True || rqp.ValueKind == JsonValueKind.False) ? rqp.GetBoolean() : null;
                        guards.Add(new WorkflowGuardDto(gType, fields, services, val, req));
                    }
                }

                var events = el.TryGetProperty("postTransitionEvents", out var ep) && ep.ValueKind == JsonValueKind.Array
                    ? ep.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                    : new List<string>();

                list.Add(new WorkflowTransitionDto(
                    Entity: el.TryGetProperty("entity", out var entP) ? (entP.GetString() ?? "Tour") : "Tour",
                    From: el.TryGetProperty("from", out var frP) ? (frP.GetString() ?? "").ToUpperInvariant() : "",
                    To: el.TryGetProperty("to", out var toP) ? (toP.GetString() ?? "").ToUpperInvariant() : "",
                    AllowedRoles: roles,
                    PreConditionGuards: guards,
                    PostTransitionEvents: events));
            }
            return list;
        }

        private static List<WorkflowSlaRuleDto> ParseSlaRules(JsonElement root)
        {
            var list = new List<WorkflowSlaRuleDto>();
            if (!root.TryGetProperty("slaWarningRules", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;

            foreach (var el in arr.EnumerateArray())
            {
                list.Add(new WorkflowSlaRuleDto(
                    Key: el.TryGetProperty("key", out var kP) ? (kP.GetString() ?? "") : "",
                    Label: el.TryGetProperty("label", out var lP) ? (lP.GetString() ?? "") : "",
                    DaysBeforeArrival: el.TryGetProperty("daysBeforeArrival", out var dbP) && dbP.TryGetInt32(out var dbv) ? dbv : null,
                    DaysAfterReturn: el.TryGetProperty("daysAfterReturn", out var daP) && daP.TryGetInt32(out var dav) ? dav : null,
                    Severity: el.TryGetProperty("severity", out var sP) ? (sP.GetString() ?? "AMBER") : "AMBER"));
            }
            return list;
        }
    }
}
