using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record UpsertTaskTemplateRequest(
        string TourStatusCode,
        string? PhaseLaneKey,
        string? TaskCode,
        string Title,
        string? Description,
        string AssignedRoleKey,
        string? AssignmentStrategy = "RoleQueue",
        string? DeadlineRuleType = "HoursAfterStatusChange",
        int DeadlineOffsetValue = 48,
        bool IsDeadlineEditable = true,
        bool IsMandatoryForNextTransition = false,
        string? Priority = "Medium",
        int SortOrder = 1);

    public sealed record ReorderTemplatesRequest(IReadOnlyList<int> OrderedIds);

    [Route("api/settings/tour-task-templates")]
    [ApiController]
    public class TourPhaseTaskTemplatesController : ControllerBase
    {
        private static readonly HashSet<string> ValidRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "Administrator", "SuperAdmin", "OperationsManager", "Manager", "BackOffice", "TourAdmin", "Accountant", "Guide", "Viewer"
        };

        private static readonly HashSet<string> ValidRuleTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "HoursAfterStatusChange", "DaysAfterStatusChange", "DaysBeforeArrival", "DaysAfterReturn"
        };

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly IWorkflowStateMachineEngine _workflow;

        public TourPhaseTaskTemplatesController(
            MyDmcDbContext db, ITenantContext tenantContext, IWorkflowStateMachineEngine workflow)
        {
            _db = db;
            _tenantContext = tenantContext;
            _workflow = workflow;
        }

        private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Viewer";
        private string CurrentEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email") ?? "system@mydmc.ai";

        private bool IsAdmin => CurrentRole is "Administrator" or "SuperAdmin" or "OperationsManager";

        [HttpGet]
        public async Task<IActionResult> List([FromQuery] string? role = null, [FromQuery] bool includeArchived = false, CancellationToken ct = default)
        {
            var q = _db.TourPhaseTaskTemplates.AsNoTracking().AsQueryable();
            if (!includeArchived) q = q.Where(t => t.IsActive);
            if (!string.IsNullOrWhiteSpace(role)) q = q.Where(t => t.AssignedRoleKey.ToLower() == role.ToLower());

            var items = await q.OrderBy(t => t.TourStatusCode).ThenBy(t => t.SortOrder).ThenBy(t => t.Id).ToListAsync(ct);
            return Ok(items);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] UpsertTaskTemplateRequest req, CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { error = "Admin role required." });
            if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { error = "Title is required." });

            var sm = await _workflow.GetStateMachineAsync(_tenantContext.TenantId, ct);
            var statusCode = (req.TourStatusCode ?? "").Trim().ToUpperInvariant();
            if (!sm.TourStatuses.Any(s => string.Equals(s.Code, statusCode, StringComparison.OrdinalIgnoreCase)))
                return BadRequest(new { error = $"Invalid TourStatusCode '{statusCode}' for active tenant workflow." });

            if (!ValidRoles.Contains(req.AssignedRoleKey))
                return BadRequest(new { error = $"Invalid AssignedRoleKey '{req.AssignedRoleKey}'." });

            var ruleType = string.IsNullOrWhiteSpace(req.DeadlineRuleType) ? "HoursAfterStatusChange" : req.DeadlineRuleType;
            if (!ValidRuleTypes.Contains(ruleType))
                return BadRequest(new { error = $"Invalid DeadlineRuleType '{ruleType}'." });

            var entity = new TourPhaseTaskTemplate
            {
                TenantId = _tenantContext.TenantId,
                TourStatusCode = statusCode,
                PhaseLaneKey = string.IsNullOrWhiteSpace(req.PhaseLaneKey) ? statusCode : req.PhaseLaneKey.Trim().ToUpperInvariant(),
                TaskCode = string.IsNullOrWhiteSpace(req.TaskCode) ? $"TASK_{Guid.NewGuid():N}"[..16].ToUpperInvariant() : req.TaskCode.Trim().ToUpperInvariant(),
                Title = req.Title.Trim(),
                Description = req.Description ?? "",
                AssignedRoleKey = req.AssignedRoleKey.Trim(),
                AssignmentStrategy = string.IsNullOrWhiteSpace(req.AssignmentStrategy) ? "RoleQueue" : req.AssignmentStrategy.Trim(),
                DeadlineRuleType = ruleType,
                DeadlineOffsetValue = req.DeadlineOffsetValue,
                IsDeadlineEditable = req.IsDeadlineEditable,
                IsMandatoryForNextTransition = req.IsMandatoryForNextTransition,
                Priority = string.IsNullOrWhiteSpace(req.Priority) ? "Medium" : req.Priority.Trim(),
                SortOrder = req.SortOrder,
                IsActive = true,
                Version = 1,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.TourPhaseTaskTemplates.Add(entity);
            _db.AuditLogs.Add(new AuditLog
            {
                TenantId = _tenantContext.TenantId, UserEmail = CurrentEmail, UserName = CurrentEmail, UserRole = CurrentRole,
                Action = "TaskTemplateCreated", EntityName = "TourPhaseTaskTemplate", Summary = $"Created task template '{entity.Title}' on {statusCode}",
                Timestamp = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            return Ok(entity);
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] UpsertTaskTemplateRequest req, CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { error = "Admin role required." });
            var entity = await _db.TourPhaseTaskTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (entity == null) return NotFound();

            if (!string.IsNullOrWhiteSpace(req.Title)) entity.Title = req.Title.Trim();
            if (!ValidRoles.Contains(req.AssignedRoleKey)) return BadRequest(new { error = "Invalid AssignedRoleKey." });
            entity.Description = req.Description ?? entity.Description;
            entity.AssignedRoleKey = req.AssignedRoleKey.Trim();
            entity.AssignmentStrategy = string.IsNullOrWhiteSpace(req.AssignmentStrategy) ? entity.AssignmentStrategy : req.AssignmentStrategy;
            entity.DeadlineRuleType = string.IsNullOrWhiteSpace(req.DeadlineRuleType) ? entity.DeadlineRuleType : req.DeadlineRuleType;
            entity.DeadlineOffsetValue = req.DeadlineOffsetValue;
            entity.IsDeadlineEditable = req.IsDeadlineEditable;
            entity.IsMandatoryForNextTransition = req.IsMandatoryForNextTransition;
            entity.Priority = string.IsNullOrWhiteSpace(req.Priority) ? entity.Priority : req.Priority;
            entity.SortOrder = req.SortOrder;
            entity.Version++;
            entity.UpdatedAtUtc = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            return Ok(entity);
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Archive(int id, CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { error = "Admin role required." });
            var entity = await _db.TourPhaseTaskTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (entity == null) return NotFound();

            entity.IsActive = false;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return Ok(new { archived = true, id });
        }

        [HttpPatch("reorder")]
        public async Task<IActionResult> Reorder([FromBody] ReorderTemplatesRequest req, CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { error = "Admin role required." });
            var items = await _db.TourPhaseTaskTemplates.Where(t => req.OrderedIds.Contains(t.Id)).ToListAsync(ct);
            for (int i = 0; i < req.OrderedIds.Count; i++)
            {
                var match = items.FirstOrDefault(x => x.Id == req.OrderedIds[i]);
                if (match != null) match.SortOrder = i + 1;
            }
            await _db.SaveChangesAsync(ct);
            return Ok(new { reordered = items.Count });
        }

        [HttpPost("seed-preset")]
        public async Task<IActionResult> SeedPreset(CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { error = "Admin role required." });
            var defaults = new (string Status, string Code, string Title, string Role, string Strat, string Rule, int Off, bool Edit, bool Mand)[]
            {
                ("CONFIRMED", "CONFIRM_HOTEL", "Confirmation of Hotel Allotment", "BackOffice", "RoleQueue", "HoursAfterStatusChange", 48, true, true),
                ("CONFIRMED", "VALIDATE_ROOMING", "Validation of Rooming List", "OperationsManager", "RoleQueue", "DaysBeforeArrival", 7, true, false),
                ("CONFIRMED", "GUIDE_BRIEF", "Guide Pre-Departure Briefing", "Guide", "TourAssignedGuide", "DaysBeforeArrival", 3, false, false),
                ("IN_PROGRESS", "DAILY_CHECKIN", "Daily Arrival Check-In", "Guide", "TourAssignedGuide", "HoursAfterStatusChange", 12, true, false),
                ("COMPLETED", "RECON_INVOICE", "Supplier Cost Reconciliation", "Accountant", "RoleQueue", "DaysAfterReturn", 5, true, true)
            };

            int added = 0;
            int idx = 1;
            foreach (var d in defaults)
            {
                if (!await _db.TourPhaseTaskTemplates.AnyAsync(t => t.TaskCode == d.Code, ct))
                {
                    _db.TourPhaseTaskTemplates.Add(new TourPhaseTaskTemplate
                    {
                        TenantId = _tenantContext.TenantId, TourStatusCode = d.Status, PhaseLaneKey = d.Status,
                        TaskCode = d.Code, Title = d.Title, AssignedRoleKey = d.Role, AssignmentStrategy = d.Strat,
                        DeadlineRuleType = d.Rule, DeadlineOffsetValue = d.Off, IsDeadlineEditable = d.Edit,
                        IsMandatoryForNextTransition = d.Mand, Priority = d.Mand ? "High" : "Medium", SortOrder = idx++
                    });
                    added++;
                }
            }
            if (added > 0) await _db.SaveChangesAsync(ct);
            return Ok(new { seeded = added });
        }
    }
}
