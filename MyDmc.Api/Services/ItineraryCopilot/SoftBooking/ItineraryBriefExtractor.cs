using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    /// <summary>Plain-text extraction for client briefs (.docx paragraphs/tables, .pdf, .txt, .eml, .msg, .md).</summary>
    public static class DocumentTextExtractor
    {
        public static async Task<string> ExtractAsync(Stream stream, string fileName)
        {
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            ms.Position = 0;
            string ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();

            if (ext == ".docx")
            {
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
                var entry = zip.GetEntry("word/document.xml");
                if (entry == null) return string.Empty;
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                string xml = await reader.ReadToEndAsync();
                // Paragraph / table-cell / line breaks become newlines so tables (e.g. rooming grids) stay parseable
                xml = Regex.Replace(xml, @"</w:p>|</w:tc>|<w:br\s*/>|<w:cr\s*/>", "\n");
                xml = Regex.Replace(xml, @"<w:tab\s*/>", " ");
                string text = Regex.Replace(xml, @"<[^>]+>", string.Empty);
                text = WebUtility.HtmlDecode(text);
                return NormalizeLines(text);
            }

            byte[] bytes = ms.ToArray();
            if (ext == ".pdf")
            {
                string raw = Encoding.Latin1.GetString(bytes);
                var sb = new StringBuilder();
                foreach (Match bt in Regex.Matches(raw, @"BT\s*(.*?)\s*ET", RegexOptions.Singleline))
                {
                    foreach (Match tp in Regex.Matches(bt.Groups[1].Value, @"\(([^)]+)\)")) sb.Append(tp.Groups[1].Value).Append(' ');
                    sb.Append('\n');
                }
                return NormalizeLines(sb.ToString());
            }
            if (ext == ".msg")
            {
                string uni = Encoding.Unicode.GetString(bytes);
                var sb = new StringBuilder();
                foreach (Match m in Regex.Matches(uni, @"[\p{L}\p{N}\s,.\-!?:;/@()€*★]{4,}")) sb.AppendLine(m.Value);
                return NormalizeLines(sb.ToString());
            }
            // .txt, .eml, .md, .csv, .rtf → UTF8 text
            return NormalizeLines(Encoding.UTF8.GetString(bytes));
        }

        private static string NormalizeLines(string text)
        {
            var lines = text.Replace("\r", "\n").Split('\n')
                .Select(l => Regex.Replace(l, @"[ \t\u00A0]+", " ").Trim())
                .Where(l => l.Length > 0);
            return string.Join("\n", lines);
        }
    }

    /// <summary>
    /// Deterministic brief extractor: identifies route cities, overnight legs, dates, pax, room mix and star category
    /// from a high-level prompt, an RFP/proposal document or a saved ProjectItinerary (DaysJson).
    /// </summary>
    public static class ItineraryBriefExtractor
    {
        private static readonly string[] NumberWords = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen" };

        private static readonly Dictionary<string, int> Months = BuildMonths();

        private static Dictionary<string, int> BuildMonths()
        {
            var m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void Add(int n, params string[] names) { foreach (var x in names) m[x] = n; }
            Add(1, "january", "jan", "ocak", "gennaio", "januar", "leden", "enero", "janvier");
            Add(2, "february", "feb", "subat", "febbraio", "februar", "unor", "febrero", "fevrier");
            Add(3, "march", "mar", "mart", "marzo", "marz", "brezen", "mars");
            Add(4, "april", "apr", "nisan", "aprile", "duben", "abril", "avril");
            Add(5, "may", "mayis", "maggio", "mai", "kveten", "mayo");
            Add(6, "june", "jun", "haziran", "giugno", "juni", "cerven", "junio", "juin");
            Add(7, "july", "jul", "temmuz", "luglio", "juli", "cervenec", "julio", "juillet");
            Add(8, "august", "aug", "agustos", "agosto", "srpen", "aout");
            Add(9, "september", "sep", "sept", "eylul", "settembre", "zari", "septiembre", "septembre");
            Add(10, "october", "oct", "ekim", "ottobre", "oktober", "okt", "rijen", "octubre", "octobre");
            Add(11, "november", "nov", "kasim", "novembre", "listopad", "noviembre");
            Add(12, "december", "dec", "aralik", "dicembre", "dezember", "dez", "prosinec", "diciembre", "decembre");
            return m;
        }

        private static readonly string MonthAlt = string.Join("|", Months.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));

        // Ambiguous city names that are also common words: only accepted when written capitalised in the source text
        private static readonly HashSet<string> AmbiguousNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "split", "nice", "cork", "bled", "como", "rom", "garda", "bar", "olympia", "capri", "matera"
        };

        public static ItineraryBrief Extract(string? text, string? sourceFile = null)
        {
            var brief = new ItineraryBrief { SourceFile = sourceFile };
            string original = text ?? string.Empty;
            string folded = EuCityGazetteer.Fold(original);
            var lines = folded.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            brief.Title = original.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
            if (brief.Title.Length > 120) brief.Title = brief.Title[..120];

            // 1. Dates & nights
            string coreLine = lines.FirstOrDefault(l => l.StartsWith("core") || l.Contains("core:")) ?? string.Empty;
            var (start, end) = ParseDateRange(coreLine);
            if (!start.HasValue) (start, end) = ParseDateRange(folded);
            brief.StartDate = start;
            brief.EndDate = end;
            int? statedNights = ParseNights(coreLine.Length > 0 ? coreLine : folded);
            if (start.HasValue && end.HasValue && end > start) brief.TotalNights = (int)(end.Value - start.Value).TotalDays;
            else if (statedNights.HasValue) brief.TotalNights = statedNights.Value;
            else
            {
                var days = Regex.Match(folded, @"\b(\d{1,2}|" + string.Join("|", NumberWords) + @")\s*-?\s*(?:days?|gun|giorni|tage?|dni)\b");
                if (days.Success) brief.TotalNights = Math.Max(1, WordOrNumber(days.Groups[1].Value) - 1);
            }
            if (start.HasValue && !end.HasValue && brief.TotalNights > 0) brief.EndDate = start.Value.AddDays(brief.TotalNights);

            // 2. Room mix & pax
            brief.RoomMix = ParseRoomMix(folded);
            brief.TotalPax = ParsePax(folded, brief.RoomMix);
            if (brief.RoomMix.TotalRooms == 0 && brief.TotalPax > 0)
            {
                var mix = RateHawkSoftBookingGateway.SolveRoomMix(brief.TotalPax);
                brief.RoomMix = new ItineraryRoomMix { DblRooms = mix.DblRooms, TplRooms = mix.TplRooms, SglRooms = mix.SglRooms, Source = "Statistical (78% DBL / 16% TPL / 6% SGL)" };
            }
            if (brief.TotalPax > 0 && brief.RoomMix.CapacityPax != brief.TotalPax)
                brief.Warnings.Add($"Room mix sleeps {brief.RoomMix.CapacityPax} guests but the brief states {brief.TotalPax} pax — please confirm rooming.");

            // 3. Star category
            var stars = Regex.Matches(folded, @"\b([2-5])\s*(?:-|\s)?\s*(?:star|stars|stelle|sterne|yildiz|hvezd)|\b([2-5])\s*(?:\*|★)")
                .Select(m => int.Parse(m.Groups[1].Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value))
                .Distinct().OrderBy(x => x).ToList();
            if (stars.Count > 0) brief.StarPreferences = stars;
            if (Regex.IsMatch(folded, @"half[\s-]?board|\bhb\b|yarim pansiyon")) brief.MealPlan = "half-board";

            // 4. Route & overnight legs
            var mentions = FindCityMentions(original, folded);
            var explicitLegs = ParseExplicitNightLegs(folded, original);
            var chain = FindLongestRouteChain(original, lines);
            string titleFolded = EuCityGazetteer.Fold(brief.Title);
            var titleCities = mentions.Where(m => titleFolded.Contains(EuCityGazetteer.Fold(m.City.City))).Select(m => m.City).Distinct().ToList();
            bool singleHubLanguage = Regex.IsMatch(folded, @"without changing hotels|single hub|selected hub|one hotel|same hotel|hub hotel|base hotel|ayni otel|tek otel");

            if (explicitLegs.Count > 0 && explicitLegs.Sum(l => l.Nights) > 0)
            {
                brief.Legs = explicitLegs;
                brief.ExtractionMethod = "Deterministic: explicit 'N nights in City' legs";
            }
            else if (chain.Count >= 2)
            {
                brief.Legs = DistributeNights(chain, Math.Max(1, brief.TotalNights));
                brief.ExtractionMethod = "Deterministic: route chain";
            }
            else if (titleCities.Count == 1 || (singleHubLanguage && mentions.Count > 0) || mentions.Select(m => m.City.City).Distinct().Count() == 1)
            {
                var hub = titleCities.Count == 1 ? titleCities[0] : mentions[0].City;
                brief.Legs = new List<ItineraryStayLeg> { NewLeg(hub, Math.Max(1, brief.TotalNights)) };
                brief.ExtractionMethod = "Deterministic: single-hub stay";
            }
            else if (mentions.Count > 0)
            {
                brief.Legs = new List<ItineraryStayLeg> { NewLeg(mentions[0].City, Math.Max(1, brief.TotalNights)) };
                brief.ExtractionMethod = "Deterministic: first-mentioned city (low confidence)";
                brief.Warnings.Add($"Several places are mentioned; assumed a single base in {mentions[0].City.City}. Please confirm the overnight cities.");
            }
            else
            {
                int targetNights = brief.TotalNights > 0 ? brief.TotalNights : 6;
                var macroMatch = EuTourCorridorSolver.TryMatchRegionsAndCities(original, Math.Max(2, Math.Min(5, targetNights)));
                if (macroMatch.HasExplicitMatch && macroMatch.Cities.Count > 0)
                {
                    var gzList = macroMatch.Cities
                        .Select(c => EuCityGazetteer.FindFuzzy(c.City) ?? new GazetteerCity
                        {
                            City = c.City,
                            CountryCode = c.CountryCode,
                            Country = c.CountryCode,
                            Latitude = c.Latitude,
                            Longitude = c.Longitude,
                            Importance = 3
                        })
                        .ToList();
                    if (brief.TotalNights <= 0) brief.TotalNights = targetNights;
                    brief.Legs = DistributeNights(gzList, brief.TotalNights);
                    brief.ExtractionMethod = $"Deterministic: EU macro-region ontology ({macroMatch.DisplayName})";
                }
                else
                {
                    brief.Warnings.Add("No European overnight city could be recognised in the brief.");
                }
            }

            // Reconcile nights with the date range
            if (brief.Legs.Count == 1 && brief.TotalNights > 0) brief.Legs[0].Nights = brief.TotalNights;
            int legNights = brief.Legs.Sum(l => l.Nights);
            if (brief.TotalNights == 0 && legNights > 0) brief.TotalNights = legNights;
            if (brief.TotalNights > 0 && legNights > 0 && legNights != brief.TotalNights)
                brief.Warnings.Add($"Overnight legs add up to {legNights} nights but the dates cover {brief.TotalNights} nights.");

            // Area hint (e.g. "hotel near Santa Maria Novella")
            var near = Regex.Match(original, @"hotel\s+near\s+([A-Z][^.;,\n]{2,50}?)(?=\s+or\s|[.;,\n]|$)");
            if (near.Success && brief.Legs.Count == 1) brief.Legs[0].AreaHint = "near " + near.Groups[1].Value.Trim();

            var legCities = new HashSet<string>(brief.Legs.Select(l => l.City), StringComparer.OrdinalIgnoreCase);
            brief.DayTripCities = mentions.Select(m => m.City.City).Distinct().Where(c => !legCities.Contains(c)).ToList();

            AssignDates(brief);
            brief.Confidence = Math.Round(0.3 + (brief.Legs.Count > 0 ? 0.3 : 0) + (brief.StartDate.HasValue ? 0.2 : 0) + (brief.TotalPax > 0 ? 0.1 : 0) + (brief.RoomMix.Source == "Document" || brief.RoomMix.Source == "Prompt" ? 0.1 : 0), 2);
            if (!brief.StartDate.HasValue) brief.Warnings.Add("No travel dates found — hotel prices need exact check-in/check-out dates.");
            if (brief.TotalPax == 0) brief.Warnings.Add("Group size (pax) not found.");
            return brief;
        }

        /// <summary>Builds a brief from a saved ProjectItinerary's DaysJson (OvernightCity per day).</summary>
        public static ItineraryBrief FromItineraryDays(string? daysJson, string itineraryCode, string? destination, int targetPax, DateTime? startDate)
        {
            var brief = new ItineraryBrief { Title = destination ?? itineraryCode, SourceItineraryCode = itineraryCode, ExtractionMethod = "ProjectItinerary DaysJson (OvernightCity)" };
            var overnight = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(daysJson) ? "[]" : daysJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var day in doc.RootElement.EnumerateArray())
                    {
                        string? city = null;
                        foreach (var key in new[] { "OvernightCity", "overnightCity", "City", "city" })
                        {
                            if (day.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())) { city = v.GetString(); break; }
                        }
                        overnight.Add(city ?? string.Empty);
                    }
                }
            }
            catch (JsonException) { brief.Warnings.Add("DaysJson could not be parsed."); }

            // Last day is departure (no overnight) when the itinerary has > 1 day
            var nightsDays = overnight.Count > 1 ? overnight.Take(overnight.Count - 1).ToList() : overnight;
            int order = 1;
            foreach (var group in GroupConsecutive(nightsDays))
            {
                var gc = EuCityGazetteer.FindFuzzy(group.City);
                if (gc == null) { if (!string.IsNullOrWhiteSpace(group.City)) brief.UnrecognizedPlaces.Add(group.City); continue; }
                var leg = NewLeg(gc, group.Count);
                leg.Order = order++;
                brief.Legs.Add(leg);
            }
            brief.TotalNights = brief.Legs.Sum(l => l.Nights);
            brief.TotalPax = targetPax > 0 ? targetPax : 36;
            var mix = RateHawkSoftBookingGateway.SolveRoomMix(brief.TotalPax);
            brief.RoomMix = new ItineraryRoomMix { DblRooms = mix.DblRooms, TplRooms = mix.TplRooms, SglRooms = mix.SglRooms, Source = "Statistical (78% DBL / 16% TPL / 6% SGL)" };
            brief.StartDate = startDate;
            if (startDate.HasValue) brief.EndDate = startDate.Value.AddDays(brief.TotalNights);
            else brief.Warnings.Add("The saved itinerary has no dates — supply a check-in date to price hotels.");
            if (brief.UnrecognizedPlaces.Count > 0) brief.Warnings.Add("Unrecognised overnight places: " + string.Join(", ", brief.UnrecognizedPlaces));
            AssignDates(brief);
            brief.Confidence = brief.Legs.Count > 0 ? 0.9 : 0.3;
            return brief;
        }

        public static void AssignDates(ItineraryBrief brief)
        {
            int order = 1;
            DateTime? cursor = brief.StartDate;
            foreach (var leg in brief.Legs)
            {
                leg.Order = order++;
                if (leg.IsTransitOnly || leg.Nights <= 0) { leg.CheckIn = null; leg.CheckOut = null; continue; }
                if (cursor.HasValue)
                {
                    leg.CheckIn = cursor;
                    leg.CheckOut = cursor.Value.AddDays(leg.Nights);
                    cursor = leg.CheckOut;
                }
            }
        }

        // ───────────────────────── helpers ─────────────────────────

        private static ItineraryStayLeg NewLeg(GazetteerCity c, int nights) => new()
        {
            City = c.City, CountryCode = c.CountryCode, Country = c.Country, Nights = nights,
            Latitude = c.Latitude, Longitude = c.Longitude, IsTransitOnly = nights <= 0
        };

        private static IEnumerable<(string City, int Count)> GroupConsecutive(List<string> items)
        {
            string? cur = null; int count = 0;
            foreach (var it in items)
            {
                if (cur != null && string.Equals(EuCityGazetteer.Fold(cur), EuCityGazetteer.Fold(it), StringComparison.Ordinal)) { count++; continue; }
                if (cur != null) yield return (cur, count);
                cur = it; count = 1;
            }
            if (cur != null) yield return (cur, count);
        }

        private static int WordOrNumber(string s)
        {
            if (int.TryParse(s, out int n)) return n;
            int idx = Array.IndexOf(NumberWords, s.ToLowerInvariant());
            return idx >= 0 ? idx : 0;
        }

        private static int? ParseNights(string folded)
        {
            var m = Regex.Match(folded, @"\b(\d{1,2}|" + string.Join("|", NumberWords) + @")\s*(?:nights?|gece|notti|nachte|noci|nuits?)\b");
            return m.Success ? WordOrNumber(m.Groups[1].Value) : null;
        }

        private static (DateTime? Start, DateTime? End) ParseDateRange(string folded)
        {
            if (string.IsNullOrWhiteSpace(folded)) return (null, null);
            string wd = @"(?:(?:mon|tue|wed|thu|fri|sat|sun|pazartesi|sali|carsamba|persembe|cuma|cumartesi|pazar)[a-z]*\.?,?\s+)?";
            string sep = @"\s*(?:[–—\-]|to|until|till|bis|ile|al|au)\s*";

            // 14–18 December 2026 | Monday 14–Friday 18 December 2026
            var a = Regex.Match(folded, wd + @"(\d{1,2})(?:st|nd|rd|th|\.)?" + sep + wd + @"(\d{1,2})(?:st|nd|rd|th|\.)?\s+(" + MonthAlt + @")\.?,?\s+(\d{4})");
            // 14 December 2026 – 18 December 2026 | 28 Dec – 3 Jan 2027
            var b = Regex.Match(folded, wd + @"(\d{1,2})(?:st|nd|rd|th|\.)?\s+(" + MonthAlt + @")\.?,?\s*(\d{4})?" + sep + wd + @"(\d{1,2})(?:st|nd|rd|th|\.)?\s+(" + MonthAlt + @")\.?,?\s+(\d{4})");
            // ISO dates
            var iso = Regex.Matches(folded, @"\b(20\d{2})-(\d{2})-(\d{2})\b");
            // dd.mm.yyyy or dd/mm/yyyy
            var dotted = Regex.Matches(folded, @"\b(\d{1,2})[./](\d{1,2})[./](20\d{2})\b");

            var candidates = new List<(int Pos, DateTime S, DateTime E)>();
            if (a.Success && TryDate(a.Groups[4].Value, a.Groups[3].Value, a.Groups[1].Value, out var aS) && TryDate(a.Groups[4].Value, a.Groups[3].Value, a.Groups[2].Value, out var aE) && aE > aS)
                candidates.Add((a.Index, aS, aE));
            if (b.Success)
            {
                string y2 = b.Groups[6].Value;
                string y1 = b.Groups[3].Success && b.Groups[3].Value.Length == 4 ? b.Groups[3].Value : y2;
                if (TryDate(y1, b.Groups[2].Value, b.Groups[1].Value, out var bS) && TryDate(y2, b.Groups[5].Value, b.Groups[4].Value, out var bE))
                {
                    if (bE <= bS && y1 == y2) bS = bS.AddYears(-1);
                    if (bE > bS) candidates.Add((b.Index, bS, bE));
                }
            }
            if (iso.Count >= 2)
            {
                var d1 = new DateTime(int.Parse(iso[0].Groups[1].Value), int.Parse(iso[0].Groups[2].Value), int.Parse(iso[0].Groups[3].Value));
                var d2 = new DateTime(int.Parse(iso[1].Groups[1].Value), int.Parse(iso[1].Groups[2].Value), int.Parse(iso[1].Groups[3].Value));
                if (d2 > d1) candidates.Add((iso[0].Index, d1, d2));
            }
            if (dotted.Count >= 2)
            {
                try
                {
                    var d1 = new DateTime(int.Parse(dotted[0].Groups[3].Value), int.Parse(dotted[0].Groups[2].Value), int.Parse(dotted[0].Groups[1].Value));
                    var d2 = new DateTime(int.Parse(dotted[1].Groups[3].Value), int.Parse(dotted[1].Groups[2].Value), int.Parse(dotted[1].Groups[1].Value));
                    if (d2 > d1) candidates.Add((dotted[0].Index, d1, d2));
                }
                catch (ArgumentOutOfRangeException) { }
            }
            if (candidates.Count == 0)
            {
                if (iso.Count == 1) return (new DateTime(int.Parse(iso[0].Groups[1].Value), int.Parse(iso[0].Groups[2].Value), int.Parse(iso[0].Groups[3].Value)), null);
                return (null, null);
            }
            var first = candidates.OrderBy(c => c.Pos).First();
            return (first.S, first.E);
        }

        private static bool TryDate(string year, string month, string day, out DateTime value)
        {
            value = default;
            if (!int.TryParse(year, out int y) || !int.TryParse(day, out int d) || !Months.TryGetValue(month.TrimEnd('.'), out int m)) return false;
            if (d < 1 || d > DateTime.DaysInMonth(y, m)) return false;
            value = new DateTime(y, m, d);
            return true;
        }

        private static ItineraryRoomMix ParseRoomMix(string folded)
        {
            string flat = Regex.Replace(folded, @"\s+", " ");
            int Table(string names, int perRoom)
            {
                var m = Regex.Match(flat, @"\b(?:" + names + @")s?\s+(?:rooms?\s+)?(\d{1,3})\s+(\d{1,3})\b");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int rooms) && int.TryParse(m.Groups[2].Value, out int guests) && guests == rooms * perRoom) return rooms;
                return -1;
            }
            int Inline(string names)
            {
                var m = Regex.Match(flat, @"\b(\d{1,3})\s*(?:x\s*)?(?:" + names + @")(?:s|\s+rooms?)?\b");
                return m.Success && int.TryParse(m.Groups[1].Value, out int n) ? n : -1;
            }
            int tpl = Table("triple|trp|tpl|trpl", 3), sgl = Table("single|sgl|sng", 1), dbl = Table("double|dbl|twin|twn|double/twin", 2);
            if (tpl >= 0 || sgl >= 0 || dbl >= 0)
                return new ItineraryRoomMix { DblRooms = Math.Max(0, dbl), TplRooms = Math.Max(0, tpl), SglRooms = Math.Max(0, sgl), Source = "Document" };

            tpl = Inline("triple|trp|tpl|trpl|uc kisilik"); sgl = Inline("single|sgl|sng|tek kisilik"); dbl = Inline("double|dbl|twin|twn|cift kisilik");
            if (tpl >= 0 || sgl >= 0 || dbl >= 0)
                return new ItineraryRoomMix { DblRooms = Math.Max(0, dbl), TplRooms = Math.Max(0, tpl), SglRooms = Math.Max(0, sgl), Source = "Prompt" };
            return new ItineraryRoomMix();
        }

        private static int ParsePax(string folded, ItineraryRoomMix mix)
        {
            var m = Regex.Match(folded, @"\b(\d{1,3})\s*(?:pax|guests?|passengers?|people|persons?|travell?ers?|kisi|yolcu|paying adults|participants|ospiti|personen|osob)\b");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int p) && p > 0 && p <= 500) return p;
            return mix.CapacityPax > 0 ? mix.CapacityPax : 0;
        }

        private record CityMention(int Index, GazetteerCity City);

        private static List<CityMention> FindCityMentions(string original, string folded)
        {
            var result = new List<CityMention>();
            var taken = new bool[folded.Length + 1];
            foreach (var (name, city) in EuCityGazetteer.SearchNames)
            {
                foreach (Match m in Regex.Matches(folded, @"(?<![\p{L}\p{N}])" + Regex.Escape(name) + @"(?![\p{L}\p{N}])"))
                {
                    if (Enumerable.Range(m.Index, m.Length).Any(i => taken[i])) continue;
                    if (AmbiguousNames.Contains(name) && !Regex.IsMatch(original, @"(?<![\p{L}])" + char.ToUpperInvariant(name[0]) + Regex.Escape(name[1..]) + @"(?![\p{L}])")) continue;
                    for (int i = m.Index; i < m.Index + m.Length; i++) taken[i] = true;
                    result.Add(new CityMention(m.Index, city));
                }
            }
            return result.OrderBy(r => r.Index).ToList();
        }

        private static List<ItineraryStayLeg> ParseExplicitNightLegs(string folded, string original)
        {
            var legs = new List<ItineraryStayLeg>();
            string names = string.Join("|", EuCityGazetteer.SearchNames.Select(n => Regex.Escape(n.Name)));
            string num = @"(\d{1,2}|" + string.Join("|", NumberWords) + ")";
            var patterns = new[]
            {
                // "four nights in a proposed 4-star florence hotel", "2 nights in milan"
                num + @"\s+(?:nights?|gece|notti|nachte|noci)\s+(?:in|at|im|a|en)\s+(?:the\s+|an?\s+)?(?:[\p{L}\d\-★*]+\s+){0,4}?(?<city>" + names + @")(?![\p{L}])",
                // "milan 2n", "milan (2 nights)", "milan: 2 nights"
                @"(?<![\p{L}])(?<city>" + names + @")\s*[:(\-–]?\s*" + num + @"\s*(?:n|nts?|nights?|gece|notti)\b\)?",
                // "2n milan"
                @"\b" + num + @"\s*n\s+(?<city>" + names + @")(?![\p{L}])"
            };
            var hits = new List<(int Pos, GazetteerCity City, int Nights)>();
            foreach (var p in patterns)
            {
                foreach (Match m in Regex.Matches(folded, p))
                {
                    var city = EuCityGazetteer.FindExact(m.Groups["city"].Value);
                    var numGroup = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(g => g.Success && g.Name != "city");
                    if (city == null || numGroup == null) continue;
                    int nights = WordOrNumber(numGroup.Value);
                    if (nights <= 0 || nights > 21) continue;
                    if (hits.Any(h => Math.Abs(h.Pos - m.Index) < 3 || (h.City.City == city.City && Math.Abs(h.Pos - m.Index) < 80))) continue;
                    hits.Add((m.Index, city, nights));
                }
            }
            // A single hub mentioned several times with the same nights → one leg
            foreach (var h in hits.OrderBy(h => h.Pos))
            {
                if (legs.Count > 0 && legs[^1].City == h.City.City) continue;
                legs.Add(NewLeg(h.City, h.Nights));
            }
            return legs;
        }

        /// <summary>Finds route strings such as "Milan-Turin-Genoa-Pisa-Florence-St. Marino-Venice" or "Rome → Florence → Venice".</summary>
        private static List<GazetteerCity> FindLongestRouteChain(string original, List<string> foldedLines)
        {
            var best = new List<GazetteerCity>();
            foreach (var line in foldedLines)
            {
                var segments = Regex.Split(line, @"\s*(?:[–—→>|/]|(?<=[\p{L}.])\s*-\s*(?=[\p{L}])|,|\s+and\s+|\s+then\s+|\s+ve\s+|\s+und\s+|\s+e\s+)\s*")
                    .Select(s => s.Trim()).ToList();
                var current = new List<GazetteerCity>();
                for (int i = 0; i < segments.Count; i++)
                {
                    var city = ResolveSegment(segments[i], i == 0, i == segments.Count - 1);
                    if (city != null && (current.Count == 0 || current[^1].City != city.City))
                    {
                        current.Add(city);
                    }
                    else if (city == null)
                    {
                        if (current.Count > best.Count) best = new List<GazetteerCity>(current);
                        current.Clear();
                    }
                }
                if (current.Count > best.Count) best = new List<GazetteerCity>(current);
            }
            return best.Count >= 2 ? best : new List<GazetteerCity>();
        }

        private static GazetteerCity? ResolveSegment(string seg, bool isFirst, bool isLast)
        {
            if (string.IsNullOrWhiteSpace(seg)) return null;
            var whole = EuCityGazetteer.FindFuzzy(seg);
            if (whole != null && seg.Split(' ').Length <= 3) return whole;
            var words = seg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // first segment: trailing words ("create a milan"); last segment: leading words ("venice itinerary from ...")
            for (int n = Math.Min(3, words.Length); n >= 1; n--)
            {
                if (isFirst || !isLast)
                {
                    var c = EuCityGazetteer.FindExact(string.Join(' ', words.Skip(words.Length - n)));
                    if (c != null) return c;
                }
                if (isLast || !isFirst)
                {
                    var c = EuCityGazetteer.FindExact(string.Join(' ', words.Take(n)));
                    if (c != null) return c;
                }
            }
            return null;
        }

        /// <summary>
        /// Distributes nights over an ordered city chain. When there are more cities than nights, the least important
        /// towns become day visits (0 nights); spare nights go to the most important hubs first.
        /// </summary>
        public static List<ItineraryStayLeg> DistributeNights(List<GazetteerCity> chain, int totalNights)
        {
            var nights = chain.Select(_ => 1).ToArray();
            int sum = chain.Count;
            var dropOrder = chain.Select((c, i) => (c, i)).OrderBy(x => x.c.Importance).ThenByDescending(x => x.i == 0 || x.i == chain.Count - 1 ? 0 : 1).ThenBy(x => x.i).Select(x => x.i).ToList();
            int di = 0;
            while (sum > totalNights && di < dropOrder.Count)
            {
                int idx = dropOrder[di++];
                if (idx == chain.Count - 1 && sum - 1 < 1) break;
                nights[idx] = 0; sum--;
            }
            var addOrder = chain.Select((c, i) => (c, i)).Where(x => nights[x.i] > 0).OrderByDescending(x => x.c.Importance).ThenBy(x => x.i).Select(x => x.i).ToList();
            int ai = 0;
            while (sum < totalNights && addOrder.Count > 0)
            {
                nights[addOrder[ai % addOrder.Count]]++; sum++; ai++;
            }
            return chain.Select((c, i) => NewLeg(c, nights[i])).ToList();
        }
    }
}
