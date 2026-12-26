using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    public class SoftBookingQuoteOptions
    {
        public bool MasterDataOnly { get; set; }
        public decimal TargetMarginPct { get; set; } = 20m;
        /// <summary>When the brief asks for a single star category, also quote the other of 3★/4★ for comparison.</summary>
        public bool IncludeComparisonStar { get; set; } = true;
        public bool UseLlmRefinement { get; set; } = true;
    }

    /// <summary>
    /// Orchestrates: brief (prompt / document / saved itinerary) → hotel stay requests → soft-booking prices
    /// (live market provider → Master Data → explicit estimate) → 3★/4★ package tiers → markdown proposal.
    /// Soft booking only: no prebook, no order, zero supplier liability.
    /// </summary>
    public class SoftBookingItineraryService
    {
        private readonly MyDmcDbContext _db;
        private readonly HotelPricingService _pricing;
        private readonly ILocalLlmService? _llm;
        private readonly ILogger<SoftBookingItineraryService>? _log;

        private static readonly string[] AltLabels = { "Alt 1: Best Value", "Alt 2: Central Location", "Alt 3: Top Rated" };

        public SoftBookingItineraryService(MyDmcDbContext db, HotelPricingService pricing, ILocalLlmService? llm = null, ILogger<SoftBookingItineraryService>? log = null)
        {
            _db = db;
            _pricing = pricing;
            _llm = llm;
            _log = log;
        }

        public HotelPricingService Pricing => _pricing;

        // ───────────────────────── 1. Brief extraction ─────────────────────────

        public async Task<ItineraryBrief> ParseTextAsync(string text, string? sourceFile, bool useLlm, CancellationToken ct)
        {
            var brief = ItineraryBriefExtractor.Extract(text, sourceFile);
            if (useLlm && (brief.Legs.Count == 0 || !brief.StartDate.HasValue || brief.Confidence < 0.7))
            {
                await TryRefineWithLlmAsync(text, brief, ct);
            }
            return brief;
        }

        public async Task<ItineraryBrief?> FromItineraryCodeAsync(string code, DateTime? startDate, int? pax, CancellationToken ct)
        {
            var itin = await _db.ProjectItineraries.AsNoTracking()
                .FirstOrDefaultAsync(i => i.ItineraryCode == code, ct);
            if (itin == null) return null;
            DateTime? start = startDate;
            if (!start.HasValue)
            {
                var fromText = ItineraryBriefExtractor.Extract($"{itin.Title}\n{itin.Season}\n{itin.Description}");
                start = fromText.StartDate;
            }
            var brief = ItineraryBriefExtractor.FromItineraryDays(itin.DaysJson, itin.ItineraryCode, itin.Destination, pax ?? itin.TargetPax, start);
            brief.Title = $"{itin.Title} ({itin.ItineraryCode})";
            return brief;
        }

        /// <summary>Optional local-LLM pass (Ollama) that fills legs/dates/pax when deterministic parsing is incomplete.</summary>
        private async Task TryRefineWithLlmAsync(string text, ItineraryBrief brief, CancellationToken ct)
        {
            if (_llm == null) return;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(20));
                if (!await _llm.IsLlmAvailableAsync(cts.Token)) return;

                string system = SoftBookingPrompts.BriefExtractionSystemPrompt;
                string user = "Extract the itinerary brief as JSON from this text:\n\n" + (text.Length > 6000 ? text[..6000] : text);
                var raw = await _llm.GenerateChatResponseAsync(system, user, null, new LlmGenerationOptions { Temperature = 0.0f, MaxTokens = 800 }, cts.Token);
                if (string.IsNullOrWhiteSpace(raw)) return;
                int s = raw.IndexOf('{'), e = raw.LastIndexOf('}');
                if (s < 0 || e <= s) return;
                using var doc = JsonDocument.Parse(raw[s..(e + 1)]);
                var root = doc.RootElement;
                bool changed = false;

                if (brief.Legs.Count == 0 && root.TryGetProperty("legs", out var legs) && legs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var l in legs.EnumerateArray())
                    {
                        var name = l.TryGetProperty("city", out var c) ? c.GetString() : null;
                        int nights = l.TryGetProperty("nights", out var n) && n.TryGetInt32(out var nv) ? nv : 0;
                        var gc = EuCityGazetteer.FindFuzzy(name);
                        if (gc == null) { if (!string.IsNullOrWhiteSpace(name)) brief.UnrecognizedPlaces.Add(name!); continue; }
                        brief.Legs.Add(new ItineraryStayLeg { City = gc.City, CountryCode = gc.CountryCode, Country = gc.Country, Latitude = gc.Latitude, Longitude = gc.Longitude, Nights = Math.Max(0, nights), IsTransitOnly = nights <= 0 });
                    }
                    changed = brief.Legs.Count > 0;
                }
                if (!brief.StartDate.HasValue && root.TryGetProperty("start_date", out var sd) && DateTime.TryParseExact(sd.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sdv))
                {
                    brief.StartDate = sdv; changed = true;
                    if (root.TryGetProperty("end_date", out var ed) && DateTime.TryParseExact(ed.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var edv) && edv > sdv)
                    {
                        brief.EndDate = edv;
                        brief.TotalNights = (int)(edv - sdv).TotalDays;
                    }
                }
                if (brief.TotalPax == 0 && root.TryGetProperty("pax", out var px) && px.TryGetInt32(out var pxv) && pxv > 0) { brief.TotalPax = pxv; changed = true; }
                if (changed)
                {
                    if (brief.TotalNights == 0) brief.TotalNights = brief.Legs.Sum(l => l.Nights);
                    ItineraryBriefExtractor.AssignDates(brief);
                    brief.ExtractionMethod += $" + LLM refinement ({_llm.GetConfiguredModelName()})";
                    brief.Warnings.RemoveAll(w => w.StartsWith("No European overnight city") || w.StartsWith("No travel dates") || w.StartsWith("Group size"));
                    brief.Confidence = Math.Max(brief.Confidence, 0.75);
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is OperationCanceledException || ex is System.Net.Http.HttpRequestException || ex is InvalidOperationException)
            {
                _log?.LogDebug(ex, "LLM brief refinement skipped");
            }
        }

        // ───────────────────────── 2. Hotel stay requests ─────────────────────────

        public List<int> ResolveStars(ItineraryBrief brief, bool includeComparison)
        {
            var stars = brief.StarPreferences.Where(s => s >= 2 && s <= 5).Distinct().OrderBy(s => s).ToList();
            if (stars.Count == 0) stars = new List<int> { 3, 4 };
            if (includeComparison && stars.Count == 1 && (stars[0] == 3 || stars[0] == 4)) stars.Add(stars[0] == 3 ? 4 : 3);
            return stars.OrderBy(s => s).ToList();
        }

        public List<HotelStayRequest> BuildHotelRequests(ItineraryBrief brief, bool includeComparisonStar = true)
        {
            var list = new List<HotelStayRequest>();
            var stars = ResolveStars(brief, includeComparisonStar);
            foreach (var leg in brief.Legs.Where(l => !l.IsTransitOnly && l.Nights > 0 && l.CheckIn.HasValue && l.CheckOut.HasValue))
            {
                foreach (var star in stars)
                {
                    list.Add(new HotelStayRequest
                    {
                        RequestId = $"HSR-{leg.Order:D2}-{EuCityGazetteer.Fold(leg.City).Replace(' ', '-')}-{star}S",
                        LegOrder = leg.Order,
                        City = leg.City,
                        CountryCode = leg.CountryCode,
                        CheckIn = leg.CheckIn!.Value,
                        CheckOut = leg.CheckOut!.Value,
                        Nights = leg.Nights,
                        StarRating = star,
                        DblRooms = brief.RoomMix.DblRooms,
                        TplRooms = brief.RoomMix.TplRooms,
                        SglRooms = brief.RoomMix.SglRooms,
                        TotalPax = brief.TotalPax,
                        MealPlan = brief.MealPlan,
                        Currency = _pricing.Options.Currency,
                        AreaHint = leg.AreaHint,
                        CityCenterLat = leg.Latitude,
                        CityCenterLon = leg.Longitude
                    });
                }
            }
            return list;
        }

        // ───────────────────────── 3. Pricing & package tiers ─────────────────────────

        public async Task<SoftBookingQuoteResult> QuoteAsync(ItineraryBrief brief, SoftBookingQuoteOptions options, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            var result = new SoftBookingQuoteResult { Brief = brief, TargetMarginPct = options.TargetMarginPct };
            var live = options.MasterDataOnly ? null : _pricing.GetLiveProvider();
            result.LiveProviderConfigured = live != null;
            result.PrimaryProvider = options.MasterDataOnly ? "MasterData (operator choice)" : (live?.Name ?? "MasterData / Estimate (no live provider configured)");
            if (!options.MasterDataOnly && live == null)
                result.ProviderMessages.Add("No live hotel price provider is configured (HotelPricing:SerpApi:ApiKey). Prices come from Master Data where available, otherwise they are flagged as ESTIMATES.");

            if (!brief.StartDate.HasValue)
            {
                result.ProviderMessages.Add("Cannot price hotels without travel dates. Add a check-in date (e.g. 'from 2026-12-14 to 2026-12-18').");
                result.Markdown = RenderMarkdown(result);
                return result;
            }

            result.HotelRequests = BuildHotelRequests(brief, options.IncludeComparisonStar);
            var choicesByRequest = new Dictionary<string, List<SoftBookingHotelChoice>>();

            using var gate = new SemaphoreSlim(4, 4);
            var tasks = result.HotelRequests.Select(async req =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    var outcome = await _pricing.SearchAsync(req, options.MasterDataOnly, ct);
                    return (req, outcome);
                }
                finally { gate.Release(); }
            }).ToList();

            foreach (var (req, outcome) in await Task.WhenAll(tasks))
            {
                var candidates = outcome.Candidates;
                if (!string.IsNullOrWhiteSpace(outcome.Error)) result.ProviderMessages.Add($"{req.City} {req.StarRating}★: {outcome.Error}");
                if (candidates.Count == 0)
                {
                    candidates = new List<HotelPriceCandidate> { BuildEstimate(req) };
                    result.AnyEstimates = true;
                }
                choicesByRequest[req.RequestId] = RankAndPrice(req, candidates);
            }

            var stars = ResolveStars(brief, options.IncludeComparisonStar);
            int pax = Math.Max(1, brief.TotalPax > 0 ? brief.TotalPax : brief.RoomMix.CapacityPax);
            int totalNights = Math.Max(1, brief.Legs.Where(l => !l.IsTransitOnly).Sum(l => l.Nights));
            foreach (var star in stars)
            {
                for (int rank = 1; rank <= 3; rank++)
                {
                    var cityHotels = new List<SoftBookingHotelChoice>();
                    foreach (var req in result.HotelRequests.Where(r => r.StarRating == star).OrderBy(r => r.LegOrder))
                    {
                        var opts = choicesByRequest[req.RequestId];
                        var pick = opts.FirstOrDefault(o => o.AlternativeRank == rank) ?? opts.Last();
                        cityHotels.Add(pick);
                    }
                    if (cityHotels.Count == 0) continue;
                    if (rank > 1 && cityHotels.All(c => c.AlternativeRank != rank)) continue; // no distinct alternative available anywhere

                    decimal total = Math.Round(cityHotels.Sum(c => c.StayTotal), 2);
                    int roomNights = Math.Max(1, cityHotels.Sum(c => (c.Request.DblRooms + c.Request.TplRooms + c.Request.SglRooms) * c.Request.Nights));
                    decimal perPax = Math.Round(total / pax, 2);
                    result.Tiers.Add(new SoftBookingPackageTier
                    {
                        TierKey = $"{star}star-alt{rank}",
                        StarRating = star,
                        AlternativeRank = rank,
                        AlternativeLabel = AltLabels[rank - 1],
                        TotalHotelCostEur = total,
                        HotelCostPerPaxEur = perPax,
                        BlendedEurPerRoomNight = Math.Round(total / roomNights, 2),
                        BlendedEurPerPaxNight = Math.Round(total / (pax * totalNights), 2),
                        SuggestedSellPerPaxEur = options.TargetMarginPct < 100m ? Math.Round(perPax / (1m - options.TargetMarginPct / 100m), 2) : perPax,
                        ContainsEstimates = cityHotels.Any(c => c.Hotel.IsEstimate),
                        CityHotels = cityHotels
                    });
                }
            }

            sw.Stop();
            result.ElapsedMs = (int)sw.ElapsedMilliseconds;
            result.Markdown = RenderMarkdown(result);
            return result;
        }

        private HotelPriceCandidate BuildEstimate(HotelStayRequest req)
        {
            decimal base3 = EuCityGazetteer.Fold(req.City) switch
            {
                "zurich" or "geneva" or "oslo" or "paris" or "london" => 118m,
                "venice" or "rome" or "florence" or "milan" or "vienna" or "amsterdam" or "munich" or "copenhagen" or "barcelona" => 94m,
                "naples" or "seville" or "granada" or "malaga" or "madrid" or "lisbon" or "dubrovnik" or "prague" => 82m,
                _ => 74m
            };
            decimal starMult = req.StarRating >= 5 ? 1.9m : req.StarRating == 4 ? 1.38m : req.StarRating <= 2 ? 0.8m : 1m;
            return new HotelPriceCandidate
            {
                HotelName = $"⚠ ESTIMATE — no live {req.StarRating}★ price for {req.City}",
                City = req.City,
                StarRating = req.StarRating,
                NightlyRateDouble = Math.Round(base3 * starMult, 2),
                Provider = "Estimate",
                IsEstimate = true,
                RoomTypeRatesEstimated = true
            };
        }

        private List<SoftBookingHotelChoice> RankAndPrice(HotelStayRequest req, List<HotelPriceCandidate> candidates)
        {
            var opt = _pricing.Options;
            var pool = candidates.Where(c => c.NightlyRateDouble > 0).GroupBy(c => c.HotelName).Select(g => g.OrderBy(x => x.NightlyRateDouble).First()).ToList();
            if (pool.Count == 0) pool = candidates.Take(1).ToList();

            decimal minP = pool.Min(c => c.NightlyRateDouble), maxP = pool.Max(c => c.NightlyRateDouble);
            double maxD = pool.Where(c => c.DistanceToCenterKm.HasValue).Select(c => c.DistanceToCenterKm!.Value).DefaultIfEmpty(0).Max();
            double Score(HotelPriceCandidate c)
            {
                double pn = maxP > minP ? (double)((c.NightlyRateDouble - minP) / (maxP - minP)) : 0;
                double dn = c.DistanceToCenterKm.HasValue && maxD > 0 ? c.DistanceToCenterKm.Value / maxD : 0.5;
                return (pn * 0.65) + (dn * 0.35);
            }

            var picks = new List<HotelPriceCandidate>();
            var best = pool.OrderBy(Score).First();
            picks.Add(best);
            var rest = pool.Where(c => !picks.Contains(c)).ToList();
            var central = rest.Where(c => c.DistanceToCenterKm.HasValue).OrderBy(c => c.DistanceToCenterKm).FirstOrDefault()
                          ?? rest.OrderBy(c => c.NightlyRateDouble).FirstOrDefault();
            if (central != null) picks.Add(central);
            rest = pool.Where(c => !picks.Contains(c)).ToList();
            decimal median = pool.OrderBy(c => c.NightlyRateDouble).ElementAt(pool.Count / 2).NightlyRateDouble;
            var top = rest.Where(c => c.NightlyRateDouble <= median * 1.6m).OrderByDescending(c => c.GuestRating ?? 0).ThenBy(c => c.NightlyRateDouble).FirstOrDefault()
                      ?? rest.OrderByDescending(c => c.GuestRating ?? 0).FirstOrDefault();
            if (top != null) picks.Add(top);

            var result = new List<SoftBookingHotelChoice>();
            for (int i = 0; i < picks.Count; i++)
            {
                var h = picks[i];
                decimal dbl = h.NightlyRateDouble;
                decimal sgl = Math.Round(h.NightlyRateSingle ?? dbl * opt.SingleRateFactor, 2);
                decimal tpl = Math.Round(h.NightlyRateTriple ?? dbl * opt.TripleRateFactor, 2);
                decimal nightly = Math.Round((req.DblRooms * dbl) + (req.TplRooms * tpl) + (req.SglRooms * sgl), 2);
                result.Add(new SoftBookingHotelChoice
                {
                    AlternativeRank = i + 1,
                    AlternativeLabel = AltLabels[i],
                    Request = req,
                    Hotel = h,
                    DblRate = dbl,
                    SglRate = sgl,
                    TplRate = tpl,
                    NightlyTotal = nightly,
                    StayTotal = Math.Round(nightly * Math.Max(1, req.Nights), 2)
                });
            }
            return result;
        }

        // ───────────────────────── 4. Persistence ─────────────────────────

        public async Task<ProjectItinerary> SaveToProjectAsync(int projectId, SoftBookingQuoteResult quote, string? tierKey, CancellationToken ct)
        {
            var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct)
                          ?? throw new KeyNotFoundException($"Project #{projectId} not found.");
            var tier = quote.Tiers.FirstOrDefault(t => t.TierKey == tierKey)
                       ?? quote.Tiers.Where(t => t.StarRating == 4 && t.AlternativeRank == 1).FirstOrDefault()
                       ?? quote.Tiers.FirstOrDefault()
                       ?? throw new InvalidOperationException("The quote has no priced tiers to save.");

            var days = new List<object>();
            int dayNo = 1;
            var b = quote.Brief;
            foreach (var leg in b.Legs)
            {
                if (leg.IsTransitOnly)
                {
                    days.Add(new { DayNumber = dayNo, Title = $"Day {dayNo}: visit {leg.City}", City = leg.City, OvernightCity = "", MealsIncluded = "", TransitLeg = leg.City, DrivingHours = 0, Description = $"Day visit / transit stop in {leg.City} (no overnight)." });
                    continue;
                }
                var hotel = tier.CityHotels.FirstOrDefault(h => h.Request.LegOrder == leg.Order);
                for (int n = 0; n < leg.Nights; n++)
                {
                    days.Add(new
                    {
                        DayNumber = dayNo,
                        Title = $"Day {dayNo}: {leg.City}",
                        City = leg.City,
                        OvernightCity = leg.City,
                        MealsIncluded = "Breakfast",
                        TransitLeg = "",
                        DrivingHours = 0,
                        Description = hotel != null
                            ? $"Overnight {leg.City} — {hotel.Hotel.HotelName} ({hotel.Hotel.StarRating}★), soft-booking DBL €{hotel.DblRate:F2}/room/night [{hotel.Hotel.Provider}]"
                            : $"Overnight {leg.City}",
                        SoftBookingHotel = hotel?.Hotel.HotelName,
                        SoftBookingProvider = hotel?.Hotel.Provider,
                        SoftBookingDblRate = hotel?.DblRate,
                        CheckIn = leg.CheckIn?.ToString("yyyy-MM-dd"),
                        CheckOut = leg.CheckOut?.ToString("yyyy-MM-dd")
                    });
                    dayNo++;
                }
            }
            var lastLeg = b.Legs.LastOrDefault(l => !l.IsTransitOnly);
            if (lastLeg != null) days.Add(new { DayNumber = dayNo, Title = $"Day {dayNo}: Departure", City = lastLeg.City, OvernightCity = "", MealsIncluded = "Breakfast", TransitLeg = "Departure", DrivingHours = 0, Description = "Check-out and departure." });

            int count = await _db.ProjectItineraries.CountAsync(i => i.ProjectId == projectId, ct);
            string slug = Regex.Replace(project.ProjectCode ?? $"P{projectId}", @"[^A-Za-z0-9]", "");
            var itin = new ProjectItinerary
            {
                ProjectId = projectId,
                Title = $"{string.Join("-", b.Legs.Where(l => !l.IsTransitOnly).Select(l => l.City))} Soft-Booking ({tier.StarRating}★ {tier.AlternativeLabel})",
                ItineraryCode = $"ITN-{(slug.Length > 20 ? slug[..20] : slug)}-SB{count + 1:D2}",
                Destination = string.Join(" - ", b.Legs.Select(l => l.City)),
                DurationDays = b.TotalNights + 1,
                DurationNights = b.TotalNights,
                Season = b.StartDate.HasValue ? $"{b.StartDate:dd MMM yyyy} – {b.EndDate:dd MMM yyyy}" : "Unscheduled",
                TargetPax = Math.Max(1, b.TotalPax),
                EstimatedCostPerPax = tier.HotelCostPerPaxEur,
                EstimatedSellPricePerPax = tier.SuggestedSellPerPaxEur,
                TargetMarginPct = quote.TargetMarginPct,
                Status = "Proposed",
                Description = $"Soft-booking hotel quote ({quote.PrimaryProvider}) — hotels only, no booking made. Rooms: {b.RoomMix.DblRooms} DBL / {b.RoomMix.TplRooms} TPL / {b.RoomMix.SglRooms} SGL. Total hotel cost €{tier.TotalHotelCostEur:N2}{(tier.ContainsEstimates ? " (contains ESTIMATES)" : "")}.",
                DaysJson = JsonSerializer.Serialize(days),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _db.ProjectItineraries.Add(itin);
            await _db.SaveChangesAsync(ct);
            quote.SavedItineraryId = itin.Id;
            quote.SavedItineraryCode = itin.ItineraryCode;
            return itin;
        }

        // ───────────────────────── 5. Rendering ─────────────────────────

        public static string RenderMarkdown(SoftBookingQuoteResult q)
        {
            var b = q.Brief;
            var sb = new StringBuilder();
            sb.AppendLine($"🏨 **Soft-Booking Itinerary Quote — {b.RouteLabel}**");
            sb.AppendLine();
            sb.AppendLine($"- **Source:** {(b.SourceFile ?? b.SourceItineraryCode ?? "prompt")} · extraction: {b.ExtractionMethod} (confidence {b.Confidence:P0})");
            sb.AppendLine($"- **Dates:** {(b.StartDate.HasValue ? $"{b.StartDate:ddd dd MMM yyyy} → {b.EndDate:ddd dd MMM yyyy}" : "⚠ not specified")} · **{b.TotalNights} nights**");
            sb.AppendLine($"- **Group:** {b.TotalPax} pax · rooms {b.RoomMix.DblRooms} DBL / {b.RoomMix.TplRooms} TPL / {b.RoomMix.SglRooms} SGL ({b.RoomMix.TotalRooms} rooms, {b.RoomMix.Source}) · meals: {b.MealPlan}");
            sb.AppendLine($"- **Price source:** {q.PrimaryProvider} · soft booking only — no prebook, no order, €0 liability");
            if (b.DayTripCities.Count > 0) sb.AppendLine($"- **Day visits (no hotel):** {string.Join(", ", b.DayTripCities)}");
            sb.AppendLine();

            sb.AppendLine("**Overnight stays & hotel requests**");
            sb.AppendLine();
            sb.AppendLine("| # | City | Check-in | Check-out | Nights | Star categories |");
            sb.AppendLine("|:-:|:--|:--|:--|:-:|:--|");
            foreach (var leg in b.Legs)
            {
                var stars = string.Join(", ", q.HotelRequests.Where(r => r.LegOrder == leg.Order).Select(r => $"{r.StarRating}★"));
                sb.AppendLine(leg.IsTransitOnly
                    ? $"| {leg.Order} | {leg.City} | — | — | 0 (day visit) | — |"
                    : $"| {leg.Order} | {leg.City}{(string.IsNullOrEmpty(leg.AreaHint) ? "" : $" ({leg.AreaHint})")} | {leg.CheckIn:dd MMM} | {leg.CheckOut:dd MMM} | {leg.Nights} | {stars} |");
            }
            sb.AppendLine();

            foreach (var star in q.Tiers.Select(t => t.StarRating).Distinct().OrderBy(s => s))
            {
                sb.AppendLine($"**{star}★ options**");
                sb.AppendLine();
                sb.AppendLine("| Option | Hotels | €/room/night | €/pax/night | Hotel total | Hotel cost/pax | Sell/pax @" + q.TargetMarginPct.ToString("0.#", CultureInfo.InvariantCulture) + "% |");
                sb.AppendLine("|:--|:--|--:|--:|--:|--:|--:|");
                foreach (var t in q.Tiers.Where(t => t.StarRating == star).OrderBy(t => t.AlternativeRank))
                {
                    var hotels = string.Join("<br>", t.CityHotels.Select(h =>
                        $"{h.Request.City}: {h.Hotel.HotelName}" +
                        (h.Hotel.GuestRating.HasValue ? $" ({h.Hotel.GuestRating:0.0}★ rev)" : "") +
                        (h.Hotel.DistanceToCenterKm.HasValue ? $", {h.Hotel.DistanceToCenterKm:0.0} km to centre" : "") +
                        $" — DBL €{h.DblRate:N0}"));
                    sb.AppendLine($"| {t.AlternativeLabel}{(t.ContainsEstimates ? " ⚠" : "")} | {hotels} | €{t.BlendedEurPerRoomNight:N2} | €{t.BlendedEurPerPaxNight:N2} | €{t.TotalHotelCostEur:N2} | €{t.HotelCostPerPaxEur:N2} | €{t.SuggestedSellPerPaxEur:N2} |");
                }
                sb.AppendLine();
            }

            var notes = new List<string>();
            if (q.Tiers.Any(t => t.CityHotels.Any(h => h.Hotel.RoomTypeRatesEstimated)))
                notes.Add("Single and triple rates are derived from the double-room market price (SGL ×0.85, TPL ×1.30) — confirm with the hotel.");
            if (q.AnyEstimates) notes.Add("⚠ Rows marked ESTIMATE have no live or contracted price — they are planning placeholders, not market rates.");
            notes.AddRange(b.Warnings);
            notes.AddRange(q.ProviderMessages.Distinct().Take(8));
            notes.Add("Hotel costs only — coach, guides, admissions, city tax and meals are not included in these figures.");
            if (notes.Count > 0)
            {
                sb.AppendLine("**Notes**");
                foreach (var n in notes) sb.AppendLine($"- {n}");
            }
            if (q.SavedItineraryCode != null) sb.AppendLine().AppendLine($"✅ Saved to project as `{q.SavedItineraryCode}`.");
            return sb.ToString();
        }
    }
}
