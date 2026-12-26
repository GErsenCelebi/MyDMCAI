using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.ItineraryCopilot;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Services.RoutePlanning
{
    public class TourRouteMatchCandidateDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public int TourNights { get; set; }
        public int TourDays { get; set; }
        public string ResolvedOriginIata { get; set; } = string.Empty;
        public string ResolvedDestinationIata { get; set; } = string.Empty;
        public string ResolvedCorridorLabel { get; set; } = string.Empty;
        public int? MatchedTemplateId { get; set; }
        public string? MatchedRouteCode { get; set; }
        public string? MatchedSheetName { get; set; }
        public string? MatchedTemplateTitle { get; set; }
        public string MatchMode { get; set; } = "Unmatched"; // Exact | Reversed | Adapted | Unmatched
        public int ConfidenceScore { get; set; }
        public string MatchReason { get; set; } = string.Empty;
        public int ExistingDailyPlansCount { get; set; }
        public int ManualEditedDaysCount { get; set; }
        public List<ExtractedDayDto> PreviewDays { get; set; } = new();
    }

    public class ApplyTourPlanAssignmentDto
    {
        public int TourId { get; set; }
        public int TemplateId { get; set; }
        public string? OverrideMatchMode { get; set; }
        public bool ForceOverwriteManualEdits { get; set; } = false;
    }

    public class ApplyTourPlansRequest
    {
        public List<ApplyTourPlanAssignmentDto> Assignments { get; set; } = new();
    }

    public class ApplyTourPlanOutcomeDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string MatchMode { get; set; } = string.Empty;
        public int CreatedOrUpdatedDaysCount { get; set; }
        public int PreservedManualDaysCount { get; set; }
        public int TourServicesCountBefore { get; set; }
        public int TourServicesCountAfter { get; set; }
        public bool ZeroFinanceMutationVerified => TourServicesCountBefore == TourServicesCountAfter;
    }

    public class UpsertTourDailyPlanDayDto
    {
        public int DayNumber { get; set; }
        public string FromCity { get; set; } = string.Empty;
        public string ToCity { get; set; } = string.Empty;
        public string OvernightCity { get; set; } = string.Empty;
        public string RouteSegment { get; set; } = string.Empty;
        public string ProgramContent { get; set; } = string.Empty;
        public string ActivityType { get; set; } = "Transfer & Sightseeing";
    }

    /// <summary>
    /// Resolves noisy Tour Destinations / Airport Strings ("Büyük Avrupa (VIE-BER)", "MUNZRH", mojibake UTF-8),
    /// scores exact/reversed/adapted route-template matches, and applies dated TourDailyPlans WITHOUT mutating TourServices (Sprint 16 #165).
    /// </summary>
    public class TourRouteMatcherService
    {
        private readonly MyDmcDbContext _db;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly Dictionary<string, string> AirportAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["MUN"] = "MUC",
            ["MIL"] = "MXP",
            ["LIN"] = "MXP",
            ["ROM"] = "FCO",
            ["CIA"] = "FCO",
            ["PAR"] = "CDG",
            ["ORY"] = "CDG",
            ["BVA"] = "CDG",
            ["LON"] = "LHR",
            ["LGW"] = "LHR",
            ["STN"] = "LHR",
            ["LTN"] = "LHR",
            ["STO"] = "ARN",
            ["TXL"] = "BER",
            ["SXF"] = "BER",
            ["PRN"] = "PRG",
            // Poster 2027 corridors
            ["VIE"] = "VIE",
            ["BUD"] = "BUD",
            ["PRG"] = "PRG",
            ["ZRH"] = "ZRH",
            ["MUC"] = "MUC",
            ["FRA"] = "FRA",
            ["BER"] = "BER",
            ["HAM"] = "HAM",
            ["STR"] = "STR",
            ["DUS"] = "DUS",
            ["HAJ"] = "HAJ",
            ["NUE"] = "NUE",
            ["SZG"] = "SZG",
            ["BGY"] = "BGY",
            ["BSL"] = "BSL",
            ["WAW"] = "WAW",
            ["GVA"] = "GVA",
            ["CGN"] = "CGN",
            ["BTS"] = "BTS",
            ["KRK"] = "KRK",
            ["WRO"] = "WRO",
            ["POZ"] = "POZ",
            // Broader European airports
            ["MXP"] = "MXP",
            ["FCO"] = "FCO",
            ["VCE"] = "VCE",
            ["NAP"] = "NAP",
            ["BCN"] = "BCN",
            ["MAD"] = "MAD",
            ["AGP"] = "AGP",
            ["CDG"] = "CDG",
            ["LHR"] = "LHR",
            ["AMS"] = "AMS",
            ["CPH"] = "CPH",
            ["ARN"] = "ARN",
            ["LIS"] = "LIS",
            ["OPO"] = "OPO"
        };

        private static readonly Dictionary<string, string> CityToIata = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Prague"] = "PRG", ["Prag"] = "PRG", ["Praha"] = "PRG",
            ["Vienna"] = "VIE", ["Viyana"] = "VIE", ["Wien"] = "VIE", ["Vien"] = "VIE",
            ["Budapest"] = "BUD", ["Budapeste"] = "BUD", ["Budapeşte"] = "BUD",
            ["Munich"] = "MUC", ["Munih"] = "MUC", ["Münih"] = "MUC", ["Munchen"] = "MUC", ["München"] = "MUC",
            ["Zurich"] = "ZRH", ["Zurih"] = "ZRH", ["Zürih"] = "ZRH",
            ["Berlin"] = "BER",
            ["Frankfurt"] = "FRA",
            ["Hamburg"] = "HAM",
            ["Stuttgart"] = "STR",
            ["Dusseldorf"] = "DUS", ["Düsseldorf"] = "DUS",
            ["Hannover"] = "HAJ", ["Hanover"] = "HAJ",
            ["Nurnberg"] = "NUE", ["Nürnberg"] = "NUE", ["Nuremberg"] = "NUE",
            ["Salzburg"] = "SZG",
            ["Bergamo"] = "BGY",
            ["Basel"] = "BSL",
            ["Warsaw"] = "WAW", ["Varsova"] = "WAW", ["Varşova"] = "WAW",
            ["Geneva"] = "GVA", ["Cenevre"] = "GVA",
            ["Cologne"] = "CGN", ["Koln"] = "CGN", ["Köln"] = "CGN",
            ["Milan"] = "MXP", ["Milano"] = "MXP",
            ["Rome"] = "FCO", ["Roma"] = "FCO",
            ["Venice"] = "VCE", ["Venedik"] = "VCE",
            ["Naples"] = "NAP", ["Napoli"] = "NAP",
            ["Barcelona"] = "BCN", ["Barselona"] = "BCN",
            ["Madrid"] = "MAD",
            ["Malaga"] = "AGP",
            ["Paris"] = "CDG",
            ["London"] = "LHR", ["Londra"] = "LHR",
            ["Amsterdam"] = "AMS",
            ["Copenhagen"] = "CPH", ["Kopenhag"] = "CPH",
            ["Stockholm"] = "ARN", ["Stokholm"] = "ARN",
            ["Lisbon"] = "LIS", ["Lizbon"] = "LIS",
            ["Porto"] = "OPO"
        };

        private static readonly Regex CityLookupRegex = new(
            @"(?<![a-z0-9])(" +
            string.Join("|", CityToIata.Keys
                .Select(EuCityGazetteer.Fold)
                .Distinct()
                .OrderByDescending(k => k.Length)
                .Select(Regex.Escape)) +
            @")(?![a-z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string> FoldedCityToIata = CityToIata
            .GroupBy(kv => EuCityGazetteer.Fold(kv.Key), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);

        private static readonly (string Broken, string Clean)[] MojibakeReplacements =
        {
            ("Ã‡", "Ç"), ("Ã§", "ç"),
            ("Ã–", "Ö"), ("Ã¶", "ö"),
            ("Ãœ", "Ü"), ("Ã¼", "ü"),
            ("Ä°", "İ"), ("Ä±", "ı"),
            ("Åž", "Ş"), ("ÅŸ", "ş"),
            ("Äž", "Ğ"), ("ÄŸ", "ğ"),
            ("â€“", "–"), ("â€”", "—"), ("â†’", "→")
        };

        public TourRouteMatcherService(MyDmcDbContext db)
        {
            _db = db;
        }

        public static string RepairMojibake(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string clean = raw.Trim();
            foreach (var (broken, fixedChar) in MojibakeReplacements)
            {
                clean = clean.Replace(broken, fixedChar, StringComparison.Ordinal);
            }

            if (clean.Contains('Ã') || clean.Contains('Å') || clean.Contains('Ä'))
            {
                try
                {
                    var latinBytes = Encoding.GetEncoding("ISO-8859-1").GetBytes(clean);
                    var utf8 = Encoding.UTF8.GetString(latinBytes);
                    if (!utf8.Contains('\uFFFD')) clean = utf8;
                }
                catch { }
            }

            return clean;
        }

        public static string NormalizeAsciiUpper(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            return s
                .Replace("İ", "I").Replace("ı", "I")
                .Replace("Ş", "S").Replace("ş", "S")
                .Replace("Ğ", "G").Replace("ğ", "G")
                .Replace("Ü", "U").Replace("ü", "U")
                .Replace("Ö", "O").Replace("ö", "O")
                .Replace("Ç", "C").Replace("ç", "C")
                .ToUpperInvariant();
        }

        public static string NormalizeAirport(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return string.Empty;
            var t = NormalizeAsciiUpper(token).Trim();
            return AirportAliases.TryGetValue(t, out var mapped) ? mapped : t;
        }

        private static readonly HashSet<string> TurkishHubIatas = new(StringComparer.OrdinalIgnoreCase)
        {
            "IST", "SAW", "ESB", "ADB", "AYT"
        };

        public static string? ExtractSheetName(string? variantKey)
        {
            if (string.IsNullOrWhiteSpace(variantKey)) return null;
            const string prefix = "Sheet:";
            return variantKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? variantKey[prefix.Length..].Trim()
                : null;
        }

        public static string NormalizeCompactCode(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var upper = NormalizeAsciiUpper(RepairMojibake(value));
            var sb = new StringBuilder(upper.Length);
            foreach (char c in upper)
            {
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public static (string OriginIata, string DestinationIata) ExtractIataPairFromText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return (string.Empty, string.Empty);
            string upper = NormalizeAsciiUpper(RepairMojibake(text));
            foreach (Match m in Regex.Matches(upper, @"(?<![A-Z])([A-Z]{3})\s*(?:-->|->|→|–|—|-|/)\s*([A-Z]{3})(?![A-Z])"))
            {
                if (AirportAliases.TryGetValue(m.Groups[1].Value, out var o)
                    && AirportAliases.TryGetValue(m.Groups[2].Value, out var d))
                {
                    return (o, d);
                }
            }
            return (string.Empty, string.Empty);
        }

        public static (string OriginIata, string DestinationIata) ExtractEuCorridorFromText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return (string.Empty, string.Empty);
            string clean = RepairMojibake(text);
            string folded = EuCityGazetteer.Fold(clean);
            var euStops = new List<string>();
            foreach (Match m in CityLookupRegex.Matches(folded))
            {
                if (FoldedCityToIata.TryGetValue(m.Value, out var iata)
                    && !TurkishHubIatas.Contains(iata))
                {
                    euStops.Add(iata);
                }
            }

            if (euStops.Count >= 1)
            {
                return (euStops[0], euStops[^1]);
            }

            return ExtractIataPairFromText(clean);
        }

        public static int GetSheetNameTourCodeMatchStrength(string? tourCode, string? sheetName)
        {
            if (string.IsNullOrWhiteSpace(tourCode) || string.IsNullOrWhiteSpace(sheetName)) return 0;

            string codeClean = NormalizeAsciiUpper(RepairMojibake(tourCode)).Trim();
            string sheetClean = NormalizeAsciiUpper(RepairMojibake(sheetName)).Trim();
            string compactTour = NormalizeCompactCode(codeClean);
            string compactSheet = NormalizeCompactCode(sheetClean);
            if (compactTour.Length == 0 || compactSheet.Length < 2) return 0;

            if (compactTour.Equals(compactSheet, StringComparison.Ordinal))
            {
                return 2;
            }

            // Clean prefix (e.g. sheet "PVB" matches "PVB10012027" or "PVB-1", but NOT "BER" vs "BERNINA")
            if (compactTour.StartsWith(compactSheet, StringComparison.Ordinal))
            {
                if (compactTour.Length == compactSheet.Length
                    || char.IsDigit(compactTour[compactSheet.Length])
                    || Regex.IsMatch(codeClean, $@"^{Regex.Escape(sheetClean)}(?![A-Z])"))
                {
                    return 2;
                }
            }

            // Delimited token anywhere in TourCode (e.g. "OA-PVB-2027")
            if (Regex.IsMatch(codeClean, $@"(?<![A-Z0-9]){Regex.Escape(sheetClean)}(?![A-Z])"))
            {
                return codeClean.StartsWith(sheetClean, StringComparison.Ordinal) ? 2 : 1;
            }

            // Embedded >=5-char route token (e.g. sheet "BGYBSL" inside "BerninaBGYBSL2027")
            if (compactSheet.Length >= 5 && compactTour.Contains(compactSheet, StringComparison.Ordinal))
            {
                return 1;
            }

            // Alias-normalized 6-letter corridor check (e.g. sheet "MUCZRH" vs "MUNZRH07032027")
            if (compactSheet.Length == 6
                && AirportAliases.TryGetValue(compactSheet[..3], out var sOrig)
                && AirportAliases.TryGetValue(compactSheet[3..], out var sDest))
            {
                string canonicalSheet = sOrig + sDest;
                foreach (Match m in Regex.Matches(compactTour, @"(?=([A-Z]{3})([A-Z]{3})(?=\d|$))"))
                {
                    if (AirportAliases.TryGetValue(m.Groups[1].Value, out var tOrig)
                        && AirportAliases.TryGetValue(m.Groups[2].Value, out var tDest)
                        && string.Equals(tOrig + tDest, canonicalSheet, StringComparison.Ordinal))
                    {
                        return m.Index == 0 ? 2 : 1;
                    }
                }
            }

            return 0;
        }

        public static (string OriginIata, string DestinationIata, string CorridorLabel) ResolveTourCorridor(Tour tour)
        {
            string destClean = RepairMojibake(tour.Destination);
            string tourCodeClean = RepairMojibake(tour.TourCode);
            string destUpper = NormalizeAsciiUpper(destClean);
            string codeUpper = NormalizeAsciiUpper(tourCodeClean);

            // 1. Explicit delimited IATA pair override in Destination e.g. "(VIE-BER)", "(SZG-BUD)", "VİE-BER", "(STR–STR)"
            foreach (Match m in Regex.Matches(destUpper, @"(?=(?<![A-Z])([A-Z]{3})\s*(?:-|–|—|→|->|/)\s*([A-Z]{3})(?![A-Z]))"))
            {
                string raw1 = m.Groups[1].Value;
                string raw2 = m.Groups[2].Value;
                if (AirportAliases.TryGetValue(raw1, out var o) && AirportAliases.TryGetValue(raw2, out var d))
                {
                    return (o, d, $"{o} → {d} (Explicit Pair Override)");
                }
            }

            // 2a. Explicit delimited IATA pair in TourCode e.g. "OA-BUD-PRG-1", "BAV-STR-STR-YIL-1", "KAV-HAM-BER-YIL-1"
            foreach (Match m in Regex.Matches(codeUpper, @"(?=(?<![A-Z])([A-Z]{3})\s*(?:-|–|—|→|->|/)\s*([A-Z]{3})(?![A-Z]))"))
            {
                string raw1 = m.Groups[1].Value;
                string raw2 = m.Groups[2].Value;
                if (AirportAliases.TryGetValue(raw1, out var o) && AirportAliases.TryGetValue(raw2, out var d))
                {
                    return (o, d, $"{o} → {d} (TourCode Pair {raw1}-{raw2})");
                }
            }

            // 2b. Concatenated 6-letter IATA token in TourCode e.g. "HAMBER01042027-11133", "STRSTR23012027-9297", "MUNZRH07032027", "BerninaBGYBSL..."
            foreach (Match m in Regex.Matches(codeUpper, @"(?=([A-Z]{3})([A-Z]{3})(?=\d|-|_|\s|$))"))
            {
                string p1 = m.Groups[1].Value;
                string p2 = m.Groups[2].Value;
                if (AirportAliases.TryGetValue(p1, out var o) && AirportAliases.TryGetValue(p2, out var d))
                {
                    return (o, d, $"{o} → {d} (Concatenated Token {p1}{p2})");
                }
            }

            // 3. ArrivalAirport + DepartureAirport columns on Tour
            if (!string.IsNullOrWhiteSpace(tour.ArrivalAirport) && !string.IsNullOrWhiteSpace(tour.DepartureAirport))
            {
                string o = NormalizeAirport(Regex.Match(NormalizeAsciiUpper(tour.ArrivalAirport), @"[A-Z]{3}").Value);
                string d = NormalizeAirport(Regex.Match(NormalizeAsciiUpper(tour.DepartureAirport), @"[A-Z]{3}").Value);
                if (AirportAliases.ContainsKey(o) && AirportAliases.ContainsKey(d))
                {
                    return (o, d, $"{o} → {d} (Flight Airports)");
                }
            }

            // 4. Ordered city occurrences in Destination (collapse adjacent duplicates only, preserving loops like Stuttgart-Munich-Stuttgart)
            string foldedDest = EuCityGazetteer.Fold(destClean);
            var ordered = new List<string>();
            foreach (Match m in CityLookupRegex.Matches(foldedDest))
            {
                if (FoldedCityToIata.TryGetValue(m.Groups[1].Value, out var iata))
                {
                    if (ordered.Count == 0 || ordered[^1] != iata)
                    {
                        ordered.Add(iata);
                    }
                }
            }
            if (ordered.Count >= 2)
            {
                return (ordered[0], ordered[^1], $"{ordered[0]} → {ordered[^1]} (Destination Cities)");
            }
            if (ordered.Count == 1)
            {
                return (ordered[0], ordered[0], $"{ordered[0]} (Single City Hub)");
            }

            // 5. Legacy BVP/PVB TourCode prefix or exact token fallback when Destination does not specify cities/airports
            if (Regex.IsMatch(codeUpper, @"^BVP(?:\d|-|$)") || Regex.IsMatch(destUpper, @"\bBVP\b"))
            {
                return ("BUD", "PRG", "BUD → PRG (Legacy BVP Prefix)");
            }
            if (Regex.IsMatch(codeUpper, @"^PVB(?:\d|-|$)") || Regex.IsMatch(destUpper, @"\bPVB\b"))
            {
                return ("PRG", "BUD", "PRG → BUD (Legacy PVB Prefix)");
            }

            return (string.Empty, string.Empty, destClean);
        }

        public async Task<List<TourRouteMatchCandidateDto>> MatchToursAsync(
            IEnumerable<int>? tourIds = null,
            int? projectId = null,
            CancellationToken ct = default,
            IEnumerable<int>? templateIds = null,
            bool onlyWithoutDailyPlan = true)
        {
            var query = _db.Tours.AsNoTracking().AsQueryable();
            if (projectId.HasValue) query = query.Where(t => t.ProjectId == projectId.Value);
            if (tourIds != null)
            {
                var idList = tourIds.Distinct().ToList();
                if (idList.Count > 0) query = query.Where(t => idList.Contains(t.Id));
            }
            if (onlyWithoutDailyPlan)
            {
                query = query.Where(t => !_db.TourDailyPlans.Any(p =>
                    p.TourId == t.Id &&
                    ((p.ProgramContent != null && p.ProgramContent.Trim() != "") ||
                     (p.RouteSegment != null && p.RouteSegment.Trim() != ""))));
            }

            var tours = await query.OrderBy(t => t.ArrivalDate).Take(1000).ToListAsync(ct);
            var tplQuery = _db.RoutePlanTemplates.AsNoTracking().AsQueryable();
            if (templateIds != null)
            {
                var tplIdSet = templateIds.Where(id => id > 0).ToHashSet();
                if (tplIdSet.Count > 0)
                {
                    tplQuery = tplQuery.Where(t => tplIdSet.Contains(t.Id));
                }
            }
            var templates = await tplQuery.OrderBy(t => t.Id).ToListAsync(ct);
            var tIds = tours.Select(t => t.Id).ToList();
            var existingPlans = await _db.TourDailyPlans.AsNoTracking()
                .Where(p => tIds.Contains(p.TourId))
                .ToListAsync(ct);

            var results = new List<TourRouteMatchCandidateDto>();
            foreach (var tour in tours)
            {
                var plansForTour = existingPlans.Where(p => p.TourId == tour.Id).ToList();
                results.Add(MatchSingleTour(tour, templates, plansForTour));
            }
            return results;
        }

        public async Task<int> CountAlreadyPlannedToursAsync(
            IEnumerable<int>? tourIds = null,
            int? projectId = null,
            CancellationToken ct = default)
        {
            var query = _db.Tours.AsNoTracking().AsQueryable();
            if (projectId.HasValue) query = query.Where(t => t.ProjectId == projectId.Value);
            if (tourIds != null)
            {
                var idList = tourIds.Distinct().ToList();
                if (idList.Count > 0) query = query.Where(t => idList.Contains(t.Id));
            }

            return await query.CountAsync(t => _db.TourDailyPlans.Any(p =>
                p.TourId == t.Id &&
                ((p.ProgramContent != null && p.ProgramContent.Trim() != "") ||
                 (p.RouteSegment != null && p.RouteSegment.Trim() != ""))), ct);
        }

        public static TourRouteMatchCandidateDto MatchSingleTour(
            Tour tour,
            IReadOnlyList<RoutePlanTemplate> templates,
            IReadOnlyList<TourDailyPlan> existingPlans)
        {
            int rawNights = (int)Math.Round((tour.EndDate.Date - tour.ArrivalDate.Date).TotalDays);
            string destClean = RepairMojibake(tour.Destination);
            var (origIata, destIata, corridorLabel) = ResolveTourCorridor(tour);

            if (rawNights <= 0)
            {
                return new TourRouteMatchCandidateDto
                {
                    TourId = tour.Id,
                    TourCode = tour.TourCode,
                    Destination = destClean,
                    TourNights = rawNights,
                    TourDays = rawNights + 1,
                    ResolvedOriginIata = origIata,
                    ResolvedDestinationIata = destIata,
                    ResolvedCorridorLabel = corridorLabel,
                    MatchMode = "Unmatched",
                    ConfidenceScore = 0,
                    MatchReason = $"Invalid or 0-night tour duration ({rawNights}N).",
                    ExistingDailyPlansCount = existingPlans.Count,
                    ManualEditedDaysCount = existingPlans.Count(p => p.IsManuallyEdited),
                    PreviewDays = new List<ExtractedDayDto>()
                };
            }

            int tourNights = rawNights;
            int tourDays = tourNights + 1;
            bool mentionsBratislava = destClean.Contains("Bratislava", StringComparison.OrdinalIgnoreCase);

            RoutePlanTemplate? bestTemplate = null;
            string bestMode = "Unmatched";
            int bestScore = 0;
            string bestReason = "No EU route template matched tour airports or city corridor.";

            var orderedTemplates = templates
                .OrderByDescending(t => ExtractSheetName(t.VariantKey) != null)
                .ThenByDescending(t => t.UpdatedAtUtc)
                .ToList();

            foreach (var tpl in orderedTemplates)
            {
                string tOrig = NormalizeAirport(tpl.OriginIata);
                string tDest = NormalizeAirport(tpl.DestinationIata);
                // Handle anomaly template (e.g., BUDPRG poster printed 17N/8D -> real nights = Days - 1 = 7)
                bool isAnomaly = tpl.Days > 1 && Math.Abs(tpl.Nights - (tpl.Days - 1)) > 2;
                int effectiveTemplateNights = isAnomaly ? tpl.Days - 1 : tpl.Nights;
                int effDiff = Math.Abs(effectiveTemplateNights - tourNights);
                bool tplIsBratislava = (tpl.Title?.Contains("Bratislava", StringComparison.OrdinalIgnoreCase) ?? false)
                    || (tpl.VariantKey?.Contains("Bratislava", StringComparison.OrdinalIgnoreCase) ?? false);
                int bratislavaBonus = (mentionsBratislava && tplIsBratislava) ? 5 : 0;

                // Tier 0: Direct TourCode <-> Excel Worksheet Name matching (handles PVB/BVP/BerninaBGYBSL etc.)
                string? sheetName = ExtractSheetName(tpl.VariantKey);
                int sheetMatchStrength = sheetName != null
                    ? GetSheetNameTourCodeMatchStrength(tour.TourCode, sheetName)
                    : 0;
                if (sheetMatchStrength > 0)
                {
                    int baseSheetScore = sheetMatchStrength == 2 ? 120 : 114;
                    int score;
                    string mode;
                    string reason;
                    if (effDiff == 0)
                    {
                        score = baseSheetScore + 10;
                        mode = "Exact";
                        reason = $"TourCode '{tour.TourCode}' matched Excel worksheet '{sheetName}' ({effectiveTemplateNights}N/{tpl.Days}D exact duration).";
                    }
                    else if (effDiff <= 2)
                    {
                        score = baseSheetScore - (effDiff * 4);
                        mode = "Adapted";
                        reason = $"TourCode '{tour.TourCode}' matched Excel worksheet '{sheetName}', adapted from {effectiveTemplateNights}N to {tourNights}N (±{effDiff}N).";
                    }
                    else if (effDiff == 3)
                    {
                        score = baseSheetScore - 14;
                        mode = "Adapted";
                        reason = $"TourCode '{tour.TourCode}' matched Excel worksheet '{sheetName}', adapted from {effectiveTemplateNights}N to {tourNights}N (±3N).";
                    }
                    else
                    {
                        score = baseSheetScore - 22;
                        mode = "Adapted";
                        reason = $"TourCode '{tour.TourCode}' matched Excel worksheet '{sheetName}', adapted from {effectiveTemplateNights}N to {tourNights}N.";
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestTemplate = tpl;
                        bestMode = mode;
                        bestReason = reason;
                    }
                    continue;
                }

                if (!string.IsNullOrEmpty(origIata) && !string.IsNullOrEmpty(destIata))
                {
                    if (tOrig == origIata && tDest == destIata && effDiff == 0)
                    {
                        int score = (isAnomaly ? 95 : 99) + bratislavaBonus;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTemplate = tpl;
                            bestMode = "Exact";
                            bestReason = $"Exact corridor ({origIata}→{destIata}) and duration ({tourNights}N/{tourDays}D) match.";
                        }
                    }
                    else if (tOrig == origIata && tDest == destIata && effDiff <= 2)
                    {
                        int score = (isAnomaly ? 80 : 84) - (effDiff * 4) + bratislavaBonus;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTemplate = tpl;
                            bestMode = "Adapted";
                            bestReason = $"Corridor match ({origIata}→{destIata}) adapted from {effectiveTemplateNights}N to {tourNights}N (±{effDiff}N).";
                        }
                    }
                    else if (tOrig == origIata && tDest == destIata && effDiff == 3)
                    {
                        int score = 72 - (isAnomaly ? 2 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTemplate = tpl;
                            bestMode = "Adapted";
                            bestReason = $"Corridor match ({origIata}→{destIata}) adapted from {effectiveTemplateNights}N to {tourNights}N (±3N).";
                        }
                    }
                    else if (tOrig == destIata && tDest == origIata && effDiff <= 2)
                    {
                        int score = (effDiff == 0 ? 90 : 82 - (effDiff * 3)) - (isAnomaly ? 4 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTemplate = tpl;
                            bestMode = "Reversed";
                            bestReason = $"Reverse direction template ({tpl.OriginIata}→{tpl.DestinationIata}) inverted cleanly to {origIata}→{destIata}.";
                        }
                    }
                    else if (tOrig == destIata && tDest == origIata && effDiff == 3)
                    {
                        int score = 70 - (isAnomaly ? 2 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestTemplate = tpl;
                            bestMode = "Reversed";
                            bestReason = $"Reverse direction template ({tpl.OriginIata}→{tpl.DestinationIata}) inverted & adapted (±3N) to {origIata}→{destIata}.";
                        }
                    }
                }
            }

            List<ExtractedDayDto> previewDays = bestTemplate != null
                ? AdaptTemplateDays(bestTemplate, tourDays, bestMode)
                : new List<ExtractedDayDto>();

            return new TourRouteMatchCandidateDto
            {
                TourId = tour.Id,
                TourCode = tour.TourCode,
                Destination = RepairMojibake(tour.Destination),
                TourNights = tourNights,
                TourDays = tourDays,
                ResolvedOriginIata = origIata,
                ResolvedDestinationIata = destIata,
                ResolvedCorridorLabel = corridorLabel,
                MatchedTemplateId = bestTemplate?.Id,
                MatchedRouteCode = bestTemplate?.RouteCode,
                MatchedSheetName = ExtractSheetName(bestTemplate?.VariantKey),
                MatchedTemplateTitle = bestTemplate?.Title,
                MatchMode = bestMode,
                ConfidenceScore = Math.Min(100, bestScore),
                MatchReason = bestReason,
                ExistingDailyPlansCount = existingPlans.Count,
                ManualEditedDaysCount = existingPlans.Count(p => p.IsManuallyEdited),
                PreviewDays = previewDays
            };
        }

        public static List<ExtractedDayDto> AdaptTemplateDays(RoutePlanTemplate template, int targetDays, string matchMode)
        {
            var rawDays = DeserializeDays(template.DaysJson);
            if (rawDays.Count == 0) return new List<ExtractedDayDto>();

            var working = rawDays.Select(d => new ExtractedDayDto
            {
                DayNumber = d.DayNumber,
                FromCity = d.FromCity,
                ToCity = d.ToCity,
                OvernightCity = d.OvernightCity,
                RouteSegment = d.RouteSegment,
                ProgramContent = d.ProgramContent,
                ActivityType = d.ActivityType
            }).ToList();

            if (matchMode.Equals("Reversed", StringComparison.OrdinalIgnoreCase) && working.Count >= 3)
            {
                var arrivalCity = working.Last().FromCity;
                var departureCity = working.First().FromCity;
                var middle = working.Skip(1).Take(working.Count - 2).Reverse()
                    .Select(m => new ExtractedDayDto
                    {
                        FromCity = m.ToCity,
                        ToCity = m.FromCity,
                        OvernightCity = m.FromCity,
                        RouteSegment = $"{m.ToCity} → {m.FromCity}",
                        ProgramContent = $"[Reversed Route] {m.ProgramContent}",
                        ActivityType = m.ActivityType
                    }).ToList();

                var rebuilt = new List<ExtractedDayDto>
                {
                    new()
                    {
                        DayNumber = 1,
                        FromCity = arrivalCity,
                        ToCity = arrivalCity,
                        OvernightCity = arrivalCity,
                        RouteSegment = $"{arrivalCity} Arrival",
                        ProgramContent = $"{arrivalCity} varış, havalimanı karşılama ve şehir panoramik turu.",
                        ActivityType = "Arrival"
                    }
                };
                rebuilt.AddRange(middle);
                rebuilt.Add(new ExtractedDayDto
                {
                    DayNumber = rebuilt.Count + 1,
                    FromCity = departureCity,
                    ToCity = "Departure",
                    OvernightCity = "Return Flight",
                    RouteSegment = $"{departureCity} Departure",
                    ProgramContent = $"{departureCity} havalimanı dönüş transferi.",
                    ActivityType = "Departure"
                });
                working = rebuilt;
            }

            // Expand if tour has +1/+2 nights compared to template
            while (working.Count < targetDays && working.Count >= 2)
            {
                var insertAfterIdx = Math.Max(0, working.Count - 2);
                var anchorCity = string.IsNullOrWhiteSpace(working[insertAfterIdx].OvernightCity)
                    ? working[insertAfterIdx].ToCity
                    : working[insertAfterIdx].OvernightCity;
                working.Insert(insertAfterIdx + 1, new ExtractedDayDto
                {
                    FromCity = anchorCity,
                    ToCity = anchorCity,
                    OvernightCity = anchorCity,
                    RouteSegment = $"{anchorCity} Serbest Zaman & Opsiyonel Keşif",
                    ProgramContent = $"{anchorCity} şehrinde ekstra tam gün kültür, alışveriş ve opsiyonel çevre gezisi (+1 Gece uyarlaması).",
                    ActivityType = "Leisure"
                });
            }

            // Condense least-critical middle leisure day if tour has -1/-2 nights
            while (working.Count > targetDays && working.Count > 2)
            {
                int removeIdx = working.FindIndex(1, working.Count - 2, d =>
                    d.ActivityType.Contains("Leisure", StringComparison.OrdinalIgnoreCase) ||
                    d.ActivityType.Contains("Excursion", StringComparison.OrdinalIgnoreCase));
                if (removeIdx < 1) removeIdx = working.Count - 2;
                working.RemoveAt(removeIdx);
            }

            for (int i = 0; i < working.Count; i++)
            {
                working[i].DayNumber = i + 1;
            }
            return working;
        }

        public async Task<List<ApplyTourPlanOutcomeDto>> ApplyPlansAsync(
            ApplyTourPlansRequest req,
            string updatedBy,
            CancellationToken ct = default)
        {
            var outcomes = new List<ApplyTourPlanOutcomeDto>();
            if (req?.Assignments == null || req.Assignments.Count == 0) return outcomes;

            bool useTx = _db.Database.IsRelational();
            if (!useTx)
            {
                await ExecuteApplyPlansCoreAsync(req, updatedBy, outcomes, ct);
                return outcomes;
            }

            var strategy = _db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                outcomes.Clear();
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                await ExecuteApplyPlansCoreAsync(req, updatedBy, outcomes, ct);
                await tx.CommitAsync(ct);
            });
            return outcomes;
        }

        private async Task ExecuteApplyPlansCoreAsync(
            ApplyTourPlansRequest req,
            string updatedBy,
            List<ApplyTourPlanOutcomeDto> outcomes,
            CancellationToken ct)
        {

            foreach (var item in req.Assignments)
            {
                var tour = await _db.Tours.FirstOrDefaultAsync(t => t.Id == item.TourId, ct);
                var template = await _db.RoutePlanTemplates.FirstOrDefaultAsync(t => t.Id == item.TemplateId, ct);
                if (tour == null || template == null) continue;

                int svcCountBefore = await _db.TourServices.CountAsync(s => s.TourId == tour.Id, ct);
                int tourNights = Math.Max(1, (int)Math.Round((tour.EndDate.Date - tour.ArrivalDate.Date).TotalDays));
                int tourDays = tourNights + 1;

                var existingPlans = await _db.TourDailyPlans
                    .Where(p => p.TourId == tour.Id)
                    .ToListAsync(ct);

                var preview = MatchSingleTour(tour, new[] { template }, existingPlans);
                string effectiveMode = string.IsNullOrWhiteSpace(item.OverrideMatchMode) ? preview.MatchMode : item.OverrideMatchMode.Trim();
                if (effectiveMode == "Unmatched") effectiveMode = "Adapted";

                var generatedDays = AdaptTemplateDays(template, tourDays, effectiveMode);
                int createdOrUpdated = 0;
                int preservedManual = 0;

                foreach (var day in generatedDays)
                {
                    var existingDay = existingPlans.FirstOrDefault(p => p.DayNumber == day.DayNumber);
                    if (existingDay != null && existingDay.IsManuallyEdited && !item.ForceOverwriteManualEdits)
                    {
                        preservedManual++;
                        continue;
                    }

                    DateTime planDate = tour.ArrivalDate.Date.AddDays(day.DayNumber - 1);
                    if (existingDay == null)
                    {
                        _db.TourDailyPlans.Add(new TourDailyPlan
                        {
                            TourId = tour.Id,
                            DayNumber = day.DayNumber,
                            PlanDate = planDate,
                            RouteSegment = day.RouteSegment,
                            FromCity = day.FromCity,
                            ToCity = day.ToCity,
                            OvernightCity = day.OvernightCity,
                            ProgramContent = day.ProgramContent,
                            ActivityType = day.ActivityType,
                            SourceTemplateId = template.Id,
                            MatchMode = effectiveMode,
                            IsManuallyEdited = false,
                            UpdatedAtUtc = DateTime.UtcNow,
                            UpdatedBy = updatedBy
                        });
                    }
                    else
                    {
                        existingDay.PlanDate = planDate;
                        existingDay.RouteSegment = day.RouteSegment;
                        existingDay.FromCity = day.FromCity;
                        existingDay.ToCity = day.ToCity;
                        existingDay.OvernightCity = day.OvernightCity;
                        existingDay.ProgramContent = day.ProgramContent;
                        existingDay.ActivityType = day.ActivityType;
                        existingDay.SourceTemplateId = template.Id;
                        existingDay.MatchMode = effectiveMode;
                        existingDay.IsManuallyEdited = false;
                        existingDay.UpdatedAtUtc = DateTime.UtcNow;
                        existingDay.UpdatedBy = updatedBy;
                    }
                    createdOrUpdated++;
                }

                // Remove leftover days beyond new tourDays (unless manually edited & protected)
                var stale = existingPlans.Where(p => p.DayNumber > tourDays && (!p.IsManuallyEdited || item.ForceOverwriteManualEdits)).ToList();
                if (stale.Count > 0) _db.TourDailyPlans.RemoveRange(stale);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserEmail = updatedBy,
                    Action = "RoutePlanApplied",
                    EntityName = "TourDailyPlan",
                    EntityId = tour.Id.ToString(),
                    Summary = $"Applied template '{template.RouteCode}' ({effectiveMode}) -> {createdOrUpdated} days updated, {preservedManual} manually edited days preserved. Zero TourServices mutations.",
                    Timestamp = DateTime.UtcNow
                });

                await _db.SaveChangesAsync(ct);
                int svcCountAfter = await _db.TourServices.CountAsync(s => s.TourId == tour.Id, ct);

                outcomes.Add(new ApplyTourPlanOutcomeDto
                {
                    TourId = tour.Id,
                    TourCode = tour.TourCode,
                    MatchMode = effectiveMode,
                    CreatedOrUpdatedDaysCount = createdOrUpdated,
                    PreservedManualDaysCount = preservedManual,
                    TourServicesCountBefore = svcCountBefore,
                    TourServicesCountAfter = svcCountAfter
                });
            }

        }

        public async Task<List<TourDailyPlan>> GetTourDailyPlanAsync(int tourId, CancellationToken ct = default)
        {
            return await _db.TourDailyPlans
                .AsNoTracking()
                .Where(p => p.TourId == tourId)
                .OrderBy(p => p.DayNumber)
                .ToListAsync(ct);
        }

        public async Task<TourDailyPlan?> UpsertSingleDayManualAsync(
            int tourId,
            UpsertTourDailyPlanDayDto dto,
            string updatedBy,
            CancellationToken ct = default)
        {
            var tour = await _db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return null;

            int dayNum = Math.Max(1, dto.DayNumber);
            DateTime planDate = tour.ArrivalDate.Date.AddDays(dayNum - 1);
            var existing = await _db.TourDailyPlans.FirstOrDefaultAsync(p => p.TourId == tourId && p.DayNumber == dayNum, ct);

            if (existing == null)
            {
                existing = new TourDailyPlan
                {
                    TourId = tourId,
                    DayNumber = dayNum,
                    PlanDate = planDate,
                    RouteSegment = string.IsNullOrWhiteSpace(dto.RouteSegment) ? $"{dto.FromCity} → {dto.ToCity}".Trim(' ', '→') : dto.RouteSegment.Trim(),
                    FromCity = dto.FromCity?.Trim() ?? string.Empty,
                    ToCity = dto.ToCity?.Trim() ?? string.Empty,
                    OvernightCity = dto.OvernightCity?.Trim() ?? string.Empty,
                    ProgramContent = dto.ProgramContent?.Trim() ?? string.Empty,
                    ActivityType = string.IsNullOrWhiteSpace(dto.ActivityType) ? "Transfer & Sightseeing" : dto.ActivityType.Trim(),
                    MatchMode = "Manual",
                    IsManuallyEdited = true,
                    UpdatedAtUtc = DateTime.UtcNow,
                    UpdatedBy = updatedBy
                };
                _db.TourDailyPlans.Add(existing);
            }
            else
            {
                existing.PlanDate = planDate;
                existing.RouteSegment = string.IsNullOrWhiteSpace(dto.RouteSegment) ? $"{dto.FromCity} → {dto.ToCity}".Trim(' ', '→') : dto.RouteSegment.Trim();
                existing.FromCity = dto.FromCity?.Trim() ?? string.Empty;
                existing.ToCity = dto.ToCity?.Trim() ?? string.Empty;
                existing.OvernightCity = dto.OvernightCity?.Trim() ?? string.Empty;
                existing.ProgramContent = dto.ProgramContent?.Trim() ?? string.Empty;
                existing.ActivityType = string.IsNullOrWhiteSpace(dto.ActivityType) ? existing.ActivityType : dto.ActivityType.Trim();
                existing.MatchMode = "Manual";
                existing.IsManuallyEdited = true;
                existing.UpdatedAtUtc = DateTime.UtcNow;
                existing.UpdatedBy = updatedBy;
            }

            await _db.SaveChangesAsync(ct);
            return existing;
        }

        private static List<ExtractedDayDto> DeserializeDays(string? daysJson)
        {
            if (string.IsNullOrWhiteSpace(daysJson)) return new();
            try
            {
                return JsonSerializer.Deserialize<List<ExtractedDayDto>>(daysJson, JsonOpts) ?? new();
            }
            catch
            {
                return new();
            }
        }
    }
}
