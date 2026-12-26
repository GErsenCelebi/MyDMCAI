using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using MyDmc.Api.Data;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.ItineraryCopilot;
using MyDmc.Api.Services.ItineraryCopilot.Providers;

namespace MyDmc.Api.Controllers
{
    public class MulticompleteRequest
    {
        public string Query { get; set; } = string.Empty;
        public string? CountryCode { get; set; }
    }

    public class PlanEuRouteRequest
    {
        public string Prompt { get; set; } = string.Empty;
        public string? RouteTopology { get; set; }
        public string? SeasonAnchorMode { get; set; }
        public int? Nights { get; set; }
        public int? TotalPax { get; set; }
    }

    [Route("api/ratehawk/soft-booking")]
    [Route("api/itinerary-pricing/soft-booking")]
    [ApiController]
    public class RateHawkSoftBookingController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IFeatureFlagService? _flags;
        private readonly IDistributedCache? _cache;
        private readonly ItineraryHotelProviderSettingsService? _vault;
        private readonly MasterDataHotelPriceProvider? _masterProvider;
        private readonly DataForSeoGoogleHotelsProvider? _dfsProvider;
        private readonly Services.ItineraryCopilot.Providers.SerpApiGoogleHotelsProvider? _serpProvider;

        public RateHawkSoftBookingController(
            MyDmcDbContext context,
            IFeatureFlagService? flags = null,
            IDistributedCache? cache = null,
            ItineraryHotelProviderSettingsService? vault = null,
            MasterDataHotelPriceProvider? masterProvider = null,
            DataForSeoGoogleHotelsProvider? dfsProvider = null,
            Services.ItineraryCopilot.Providers.SerpApiGoogleHotelsProvider? serpProvider = null)
        {
            _context = context;
            _flags = flags;
            _cache = cache;
            _vault = vault;
            _masterProvider = masterProvider;
            _dfsProvider = dfsProvider;
            _serpProvider = serpProvider;
        }

        private bool IsSoftBookingEnabled() =>
            _flags?.IsEnabled(FeatureFlagKeys.RateHawk_SoftBookingItinerary) ?? true;

        private RateHawkSoftBookingGateway CreateGateway() =>
            new(_context, _cache, _vault, _masterProvider, _dfsProvider, _serpProvider);

        [HttpGet("corridors")]
        public async Task<IActionResult> GetAvailableCorridors(CancellationToken ct)
        {
            var dbRoutes = new List<object>();
            var suggestedPills = new List<string>();

            // 1. Dynamically surface routes imported via Route-Guide files (RoutePlanTemplates)
            var templates = await _context.RoutePlanTemplates.AsNoTracking()
                .OrderByDescending(t => t.Id)
                .Take(12)
                .ToListAsync(ct);
            foreach (var t in templates)
            {
                string label = !string.IsNullOrWhiteSpace(t.MainCorridor) ? t.MainCorridor : t.Title;
                int days = t.Days > 0 ? t.Days : Math.Max(2, t.Nights + 1);
                dbRoutes.Add(new
                {
                    source = "RoutePlanTemplate",
                    code = t.RouteCode,
                    title = t.Title,
                    corridor = label,
                    days,
                    nights = t.Nights
                });
                if (suggestedPills.Count < 3 && !string.IsNullOrWhiteSpace(label))
                {
                    suggestedPills.Add($"🗺️ {t.RouteCode}: {label} ({days}D / 36 Pax)");
                }
            }

            // 2. Dynamically surface saved ProjectItineraries
            var projectItins = await _context.ProjectItineraries.AsNoTracking()
                .OrderByDescending(i => i.UpdatedAt)
                .Take(10)
                .ToListAsync(ct);
            foreach (var pi in projectItins)
            {
                dbRoutes.Add(new
                {
                    source = "ProjectItinerary",
                    code = pi.ItineraryCode,
                    title = pi.Title,
                    corridor = pi.Destination,
                    days = pi.DurationDays,
                    nights = pi.DurationNights
                });
                if (suggestedPills.Count < 4 && !string.IsNullOrWhiteSpace(pi.Destination) &&
                    !pi.Destination.Contains("Budapest", StringComparison.OrdinalIgnoreCase))
                {
                    suggestedPills.Add($"📋 {pi.ItineraryCode}: {pi.Destination} ({pi.DurationDays}D / {pi.TargetPax} Pax)");
                }
            }

            // 3. Built-in + zero-code JSON Ontology (wwwroot/KB/EuTourCorridorOntology.json)
            var ontologyRegions = EuTourCorridorSolver.GetAllRegions()
                .Select(r => new
                {
                    key = r.Key,
                    displayName = r.DisplayName,
                    aliases = r.Aliases.Take(6).ToArray(),
                    cities = r.Cities.Select(c => c.City).ToArray()
                })
                .ToList();

            var defaultEuPills = new[]
            {
                "🌊 North Europe: London-Edinburgh-Copenhagen-Stockholm (7D / 36 Pax)",
                "🇪🇸 Andalusia: Seville-Cordoba-Granada-Malaga (6D / 36 Pax)",
                "🇮🇹 Classic Italy: Rome-Florence-Venice (7D / 36 Pax)",
                "🏛️ Central Europe: Budapest-Vienna-Prague (7D / 36 Pax)"
            };
            foreach (var dp in defaultEuPills)
            {
                if (suggestedPills.Count >= 6) break;
                if (!suggestedPills.Contains(dp)) suggestedPills.Add(dp);
            }

            return Ok(new
            {
                ontologyFile = "wwwroot/KB/EuTourCorridorOntology.json",
                totalRegionsCount = ontologyRegions.Count,
                dbRoutesCount = dbRoutes.Count,
                suggestedPills,
                dbRoutes,
                regions = ontologyRegions
            });
        }

