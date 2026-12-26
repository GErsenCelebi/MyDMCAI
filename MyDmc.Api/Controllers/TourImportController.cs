using MediatR;

using Microsoft.AspNetCore.Mvc;

using ClosedXML.Excel;

using System.IO;

using System.Linq;

using System;

using System.Globalization;

using System.Threading.Tasks;

using System.Collections.Generic;

using Microsoft.EntityFrameworkCore;

using MyDmc.Api.Data;

using MyDmc.Api.Models;

using MyDmc.Api.Services;

using MyDmc.Api.Services.DomainEvents;



namespace MyDmc.Api.Controllers

{

    [ApiController]

    [Route("api/[controller]")]

    public class TourImportController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IStorageService _storageService;
        private readonly ITourProjectLookupService _tourProjectLookupService;
        private readonly IFeatureFlagService? _featureFlags;
        private readonly IExcelSchemaResolverService? _schemaResolver;
        private readonly IMediator? _mediator;

        public TourImportController(
            MyDmcDbContext context, 
            IStorageService storageService, 
            ITourProjectLookupService tourProjectLookupService, 
            IFeatureFlagService? featureFlags = null,
            IExcelSchemaResolverService? schemaResolver = null,
            IMediator? mediator = null)
        {
            _context = context;
            _storageService = storageService;
            _tourProjectLookupService = tourProjectLookupService;
            _featureFlags = featureFlags;
            _schemaResolver = schemaResolver;
            _mediator = mediator;
        }

        private bool IsFlagEnabled(string key) => _featureFlags?.IsEnabled(key) ?? false;

        private string ResolveFieldValue(string entityScope, string fieldKey, string? rawValue, string fallback = "")
        {
            if (string.IsNullOrWhiteSpace(rawValue)) return fallback;
            var resolved = _schemaResolver?.TryResolveCanonicalValue(entityScope, fieldKey, rawValue);
            return !string.IsNullOrEmpty(resolved) ? resolved : fallback;
        }

