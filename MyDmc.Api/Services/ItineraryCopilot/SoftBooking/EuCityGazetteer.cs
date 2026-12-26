using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    public class GazetteerCity
    {
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public string Country { get; set; } = string.Empty;
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        /// <summary>3 = major overnight hub, 2 = regular overnight city, 1 = small town / usually a day visit.</summary>
        public int Importance { get; set; } = 2;
        public string[] Aliases { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// European city gazetteer used to recognise route cities in free text (EN/TR/IT/DE/CZ spellings, typos).
    /// Merges the curated list below with every city known by <see cref="EuTourCorridorSolver"/>.
    /// </summary>
    public static class EuCityGazetteer
    {
        private static readonly Dictionary<string, string> CountryNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["IT"] = "Italy", ["SM"] = "San Marino", ["VA"] = "Vatican City", ["CZ"] = "Czech Republic", ["AT"] = "Austria",
            ["HU"] = "Hungary", ["SK"] = "Slovakia", ["DE"] = "Germany", ["PL"] = "Poland", ["SI"] = "Slovenia", ["HR"] = "Croatia",
            ["FR"] = "France", ["ES"] = "Spain", ["PT"] = "Portugal", ["CH"] = "Switzerland", ["NL"] = "Netherlands", ["BE"] = "Belgium",
            ["GR"] = "Greece", ["GB"] = "United Kingdom", ["IE"] = "Ireland", ["RO"] = "Romania", ["DK"] = "Denmark", ["SE"] = "Sweden",
            ["NO"] = "Norway", ["FI"] = "Finland", ["IS"] = "Iceland", ["LU"] = "Luxembourg",
            ["LT"] = "Lithuania", ["LV"] = "Latvia", ["EE"] = "Estonia", ["BA"] = "Bosnia and Herzegovina", ["ME"] = "Montenegro"
        };

        private static GazetteerCity C(string city, string cc, double lat, double lon, int imp, params string[] aliases) =>
            new() { City = city, CountryCode = cc, Country = CountryNames.TryGetValue(cc, out var n) ? n : cc, Latitude = lat, Longitude = lon, Importance = imp, Aliases = aliases };

        private static readonly List<GazetteerCity> Curated = new()
        {
            // ── Italy ──
            C("Milan", "IT", 45.4642, 9.1900, 3, "milano", "mailand", "milán"),
            C("Turin", "IT", 45.0703, 7.6869, 2, "torino", "turín"),
            C("Genoa", "IT", 44.4056, 8.9463, 2, "genova", "cenova", "gênes", "genua"),
            C("Pisa", "IT", 43.7228, 10.4017, 1),
            C("Florence", "IT", 43.7696, 11.2558, 3, "firenze", "floransa", "florenz", "florencie"),
            C("San Marino", "SM", 43.9424, 12.4578, 1, "st. marino", "st marino", "s. marino", "saint marino", "san-marino"),
            C("Venice", "IT", 45.4408, 12.3155, 3, "venezia", "venedik", "venedig", "benátky", "mestre"),
            C("Verona", "IT", 45.4384, 10.9916, 2),
            C("Bologna", "IT", 44.4949, 11.3426, 2),
            C("Rome", "IT", 41.9028, 12.4964, 3, "roma", "rom", "řím"),
            C("Vatican City", "VA", 41.9029, 12.4534, 1, "vatican", "vatikan"),
            C("Naples", "IT", 40.8518, 14.2681, 3, "napoli", "napoli", "neapel", "neapol"),
            C("Sorrento", "IT", 40.6263, 14.3758, 2),
            C("Salerno", "IT", 40.6824, 14.7681, 2),
            C("Amalfi", "IT", 40.6340, 14.6027, 1),
            C("Positano", "IT", 40.6281, 14.4850, 1),
            C("Pompeii", "IT", 40.7462, 14.4989, 1, "pompei", "pompeji"),
            C("Capri", "IT", 40.5532, 14.2222, 1),
            C("Siena", "IT", 43.3188, 11.3308, 1),
            C("San Gimignano", "IT", 43.4677, 11.0432, 1),
            C("Lucca", "IT", 43.8429, 10.5027, 1),
            C("Montecatini Terme", "IT", 43.8826, 10.7735, 2, "montecatini"),
            C("Perugia", "IT", 43.1107, 12.3908, 2),
            C("Assisi", "IT", 43.0707, 12.6196, 1),
            C("Orvieto", "IT", 42.7185, 12.1107, 1),
            C("Bergamo", "IT", 45.6983, 9.6773, 1),
            C("Como", "IT", 45.8081, 9.0852, 1, "lake como", "lago di como"),
            C("Desenzano del Garda", "IT", 45.4711, 10.5372, 1, "lake garda", "lago di garda", "garda"),
            C("Padua", "IT", 45.4064, 11.8768, 2, "padova"),
            C("Mantua", "IT", 45.1564, 10.7914, 1, "mantova"),
            C("Modena", "IT", 44.6471, 10.9252, 1),
            C("Parma", "IT", 44.8015, 10.3279, 1),
            C("Ravenna", "IT", 44.4184, 12.2035, 1),
            C("Rimini", "IT", 44.0678, 12.5695, 2),
            C("Trieste", "IT", 45.6495, 13.7768, 2),
            C("Trento", "IT", 46.0748, 11.1217, 2),
            C("Bolzano", "IT", 46.4983, 11.3548, 2, "bozen"),
            C("La Spezia", "IT", 44.1025, 9.8241, 2, "cinque terre"),
            C("Bari", "IT", 41.1171, 16.8719, 2),
            C("Matera", "IT", 40.6664, 16.6043, 1),
            C("Lecce", "IT", 40.3515, 18.1750, 2),
            C("Palermo", "IT", 38.1157, 13.3615, 3),
            C("Catania", "IT", 37.5079, 15.0830, 2),
            C("Taormina", "IT", 37.8516, 15.2853, 2),
            C("Agrigento", "IT", 37.3111, 13.5765, 1),
            C("Cagliari", "IT", 39.2238, 9.1217, 2),
            // ── Central Europe ──
            C("Prague", "CZ", 50.0755, 14.4378, 3, "praha", "prag", "praga"),
            C("Vienna", "AT", 48.2082, 16.3738, 3, "wien", "viyana", "vídeň", "viena"),
            C("Budapest", "HU", 47.4979, 19.0402, 3, "budapeşte", "budapeste", "budapešť"),
            C("Bratislava", "SK", 48.1486, 17.1077, 2, "bratislavá", "pressburg"),
            C("Salzburg", "AT", 47.8095, 13.0550, 2),
            C("Innsbruck", "AT", 47.2692, 11.4041, 2),
            C("Hallstatt", "AT", 47.5622, 13.6493, 1),
            C("Cesky Krumlov", "CZ", 48.8127, 14.3175, 1, "český krumlov", "krumlov"),
            C("Karlovy Vary", "CZ", 50.2310, 12.8710, 1, "karlsbad"),
            C("Brno", "CZ", 49.1951, 16.6068, 2),
            C("Munich", "DE", 48.1351, 11.5820, 3, "münchen", "munchen", "münih", "mnichov"),
            C("Dresden", "DE", 51.0504, 13.7373, 2, "drážďany"),
            C("Berlin", "DE", 52.5200, 13.4050, 3),
            C("Nuremberg", "DE", 49.4521, 11.0767, 2, "nürnberg", "nurnberg"),
            C("Krakow", "PL", 50.0647, 19.9450, 3, "kraków", "krakov"),
            C("Warsaw", "PL", 52.2297, 21.0122, 3, "warszawa", "varşova", "varšava"),
            C("Ljubljana", "SI", 46.0569, 14.5058, 2, "lublana"),
            C("Bled", "SI", 46.3683, 14.1146, 1),
            C("Zagreb", "HR", 45.8150, 15.9819, 2),
            C("Plitvice", "HR", 44.8654, 15.5820, 1, "plitvice lakes"),
            C("Split", "HR", 43.5081, 16.4402, 2),
            C("Dubrovnik", "HR", 42.6507, 18.0944, 2),
            // ── UK, Ireland & Northern Europe / Nordics ──
            C("London", "GB", 51.5074, -0.1278, 3, "londra", "londres", "londýn"),
            C("York", "GB", 53.9591, -1.0815, 2),
            C("Oxford", "GB", 51.7520, -1.2577, 2),
            C("Cambridge", "GB", 52.2053, 0.1218, 2),
            C("Bath", "GB", 51.3811, -2.3590, 2),
            C("Manchester", "GB", 53.4808, -2.2426, 2),
            C("Liverpool", "GB", 53.4084, -2.9916, 2),
            C("Cardiff", "GB", 51.4816, -3.1791, 2),
            C("Belfast", "GB", 54.5973, -5.9301, 2),
            C("Edinburgh", "GB", 55.9533, -3.1883, 3, "edinburg"),
            C("Glasgow", "GB", 55.8642, -4.2518, 2),
            C("Inverness", "GB", 57.4778, -4.2247, 2),
            C("Copenhagen", "DK", 55.6761, 12.5683, 3, "kopenhag", "københavn", "kodaň"),
            C("Stockholm", "SE", 59.3293, 18.0686, 3, "stokholm"),
            C("Gothenburg", "SE", 57.7089, 11.9746, 2, "göteborg", "goteborg"),
            C("Oslo", "NO", 59.9139, 10.7522, 3),
            C("Bergen", "NO", 60.3913, 5.3221, 2),
            C("Helsinki", "FI", 60.1699, 24.9384, 3, "helsinky"),
            C("Reykjavik", "IS", 64.1466, -21.9426, 3, "reykjavík"),
            // ── Iberia, France & Benelux Extensions ──
            C("Seville", "ES", 37.3891, -5.9845, 3, "sevilla"),
            C("Granada", "ES", 37.1773, -3.5986, 3),
            C("Cordoba", "ES", 37.8882, -4.7794, 2, "córdoba"),
            C("Malaga", "ES", 36.7213, -4.4214, 2, "málaga"),
            C("Bilbao", "ES", 43.2630, -2.9350, 2),
            C("San Sebastian", "ES", 43.3183, -1.9812, 2, "san sebastián", "donostia"),
            C("Zaragoza", "ES", 41.6488, -0.8891, 2),
            C("Valencia", "ES", 39.4699, -0.3763, 3),
            C("Luxembourg", "LU", 49.6116, 6.1319, 2, "lüksemburg"),
            C("Ghent", "BE", 51.0543, 3.7174, 2, "gent"),
            C("Cologne", "DE", 50.9375, 6.9603, 2, "köln", "koln"),
            C("Hamburg", "DE", 53.5511, 9.9937, 3),
            C("Stuttgart", "DE", 48.7758, 9.1829, 2),
        };

        private static readonly Lazy<List<GazetteerCity>> _all = new(BuildAll);

        public static IReadOnlyList<GazetteerCity> All => _all.Value;

        private static List<GazetteerCity> BuildAll()
        {
            var list = new List<GazetteerCity>(Curated);
            foreach (var c in EuTourCorridorSolver.AllCities)
            {
                if (list.Any(x => x.City.Equals(c.City, StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(C(c.City, c.CountryCode, c.Latitude, c.Longitude, 2));
            }
            return list;
        }

        /// <summary>Lower-case, diacritic-free form used for matching ("Firenze" → "firenze", "Kraków" → "krakow").</summary>
        public static string Fold(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var pre = text.Replace("İ", "i").Replace("ı", "i").ToLowerInvariant().Replace("i\u0307", "i");
            var decomposed = pre.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (var ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(ch == 'ß' ? 's' : ch);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>All searchable names (folded) mapped to their city, longest names first.</summary>
        public static IReadOnlyList<(string Name, GazetteerCity City)> SearchNames => _names.Value;

        private static readonly Lazy<List<(string Name, GazetteerCity City)>> _names = new(() =>
            All.SelectMany(c => new[] { c.City }.Concat(c.Aliases).Select(a => (Name: Fold(a), City: c)))
               .Where(x => x.Name.Length >= 3)
               .GroupBy(x => x.Name)
               .Select(g => g.First())
               .OrderByDescending(x => x.Name.Length)
               .ToList());

        private static readonly char[] TrimChars = { ' ', '.', ',', '-', ':', ';', '(', ')', '"', '\'', '!', '?' };

        public static GazetteerCity? FindExact(string? name)
        {
            var f = Fold(name).Trim(TrimChars);
            if (f.Length < 3) return null;
            return SearchNames.FirstOrDefault(n => n.Name == f).City;
        }

        /// <summary>Exact name/alias match, then a guarded typo match (edit distance ≤1 for 4–6 letters, ≤2 for longer).</summary>
        public static GazetteerCity? FindFuzzy(string? name)
        {
            var exact = FindExact(name);
            if (exact != null) return exact;
            var f = Fold(name).Trim(TrimChars);
            if (f.Length < 4 || f.Length > 30) return null;
            int maxDist = f.Length <= 6 ? 1 : 2;
            GazetteerCity? best = null;
            int bestDist = int.MaxValue;
            foreach (var (n, c) in SearchNames)
            {
                if (Math.Abs(n.Length - f.Length) > maxDist) continue;
                int d = Levenshtein(n, f);
                if (d <= maxDist && d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private static int Levenshtein(string s, string t)
        {
            var d = new int[s.Length + 1, t.Length + 1];
            for (int i = 0; i <= s.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= t.Length; j++) d[0, j] = j;
            for (int i = 1; i <= s.Length; i++)
                for (int j = 1; j <= t.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (s[i - 1] == t[j - 1] ? 0 : 1));
            return d[s.Length, t.Length];
        }
    }
}
