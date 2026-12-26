using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Controllers
{
    public class SoftBookingParseRequest
    {
        public string Text { get; set; } = string.Empty;
        public bool UseLlm { get; set; } = true;
        public bool IncludeComparisonStar { get; set; } = true;
    }

    public class SoftBookingQuoteRequest
    {
        /// <summary>Free text: high-level plan, city list or pasted brief.</summary>
        public string? Text { get; set; }
        /// <summary>Saved ProjectItinerary code (e.g. ITN-ITMountains-01) — uses its OvernightCity per day.</summary>
        public string? ItineraryCode { get; set; }
        /// <summary>Optional pre-edited brief (from /parse) — takes precedence over Text.</summary>
        public ItineraryBrief? Brief { get; set; }
        public DateTime? StartDate { get; set; }
        public int? Pax { get; set; }
        public int? DblRooms { get; set; }
        public int? TplRooms { get; set; }
        public int? SglRooms { get; set; }
        public List<int>? Stars { get; set; }
        public bool MasterDataOnly { get; set; }
        public decimal TargetMarginPct { get; set; } = 20m;
        public bool IncludeComparisonStar { get; set; } = true;
        public bool UseLlm { get; set; } = true;
        public int? SaveToProjectId { get; set; }
        public string? SaveTierKey { get; set; }
    }

    /// <summary>
    /// Soft-booking itinerary pipeline: brief extraction → hotel stay requests → live market prices (read-only) → 3★/4★ package tiers.
    /// </summary>
    [Route("api/itinerary-softbooking")]
    [ApiController]
    public class ItinerarySoftBookingController : ControllerBase
    {
        private readonly SoftBookingItineraryService _svc;

        public ItinerarySoftBookingController(SoftBookingItineraryService svc) { _svc = svc; }

        [HttpGet("provider-status")]
        public IActionResult ProviderStatus() => Ok(_svc.Pricing.GetStatus());

        [HttpPost("parse")]
        public async Task<IActionResult> Parse([FromBody] SoftBookingParseRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req?.Text)) return BadRequest(new { error = "Text is required." });
            var brief = await _svc.ParseTextAsync(req.Text, null, req.UseLlm, ct);
            return Ok(new { brief, hotelRequests = _svc.BuildHotelRequests(brief, req.IncludeComparisonStar) });
        }

        [HttpPost("parse-file")]
        [RequestSizeLimit(20_000_000)]
        public async Task<IActionResult> ParseFile([FromForm] IFormFile file, [FromForm] bool useLlm = true, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0) return BadRequest(new { error = "No file uploaded." });
            await using var s = file.OpenReadStream();
            string text = await DocumentTextExtractor.ExtractAsync(s, file.FileName);
            var brief = await _svc.ParseTextAsync(text, file.FileName, useLlm, ct);
            return Ok(new { brief, hotelRequests = _svc.BuildHotelRequests(brief), extractedTextPreview = text.Length > 600 ? text[..600] + "…" : text });
        }

        [HttpPost("quote")]
        public async Task<IActionResult> Quote([FromBody] SoftBookingQuoteRequest req, CancellationToken ct)
        {
            if (req == null) return BadRequest(new { error = "Request body is required." });
            ItineraryBrief? brief = req.Brief;
            if (brief == null && !string.IsNullOrWhiteSpace(req.ItineraryCode))
            {
                brief = await _svc.FromItineraryCodeAsync(req.ItineraryCode.Trim(), req.StartDate, req.Pax, ct);
                if (brief == null) return NotFound(new { error = $"Itinerary '{req.ItineraryCode}' not found." });
            }
            if (brief == null && !string.IsNullOrWhiteSpace(req.Text)) brief = await _svc.ParseTextAsync(req.Text, null, req.UseLlm, ct);
            if (brief == null) return BadRequest(new { error = "Provide Text, ItineraryCode or Brief." });
            return await QuoteAndRespond(brief, req, ct);
        }

        [HttpPost("quote-file")]
        [RequestSizeLimit(20_000_000)]
        public async Task<IActionResult> QuoteFile(
            [FromForm] IFormFile file,
            [FromForm] bool masterDataOnly = false,
            [FromForm] decimal targetMarginPct = 20m,
            [FromForm] int? saveToProjectId = null,
            [FromForm] string? saveTierKey = null,
            [FromForm] DateTime? startDate = null,
            [FromForm] bool useLlm = true,
            CancellationToken ct = default)
        {
            if (file == null || file.Length == 0) return BadRequest(new { error = "No file uploaded." });
            await using var s = file.OpenReadStream();
            string text = await DocumentTextExtractor.ExtractAsync(s, file.FileName);
            var brief = await _svc.ParseTextAsync(text, file.FileName, useLlm, ct);
            var req = new SoftBookingQuoteRequest { MasterDataOnly = masterDataOnly, TargetMarginPct = targetMarginPct, SaveToProjectId = saveToProjectId, SaveTierKey = saveTierKey, StartDate = startDate };
            return await QuoteAndRespond(brief, req, ct);
        }

        private async Task<IActionResult> QuoteAndRespond(ItineraryBrief brief, SoftBookingQuoteRequest req, CancellationToken ct)
        {
            // Operator overrides
            if (req.StartDate.HasValue && !brief.StartDate.HasValue) { brief.StartDate = req.StartDate; brief.EndDate = req.StartDate.Value.AddDays(Math.Max(1, brief.TotalNights)); }
            if (req.Pax.HasValue && req.Pax > 0) brief.TotalPax = req.Pax.Value;
            if (req.DblRooms.HasValue || req.TplRooms.HasValue || req.SglRooms.HasValue)
            {
                brief.RoomMix = new ItineraryRoomMix { DblRooms = req.DblRooms ?? 0, TplRooms = req.TplRooms ?? 0, SglRooms = req.SglRooms ?? 0, Source = "Operator" };
            }
            if (req.Stars != null && req.Stars.Count > 0) brief.StarPreferences = req.Stars;
            ItineraryBriefExtractor.AssignDates(brief);

            var quote = await _svc.QuoteAsync(brief, new SoftBookingQuoteOptions
            {
                MasterDataOnly = req.MasterDataOnly,
                TargetMarginPct = req.TargetMarginPct,
                IncludeComparisonStar = req.IncludeComparisonStar,
                UseLlmRefinement = req.UseLlm
            }, ct);

            if (req.SaveToProjectId.HasValue && quote.Tiers.Count > 0)
            {
                try
                {
                    await _svc.SaveToProjectAsync(req.SaveToProjectId.Value, quote, req.SaveTierKey, ct);
                    quote.Markdown = SoftBookingItineraryService.RenderMarkdown(quote);
                }
                catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message, quote }); }
            }
            return Ok(quote);
        }
    }
}
