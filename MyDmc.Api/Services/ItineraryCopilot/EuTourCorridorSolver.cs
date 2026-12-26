using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Services.ItineraryCopilot
{
    public class EuCityNode
    {
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public long RateHawkRegionId { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
    }

    public class EuMacroRegionDefinition
    {
        public string Key { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string[] Aliases { get; set; } = Array.Empty<string>();
        public EuCityNode[] Cities { get; set; } = Array.Empty<EuCityNode>();
    }

    public class Stage1PlannedStopDto
    {
        public int StopOrder { get; set; }
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public long RateHawkRegionId { get; set; }
        public int Nights { get; set; }
        public double DistanceFromPrevKm { get; set; }
        public double EstimatedDrivingHours { get; set; }
        public bool MandatoryEc561BreakInserted { get; set; }
    }

    public class Stage1RoutePlanDto
    {
        public string RegionKey { get; set; } = string.Empty;
        public string RegionDisplayName { get; set; } = string.Empty;
        public string RouteTopology { get; set; } = "OpenJaw"; // OpenJaw | CircularLoop
        public string SeasonAnchorMode { get; set; } = "ShoulderMayOct"; // ShoulderMayOct | PeakSummer | ExactDate
        public int TotalNights { get; set; }
        public int TotalDays => TotalNights + 1;
        public int TotalPax { get; set; }
        public double TotalCoachKm { get; set; }
        public bool Ec561Compliant { get; set; } = true;
        public List<Stage1PlannedStopDto> Stops { get; set; } = new();
        public List<string> AppliedRegulations { get; set; } = new();
    }

    public static class EuTourCorridorSolver
    {
        public static readonly EuMacroRegionDefinition[] Regions =
        {
            new()
            {
                Key = "central-europe", DisplayName = "Central Europe Imperial",
                Aliases = new[] { "central europe", "orta avrupa", "prague-vienna-budapest", "budapest-vienna-prague", "pvb", "bvp", "střední evropa", "mitteleuropa", "prague", "praha", "prag", "vienna", "viyana", "wien", "budapest", "budapeşte" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Prague", CountryCode = "CZ", RateHawkRegionId = 2852, Latitude = 50.0755, Longitude = 14.4378 },
                    new() { City = "Vienna", CountryCode = "AT", RateHawkRegionId = 3810, Latitude = 48.2082, Longitude = 16.3738 },
                    new() { City = "Budapest", CountryCode = "HU", RateHawkRegionId = 735, Latitude = 47.4979, Longitude = 19.0402 },
                    new() { City = "Bratislava", CountryCode = "SK", RateHawkRegionId = 3241, Latitude = 48.1486, Longitude = 17.1077 }
                }
            },
            new()
            {
                Key = "andalusia", DisplayName = "Andalusia Heritage",
                Aliases = new[] { "andalusia", "endülüs", "andalucía", "andalusien", "andalusian", "seville", "sevilla", "granada", "cordoba" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Malaga", CountryCode = "ES", RateHawkRegionId = 2241, Latitude = 36.7213, Longitude = -4.4214 },
                    new() { City = "Granada", CountryCode = "ES", RateHawkRegionId = 1521, Latitude = 37.1773, Longitude = -3.5986 },
                    new() { City = "Cordoba", CountryCode = "ES", RateHawkRegionId = 980, Latitude = 37.8882, Longitude = -4.7794 },
                    new() { City = "Seville", CountryCode = "ES", RateHawkRegionId = 3380, Latitude = 37.3891, Longitude = -5.9845 }
                }
            },
            new()
            {
                Key = "baltic-capitals", DisplayName = "Baltic Capitals",
                Aliases = new[] { "baltic", "baltics", "baltık", "pobaltí", "baltikum", "tallinn", "riga", "vilnius" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Vilnius", CountryCode = "LT", RateHawkRegionId = 3890, Latitude = 54.6872, Longitude = 25.2797 },
                    new() { City = "Riga", CountryCode = "LV", RateHawkRegionId = 3015, Latitude = 56.9496, Longitude = 24.1052 },
                    new() { City = "Tallinn", CountryCode = "EE", RateHawkRegionId = 3510, Latitude = 59.4370, Longitude = 24.7536 }
                }
            },
            new()
            {
                Key = "benelux", DisplayName = "Benelux Grand Tour",
                Aliases = new[] { "benelux", "amsterdam", "brussels", "bruges", "hollanda", "belçika", "niederlande" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Brussels", CountryCode = "BE", RateHawkRegionId = 710, Latitude = 50.8503, Longitude = 4.3517 },
                    new() { City = "Bruges", CountryCode = "BE", RateHawkRegionId = 702, Latitude = 51.2093, Longitude = 3.2247 },
                    new() { City = "Amsterdam", CountryCode = "NL", RateHawkRegionId = 410, Latitude = 52.3676, Longitude = 4.9041 }
                }
            },
            new()
            {
                Key = "nordic-fjords", DisplayName = "Nordic & Scandinavian Capitals",
                Aliases = new[] { "nordic", "scandinavia", "iskandinavya", "skandinavien", "skandinávie", "copenhagen", "stockholm", "oslo" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Copenhagen", CountryCode = "DK", RateHawkRegionId = 960, Latitude = 55.6761, Longitude = 12.5683 },
                    new() { City = "Stockholm", CountryCode = "SE", RateHawkRegionId = 3440, Latitude = 59.3293, Longitude = 18.0686 },
                    new() { City = "Oslo", CountryCode = "NO", RateHawkRegionId = 2640, Latitude = 59.9139, Longitude = 10.7522 }
                }
            },
            new()
            {
                Key = "italy-classic", DisplayName = "Italy Renaissance Circuit",
                Aliases = new[] { "italy", "italya", "italien", "itálie", "italia", "rome", "florence", "venice", "roma", "venedik", "floransa" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Rome", CountryCode = "IT", RateHawkRegionId = 3075, Latitude = 41.9028, Longitude = 12.4964 },
                    new() { City = "Florence", CountryCode = "IT", RateHawkRegionId = 1380, Latitude = 43.7696, Longitude = 11.2558 },
                    new() { City = "Venice", CountryCode = "IT", RateHawkRegionId = 3825, Latitude = 45.4408, Longitude = 12.3155 }
                }
            },
            new()
            {
                Key = "iberia-grand", DisplayName = "Spain & Portugal Classic",
                Aliases = new[] { "iberia", "spain portugal", "ispanya portekiz", "madrid", "lisbon", "porto", "barcelona" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Barcelona", CountryCode = "ES", RateHawkRegionId = 540, Latitude = 41.3874, Longitude = 2.1686 },
                    new() { City = "Madrid", CountryCode = "ES", RateHawkRegionId = 2210, Latitude = 40.4168, Longitude = -3.7038 },
                    new() { City = "Lisbon", CountryCode = "PT", RateHawkRegionId = 2110, Latitude = 38.7223, Longitude = -9.1393 }
                }
            },
            new()
            {
                Key = "swiss-alpine", DisplayName = "Swiss Alps Panoramic",
                Aliases = new[] { "switzerland", "swiss", "isviçre", "schweiz", "švýcarsko", "zurich", "lucerne", "geneva" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Zurich", CountryCode = "CH", RateHawkRegionId = 4090, Latitude = 47.3769, Longitude = 8.5417 },
                    new() { City = "Lucerne", CountryCode = "CH", RateHawkRegionId = 2180, Latitude = 47.0502, Longitude = 8.3093 },
                    new() { City = "Geneva", CountryCode = "CH", RateHawkRegionId = 1480, Latitude = 46.2044, Longitude = 6.1432 }
                }
            },
            new()
            {
                Key = "germany-alpine", DisplayName = "Bavaria & Romantic Road",
                Aliases = new[] { "bavaria", "germany", "romantic road", "bavyera", "almanya", "deutschland", "munich", "salzburg", "frankfurt" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Frankfurt", CountryCode = "DE", RateHawkRegionId = 1410, Latitude = 50.1109, Longitude = 8.6821 },
                    new() { City = "Munich", CountryCode = "DE", RateHawkRegionId = 2460, Latitude = 48.1351, Longitude = 11.5820 },
                    new() { City = "Salzburg", CountryCode = "AT", RateHawkRegionId = 3210, Latitude = 47.8095, Longitude = 13.0550 }
                }
            },
            new()
            {
                Key = "france-provence", DisplayName = "France Loire & Riviera",
                Aliases = new[] { "france", "fransa", "frankreich", "francie", "paris", "lyon", "nice", "riviera" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Paris", CountryCode = "FR", RateHawkRegionId = 2730, Latitude = 48.8566, Longitude = 2.3522 },
                    new() { City = "Lyon", CountryCode = "FR", RateHawkRegionId = 2195, Latitude = 45.7640, Longitude = 4.8357 },
                    new() { City = "Nice", CountryCode = "FR", RateHawkRegionId = 2560, Latitude = 43.7102, Longitude = 7.2620 }
                }
            },
            new()
            {
                Key = "balkans-adriatic", DisplayName = "Adriatic & Western Balkans",
                Aliases = new[] { "balkans", "adriatic", "balkanlar", "croatia", "hırvatistan", "dubrovnik", "split", "sarajevo" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Zagreb", CountryCode = "HR", RateHawkRegionId = 4020, Latitude = 45.8150, Longitude = 15.9819 },
                    new() { City = "Split", CountryCode = "HR", RateHawkRegionId = 3410, Latitude = 43.5081, Longitude = 16.4402 },
                    new() { City = "Dubrovnik", CountryCode = "HR", RateHawkRegionId = 1150, Latitude = 42.6507, Longitude = 18.0944 }
                }
            },
            new()
            {
                Key = "greece-classical", DisplayName = "Classical Greece",
                Aliases = new[] { "greece", "yunanistan", "griechenland", "řecko", "athens", "thessaloniki", "atina" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Athens", CountryCode = "GR", RateHawkRegionId = 480, Latitude = 37.9838, Longitude = 23.7275 },
                    new() { City = "Olympia", CountryCode = "GR", RateHawkRegionId = 2610, Latitude = 37.6479, Longitude = 21.6272 },
                    new() { City = "Thessaloniki", CountryCode = "GR", RateHawkRegionId = 3590, Latitude = 40.6401, Longitude = 22.9444 }
                }
            },
            new()
            {
                Key = "scotland-highlands", DisplayName = "Scotland & Edinburgh Heritage",
                Aliases = new[] { "scotland", "iskoçya", "schottland", "edinburgh", "glasgow", "inverness" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Edinburgh", CountryCode = "GB", RateHawkRegionId = 1220, Latitude = 55.9533, Longitude = -3.1883 },
                    new() { City = "Inverness", CountryCode = "GB", RateHawkRegionId = 1790, Latitude = 57.4778, Longitude = -4.2247 },
                    new() { City = "Glasgow", CountryCode = "GB", RateHawkRegionId = 1495, Latitude = 55.8642, Longitude = -4.2518 }
                }
            },
            new()
            {
                Key = "ireland-emerald", DisplayName = "Ireland Emerald Circuit",
                Aliases = new[] { "ireland", "irlanda", "irland", "irsko", "dublin", "galway", "cork" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Dublin", CountryCode = "IE", RateHawkRegionId = 1140, Latitude = 53.3498, Longitude = -6.2603 },
                    new() { City = "Galway", CountryCode = "IE", RateHawkRegionId = 1460, Latitude = 53.2707, Longitude = -9.0568 },
                    new() { City = "Cork", CountryCode = "IE", RateHawkRegionId = 970, Latitude = 51.8985, Longitude = -8.4756 }
                }
            },
            new()
            {
                Key = "poland-heritage", DisplayName = "Poland Royal Circuit",
                Aliases = new[] { "poland", "polonya", "polen", "polsko", "warsaw", "krakow", "gdansk" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Warsaw", CountryCode = "PL", RateHawkRegionId = 3920, Latitude = 52.2297, Longitude = 21.0122 },
                    new() { City = "Krakow", CountryCode = "PL", RateHawkRegionId = 1990, Latitude = 50.0647, Longitude = 19.9450 },
                    new() { City = "Wroclaw", CountryCode = "PL", RateHawkRegionId = 3990, Latitude = 51.1079, Longitude = 17.0385 }
                }
            },
            new()
            {
                Key = "romania-transylvania", DisplayName = "Romania & Transylvania",
                Aliases = new[] { "romania", "romanya", "rumänien", "transylvania", "bucharest", "brasov", "sibiu" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Bucharest", CountryCode = "RO", RateHawkRegionId = 720, Latitude = 44.4268, Longitude = 26.1025 },
                    new() { City = "Brasov", CountryCode = "RO", RateHawkRegionId = 685, Latitude = 45.6579, Longitude = 25.6012 },
                    new() { City = "Sibiu", CountryCode = "RO", RateHawkRegionId = 3395, Latitude = 45.7983, Longitude = 24.1256 }
                }
            },
            new()
            {
                Key = "sicily-baroque", DisplayName = "Sicily Baroque & Etna",
                Aliases = new[] { "sicily", "sicilya", "sizilien", "sicília", "palermo", "catania", "taormina" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Palermo", CountryCode = "IT", RateHawkRegionId = 2690, Latitude = 38.1157, Longitude = 13.3615 },
                    new() { City = "Agrigento", CountryCode = "IT", RateHawkRegionId = 355, Latitude = 37.3111, Longitude = 13.5765 },
                    new() { City = "Catania", CountryCode = "IT", RateHawkRegionId = 840, Latitude = 37.5079, Longitude = 15.0830 }
                }
            },
            new()
            {
                Key = "amalfi-naples", DisplayName = "Naples, Pompeii & Amalfi",
                Aliases = new[] { "amalfi", "naples", "napoli", "sorrento", "pompeii" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Naples", CountryCode = "IT", RateHawkRegionId = 2510, Latitude = 40.8518, Longitude = 14.2681 },
                    new() { City = "Sorrento", CountryCode = "IT", RateHawkRegionId = 3402, Latitude = 40.6263, Longitude = 14.3758 },
                    new() { City = "Salerno", CountryCode = "IT", RateHawkRegionId = 3195, Latitude = 40.6824, Longitude = 14.7681 }
                }
            },
            new()
            {
                Key = "tuscany-umbria", DisplayName = "Tuscany & Umbria",
                Aliases = new[] { "tuscany", "toskana", "toskánsko", "siena", "pisa", "perugia" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Florence", CountryCode = "IT", RateHawkRegionId = 1380, Latitude = 43.7696, Longitude = 11.2558 },
                    new() { City = "Siena", CountryCode = "IT", RateHawkRegionId = 3398, Latitude = 43.3188, Longitude = 11.3308 },
                    new() { City = "Perugia", CountryCode = "IT", RateHawkRegionId = 2770, Latitude = 43.1107, Longitude = 12.3908 }
                }
            },
            new()
            {
                Key = "portugal-grand", DisplayName = "Portugal Atlantic Explorer",
                Aliases = new[] { "portugal", "portekiz", "portugalsko", "coimbra", "faro", "algarve", "porto", "lizbon" },
                Cities = new EuCityNode[]
                {
                    new() { City = "Porto", CountryCode = "PT", RateHawkRegionId = 2830, Latitude = 41.1579, Longitude = -8.6291 },
                    new() { City = "Coimbra", CountryCode = "PT", RateHawkRegionId = 930, Latitude = 40.2033, Longitude = -8.4103 },
                    new() { City = "Lisbon", CountryCode = "PT", RateHawkRegionId = 2110, Latitude = 38.7223, Longitude = -9.1393 }
                }
            }
        };

        private static readonly object OntologySync = new();
        private static DateTime _cachedOntologyWriteUtc = DateTime.MinValue;
        private static List<EuMacroRegionDefinition> _cachedCustomRegions = new();

        public static string? ResolveOntologyFilePath()
        {
            var baseDir = AppContext.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "KB", "EuTourCorridorOntology.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "Agents", "EuTourCorridorOntology.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "MyDmc.Api", "wwwroot", "KB", "EuTourCorridorOntology.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "MyDmc.Api", "Agents", "EuTourCorridorOntology.json"),
                Path.Combine(baseDir, "wwwroot", "KB", "EuTourCorridorOntology.json"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "Agents", "EuTourCorridorOntology.json")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "MyDmc.Api", "wwwroot", "KB", "EuTourCorridorOntology.json"))
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        /// <summary>
        /// Hot-loads any zero-code custom macro-regions/corridors defined in wwwroot/KB/EuTourCorridorOntology.json
        /// and merges them with the built-in 20 benchmarked regions.
        /// </summary>
        public static IReadOnlyList<EuMacroRegionDefinition> GetAllRegions()
        {
            var custom = LoadCustomRegionsFromJson();
            if (custom.Count == 0) return Regions;
            var merged = new List<EuMacroRegionDefinition>(Regions);
            var existingKeys = new HashSet<string>(Regions.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
            foreach (var r in custom)
            {
                if (existingKeys.Add(r.Key))
                {
                    merged.Add(r);
                }
            }
            return merged;
        }

        public static IReadOnlyList<EuMacroRegionDefinition> LoadCustomRegionsFromJson()
        {
            try
            {
                var path = ResolveOntologyFilePath();
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Array.Empty<EuMacroRegionDefinition>();
                var writeUtc = File.GetLastWriteTimeUtc(path);
                lock (OntologySync)
                {
                    if (writeUtc == _cachedOntologyWriteUtc && _cachedCustomRegions.Count > 0)
                        return _cachedCustomRegions;

                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    var list = new List<EuMacroRegionDefinition>();
                    if (doc.RootElement.TryGetProperty("regions", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in arr.EnumerateArray())
                        {
                            var key = el.TryGetProperty("key", out var k) ? k.GetString() : null;
                            var display = el.TryGetProperty("displayName", out var d) ? d.GetString() : key;
                            if (string.IsNullOrWhiteSpace(key)) continue;
                            var aliases = el.TryGetProperty("aliases", out var al) && al.ValueKind == JsonValueKind.Array
                                ? al.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
                                : Array.Empty<string>();
                            var cities = new List<EuCityNode>();
                            if (el.TryGetProperty("cities", out var cl) && cl.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var ce in cl.EnumerateArray())
                                {
                                    var cName = ce.TryGetProperty("city", out var cn) ? cn.GetString() : null;
                                    if (string.IsNullOrWhiteSpace(cName)) continue;
                                    cities.Add(new EuCityNode
                                    {
                                        City = cName!,
                                        CountryCode = ce.TryGetProperty("countryCode", out var cc) ? (cc.GetString() ?? "EU") : "EU",
                                        RateHawkRegionId = ce.TryGetProperty("rateHawkRegionId", out var rid) && rid.TryGetInt64(out var rv) ? rv : 91000,
                                        Latitude = ce.TryGetProperty("latitude", out var la) && la.TryGetDouble(out var lav) ? lav : 48.0,
                                        Longitude = ce.TryGetProperty("longitude", out var lo) && lo.TryGetDouble(out var lov) ? lov : 14.0
                                    });
                                }
                            }
                            if (cities.Count > 0)
                            {
                                list.Add(new EuMacroRegionDefinition
                                {
                                    Key = key!,
                                    DisplayName = display ?? key!,
                                    Aliases = aliases,
                                    Cities = cities.ToArray()
                                });
                            }
                        }
                    }
                    _cachedOntologyWriteUtc = writeUtc;
                    _cachedCustomRegions = list;
                    return _cachedCustomRegions;
                }
            }
            catch
            {
                return Array.Empty<EuMacroRegionDefinition>();
            }
        }

        public static IEnumerable<EuCityNode> AllCities => GetAllRegions().SelectMany(r => r.Cities);

        public static (EuMacroRegionDefinition Region, int Nights, int MinCities, int Pax, string Topology) ParseMultilingualPrompt(string prompt)
        {
            // Normalize Turkish dotted capital 'İ' (U+0130 -> "i\u0307") cleanly to ASCII 'i'
            string q = (prompt ?? string.Empty).Trim().ToLowerInvariant().Replace("i\u0307", "i");

            // Multilingual Nights parser: EN/TR/DE/CZ/ES/IT/FR
            int nights = 6;
            var nightsMatch = Regex.Match(q, @"(\d+)\s*(?:nights?|gece|nächte|nacht|noc[ií]?|noces?|noches|notti|nuits?|n\b)", RegexOptions.IgnoreCase);
            if (nightsMatch.Success && int.TryParse(nightsMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedNights))
            {
                nights = Math.Clamp(parsedNights, 1, 21);
            }
            else
            {
                var daysMatch = Regex.Match(q, @"(\d+)\s*(?:days?|gün|tage?|dn[ůuí]|d[íi]as|giorni|jours?)\b", RegexOptions.IgnoreCase);
                if (daysMatch.Success && int.TryParse(daysMatch.Groups[1].Value, out int parsedDays))
                {
                    nights = Math.Clamp(Math.Max(1, parsedDays - 1), 1, 21);
                }
            }

            // Multilingual min cities parser
            int minCities = 3;
            var cityCountMatch = Regex.Match(q, @"(?:min|minimum|en az|mindestens|alespoň)?\s*(\d+)\s*(?:cities|city|şehir|sehir|städte|měst|ciudades|città|villes?)", RegexOptions.IgnoreCase);
            if (cityCountMatch.Success && int.TryParse(cityCountMatch.Groups[1].Value, out int mc))
            {
                minCities = Math.Clamp(mc, 1, 6);
            }

            // Pax parser
            int pax = 36;
            var paxMatch = Regex.Match(q, @"(\d+)\s*(?:pax|guests?|kişi|kisi|personen|osob|pasajeros)", RegexOptions.IgnoreCase);
            if (paxMatch.Success && int.TryParse(paxMatch.Groups[1].Value, out int px))
            {
                pax = Math.Clamp(px, 1, 150);
            }

            string topology = (q.Contains("loop") || q.Contains("circular") || q.Contains("roundtrip") || q.Contains("ring"))
                ? "CircularLoop"
                : "OpenJaw";

            // Match explicit region alias across built-in + custom EuTourCorridorOntology.json regions
            var allRegions = GetAllRegions();
            EuMacroRegionDefinition? matchedRegion = null;
            int bestScore = 0;
            foreach (var region in allRegions)
            {
                int score = ScoreRegionMatch(q, region);
                if (score > bestScore)
                {
                    bestScore = score;
                    matchedRegion = region;
                }
            }

            matchedRegion ??= Regions[0];
            return (matchedRegion, nights, minCities, pax, topology);
        }

        private static int ScoreRegionMatch(string normalizedQuery, EuMacroRegionDefinition region)
        {
            int score = 0;
            foreach (var alias in region.Aliases)
            {
                if (Regex.IsMatch(normalizedQuery, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(alias)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase))
                {
                    score += 100 + alias.Length;
                }
                else if (alias.Length >= 4 && normalizedQuery.Contains(alias, StringComparison.OrdinalIgnoreCase))
                {
                    score += alias.Length;
                }
            }
            return score;
        }

        /// <summary>
        /// Resolves explicit city chains, multi-region combinations (e.g. "Nordic and UK cities only"),
        /// or single macro-regions (built-in + EuTourCorridorOntology.json) without ever silently forcing BVP.
        /// Returns HasExplicitMatch = false when the prompt mentions zero cities and zero regions.
        /// </summary>
        public static (bool HasExplicitMatch, string RegionKey, string DisplayName, List<EuCityNode> Cities) TryMatchRegionsAndCities(
            string? prompt,
            int maxStops = 6)
        {
            string raw = (prompt ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return (false, string.Empty, string.Empty, new List<EuCityNode>());

            var explicitCities = ExtractExplicitCitiesFromPrompt(raw);
            string q = raw.ToLowerInvariant().Replace("i\u0307", "i");
            var allRegions = GetAllRegions();

            var scoredRegions = allRegions
                .Select(r => (Region: r, Score: ScoreRegionMatch(q, r)))
                .Where(x => x.Score >= 100) // require at least one word-boundary alias hit
                .OrderByDescending(x => x.Score)
                .ToList();

            // 1. If 2+ explicit cities were named by the user, honor their exact city sequence
            //    (and if they all belong to the top matched region but have fewer stops than region.Cities,
            //     insert the region's intermediate hub so long jumps like Paris->Nice include Lyon for EC 561/2006 compliance!)
            if (explicitCities.Count >= 2)
            {
                var topRegion = scoredRegions.FirstOrDefault().Region;
                bool fitsTopRegion = topRegion != null && explicitCities.All(ec =>
                    topRegion.Cities.Any(rc => rc.City.Equals(ec.City, StringComparison.OrdinalIgnoreCase) ||
                                               rc.CountryCode.Equals(ec.CountryCode, StringComparison.OrdinalIgnoreCase)));
                var orderedCities = explicitCities.ToList();
                if (fitsTopRegion && orderedCities.Count < topRegion!.Cities.Length)
                {
                    bool allExactInRegion = orderedCities.All(ec =>
                        topRegion.Cities.Any(rc => rc.City.Equals(ec.City, StringComparison.OrdinalIgnoreCase)));
                    if (allExactInRegion)
                    {
                        orderedCities = topRegion.Cities.ToList();
                    }
                }
                string rKey = fitsTopRegion ? topRegion!.Key : "custom-corridor";
                string rName = fitsTopRegion ? topRegion!.DisplayName : string.Join(" → ", orderedCities.Select(c => c.City));
                return (true, rKey, rName, orderedCities.Take(Math.Max(2, maxStops)).ToList());
            }

            // 2. Multi-region combination! E.g. "North Europe Cultural tour ... (Nordic and UK cities only)"
            //    Only combine regions whose country sets are genuinely disjoint (e.g. Nordic [DK/SE/NO] + UK [GB]),
            //    NOT overlapping sub-corridors like Iberia [ES/PT] + Portugal [PT].
            var specificRegions = scoredRegions.Count > 1
                ? scoredRegions.Where(x => x.Region.Key != "north-europe").ToList()
                : scoredRegions;
            if (specificRegions.Count == 0) specificRegions = scoredRegions;

            var disjointRegions = new List<EuMacroRegionDefinition>();
            var coveredCountries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sr in specificRegions)
            {
                var regCountries = sr.Region.Cities.Select(c => c.CountryCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (!regCountries.Any(cc => coveredCountries.Contains(cc)))
                {
                    disjointRegions.Add(sr.Region);
                    foreach (var cc in regCountries) coveredCountries.Add(cc);
                    if (disjointRegions.Count >= 3) break;
                }
            }

            if (disjointRegions.Count >= 2)
            {
                var combined = new List<EuCityNode>();
                var seenCities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ec in explicitCities)
                {
                    if (seenCities.Add(ec.City)) combined.Add(ec);
                }

                int perRegion = Math.Max(2, maxStops / disjointRegions.Count);
                foreach (var reg in disjointRegions)
                {
                    foreach (var c in reg.Cities.Take(perRegion))
                    {
                        if (seenCities.Add(c.City)) combined.Add(c);
                        if (combined.Count >= maxStops) break;
                    }
                    if (combined.Count >= maxStops) break;
                }

                string multiKey = string.Join("+", disjointRegions.Select(r => r.Key));
                string multiName = string.Join(" + ", disjointRegions.Select(r => r.DisplayName));
                return (true, multiKey, multiName, combined);
            }

            // 3. Single macro-region matched (or overlapping region family like Iberia + Portugal -> pick top-scoring region)
            if (disjointRegions.Count == 1)
            {
                var reg = disjointRegions[0];
                var cities = new List<EuCityNode>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ec in explicitCities)
                {
                    if (seen.Add(ec.City)) cities.Add(ec);
                }
                foreach (var rc in reg.Cities)
                {
                    if (seen.Add(rc.City)) cities.Add(rc);
                }
                return (true, reg.Key, reg.DisplayName, cities.Take(Math.Max(1, maxStops)).ToList());
            }

            // 4. Single explicit city (e.g. "London 5 days" or "Rome hub tour")
            if (explicitCities.Count == 1)
            {
                var single = explicitCities[0];
                return (true, "custom-corridor", single.City, new List<EuCityNode> { single });
            }

            return (false, string.Empty, string.Empty, new List<EuCityNode>());
        }

        private static readonly HashSet<string> AmbiguousExplicitCityNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "split", "nice", "cork", "bled", "como", "rom", "garda", "bar", "olympia", "capri", "matera"
        };

        public static List<EuCityNode> ExtractExplicitCitiesFromPrompt(string? prompt)
        {
            string original = prompt ?? string.Empty;
            if (string.IsNullOrWhiteSpace(original)) return new List<EuCityNode>();

            string folded = EuCityGazetteer.Fold(original);
            var taken = new bool[folded.Length + 1];
            var found = new List<(int Index, GazetteerCity City)>();

            foreach (var (name, city) in EuCityGazetteer.SearchNames)
            {
                foreach (Match m in Regex.Matches(folded, @"(?<![\p{L}\p{N}])" + Regex.Escape(name) + @"(?![\p{L}\p{N}])"))
                {
                    if (Enumerable.Range(m.Index, m.Length).Any(i => taken[i])) continue;
                    if (AmbiguousExplicitCityNames.Contains(name))
                    {
                        bool hasCapitalized = Regex.IsMatch(original, @"(?<![\p{L}])" + char.ToUpperInvariant(name[0]) + Regex.Escape(name[1..]) + @"(?![\p{L}])");
                        bool hasLakePrefix = Regex.IsMatch(folded, @"\b(?:lake|lago di|gol[u]?)\s+" + Regex.Escape(name) + @"\b");
                        if (!hasCapitalized && !hasLakePrefix) continue;
                    }
                    for (int i = m.Index; i < m.Index + m.Length; i++) taken[i] = true;
                    found.Add((m.Index, city));
                }
            }

            var knownByCity = AllCities
                .GroupBy(c => c.City, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var nodes = new List<EuCityNode>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in found.OrderBy(x => x.Index))
            {
                if (!seen.Add(item.City.City)) continue;
                if (knownByCity.TryGetValue(item.City.City, out var known))
                {
                    nodes.Add(known);
                }
                else
                {
                    nodes.Add(new EuCityNode
                    {
                        City = item.City.City,
                        CountryCode = item.City.CountryCode,
                        RateHawkRegionId = 90000 + Math.Abs(item.City.City.GetHashCode(StringComparison.OrdinalIgnoreCase) % 9000),
                        Latitude = item.City.Latitude,
                        Longitude = item.City.Longitude
                    });
                }
            }

            return nodes;
        }

        public static Stage1RoutePlanDto SolveRoute(
            string prompt,
            string? routeTopologyOverride = null,
            string? seasonAnchorOverride = null,
            int? nightsOverride = null,
            int? paxOverride = null)
        {
            var (region, parsedNights, minCities, parsedPax, parsedTopo) = ParseMultilingualPrompt(prompt);
            int totalNights = nightsOverride.HasValue ? Math.Clamp(nightsOverride.Value, 1, 21) : parsedNights;
            int totalPax = paxOverride.HasValue ? Math.Clamp(paxOverride.Value, 1, 150) : parsedPax;
            string topology = string.IsNullOrWhiteSpace(routeTopologyOverride) ? parsedTopo : routeTopologyOverride.Trim();
            string seasonAnchor = string.IsNullOrWhiteSpace(seasonAnchorOverride) ? "ShoulderMayOct" : seasonAnchorOverride.Trim();

            var multiOrExplicit = TryMatchRegionsAndCities(prompt, Math.Max(minCities, Math.Min(6, totalNights)));
            List<EuCityNode> selectedCities;
            string resolvedRegionKey;
            string resolvedDisplayName;

            if (multiOrExplicit.HasExplicitMatch && multiOrExplicit.Cities.Count > 0)
            {
                selectedCities = multiOrExplicit.Cities.Take(Math.Min(multiOrExplicit.Cities.Count, totalNights)).ToList();
                if (selectedCities.Count == 0) selectedCities = multiOrExplicit.Cities.Take(1).ToList();
                resolvedRegionKey = multiOrExplicit.RegionKey;
                resolvedDisplayName = multiOrExplicit.DisplayName;
            }
            else
            {
                selectedCities = region.Cities.Take(Math.Min(region.Cities.Length, Math.Max(minCities, Math.Min(region.Cities.Length, totalNights)))).ToList();
                if (selectedCities.Count == 0) selectedCities = region.Cities.Take(1).ToList();
                resolvedRegionKey = region.Key;
                resolvedDisplayName = region.DisplayName;
            }

            // Distribute nights across selected cities evenly (front-weighted for gateway city)
            var nightsPerCity = new int[selectedCities.Count];
            int baseN = totalNights / selectedCities.Count;
            int remN = totalNights % selectedCities.Count;
            for (int i = 0; i < selectedCities.Count; i++)
            {
                nightsPerCity[i] = baseN + (i < remN ? 1 : 0);
            }
            // If nights < cities, keep stops with >= 1 night
            var activePairs = selectedCities
                .Select((c, idx) => (City: c, Nights: nightsPerCity[idx]))
                .Where(x => x.Nights > 0)
                .ToList();

            if (topology.Equals("CircularLoop", StringComparison.OrdinalIgnoreCase) && activePairs.Count >= 2 && activePairs[0].Nights >= 2)
            {
                // For circular loop, last leg conceptually returns toward entry gateway
                // keep city list clean while noting circular return coach distance in TotalCoachKm
            }

            var stops = new List<Stage1PlannedStopDto>();
            double totalKm = 0;
            for (int i = 0; i < activePairs.Count; i++)
            {
                var curr = activePairs[i].City;
                double distKm = i == 0 ? 0 : Math.Round(HaversineKm(activePairs[i - 1].City.Latitude, activePairs[i - 1].City.Longitude, curr.Latitude, curr.Longitude) * 1.18, 1);
                double driveHrs = distKm > 0 ? Math.Round(distKm / 78.0, 2) : 0;
                totalKm += distKm;

                stops.Add(new Stage1PlannedStopDto
                {
                    StopOrder = i + 1,
                    City = curr.City,
                    CountryCode = curr.CountryCode,
                    RateHawkRegionId = curr.RateHawkRegionId,
                    Nights = activePairs[i].Nights,
                    DistanceFromPrevKm = distKm,
                    EstimatedDrivingHours = driveHrs,
                    MandatoryEc561BreakInserted = driveHrs > 4.5
                });
            }

            if (topology.Equals("CircularLoop", StringComparison.OrdinalIgnoreCase) && activePairs.Count > 1)
            {
                totalKm += Math.Round(HaversineKm(activePairs[^1].City.Latitude, activePairs[^1].City.Longitude, activePairs[0].City.Latitude, activePairs[0].City.Longitude) * 1.18, 1);
            }

            bool compliant = stops.All(s => s.EstimatedDrivingHours <= 9.0);
            return new Stage1RoutePlanDto
            {
                RegionKey = resolvedRegionKey,
                RegionDisplayName = resolvedDisplayName,
                RouteTopology = topology,
                SeasonAnchorMode = seasonAnchor,
                TotalNights = totalNights,
                TotalPax = totalPax,
                TotalCoachKm = Math.Round(totalKm, 1),
                Ec561Compliant = compliant,
                Stops = stops,
                AppliedRegulations = new List<string>
                {
                    "EU EC 561/2006 (Max 4.5h continuous driving before 45m rest)",
                    "EU EC 561/2006 (Max 9h daily driving limit enforced)"
                }
            };
        }

        private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
    }
}
