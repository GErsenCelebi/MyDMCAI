using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    [Route("api/dashboard/dynamic")]
    [ApiController]
    public class DynamicDashboardController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantConfigurationComposer _composer;
        private readonly IWorkflowStateMachineEngine _workflow;

        public DynamicDashboardController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantConfigurationComposer composer,
            IWorkflowStateMachineEngine workflow)
        {
            _db = db;
            _tenantContext = tenantContext;
            _composer = composer;
            _workflow = workflow;
        }

        [HttpGet]
        public async Task<IActionResult> GetDynamicDashboard(CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId;
            var role = User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Viewer";

            var sm = await _workflow.GetStateMachineAsync(tenantId, ct);
            var dashCfg = await _composer.GetEffectiveConfigAsync(tenantId, "Dashboard", ct);

            var widgets = new List<object>();
            using (var doc = JsonDocument.Parse(dashCfg.EffectiveJson))
            {
                if (doc.RootElement.TryGetProperty("widgets", out var wArr) && wArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in wArr.EnumerateArray())
                    {
                        var enabled = !w.TryGetProperty("enabled", out var ep) || ep.GetBoolean();
                        if (!enabled) continue;
                        var roles = w.TryGetProperty("roles", out var rp) && rp.ValueKind == JsonValueKind.Array
                            ? rp.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
                            : new List<string>();
                        if (roles.Count > 0 &&
                            !string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                            !roles.Any(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }
                        widgets.Add(new
                        {
                            key = w.TryGetProperty("key", out var kp) ? kp.GetString() : "",
                            title = w.TryGetProperty("title", out var tp) ? tp.GetString() : "",
                            order = w.TryGetProperty("order", out var op) && op.TryGetInt32(out var ov) ? ov : 99,
                            roles
                        });
                    }
                }
            }

            var tours = await _db.Tours.AsNoTracking()
                .Include(t => t.TourStatus)
                .Include(t => t.TourServices)
                .ToListAsync(ct);

            var projects = await _db.Projects.AsNoTracking()
                .Include(p => p.ProjectStatus)
                .ToListAsync(ct);

            var tourWithCode = tours.Select(t =>
            {
                var code = _workflow.ResolveStatusCode(sm.TourStatuses, t.TourStatusId, t.TourStatus?.Name);
                var node = sm.TourStatuses.FirstOrDefault(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase));
                var rev = Math.Max(t.TotalFee, t.TourServices.Where(s => s.IsRevenue == true).Sum(s => s.TotalAmount));
                var cost = t.TourServices.Where(s => s.IsRevenue != true).Sum(s => s.TotalAmount);
                return new { Tour = t, Code = code, Node = node, Revenue = rev, Cost = cost };
            }).ToList();

            var projectWithCode = projects.Select(p =>
            {
                var code = _workflow.ResolveStatusCode(sm.ProjectStatuses, p.ProjectStatusId, p.ProjectStatus?.Name);
                var node = sm.ProjectStatuses.FirstOrDefault(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase));
                return new { Project = p, Code = code, Node = node };
            }).ToList();

            var tourFunnel = sm.TourStatuses.Select(s =>
            {
                var matches = tourWithCode.Where(x => string.Equals(x.Code, s.Code, StringComparison.OrdinalIgnoreCase)).ToList();
                return new
                {
                    entity = "Tour",
                    code = s.Code,
                    label = s.Label,
                    color = s.Color,
                    semanticStage = s.SemanticStage,
                    count = matches.Count,
                    totalRevenue = Math.Round(matches.Sum(x => x.Revenue), 2)
                };
            }).ToList();

            var projectFunnel = sm.ProjectStatuses.Select(s =>
            {
                var matches = projectWithCode.Where(x => string.Equals(x.Code, s.Code, StringComparison.OrdinalIgnoreCase)).ToList();
                return new
                {
                    entity = "Project",
                    code = s.Code,
                    label = s.Label,
                    color = s.Color,
                    semanticStage = s.SemanticStage,
                    count = matches.Count,
                    totalBudget = Math.Round(matches.Sum(x => x.Project.ApproxBudget), 2)
                };
            }).ToList();

            var stageRevenueRollup = tourWithCode
                .GroupBy(x => x.Node?.SemanticStage ?? "QUOTED")
                .Select(g => new
                {
                    semanticStage = g.Key,
                    tourCount = g.Count(),
                    revenue = Math.Round(g.Sum(x => x.Revenue), 2),
                    cost = Math.Round(g.Sum(x => x.Cost), 2),
                    margin = Math.Round(g.Sum(x => x.Revenue - x.Cost), 2)
                })
                .ToList();

            var blockedQueue = new List<object>();
            foreach (var item in tourWithCode.Take(15))
            {
                var nextRule = sm.Transitions.FirstOrDefault(tr =>
                    string.Equals(tr.Entity, "Tour", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(tr.From, item.Code, StringComparison.OrdinalIgnoreCase));
                if (nextRule == null) continue;

                var eval = await _workflow.EvaluateTransitionAsync(tenantId, "Tour", item.Tour.Id, nextRule.To, role, ct);
                if (!eval.Allowed && eval.Blockers.Count > 0)
                {
                    blockedQueue.Add(new
                    {
                        tourId = item.Tour.Id,
                        tourCode = item.Tour.TourCode,
                        destination = item.Tour.Destination,
                        fromCode = eval.FromCode,
                        toCode = eval.ToCode,
                        blockerCount = eval.Blockers.Count,
                        blockers = eval.Blockers.Select(b => b.Message).ToList()
                    });
                }
            }

            var slaWarnings = await _workflow.EvaluateSlaWarningsAsync(tenantId, ct);

            var today = DateTime.UtcNow.Date;
            var cashflow306090 = new[] { 30, 60, 90 }.Select(windowDays =>
            {
                var end = today.AddDays(windowDays);
                var start = windowDays == 30 ? today : today.AddDays(windowDays - 30);
                var win = tourWithCode.Where(x => x.Tour.ArrivalDate.Date >= start && x.Tour.ArrivalDate.Date < end).ToList();
                return new
                {
                    bucket = $"{windowDays}d",
                    revenue = Math.Round(win.Sum(x => x.Revenue), 2),
                    cost = Math.Round(win.Sum(x => x.Cost), 2),
                    net = Math.Round(win.Sum(x => x.Revenue - x.Cost), 2),
                    tourCount = win.Count
                };
            }).ToList();

            var ganttTimeline = tourWithCode
                .Where(x => x.Node?.IncludeInCalendar != false)
                .OrderBy(x => x.Tour.ArrivalDate)
                .Take(25)
                .Select(x => new
                {
                    tourId = x.Tour.Id,
                    tourCode = x.Tour.TourCode,
                    destination = x.Tour.Destination,
                    startDate = x.Tour.ArrivalDate,
                    endDate = x.Tour.EndDate,
                    statusCode = x.Code,
                    statusLabel = x.Node?.Label ?? x.Code,
                    color = x.Node?.Color ?? "#64748b",
                    semanticStage = x.Node?.SemanticStage ?? "QUOTED",
                    pax = x.Tour.Pax
                })
                .ToList();

            return Ok(new
            {
                tenantId,
                workflowVersion = sm.PublishedVersion,
                dashboardVersion = dashCfg.PublishedVersion,
                widgets,
                statusFunnel = new { tours = tourFunnel, projects = projectFunnel },
                stageRevenueRollup,
                blockedTransitionsQueue = blockedQueue,
                upcomingSlaDeadlines = slaWarnings,
                cashflow306090,
                ganttTimeline
            });
        }
    }
}