        private bool ResolveBooleanFlag(string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue)) return false;
            var resolved = _schemaResolver?.TryResolveCanonicalValue("Sales", "BooleanFlag", rawValue);
            if (!string.IsNullOrEmpty(resolved))
            {
                return string.Equals(resolved, "True", StringComparison.OrdinalIgnoreCase);
            }
            var v = rawValue.Trim();
            return v.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || v == "1" || v == "✓" || v == "☑" || v == "✔" ||
                   v.Equals("X", StringComparison.OrdinalIgnoreCase) || v.Equals("YES", StringComparison.OrdinalIgnoreCase) || v.Equals("EVET", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsStaffName(string? firstName, string? lastName)
        {
            if (!string.IsNullOrWhiteSpace(firstName) && _schemaResolver?.TryResolveCanonicalValue("Passenger", "StaffRole", firstName) != null)
                return true;
            if (!string.IsNullOrWhiteSpace(lastName) && _schemaResolver?.TryResolveCanonicalValue("Passenger", "StaffRole", lastName) != null)
                return true;

            var first = (firstName ?? string.Empty).Trim().ToUpperInvariant();
            var last = (lastName ?? string.Empty).Trim().ToUpperInvariant();
            return first.Contains("DRIVER") || first.Contains("GUIDE") || first.Contains("REHBER") ||
                   first.Contains("KAPTAN") || first.Contains("SOFOR") || first.Contains("SOFÖR") ||
                   first.Contains("ŞÖFÖR") || first.Contains("ŞOFÖR") ||
                   last == "DRIVER" || last == "GUIDE" || last == "REHBER";
        }

        private static string InferDestinationFromTourCode(string? tourCode)
        {
            if (string.IsNullOrWhiteSpace(tourCode)) return string.Empty;
            var code = tourCode.Trim().ToUpperInvariant();
            if (code.StartsWith("PRG")) return "Prague";
            if (code.StartsWith("PVB")) return "Prague-Vienna-Budapest";
            if (code.StartsWith("BVP")) return "Budapest-Vienna-Prague";
            return string.Empty;
        }

        private static (int DoubleRooms, int SingleRooms, int TripleRooms, int TwinRooms, int DblEbRooms) DeriveRoomCountsFromPassengers(IEnumerable<Passenger> passengers)
        {
            static bool IsStaffPassenger(Passenger p)
            {
                var first = (p.FirstName ?? string.Empty).Trim().ToUpperInvariant();
                var last = (p.LastName ?? string.Empty).Trim().ToUpperInvariant();
                return first.Contains("DRIVER") || first.Contains("GUIDE") || first.Contains("REHBER") ||
                       first.Contains("KAPTAN") || first.Contains("SOFOR") || first.Contains("SOFÖR") ||
                       first.Contains("ŞÖFÖR") || first.Contains("ŞOFÖR") ||
                       last == "DRIVER" || last == "GUIDE" || last == "REHBER";
            }

            var paying = (passengers ?? Enumerable.Empty<Passenger>()).Where(p => !IsStaffPassenger(p)).ToList();
            int doubleRooms = 0, singleRooms = 0, tripleRooms = 0, twinRooms = 0, dblEbRooms = 0;

            // Count distinct assigned rooms first (RoomNumber != null)
            foreach (var roomGroup in paying.Where(p => p.RoomNumber.HasValue).GroupBy(p => p.RoomNumber!.Value))
            {
                var classified = roomGroup.Select(p => ClassifyRoomType(p.RoomType)).FirstOrDefault(c => !string.IsNullOrEmpty(c));
                if (string.IsNullOrEmpty(classified))
                {
                    int groupSize = roomGroup.Count();
                    classified = groupSize == 1 ? "Single" : (groupSize >= 3 ? "Triple" : "Double");
                }

                if (classified == "Single") singleRooms++;
                else if (classified == "DBL+EB") dblEbRooms++;
                else if (classified == "Triple") tripleRooms++;
                else if (classified == "Twin") twinRooms++;
                else doubleRooms++;
            }

            // Fallback for passengers without RoomNumber: group by mapped room type and divide by room capacity
            var unnumbered = paying.Where(p => !p.RoomNumber.HasValue).ToList();
            if (unnumbered.Count > 0)
            {
                int dblPax = 0, sglPax = 0, trpPax = 0, twnPax = 0, ebPax = 0;
                foreach (var p in unnumbered)
                {
                    var classified = ClassifyRoomType(p.RoomType);
                    if (classified == "Single") sglPax++;
                    else if (classified == "DBL+EB") ebPax++;
                    else if (classified == "Triple") trpPax++;
                    else if (classified == "Twin") twnPax++;
                    else if (classified == "Double") dblPax++;
                }

                singleRooms += sglPax;
                doubleRooms += (int)Math.Ceiling(dblPax / 2.0);
                twinRooms += (int)Math.Ceiling(twnPax / 2.0);
                tripleRooms += (int)Math.Ceiling(trpPax / 3.0);
                dblEbRooms += (int)Math.Ceiling(ebPax / 3.0);
            }

            return (doubleRooms, singleRooms, tripleRooms, twinRooms, dblEbRooms);
        }



        private static XLWorkbook OpenWorkbookOrCsv(IFormFile file, string defaultSheetName = "Rooming")
        {
            var ext = Path.GetExtension(file.FileName ?? string.Empty);
            using var rawStream = file.OpenReadStream();
            if (!ext.Equals(".csv", StringComparison.OrdinalIgnoreCase))
            {
                var ms = new MemoryStream();
                rawStream.CopyTo(ms);
                ms.Position = 0;
                return new XLWorkbook(ms);
            }

            using var mem = new MemoryStream();
            rawStream.CopyTo(mem);
            var bytes = mem.ToArray();
            string text = System.Text.Encoding.UTF8.GetString(bytes);
            if (text.Contains('\uFFFD'))
            {
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                text = System.Text.Encoding.GetEncoding(1254).GetString(bytes);
            }

            var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add(defaultSheetName);
            using var reader = new StringReader(text);
            string? line;
            int rowIdx = 1;
            char delimiter = ',';
            bool delimiterDetected = false;

            while ((line = reader.ReadLine()) != null)
            {
                if (!delimiterDetected && !string.IsNullOrWhiteSpace(line))
                {
                    int commas = line.Count(c => c == ',');
                    int semis = line.Count(c => c == ';');
                    delimiter = semis > commas ? ';' : ',';
                    delimiterDetected = true;
                }

                var fields = ParseCsvLine(line, delimiter);
                for (int c = 0; c < fields.Count; c++)
                {
                    ws.Cell(rowIdx, c + 1).Value = fields[c];
                }
                rowIdx++;
            }
            return wb;
        }

        private static List<string> ParseCsvLine(string line, char delimiter)
        {
            var result = new List<string>();
            if (line == null) return result;
            var cur = new System.Text.StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cur.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (ch == delimiter && !inQuotes)
                {
                    result.Add(cur.ToString().Trim());
                    cur.Clear();
                }
                else
                {
                    cur.Append(ch);
                }
            }
            result.Add(cur.ToString().Trim());
            return result;
        }

        private static IXLWorksheet? FindRoomingWorksheet(XLWorkbook wb)
        {
            var explicitWs = wb.Worksheets.FirstOrDefault(w =>
                w.Name.Equals("Rooming", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Rooms", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Room", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Passengers", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Guests", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Pax", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Rooming List", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Oda Listesi", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Yolcular", StringComparison.OrdinalIgnoreCase));
            if (explicitWs != null) return explicitWs;

            var excludedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Tours", "Tour", "TourData", "Projects", "Project", "Hotels", "Guides", "Flights",
                "Excusion", "ExcusionSales", "ExcursionSales", "Excursion", "Excursions",
                "Sales", "OptionalTours", "BaseServices", "BaseService", "Base"
            };

            foreach (var ws in wb.Worksheets)
            {
                if (excludedNames.Contains(ws.Name.Trim()) || ws.Row(1).IsEmpty()) continue;
                var headers = ws.Row(1).CellsUsed()
                    .Select(c => new string(c.GetString().Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()))
                    .Where(h => !string.IsNullOrEmpty(h))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                bool hasNameHeader = headers.Contains("name") || headers.Contains("firstname") ||
                                     headers.Contains("ad") || headers.Contains("adi") ||
                                     headers.Contains("yolcuadi") || headers.Contains("isim") ||
                                     headers.Contains("passengername");
                bool hasRoomingSignal = headers.Contains("bookingref") || headers.Contains("roomtype") ||
                                        headers.Contains("odatipi") || headers.Contains("dob") ||
                                        headers.Contains("dateofbirth") || headers.Contains("pasaportno") ||
                                        headers.Contains("passportno") || headers.Contains("paxtype");
                if (hasNameHeader && hasRoomingSignal)
                {
                    return ws;
                }
            }
            return null;
        }

        private static bool IsRoomingPivotOrSummaryRow(string? col1, string? firstName, string? lastName)
        {
            static bool IsSummaryToken(string? s)
            {
                if (string.IsNullOrWhiteSpace(s)) return false;
                var t = s.Trim();
                return t.Equals("Row Labels", StringComparison.OrdinalIgnoreCase) ||
                       t.Equals("Satır Etiketleri", StringComparison.OrdinalIgnoreCase) ||
                       t.Equals("Satir Etiketleri", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("Grand Total", StringComparison.OrdinalIgnoreCase) ||
                       t.Equals("Genel Toplam", StringComparison.OrdinalIgnoreCase) ||
                       t.Equals("Total", StringComparison.OrdinalIgnoreCase) ||
                       t.Equals("Toplam", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("Subtotal", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("Count of ", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("Sum of ", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("Sayısı ", StringComparison.OrdinalIgnoreCase);
            }

            if (IsSummaryToken(col1) || IsSummaryToken(firstName) || IsSummaryToken(lastName))
                return true;

            // Detect PivotTable room-type count rows such as "French Bed | 20", "Single Bed | 2", "Twin Bed | 6"
            if (!string.IsNullOrWhiteSpace(col1) && !string.IsNullOrEmpty(ClassifyRoomType(col1)))
            {
                var numericCandidate = (firstName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(lastName) && decimal.TryParse(numericCandidate, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
                {
                    return true;
                }
            }

            return false;
        }

        [HttpPost("dynamic-import")]
        public async Task<IActionResult> DynamicImport([FromForm] IFormFile? file = null)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file was uploaded. Please select an Excel file.");

            using var wb = OpenWorkbookOrCsv(file);
            return await HandleDynamicMultiTourImport(wb);
        }

        [HttpPost("import")]
        public async Task<IActionResult> Import(
            [FromForm] IFormFile? file = null,
            [FromForm] IFormFile? roomingFile = null, 
            [FromForm] IFormFile? salesFile = null, 
            [FromForm] IFormFile? masterdataFile = null,
            [FromForm] string? targetTourCode = null,
            [FromForm] string? targetProjectCode = null,
            [FromForm] bool? autoGenerateHotels = null)
        {
            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);
            bool fix76 = IsFlagEnabled(FeatureFlagKeys.Fix76_DisableRoomingAutoHotels);
            int hotelsImportedCount = 0;
            int hotelsAutoGenerated = 0;
            string? hotelNotice = null;

            var primaryFile = file ?? salesFile ?? roomingFile ?? masterdataFile;
            if (primaryFile == null || primaryFile.Length == 0)
            {
                return BadRequest("No file was uploaded. Please select an Excel file to import.");
            }

            // Pre-validate Rooming sheet passengers ONLY IF an explicit Rooming sheet exists in the workbook
            // 1. Determine primary workbook to extract Tour & Project metadata
            string primaryFileName = Path.GetFileNameWithoutExtension(primaryFile.FileName ?? "");

            using var primaryWb = OpenWorkbookOrCsv(primaryFile);

            var wsValidationRooming = FindRoomingWorksheet(primaryWb);

            if (wsValidationRooming != null && !wsValidationRooming.Row(1).IsEmpty() && !wsValidationRooming.Row(2).IsEmpty())
            {
                if (!ValidateRoomingSheetPax(wsValidationRooming, out string? roomingError))
                {
                    return BadRequest(new { 
                        error = roomingError ?? PassengerAgeHelper.BothBlankErrorMessage,
                        message = roomingError ?? PassengerAgeHelper.BothBlankErrorMessage 
                    });
                }
            }

            // 0. Detect Dynamic Multi-Project / Multi-Tour Workbook
            var wsDynTours = primaryWb.Worksheets.FirstOrDefault(w => 
                w.Name.Equals("Tours", StringComparison.OrdinalIgnoreCase) || 
                w.Name.Equals("Tour", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("TourData", StringComparison.OrdinalIgnoreCase));

            var wsDynRooming = primaryWb.Worksheets.FirstOrDefault(w => 
                w.Name.Equals("Rooming", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Rooms", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Passengers", StringComparison.OrdinalIgnoreCase));

            var wsDynProjects = primaryWb.Worksheets.FirstOrDefault(w => 
                w.Name.Equals("Projects", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("Project", StringComparison.OrdinalIgnoreCase));

            bool isMultiTourFile = false;
            if (wsDynTours != null && !wsDynTours.Row(1).IsEmpty() && !wsDynTours.Row(3).IsEmpty())
            {
                isMultiTourFile = true;
            }
            else if (wsDynProjects != null && !wsDynProjects.Row(1).IsEmpty() && !wsDynProjects.Row(3).IsEmpty())
            {
                isMultiTourFile = true;
            }
            else if (wsDynRooming != null && !wsDynRooming.Row(1).IsEmpty() && !wsDynRooming.Row(2).IsEmpty())
            {
                var hRow = wsDynRooming.Row(1);
                bool hasTourCodeCol = hRow.CellsUsed().Any(c => {
                    string str = c.GetString().Trim().Replace(" ", "");
                    return str.Equals("TourCode", StringComparison.OrdinalIgnoreCase) || str.Equals("TurKodu", StringComparison.OrdinalIgnoreCase);
                });
                if (hasTourCodeCol && wsDynTours != null)
                {
                    isMultiTourFile = true;
                }
            }

            if (isMultiTourFile)
            {
                return await HandleDynamicMultiTourImport(primaryWb);
            }



            if (roomingFile == null)

            {

                var wsPrimaryRooming = FindRoomingWorksheet(primaryWb);



                if (wsPrimaryRooming != null && !ValidateRoomingSheetPax(wsPrimaryRooming, out string? primaryRoomingError))

                {

                    return BadRequest(new { 

                        error = primaryRoomingError ?? PassengerAgeHelper.BothBlankErrorMessage,

                        message = primaryRoomingError ?? PassengerAgeHelper.BothBlankErrorMessage 

                    });

                }

            }



            var client = await _context.Clients.FirstOrDefaultAsync();

            if (client == null)

            {

                client = new Client { Name = "Default Client" };

                _context.Clients.Add(client);

                await _context.SaveChangesAsync();

            }



            string tourCode = targetTourCode?.Trim() ?? "";

            string projectName = targetProjectCode?.Trim() ?? "";

            string destination = "";

            DateTime? arrivalDate = null;

            DateTime? endDate = null;

            int adults = 0, children = 0, infants = 0, pax = 0;



            // ---------------------------------------------------------

            // Tier 1: Known Worksheet Inspection ("Tours", "Tour", "Projects", "Project")

            // ---------------------------------------------------------

            var wsTours = primaryWb.Worksheets.FirstOrDefault(w => 

                w.Name.Equals("Tours", StringComparison.OrdinalIgnoreCase) || 

                w.Name.Equals("Tour", StringComparison.OrdinalIgnoreCase) ||

                w.Name.Equals("TourData", StringComparison.OrdinalIgnoreCase));



            if (wsTours != null && !wsTours.Row(1).IsEmpty() && !wsTours.Row(2).IsEmpty())

            {

                var row2 = wsTours.Row(2);

                var tCodeVal = row2.Cell(1).GetString().Trim();

                var pCodeVal = row2.Cell(2).GetString().Trim();

                var destVal = row2.Cell(3).GetString().Trim();



                if (!string.IsNullOrEmpty(tCodeVal)) tourCode = tCodeVal;

                if (!string.IsNullOrEmpty(pCodeVal)) projectName = pCodeVal;

                if (!string.IsNullOrEmpty(destVal)) destination = destVal;



                arrivalDate = ParseExcelDate(row2.Cell(4));

                endDate = ParseExcelDate(row2.Cell(5));



                adults = ParseExcelInt(row2.Cell(6));

                children = ParseExcelInt(row2.Cell(7));

                infants = ParseExcelInt(row2.Cell(8));

                pax = ParseExcelInt(row2.Cell(9));

                (adults, children, infants, pax) = NormalizeTourPaxBreakdown(adults, children, infants, pax);

            }



            var wsProjects = primaryWb.Worksheets.FirstOrDefault(w => 

                w.Name.Equals("Projects", StringComparison.OrdinalIgnoreCase) ||

                w.Name.Equals("Project", StringComparison.OrdinalIgnoreCase));



            if (wsProjects != null && !wsProjects.Row(1).IsEmpty() && !wsProjects.Row(2).IsEmpty())

            {

                var pCodeVal = wsProjects.Row(2).Cell(1).GetString().Trim();

                if (!string.IsNullOrEmpty(pCodeVal)) projectName = pCodeVal;

            }



            // ---------------------------------------------------------

            // Tier 2: Filename Inspection (Split by '_' or '-')

            // ---------------------------------------------------------

            if (!string.IsNullOrEmpty(primaryFileName))

            {

                var parts = primaryFileName.Split(new[] { '_', '-' }, StringSplitOptions.RemoveEmptyEntries);

                foreach (var part in parts)

                {

                    var cleaned = part.Replace("importrooming", "", StringComparison.OrdinalIgnoreCase)

                                      .Replace("importSales", "", StringComparison.OrdinalIgnoreCase)

                                      .Replace("rooming", "", StringComparison.OrdinalIgnoreCase)

                                      .Replace("sales", "", StringComparison.OrdinalIgnoreCase)

                                      .Trim();



                    if (!string.IsNullOrEmpty(cleaned) && cleaned.Length >= 3)

                    {

                        if (string.IsNullOrEmpty(tourCode) && (cleaned.Any(char.IsDigit) || cleaned.StartsWith("BVP", StringComparison.OrdinalIgnoreCase) || cleaned.StartsWith("PVB", StringComparison.OrdinalIgnoreCase) || cleaned.StartsWith("PRJ", StringComparison.OrdinalIgnoreCase)))

                        {

                            tourCode = cleaned;

                        }

                        else if (string.IsNullOrEmpty(projectName) && !cleaned.Any(char.IsDigit))

                        {

                            projectName = cleaned;

                        }

                    }

                }

            }



            // ---------------------------------------------------------

            // Tier 3: Deep Scan ALL Worksheets (Scan rows 1-5 for headers)

            // ---------------------------------------------------------

            if (string.IsNullOrEmpty(tourCode) || string.IsNullOrEmpty(projectName))

            {

                foreach (var ws in primaryWb.Worksheets)
                {
                    if (ws.Row(1).IsEmpty() && ws.Row(2).IsEmpty()) continue;
                    int maxHeaderRow = 5;

                    for (int r = 1; r <= maxHeaderRow; r++)
                    {
                        var row = ws.Row(r);
                        if (row.IsEmpty()) continue;
                        int lastCol = Math.Min(row.LastCellUsed()?.Address.ColumnNumber ?? 1, 20);



                        for (int c = 1; c <= lastCol; c++)

                        {

                            var headerVal = row.Cell(c).GetString().Trim();

                            if (string.IsNullOrEmpty(headerVal)) continue;



                            // Check for Tour Code header

                            if (string.IsNullOrEmpty(tourCode) && (

                                headerVal.Equals("Tour Code", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("TourCode", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("Tour", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("Tour No", StringComparison.OrdinalIgnoreCase)))

                            {

                                var valBelow = ws.Row(r + 1).Cell(c).GetString().Trim();

                                if (!string.IsNullOrEmpty(valBelow)) tourCode = valBelow;

                            }



                            // Check for Project header

                            if (string.IsNullOrEmpty(projectName) && (

                                headerVal.Equals("Project", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("Project Code", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("Project Name", StringComparison.OrdinalIgnoreCase) ||

                                headerVal.Equals("ProjectCode", StringComparison.OrdinalIgnoreCase)))

                            {

                                var valBelow = ws.Row(r + 1).Cell(c).GetString().Trim();

                                if (!string.IsNullOrEmpty(valBelow)) projectName = valBelow;

                            }

                        }



                        if (!string.IsNullOrEmpty(tourCode) && !string.IsNullOrEmpty(projectName)) break;

                    }



                    if (!string.IsNullOrEmpty(tourCode) && !string.IsNullOrEmpty(projectName)) break;

                }

            }



            // ---------------------------------------------------------

            // Tier 4: Clear Diagnostic Error if Tour Code is missing

            // ---------------------------------------------------------

            if (string.IsNullOrEmpty(tourCode))

            {

                var sheetNames = string.Join(", ", primaryWb.Worksheets.Select(w => $"'{w.Name}'"));

                return BadRequest(new { 

                    error = $"❌ Could not identify Tour Code from uploaded file '{primaryFileName}'.\n\n" +

                            $"• Scanned Worksheets: [{sheetNames}]\n" +

                            $"• Scanned Filename: '{primaryFileName}'\n\n" +

                            $"Please check:\n" +

                            $"1. Ensure your Excel file name includes the Tour Code (e.g. 'BVP28082026_rooming.xlsx'), OR\n" +

                            $"2. Ensure one worksheet ('Tours' or 'Rooming') has a 'Tour Code' column header with the tour code value in row 2."

                });

            }



            // 2. Resolve Project robustly (by Code or Description)

            Project? project = null;

            if (!string.IsNullOrEmpty(projectName))

            {

                project = await _context.Projects.FirstOrDefaultAsync(p => p.ProjectCode.ToLower() == projectName.ToLower() || p.Description.ToLower() == projectName.ToLower());

                if (project == null)

                {

                    project = await _context.Projects.FirstOrDefaultAsync(p => p.Description.ToLower().Contains(projectName.ToLower()) || projectName.ToLower().Contains(p.Description.ToLower()));

                }

            }



            if (project == null)

            {

                if (!string.IsNullOrEmpty(projectName))

                {

                    project = new Project { 

                        ProjectCode = projectName.Length > 20 ? projectName.Substring(0, 20).Replace(" ", "") : projectName, 

                        Description = projectName, 

                        ProjectStatusId = 3, 

                        ClientId = client.Id 

                    };

                    _context.Projects.Add(project);

                    await _context.SaveChangesAsync();

                }

                else

                {

                    project = await _context.Projects.FirstOrDefaultAsync();

                    if (project == null)

                    {

                        project = new Project { ProjectCode = "PRJ-DEFAULT", Description = "Default Project", ProjectStatusId = 3, ClientId = client.Id };

                        _context.Projects.Add(project);

                        await _context.SaveChangesAsync();

                    }

                }

            }



            // 3. Resolve or Upsert Tour

            var tour = await _context.Tours

                .Include(t => t.Passengers)

                .Include(t => t.Bookings)

                .Include(t => t.TourServices)

                .FirstOrDefaultAsync(t => t.TourCode.ToLower() == tourCode.ToLower());



            if (!arrivalDate.HasValue && !string.IsNullOrEmpty(tourCode))

            {

                string digits = new string(tourCode.Where(char.IsDigit).ToArray());

                if (digits.Length == 8 && DateTime.TryParseExact(digits, "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTourDate))

                {

                    arrivalDate = parsedTourDate;

                    endDate = parsedTourDate.AddDays(7);

                }

            }



            var (normAdults, normChildren, normInfants, normPax) = NormalizeTourPaxBreakdown(adults, children, infants, pax);

            if (tour == null)

            {

                tour = new Tour

                {

                    TourCode = tourCode,

                    ProjectId = project.Id,

                    Destination = !string.IsNullOrEmpty(destination) ? destination : (fix76 ? InferDestinationFromTourCode(tourCode) : "Budapest-Vienna-Prague"),

                    ArrivalDate = arrivalDate ?? DateTime.Now,

                    EndDate = endDate ?? DateTime.Now.AddDays(7),

                    Adults = normAdults,

                    Children = normChildren,

                    Infants = normInfants,

                    Pax = normPax,

                    TourStatusId = 1

                };

                _context.Tours.Add(tour);

                await _context.SaveChangesAsync();

            }

            else

            {

                // Update existing tour metadata safely without erasing children

                if (!string.IsNullOrEmpty(destination) && destination != "Imported Tour") tour.Destination = destination;

                if (arrivalDate.HasValue) tour.ArrivalDate = arrivalDate.Value;

                if (endDate.HasValue) tour.EndDate = endDate.Value;

                if (normPax > 0) tour.Pax = normPax;

                if (normAdults > 0) tour.Adults = normAdults;

                if (normChildren > 0) tour.Children = normChildren;

                if (normInfants > 0) tour.Infants = normInfants;

                if (tour.Pax > 0 && tour.Adults == 0 && tour.Children == 0 && tour.Infants == 0)
                {
                    tour.Adults = tour.Pax;
                }

                await _context.SaveChangesAsync();

            }



            // 3.4 Ensure tour folders exist and persist uploaded import files to storage Import directory

            if (_storageService != null && !string.IsNullOrWhiteSpace(tour.TourCode) && !string.IsNullOrWhiteSpace(project.ProjectCode))

            {

                await _storageService.EnsureTourFoldersAsync(project.ProjectCode, tour.TourCode);



                if (roomingFile != null && roomingFile.Length > 0)

                {

                    try

                    {

                        await _storageService.SaveImportFileAsync(project.ProjectCode, tour.TourCode, roomingFile);

                    }

                    catch { }

                }

                if (salesFile != null && salesFile.Length > 0)

                {

                    try

                    {

                        await _storageService.SaveImportFileAsync(project.ProjectCode, tour.TourCode, salesFile);

                    }

                    catch { }

                }

                if (masterdataFile != null && masterdataFile.Length > 0)

                {

                    try

                    {

                        await _storageService.SaveImportFileAsync(project.ProjectCode, tour.TourCode, masterdataFile);

                    }

                    catch { }

                }

            }



            // 3.5 Process MasterData File (if provided or present in rooming file)

            var masterDataStreamFile = masterdataFile ?? roomingFile;

            if (masterDataStreamFile != null)

            {

                using var wbMaster = OpenWorkbookOrCsv(masterDataStreamFile);



                // Hotels Sheet in MasterData

                var wsMHotels = wbMaster.Worksheets.FirstOrDefault(w => w.Name.Equals("Hotels", StringComparison.OrdinalIgnoreCase));

                if (wsMHotels != null && wsMHotels.RangeUsed() != null && wsMHotels.RowsUsed().Count() >= 2)

                {

                    for (int r = 2; r <= wsMHotels.LastRowUsed()!.RowNumber(); r++)

                    {

                        var row = wsMHotels.Row(r);

                        string hName = row.Cell(1).GetString().Trim();

                        if (string.IsNullOrEmpty(hName)) continue;



                        string location = "";

                        int starRating = 4;

                        string contactName = "Reservations";

                        string contactRole = "Manager";

                        string email = "";

                        string phone = "";



                        bool is16Col = wsMHotels.Row(1).LastCellUsed()?.Address.ColumnNumber >= 16;

                        decimal sglRoomRate = 0, sglPaxRate = 0, dblRoomRate = 0, dblPaxRate = 0;

                        decimal twnRoomRate = 0, twnPaxRate = 0, trpRoomRate = 0, trpPaxRate = 0;

                        string pricingBasis = "Pax";



                        if (is16Col)

                        {

                            location = row.Cell(2).GetString().Trim();

                            int.TryParse(row.Cell(3).GetString().Trim(), out starRating);

                            contactName = row.Cell(4).GetString().Trim();

                            contactRole = row.Cell(5).GetString().Trim();

                            email = row.Cell(6).GetString().Trim();

                            phone = row.Cell(7).GetString().Trim();



                            decimal.TryParse(row.Cell(8).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out sglRoomRate);

                            decimal.TryParse(row.Cell(9).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out sglPaxRate);

                            decimal.TryParse(row.Cell(10).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out dblRoomRate);

                            decimal.TryParse(row.Cell(11).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out dblPaxRate);

                            decimal.TryParse(row.Cell(12).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out twnRoomRate);

                            decimal.TryParse(row.Cell(13).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out twnPaxRate);

                            decimal.TryParse(row.Cell(14).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out trpRoomRate);

                            decimal.TryParse(row.Cell(15).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out trpPaxRate);

                            pricingBasis = row.Cell(16).GetString().Trim();

                        }

                        else

                        {

                            location = row.Cell(2).GetString().Trim();

                            int.TryParse(row.Cell(3).GetString().Trim(), out starRating);

                            decimal.TryParse(row.Cell(4).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out sglPaxRate);

                            decimal.TryParse(row.Cell(5).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out dblPaxRate);

                            decimal.TryParse(row.Cell(6).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out twnPaxRate);

                            decimal.TryParse(row.Cell(7).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out trpPaxRate);

                            pricingBasis = row.Cell(8).GetString().Trim();

                        }



                        if (sglRoomRate == 0 && sglPaxRate > 0) sglRoomRate = sglPaxRate;

                        if (sglPaxRate == 0 && sglRoomRate > 0) sglPaxRate = sglRoomRate;



                        if (dblRoomRate == 0 && dblPaxRate > 0) dblRoomRate = dblPaxRate * 2;

                        if (dblPaxRate == 0 && dblRoomRate > 0) dblPaxRate = dblRoomRate / 2;



                        if (twnRoomRate == 0 && twnPaxRate > 0) twnRoomRate = twnPaxRate * 2;

                        if (twnPaxRate == 0 && twnRoomRate > 0) twnPaxRate = twnRoomRate / 2;



                        if (trpRoomRate == 0 && trpPaxRate > 0) trpRoomRate = trpPaxRate * 3;

                        if (trpPaxRate == 0 && trpRoomRate > 0) trpPaxRate = trpRoomRate / 3;



                        var dbH = await _context.Hotels.FirstOrDefaultAsync(h => h.Name.ToLower() == hName.ToLower());

                        if (dbH == null)

                        {

                            dbH = new Hotel

                            {

                                Name = hName,

                                Location = !string.IsNullOrEmpty(location) ? location : "Budapest-Vienna-Prague",

                                StarRating = starRating > 0 ? starRating : 4,

                                ContactName = contactName,

                                ContactRole = contactRole,

                                Email = email,

                                Phone = phone,

                                SingleRoomRate = sglRoomRate > 0 ? sglRoomRate : sglPaxRate,

                                SinglePaxRate = sglPaxRate > 0 ? sglPaxRate : sglRoomRate,

                                DoubleRoomRate = dblRoomRate > 0 ? dblRoomRate : dblPaxRate * 2,

                                DoublePaxRate = dblPaxRate > 0 ? dblPaxRate : dblRoomRate / 2,

                                TwinRoomRate = twnRoomRate > 0 ? twnRoomRate : twnPaxRate * 2,

                                TwinPaxRate = twnPaxRate > 0 ? twnPaxRate : twnRoomRate / 2,

                                TripleRoomRate = trpRoomRate > 0 ? trpRoomRate : trpPaxRate * 3,

                                TriplePaxRate = trpPaxRate > 0 ? trpPaxRate : trpRoomRate / 3,

                                PricingBasis = ResolveFieldValue("Hotel", "PricingBasis", pricingBasis, "Pax")

                            };

                            _context.Hotels.Add(dbH);

                        }

                        else

                        {

                            if (!string.IsNullOrEmpty(location)) dbH.Location = location;

                            if (starRating > 0) dbH.StarRating = starRating;

                            if (!string.IsNullOrEmpty(email)) dbH.Email = email;

                            if (!string.IsNullOrEmpty(phone)) dbH.Phone = phone;

                            dbH.SingleRoomRate = sglRoomRate > 0 ? sglRoomRate : (sglPaxRate > 0 ? sglPaxRate : dbH.SingleRoomRate);

                            dbH.SinglePaxRate = sglPaxRate > 0 ? sglPaxRate : (sglRoomRate > 0 ? sglRoomRate : dbH.SinglePaxRate);

                            dbH.DoubleRoomRate = dblRoomRate > 0 ? dblRoomRate : (dblPaxRate > 0 ? dblPaxRate * 2 : dbH.DoubleRoomRate);

                            dbH.DoublePaxRate = dblPaxRate > 0 ? dblPaxRate : (dblRoomRate > 0 ? dblRoomRate / 2 : dbH.DoublePaxRate);

                            dbH.TwinRoomRate = twnRoomRate > 0 ? twnRoomRate : (twnPaxRate > 0 ? twnPaxRate * 2 : dbH.TwinRoomRate);

                            dbH.TwinPaxRate = twnPaxRate > 0 ? twnPaxRate : (twnRoomRate > 0 ? twnRoomRate / 2 : dbH.TwinPaxRate);

                            dbH.TripleRoomRate = trpRoomRate > 0 ? trpRoomRate : (trpPaxRate > 0 ? trpPaxRate * 3 : dbH.TripleRoomRate);

                            dbH.TriplePaxRate = trpPaxRate > 0 ? trpPaxRate : (trpRoomRate > 0 ? trpRoomRate / 3 : dbH.TriplePaxRate);

                            if (!string.IsNullOrEmpty(pricingBasis)) dbH.PricingBasis = ResolveFieldValue("Hotel", "PricingBasis", pricingBasis, dbH.PricingBasis ?? "Pax");

                        }

                    }

                    await _context.SaveChangesAsync();

                }



                // Guides Sheet in MasterData

                var wsMGuides = wbMaster.Worksheets.FirstOrDefault(w => w.Name.Equals("Guides", StringComparison.OrdinalIgnoreCase));

                if (wsMGuides != null && wsMGuides.RangeUsed() != null && wsMGuides.RowsUsed().Count() >= 2)

                {

                    for (int r = 2; r <= wsMGuides.LastRowUsed()!.RowNumber(); r++)

                    {

                        var row = wsMGuides.Row(r);

                        string gName = row.Cell(1).GetString().Trim();

                        if (string.IsNullOrEmpty(gName)) continue;



                        string lang = row.Cell(2).GetString().Trim();

                        string phone = row.Cell(3).GetString().Trim();

                        decimal.TryParse(row.Cell(4).GetString().Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dailyRate);



                        var dbG = await _context.Guides.FirstOrDefaultAsync(g => g.Name.ToLower() == gName.ToLower());

                        if (dbG == null)

                        {

                            dbG = new Guide { Name = gName, Language = lang, PhoneNumber = phone, DailyRate = dailyRate };

                            _context.Guides.Add(dbG);

                            await _context.SaveChangesAsync();

                        }



                        // Automatically create Guide TourService line for this tour if not present

                        var existingGuideSvc = await _context.TourServices.FirstOrDefaultAsync(ts => ts.TourId == tour.Id && (ts.ServiceCategoryId == 2 || ts.GuideId == dbG.Id));

                        if (existingGuideSvc == null)

                        {

                            int tourDays = 1;

                            if (tour.ArrivalDate != default && tour.EndDate != default)

                            {

                                tourDays = (int)(tour.EndDate.Date - tour.ArrivalDate.Date).TotalDays + 1;

                                if (tourDays < 1) tourDays = 1;

                            }

                            decimal gRate = dbG.DailyRate > 0 ? dbG.DailyRate : (dailyRate > 0 ? dailyRate : 150m);

                            var guideSvc = new TourService

                            {

                                TourId = tour.Id,

                                ServiceCategoryId = 4, // Guide

                                Description = $"Guide - {dbG.Name}",

                                GuideId = dbG.Id,

                                StartDate = tour.ArrivalDate,

                                EndDate = tour.EndDate,

                                ServiceDate = tour.ArrivalDate,

                                ServiceEndDate = tour.EndDate,

                                TotalNights = tourDays > 1 ? tourDays - 1 : 1,

                                Quantity = tourDays,

                                UnitPrice = gRate,

                                TotalAmount = tourDays * gRate,

                                IsRevenue = false

                            };

                            _context.TourServices.Add(guideSvc);

                        }

                    }

                    await _context.SaveChangesAsync();

                }

            }



            // 4. Process Rooming File (if provided, or if primary file contains a Rooming worksheet)

            var effectiveRoomingFile = roomingFile ?? (salesFile == null && masterdataFile == null && FindRoomingWorksheet(primaryWb) != null ? primaryFile : null);

            if (effectiveRoomingFile != null)

            {

                using var wbRooming = OpenWorkbookOrCsv(effectiveRoomingFile);



                // Flights

                var wsFlights = wbRooming.Worksheets.FirstOrDefault(w => w.Name.Equals("Flights", StringComparison.OrdinalIgnoreCase));

                if (wsFlights != null && wsFlights.RangeUsed() != null && wsFlights.RowsUsed().Count() >= 2)

                {

                    var arrRow = wsFlights.Row(2);

                    if (!arrRow.Cell(1).IsEmpty()) tour.ArrivalFlight = arrRow.Cell(1).GetString().Trim();

                    if (!arrRow.Cell(3).IsEmpty()) tour.ArrivalAirport = arrRow.Cell(3).GetString().Trim();

                    string arrDateStr = arrRow.Cell(4).GetString().Trim();

                    if (arrDateStr.Length >= 10 && DateTime.TryParseExact(arrDateStr.Substring(0, 10), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var aDate))

                        tour.ArrivalDate = aDate;



                    if (wsFlights.RowsUsed().Count() >= 3)

                    {

                        var depRow = wsFlights.Row(3);

                        if (!depRow.Cell(1).IsEmpty()) tour.DepartureFlight = depRow.Cell(1).GetString().Trim();

                        if (!depRow.Cell(2).IsEmpty()) tour.DepartureAirport = depRow.Cell(2).GetString().Trim();

                        string depDateStr = depRow.Cell(4).GetString().Trim();

                        if (depDateStr.Length >= 10 && DateTime.TryParseExact(depDateStr.Substring(0, 10), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var eDate))

                            tour.EndDate = eDate;

                    }

                }



                // Rooming Passengers

                var wsRooming = FindRoomingWorksheet(wbRooming);

                if (wsRooming != null && !wsRooming.Row(1).IsEmpty() && !wsRooming.Row(2).IsEmpty())

                {

                    // Clear existing TourExcursionSales, Passengers, and Bookings for this tour (FK-safe order)

                    var priorExcSales = await _context.TourExcursionSales.Where(s => s.TourId == tour.Id).ToListAsync();
                    if (priorExcSales.Any()) _context.TourExcursionSales.RemoveRange(priorExcSales);

                    if (tour.Passengers != null && tour.Passengers.Any()) _context.Passengers.RemoveRange(tour.Passengers);

                    if (tour.Bookings != null && tour.Bookings.Any()) _context.Bookings.RemoveRange(tour.Bookings);

                    await _context.SaveChangesAsync();



                    // Load ExcelMapping.json

                    string jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "Config", "ExcelMapping.json");

                    Dictionary<string, Dictionary<string, System.Text.Json.JsonElement>>? mappings = null;

                    if (System.IO.File.Exists(jsonPath))

                    {

                        var mappingJson = System.IO.File.ReadAllText(jsonPath);

                        mappings = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, System.Text.Json.JsonElement>>>(mappingJson);

                    }



                    var roomingHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                    var headerRow = wsRooming.Row(1);

                    int lastCol = headerRow.LastCellUsed()?.Address.ColumnNumber ?? 20;

                    for (int c = 1; c <= lastCol; c++)

                    {

                        string hName = headerRow.Cell(c).GetString().Trim();

                        if (!string.IsNullOrEmpty(hName) && !roomingHeaders.ContainsKey(hName))

                        {

                            roomingHeaders[hName] = c;

                            if (mappings != null && mappings.ContainsKey("Rooming"))

                            {

                                foreach (var kvp in mappings["Rooming"])

                                {

                                    if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.Array)

                                    {

                                        foreach (var alias in kvp.Value.EnumerateArray())

                                        {

                                            if (alias.GetString()?.Equals(hName, StringComparison.OrdinalIgnoreCase) == true)

                                            {

                                                if (!roomingHeaders.ContainsKey(kvp.Key)) roomingHeaders[kvp.Key] = c;

                                            }

                                        }

                                    }

                                }

                            }

                        }

                    }



                    string NormalizeHeader(string h)

                    {

                        if (string.IsNullOrEmpty(h)) return string.Empty;

                        var cleaned = h.ToLowerInvariant()
                            .Replace("ı", "i").Replace("ğ", "g").Replace("ü", "u")
                            .Replace("ş", "s").Replace("ö", "o").Replace("ç", "c");

                        return new string(cleaned.Where(char.IsLetterOrDigit).ToArray());

                    }



                    int GetCol(params string[] headerNames)

                    {

                        // 1. Exact case-insensitive match
                        foreach (var name in headerNames)

                        {

                            if (roomingHeaders.TryGetValue(name, out int col)) return col;

                        }



                        // 2. Exact normalized match
                        foreach (var name in headerNames)

                        {

                            string normSearch = NormalizeHeader(name);

                            if (string.IsNullOrEmpty(normSearch)) continue;

                            foreach (var kvp in roomingHeaders)

                            {

                                string normKey = NormalizeHeader(kvp.Key);

                                if (normKey == normSearch) return kvp.Value;

                            }

                        }



                        // 3. Guarded prefix/substring match (Length >= 4, never mixing first name and surname)
                        foreach (var name in headerNames)

                        {

                            string normSearch = NormalizeHeader(name);

                            if (string.IsNullOrEmpty(normSearch) || normSearch.Length < 4) continue;

                            bool isSurnameSearch = normSearch.Contains("soyad") || normSearch.Contains("surname") || normSearch.Contains("lastname");
                            bool isFirstNameSearch = (normSearch.Contains("ad") || normSearch.Contains("name") || normSearch.Contains("firstname") || normSearch.Contains("isim")) && !isSurnameSearch;

                            foreach (var kvp in roomingHeaders)

                            {

                                string normKey = NormalizeHeader(kvp.Key);

                                if (string.IsNullOrEmpty(normKey) || normKey.Length < 4) continue;

                                bool isSurnameKey = normKey.Contains("soyad") || normKey.Contains("surname") || normKey.Contains("lastname");
                                bool isFirstNameKey = (normKey.Contains("ad") || normKey.Contains("name") || normKey.Contains("firstname") || normKey.Contains("isim")) && !isSurnameKey;

                                // Prevent cross-matching between first name and surname
                                if (isSurnameSearch && isFirstNameKey) continue;
                                if (isFirstNameSearch && isSurnameKey) continue;

                                if (normKey.StartsWith(normSearch) || normSearch.StartsWith(normKey) || normKey.Contains(normSearch) || normSearch.Contains(normKey)) return kvp.Value;

                            }

                        }

                        return -1;

                    }



                    string GetVal(IXLRow r, params string[] headerNames)

                    {

                        int c = GetCol(headerNames);

                        if (c != -1)

                        {

                            var cellVal = r.Cell(c).GetString().Trim();

                            if (!string.IsNullOrEmpty(cellVal)) return cellVal;

                        }

                        return string.Empty;

                    }

                    var rawHeaderList = new List<string>();
                    for (int c = 1; c <= lastCol; c++)
                    {
                        rawHeaderList.Add(headerRow.Cell(c).GetString().Trim());
                    }

                    Dictionary<string, int> schemaMappings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    if (_schemaResolver != null)
                    {
                        try
                        {
                            schemaMappings = await _schemaResolver.ResolveColumnMappingsAsync(rawHeaderList, "Passenger");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine("Schema resolver failed: " + ex.Message);
                        }
                    }

                    int GetColFast(string fieldKey, params string[] fallbackAliases)
                    {
                        if (schemaMappings.TryGetValue(fieldKey, out int resolvedCol) && resolvedCol > 0)
                        {
                            return resolvedCol;
                        }
                        return GetCol(fallbackAliases);
                    }

                    int cBookingRef = GetColFast("BookingRef", "BookingRef", "Booking ref", "Booking Reference", "Rezervasyon No", "PNR", "Room", "Oda No");
                    int cFirstName = GetColFast("FirstName", "FirstName", "First Name", "Yolcu Adı", "Ad", "Adı", "Adi", "Name", "İsim", "PassengerName");
                    int cLastName = GetColFast("LastName", "LastName", "Last Name", "Yolcu Soyadı", "Soyad", "Soyadı", "Soyadi", "Surname", "Soyisim");
                    int cGender = GetColFast("Gender", "Gender", "Cinsiyet", "Sex");
                    int cIdNumber = GetColFast("NationalId", "ID", "TCKN", "TC", "KimlikNo", "TcKimlikNo", "National ID");
                    int cPassportNo = GetColFast("PassportNumber", "PassportNo", "PasportNo", "Pasport No", "Pasaport No", "Pasaport N", "Passport", "Pasaport", "Pass No", "No");
                    int cPassportType = GetColFast("PassportType", "PassportType", "Pasaport Type", "Pasaport Tipi", "Type");
                    int cVisaNo = GetColFast("VisaNo", "VisaNo", "Visa#", "Vizeno", "Vize No", "Visa", "Vize", "Visa Number");
                    int cPhone = GetColFast("Phone", "Phone", "Telefon", "Mobile", "GSM", "Cep");
                    int cDob = GetColFast("DateOfBirth", "DateOfBirth", "DoB", "Doğum Tarihi", "Doğum Tar", "DOB", "BirthDay", "DogunGunu", "Birth Date");
                    int cRoomType = GetColFast("RoomType", "RoomType2", "Room Type", "RoomType", "Oda Tipi", "Oda", "Bed Type");
                    int cAddress = GetColFast("Address", "Address", "Adress", "Adres", "İkametgah", "Yolcu Adresi");
                    int cPaxType = GetColFast("PaxType", "PaxType", "Pax Type", "Type", "Yolcu Tipi");

                    int pAdults = 0, pChildren = 0, pInfants = 0;
                    Booking? currentBooking = null;
                    int lastRow = 5000;

                    var refToRoomMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    int nextRoomNum = 1;
                    int emptyStreak = 0;

                    for (int r = 2; r <= lastRow; r++)
                    {
                        var row = wsRooming.Row(r);
                        string col1 = row.Cell(1).GetString().Trim();
                        string bookingRef = cBookingRef > 0 ? row.Cell(cBookingRef).GetString().Trim() : GetVal(row, "BookingRef", "Booking ref", "Booking Reference", "Rezervasyon No", "PNR", "Room", "Oda No");
                        string firstName = cFirstName > 0 ? row.Cell(cFirstName).GetString().Trim() : GetVal(row, "FirstName", "First Name", "Yolcu Adı", "Ad", "Adı", "Adi", "Name", "İsim", "PassengerName");
                        string lastName = cLastName > 0 ? row.Cell(cLastName).GetString().Trim() : GetVal(row, "LastName", "Last Name", "Yolcu Soyadı", "Soyad", "Soyadı", "Soyadi", "Surname", "Soyisim");

                        if (string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName) && string.IsNullOrEmpty(col1) && string.IsNullOrEmpty(bookingRef))
                        {
                            emptyStreak++;
                            if (emptyStreak >= 10) break;
                            continue;
                        }
                        emptyStreak = 0;

                        if (IsRoomingPivotOrSummaryRow(col1, firstName, lastName) || IsRoomingPivotOrSummaryRow(bookingRef, firstName, lastName))
                        {
                            break;
                        }

                        if (!string.IsNullOrEmpty(bookingRef) || (!string.IsNullOrEmpty(col1) && col1.Contains("-") && GetCol("Yolcu Adı") != 1))
                        {
                            string finalRef = !string.IsNullOrEmpty(bookingRef) ? bookingRef : col1;
                            currentBooking = new Booking
                            {
                                TourId = tour.Id,
                                ClientId = client.Id,
                                ServiceType = finalRef,
                                BookingDate = tour.ArrivalDate,
                                Status = "Confirmed"
                            };
                            _context.Bookings.Add(currentBooking);
                            await _context.SaveChangesAsync();
                        }

                        if (string.IsNullOrEmpty(firstName))
                        {
                            if (!string.IsNullOrEmpty(col1) && !col1.Contains("-")) firstName = col1;
                        }

                        if (string.IsNullOrEmpty(lastName) && firstName.Contains(" "))
                        {
                            int lastSpace = firstName.LastIndexOf(' ');
                            lastName = firstName.Substring(lastSpace + 1);
                            firstName = firstName.Substring(0, lastSpace);
                        }

                        if (string.IsNullOrEmpty(firstName)) continue;

                        string genderRaw = cGender > 0 ? row.Cell(cGender).GetString().Trim() : GetVal(row, "Gender", "Cinsiyet", "Sex");
                        string gender = ResolveFieldValue("Passenger", "Gender", genderRaw, genderRaw);
                        string tc = cIdNumber > 0 ? row.Cell(cIdNumber).GetString().Trim() : GetVal(row, "NationalId", "T.C. Kimlik", "T.C. Kimlik No", "TC", "IdentityNo");
                        string roomTypeRaw = cRoomType > 0 ? row.Cell(cRoomType).GetString().Trim() : GetVal(row, "RoomType", "RoomType2", "Room Type", "Oda Tipi", "Room Tipi", "Oda");
                        string roomType = ResolveFieldValue("Passenger", "RoomType", roomTypeRaw, "");
                        if (string.IsNullOrEmpty(roomType))
                        {
                            string normRt = ClassifyRoomType(roomTypeRaw);
                            roomType = !string.IsNullOrEmpty(normRt) ? normRt : roomTypeRaw;
                        }

                        string phone = cPhone > 0 ? row.Cell(cPhone).GetString().Trim() : GetVal(row, "Phone", "Telefon", "Tel", "Mobile", "Gsm");
                        if (string.IsNullOrEmpty(phone))
                        {
                            for (int pc = 1; pc <= lastCol; pc++)
                            {
                                var normPh = NormalizeHeader(headerRow.Cell(pc).GetString());
                                if (normPh == "phone" || normPh == "telefon" || normPh == "mobile" || normPh == "gsm")
                                {
                                    var altPh = row.Cell(pc).GetString().Trim();
                                    if (!string.IsNullOrEmpty(altPh)) { phone = altPh; break; }
                                }
                            }
                        }
                        string passportNo = cPassportNo > 0 ? row.Cell(cPassportNo).GetString().Trim() : GetVal(row, "PassportNo", "PasportNo", "Pasport No", "Pasaport No", "Pasaport N", "Passport", "Pasaport", "Pass No");
                        string passportTypeRaw = cPassportType > 0 ? row.Cell(cPassportType).GetString().Trim() : GetVal(row, "PassportType", "Pasaport ty", "Pasaport Type", "Passport Tipi");
                        string passportType = ResolveFieldValue("Passenger", "PassportType", passportTypeRaw, passportTypeRaw);
                        string visaNo = cVisaNo > 0 ? row.Cell(cVisaNo).GetString().Trim() : GetVal(row, "VisaNo", "Vizeno", "Vize No", "Visa", "Vize", "Visa Number");
                        string address = cAddress > 0 ? row.Cell(cAddress).GetString().Trim() : GetVal(row, "Address", "Adres", "İkametgah", "Adresi", "Yolcu Adresi");
                        string paxTypeRaw = cPaxType > 0 ? row.Cell(cPaxType).GetString().Trim() : GetVal(row, "PaxType", "Pax Type", "Yolcu Tipi");
                        string paxType = ResolveFieldValue("Passenger", "PaxType", paxTypeRaw, paxTypeRaw);

                        int dobCol = cDob > 0 ? cDob : GetCol("DateOfBirth", "DoB", "Doğum Tar", "Doğum Tarihi", "DOB", "Birth Date");
                        DateTime? dob = dobCol != -1 ? ParseExcelDate(row.Cell(dobCol)) : null;



                        int.TryParse(GetVal(row, "PaxNo"), out int paxIndex);



                        int? assignedRoomNumber = null;

                        string keyRef = !string.IsNullOrEmpty(bookingRef) ? bookingRef : (!string.IsNullOrEmpty(col1) && col1.Contains("-") ? col1 : "");

                        if (!string.IsNullOrEmpty(keyRef))

                        {

                            if (!refToRoomMap.TryGetValue(keyRef, out int rm))

                            {

                                var m = System.Text.RegularExpressions.Regex.Match(keyRef, @"(?:Room\s*|Oda\s*)?(\d+)");
                                if (m.Success && int.TryParse(m.Groups[1].Value, out int parsedRm) && parsedRm > 0)
                                {
                                    rm = parsedRm;
                                }
                                else
                                {
                                    rm = nextRoomNum++;
                                }

                                refToRoomMap[keyRef] = rm;

                            }

                            assignedRoomNumber = rm;

                        }



                        DateTime refDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;

                        string computedPaxType = PassengerAgeHelper.DeterminePaxType(dob, paxType, refDate);



                        var passenger = new Passenger

                        {

                            TourId = tour.Id,

                            FirstName = firstName,

                            LastName = lastName,

                            Gender = gender,

                            NationalId = tc,

                            RoomType = roomType,

                            RoomNumber = assignedRoomNumber,

                            PaxType = computedPaxType,

                            DateOfBirth = dob,

                            Phone = phone,

                            PassportNo = passportNo,

                            PassportType = passportType,

                            VisaNo = visaNo,

                            Address = address,

                            Pax = paxIndex

                        };

                        _context.Passengers.Add(passenger);



                        bool isStaff = IsStaffName(firstName, lastName);



                        if (!isStaff)

                        {

                            if (computedPaxType.Equals("Children", StringComparison.OrdinalIgnoreCase)) pChildren++;

                            else if (computedPaxType.Equals("Infant", StringComparison.OrdinalIgnoreCase)) pInfants++;

                            else pAdults++;

                        }

                    }



                    // Save all added passengers to the database first so the subsequent DB query returns them

                    await _context.SaveChangesAsync();



                    DateTime tourRefDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;

                    var allTourPassengers = await _context.Passengers.Where(p => p.TourId == tour.Id).ToListAsync();

                    var payingPax = allTourPassengers.Where(p => !IsStaffName(p.FirstName, p.LastName)).ToList();



                    int pAdultsCount = payingPax.Count(p => !PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, tourRefDate) && !(p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK"))));

                    int pChildrenCount = payingPax.Count(p => PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, tourRefDate));

                    int pInfantsCount = payingPax.Count(p => p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK") || p.PaxType.ToUpper().Contains("INF")));



                    if (pAdultsCount + pChildrenCount + pInfantsCount > 0)

                    {

                        tour.Adults = pAdultsCount;

                        tour.Children = pChildrenCount;

                        tour.Infants = pInfantsCount;

                        tour.Pax = pAdultsCount + pChildrenCount + pInfantsCount;

                    }

                    else if (pAdults + pChildren + pInfants > 0)

                    {

                        tour.Adults = pAdults;

                        tour.Children = pChildren;

                        tour.Infants = pInfants;

                        tour.Pax = pAdults + pChildren + pInfants;

                    }



                    if (tour.Pax > 0 && tour.BaseFee > 0)

                    {

                        tour.TotalFee = (tour.Adults * tour.BaseFee) + (tour.Children * tour.BaseFee * 0.5m);

                    }

                    await _context.SaveChangesAsync();

                }



                // Hotels Sheet in Rooming File -> Create TourServices

                var wsHotels = wbRooming.Worksheets.FirstOrDefault(w => w.Name.Equals("Hotels", StringComparison.OrdinalIgnoreCase));

                if (wsHotels != null && wsHotels.RangeUsed() != null && wsHotels.RowsUsed().Count() >= 2)

                {

                    // Clear existing Hotel services (ServiceCategoryId == 1) for this tour

                    var oldHotels = await _context.TourServices.Where(ts => ts.TourId == tour.Id && ts.ServiceCategoryId == 1).ToListAsync();

                    if (oldHotels.Any()) _context.TourServices.RemoveRange(oldHotels);

                    (int DoubleRooms, int SingleRooms, int TripleRooms, int TwinRooms, int DblEbRooms)? derivedRoomingCounts = null;

                    for (int r = 2; r <= wsHotels.LastRowUsed()!.RowNumber(); r++)

                    {

                        var hRow = wsHotels.Row(r);

                        string hName = hRow.Cell(1).GetString().Trim();

                        if (string.IsNullOrEmpty(hName)) continue;



                        DateTime sDate = ParseExcelDate(hRow.Cell(4)) ?? tour.ArrivalDate;

                        DateTime eDate = ParseExcelDate(hRow.Cell(5)) ?? tour.EndDate;

                        int nights = (int)(eDate - sDate).TotalDays;

                        if (nights <= 0) nights = 1;



                        int d = hRow.Cell(6).TryGetValue(out int dv) ? dv : 0;

                        int s = hRow.Cell(7).TryGetValue(out int sv) ? sv : 0;

                        int t = hRow.Cell(8).TryGetValue(out int tv) ? tv : 0;

                        int tw = hRow.Cell(9).TryGetValue(out int twv) ? twv : 0;
                        int eb = hRow.Cell(10).TryGetValue(out int ebv) ? ebv : 0;

                        // [#76] If explicit Hotels sheet row has name + dates but room count cols F-J are all blank/0, derive distinct room counts cleanly from Rooming sheet passengers
                        if (fix76 && d == 0 && s == 0 && t == 0 && tw == 0 && eb == 0)
                        {
                            if (!derivedRoomingCounts.HasValue)
                            {
                                var tourPassengersForHotel = await _context.Passengers
                                    .AsNoTracking()
                                    .Where(p => p.TourId == tour.Id)
                                    .ToListAsync();
                                derivedRoomingCounts = DeriveRoomCountsFromPassengers(tourPassengersForHotel);
                            }

                            d = derivedRoomingCounts.Value.DoubleRooms;
                            s = derivedRoomingCounts.Value.SingleRooms;
                            t = derivedRoomingCounts.Value.TripleRooms;
                            tw = derivedRoomingCounts.Value.TwinRooms;
                            eb = derivedRoomingCounts.Value.DblEbRooms;
                        }



                        var dbHotel = await _context.Hotels.FirstOrDefaultAsync(h => h.Name.ToLower() == hName.ToLower());

                        if (dbHotel == null)

                        {

                            dbHotel = new Hotel

                            {

                                Name = hName,

                                Location = fix76 ? (!string.IsNullOrEmpty(tour.Destination) ? tour.Destination : InferDestinationFromTourCode(tour.TourCode)) : "Budapest-Vienna-Prague",

                                StarRating = 4,

                                SingleRate = 60,

                                DoubleRate = 45,

                                TwinRate = 45,

                                TripleRate = 40

                            };

                            _context.Hotels.Add(dbHotel);

                            await _context.SaveChangesAsync();

                        }



                        void AddHotelRoom(int count, string rType, decimal roomRate, decimal paxRate)

                        {

                            if (count > 0)

                            {

                                int paxPerRoom = rType == "Single" ? 1 : ((rType == "Triple" || rType == "DBL+EB") ? 3 : 2);

                                decimal effectivePaxRate = paxRate > 0 ? paxRate : (roomRate > 0 ? roomRate / paxPerRoom : (rType == "Single" ? dbHotel.SingleRate : (rType == "DBL+EB" ? (dbHotel.DblEbRate > 0 ? dbHotel.DblEbRate : dbHotel.TripleRate) : (rType == "Triple" ? dbHotel.TripleRate : dbHotel.DoubleRate))));

                                if (effectivePaxRate <= 0) effectivePaxRate = 45m;

                                

                                int totalNights = nights > 0 ? nights : 1;

                                int totalRoomNights = totalNights * count;

                                decimal totalCost = totalRoomNights * paxPerRoom * effectivePaxRate;



                                var ts = new TourService

                                {

                                    TourId = tour.Id,

                                    ServiceCategoryId = 1, // Hotel

                                    Description = $"{hName} ({rType} Room)",

                                    StartDate = sDate,

                                    EndDate = eDate,

                                    ServiceDate = sDate,

                                    ServiceEndDate = eDate,

                                    TotalNights = totalNights,

                                    RoomCount = count,

                                    RoomType = rType,

                                    Quantity = totalNights,

                                    UnitPrice = effectivePaxRate,

                                    PricingBasis = "Pax",

                                    TotalAmount = totalCost,

                                    HotelId = dbHotel.Id,

                                    IsRevenue = false

                                };

                                _context.TourServices.Add(ts);
                                hotelsImportedCount++;

                            }

                        }



                        AddHotelRoom(d, "Double", dbHotel.DoubleRoomRate, dbHotel.DoublePaxRate);

                        AddHotelRoom(s, "Single", dbHotel.SingleRoomRate, dbHotel.SinglePaxRate);

                        AddHotelRoom(t, "Triple", dbHotel.TripleRoomRate, dbHotel.TriplePaxRate);

                        AddHotelRoom(tw, "Twin", dbHotel.TwinRoomRate, dbHotel.TwinPaxRate);

                        AddHotelRoom(eb, "DBL+EB", dbHotel.DblEbRoomRate, dbHotel.DblEbPaxRate);

                    }

                    await _context.SaveChangesAsync();

                }

                else if (fix76 || autoGenerateHotels == false)

                {

                    // [#76] Hardcoded 3-hotel auto-generation (Hotel Canada/Allegro/Olympik) is disabled when no Hotels sheet is present
                    hotelsAutoGenerated = 0;
                    hotelNotice = "No Hotels sheet in rooming file; add contracted hotels under Services.";

                }

                else

                {

                    // Legacy fallback: If no Hotels sheet in rooming file, auto-generate hotel services from passenger room assignments

                    var existingHotelServices = await _context.TourServices

                        .Where(ts => ts.TourId == tour.Id && ts.ServiceCategoryId == 1)

                        .ToListAsync();



                    if (!existingHotelServices.Any() && autoGenerateHotels != false)

                    {

                        var tourPassengers = await _context.Passengers

                            .Where(p => p.TourId == tour.Id)

                            .ToListAsync();



                        if (tourPassengers.Any())

                        {

                            int dblPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("DOUBLE"));

                            int twnPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("TWIN"));

                            int sglPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("SINGLE"));

                            int trnPPax = tourPassengers.Count(p => p.RoomType != null && (p.RoomType.ToUpper().Contains("TRIPLE") || p.RoomType.ToUpper().Contains("TRP") || p.RoomType.ToUpper().Contains("DBL+CHLD") || p.RoomType.ToUpper().Contains("DBL+EB")));



                            int doubleRooms = (int)Math.Ceiling(dblPax / 2.0);

                            int twinRooms = (int)Math.Ceiling(twnPax / 2.0);

                            int singleRooms = sglPax;

                            int tripleRooms = (int)Math.Ceiling(trnPPax / 3.0);



                            if (doubleRooms + singleRooms + tripleRooms + twinRooms > 0)

                            {

                                int totalTourNights = Math.Max(1, (int)(tour.EndDate.Date - tour.ArrivalDate.Date).TotalDays);

                                int city3Nights = Math.Max(1, totalTourNights - 4);



                                var itinerary = new List<(string HotelName, int Nights)>

                                {

                                    ("Hotel Canada", 2),

                                    ("Hotel Allegro", 2),

                                    ("Hotel Olympik", city3Nights)

                                };



                                DateTime curDate = tour.ArrivalDate.Date;

                                foreach (var (hName, stayNights) in itinerary)

                                {

                                    var dbHotel = await _context.Hotels.FirstOrDefaultAsync(h => h.Name.ToLower() == hName.ToLower());

                                    if (dbHotel == null)

                                    {

                                        dbHotel = new Hotel

                                        {

                                            Name = hName,

                                            Location = "Budapest-Vienna-Prague",

                                            StarRating = 4,

                                            SingleRate = 60,

                                            DoubleRate = 45,

                                            TwinRate = 45,

                                            TripleRate = 40

                                        };

                                        _context.Hotels.Add(dbHotel);

                                        await _context.SaveChangesAsync();

                                    }



                                    DateTime sDate = curDate;

                                    DateTime eDate = curDate.AddDays(stayNights);

                                    curDate = eDate;



                                    void AddRoom(int count, string rType, decimal roomRate, decimal paxRate)

                                    {

                                        if (count > 0)

                                        {

                                            int paxPerRoom = rType == "Single" ? 1 : (rType == "Triple" ? 3 : 2);

                                            decimal effectivePaxRate = paxRate > 0 ? paxRate : (roomRate > 0 ? roomRate / paxPerRoom : (rType == "Single" ? dbHotel.SingleRate : (rType == "Triple" ? dbHotel.TripleRate : dbHotel.DoubleRate)));

                                            if (effectivePaxRate <= 0) effectivePaxRate = 45m;



                                            decimal totalCost = count * paxPerRoom * stayNights * effectivePaxRate;



                                            var ts = new TourService

                                            {

                                                TourId = tour.Id,

                                                ServiceCategoryId = 1, // Hotel

                                                Description = $"{hName} ({rType} Room)",

                                                StartDate = sDate,

                                                EndDate = eDate,

                                                ServiceDate = sDate,

                                                ServiceEndDate = eDate,

                                                TotalNights = stayNights,

                                                RoomCount = count,

                                                RoomType = rType,

                                                Quantity = stayNights,

                                                UnitPrice = effectivePaxRate,

                                                PricingBasis = "Pax",

                                                TotalAmount = totalCost,

                                                HotelId = dbHotel.Id,

                                                IsRevenue = false

                                            };

                                            _context.TourServices.Add(ts);
                                            hotelsAutoGenerated++;

                                        }

                                    }



                                    AddRoom(doubleRooms, "Double", dbHotel.DoubleRoomRate, dbHotel.DoublePaxRate);

                                    AddRoom(singleRooms, "Single", dbHotel.SingleRoomRate, dbHotel.SinglePaxRate);

                                    AddRoom(tripleRooms, "Triple", dbHotel.TripleRoomRate, dbHotel.TriplePaxRate);

                                    AddRoom(twinRooms, "Twin", dbHotel.TwinRoomRate, dbHotel.TwinPaxRate);

                                }

                                await _context.SaveChangesAsync();

                            }

                        }

                    }

                }



                // Execute smart rooming ONLY if room numbers were not already assigned from manifest!
                bool hasAssignedRooms = await _context.Passengers.AnyAsync(p => p.TourId == tour.Id && p.RoomNumber.HasValue && p.RoomNumber > 0);
                if (!hasAssignedRooms)
                {
                    try

                    {

                        await _tourProjectLookupService.ExecuteSmartRoomingForTourAsync(tour.Id, false);

                    }

                    catch (Exception ex)

                    {

                        Console.WriteLine($"[TourImport] Warning executing smart rooming module: {ex.Message}");

                    }
                }

            }



            // 5. Process Sales / Excursion / Base Services (if provided or present in workbook)
            // Uses canonical 2-step ExcursionSalesSyncService (Step 1: TourExcursionSales w/ 50% Child enforcement -> Horizontal/Vertical check -> Step 2: TourServices AR+AP sync)
            static bool IsSalesWorksheetName(string name)
            {
                var n = (name ?? string.Empty).Trim();
                return n.Equals("Excusion", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("ExcusionSales", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("ExcursionSales", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("Excursion", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("Excursions", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("Sales", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("OptionalTours", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("BaseServices", StringComparison.OrdinalIgnoreCase) ||
                       n.Equals("BaseService", StringComparison.OrdinalIgnoreCase);
            }

            var salesStreamFile = salesFile ?? (primaryWb.Worksheets.Any(w => IsSalesWorksheetName(w.Name)) ? primaryFile : null);
            var reconciliationWarnings = new List<string>();
            var importAnomalies = new List<object>();
            int childDiscountAdjustmentsCount = 0;
            decimal matrixHorizontalTotal = 0m;
            decimal matrixVerticalTotal = 0m;
            bool isMatrixConsistent = true;
            bool isThreeWayMatchVerified = true;

            if (salesStreamFile != null)
            {
                using var wbSales = OpenWorkbookOrCsv(salesStreamFile, "Sales");

                var otherCat = await _context.ServiceCategories.FirstOrDefaultAsync(c => !c.IsBase && !c.IsOperational && c.IsRevenue);
                if (otherCat == null)
                {
                    otherCat = new ServiceCategory { Name = "Other Revenue", IsBase = false, IsOperational = false, IsRevenue = true, IsCost = false };
                    _context.ServiceCategories.Add(otherCat);
                    await _context.SaveChangesAsync();
                }

                // Excursions sheet
                var wsExc = wbSales.Worksheets.FirstOrDefault(w =>
                {
                    var n = (w.Name ?? string.Empty).Trim();
                    return n.Equals("ExcusionSales", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("ExcursionSales", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("Excusion", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("Excursion", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("Excursions", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("Sales", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("OptionalTours", StringComparison.OrdinalIgnoreCase);
                });

                var wsBase = wbSales.Worksheets.FirstOrDefault(w =>
                {
                    var n = (w.Name ?? string.Empty).Trim();
                    return n.Equals("BaseServices", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("BaseService", StringComparison.OrdinalIgnoreCase) ||
                           n.Equals("Base", StringComparison.OrdinalIgnoreCase);
                });

                var salesStrategy = _context.Database.CreateExecutionStrategy();
                await salesStrategy.ExecuteAsync(async () =>
                {
                    using var tx = await _context.Database.BeginTransactionAsync();
                    try
                    {
                        if (_context.Database.IsSqlServer())
                        {
                            var dapperGuard = HttpContext?.RequestServices.GetService<MyDmc.Api.Data.Tenancy.ITenantDapperGuard>();
                            if (dapperGuard != null)
                            {
                                await dapperGuard.QueryAsync(
                                    "SELECT [Id] FROM [Tours] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = @Id AND [TenantId] = @TenantId",
                                    new { Id = tour.Id });
                            }
                        }

                        if (wsExc != null && wsExc.RangeUsed() != null)
                        {
                            var dateRow = wsExc.Row(1);
                            var priceRow = wsExc.Row(2);
                            var codeRow = wsExc.Row(3);
                            var nameRow = wsExc.Row(4);

                            int excLastCol = wsExc.LastColumnUsed()?.ColumnNumber() ?? 20;

                            // Detect data start row (case-insensitive)
                            int dataStartRow = 5;
                            string row4Label = wsExc.Cell(4, 1).GetString().Trim();
                            string row5Label = wsExc.Cell(5, 1).GetString().Trim();
                            if (row5Label.Equals("Passenger Name", StringComparison.OrdinalIgnoreCase) ||
                                row5Label.Contains("Passenger", StringComparison.OrdinalIgnoreCase) ||
                                row5Label.Contains("Yolcu", StringComparison.OrdinalIgnoreCase))
                            {
                                dataStartRow = 6;
                            }
                            else if (row4Label.Equals("Passenger Name", StringComparison.OrdinalIgnoreCase) ||
                                     row4Label.Equals("Excursion Name", StringComparison.OrdinalIgnoreCase))
                            {
                                dataStartRow = 5;
                            }

                            // Dynamically detect Child, Total, and PaymentMethod column indices from header rows
                            int? childColIdx = null;
                            int? totalColIdx = null;
                            int? paymentColIdx = null;
                            for (int c = 2; c <= excLastCol; c++)
                            {
                                string h4 = nameRow.Cell(c).GetString().Trim();
                                string h3 = codeRow.Cell(c).GetString().Trim();
                                if (!childColIdx.HasValue && (h4.Equals("Child", StringComparison.OrdinalIgnoreCase) || h3.Equals("Child", StringComparison.OrdinalIgnoreCase) || h4.Equals("CHD", StringComparison.OrdinalIgnoreCase)))
                                    childColIdx = c;
                                if (!totalColIdx.HasValue && (h4.Equals("Total", StringComparison.OrdinalIgnoreCase) || h3.Equals("Total", StringComparison.OrdinalIgnoreCase) || h4.Equals("Toplam", StringComparison.OrdinalIgnoreCase)))
                                    totalColIdx = c;
                                if (!paymentColIdx.HasValue && (
                                    h4.StartsWith("Payment", StringComparison.OrdinalIgnoreCase) || h3.StartsWith("Payment", StringComparison.OrdinalIgnoreCase) ||
                                    h4.StartsWith("Ödeme", StringComparison.OrdinalIgnoreCase) || h3.StartsWith("Ödeme", StringComparison.OrdinalIgnoreCase) ||
                                    h4.StartsWith("Odeme", StringComparison.OrdinalIgnoreCase) || h3.StartsWith("Odeme", StringComparison.OrdinalIgnoreCase)))
                                    paymentColIdx = c;
                            }

                            // Extract passenger rows (stop cleanly at summary/footer rows including "Count")
                            var paxRows = new List<(int RowNumber, string PaxName, bool ExcelIsChild, decimal? ExcelRowTotal)>();
                            int lastRow = wsExc.LastRowUsed()!.RowNumber();
                            int? summaryCountRow = null;
                            int? summaryAmountRow = null;

                            for (int r = dataStartRow; r <= lastRow; r++)
                            {
                                string pName = wsExc.Cell(r, 1).GetString().Trim();
                                if (string.IsNullOrWhiteSpace(pName))
                                {
                                    // Detect unlabeled Excel summary rows (e.g. Row 47 counts & Row 48 amounts) after passenger block
                                    if (paxRows.Any())
                                    {
                                        bool hasAnyNumber = false;
                                        for (int c = 2; c <= excLastCol; c++)
                                        {
                                            if (wsExc.Cell(r, c).TryGetValue(out decimal testNum) && testNum > 0) { hasAnyNumber = true; break; }
                                        }
                                        if (hasAnyNumber)
                                        {
                                            if (!summaryCountRow.HasValue) summaryCountRow = r;
                                            else if (!summaryAmountRow.HasValue) summaryAmountRow = r;
                                        }
                                    }
                                    continue;
                                }

                                if (pName.StartsWith("Total", StringComparison.OrdinalIgnoreCase) ||
                                    pName.StartsWith("Sum", StringComparison.OrdinalIgnoreCase) ||
                                    pName.StartsWith("Count", StringComparison.OrdinalIgnoreCase) ||
                                    pName.StartsWith("Grand Total", StringComparison.OrdinalIgnoreCase) ||
                                    pName.StartsWith("Toplam", StringComparison.OrdinalIgnoreCase) ||
                                    pName.StartsWith("Base Service", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (pName.StartsWith("Count", StringComparison.OrdinalIgnoreCase)) summaryCountRow = r;
                                    else if (pName.StartsWith("Total", StringComparison.OrdinalIgnoreCase)) summaryAmountRow = r;
                                    break;
                                }

                                bool isChild = false;
                                if (childColIdx.HasValue)
                                {
                                    string cVal = wsExc.Cell(r, childColIdx.Value).GetString().Trim();
                                    isChild = ResolveBooleanFlag(cVal) || string.Equals(ResolveFieldValue("Passenger", "PaxType", cVal, ""), "Children", StringComparison.OrdinalIgnoreCase);
                                }
                                else if (pName.Contains("(CHD)", StringComparison.OrdinalIgnoreCase))
                                {
                                    isChild = true;
                                }

                                decimal? excelRowTotal = null;
                                if (totalColIdx.HasValue && wsExc.Cell(r, totalColIdx.Value).TryGetValue(out decimal rowTotVal))
                                {
                                    excelRowTotal = Math.Round(rowTotVal, 2);
                                }

                                paxRows.Add((r, pName, isChild, excelRowTotal));
                            }

                            // Match existing tour passengers using Turkish/whitespace/(CHD)-normalized keys (0 duplicate passengers!)
                            var existingPaxList = await _context.Passengers.Where(p => p.TourId == tour.Id).ToListAsync();
                            var paxByNorm = new Dictionary<string, Passenger>(StringComparer.OrdinalIgnoreCase);
                            var paxByCompact = new Dictionary<string, Passenger>(StringComparer.OrdinalIgnoreCase);

                            foreach (var p in existingPaxList)
                            {
                                string fullName = string.IsNullOrWhiteSpace(p.Name) ? $"{p.FirstName} {p.LastName}".Trim() : p.Name;
                                string norm = ExcursionSalesSyncService.NormalizeMatchKey(fullName);
                                string compact = ExcursionSalesSyncService.NormalizeCompactKey(fullName);
                                if (!string.IsNullOrEmpty(norm)) paxByNorm.TryAdd(norm, p);
                                if (!string.IsNullOrEmpty(compact)) paxByCompact.TryAdd(compact, p);
                            }

                            var rowToPassenger = new Dictionary<int, Passenger>();
                            foreach (var (rNum, pName, excelIsChild, _) in paxRows)
                            {
                                string norm = ExcursionSalesSyncService.NormalizeMatchKey(pName);
                                string compact = ExcursionSalesSyncService.NormalizeCompactKey(pName);

                                if (!paxByNorm.TryGetValue(norm, out var pObj) && !paxByCompact.TryGetValue(compact, out pObj))
                                {
                                    string cleanDisplay = System.Text.RegularExpressions.Regex.Replace(pName.Replace('\t', ' ').Replace('\u00A0', ' '), @"\s*\((?:CHD|CHILD|INF|INFANT)\)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
                                    cleanDisplay = System.Text.RegularExpressions.Regex.Replace(cleanDisplay, @"\s+", " ");
                                    var nameParts = cleanDisplay.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                                    pObj = new Passenger
                                    {
                                        TourId = tour.Id,
                                        FirstName = nameParts.Length > 0 ? nameParts[0] : cleanDisplay,
                                        LastName = nameParts.Length > 1 ? nameParts[1] : "",
                                        PaxType = excelIsChild ? "Children" : "Adult"
                                    };
                                    _context.Passengers.Add(pObj);
                                    await _context.SaveChangesAsync();
                                    if (!string.IsNullOrEmpty(norm)) paxByNorm.TryAdd(norm, pObj);
                                    if (!string.IsNullOrEmpty(compact)) paxByCompact.TryAdd(compact, pObj);
                                    reconciliationWarnings.Add($"Row {rNum}: Passenger '{cleanDisplay}' was not found in Rooming list and was added to Tour #{tour.Id}.");
                                }

                                rowToPassenger[rNum] = pObj;
                            }

                            if (paxRows.Any() && existingPaxList.Count == 0)
                            {
                                tour.Pax = paxRows.Count;
                                tour.Adults = paxRows.Count(p => !p.ExcelIsChild);
                                tour.Children = paxRows.Count(p => p.ExcelIsChild);
                            }

                            // Preload catalogs once (no N+1 queries)
                            var allExcursions = await _context.Excursions.ToListAsync();
                            var allPackages = await _context.ExcursionPackages
                                .Include(p => p.PackageItems)
                                    .ThenInclude(pi => pi.Excursion)
                                .ToListAsync();

                            var stagedSales = new List<TourExcursionSale>();
                            var seenSaleKeys = new HashSet<string>();
                            var excursionDates = new Dictionary<int, DateTime?>();
                            var packageDates = new Dictionary<int, DateTime?>();
                            var rowComputedTotals = new Dictionary<int, decimal>();
                            var now = DateTime.UtcNow;

                            // Process each excursion column
                            for (int c = 2; c <= excLastCol; c++)
                            {
                                if (c == childColIdx || c == totalColIdx || c == paymentColIdx) continue;

                                string excCode = codeRow.Cell(c).GetString().Trim();
                                string excName = nameRow.Cell(c).GetString().Trim();
                                string excHeader = !string.IsNullOrEmpty(excName) ? excName : excCode;

                                if (string.IsNullOrEmpty(excHeader) ||
                                    excHeader == "?" ||
                                    excHeader.StartsWith("SUM", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Total", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Toplam", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Grand Total", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Child", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Payment", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("Notes", StringComparison.OrdinalIgnoreCase) ||
                                    excHeader.StartsWith("City Tax", StringComparison.OrdinalIgnoreCase) ||
                                    excCode.StartsWith("City Tax", StringComparison.OrdinalIgnoreCase)) continue;

                                priceRow.Cell(c).TryGetValue(out decimal sheetPrice);

                                string dateStr = dateRow.Cell(c).GetString().Trim();
                                DateTime? eDate = null;
                                if (dateStr.Length >= 10 && DateTime.TryParseExact(dateStr.Substring(0, 10), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                                {
                                    eDate = parsed;
                                }
                                else if (DateTime.TryParse(dateStr, out DateTime dtParsed))
                                {
                                    eDate = dtParsed;
                                }
                                if (!eDate.HasValue) eDate = tour.ArrivalDate;

                                // Parse bought passengers from rows
                                var boughtEntries = new List<(int RowNumber, Passenger Pax, bool ExcelIsChild, ExcursionSalesSyncService.ParsedBuyCell Cell)>();
                                foreach (var (rNum, pName, excelIsChild, _) in paxRows)
                                {
                                    string rawVal = wsExc.Cell(rNum, c).GetString().Trim();
                                    var parsedCell = ExcursionSalesSyncService.ParseBuyCell(rawVal);
                                    if (!parsedCell.IsBought && !string.IsNullOrEmpty(rawVal) && ResolveBooleanFlag(rawVal))
                                    {
                                        parsedCell = new ExcursionSalesSyncService.ParsedBuyCell(true, null, false, rawVal);
                                    }
                                    if (!parsedCell.IsBought) continue;

                                    if (rowToPassenger.TryGetValue(rNum, out var pObj))
                                    {
                                        boughtEntries.Add((rNum, pObj, excelIsChild, parsedCell));
                                    }
                                }

                                // Cross-check vertical summary row in Excel (catches e.g. Konak P10:P45 formula bugs!)
                                if (summaryCountRow.HasValue && wsExc.Cell(summaryCountRow.Value, c).TryGetValue(out int excelReportedQty))
                                {
                                    if (excelReportedQty != boughtEntries.Count)
                                    {
                                        reconciliationWarnings.Add(
                                            $"Column '{excHeader}': Excel summary row reported {excelReportedQty} pax, but actual passenger rows have {boughtEntries.Count} pax (Δ {boughtEntries.Count - excelReportedQty:+#;-#;0} pax). Using actual passenger rows.");
                                        importAnomalies.Add(new
                                        {
                                            type = "EXCEL_VERTICAL_SUMMARY_MISMATCH",
                                            column = wsExc.Column(c).ColumnLetter(),
                                            excursion = excHeader,
                                            excelReportedQty,
                                            actualPassengerQty = boughtEntries.Count
                                        });
                                    }
                                }

                                if (boughtEntries.Count == 0) continue;

                                string normCode = ExcursionSalesSyncService.NormalizeMatchKey(excCode);
                                string normName = ExcursionSalesSyncService.NormalizeMatchKey(excName);

                                // 1. Dual-Lookup: ExcursionPackage exact normalized match
                                var dbPkg = allPackages.FirstOrDefault(p =>
                                    (!string.IsNullOrEmpty(normCode) && ExcursionSalesSyncService.NormalizeMatchKey(p.Code) == normCode) ||
                                    (!string.IsNullOrEmpty(normName) && ExcursionSalesSyncService.NormalizeMatchKey(p.Name) == normName) ||
                                    (!string.IsNullOrEmpty(normCode) && ExcursionSalesSyncService.NormalizeMatchKey(p.Name) == normCode) ||
                                    (!string.IsNullOrEmpty(normName) && ExcursionSalesSyncService.NormalizeMatchKey(p.Code) == normName));

                                Excursion? dbEx = null;
                                if (dbPkg == null)
                                {
                                    // 2. Standalone Excursion exact normalized match (avoids buggy .Contains() City Tour collisions!)
                                    dbEx = allExcursions.FirstOrDefault(e =>
                                        (!string.IsNullOrEmpty(normCode) && ExcursionSalesSyncService.NormalizeMatchKey(e.TourCode) == normCode) ||
                                        (!string.IsNullOrEmpty(normName) && ExcursionSalesSyncService.NormalizeMatchKey(e.Name) == normName) ||
                                        (!string.IsNullOrEmpty(normCode) && ExcursionSalesSyncService.NormalizeMatchKey(e.Name) == normCode) ||
                                        (!string.IsNullOrEmpty(normName) && ExcursionSalesSyncService.NormalizeMatchKey(e.TourCode) == normName));

                                    if (dbEx == null)
                                    {
                                        string chosenName = !string.IsNullOrEmpty(excName) ? excName : excCode;
                                        dbEx = new Excursion
                                        {
                                            Name = chosenName,
                                            Type = "Optional Tour",
                                            Price = 0,
                                            SalePrice = sheetPrice,
                                            TourCode = !string.IsNullOrEmpty(excCode) ? excCode : chosenName.Replace(" ", "")
                                        };
                                        _context.Excursions.Add(dbEx);
                                        await _context.SaveChangesAsync();
                                        allExcursions.Add(dbEx);
                                    }
                                }

                                decimal adultBasePrice = sheetPrice > 0m
                                    ? sheetPrice
                                    : (dbPkg != null ? dbPkg.SalePrice : (dbEx!.SalePrice > 0m ? dbEx.SalePrice : dbEx.Price));

                                if (dbPkg != null) packageDates[dbPkg.Id] = eDate;
                                else if (dbEx != null) excursionDates[dbEx.Id] = eDate;

                                foreach (var (rNum, pObj, excelIsChild, cell) in boughtEntries)
                                {
                                    string saleKey = dbPkg != null ? $"{pObj.Id}:PKG:{dbPkg.Id}" : $"{pObj.Id}:EXC:{dbEx!.Id}";
                                    if (!seenSaleKeys.Add(saleKey)) continue;

                                    string paxType = ExcursionSalesSyncService.ResolvePaxTypeAtArrival(pObj, tour.ArrivalDate, excelIsChild);

                                    // Boss Rule #2: Children are ALWAYS 50% off during Excel import, even if Excel shows adult price!
                                    // (Explicit custom cells like "TRUE, 70" are flagged in anomalies and still apply 50% for Children unless overridden)
                                    decimal baseForCell = cell.CustomUnitPrice.HasValue ? cell.CustomUnitPrice.Value : adultBasePrice;
                                    var (effectivePrice, adjustedToChildHalf, isCustom) = ExcursionSalesSyncService.ResolveEffectiveUnitPrice(
                                        baseForCell,
                                        paxType,
                                        cell.CustomUnitPrice,
                                        isExplicitCustomOverride: false);

                                    if (adjustedToChildHalf)
                                    {
                                        childDiscountAdjustmentsCount++;
                                    }

                                    if (cell.IsAnomaly)
                                    {
                                        importAnomalies.Add(new
                                        {
                                            type = "CUSTOM_CELL_VALUE",
                                            row = rNum,
                                            passenger = pObj.Name,
                                            excursion = excHeader,
                                            rawValue = cell.RawValue,
                                            appliedPrice = effectivePrice,
                                            paxType
                                        });
                                        reconciliationWarnings.Add(
                                            $"Row {rNum} ({pObj.Name}, {excHeader}): Non-standard cell '{cell.RawValue}' parsed -> applied €{effectivePrice:F2} ({paxType}).");
                                    }

                                    string resolvedPaymentMethod = "Cash EUR";
                                    if (paymentColIdx.HasValue)
                                    {
                                        string rawPay = wsExc.Cell(rNum, paymentColIdx.Value).GetString().Trim();
                                        resolvedPaymentMethod = ResolveFieldValue("Sales", "PaymentMethod", rawPay, "Cash EUR");
                                    }

                                    stagedSales.Add(new TourExcursionSale
                                    {
                                        TourId = tour.Id,
                                        PassengerId = pObj.Id,
                                        ExcursionPackageId = dbPkg?.Id,
                                        ExcursionId = dbPkg == null ? dbEx?.Id : null,
                                        UnitPrice = effectivePrice,
                                        IsCustomPrice = isCustom,
                                        PaymentMethod = resolvedPaymentMethod,
                                        IsSettled = true,
                                        CreatedAt = now,
                                        SettledAt = now,
                                        SettledBy = "Excel Import"
                                    });

                                    rowComputedTotals[rNum] = (rowComputedTotals.TryGetValue(rNum, out var cur) ? cur : 0m) + effectivePrice;
                                }
                            }

                            // Cross-check horizontal passenger totals against Excel Total column
                            foreach (var (rNum, pName, _, excelRowTotal) in paxRows)
                            {
                                decimal calcRow = rowComputedTotals.TryGetValue(rNum, out var v) ? Math.Round(v, 2) : 0m;
                                if (excelRowTotal.HasValue && Math.Abs(excelRowTotal.Value - calcRow) >= 0.01m)
                                {
                                    importAnomalies.Add(new
                                    {
                                        type = "EXCEL_HORIZONTAL_ROW_DIFF",
                                        row = rNum,
                                        passenger = pName.Trim(),
                                        excelRowTotal = excelRowTotal.Value,
                                        computedRowTotal = calcRow,
                                        delta = Math.Round(calcRow - excelRowTotal.Value, 2)
                                    });
                                }
                            }

                            if (childDiscountAdjustmentsCount > 0)
                            {
                                reconciliationWarnings.Add(
                                    $"Child 50% Pricing Policy enforced: {childDiscountAdjustmentsCount} child excursion ticket(s) automatically adjusted to 50% off adult price.");
                            }

                            // Horizontal & Vertical Accuracy Control
                            var matrixCheck = ExcursionSalesSyncService.VerifyHorizontalAndVerticalTotals(stagedSales);
                            matrixHorizontalTotal = matrixCheck.HorizontalSum;
                            matrixVerticalTotal = matrixCheck.VerticalSum;
                            isMatrixConsistent = matrixCheck.IsMatrixConsistent;

                            if (!matrixCheck.IsMatrixConsistent)
                            {
                                throw new InvalidOperationException(
                                    $"Horizontal (€{matrixCheck.HorizontalSum:F2}) != Vertical (€{matrixCheck.VerticalSum:F2}) matrix verification failed.");
                            }

                            // STEP 1: Commit Passenger Sales Ledger (TourExcursionSales)
                            var oldSales = await _context.TourExcursionSales.Where(s => s.TourId == tour.Id).ToListAsync();
                            if (oldSales.Any()) _context.TourExcursionSales.RemoveRange(oldSales);
                            if (stagedSales.Any()) _context.TourExcursionSales.AddRange(stagedSales);

                            // Keep customized catalog scope visible for newly imported sales columns
                            if (stagedSales.Any() && (tour.SelectedExcursionIdsJson != null || tour.SelectedPackageIdsJson != null))
                            {
                                var importedExcIds = stagedSales
                                    .Where(s => s.ExcursionId.HasValue && s.ExcursionId.Value > 0)
                                    .Select(s => s.ExcursionId!.Value);
                                var importedPkgIds = stagedSales
                                    .Where(s => s.ExcursionPackageId.HasValue && s.ExcursionPackageId.Value > 0)
                                    .Select(s => s.ExcursionPackageId!.Value);

                                var existingCustomExc = TourExcursionSalesController.ParsePersistedIdList(tour.SelectedExcursionIdsJson);
                                if (existingCustomExc != null)
                                {
                                    foreach (var eid in importedExcIds) existingCustomExc.Add(eid);
                                    tour.SelectedExcursionIdsJson = TourExcursionSalesController.SerializeIdList(existingCustomExc);
                                }

                                var existingCustomPkg = TourExcursionSalesController.ParsePersistedIdList(tour.SelectedPackageIdsJson);
                                if (existingCustomPkg != null)
                                {
                                    foreach (var pid in importedPkgIds) existingCustomPkg.Add(pid);
                                    tour.SelectedPackageIdsJson = TourExcursionSalesController.SerializeIdList(existingCustomPkg);
                                }
                            }

                            // STEP 2 (Chained Backend Sync): Update TourServices (AR Revenue + AP Supplier Cost) & assert 3-way match
                            var excursionsDict = allExcursions.ToDictionary(e => e.Id, e => e);
                            var packagesDict = allPackages.ToDictionary(p => p.Id, p => p);
                            var syncRes = await ExcursionSalesSyncService.SyncSalesToTourServicesAsync(
                                _context,
                                tour,
                                stagedSales,
                                excursionsDict,
                                packagesDict,
                                excursionDates,
                                packageDates,
                                replaceMatchedLegacyServices: stagedSales.Any());

                            isThreeWayMatchVerified = syncRes.IsThreeWayMatchVerified;
                        }

                        // Base Services (replace only Base/Other revenue services when wsBase is present)
                        if (wsBase != null && wsBase.RangeUsed() != null)
                        {
                            var oldBaseServices = await _context.TourServices
                                .Where(ts => ts.TourId == tour.Id && (ts.ServiceCategoryId == 8 || ts.ServiceCategoryId == otherCat.Id))
                                .ToListAsync();
                            if (oldBaseServices.Any()) _context.TourServices.RemoveRange(oldBaseServices);

                            for (int r = 2; r <= wsBase.LastRowUsed()!.RowNumber(); r++)
                            {
                                var row = wsBase.Row(r);
                                string name = row.Cell(1).GetString().Trim();
                                if (string.IsNullOrEmpty(name)) continue;

                                string revVal = row.Cell(2).GetString().Trim();
                                string expVal = row.Cell(3).GetString().Trim();
                                string othVal = row.Cell(4).GetString().Trim();
                                string paxVal = row.Cell(5).GetString().Trim();

                                bool isExpense = ResolveBooleanFlag(expVal);
                                bool isOther = ResolveBooleanFlag(othVal);
                                bool isPerPax = ResolveBooleanFlag(paxVal);

                                row.Cell(6).TryGetValue(out decimal unitPrice);
                                row.Cell(7).TryGetValue(out int adultCount);
                                row.Cell(8).TryGetValue(out int childCount);
                                row.Cell(9).TryGetValue(out int infantCount);
                                row.Cell(10).TryGetValue(out decimal total);

                                int totalPaxCount = (adultCount + childCount + infantCount) > 0 ? (adultCount + childCount + infantCount) : tour.Pax;
                                if (total <= 0)
                                {
                                    // Enforce 50% child discount and €0 infant on per-pax base services too
                                    total = isPerPax
                                        ? Math.Round((adultCount + (childCount * 0.5m)) * unitPrice, 2)
                                        : unitPrice;
                                    if (total <= 0 && isPerPax && totalPaxCount > 0)
                                        total = unitPrice * totalPaxCount;
                                }

                                var baseCat = await _context.ServiceCategories.FirstOrDefaultAsync(c => c.Id == 8);
                                int catId = isOther ? otherCat.Id : (baseCat?.Id ?? 8);
                                bool finalIsRevenue = !isExpense;
                                bool hasPaxBreakdown = adultCount > 0 || childCount > 0 || infantCount > 0;

                                decimal baseServiceQty = fix75
                                    ? (isPerPax
                                        ? ((adultCount > 0 || childCount > 0) ? (adultCount + (0.5m * childCount)) : (totalPaxCount > 0 ? totalPaxCount : 1))
                                        : 1)
                                    : (isPerPax ? totalPaxCount : 1);

                                var importedBaseService = new TourService
                                {
                                    TourId = tour.Id,
                                    ServiceCategoryId = catId,
                                    Description = name,
                                    UnitPrice = unitPrice,
                                    Quantity = baseServiceQty,
                                    AdultCount = fix75 && hasPaxBreakdown ? adultCount : null,
                                    ChildCount = fix75 && hasPaxBreakdown ? childCount : null,
                                    InfantCount = fix75 && hasPaxBreakdown ? infantCount : null,
                                    TotalAmount = total,
                                    IsRevenue = finalIsRevenue,
                                    SourceType = ExcursionSalesSyncService.SourceProjectExcelImport
                                };
                                _context.TourServices.Add(importedBaseService);

                                if (fix72)
                                {
                                    if (finalIsRevenue
                                        && catId == TourBaseFeeSyncHelper.InvoicedFeeCategoryId
                                        && TourBaseFeeSyncHelper.HasPrimaryBaseFeeName(name)
                                        && !TourBaseFeeSyncHelper.IsCityTaxOrSecondaryFee(importedBaseService))
                                    {
                                        tour.BaseFee = unitPrice;
                                        tour.TotalFee = total;
                                    }
                                }
                                else if (name.Contains("Agency Fee", StringComparison.OrdinalIgnoreCase) || name.Contains("Agengy Fee", StringComparison.OrdinalIgnoreCase))
                                {
                                    tour.BaseFee = unitPrice;
                                    tour.TotalFee = total;
                                }
                            }
                        }

                        await _context.SaveChangesAsync();
                        await tx.CommitAsync();
                    }
                    catch
                    {
                        await tx.RollbackAsync();
                        throw;
                    }
                });
            }

            await _context.SaveChangesAsync();

            var allTourServices = await _context.TourServices.Where(s => s.TourId == tour.Id).ToListAsync();
            decimal totalRev = allTourServices.Where(s => s.IsRevenue == true).Sum(s => s.TotalAmount);
            decimal totalCost = allTourServices.Where(s => s.IsRevenue == false).Sum(s => s.TotalAmount);
            int excServicesCount = allTourServices.Count(s => s.ServiceCategoryId == 6 && s.IsRevenue == true);
            decimal excServicesRevenue = allTourServices.Where(s => s.ServiceCategoryId == 6 && s.IsRevenue == true).Sum(s => s.TotalAmount);
            int baseServicesCount = allTourServices.Count(s => (s.ServiceCategoryId == 8 || (s.Description ?? "").Contains("Fee") || (s.Description ?? "").Contains("Tax")) && s.IsRevenue == true);
            int salesCount = await _context.TourExcursionSales.CountAsync(s => s.TourId == tour.Id);

            if (_mediator != null)
            {
                var corrId = Request?.Headers["X-Correlation-Id"].FirstOrDefault();
                await _mediator.Publish(new PassengerManifestChangedEvent(tour.Id, "ExcelImport", tour.Pax, corrId));
            }

            return Ok(new
            {
                Message = "Import Successful",
                TourId = tour.Id,
                TourCode = tour.TourCode,
                Pax = tour.Pax,
                PassengersCount = tour.Pax,
                ExcursionCount = excServicesCount,
                ExcursionSalesCount = salesCount,
                ExcursionServicesRevenue = excServicesRevenue,
                HorizontalTotal = matrixHorizontalTotal,
                VerticalTotal = matrixVerticalTotal,
                IsMatrixConsistent = isMatrixConsistent,
                IsThreeWayMatchVerified = isThreeWayMatchVerified,
                ChildDiscountAdjustmentsCount = childDiscountAdjustmentsCount,
                ReconciliationWarnings = reconciliationWarnings,
                Anomalies = importAnomalies,
                BaseServicesCount = baseServicesCount,
                TotalRevenue = totalRev,
                TotalCost = totalCost,
                NetProfit = totalRev - totalCost,
                HotelsImportedCount = hotelsImportedCount,
                HotelsAutoGenerated = hotelsAutoGenerated,
                HotelNotice = hotelNotice
            });
        }



        private bool ValidateRoomingSheetPax(IXLWorksheet wsRooming, out string? errorMessage)

        {

            errorMessage = null;

            if (wsRooming == null || wsRooming.Row(1).IsEmpty() || wsRooming.Row(2).IsEmpty())

            {

                return true;

            }



            string jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "Config", "ExcelMapping.json");

            Dictionary<string, Dictionary<string, System.Text.Json.JsonElement>>? mappings = null;

            if (System.IO.File.Exists(jsonPath))

            {

                try

                {

                    var mappingJson = System.IO.File.ReadAllText(jsonPath);

                    mappings = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, System.Text.Json.JsonElement>>>(mappingJson);

                }

                catch { }

            }



            var roomingHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var headerRow = wsRooming.Row(1);

            int lastCol = headerRow.LastCellUsed()?.Address.ColumnNumber ?? 20;

            for (int c = 1; c <= lastCol; c++)

            {

                string hName = headerRow.Cell(c).GetString().Trim();

                if (!string.IsNullOrEmpty(hName) && !roomingHeaders.ContainsKey(hName))

                {

                    roomingHeaders[hName] = c;

                    if (mappings != null && mappings.ContainsKey("Rooming"))

                    {

                        foreach (var kvp in mappings["Rooming"])

                        {

                            if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.Array)

                            {

                                foreach (var alias in kvp.Value.EnumerateArray())

                                {

                                    if (alias.GetString()?.Equals(hName, StringComparison.OrdinalIgnoreCase) == true)

                                    {

                                        if (!roomingHeaders.ContainsKey(kvp.Key)) roomingHeaders[kvp.Key] = c;

                                    }

                                }

                            }

                        }

                    }

                }

            }



            string NormalizeHeader(string h)

            {

                if (string.IsNullOrEmpty(h)) return string.Empty;

                var cleaned = h.ToLowerInvariant()
                    .Replace("ı", "i").Replace("ğ", "g").Replace("ü", "u")
                    .Replace("ş", "s").Replace("ö", "o").Replace("ç", "c");

                return new string(cleaned.Where(char.IsLetterOrDigit).ToArray());

            }



            int GetCol(params string[] headerNames)

            {

                // 1. Exact case-insensitive match
                foreach (var name in headerNames)

                {

                    if (roomingHeaders.TryGetValue(name, out int col)) return col;

                }



                // 2. Exact normalized match
                foreach (var name in headerNames)

                {

                    string normSearch = NormalizeHeader(name);

                    if (string.IsNullOrEmpty(normSearch)) continue;

                    foreach (var kvp in roomingHeaders)

                    {

                        string normKey = NormalizeHeader(kvp.Key);

                        if (normKey == normSearch) return kvp.Value;

                    }

                }



                // 3. Guarded prefix/substring match (Length >= 4, never mixing first name and surname)
                foreach (var name in headerNames)

                {

                    string normSearch = NormalizeHeader(name);

                    if (string.IsNullOrEmpty(normSearch) || normSearch.Length < 4) continue;

                    bool isSurnameSearch = normSearch.Contains("soyad") || normSearch.Contains("surname") || normSearch.Contains("lastname");
                    bool isFirstNameSearch = (normSearch.Contains("ad") || normSearch.Contains("name") || normSearch.Contains("firstname") || normSearch.Contains("isim")) && !isSurnameSearch;

                    foreach (var kvp in roomingHeaders)

                    {

                        string normKey = NormalizeHeader(kvp.Key);

                        if (string.IsNullOrEmpty(normKey) || normKey.Length < 4) continue;

                        bool isSurnameKey = normKey.Contains("soyad") || normKey.Contains("surname") || normKey.Contains("lastname");
                        bool isFirstNameKey = (normKey.Contains("ad") || normKey.Contains("name") || normKey.Contains("firstname") || normKey.Contains("isim")) && !isSurnameKey;

                        // Prevent cross-matching between first name and surname
                        if (isSurnameSearch && isFirstNameKey) continue;
                        if (isFirstNameSearch && isSurnameKey) continue;

                        if (normKey.StartsWith(normSearch) || normSearch.StartsWith(normKey) || normKey.Contains(normSearch) || normSearch.Contains(normKey)) return kvp.Value;

                    }

                }

                return -1;

            }



            string GetVal(IXLRow r, params string[] headerNames)

            {

                int c = GetCol(headerNames);

                if (c != -1)

                {

                    var cellVal = r.Cell(c).GetString().Trim();

                    if (!string.IsNullOrEmpty(cellVal)) return cellVal;

                }

                return string.Empty;

            }



            var rawHeaderList = new List<string>();
            for (int c = 1; c <= lastCol; c++)
            {
                rawHeaderList.Add(headerRow.Cell(c).GetString().Trim());
            }

            Dictionary<string, int> schemaMappings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (_schemaResolver != null)
            {
                try
                {
                    schemaMappings = _schemaResolver.ResolveColumnMappingsAsync(rawHeaderList, "Passenger").GetAwaiter().GetResult();
                }
                catch { }
            }

            int vFirstNameCol = schemaMappings.GetValueOrDefault("FirstName", -1);
            int vLastNameCol = schemaMappings.GetValueOrDefault("LastName", -1);
            int vPaxTypeCol = schemaMappings.GetValueOrDefault("PaxType", -1);
            int vDobCol = schemaMappings.GetValueOrDefault("DateOfBirth", -1);

            int lastRow = 5000;

            int emptyStreak = 0;



            for (int r = 2; r <= lastRow; r++)

            {

                var row = wsRooming.Row(r);

                string col1 = row.Cell(1).GetString().Trim();



                string firstName = vFirstNameCol > 0 ? row.Cell(vFirstNameCol).GetString().Trim() : GetVal(row, "FirstName", "First Name", "Yolcu Adı", "Ad", "Adı", "Adi", "Name", "İsim", "PassengerName");

                string lastName = vLastNameCol > 0 ? row.Cell(vLastNameCol).GetString().Trim() : GetVal(row, "LastName", "Last Name", "Yolcu Soyadı", "Soyad", "Soyadı", "Soyadi", "Surname", "Soyisim");



                if (string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName) && string.IsNullOrEmpty(col1))

                {

                    emptyStreak++;

                    if (emptyStreak >= 10) break;

                    continue;

                }

                emptyStreak = 0;

                if (IsRoomingPivotOrSummaryRow(col1, firstName, lastName))
                {
                    break;
                }



                if (string.IsNullOrEmpty(firstName))

                {

                    if (!string.IsNullOrEmpty(col1) && !col1.Contains("-")) firstName = col1;

                }



                if (string.IsNullOrEmpty(lastName) && firstName.Contains(" "))

                {

                    int lastSpace = firstName.LastIndexOf(' ');

                    lastName = firstName.Substring(lastSpace + 1);

                    firstName = firstName.Substring(0, lastSpace);

                }



                if (string.IsNullOrEmpty(firstName)) continue;



                bool isStaff = IsStaffName(firstName, lastName);

                if (isStaff) continue;

                string paxType = vPaxTypeCol > 0 ? row.Cell(vPaxTypeCol).GetString().Trim() : GetVal(row, "PaxType", "Pax Type", "Yolcu Tipi");

                int dobCol = vDobCol > 0 ? vDobCol : GetCol("DateOfBirth", "DoB", "Doğum Tar", "Doğum Tarihi", "DOB", "Birth Date", "BirthDay", "DogunGunu");

                DateTime? dob = dobCol != -1 ? ParseExcelDate(row.Cell(dobCol)) : null;



                if (!dob.HasValue && string.IsNullOrWhiteSpace(paxType))

                {

                    errorMessage = PassengerAgeHelper.BothBlankErrorMessage;

                    return false;

                }

            }



            return true;

        }



        private async Task<IActionResult> HandleDynamicMultiTourImport(XLWorkbook wb)
        {
            int projectsCount = 0;
            int toursCount = 0;
            int passengersCount = 0;
            int servicesCount = 0;

            var defaultClient = await _context.Clients.FirstOrDefaultAsync();
            if (defaultClient == null)
            {
                defaultClient = new Client { Name = "Default Client" };
                _context.Clients.Add(defaultClient);
                await _context.SaveChangesAsync();
            }

            var defaultStatus = await _context.TourStatuses.FirstOrDefaultAsync(s => s.Name == "Draft") 
                                ?? await _context.TourStatuses.FirstOrDefaultAsync();
            int defaultStatusId = defaultStatus?.Id ?? 1;

            var projectsByCode = new Dictionary<string, Project>(StringComparer.OrdinalIgnoreCase);
            var toursByCode = new Dictionary<string, Tour>(StringComparer.OrdinalIgnoreCase);

            // 1. PROCESS PROJECTS SHEET
            var wsProj = wb.Worksheets.FirstOrDefault(w => 
                w.Name.Equals("Projects", StringComparison.OrdinalIgnoreCase) || 
                w.Name.Equals("Project", StringComparison.OrdinalIgnoreCase));

            if (wsProj != null && wsProj.RangeUsed() != null && wsProj.RowsUsed().Count() >= 2)
            {
                int lastRow = wsProj.LastRowUsed()!.RowNumber();
                for (int r = 2; r <= lastRow; r++)
                {
                    var row = wsProj.Row(r);
                    string pCode = row.Cell(1).GetString().Trim();
                    if (string.IsNullOrEmpty(pCode)) continue;

                    string clientName = row.Cell(2).GetString().Trim();
                    string desc = row.Cell(3).GetString().Trim();
                    DateTime? startDate = ParseExcelDate(row.Cell(4));
                    DateTime? endDate = ParseExcelDate(row.Cell(5));
                    string currencyRaw = row.Cell(6).GetString().Trim();
                    string currency = ResolveFieldValue("Project", "Currency", currencyRaw, "EUR");
                    string projStatusRaw = row.Cell(7).GetString().Trim();
                    int projStatusId = 3; // Active
                    if (!string.IsNullOrEmpty(projStatusRaw))
                    {
                        string canonProjStatus = ResolveFieldValue("Project", "ProjectStatus", projStatusRaw, projStatusRaw);
                        var pStatusObj = await _context.ProjectStatuses.FirstOrDefaultAsync(ps => ps.Name.ToLower() == canonProjStatus.ToLower());
                        if (pStatusObj != null) projStatusId = pStatusObj.Id;
                    }

                    Client? client = null;
                    if (!string.IsNullOrEmpty(clientName))
                    {
                        client = await _context.Clients.FirstOrDefaultAsync(c => c.Name.ToLower() == clientName.ToLower());
                        if (client == null)
                        {
                            client = new Client { Name = clientName };
                            _context.Clients.Add(client);
                            await _context.SaveChangesAsync();
                        }
                    }
                    int clientId = client?.Id ?? defaultClient.Id;

                    var proj = await _context.Projects.FirstOrDefaultAsync(p => p.ProjectCode.ToLower() == pCode.ToLower());
                    if (proj == null)
                    {
                        proj = new Project
                        {
                            ProjectCode = pCode,
                            ClientId = clientId,
                            Description = !string.IsNullOrEmpty(desc) ? desc : pCode,
                            StartDate = startDate ?? DateTime.Now,
                            EndDate = endDate ?? DateTime.Now.AddMonths(1),
                            BaseCurrency = currency,
                            ProjectStatusId = projStatusId
                        };
                        _context.Projects.Add(proj);
                        projectsCount++;
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(desc)) proj.Description = desc;
                        if (startDate.HasValue) proj.StartDate = startDate.Value;
                        if (endDate.HasValue) proj.EndDate = endDate.Value;
                        if (client != null) proj.ClientId = clientId;
                        if (!string.IsNullOrEmpty(currency)) proj.BaseCurrency = currency;
                    }
                    await _context.SaveChangesAsync();
                    projectsByCode[pCode] = proj;
                }
            }

            if (projectsByCode.Count == 0)
            {
                var existingProj = await _context.Projects.FirstOrDefaultAsync();
                if (existingProj == null)
                {
                    existingProj = new Project { ProjectCode = "PRJ-DEFAULT", Description = "Default Project", ClientId = defaultClient.Id, ProjectStatusId = 3 };
                    _context.Projects.Add(existingProj);
                    await _context.SaveChangesAsync();
                }
                projectsByCode[existingProj.ProjectCode] = existingProj;
            }

            var primaryProject = projectsByCode.Values.First();

            // 2. PROCESS TOURS SHEET
            var wsTours = wb.Worksheets.FirstOrDefault(w => 
                w.Name.Equals("Tours", StringComparison.OrdinalIgnoreCase) || 
                w.Name.Equals("Tour", StringComparison.OrdinalIgnoreCase) ||
                w.Name.Equals("TourData", StringComparison.OrdinalIgnoreCase));

            if (wsTours != null && !wsTours.Row(1).IsEmpty() && !wsTours.Row(2).IsEmpty())
            {
                var tHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int tLastCol = wsTours.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 12;
                for (int c = 1; c <= tLastCol; c++)
                {
                    string hn = wsTours.Row(1).Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(hn)) tHeaders[hn] = c;
                }

                int GetTourCol(int fallbackCol, params string[] aliases)
                {
                    foreach (var a in aliases)
                    {
                        var normAlias = a.Replace(" ", "").Replace("_", "").Replace(":", "").Replace("(", "").Replace(")", "");
                        foreach (var kv in tHeaders)
                        {
                            var normKey = kv.Key.Replace(" ", "").Replace("_", "").Replace(":", "").Replace("(", "").Replace(")", "");
                            if (normKey.Equals(normAlias, StringComparison.OrdinalIgnoreCase))
                                return kv.Value;
                        }
                    }
                    return fallbackCol;
                }

                int colTourCode = GetTourCol(1, "Tour Code", "TourCode", "Tur Kodu");
                int colProjCode = GetTourCol(2, "Project Code", "Project", "ProjectCode", "Proje");
                int colDest = GetTourCol(3, "Destination", "Destinasyon", "Route");
                int colArrDate = GetTourCol(4, "Arrival Date", "ArrivalDate", "Start Date", "StartDate");
                int colEndDate = GetTourCol(5, "End Date", "EndDate", "Departure Date", "DepartureDate");
                int colAdults = GetTourCol(6, "Adults", "Adult", "Yetiskin");
                int colChildren = GetTourCol(7, "Children", "Child", "Cocuk");
                int colInfants = GetTourCol(8, "Infants", "Infant", "Bebek");
                int colPax = GetTourCol(9, "Pax", "Total Pax", "TotalPax", "Kisi");
                int colStatus = GetTourCol(10, "Status (Default: Draft)", "Status", "Tour Status", "Durum");

                int lastRow = wsTours.LastRowUsed()!.RowNumber();
                for (int r = 2; r <= lastRow; r++)
                {
                    var row = wsTours.Row(r);
                    string tCode = row.Cell(colTourCode).GetString().Trim();
                    if (string.IsNullOrEmpty(tCode)) continue;

                    string pCode = row.Cell(colProjCode).GetString().Trim();
                    string dest = row.Cell(colDest).GetString().Trim();
                    DateTime? arrDate = ParseExcelDate(row.Cell(colArrDate));
                    DateTime? endDate = ParseExcelDate(row.Cell(colEndDate));
                    int adults = ParseExcelInt(row.Cell(colAdults));
                    int children = ParseExcelInt(row.Cell(colChildren));
                    int infants = ParseExcelInt(row.Cell(colInfants));
                    int pax = ParseExcelInt(row.Cell(colPax));
                    var (normAdults, normChildren, normInfants, normPax) = NormalizeTourPaxBreakdown(adults, children, infants, pax);
                    string statusStr = row.Cell(colStatus).GetString().Trim();

                    Project? tourProj = null;
                    if (!string.IsNullOrEmpty(pCode) && projectsByCode.TryGetValue(pCode, out var matchedP))
                    {
                        tourProj = matchedP;
                    }
                    else if (!string.IsNullOrEmpty(pCode))
                    {
                        tourProj = await _context.Projects.FirstOrDefaultAsync(p => p.ProjectCode.ToLower() == pCode.ToLower());
                        if (tourProj == null)
                        {
                            tourProj = new Project
                            {
                                ProjectCode = pCode,
                                ClientId = primaryProject.ClientId,
                                Description = !string.IsNullOrEmpty(dest) ? dest : pCode,
                                StartDate = arrDate ?? DateTime.Now,
                                EndDate = endDate ?? DateTime.Now.AddMonths(3),
                                BaseCurrency = "EUR",
                                ProjectStatusId = 3 // Active
                            };
                            _context.Projects.Add(tourProj);
                            await _context.SaveChangesAsync();
                            projectsCount++;
                        }
                        projectsByCode[pCode] = tourProj;
                    }
                    if (tourProj == null) tourProj = primaryProject;

                    int statusId = defaultStatusId;
                    if (!string.IsNullOrEmpty(statusStr))
                    {
                        string canonTourStatus = ResolveFieldValue("Tour", "TourStatus", statusStr, statusStr);
                        var sObj = await _context.TourStatuses.FirstOrDefaultAsync(s => s.Name.ToLower() == canonTourStatus.ToLower());
                        if (sObj != null) statusId = sObj.Id;
                    }

                    var tour = await _context.Tours.FirstOrDefaultAsync(t => t.TourCode.ToLower() == tCode.ToLower());
                    if (tour == null)
                    {
                        tour = new Tour
                        {
                            TourCode = tCode,
                            ProjectId = tourProj.Id,
                            Destination = !string.IsNullOrEmpty(dest) ? dest : "Imported Tour",
                            ArrivalDate = arrDate ?? DateTime.Now,
                            EndDate = endDate ?? DateTime.Now.AddDays(7),
                            Adults = normAdults,
                            Children = normChildren,
                            Infants = normInfants,
                            Pax = normPax,
                            TourStatusId = statusId
                        };
                        _context.Tours.Add(tour);
                        toursCount++;
                    }
                    else
                    {
                        tour.ProjectId = tourProj.Id;
                        if (!string.IsNullOrEmpty(dest)) tour.Destination = dest;
                        if (arrDate.HasValue) tour.ArrivalDate = arrDate.Value;
                        if (endDate.HasValue) tour.EndDate = endDate.Value;
                        if (normPax > 0)
                        {
                            tour.Adults = normAdults;
                            tour.Children = normChildren;
                            tour.Infants = normInfants;
                            tour.Pax = normPax;
                        }
                    }
                    await _context.SaveChangesAsync();
                    toursByCode[tCode] = tour;
                }
            }

            if (toursByCode.Count == 0)
            {
                return BadRequest("No valid tours found in the uploaded workbook.");
            }

            var primaryTour = toursByCode.Values.First();

            // 3. PROCESS HOTELS SHEET (with Tour Code)
            var wsHotels = wb.Worksheets.FirstOrDefault(w => w.Name.Equals("Hotels", StringComparison.OrdinalIgnoreCase));
            if (wsHotels != null && wsHotels.RangeUsed() != null && wsHotels.RowsUsed().Count() >= 2)
            {
                var hHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int lastCol = wsHotels.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 20;
                for (int c = 1; c <= lastCol; c++)
                {
                    string hn = wsHotels.Row(1).Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(hn)) hHeaders[hn] = c;
                }

                int GetHCol(params string[] aliases)
                {
                    foreach (var a in aliases)
                    {
                        foreach (var kv in hHeaders)
                        {
                            if (kv.Key.Replace(" ", "").Replace("€", "").Equals(a.Replace(" ", "").Replace("€", ""), StringComparison.OrdinalIgnoreCase))
                                return kv.Value;
                        }
                    }
                    return -1;
                }

                int tCodeCol = GetHCol("TourCode", "Tour Code", "Tur Kodu");
                int hNameCol = GetHCol("HotelName", "Hotel Name", "Hotel", "Otel");
                int locCol = GetHCol("Location", "City", "Şehir", "Konum");
                int starCol = GetHCol("StarRating", "Star Rating", "Stars", "Yıldız");
                int basisCol = GetHCol("PricingBasis", "Pricing Basis", "Basis");
                int sRoomCol = GetHCol("SingleRoomRate", "Single Room Rate", "Single Room Rate (€)");
                int sPaxCol = GetHCol("SinglePaxRate", "Single Pax Rate", "Single Pax Rate (€)");
                int dRoomCol = GetHCol("DoubleRoomRate", "Double Room Rate", "Double Room Rate (€)");
                int dPaxCol = GetHCol("DoublePaxRate", "Double Pax Rate", "Double Pax Rate (€)");
                int tRoomCol = GetHCol("TwinRoomRate", "Twin Room Rate", "Twin Room Rate (€)");
                int tPaxCol = GetHCol("TwinPaxRate", "Twin Pax Rate", "Twin Pax Rate (€)");
                int trRoomCol = GetHCol("TripleRoomRate", "Triple Room Rate", "Triple Room Rate (€)");
                int trPaxCol = GetHCol("TriplePaxRate", "Triple Pax Rate", "Triple Pax Rate (€)");
                int inDateCol = GetHCol("Check-in Date", "Check-in", "CheckIn", "Giriş");
                int outDateCol = GetHCol("Check-out Date", "Check-out", "CheckOut", "Çıkış");
                int roomCountCol = GetHCol("Room Count", "RoomCount", "Rooms", "Oda Sayısı");
                int contactCol = GetHCol("Contact Name", "Contact", "Yetkili");
                int emailCol = GetHCol("Email", "E-posta");
                int phoneCol = GetHCol("Phone", "Telefon");

                for (int r = 2; r <= wsHotels.LastRowUsed()!.RowNumber(); r++)
                {
                    var row = wsHotels.Row(r);
                    string hName = hNameCol != -1 ? row.Cell(hNameCol).GetString().Trim() : "";
                    if (string.IsNullOrEmpty(hName)) continue;

                    string loc = locCol != -1 ? row.Cell(locCol).GetString().Trim() : "Budapest";
                    int star = 4;
                    if (starCol != -1) int.TryParse(row.Cell(starCol).GetString().Trim(), out star);
                    string basisRaw = basisCol != -1 ? row.Cell(basisCol).GetString().Trim() : "Pax";
                    string basis = ResolveFieldValue("Hotel", "PricingBasis", basisRaw, "Pax");

                    decimal GetRate(int colIdx)
                    {
                        if (colIdx == -1) return 0m;
                        row.Cell(colIdx).TryGetValue(out decimal val);
                        return val;
                    }

                    decimal sRoom = GetRate(sRoomCol);
                    decimal sPax = GetRate(sPaxCol);
                    decimal dRoom = GetRate(dRoomCol);
                    decimal dPax = GetRate(dPaxCol);
                    decimal tRoom = GetRate(tRoomCol);
                    decimal tPax = GetRate(tPaxCol);
                    decimal trRoom = GetRate(trRoomCol);
                    decimal trPax = GetRate(trPaxCol);

                    string contact = contactCol != -1 ? row.Cell(contactCol).GetString().Trim() : "";
                    string email = emailCol != -1 ? row.Cell(emailCol).GetString().Trim() : "";
                    string phone = phoneCol != -1 ? row.Cell(phoneCol).GetString().Trim() : "";

                    var hotel = await _context.Hotels.FirstOrDefaultAsync(h => h.Name.ToLower() == hName.ToLower() && h.Location.ToLower() == loc.ToLower());
                    if (hotel == null)
                    {
                        hotel = new Hotel
                        {
                            Name = hName,
                            Location = loc,
                            StarRating = star > 0 ? star : 4,
                            PricingBasis = basis.Equals("Room", StringComparison.OrdinalIgnoreCase) ? "Room" : "Pax",
                            SingleRoomRate = sRoom,
                            SinglePaxRate = sPax,
                            DoubleRoomRate = dRoom,
                            DoublePaxRate = dPax,
                            TwinRoomRate = tRoom,
                            TwinPaxRate = tPax,
                            TripleRoomRate = trRoom,
                            TriplePaxRate = trPax,
                            ContactName = contact,
                            Email = email,
                            Phone = phone
                        };
                        _context.Hotels.Add(hotel);
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        hotel.StarRating = star > 0 ? star : hotel.StarRating;
                        hotel.PricingBasis = basis.Equals("Room", StringComparison.OrdinalIgnoreCase) ? "Room" : "Pax";
                        if (sRoom > 0) hotel.SingleRoomRate = sRoom;
                        if (sPax > 0) hotel.SinglePaxRate = sPax;
                        if (dRoom > 0) hotel.DoubleRoomRate = dRoom;
                        if (dPax > 0) hotel.DoublePaxRate = dPax;
                        if (tRoom > 0) hotel.TwinRoomRate = tRoom;
                        if (tPax > 0) hotel.TwinPaxRate = tPax;
                        if (trRoom > 0) hotel.TripleRoomRate = trRoom;
                        if (trPax > 0) hotel.TriplePaxRate = trPax;
                        await _context.SaveChangesAsync();
                    }

                    string tCode = tCodeCol != -1 ? row.Cell(tCodeCol).GetString().Trim() : "";
                    Tour? targetTour = null;
                    if (!string.IsNullOrEmpty(tCode) && toursByCode.TryGetValue(tCode, out var matchedT)) targetTour = matchedT;
                    else if (!string.IsNullOrEmpty(tCode)) targetTour = await _context.Tours.FirstOrDefaultAsync(t => t.TourCode.ToLower() == tCode.ToLower());

                    if (targetTour != null)
                    {
                        DateTime? inDate = inDateCol != -1 ? ParseExcelDate(row.Cell(inDateCol)) : targetTour.ArrivalDate;
                        DateTime? outDate = outDateCol != -1 ? ParseExcelDate(row.Cell(outDateCol)) : targetTour.EndDate;
                        int roomCount = 15;
                        if (roomCountCol != -1) int.TryParse(row.Cell(roomCountCol).GetString().Trim(), out roomCount);
                        if (roomCount <= 0) roomCount = Math.Max(1, targetTour.Pax / 2);

                        int nights = (inDate.HasValue && outDate.HasValue && outDate > inDate) ? (int)(outDate.Value - inDate.Value).TotalDays : 2;
                        decimal unitRate = hotel.PricingBasis == "Room" ? (hotel.DoubleRoomRate > 0 ? hotel.DoubleRoomRate : 70m) : (hotel.DoublePaxRate > 0 ? hotel.DoublePaxRate : 35m);
                        decimal total = hotel.PricingBasis == "Room" ? (unitRate * roomCount * nights) : (unitRate * targetTour.Pax * nights);

                        var hotelSvc = await _context.TourServices.FirstOrDefaultAsync(s => s.TourId == targetTour.Id && s.HotelId == hotel.Id);
                        if (hotelSvc == null)
                        {
                            hotelSvc = new TourService
                            {
                                TourId = targetTour.Id,
                                ServiceCategoryId = 1, // Hotel
                                HotelId = hotel.Id,
                                Description = $"{hotel.Name} - {hotel.Location}",
                                StartDate = inDate,
                                EndDate = outDate,
                                ServiceDate = inDate,
                                ServiceEndDate = outDate,
                                RoomCount = roomCount,
                                Quantity = nights,
                                UnitPrice = unitRate,
                                TotalAmount = total,
                                IsRevenue = false
                            };
                            _context.TourServices.Add(hotelSvc);
                            servicesCount++;
                        }
                        else
                        {
                            hotelSvc.StartDate = inDate;
                            hotelSvc.EndDate = outDate;
                            hotelSvc.ServiceDate = inDate;
                            hotelSvc.ServiceEndDate = outDate;
                            hotelSvc.RoomCount = roomCount;
                            hotelSvc.Quantity = nights;
                            hotelSvc.UnitPrice = unitRate;
                            hotelSvc.TotalAmount = total;
                        }
                        await _context.SaveChangesAsync();
                    }
                }
            }

            // 4. PROCESS GUIDES SHEET (with Tour Code)
            var wsGuides = wb.Worksheets.FirstOrDefault(w => w.Name.Equals("Guides", StringComparison.OrdinalIgnoreCase));
            if (wsGuides != null && wsGuides.RangeUsed() != null && wsGuides.RowsUsed().Count() >= 2)
            {
                var gHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int lastCol = wsGuides.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 10;
                for (int c = 1; c <= lastCol; c++)
                {
                    string gn = wsGuides.Row(1).Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(gn)) gHeaders[gn] = c;
                }

                int GetGCol(params string[] aliases)
                {
                    foreach (var a in aliases)
                    {
                        foreach (var kv in gHeaders)
                        {
                            if (kv.Key.Replace(" ", "").Replace("€", "").Equals(a.Replace(" ", "").Replace("€", ""), StringComparison.OrdinalIgnoreCase))
                                return kv.Value;
                        }
                    }
                    return -1;
                }

                int tCodeCol = GetGCol("TourCode", "Tour Code", "Tur Kodu");
                int gNameCol = GetGCol("GuideName", "Guide Name", "Guide", "Rehber");
                int langCol = GetGCol("Language", "Dil", "Languages");
                int rateCol = GetGCol("DailyRate", "Daily Rate", "Daily Rate (€)", "Günlük Ücret");
                int phoneCol = GetGCol("PhoneNumber", "Phone Number", "Phone", "Telefon");
                int daysCol = GetGCol("DaysAssigned", "Days Assigned", "Days", "Gün");

                for (int r = 2; r <= wsGuides.LastRowUsed()!.RowNumber(); r++)
                {
                    var row = wsGuides.Row(r);
                    string gName = gNameCol != -1 ? row.Cell(gNameCol).GetString().Trim() : "";
                    if (string.IsNullOrEmpty(gName)) continue;

                    string lang = langCol != -1 ? row.Cell(langCol).GetString().Trim() : "English, Turkish";
                    decimal dailyRate = 150m;
                    if (rateCol != -1) row.Cell(rateCol).TryGetValue(out dailyRate);
                    string phone = phoneCol != -1 ? row.Cell(phoneCol).GetString().Trim() : "";

                    var guide = await _context.Guides.FirstOrDefaultAsync(g => g.Name.ToLower() == gName.ToLower());
                    if (guide == null)
                    {
                        guide = new Guide { Name = gName, Language = lang, DailyRate = dailyRate, PhoneNumber = phone };
                        _context.Guides.Add(guide);
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        guide.Language = lang;
                        if (dailyRate > 0) guide.DailyRate = dailyRate;
                        if (!string.IsNullOrEmpty(phone)) guide.PhoneNumber = phone;
                        await _context.SaveChangesAsync();
                    }

                    string tCode = tCodeCol != -1 ? row.Cell(tCodeCol).GetString().Trim() : "";
                    Tour? targetTour = null;
                    if (!string.IsNullOrEmpty(tCode) && toursByCode.TryGetValue(tCode, out var matchedT)) targetTour = matchedT;
                    else if (!string.IsNullOrEmpty(tCode)) targetTour = await _context.Tours.FirstOrDefaultAsync(t => t.TourCode.ToLower() == tCode.ToLower());

                    if (targetTour != null)
                    {
                        int days = 7;
                        if (daysCol != -1) int.TryParse(row.Cell(daysCol).GetString().Trim(), out days);
                        if (days <= 0) days = (targetTour.EndDate > targetTour.ArrivalDate) ? (int)(targetTour.EndDate - targetTour.ArrivalDate).TotalDays : 7;

                        var guideSvc = await _context.TourServices.FirstOrDefaultAsync(s => s.TourId == targetTour.Id && s.GuideId == guide.Id);
                        if (guideSvc == null)
                        {
                            guideSvc = new TourService
                            {
                                TourId = targetTour.Id,
                                ServiceCategoryId = 4, // Guide
                                GuideId = guide.Id,
                                Description = $"Tour Guide: {guide.Name} ({guide.Language})",
                                Quantity = days,
                                UnitPrice = dailyRate,
                                TotalAmount = dailyRate * days,
                                StartDate = targetTour.ArrivalDate,
                                EndDate = targetTour.EndDate,
                                ServiceDate = targetTour.ArrivalDate,
                                ServiceEndDate = targetTour.EndDate,
                                IsRevenue = false
                            };
                            _context.TourServices.Add(guideSvc);
                            servicesCount++;
                        }
                        else
                        {
                            guideSvc.Quantity = days;
                            guideSvc.UnitPrice = dailyRate;
                            guideSvc.TotalAmount = dailyRate * days;
                        }
                        await _context.SaveChangesAsync();
                    }
                }
            }

            // 5. PROCESS EXCURSIONS SHEET (with Tour Code)
            var wsExc = wb.Worksheets.FirstOrDefault(w => w.Name.Equals("Excursions", StringComparison.OrdinalIgnoreCase) || w.Name.Equals("Excursion", StringComparison.OrdinalIgnoreCase));
            if (wsExc != null && wsExc.RangeUsed() != null && wsExc.RowsUsed().Count() >= 2)
            {
                var eHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int lastCol = wsExc.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 12;
                for (int c = 1; c <= lastCol; c++)
                {
                    string en = wsExc.Row(1).Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(en)) eHeaders[en] = c;
                }

                int GetECol(params string[] aliases)
                {
                    foreach (var a in aliases)
                    {
                        foreach (var kv in eHeaders)
                        {
                            if (kv.Key.Replace(" ", "").Replace("€", "").Equals(a.Replace(" ", "").Replace("€", ""), StringComparison.OrdinalIgnoreCase))
                                return kv.Value;
                        }
                    }
                    return -1;
                }

                int tCodeCol = GetECol("TourCode", "Tour Code", "Tur Kodu");
                int eNameCol = GetECol("ExcursionName", "Excursion Name", "Excursion", "Title");
                int cityCol = GetECol("City/Region", "City", "Destination", "Şehir");
                int vNameCol = GetECol("VendorName", "Vendor Name", "Vendor", "Supplier");
                int costCol = GetECol("AdultCost", "Adult Cost", "Adult Cost (€)", "Supplier Cost", "Cost");
                int saleCol = GetECol("AdultSalePrice", "Adult Sale Price", "Adult Sale Price (€)", "Sale Price", "Price");

                for (int r = 2; r <= wsExc.LastRowUsed()!.RowNumber(); r++)
                {
                    var row = wsExc.Row(r);
                    string eName = eNameCol != -1 ? row.Cell(eNameCol).GetString().Trim() : "";
                    if (string.IsNullOrEmpty(eName)) continue;

                    string city = cityCol != -1 ? row.Cell(cityCol).GetString().Trim() : "Prague";
                    string vName = vNameCol != -1 ? row.Cell(vNameCol).GetString().Trim() : "";
                    decimal cost = 20m;
                    if (costCol != -1) row.Cell(costCol).TryGetValue(out cost);
                    decimal sale = 35m;
                    if (saleCol != -1) row.Cell(saleCol).TryGetValue(out sale);

                    Vendor? vendor = null;
                    if (!string.IsNullOrEmpty(vName))
                    {
                        vendor = await _context.Vendors.FirstOrDefaultAsync(v => v.Name.ToLower() == vName.ToLower());
                        if (vendor == null)
                        {
                            vendor = new Vendor { Name = vName, ServiceType = "Excursion Venue" };
                            _context.Vendors.Add(vendor);
                            await _context.SaveChangesAsync();
                        }
                    }

                    var exc = await _context.Excursions.FirstOrDefaultAsync(e => e.Name.ToLower() == eName.ToLower());
                    if (exc == null)
                    {
                        exc = new Excursion
                        {
                            Name = eName,
                            Type = city,
                            Price = cost,
                            SalePrice = sale,
                            VendorId = vendor?.Id,
                            TourCode = eName.Length > 20 ? eName.Substring(0, 20).Replace(" ", "") : eName
                        };
                        _context.Excursions.Add(exc);
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        if (cost > 0) exc.Price = cost;
                        if (sale > 0) exc.SalePrice = sale;
                        if (vendor != null) exc.VendorId = vendor.Id;
                        await _context.SaveChangesAsync();
                    }

                    string tCode = tCodeCol != -1 ? row.Cell(tCodeCol).GetString().Trim() : "";
                    Tour? targetTour = null;
                    if (!string.IsNullOrEmpty(tCode) && toursByCode.TryGetValue(tCode, out var matchedT)) targetTour = matchedT;
                    else if (!string.IsNullOrEmpty(tCode)) targetTour = await _context.Tours.FirstOrDefaultAsync(t => t.TourCode.ToLower() == tCode.ToLower());

                    if (targetTour != null)
                    {
                        int qty = targetTour.Pax > 0 ? targetTour.Pax : 1;
                        // Commercial Revenue Line
                        var revSvc = await _context.TourServices.FirstOrDefaultAsync(s => s.TourId == targetTour.Id && s.ExcursionId == exc.Id && s.IsRevenue == true);
                        if (revSvc == null)
                        {
                            revSvc = new TourService
                            {
                                TourId = targetTour.Id,
                                ServiceCategoryId = 6, // Excursion
                                ExcursionId = exc.Id,
                                Description = exc.Name,
                                UnitPrice = sale,
                                Quantity = qty,
                                TotalAmount = sale * qty,
                                StartDate = targetTour.ArrivalDate,
                                EndDate = targetTour.ArrivalDate,
                                ServiceDate = targetTour.ArrivalDate,
                                IsRevenue = true,
                                SourceType = ExcursionSalesSyncService.SourceProjectExcelImport
                            };
                            _context.TourServices.Add(revSvc);
                            servicesCount++;
                        }

                        // Commercial Expense Line
                        var expSvc = await _context.TourServices.FirstOrDefaultAsync(s => s.TourId == targetTour.Id && s.ExcursionId == exc.Id && s.IsRevenue == false);
                        if (expSvc == null)
                        {
                            expSvc = new TourService
                            {
                                TourId = targetTour.Id,
                                ServiceCategoryId = 6, // Excursion
                                ExcursionId = exc.Id,
                                VendorId = vendor?.Id,
                                Description = $"{exc.Name} (Supplier Expense)",
                                UnitPrice = cost,
                                Quantity = qty,
                                TotalAmount = cost * qty,
                                StartDate = targetTour.ArrivalDate,
                                EndDate = targetTour.ArrivalDate,
                                ServiceDate = targetTour.ArrivalDate,
                                IsRevenue = false,
                                SourceType = ExcursionSalesSyncService.SourceProjectExcelImport
                            };
                            _context.TourServices.Add(expSvc);
                            servicesCount++;
                        }
                        await _context.SaveChangesAsync();
                    }
                }
            }

            // 6. PROCESS ROOMING SHEET (with Tour Code)
            var wsRooming = FindRoomingWorksheet(wb);

            if (wsRooming != null && !wsRooming.Row(1).IsEmpty() && !wsRooming.Row(2).IsEmpty())
            {
                var rHeaders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var rawHeaderList = new List<string>();
                int lastCol = wsRooming.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 20;
                for (int c = 1; c <= lastCol; c++)
                {
                    string rn = wsRooming.Row(1).Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(rn)) rHeaders[rn] = c;
                    rawHeaderList.Add(rn);
                }

                Dictionary<string, int> schemaMappings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (_schemaResolver != null)
                {
                    try
                    {
                        schemaMappings = _schemaResolver.ResolveColumnMappingsAsync(rawHeaderList, "Passenger").GetAwaiter().GetResult();
                    }
                    catch { }
                }

                int GetRCol(string fieldKey, params string[] aliases)
                {
                    if (schemaMappings.TryGetValue(fieldKey, out int resolvedCol) && resolvedCol > 0)
                        return resolvedCol;
                    foreach (var a in aliases)
                    {
                        foreach (var kv in rHeaders)
                        {
                            if (kv.Key.Replace(" ", "").Equals(a.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                                return kv.Value;
                        }
                    }
                    return -1;
                }

                int tCodeCol = GetRCol("TourCode", "TourCode", "Tour Code", "Tur Kodu");
                int bkgCol = GetRCol("BookingRef", "BookingRef", "Booking ref", "Booking Reference", "Rezervasyon No", "PNR", "Room", "Oda No");
                int fNameCol = GetRCol("FirstName", "FirstName", "First Name", "Yolcu Adı", "Ad", "Adı", "Adi", "Name", "İsim");
                int lNameCol = GetRCol("LastName", "LastName", "Last Name", "Yolcu Soyadı", "Soyad", "Soyadı", "Soyadi", "Surname", "Soyisim");
                int genCol = GetRCol("Gender", "Gender", "Cinsiyet", "Sex");
                int rTypeCol = GetRCol("RoomType", "RoomType", "RoomType2", "Room Type", "Oda Tipi", "Oda");
                int pTypeCol = GetRCol("PaxType", "PaxType", "Pax Type", "Yolcu Tipi", "Type");
                int passNoCol = GetRCol("PassportNumber", "PassportNo", "PasportNo", "Pasport No", "Pasaport No", "Pasaport N", "Passport", "Pasaport", "Pass No");
                int passTypeCol = GetRCol("PassportType", "PassportType", "Pasaport Type", "Pasaport Tipi");
                int dobCol = GetRCol("DateOfBirth", "DateOfBirth", "DoB", "Doğum Tarihi", "Doğum Tar", "DOB", "Birth Date", "DogunGunu", "BirthDay");
                int visaCol = GetRCol("VisaNo", "VisaNo", "Vizeno", "Vize No", "Visa", "Vize", "Visa Number");
                int phoneCol = GetRCol("Phone", "Phone", "Telefon", "Mobile");
                int addrCol = GetRCol("Address", "Address", "Adres", "İkametgah", "Adresi", "Yolcu Adresi");

                var affectedTourIds = new HashSet<int>();
                int maxR = 5000;
                int emptyStreak = 0;

                for (int r = 2; r <= maxR; r++)
                {
                    var row = wsRooming.Row(r);
                    string col1Val = row.Cell(1).GetString().Trim();
                    string fName = fNameCol != -1 ? row.Cell(fNameCol).GetString().Trim() : "";
                    string lName = lNameCol != -1 ? row.Cell(lNameCol).GetString().Trim() : "";
                    if (string.IsNullOrEmpty(fName) && string.IsNullOrEmpty(lName) && string.IsNullOrEmpty(col1Val))
                    {
                        emptyStreak++;
                        if (emptyStreak >= 10) break;
                        continue;
                    }
                    emptyStreak = 0;
                    if (IsRoomingPivotOrSummaryRow(col1Val, fName, lName)) break;
                    if (string.IsNullOrEmpty(fName) && string.IsNullOrEmpty(lName)) continue;

                    string tCode = tCodeCol != -1 ? row.Cell(tCodeCol).GetString().Trim() : "";
                    Tour? targetTour = null;
                    if (!string.IsNullOrEmpty(tCode) && toursByCode.TryGetValue(tCode, out var matchedT)) targetTour = matchedT;
                    else if (!string.IsNullOrEmpty(tCode)) targetTour = await _context.Tours.FirstOrDefaultAsync(t => t.TourCode.ToLower() == tCode.ToLower());
                    if (targetTour == null) targetTour = primaryTour;

                    string bkgRef = bkgCol != -1 ? row.Cell(bkgCol).GetString().Trim() : "";
                    string genderRaw = genCol != -1 ? row.Cell(genCol).GetString().Trim() : "";
                    string gender = ResolveFieldValue("Passenger", "Gender", genderRaw, genderRaw);
                    string roomTypeRaw = rTypeCol != -1 ? row.Cell(rTypeCol).GetString().Trim() : "Double";
                    string roomType = ResolveFieldValue("Passenger", "RoomType", roomTypeRaw, "");
                    if (string.IsNullOrEmpty(roomType))
                    {
                        string normRt = ClassifyRoomType(roomTypeRaw);
                        roomType = !string.IsNullOrEmpty(normRt) ? normRt : (string.IsNullOrEmpty(roomTypeRaw) ? "Double" : roomTypeRaw);
                    }
                    string paxTypeRaw = pTypeCol != -1 ? row.Cell(pTypeCol).GetString().Trim() : "Adult";
                    string passNo = passNoCol != -1 ? row.Cell(passNoCol).GetString().Trim() : "";
                    string passTypeRaw = passTypeCol != -1 ? row.Cell(passTypeCol).GetString().Trim() : "Regular";
                    string passType = ResolveFieldValue("Passenger", "PassportType", passTypeRaw, string.IsNullOrEmpty(passTypeRaw) ? "Regular" : passTypeRaw);
                    DateTime? dob = dobCol != -1 ? ParseExcelDate(row.Cell(dobCol)) : null;
                    string visa = visaCol != -1 ? row.Cell(visaCol).GetString().Trim() : "";
                    string phone = phoneCol != -1 ? row.Cell(phoneCol).GetString().Trim() : "";
                    string addr = addrCol != -1 ? row.Cell(addrCol).GetString().Trim() : "";

                    string mappedPaxType = ResolveFieldValue("Passenger", "PaxType", paxTypeRaw, paxTypeRaw);
                    DateTime refDate = targetTour.ArrivalDate != default ? targetTour.ArrivalDate : DateTime.Today;
                    string paxType = PassengerAgeHelper.HasPaxClassification(dob, mappedPaxType)
                        ? PassengerAgeHelper.DeterminePaxType(dob, mappedPaxType, refDate)
                        : "Adult";

                    var paxObj = await _context.Passengers.FirstOrDefaultAsync(p => 
                        p.TourId == targetTour.Id && 
                        ((!string.IsNullOrEmpty(passNo) && p.PassportNo == passNo) || (p.FirstName.ToLower() == fName.ToLower() && p.LastName.ToLower() == lName.ToLower())));

                    if (paxObj == null)
                    {
                        paxObj = new Passenger
                        {
                            TourId = targetTour.Id,
                            FirstName = fName,
                            LastName = lName,
                            Gender = gender,
                            RoomType = roomType,
                            PaxType = paxType,
                            PassportNo = passNo,
                            PassportType = passType,
                            DateOfBirth = dob,
                            VisaNo = visa,
                            Phone = phone,
                            Address = addr,
                            Pax = 1
                        };
                        _context.Passengers.Add(paxObj);
                        passengersCount++;
                    }
                    else
                    {
                        paxObj.Gender = gender;
                        paxObj.RoomType = roomType;
                        paxObj.PaxType = paxType;
                        if (!string.IsNullOrEmpty(passNo)) paxObj.PassportNo = passNo;
                        if (dob.HasValue) paxObj.DateOfBirth = dob.Value;
                        if (!string.IsNullOrEmpty(phone)) paxObj.Phone = phone;
                        if (!string.IsNullOrEmpty(addr)) paxObj.Address = addr;
                    }

                    if (!string.IsNullOrEmpty(bkgRef))
                    {
                        var booking = await _context.Bookings.FirstOrDefaultAsync(b => b.TourId == targetTour.Id && b.ServiceType == bkgRef);
                        if (booking == null)
                        {
                            booking = new Booking
                            {
                                TourId = targetTour.Id,
                                ClientId = targetTour.ProjectId > 0 ? (await _context.Projects.FindAsync(targetTour.ProjectId))?.ClientId ?? defaultClient.Id : defaultClient.Id,
                                BookingDate = DateTime.Now,
                                Status = "Confirmed",
                                ServiceType = bkgRef
                            };
                            _context.Bookings.Add(booking);
                        }
                    }

                    affectedTourIds.Add(targetTour.Id);
                }
                await _context.SaveChangesAsync();

                foreach (int tId in affectedTourIds)
                {
                    var t = await _context.Tours.Include(x => x.Passengers).FirstOrDefaultAsync(x => x.Id == tId);
                    if (t != null && t.Passengers.Any())
                    {
                        var nonStaff = t.Passengers.Where(p => !IsStaffName(p.FirstName, p.LastName)).ToList();
                        t.Adults = nonStaff.Count(p => p.PaxType != "Children" && p.PaxType != "Child" && p.PaxType != "Infant");
                        t.Children = nonStaff.Count(p => p.PaxType == "Children" || p.PaxType == "Child");
                        t.Infants = nonStaff.Count(p => p.PaxType == "Infant");
                        t.Pax = nonStaff.Count;
                    }
                }
                await _context.SaveChangesAsync();
            }

            if (_mediator != null)
            {
                var corrId = Request?.Headers["X-Correlation-Id"].FirstOrDefault();
                foreach (var importedTour in toursByCode.Values)
                {
                    await _mediator.Publish(new PassengerManifestChangedEvent(importedTour.Id, "DynamicMultiTourImport", importedTour.Pax, corrId));
                }
            }

            var tourList = toursByCode.Values.Select(t => new
            {
                tourId = t.Id,
                tourCode = t.TourCode,
                destination = t.Destination,
                pax = t.Pax,
                projectCode = projectsByCode.FirstOrDefault(p => p.Value.Id == t.ProjectId).Key ?? ""
            }).ToList();

            return Ok(new
            {
                Message = $"Dynamic Multi-Project & Multi-Tour Import Successful! Created/Updated {projectsByCode.Count} Projects, {toursByCode.Count} Tours, {passengersCount} Passengers, and {servicesCount} Services.",
                ProjectsCount = projectsByCode.Count,
                ToursCount = toursByCode.Count,
                PassengersCount = passengersCount,
                ServicesCount = servicesCount,
                TourId = primaryTour.Id,
                TourCode = primaryTour.TourCode,
                Pax = primaryTour.Pax,
                Tours = tourList
            });
        }

        private static string ClassifyRoomType(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var rt = raw.Trim().ToUpperInvariant();
            if (rt == "DBL+EB" || rt.Contains("DBL+EB") || rt.Contains("DBL + EB") || rt.Contains("DBL+EXT") ||
                rt.Contains("DBL+CHLD") || rt.Contains("DBL + CHLD") || rt.Contains("EXTRA BED") ||
                rt == "2+1" || rt.StartsWith("2+1") || rt.Contains("İLAVE YATAK") || rt.Contains("ILAVE YATAK") ||
                rt.Contains("ROLLAWAY") || rt.Contains("DZ+Z"))
                return "DBL+EB";
            if (rt == "S" || rt == "1" || rt.Contains("SINGLE") || rt.Contains("SGL") || rt.Contains("SNG") || rt.Contains("TEK"))
                return "Single";
            if (rt == "T" || rt == "3" || rt.Contains("TRIPLE") || rt.Contains("TRP") || rt.Contains("ÜÇ") || rt.Contains("UC KISILIK"))
                return "Triple";
            if (rt == "TW" || rt.Contains("TWIN") || rt.Contains("TWN") || rt.Contains("AYRI YATAK") || rt.Contains("İKİ YATAK") || rt.Contains("2 BEDS"))
                return "Twin";
            if (rt == "D" || rt == "2" || rt.Contains("FRENCH") || rt.Contains("DOUBLE") || rt.Contains("DBL") || rt.Contains("ÇİFT") || rt.Contains("CIFT"))
                return "Double";
            return string.Empty;
        }

        private static int ParseExcelInt(IXLCell? cell)
        {
            if (cell == null || cell.IsEmpty()) return 0;
            if (cell.DataType == XLDataType.Number)
            {
                return (int)Math.Round(cell.GetDouble());
            }
            var raw = cell.GetString().Trim();
            if (string.IsNullOrEmpty(raw)) return 0;
            if (int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out int intVal)) return intVal;
            if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal decVal)) return (int)Math.Round(decVal);
            return 0;
        }

        private static (int Adults, int Children, int Infants, int Pax) NormalizeTourPaxBreakdown(int adults, int children, int infants, int pax)
        {
            adults = Math.Max(0, adults);
            children = Math.Max(0, children);
            infants = Math.Max(0, infants);
            pax = Math.Max(0, pax);

            int breakdownSum = adults + children + infants;
            if (pax > 0 && breakdownSum == 0)
            {
                adults = pax;
                breakdownSum = pax;
            }

            int finalPax = pax > 0 ? pax : breakdownSum;
            return (adults, children, infants, finalPax);
        }

        private static DateTime? ParseExcelDate(IXLCell? cell)

        {

            if (cell == null || cell.IsEmpty()) return null;

            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime();

            string str = cell.GetString().Trim();

            if (string.IsNullOrEmpty(str)) return null;



            string[] formats = new[] { "dd.MM.yyyy", "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d.M.yyyy", "d/M/yyyy" };

            if (DateTime.TryParseExact(str, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExact))

                return parsedExact;

            if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedAny))

                return parsedAny;

            return null;

        }

    }

}

