using System;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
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
    public sealed record CreateAdHocTaskRequest(string TourStatusCode, string Title, string? Description, string AssignedRoleKey, DateTime? DueAtUtc, bool IsDeadlineEditable = true, bool IsMandatoryForNextTransition = false, string? Priority = "Medium");
    public sealed record UpdateTaskStatusRequest(string Status);
    public sealed record UpdateTaskDeadlineRequest(DateTime DueAtUtc, string? Reason);
    public sealed record UpdateTaskAssigneeRequest(string Action, int? UserId = null);

    [Route("api")]
    [ApiController]
    public class TourTasksController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly IPersonalTaskDashboardService _dashboard;

        public TourTasksController(MyDmcDbContext db, ITenantContext tenantContext, IPersonalTaskDashboardService dashboard)
        {
            _db = db;
            _tenantContext = tenantContext;
            _dashboard = dashboard;
        }

        private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Viewer";
        private string CurrentEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email") ?? "system@mydmc.ai";
        private int CurrentUserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? User.FindFirstValue("uid"), out var id) ? id : 0;

        [HttpGet("tours/{tourId:int}/tasks")]
        public async Task<IActionResult> GetTourTasks(int tourId, CancellationToken ct)
        {
            var tasks = await _db.TourTaskInstances.AsNoTracking()
                .Where(t => t.TourId == tourId)
                .OrderBy(t => t.TourStatusCode).ThenBy(t => t.DueAtUtc)
                .ToListAsync(ct);

            var now = DateTime.UtcNow;
            return Ok(tasks.Select(t => new
            {
                t.Id, t.TourId, t.ProjectId, t.TemplateId, t.TourStatusCode, t.Title, t.Description,
                t.AssignedRoleKey, t.AssignedUserId, t.Status, t.Priority,
                t.OriginalDueAtUtc, t.DueAtUtc, t.IsDeadlineEditable, t.IsMandatoryForNextTransition,
                t.DeadlineOverrideReason, t.CompletedAtUtc, t.CompletedByUserId,
                isOverdue = t.Status != "Completed" && t.Status != "Skipped" && t.DueAtUtc < now
            }));
        }

        [HttpPost("tours/{tourId:int}/tasks")]
        public async Task<IActionResult> CreateAdHocTask(int tourId, [FromBody] CreateAdHocTaskRequest req, CancellationToken ct)
        {
            if (CurrentRole is not ("Administrator" or "SuperAdmin" or "OperationsManager" or "Manager" or "TourAdmin"))
                return StatusCode(403, new { error = "Insufficient role to create tour tasks." });

            var tour = await _db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return NotFound();

            var due = req.DueAtUtc ?? DateTime.UtcNow.AddHours(48);
            var task = new TourTaskInstance
            {
                TenantId = _tenantContext.TenantId,
                TourId = tourId,
                ProjectId = tour.ProjectId,
                TourStatusCode = (req.TourStatusCode ?? "CONFIRMED").ToUpperInvariant(),
                Title = req.Title.Trim(),
                Description = req.Description ?? "",
                AssignedRoleKey = req.AssignedRoleKey,
                Status = "Open",
                Priority = req.Priority ?? "Medium",
                OriginalDueAtUtc = due,
                DueAtUtc = due,
                IsDeadlineEditable = req.IsDeadlineEditable,
                IsMandatoryForNextTransition = req.IsMandatoryForNextTransition,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.TourTaskInstances.Add(task);
            await _db.SaveChangesAsync(ct);
            return Ok(task);
        }

        [HttpPatch("tour-tasks/{taskId:int}/status")]
        public async Task<IActionResult> UpdateStatus(int taskId, [FromBody] UpdateTaskStatusRequest req, CancellationToken ct)
        {
            var task = await _db.TourTaskInstances.FirstOrDefaultAsync(t => t.Id == taskId, ct);
            if (task == null) return NotFound();

            task.Status = req.Status;
            task.UpdatedAtUtc = DateTime.UtcNow;
            if (string.Equals(req.Status, "Completed", StringComparison.OrdinalIgnoreCase))
            {
                task.CompletedAtUtc = DateTime.UtcNow;
                task.CompletedByUserId = CurrentUserId > 0 ? CurrentUserId : null;
            }
            await _db.SaveChangesAsync(ct);
            return Ok(task);
        }

        [HttpPatch("tour-tasks/{taskId:int}/deadline")]
        public async Task<IActionResult> UpdateDeadline(int taskId, [FromBody] UpdateTaskDeadlineRequest req, CancellationToken ct)
        {
            var task = await _db.TourTaskInstances.FirstOrDefaultAsync(t => t.Id == taskId, ct);
            if (task == null) return NotFound();

            bool isAdmin = CurrentRole is "Administrator" or "SuperAdmin";
            if (!task.IsDeadlineEditable && !isAdmin)
                return StatusCode(403, new { error = "Deadline is locked by tenant task template policy." });

            var oldDue = task.DueAtUtc;
            task.DueAtUtc = req.DueAtUtc;
            task.DeadlineOverrideReason = req.Reason;
            task.UpdatedAtUtc = DateTime.UtcNow;

            _db.AuditLogs.Add(new AuditLog
            {
                TenantId = _tenantContext.TenantId,
                UserEmail = CurrentEmail,
                UserName = CurrentEmail,
                UserRole = CurrentRole,
                Action = "TaskDeadlineUpdated",
                EntityName = "TourTaskInstance",
                EntityId = task.Id.ToString(),
                Summary = $"Deadline updated for '{task.Title}': {oldDue:u} -> {req.DueAtUtc:u} ({req.Reason})",
                OldValuesJson = JsonSerializer.Serialize(new { dueAtUtc = oldDue, originalDueAtUtc = task.OriginalDueAtUtc }),
                NewValuesJson = JsonSerializer.Serialize(new { dueAtUtc = req.DueAtUtc, reason = req.Reason }),
                Timestamp = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return Ok(task);
        }

        [HttpPatch("tour-tasks/{taskId:int}/assignee")]
        public async Task<IActionResult> UpdateAssignee(int taskId, [FromBody] UpdateTaskAssigneeRequest req, CancellationToken ct)
        {
            var task = await _db.TourTaskInstances.FirstOrDefaultAsync(t => t.Id == taskId, ct);
            if (task == null) return NotFound();

            if (string.Equals(req.Action, "Claim", StringComparison.OrdinalIgnoreCase))
            {
                task.AssignedUserId = CurrentUserId > 0 ? CurrentUserId : req.UserId;
                if (task.Status == "Open") task.Status = "InProgress";
            }
            else if (string.Equals(req.Action, "Reassign", StringComparison.OrdinalIgnoreCase))
            {
                if (CurrentRole is not ("Administrator" or "SuperAdmin" or "OperationsManager" or "Manager"))
                    return StatusCode(403, new { error = "Only Manager/Admin can reassign tasks." });
                task.AssignedUserId = req.UserId;
            }
            task.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return Ok(task);
        }

        [HttpGet("dashboard/my-tasks")]
        public async Task<IActionResult> GetMyTasks(
            [FromQuery] string scope = "mine",
            [FromQuery] string? urgency = null,
            [FromQuery] string? search = null,
            CancellationToken ct = default)
        {
            var (allowed, data) = await _dashboard.BuildDashboardAsync(
                _tenantContext.TenantId, CurrentUserId, CurrentRole, scope, urgency, search, ct);

            if (!allowed) return StatusCode(403, new { error = "Role is not permitted to access team-wide task scope." });
            return Ok(data);
        }
    }
}