        [HttpPost("multicomplete")]
        public async Task<IActionResult> Multicomplete([FromBody] MulticompleteRequest req, CancellationToken ct)
        {
            if (!IsSoftBookingEnabled()) return StatusCode(403, new { error = "RateHawk_SoftBookingItinerary feature flag is disabled." });
            var gw = CreateGateway();
            return Ok(await gw.MulticompleteEuAsync(req?.Query ?? string.Empty, req?.CountryCode, ct));
        }

        [HttpPost("plan-route")]
        public IActionResult PlanEuRoute([FromBody] PlanEuRouteRequest req)
        {
            if (!IsSoftBookingEnabled()) return StatusCode(403, new { error = "RateHawk_SoftBookingItinerary feature flag is disabled." });
            var plan = EuTourCorridorSolver.SolveRoute(req?.Prompt ?? "Central Europe 6 nights", req?.RouteTopology, req?.SeasonAnchorMode, req?.Nights, req?.TotalPax);
            return Ok(plan);
        }

        [HttpPost("serp-matrix")]
        [HttpPost("matrix")]
        public async Task<IActionResult> BuildSerpMatrix([FromBody] SoftBookingMatrixRequest req, CancellationToken ct)
        {
            if (!IsSoftBookingEnabled()) return StatusCode(403, new { error = "RateHawk_SoftBookingItinerary feature flag is disabled." });
            var gw = CreateGateway();
            return Ok(await gw.BuildSoftBookingMatrixAsync(req ?? new SoftBookingMatrixRequest(), ct));
        }

        [HttpPost("hotel-details")]
        public async Task<IActionResult> GetHotelDetails([FromBody] HotelDetailsLookupRequest req, CancellationToken ct)
        {
            if (!IsSoftBookingEnabled()) return StatusCode(403, new { error = "RateHawk_SoftBookingItinerary feature flag is disabled." });
            if (_dfsProvider == null)
            {
                return Ok(new { provider = "MASTER_DATA_ONLY", fallback = true, message = "DataForSEO provider not registered; showing summary data." });
            }
            return Ok(await _dfsProvider.GetHotelDetailsAsync(req ?? new HotelDetailsLookupRequest(), ct));
        }

        [HttpPost("save-snapshot")]
        public async Task<IActionResult> SaveSnapshot([FromBody] SaveSoftBookingSnapshotRequest req, CancellationToken ct)
        {
            if (!IsSoftBookingEnabled()) return StatusCode(403, new { error = "RateHawk_SoftBookingItinerary feature flag is disabled." });
            try
            {
                var gw = CreateGateway();
                return Ok(await gw.SaveSoftBookingSnapshotAsync(req, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }
    }
}
