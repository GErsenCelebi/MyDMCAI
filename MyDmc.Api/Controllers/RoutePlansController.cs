using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Common.Security;
using MyDmc.Api.Data;
using MyDmc.Api.Services.RoutePlanning;

namespace MyDmc.Api.Controllers
{
    public class AnalyzeRoutePlansJsonRequest
    {
        public string? SourceName { get; set; }
        public bool PersistTemplates { get; set; } = true;
        public int? ProjectId { get; set; }
        public List<int>? TourIds { get; set; }
        public string? RawRoutesJson { get; set; }
        public bool IncludeAlreadyPlanned { get; set; } = false;
    }

    [ApiController]
    public class RoutePlansController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly RouteGuideExtractorService _extractor;
        private readonly TourRouteMatcherService _matcher;

        public RoutePlansController(
            MyDmcDbContext db,
            RouteGuideExtractorService extractor,
            TourRouteMatcherService matcher)
        {
            _db = db;
            _extractor = extractor;
            _matcher = matcher;
        }

        private string GetActorEmail() =>
            HttpContext?.Request?.Headers[MyDmcGatewayHeaders.UserEmail].FirstOrDefault()
            ?? User?.Identity?.Name
            ?? "operator@uno.local";

        [HttpGet("api/routeplans/templates")]
        public async Task<IActionResult> GetTemplates([FromQuery] string? routeCode = null, CancellationToken ct = default)
        {
            var q = _db.RoutePlanTemplates.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(routeCode))
            {
                var rc = routeCode.Trim().ToUpperInvariant();
                q = q.Where(t => t.RouteCode.Contains(rc));
            }
            var items = await q.OrderBy(t => t.RouteCode).ThenBy(t => t.Nights).ToListAsync(ct);
            return Ok(items);
        }

        [HttpPost("api/routeplans/analyze")]
        [RequestSizeLimit(52_428_800)]
        public async Task<IActionResult> AnalyzeUpload(
            IFormFile? file,
            [FromForm] int? projectId,
            [FromForm] string? tourIdsCsv,
            [FromForm] bool persistTemplates = true,
            [FromForm] bool includeAlreadyPlanned = false,
            CancellationToken ct = default)
        {
            string fileName = file?.FileName ?? "TourRoutes.jpeg";
            byte[] bytes;
            if (file != null && file.Length > 0)
            {
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms, ct);
                bytes = ms.ToArray();
            }
            else
            {
                bytes = Array.Empty<byte>();
            }

            var extraction = await _extractor.ExtractAndPersistAsync(fileName, bytes, persistTemplates, ct);

            List<int>? tourIds = null;
            if (!string.IsNullOrWhiteSpace(tourIdsCsv))
            {
                tourIds = tourIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => int.TryParse(s, out var id) ? id : 0)
                    .Where(id => id > 0)
                    .ToList();
            }

            var extractedTemplateIds = extraction.Routes
                .Where(r => r.TemplateId.HasValue && r.TemplateId.Value > 0)
                .Select(r => r.TemplateId!.Value)
                .ToList();
            var matches = await _matcher.MatchToursAsync(
                tourIds,
                projectId,
                ct,
                extractedTemplateIds.Count > 0 ? extractedTemplateIds : null,
                onlyWithoutDailyPlan: !includeAlreadyPlanned);
            int skippedAlreadyPlannedCount = includeAlreadyPlanned
                ? 0
                : await _matcher.CountAlreadyPlannedToursAsync(tourIds, projectId, ct);
            return Ok(new
            {
                extraction,
                matches,
                skippedAlreadyPlannedCount
            });
        }

        [HttpPost("api/routeplans/analyze-json")]
        public async Task<IActionResult> AnalyzeJson([FromBody] AnalyzeRoutePlansJsonRequest req, CancellationToken ct = default)
        {
            byte[] bytes = string.IsNullOrWhiteSpace(req?.RawRoutesJson)
                ? Array.Empty<byte>()
                : System.Text.Encoding.UTF8.GetBytes(req.RawRoutesJson);
            string fileName = string.IsNullOrWhiteSpace(req?.SourceName) ? "TourRoutes.jpeg" : req.SourceName!;
            if (!string.IsNullOrWhiteSpace(req?.RawRoutesJson) && !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                fileName += ".json";
            }

            var extraction = await _extractor.ExtractAndPersistAsync(fileName, bytes, req?.PersistTemplates ?? true, ct);
            var extractedTemplateIds = extraction.Routes
                .Where(r => r.TemplateId.HasValue && r.TemplateId.Value > 0)
                .Select(r => r.TemplateId!.Value)
                .ToList();
            bool includeAlreadyPlanned = req?.IncludeAlreadyPlanned ?? false;
            var matches = await _matcher.MatchToursAsync(
                req?.TourIds,
                req?.ProjectId,
                ct,
                extractedTemplateIds.Count > 0 ? extractedTemplateIds : null,
                onlyWithoutDailyPlan: !includeAlreadyPlanned);
            int skippedAlreadyPlannedCount = includeAlreadyPlanned
                ? 0
                : await _matcher.CountAlreadyPlannedToursAsync(req?.TourIds, req?.ProjectId, ct);
            return Ok(new
            {
                extraction,
                matches,
                skippedAlreadyPlannedCount
            });
        }

        [HttpPost("api/routeplans/apply")]
        public async Task<IActionResult> ApplyPlans([FromBody] ApplyTourPlansRequest req, CancellationToken ct = default)
        {
            if (req?.Assignments == null || req.Assignments.Count == 0)
            {
                return BadRequest(new { error = "At least one tour-template assignment is required." });
            }

            var outcomes = await _matcher.ApplyPlansAsync(req, GetActorEmail(), ct);
            return Ok(new
            {
                appliedCount = outcomes.Count,
                zeroFinanceMutationVerified = outcomes.All(o => o.ZeroFinanceMutationVerified),
                outcomes
            });
        }

        [HttpGet("api/tours/{tourId:int}/daily-plan")]
        public async Task<IActionResult> GetTourDailyPlan(int tourId, CancellationToken ct = default)
        {
            var items = await _matcher.GetTourDailyPlanAsync(tourId, ct);
            return Ok(items);
        }

        [HttpPut("api/tours/{tourId:int}/daily-plan")]
        public async Task<IActionResult> UpsertTourDailyPlanDay(
            int tourId,
            [FromBody] UpsertTourDailyPlanDayDto dto,
            CancellationToken ct = default)
        {
            if (dto == null || dto.DayNumber <= 0)
            {
                return BadRequest(new { error = "Valid DayNumber (>= 1) is required." });
            }

            var saved = await _matcher.UpsertSingleDayManualAsync(tourId, dto, GetActorEmail(), ct);
            if (saved == null) return NotFound(new { error = $"Tour #{tourId} not found." });
            return Ok(saved);
        }
    }
}
