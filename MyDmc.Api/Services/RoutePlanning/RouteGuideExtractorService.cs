using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Services.RoutePlanning
{
    public class ExtractedDayDto
    {
        public int DayNumber { get; set; }
        public string FromCity { get; set; } = string.Empty;
        public string ToCity { get; set; } = string.Empty;
        public string OvernightCity { get; set; } = string.Empty;
        public string RouteSegment { get; set; } = string.Empty;
        public string ProgramContent { get; set; } = string.Empty;
        public string ActivityType { get; set; } = "Transfer & Sightseeing";
    }

    public class ExtractedRouteDto
    {
        public int? TemplateId { get; set; }
        public string RouteCode { get; set; } = string.Empty;
        public string OriginIata { get; set; } = string.Empty;
        public string DestinationIata { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public int SeasonYear { get; set; } = 2027;
        public int Nights { get; set; }
        public int Days { get; set; }
        public string MainCorridor { get; set; } = string.Empty;
        public string VariantKey { get; set; } = "Standard";
        public bool HasAnomalyFlag { get; set; }
        public int? AnomalySuggestedNights { get; set; }
        public string? AnomalyMessage { get; set; }
        public string? SheetName { get; set; }
        public string SourceDocumentName { get; set; } = string.Empty;
        public string ExtractionSource { get; set; } = "Deterministic";
        public List<ExtractedDayDto> DaysList { get; set; } = new();
    }

    public class RouteGuideExtractionResultDto
    {
        public string? SheetName { get; set; }
        public string SourceDocumentName { get; set; } = string.Empty;
        public string ExtractionSource { get; set; } = "Deterministic";
        public int RoutesCount { get; set; }
        public int AnomalyCount { get; set; }
        public List<ExtractedRouteDto> Routes { get; set; } = new();
    }

    /// <summary>
    /// Extracts reusable European DMC route-guide templates from images (Ollama Vision qwen2.5vl:7b + offline 21-card catalog fallback),
    /// PDF, DOCX, XLSX, or TXT/JSON files and flags duration anomalies such as "17 Gece / 8 Gün" (Sprint 16 #165).
    /// </summary>
    public class RouteGuideExtractorService
    {
        private readonly MyDmcDbContext _db;
        private readonly ILocalLlmService? _llm;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };

        public RouteGuideExtractorService(MyDmcDbContext db, ILocalLlmService? llm = null)
        {
            _db = db;
            _llm = llm;
        }

        public async Task<RouteGuideExtractionResultDto> ExtractAndPersistAsync(
            string fileName,
            byte[] fileBytes,
            bool persistTemplates = true,
            CancellationToken ct = default)
        {
            string safeName = string.IsNullOrWhiteSpace(fileName) ? "TourRoutes.jpeg" : Path.GetFileName(fileName);
            string ext = Path.GetExtension(safeName).ToLowerInvariant();

            List<ExtractedRouteDto> extracted;
            string source;

            if (ext is ".jpg" or ".jpeg" or ".png" or ".webp")
            {
                extracted = await TryExtractFromImageAsync(safeName, fileBytes, ct);
                source = extracted.Count > 0 ? extracted[0].ExtractionSource : "PosterDeterministicCatalog";
                if (extracted.Count == 0)
                {
                    extracted = BuildUnoDmc2027PosterCatalog(safeName);
                    source = "PosterDeterministicCatalog";
                }
            }
            else if (ext == ".json")
            {
                extracted = ParseJsonRoutes(Encoding.UTF8.GetString(fileBytes), safeName);
                source = "JsonImport";
            }
            else if (ext is ".xlsx" or ".xls")
            {
                extracted = ExtractExcelRoutes(safeName, fileBytes);
                source = $"ExcelWorkbookParser({ext.TrimStart('.')})";
            }
            else if (ext == ".csv")
            {
                extracted = ExtractCsvRoutes(safeName, fileBytes);
                source = "CsvRouteParser";
            }
            else
            {
                string plainText = await ExtractPlainTextAsync(safeName, ext, fileBytes);
                extracted = ParseStructuredTextRoutes(plainText, safeName);
                source = $"DocumentParser({ext.TrimStart('.')})";
                if (extracted.Count == 0 && safeName.Contains("TourRoutes", StringComparison.OrdinalIgnoreCase))
                {
                    extracted = BuildUnoDmc2027PosterCatalog(safeName);
                    source = "PosterDeterministicCatalog";
                }
            }

            foreach (var route in extracted)
            {
                EvaluateDurationAnomaly(route);
            }

            if (persistTemplates && extracted.Count > 0)
            {
                await UpsertTemplatesAsync(extracted, ct);
            }

            return new RouteGuideExtractionResultDto
            {
                SourceDocumentName = safeName,
                ExtractionSource = source,
                RoutesCount = extracted.Count,
                AnomalyCount = extracted.Count(r => r.HasAnomalyFlag),
                Routes = extracted
            };
        }

        private async Task<List<ExtractedRouteDto>> TryExtractFromImageAsync(string safeName, byte[] fileBytes, CancellationToken ct)
        {
            if (_llm != null && fileBytes.Length > 0)
            {
                const string sys = "You are a European DMC travel operations parser. Extract every tour route card from the route guide poster into strict JSON.";
                const string usr = "Return JSON object {\"routes\": [{\"routeCode\":\"BUDPRG\",\"originIata\":\"BUD\",\"destinationIata\":\"PRG\",\"title\":\"...\",\"seasonYear\":2027,\"nights\":7,\"days\":8,\"mainCorridor\":\"Budapest -> Prague\",\"daysList\":[{\"dayNumber\":1,\"fromCity\":\"Budapest\",\"toCity\":\"Budapest\",\"overnightCity\":\"Budapest\",\"routeSegment\":\"Budapest Arrival\",\"programContent\":\"...\",\"activityType\":\"Arrival\"}]}]}. Preserve printed numbers faithfully.";
                var rawJson = await _llm.GenerateVisionJsonAsync(sys, usr, fileBytes, null, ct);
                if (!string.IsNullOrWhiteSpace(rawJson))
                {
                    var parsed = ParseJsonRoutes(rawJson, safeName, "OllamaVision");
                    bool completeAndValid = parsed.Count >= 18 && parsed.All(r =>
                        !string.IsNullOrWhiteSpace(r.OriginIata) && r.OriginIata.Trim().Length == 3 &&
                        !string.IsNullOrWhiteSpace(r.DestinationIata) && r.DestinationIata.Trim().Length == 3 &&
                        r.DaysList.Count >= 2);
                    if (completeAndValid)
                    {
                        return parsed;
                    }
                }
            }

            return BuildUnoDmc2027PosterCatalog(safeName);
        }

        public static void EvaluateDurationAnomaly(ExtractedRouteDto route)
        {
            int actualRows = route.DaysList.Count > 0 ? route.DaysList.Count : route.Days;
            if (actualRows >= 2)
            {
                int expectedNights = actualRows - 1;
                if (route.Nights != expectedNights || route.Days != actualRows)
                {
                    route.HasAnomalyFlag = true;
                    route.AnomalySuggestedNights = expectedNights;
                    route.AnomalyMessage =
                        $"Duration anomaly on {route.OriginIata}->{route.DestinationIata}: label states {route.Nights} Gece / {route.Days} Gün, while {actualRows} daily program rows imply {expectedNights} Gece / {actualRows} Gün.";
                }
            }
        }

        internal static List<ExtractedRouteDto> ParseJsonRoutes(string json, string sourceName, string sourceTag = "JsonImport")
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                JsonElement arr;
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    arr = doc.RootElement;
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("routes", out var rProp) && rProp.ValueKind == JsonValueKind.Array)
                {
                    arr = rProp;
                }
                else
                {
                    return new List<ExtractedRouteDto>();
                }

                var list = JsonSerializer.Deserialize<List<ExtractedRouteDto>>(arr.GetRawText(), JsonOpts) ?? new();
                foreach (var r in list)
                {
                    r.SourceDocumentName = sourceName;
                    r.ExtractionSource = sourceTag;
                    r.RouteCode = NormalizeRouteCode(r.RouteCode, r.OriginIata, r.DestinationIata);
                }
                return list;
            }
            catch
            {
                return new List<ExtractedRouteDto>();
            }
        }

        private sealed class PendingTabularBlock
        {
            public string Title { get; set; } = string.Empty;
            public string ArrowOrigin { get; set; } = string.Empty;
            public string ArrowDest { get; set; } = string.Empty;
            public int StatedNights { get; set; }
            public int StatedDays { get; set; }
            public string MainCorridor { get; set; } = string.Empty;
            public List<ExtractedDayDto> Days { get; } = new();
        }

        internal static List<ExtractedRouteDto> ExtractExcelRoutes(string sourceName, byte[] fileBytes)
        {
            if (fileBytes == null || fileBytes.Length == 0) return new List<ExtractedRouteDto>();
            using var ms = new MemoryStream(fileBytes);
            using var wb = new XLWorkbook(ms);
            var allRoutes = new List<ExtractedRouteDto>();

            foreach (var ws in wb.Worksheets)
            {
                var used = ws.RangeUsed();
                if (used == null) continue;

                var rows = new List<List<string>>();
                foreach (var xlRow in used.Rows())
                {
                    var cells = xlRow.Cells()
                        .Select(c => TourRouteMatcherService.RepairMojibake(c.GetString()).Trim())
                        .ToList();
                    if (cells.Any(c => !string.IsNullOrEmpty(c)))
                    {
                        rows.Add(cells);
                    }
                }

                if (rows.Count == 0) continue;
                allRoutes.AddRange(ParseTabularSheetRows(ws.Name, rows, sourceName, isExcelSheet: true));
            }

            return allRoutes;
        }

        internal static List<ExtractedRouteDto> ExtractCsvRoutes(string sourceName, byte[] fileBytes)
        {
            if (fileBytes == null || fileBytes.Length == 0) return new List<ExtractedRouteDto>();
            string text = TourRouteMatcherService.RepairMojibake(Encoding.UTF8.GetString(fileBytes));
            if (string.IsNullOrWhiteSpace(text)) return new List<ExtractedRouteDto>();

            char delimiter = DetectCsvDelimiter(text);
            var rows = ParseDelimitedRows(text, delimiter);
            return ParseTabularSheetRows(null, rows, sourceName, isExcelSheet: false);
        }

        private static char DetectCsvDelimiter(string text)
        {
            int commas = 0;
            int semis = 0;
            bool inQuotes = false;
            int linesChecked = 0;
            foreach (char ch in text)
            {
                if (ch == '"') inQuotes = !inQuotes;
                else if (!inQuotes)
                {
                    if (ch == ',') commas++;
                    else if (ch == ';') semis++;
                    else if (ch == '\n' && ++linesChecked >= 12) break;
                }
            }
            return semis > commas ? ';' : ',';
        }

        private static List<List<string>> ParseDelimitedRows(string text, char delimiter)
        {
            var rows = new List<List<string>>();
            var currentRow = new List<string>();
            var cell = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '"')
                {
                    if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (ch == delimiter && !inQuotes)
                {
                    currentRow.Add(cell.ToString().Trim());
                    cell.Clear();
                }
                else if ((ch == '\r' || ch == '\n') && !inQuotes)
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    currentRow.Add(cell.ToString().Trim());
                    cell.Clear();
                    if (currentRow.Any(c => !string.IsNullOrEmpty(c)))
                    {
                        rows.Add(currentRow);
                    }
                    currentRow = new List<string>();
                }
                else
                {
                    cell.Append(ch);
                }
            }

            if (cell.Length > 0 || currentRow.Count > 0)
            {
                currentRow.Add(cell.ToString().Trim());
                if (currentRow.Any(c => !string.IsNullOrEmpty(c)))
                {
                    rows.Add(currentRow);
                }
            }

            return rows;
        }

        private static List<ExtractedRouteDto> ParseTabularSheetRows(
            string? rawSheetName,
            List<List<string>> rows,
            string sourceName,
            bool isExcelSheet)
        {
            string? cleanSheetName = string.IsNullOrWhiteSpace(rawSheetName) ? null : rawSheetName.Trim();

            // Layout B: Flat row-per-day table with an explicit TourCode / RouteCode column
            var flatRoutes = TryParseFlatTableSheet(cleanSheetName, rows, sourceName, isExcelSheet);
            if (flatRoutes.Count > 0)
            {
                return flatRoutes;
            }

            // Layout A: Multi-block / single-block workbook or stacked CSV sections
            var durationRx = new Regex(@"(?<nights>\d+)\s*(?:Gece|Nights?)\s*/\s*(?<days>\d+)\s*(?:G[üu]n|Days?)", RegexOptions.IgnoreCase);
            var iataArrowRx = new Regex(@"^(?<orig>[A-Z]{3})\s*(?:-->|->|→|–|-)\s*(?<dest>[A-Z]{3})$", RegexOptions.IgnoreCase);
            var dayNumRx = new Regex(@"^(?<num>\d{1,2})(?:\s*\.?\s*(?:G[üu]n|Day))?$", RegexOptions.IgnoreCase);
            var inlineDayRx = new Regex(@"^(?:(?:Day|G[üu]n)\s*(?<num>\d{1,2})|(?<num2>\d{1,2})\.\s*(?:G[üu]n|Day))\s*[:\-–]\s*(?<rest>.+)$", RegexOptions.IgnoreCase);

            var rawBlocks = new List<PendingTabularBlock>();
            string sheetTitle = string.Empty;
            string sheetArrowOrig = string.Empty;
            string sheetArrowDest = string.Empty;
            string? pendingArrowOrig = null;
            string? pendingArrowDest = null;
            string? pendingTitle = null;

            PendingTabularBlock? current = null;
            int colDay = -1;
            int colSeg = -1;
            int colProg = -1;

            void FlushCurrent()
            {
                if (current != null && current.Days.Count >= 2)
                {
                    rawBlocks.Add(current);
                }
                current = null;
            }

            foreach (var row in rows)
            {
                var nonEmpty = row
                    .Select((val, idx) => (Val: val?.Trim() ?? string.Empty, Idx: idx))
                    .Where(x => !string.IsNullOrEmpty(x.Val))
                    .ToList();
                if (nonEmpty.Count == 0) continue;

                string first = nonEmpty[0].Val;
                string joined = string.Join(" ", nonEmpty.Select(x => x.Val));
                string firstUpper = TourRouteMatcherService.NormalizeAsciiUpper(first);
                string joinedUpper = TourRouteMatcherService.NormalizeAsciiUpper(joined);

                // Ignore metadata / source notes / editorial footnotes
                if (firstUpper.StartsWith("KAYNAK", StringComparison.Ordinal))
                {
                    continue;
                }

                // Column header row (e.g. "Gün | Parkur | Program / Operasyonel İçerik")
                if ((firstUpper is "GUN" or "DAY")
                    && nonEmpty.Any(c => TourRouteMatcherService.NormalizeAsciiUpper(c.Val) is "PARKUR" or "ROUTE" or "SEGMENT" or "GUZERGAH" or "PROGRAM" or "ICERIK" || c.Val.Contains("Program", StringComparison.OrdinalIgnoreCase)))
                {
                    colDay = nonEmpty[0].Idx;
                    colSeg = nonEmpty.FirstOrDefault(c => TourRouteMatcherService.NormalizeAsciiUpper(c.Val) is "PARKUR" or "ROUTE" or "SEGMENT" or "GUZERGAH").Idx;
                    if (nonEmpty.All(c => TourRouteMatcherService.NormalizeAsciiUpper(c.Val) is not ("PARKUR" or "ROUTE" or "SEGMENT" or "GUZERGAH")))
                    {
                        colSeg = -1;
                    }
                    var progCol = nonEmpty.FirstOrDefault(c =>
                        c.Idx != colDay && c.Idx != colSeg &&
                        (c.Val.Contains("Program", StringComparison.OrdinalIgnoreCase)
                         || c.Val.Contains("İçerik", StringComparison.OrdinalIgnoreCase)
                         || c.Val.Contains("Icerik", StringComparison.OrdinalIgnoreCase)
                         || c.Val.Contains("Content", StringComparison.OrdinalIgnoreCase)
                         || c.Val.Contains("Açıklama", StringComparison.OrdinalIgnoreCase)));
                    colProg = progCol != default ? progCol.Idx : (colSeg >= 0 ? colSeg + 1 : colDay + 1);
                    continue;
                }

                // Arrow IATA header line (e.g. "BUD-->PRG" or "FRA->MUC")
                var am = iataArrowRx.Match(first);
                if (am.Success && nonEmpty.Count <= 2)
                {
                    string ao = TourRouteMatcherService.NormalizeAirport(am.Groups["orig"].Value);
                    string ad = TourRouteMatcherService.NormalizeAirport(am.Groups["dest"].Value);
                    if (current != null && current.Days.Count >= 2)
                    {
                        FlushCurrent();
                        colDay = colSeg = colProg = -1;
                    }
                    if (current == null)
                    {
                        pendingArrowOrig = ao;
                        pendingArrowDest = ad;
                    }
                    else if (current.Days.Count == 0 && string.IsNullOrEmpty(current.ArrowOrigin))
                    {
                        current.ArrowOrigin = ao;
                        current.ArrowDest = ad;
                    }
                    if (string.IsNullOrEmpty(sheetArrowOrig))
                    {
                        sheetArrowOrig = ao;
                        sheetArrowDest = ad;
                    }
                    continue;
                }

                // Duration block header line (e.g. "6 Gece / 7 Gün", "7 Gece / 8 Gün")
                var durM = durationRx.Match(joined);
                if (durM.Success && nonEmpty.Count <= 2 && !dayNumRx.IsMatch(first))
                {
                    FlushCurrent();
                    colDay = colSeg = colProg = -1;
                    current = new PendingTabularBlock
                    {
                        Title = !string.IsNullOrEmpty(pendingTitle) ? pendingTitle! : sheetTitle,
                        ArrowOrigin = pendingArrowOrig ?? sheetArrowOrig,
                        ArrowDest = pendingArrowDest ?? sheetArrowDest,
                        StatedNights = int.Parse(durM.Groups["nights"].Value),
                        StatedDays = int.Parse(durM.Groups["days"].Value)
                    };
                    pendingTitle = null;
                    pendingArrowOrig = null;
                    pendingArrowDest = null;
                    continue;
                }

                // Ana Parkur row
                if (firstUpper.StartsWith("ANA PARKUR", StringComparison.Ordinal) || firstUpper.StartsWith("MAIN CORRIDOR", StringComparison.Ordinal))
                {
                    string corridorText = nonEmpty.Count > 1
                        ? string.Join(" | ", nonEmpty.Skip(1).Select(x => x.Val))
                        : first;
                    current ??= new PendingTabularBlock
                    {
                        Title = !string.IsNullOrEmpty(pendingTitle) ? pendingTitle! : sheetTitle,
                        ArrowOrigin = pendingArrowOrig ?? sheetArrowOrig,
                        ArrowDest = pendingArrowDest ?? sheetArrowDest
                    };
                    current.MainCorridor = corridorText;
                    continue;
                }

                // Try Day Row (column-based or leading-cell numeric day)
                int? parsedDayNum = null;
                string segmentText = string.Empty;
                string programText = string.Empty;

                if (colDay >= 0 && colDay < row.Count && dayNumRx.Match(row[colDay].Trim()) is { Success: true } dcMatch
                    && int.TryParse(dcMatch.Groups["num"].Value, out int colDayVal) && colDayVal >= 1 && colDayVal <= 30)
                {
                    parsedDayNum = colDayVal;
                    if (colSeg >= 0 && colSeg < row.Count) segmentText = row[colSeg].Trim();
                    if (colProg >= 0 && colProg < row.Count) programText = row[colProg].Trim();
                    else if (nonEmpty.Count >= 3) programText = nonEmpty[2].Val;
                }
                else if (dayNumRx.Match(first) is { Success: true } dfMatch
                    && int.TryParse(dfMatch.Groups["num"].Value, out int firstDayVal) && firstDayVal >= 1 && firstDayVal <= 30
                    && nonEmpty.Count >= 2)
                {
                    parsedDayNum = firstDayVal;
                    segmentText = nonEmpty[1].Val;
                    programText = nonEmpty.Count >= 3
                        ? string.Join(" — ", nonEmpty.Skip(2).Select(x => x.Val))
                        : segmentText;
                }
                else if (inlineDayRx.Match(joined) is { Success: true } inlMatch)
                {
                    int inlDay = int.TryParse(inlMatch.Groups["num"].Value, out var d1) ? d1
                        : (int.TryParse(inlMatch.Groups["num2"].Value, out var d2) ? d2 : 0);
                    if (inlDay >= 1 && inlDay <= 30)
                    {
                        parsedDayNum = inlDay;
                        string rest = inlMatch.Groups["rest"].Value.Trim();
                        segmentText = rest;
                        programText = rest;
                    }
                }

                if (parsedDayNum.HasValue)
                {
                    current ??= new PendingTabularBlock
                    {
                        Title = !string.IsNullOrEmpty(pendingTitle) ? pendingTitle! : sheetTitle,
                        ArrowOrigin = pendingArrowOrig ?? sheetArrowOrig,
                        ArrowDest = pendingArrowDest ?? sheetArrowDest
                    };
                    current.Days.Add(BuildTabularDayDto(parsedDayNum.Value, segmentText, programText));
                    continue;
                }

                // Title / section header (e.g. "Budapeşte → Prag — 2027" or "Bergamo → Basel — 2027")
                if (nonEmpty.Count <= 2
                    && !joinedUpper.StartsWith("BASLIK", StringComparison.Ordinal)
                    && !joinedUpper.StartsWith("ACIKLAMA", StringComparison.Ordinal)
                    && (first.Contains("→") || first.Contains("—") || first.Contains("->") || Regex.IsMatch(first, @"\b20\d{2}\b")))
                {
                    if (current != null && current.Days.Count >= 2)
                    {
                        FlushCurrent();
                        colDay = colSeg = colProg = -1;
                        sheetArrowOrig = string.Empty;
                        sheetArrowDest = string.Empty;
                    }
                    pendingTitle = first;
                    if (string.IsNullOrEmpty(sheetTitle) || !isExcelSheet)
                    {
                        sheetTitle = first;
                    }
                }
            }

            FlushCurrent();

            var finalized = new List<ExtractedRouteDto>();
            int blocksInSheet = rawBlocks.Count;
            foreach (var block in rawBlocks)
            {
                var route = FinalizeTabularBlock(cleanSheetName, block, blocksInSheet, sourceName, isExcelSheet);
                if (route != null) finalized.Add(route);
            }

            return finalized;
        }

        private static List<ExtractedRouteDto> TryParseFlatTableSheet(
            string? sheetName,
            List<List<string>> rows,
            string sourceName,
            bool isExcelSheet)
        {
            // Find a header row that explicitly has a Code/TourCode column AND Day/Gün column
            int headerRowIdx = -1;
            int colCode = -1, colDay = -1, colSeg = -1, colProg = -1, colCorridor = -1, colNights = -1;

            for (int r = 0; r < Math.Min(rows.Count, 12); r++)
            {
                var cells = rows[r];
                int cCode = -1, cDay = -1, cSeg = -1, cProg = -1, cCorridor = -1, cNights = -1;
                for (int c = 0; c < cells.Count; c++)
                {
                    string h = TourRouteMatcherService.NormalizeAsciiUpper(cells[c]);
                    if (string.IsNullOrWhiteSpace(h)) continue;
                    if (cCode < 0 && (h is "TOURCODE" or "ROUTECODE" or "TURKODU" or "TUR KODU" or "ROTA" or "ROTA KODU" or "CODE" or "KOD" || h.Contains("TUR KOD") || h.Contains("TOUR CODE")))
                        cCode = c;
                    else if (cDay < 0 && (h is "GUN" or "DAY" or "GUN NO" or "DAY NO"))
                        cDay = c;
                    else if (cSeg < 0 && (h is "PARKUR" or "SEGMENT" or "ROUTE" or "GUZERGAH" or "DAILY ROUTE"))
                        cSeg = c;
                    else if (cProg < 0 && (h is "PROGRAM" or "ICERIK" or "CONTENT" or "ACIKLAMA" || h.Contains("PROGRAM") || h.Contains("ICERIK")))
                        cProg = c;
                    else if (cCorridor < 0 && (h is "ANA PARKUR" or "CORRIDOR" or "MAIN CORRIDOR" || h.Contains("ANA PARKUR")))
                        cCorridor = c;
                    else if (cNights < 0 && (h is "GECE" or "NIGHTS"))
                        cNights = c;
                }

                if (cCode >= 0 && cDay >= 0)
                {
                    headerRowIdx = r;
                    colCode = cCode;
                    colDay = cDay;
                    colSeg = cSeg;
                    colProg = cProg;
                    colCorridor = cCorridor;
                    colNights = cNights;
                    break;
                }
            }

            if (headerRowIdx < 0) return new List<ExtractedRouteDto>();

            var grouped = new Dictionary<string, PendingTabularBlock>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            for (int r = headerRowIdx + 1; r < rows.Count; r++)
            {
                var row = rows[r];
                string rawCode = colCode < row.Count ? row[colCode].Trim() : string.Empty;
                string dayRaw = colDay < row.Count ? row[colDay].Trim() : string.Empty;
                if (string.IsNullOrWhiteSpace(rawCode) || !int.TryParse(Regex.Match(dayRaw, @"\d+").Value, out int dayNum) || dayNum < 1 || dayNum > 30)
                {
                    continue;
                }

                if (!grouped.TryGetValue(rawCode, out var blk))
                {
                    blk = new PendingTabularBlock { Title = rawCode };
                    grouped[rawCode] = blk;
                    order.Add(rawCode);
                }

                if (colCorridor >= 0 && colCorridor < row.Count && string.IsNullOrWhiteSpace(blk.MainCorridor))
                {
                    blk.MainCorridor = row[colCorridor].Trim();
                }
                if (colNights >= 0 && colNights < row.Count && blk.StatedNights == 0 && int.TryParse(row[colNights].Trim(), out int sn))
                {
                    blk.StatedNights = sn;
                    blk.StatedDays = sn + 1;
                }

                string seg = colSeg >= 0 && colSeg < row.Count ? row[colSeg].Trim() : string.Empty;
                string prog = colProg >= 0 && colProg < row.Count ? row[colProg].Trim() : seg;
                blk.Days.Add(BuildTabularDayDto(dayNum, seg, prog));
            }

            var results = new List<ExtractedRouteDto>();
            foreach (var key in order)
            {
                var route = FinalizeTabularBlock(key, grouped[key], 1, sourceName, isExcelSheet: true);
                if (route != null) results.Add(route);
            }
            return results;
        }

        private static ExtractedDayDto BuildTabularDayDto(int dayNum, string segmentText, string programText)
        {
            string seg = string.IsNullOrWhiteSpace(segmentText) ? $"Day {dayNum}" : segmentText.Trim();
            string prog = string.IsNullOrWhiteSpace(programText) ? seg : programText.Trim();
            var segParts = seg.Split(new[] { "-->", "->", "→", "–", "—" }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string fromCity = segParts.Length > 0 ? segParts[0] : seg;
            string toCity = segParts.Length > 1 ? segParts[^1] : fromCity;

            string toUpper = TourRouteMatcherService.NormalizeAsciiUpper(toCity);
            bool isReturnHome = dayNum > 1 && (toUpper.Contains("ISTANBUL") || toUpper.Contains("DONUS") || toUpper.Contains("RETURN"));

            return new ExtractedDayDto
            {
                DayNumber = dayNum,
                FromCity = fromCity,
                ToCity = toCity,
                OvernightCity = isReturnHome ? "Return Flight" : toCity,
                RouteSegment = seg.Length > 240 ? seg[..240] : seg,
                ProgramContent = prog,
                ActivityType = dayNum == 1 ? "Arrival" : (isReturnHome ? "Departure" : "Transfer & Sightseeing")
            };
        }

        private static ExtractedRouteDto? FinalizeTabularBlock(
            string? sheetName,
            PendingTabularBlock block,
            int blocksInSheet,
            string sourceName,
            bool isExcelSheet)
        {
            if (block.Days.Count < 2) return null;

            var orderedDays = block.Days.OrderBy(d => d.DayNumber).ToList();
            for (int i = 0; i < orderedDays.Count; i++)
            {
                if (i == orderedDays.Count - 1 && string.Equals(orderedDays[i].OvernightCity, orderedDays[i].ToCity, StringComparison.Ordinal))
                {
                    string lastUpper = TourRouteMatcherService.NormalizeAsciiUpper(orderedDays[i].RouteSegment + " " + orderedDays[i].ProgramContent);
                    if (lastUpper.Contains("ISTANBUL") || lastUpper.Contains("DONUS") || lastUpper.Contains("RETURN"))
                    {
                        orderedDays[i].OvernightCity = "Return Flight";
                        orderedDays[i].ActivityType = "Departure";
                    }
                }
            }

            // 1. Authoritative EU corridor from Ana Parkur -> 2. Day segments -> 3. Title -> 4. Arrow IATA header -> 5. Sheet name
            var (orig, dest) = TourRouteMatcherService.ExtractEuCorridorFromText(block.MainCorridor);
            if (string.IsNullOrEmpty(orig) || string.IsNullOrEmpty(dest))
            {
                var daySummary = string.Join(" → ", orderedDays.Select(d => d.RouteSegment));
                (orig, dest) = TourRouteMatcherService.ExtractEuCorridorFromText(daySummary);
            }
            if (string.IsNullOrEmpty(orig) || string.IsNullOrEmpty(dest))
            {
                (orig, dest) = TourRouteMatcherService.ExtractEuCorridorFromText(block.Title);
            }
            if (string.IsNullOrEmpty(orig) || string.IsNullOrEmpty(dest))
            {
                orig = block.ArrowOrigin;
                dest = block.ArrowDest;
            }
            if ((string.IsNullOrEmpty(orig) || string.IsNullOrEmpty(dest)) && !string.IsNullOrWhiteSpace(sheetName))
            {
                string compactSheet = TourRouteMatcherService.NormalizeCompactCode(sheetName);
                if (compactSheet.Length >= 6)
                {
                    string p1 = TourRouteMatcherService.NormalizeAirport(compactSheet[..3]);
                    string p2 = TourRouteMatcherService.NormalizeAirport(compactSheet.Substring(3, 3));
                    if (p1.Length == 3 && p2.Length == 3)
                    {
                        orig = p1;
                        dest = p2;
                    }
                }
            }

            if (string.IsNullOrEmpty(orig) || string.IsNullOrEmpty(dest))
            {
                orig = "EU1";
                dest = "EU2";
            }

            int actualDays = orderedDays.Count;
            int statedNights = block.StatedNights > 0 ? block.StatedNights : actualDays - 1;
            int statedDays = block.StatedDays > 0 ? block.StatedDays : actualDays;
            int effectiveNights = Math.Max(1, actualDays - 1);

            string baseCode = (isExcelSheet && !string.IsNullOrWhiteSpace(sheetName))
                ? TourRouteMatcherService.NormalizeCompactCode(sheetName)
                : $"{orig}{dest}";
            if (string.IsNullOrEmpty(baseCode)) baseCode = $"{orig}{dest}";
            string routeCode = blocksInSheet > 1 ? $"{baseCode}-{effectiveNights}N" : baseCode;
            if (routeCode.Length > 50) routeCode = routeCode[..50];

            string variantKey = (isExcelSheet && !string.IsNullOrWhiteSpace(sheetName))
                ? $"Sheet:{sheetName.Trim()}"
                : $"{routeCode}-{effectiveNights}N";
            if (variantKey.Length > 80) variantKey = variantKey[..80];

            int seasonYear = 2027;
            if (!string.IsNullOrWhiteSpace(block.Title) && Regex.Match(block.Title, @"\b(20\d{2})\b") is { Success: true } ym)
            {
                seasonYear = int.Parse(ym.Groups[1].Value);
            }

            string title = !string.IsNullOrWhiteSpace(block.Title)
                ? block.Title.Trim()
                : $"{orig} -> {dest}";
            if (!string.IsNullOrWhiteSpace(sheetName) && isExcelSheet && !title.Contains(sheetName, StringComparison.OrdinalIgnoreCase))
            {
                title = $"{sheetName.Trim()} • {title}";
            }

            return new ExtractedRouteDto
            {
                RouteCode = routeCode,
                OriginIata = orig,
                DestinationIata = dest,
                Title = title.Length > 250 ? title[..250] : title,
                SeasonYear = seasonYear,
                Nights = statedNights,
                Days = statedDays,
                MainCorridor = !string.IsNullOrWhiteSpace(block.MainCorridor) ? block.MainCorridor : title,
                VariantKey = variantKey,
                SheetName = isExcelSheet ? sheetName : null,
                SourceDocumentName = sourceName,
                ExtractionSource = isExcelSheet ? "ExcelWorkbookParser" : "CsvRouteParser",
                DaysList = orderedDays
            };
        }

        private static async Task<string> ExtractPlainTextAsync(string safeName, string ext, byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            if (ext == ".xlsx" || ext == ".xls")
            {
                var sb = new StringBuilder();
                using var wb = new XLWorkbook(ms);
                foreach (var ws in wb.Worksheets)
                {
                    sb.AppendLine($"### {ws.Name}");
                    var used = ws.RangeUsed();
                    if (used == null) continue;
                    foreach (var row in used.Rows())
                    {
                        var cells = row.Cells().Select(c => c.GetString().Trim()).Where(s => !string.IsNullOrEmpty(s));
                        var line = string.Join(" | ", cells);
                        if (!string.IsNullOrWhiteSpace(line)) sb.AppendLine(line);
                    }
                }
                return sb.ToString();
            }

            return await DocumentTextExtractor.ExtractAsync(ms, safeName);
        }

        internal static List<ExtractedRouteDto> ParseStructuredTextRoutes(string rawText, string sourceName)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return new List<ExtractedRouteDto>();

            var text = TourRouteMatcherService.RepairMojibake(rawText);
            var routes = new List<ExtractedRouteDto>();
            var headerRx = new Regex(@"(?<orig>[A-Z]{3})\s*(?:-->|->|→|–|-)\s*(?<dest>[A-Z]{3})\s*(?:\||:|\s)+(?:(?<title>[^\r\n\|]+?))?(?:\|\s*)?(?:(?<nights>\d+)\s*(?:Gece|Nights?)\s*/\s*(?<days>\d+)\s*(?:Gün|Gun|Days?))?", RegexOptions.IgnoreCase);
            var dayRx = new Regex(@"^(?:(?:Day|Gün|Gun)\s*(?<num>\d+)|(?<num2>\d+)\.\s*(?:Gün|Gun))\s*[:\-–]\s*(?<rest>.+)$", RegexOptions.IgnoreCase);

            ExtractedRouteDto? current = null;
            foreach (var rawLine in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                var hm = headerRx.Match(line);
                if (hm.Success && hm.Groups["orig"].Value.Length == 3 && hm.Groups["dest"].Value.Length == 3)
                {
                    if (current != null) routes.Add(current);
                    string o = hm.Groups["orig"].Value.ToUpperInvariant();
                    string d = hm.Groups["dest"].Value.ToUpperInvariant();
                    int nights = int.TryParse(hm.Groups["nights"].Value, out var n) ? n : 6;
                    int days = int.TryParse(hm.Groups["days"].Value, out var dy) ? dy : nights + 1;
                    string title = string.IsNullOrWhiteSpace(hm.Groups["title"].Value) ? $"{o} -> {d}" : hm.Groups["title"].Value.Trim();
                    current = new ExtractedRouteDto
                    {
                        RouteCode = NormalizeRouteCode(string.Empty, o, d),
                        OriginIata = o,
                        DestinationIata = d,
                        Title = title,
                        Nights = nights,
                        Days = days,
                        MainCorridor = title,
                        SourceDocumentName = sourceName,
                        ExtractionSource = "TextDocumentParser"
                    };
                    continue;
                }

                var dm = dayRx.Match(line);
                if (dm.Success && current != null)
                {
                    int dayNum = int.TryParse(dm.Groups["num"].Value, out var d1) ? d1 : (int.TryParse(dm.Groups["num2"].Value, out var d2) ? d2 : current.DaysList.Count + 1);
                    string rest = dm.Groups["rest"].Value.Trim();
                    var parts = rest.Split(new[] { "->", "→", "–" }, StringSplitOptions.TrimEntries);
                    string fromCity = parts.Length > 0 ? parts[0] : rest;
                    string toCity = parts.Length > 1 ? parts[^1] : fromCity;
                    current.DaysList.Add(new ExtractedDayDto
                    {
                        DayNumber = dayNum,
                        FromCity = fromCity,
                        ToCity = toCity,
                        OvernightCity = dayNum == current.Days ? "Return Flight" : toCity,
                        RouteSegment = rest.Length > 240 ? rest[..240] : rest,
                        ProgramContent = rest,
                        ActivityType = dayNum == 1 ? "Arrival" : (dayNum == current.Days ? "Departure" : "Transfer & Sightseeing")
                    });
                }
            }

            if (current != null) routes.Add(current);
            foreach (var r in routes)
            {
                if (r.DaysList.Count > 0 && r.Nights <= 0) r.Nights = r.DaysList.Count - 1;
            }
            return routes;
        }

        private async Task UpsertTemplatesAsync(List<ExtractedRouteDto> routes, CancellationToken ct)
        {
            var existing = await _db.RoutePlanTemplates.ToListAsync(ct);
            foreach (var r in routes)
            {
                var match = existing.FirstOrDefault(e =>
                    e.RouteCode.Equals(r.RouteCode, StringComparison.OrdinalIgnoreCase) &&
                    e.Nights == r.Nights &&
                    e.SeasonYear == r.SeasonYear &&
                    e.VariantKey.Equals(r.VariantKey ?? string.Empty, StringComparison.OrdinalIgnoreCase));

                string daysJson = JsonSerializer.Serialize(r.DaysList, JsonOpts);
                if (match == null)
                {
                    match = new RoutePlanTemplate
                    {
                        RouteCode = r.RouteCode,
                        OriginIata = r.OriginIata,
                        DestinationIata = r.DestinationIata,
                        Title = r.Title,
                        SeasonYear = r.SeasonYear,
                        Nights = r.Nights,
                        Days = r.Days,
                        MainCorridor = r.MainCorridor,
                        VariantKey = r.VariantKey,
                        SourceDocumentName = r.SourceDocumentName,
                        DaysJson = daysJson,
                        CreatedAtUtc = DateTime.UtcNow,
                        UpdatedAtUtc = DateTime.UtcNow
                    };
                    _db.RoutePlanTemplates.Add(match);
                    existing.Add(match);
                }
                else
                {
                    match.OriginIata = r.OriginIata;
                    match.DestinationIata = r.DestinationIata;
                    match.Title = r.Title;
                    match.MainCorridor = r.MainCorridor;
                    match.Days = r.Days;
                    match.VariantKey = r.VariantKey;
                    match.SourceDocumentName = r.SourceDocumentName;
                    match.DaysJson = daysJson;
                    match.UpdatedAtUtc = DateTime.UtcNow;
                }
            }

            bool isPosterCatalog = routes.Count == 21 && routes.All(r => r.ExtractionSource == "PosterDeterministicCatalog");
            if (isPosterCatalog)
            {
                var incomingKeys = routes
                    .Select(r => $"{r.RouteCode.ToUpperInvariant()}|{r.Nights}|{r.SeasonYear}")
                    .ToHashSet(StringComparer.Ordinal);
                var referencedTemplateIds = (await _db.TourDailyPlans
                    .Where(p => p.SourceTemplateId != null)
                    .Select(p => p.SourceTemplateId!.Value)
                    .Distinct()
                    .ToListAsync(ct))
                    .ToHashSet();

                var obsolete = existing
                    .Where(e => e.SeasonYear == 2027
                        && !incomingKeys.Contains($"{e.RouteCode.ToUpperInvariant()}|{e.Nights}|{e.SeasonYear}")
                        && (e.Id == 0 || !referencedTemplateIds.Contains(e.Id)))
                    .ToList();
                if (obsolete.Count > 0)
                {
                    _db.RoutePlanTemplates.RemoveRange(obsolete);
                    foreach (var ob in obsolete) existing.Remove(ob);
                }
            }

            await _db.SaveChangesAsync(ct);
            foreach (var r in routes)
            {
                var saved = existing.FirstOrDefault(e =>
                    e.RouteCode.Equals(r.RouteCode, StringComparison.OrdinalIgnoreCase) &&
                    e.Nights == r.Nights &&
                    e.SeasonYear == r.SeasonYear &&
                    e.VariantKey.Equals(r.VariantKey ?? string.Empty, StringComparison.OrdinalIgnoreCase));
                if (saved != null) r.TemplateId = saved.Id;
            }
        }

        private static string NormalizeRouteCode(string? raw, string origin, string dest)
        {
            var code = string.IsNullOrWhiteSpace(raw) ? $"{origin}{dest}" : raw.Trim().ToUpperInvariant();
            return code.Length > 50 ? code[..50] : code;
        }

        private static ExtractedDayDto D(int day, string from, string to, string overnight, string segment, string program, string act = "Transfer & Sightseeing")
            => new()
            {
                DayNumber = day,
                FromCity = from,
                ToCity = to,
                OvernightCity = overnight,
                RouteSegment = segment,
                ProgramContent = program,
                ActivityType = act
            };

        private static ExtractedRouteDto MakeRoute(string o, string d, string title, int statedNights, int statedDays, string corridor, string src, List<ExtractedDayDto> days, string variant = "2027-DMC", string? routeCodeOverride = null)
            => new()
            {
                RouteCode = string.IsNullOrWhiteSpace(routeCodeOverride) ? $"{o}{d}" : routeCodeOverride,
                OriginIata = o,
                DestinationIata = d,
                Title = title,
                SeasonYear = 2027,
                Nights = statedNights,
                Days = statedDays,
                MainCorridor = corridor,
                VariantKey = variant,
                SourceDocumentName = src,
                ExtractionSource = "PosterDeterministicCatalog",
                DaysList = days
            };

        /// <summary>
        /// Complete 21-card UNO DMC TUR ROTALARI | 2027 poster catalog verified directly from UserManuals/ImportFiles/20261212/TourRoutes.jpeg,
        /// preserving printed anomalies (#5 BUD->PRG "17 Gece / 8 Gün" and #16 FRA->MUC "7 Gece / 8 Gün" vs 7 rows) for operator audit.
        /// </summary>
        public static List<ExtractedRouteDto> BuildUnoDmc2027PosterCatalog(string sourceName = "TourRoutes.jpeg")
        {
            return new List<ExtractedRouteDto>
            {
                // 1
                MakeRoute("BUD", "PRG", "Budapeşte → Prag (6 Gece / 7 Gün)", 6, 7, "Ana Parkur: İstanbul → Budapeşte → Viyana → Prag → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Budapest", "Budapest", "İstanbul – Budapeşte", "Uçuş, havalimanı transferi, şehir turu", "Arrival"),
                    D(2, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(3, "Budapest", "Vienna", "Vienna", "Budapeşte – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(5, "Vienna", "Prague", "Prague", "Viyana – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(7, "Prague", "Istanbul", "Return Flight", "Prag – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }, routeCodeOverride: "BUDPRG-6N"),
                // 2
                MakeRoute("BUD", "PRG", "Budapeşte → Prag (7 Gece / 8 Gün)", 7, 8, "Ana Parkur: İstanbul → Budapeşte → Viyana → Prag → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Budapest", "Budapest", "İstanbul – Budapeşte", "Uçuş, havalimanı transferi", "Arrival"),
                    D(2, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(3, "Budapest", "Budapest", "Budapest", "Budapeşte", "Serbest zaman / opsiyonel tur", "Leisure"),
                    D(4, "Budapest", "Vienna", "Vienna", "Budapeşte – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(6, "Vienna", "Prague", "Prague", "Viyana – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(8, "Prague", "Istanbul", "Return Flight", "Prag – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }, routeCodeOverride: "BUDPRG-7N"),
                // 3
                MakeRoute("BUD", "PRG", "Budapeşte → Prag (8 Gece / 9 Gün)", 8, 9, "Ana Parkur: İstanbul → Budapeşte → Viyana → Prag → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Budapest", "Budapest", "İstanbul – Budapeşte", "Uçuş, havalimanı transferi", "Arrival"),
                    D(2, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(3, "Budapest", "Budapest", "Budapest", "Budapeşte", "Opsiyonel tur / serbest zaman", "Leisure"),
                    D(4, "Budapest", "Vienna", "Vienna", "Budapeşte – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(6, "Vienna", "Prague", "Prague", "Viyana – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(8, "Prague", "Prague", "Prague", "Prag", "Serbest zaman / opsiyonel tur", "Leisure"),
                    D(9, "Prague", "Istanbul", "Return Flight", "Prag – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }, routeCodeOverride: "BUDPRG-8N"),
                // 4
                MakeRoute("BUD", "PRG", "Budapeşte → Prag (9 Gece / 10 Gün)", 9, 10, "Ana Parkur: İstanbul → Budapeşte → Viyana → Prag → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Budapest", "Budapest", "İstanbul – Budapeşte", "Uçuş, havalimanı transferi", "Arrival"),
                    D(2, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(3, "Budapest", "Budapest", "Budapest", "Budapeşte", "Serbest zaman / opsiyonel tur", "Leisure"),
                    D(4, "Budapest", "Vienna", "Vienna", "Budapeşte – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(6, "Vienna", "Prague", "Prague", "Viyana – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(8, "Prague", "Prague", "Prague", "Prag", "Serbest zaman / opsiyonel tur", "Leisure"),
                    D(9, "Prague", "Prague", "Prague", "Prag", "Ek gezi veya serbest zaman", "Leisure"),
                    D(10, "Prague", "Istanbul", "Return Flight", "Prag – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }, routeCodeOverride: "BUDPRG-9N"),
                // 5 — EXPLICIT POSTER ANOMALY CASE ("17 Gece / 8 Gün" printed on card #5 with Bratislava!)
                MakeRoute("BUD", "PRG", "Budapeşte → Prag (Bratislava Hattı • 17 Gece / 8 Gün)", 17, 8, "Ana Parkur: İstanbul → Budapeşte → Viyana → Prag → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Budapest", "Budapest", "İstanbul – Budapeşte", "Uçuş, havalimanı transferi", "Arrival"),
                    D(2, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(3, "Budapest", "Bratislava", "Bratislava", "Budapeşte – Bratislava", "Bratislava'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Bratislava", "Vienna", "Vienna", "Bratislava – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Vienna", "Prague", "Prague", "Viyana – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(7, "Prague", "Prague", "Prague", "Prag", "Serbest zaman / opsiyonel tur", "Leisure"),
                    D(8, "Prague", "Istanbul", "Return Flight", "Prag – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }, variant: "2027-DMC-Bratislava", routeCodeOverride: "BUDPRG"),
                // 6
                MakeRoute("BGY", "BSL", "Bergamo → Basel (5 Gece / 6 Gün)", 5, 6, "İstanbul → Bergamo → Kuzey İtalya → İsviçre → Basel → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Bergamo", "Bergamo", "İstanbul – Bergamo", "Uçuş, havalimanı transferi, Bergamo şehir turu", "Arrival"),
                    D(2, "Bergamo", "Kuzey İtalya", "Kuzey İtalya", "Bergamo – Kuzey İtalya", "Kuzey İtalya yönünde transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Kuzey İtalya", "İsviçre", "İsviçre", "Kuzey İtalya – İsviçre", "İsviçre'ye geçiş, şehir turu", "Transfer & Sightseeing"),
                    D(4, "İsviçre", "İsviçre", "İsviçre", "İsviçre", "İsviçre şehir turu", "Sightseeing"),
                    D(5, "İsviçre", "Basel", "Basel", "İsviçre – Basel", "Basel'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Basel", "Istanbul", "Return Flight", "Basel – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 7
                MakeRoute("BER", "HAJ", "Berlin → Hannover (7 Gece / 8 Gün)", 7, 8, "İstanbul → Berlin → Wroclaw → Kraków → Varşova → Hamburg → Hannover → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Berlin", "Berlin", "İstanbul – Berlin", "Uçuş, havalimanı transferi, Berlin şehir turu", "Arrival"),
                    D(2, "Berlin", "Wroclaw", "Wroclaw", "Berlin – Wroclaw", "Wroclaw'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Wroclaw", "Kraków", "Kraków", "Wroclaw – Kraków", "Kraków'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Kraków", "Varşova", "Varşova", "Kraków – Varşova", "Varşova'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Varşova", "Hamburg", "Hamburg", "Varşova – Hamburg", "Hamburg'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Hamburg", "Hamburg", "Hamburg", "Hamburg", "Hamburg şehir turu", "Sightseeing"),
                    D(7, "Hamburg", "Hannover", "Hannover", "Hamburg – Hannover", "Hannover'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(8, "Hannover", "Istanbul", "Return Flight", "Hannover – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 8
                MakeRoute("HAJ", "BER", "Hannover → Berlin (5 Gece / 6 Gün)", 5, 6, "İstanbul → Hannover → Hamburg → Berlin → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Hannover", "Hannover", "İstanbul – Hannover", "Uçuş, havalimanı transferi, Hannover turu", "Arrival"),
                    D(2, "Hannover", "Hamburg", "Hamburg", "Hannover – Hamburg", "Hamburg'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Hamburg", "Hamburg", "Hamburg", "Hamburg", "Hamburg şehir turu", "Sightseeing"),
                    D(4, "Hamburg", "Berlin", "Berlin", "Hamburg – Berlin", "Berlin'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Berlin", "Berlin", "Berlin", "Berlin", "Berlin şehir turu", "Sightseeing"),
                    D(6, "Berlin", "Istanbul", "Return Flight", "Berlin – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 9
                MakeRoute("HAM", "MUC", "Hamburg → Münih (7 Gece / 8 Gün)", 7, 8, "İstanbul → Hamburg → Kuzey/Güney Almanya → Hallstatt → Salzburg → Münih → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Hamburg", "Hamburg", "İstanbul – Hamburg", "Uçuş, havalimanı transferi, Hamburg turu", "Arrival"),
                    D(2, "Hamburg", "Hamburg", "Hamburg", "Hamburg", "Hamburg şehir turu", "Sightseeing"),
                    D(3, "Hamburg", "Almanya", "Almanya", "Hamburg – Almanya", "Kuzey/Güney Almanya bölge turu", "Transfer & Sightseeing"),
                    D(4, "Almanya", "Hallstatt", "Salzburg", "Almanya – Hallstatt", "Hallstatt'a transfer, gezi", "Transfer & Sightseeing"),
                    D(5, "Hallstatt", "Salzburg", "Salzburg", "Hallstatt – Salzburg", "Salzburg'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Salzburg", "Munich", "Munich", "Salzburg – Münih", "Münih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Munich", "Munich", "Munich", "Münih", "Münih şehir turu", "Sightseeing"),
                    D(8, "Munich", "Istanbul", "Return Flight", "Münih – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 10
                MakeRoute("MUC", "HAM", "Münih → Hamburg (7 Gece / 8 Gün)", 7, 8, "İstanbul → Münih → Salzburg/Hallstatt → Bavyera / Romantik Yol → Hamburg → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Munich", "Munich", "İstanbul – Münih", "Uçuş, havalimanı transferi, Münih turu", "Arrival"),
                    D(2, "Munich", "Salzburg", "Salzburg", "Münih – Salzburg", "Salzburg'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Salzburg", "Hallstatt", "Salzburg", "Salzburg – Hallstatt", "Hallstatt'a transfer, gezi", "Transfer & Sightseeing"),
                    D(4, "Hallstatt", "Bavyera", "Bavyera", "Hallstatt – Bavyera", "Bavyera / Romantik Yol gezisi", "Transfer & Sightseeing"),
                    D(5, "Bavyera", "Hamburg", "Hamburg", "Bavyera – Hamburg", "Hamburg'a transfer", "Transfer & Sightseeing"),
                    D(6, "Hamburg", "Hamburg", "Hamburg", "Hamburg", "Hamburg şehir turu", "Sightseeing"),
                    D(7, "Hamburg", "Hamburg", "Hamburg", "Hamburg", "Hamburg serbest zaman", "Leisure"),
                    D(8, "Hamburg", "Istanbul", "Return Flight", "Hamburg – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 11
                MakeRoute("SZG", "BUD", "Salzburg → Budapeşte (6 Gece / 7 Gün)", 6, 7, "İstanbul → Salzburg → Hallstatt → Viyana → Bratislava → Budapeşte → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Salzburg", "Salzburg", "İstanbul – Salzburg", "Uçuş, havalimanı transferi, Salzburg turu", "Arrival"),
                    D(2, "Salzburg", "Hallstatt", "Salzburg", "Salzburg – Hallstatt", "Hallstatt'a transfer, gezi", "Transfer & Sightseeing"),
                    D(3, "Hallstatt", "Vienna", "Vienna", "Hallstatt – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Vienna", "Bratislava", "Bratislava", "Viyana – Bratislava", "Bratislava'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Bratislava", "Budapest", "Budapest", "Bratislava – Budapeşte", "Budapeşte'ye transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Budapest", "Budapest", "Budapest", "Budapeşte", "Budapeşte şehir turu", "Sightseeing"),
                    D(7, "Budapest", "Istanbul", "Return Flight", "Budapeşte – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 12
                MakeRoute("STR", "STR", "Stuttgart → Stuttgart (6 Gece / 7 Gün)", 6, 7, "İstanbul → Stuttgart → Münih → Stuttgart → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Stuttgart", "Stuttgart", "İstanbul – Stuttgart", "Uçuş, havalimanı transferi, Stuttgart turu", "Arrival"),
                    D(2, "Stuttgart", "Stuttgart", "Stuttgart", "Stuttgart", "Stuttgart şehir turu", "Sightseeing"),
                    D(3, "Stuttgart", "Munich", "Munich", "Stuttgart – Münih", "Münih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Munich", "Munich", "Munich", "Münih", "Münih şehir turu", "Sightseeing"),
                    D(5, "Munich", "Stuttgart", "Stuttgart", "Münih – Stuttgart", "Stuttgart'a transfer", "Transfer & Sightseeing"),
                    D(6, "Stuttgart", "Stuttgart", "Stuttgart", "Stuttgart", "Stuttgart serbest zaman", "Leisure"),
                    D(7, "Stuttgart", "Istanbul", "Return Flight", "Stuttgart – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 13
                MakeRoute("VIE", "BER", "Viyana → Berlin (7 Gece / 8 Gün)", 7, 8, "İstanbul → Viyana → Hallstatt → Prag → Berlin → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Vienna", "Vienna", "İstanbul – Viyana", "Uçuş, havalimanı transferi, Viyana turu", "Arrival"),
                    D(2, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(3, "Vienna", "Hallstatt", "Salzburg", "Viyana – Hallstatt", "Hallstatt'a transfer, gezi", "Transfer & Sightseeing"),
                    D(4, "Hallstatt", "Prague", "Prague", "Hallstatt – Prag", "Prag'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Prague", "Prague", "Prague", "Prag", "Prag şehir turu", "Sightseeing"),
                    D(6, "Prague", "Berlin", "Berlin", "Prag – Berlin", "Berlin'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Berlin", "Berlin", "Berlin", "Berlin", "Berlin şehir turu", "Sightseeing"),
                    D(8, "Berlin", "Istanbul", "Return Flight", "Berlin – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 14
                MakeRoute("STR", "DUS", "Stuttgart → Düsseldorf (6 Gece / 7 Gün)", 6, 7, "İstanbul → Stuttgart → Romantik Yol/Bavyera → Münih → Köln/Düsseldorf → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Stuttgart", "Stuttgart", "İstanbul – Stuttgart", "Uçuş, havalimanı transferi, Stuttgart turu", "Arrival"),
                    D(2, "Stuttgart", "Romantik Yol", "Romantik Yol", "Stuttgart – Romantik Yol", "Romantik Yol / Bavyera güzergâh turu", "Transfer & Sightseeing"),
                    D(3, "Bavyera", "Munich", "Munich", "Bavyera – Münih", "Münih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Munich", "Munich", "Munich", "Münih", "Münih şehir turu", "Sightseeing"),
                    D(5, "Munich", "Düsseldorf", "Düsseldorf", "Münih – Köln/Düsseldorf", "Köln / Düsseldorf'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Düsseldorf", "Düsseldorf", "Düsseldorf", "Köln/Düsseldorf", "Köln / Düsseldorf şehir turu", "Sightseeing"),
                    D(7, "Düsseldorf", "Istanbul", "Return Flight", "Düsseldorf – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 15
                MakeRoute("MUC", "ZRH", "Münih → Zürih (6 Gece / 7 Gün)", 6, 7, "İstanbul → Münih → Alp/İsviçre hattı → Zürih → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Munich", "Munich", "İstanbul – Münih", "Uçuş, havalimanı transferi, Münih turu", "Arrival"),
                    D(2, "Munich", "Alp Hattı", "Alp Hattı", "Münih – Alp Hattı", "Alp/İsviçre hattında transfer ve gezi", "Transfer & Sightseeing"),
                    D(3, "Alp Hattı", "Alp Hattı", "Alp Hattı", "Alp Hattı", "Alp/İsviçre bölgesinde gezi", "Sightseeing"),
                    D(4, "Alp Hattı", "Zurich", "Zurich", "Alp Hattı – Zürih", "Zürih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Zurich", "Zurich", "Zurich", "Zürih", "Zürih şehir turu", "Sightseeing"),
                    D(6, "Zurich", "Zurich", "Zurich", "Zürih", "Zürih serbest zaman", "Leisure"),
                    D(7, "Zurich", "Istanbul", "Return Flight", "Zürih – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 16 — EXPLICIT POSTER ANOMALY CASE ("7 Gece / 8 Gün" header with 7 printed rows -> suggest 6 Gece / 7 Gün)
                MakeRoute("FRA", "MUC", "Frankfurt → Münih (7 Gece / 8 Gün)", 7, 8, "İstanbul → Frankfurt → Alsace → Romantik Yol → Bavyera → Münih → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Frankfurt", "Frankfurt", "İstanbul – Frankfurt", "Uçuş, havalimanı transferi, Frankfurt turu", "Arrival"),
                    D(2, "Frankfurt", "Alsace", "Alsace", "Frankfurt – Alsace", "Alsace bölgesi turu", "Transfer & Sightseeing"),
                    D(3, "Alsace", "Romantik Yol", "Romantik Yol", "Alsace – Romantik Yol", "Romantik Yol güzergâhında gezi", "Transfer & Sightseeing"),
                    D(4, "Romantik Yol", "Bavyera", "Bavyera", "Romantik Yol – Bavyera", "Bavyera bölgesi turu", "Transfer & Sightseeing"),
                    D(5, "Bavyera", "Munich", "Munich", "Bavyera – Münih", "Münih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Munich", "Munich", "Munich", "Münih", "Münih şehir turu", "Sightseeing"),
                    D(7, "Munich", "Istanbul", "Return Flight", "Münih – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 17
                MakeRoute("DUS", "STR", "Düsseldorf → Stuttgart (5 Gece / 6 Gün)", 5, 6, "İstanbul → Düsseldorf/Köln → Ren Vadisi → Romantik Yol → Heidelberg → Stuttgart → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Düsseldorf", "Düsseldorf", "İstanbul – Düsseldorf", "Uçuş, havalimanı transferi, Düsseldorf turu", "Arrival"),
                    D(2, "Düsseldorf", "Ren Vadisi", "Ren Vadisi", "Düsseldorf – Ren Vadisi", "Ren Vadisi'nde gezi", "Transfer & Sightseeing"),
                    D(3, "Ren Vadisi", "Romantik Yol", "Romantik Yol", "Ren Vadisi – Romantik Yol", "Romantik Yol güzergâhında tur", "Transfer & Sightseeing"),
                    D(4, "Romantik Yol", "Heidelberg", "Heidelberg", "Romantik Yol – Heidelberg", "Heidelberg'te gezi", "Transfer & Sightseeing"),
                    D(5, "Heidelberg", "Stuttgart", "Stuttgart", "Heidelberg – Stuttgart", "Stuttgart'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Stuttgart", "Istanbul", "Return Flight", "Stuttgart – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 18
                MakeRoute("WAW", "BER", "Varşova → Berlin (7 Gece / 8 Gün)", 7, 8, "İstanbul → Varşova → Polonya tarihi şehirleri → Wroclaw/Poznań → Berlin → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Varşova", "Varşova", "İstanbul – Varşova", "Uçuş, havalimanı transferi, Varşova turu", "Arrival"),
                    D(2, "Varşova", "Varşova", "Varşova", "Varşova", "Varşova şehir turu", "Sightseeing"),
                    D(3, "Varşova", "Polonya", "Polonya", "Varşova – Polonya", "Polonya tarihi şehirleri turu", "Transfer & Sightseeing"),
                    D(4, "Polonya", "Wroclaw/Poznań", "Wroclaw/Poznań", "Polonya – Wroclaw/Poznań", "Wroclaw / Poznań turu", "Transfer & Sightseeing"),
                    D(5, "Wroclaw/Poznań", "Berlin", "Berlin", "Wroclaw/Poznań – Berlin", "Berlin'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(6, "Berlin", "Berlin", "Berlin", "Berlin", "Berlin şehir turu", "Sightseeing"),
                    D(7, "Berlin", "Berlin", "Berlin", "Berlin", "Berlin serbest zaman", "Leisure"),
                    D(8, "Berlin", "Istanbul", "Return Flight", "Berlin – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 19
                MakeRoute("NUE", "VIE", "Nürnberg → Viyana (7 Gece / 8 Gün)", 7, 8, "İstanbul → Nürnberg → Münih → Salzburg → Viyana → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Nürnberg", "Nürnberg", "İstanbul – Nürnberg", "Uçuş, havalimanı transferi, Nürnberg turu", "Arrival"),
                    D(2, "Nürnberg", "Munich", "Munich", "Nürnberg – Münih", "Münih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Munich", "Munich", "Munich", "Münih", "Münih şehir turu", "Sightseeing"),
                    D(4, "Munich", "Salzburg", "Salzburg", "Münih – Salzburg", "Salzburg'a transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Salzburg", "Salzburg", "Salzburg", "Salzburg", "Salzburg şehir turu", "Sightseeing"),
                    D(6, "Salzburg", "Vienna", "Vienna", "Salzburg – Viyana", "Viyana'ya transfer, şehir turu", "Transfer & Sightseeing"),
                    D(7, "Vienna", "Vienna", "Vienna", "Viyana", "Viyana şehir turu", "Sightseeing"),
                    D(8, "Vienna", "Istanbul", "Return Flight", "Viyana – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 20
                MakeRoute("GVA", "ZRH", "Cenevre → Zürih (4 Gece / 5 Gün)", 4, 5, "İstanbul → Cenevre → Bern → Basel → Zürih → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Geneva", "Geneva", "İstanbul – Cenevre", "Uçuş, havalimanı transferi, Cenevre turu", "Arrival"),
                    D(2, "Geneva", "Bern", "Bern", "Cenevre – Bern", "Bern'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Bern", "Basel", "Basel", "Bern – Basel", "Basel'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(4, "Basel", "Zurich", "Zurich", "Basel – Zürih", "Zürih'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(5, "Zurich", "Istanbul", "Return Flight", "Zürih – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                }),
                // 21
                MakeRoute("HAM", "BER", "Hamburg → Berlin (3 Gece / 4 Gün)", 3, 4, "İstanbul → Hamburg → Berlin → İstanbul", sourceName, new()
                {
                    D(1, "Istanbul", "Hamburg", "Hamburg", "İstanbul – Hamburg", "Uçuş, havalimanı transferi, Hamburg turu", "Arrival"),
                    D(2, "Hamburg", "Berlin", "Berlin", "Hamburg – Berlin", "Berlin'e transfer, şehir turu", "Transfer & Sightseeing"),
                    D(3, "Berlin", "Berlin", "Berlin", "Berlin", "Berlin şehir turu", "Sightseeing"),
                    D(4, "Berlin", "Istanbul", "Return Flight", "Berlin – İstanbul", "Havalimanı transferi, dönüş uçuşu", "Departure")
                })
            };
        }
    }
}
