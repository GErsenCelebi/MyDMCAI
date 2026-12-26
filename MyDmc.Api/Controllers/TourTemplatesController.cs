using Microsoft.AspNetCore.Mvc;
using ClosedXML.Excel;
using MyDmc.Api.Models;
using MyDmc.Api.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.IO;
using System.Collections.Generic;
using System;
using System.Threading.Tasks;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TourTemplatesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public TourTemplatesController(MyDmcDbContext context)
        {
            _context = context;
        }

        [HttpGet("dynamic-import")]
        public IActionResult GetDynamicImportTemplate()
        {
            var filePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "templates", "UNO_Dynamic_Import_Template.xlsx");
            if (!System.IO.File.Exists(filePath))
            {
                filePath = Path.Combine(Directory.GetCurrentDirectory(), "..", "MyDmc.Web", "public", "templates", "UNO_Dynamic_Import_Template.xlsx");
            }
            if (System.IO.File.Exists(filePath))
            {
                var bytes = System.IO.File.ReadAllBytes(filePath);
                return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_Dynamic_Import_Template.xlsx");
            }
            return NotFound("UNO_Dynamic_Import_Template.xlsx not found.");
        }

        [HttpGet("tour-import")]
        public async Task<IActionResult> GetTourImportTemplate()
        {
            using var wb = new XLWorkbook();
            
            // 1. Rooming Sheet
            var wsRooming = wb.Worksheets.Add("Rooming");
            string jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "Config", "ExcelMapping.json");
            if (System.IO.File.Exists(jsonPath))
            {
                var mappingJson = await System.IO.File.ReadAllTextAsync(jsonPath);
                var mappings = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(mappingJson);
                
                if (mappings != null && mappings.TryGetValue("Rooming", out var roomingMapping))
                {
                    int col = 1;
                    foreach (var key in roomingMapping.Keys)
                    {
                        wsRooming.Cell(1, col).Value = key;
                        wsRooming.Cell(1, col).Style.Font.Bold = true;
                        
                        // Add Validation if applicable
                        if (key.Equals("Cinsiyet", StringComparison.OrdinalIgnoreCase))
                        {
                            var dv = wsRooming.Range(2, col, 1000, col).CreateDataValidation();
                            dv.AllowedValues = XLAllowedValues.List;
                            dv.List("Male,Female,Other");
                        }
                        else if (key.Equals("RoomType", StringComparison.OrdinalIgnoreCase))
                        {
                            var dv = wsRooming.Range(2, col, 1000, col).CreateDataValidation();
                            dv.AllowedValues = XLAllowedValues.List;
                            dv.List("Double,Single,Triple,Twin,DBL+EB");
                        }
                        else if (key.Equals("Pax Type", StringComparison.OrdinalIgnoreCase))
                        {
                            var dv = wsRooming.Range(2, col, 1000, col).CreateDataValidation();
                            dv.AllowedValues = XLAllowedValues.List;
                            dv.List("Adult,Children,Infant");
                        }
                        col++;
                    }
                }
            }

            // 2. Hotels Sheet
            var wsHotels = wb.Worksheets.Add("Hotels");
            var hotelHeaders = new[] { "Hotel Name", "Status", "Contact", "Check-in", "Check-out", "Double", "Single", "Triple", "Twin" };
            for (int i = 0; i < hotelHeaders.Length; i++)
            {
                wsHotels.Cell(1, i + 1).Value = hotelHeaders[i];
                wsHotels.Cell(1, i + 1).Style.Font.Bold = true;
            }

            // Master Data for Hotels
            var hotels = await _context.Hotels.ToListAsync();
            var wsMasterHotels = wb.Worksheets.Add("_Master_Hotels");
            wsMasterHotels.Visibility = XLWorksheetVisibility.Hidden;
            for (int i = 0; i < hotels.Count; i++)
            {
                // Escape apostrophes for validation lists just in case
                wsMasterHotels.Cell(i + 1, 1).Value = hotels[i].Name;
            }
            if (hotels.Count > 0)
            {
                var dv = wsHotels.Range(2, 1, 1000, 1).CreateDataValidation();
                dv.AllowedValues = XLAllowedValues.List;
                // Referencing hidden sheet with single quotes ensures spaces in sheet name are handled, though _Master_Hotels has no spaces.
                dv.List($"='_Master_Hotels'!$A$1:$A${hotels.Count}");
            }

            // 3. Flights Sheet
            var wsFlights = wb.Worksheets.Add("Flights");
            wsFlights.Cell(1, 1).Value = "Flight No";
            wsFlights.Cell(1, 2).Value = "Origin";
            wsFlights.Cell(1, 3).Value = "Destination";
            wsFlights.Cell(1, 4).Value = "Date (dd.MM.yyyy)";
            wsFlights.Cell(1, 5).Value = "Time";
            wsFlights.Range("A1:E1").Style.Font.Bold = true;

            wsFlights.Cell(2, 1).Value = "TK1001";
            wsFlights.Cell(3, 1).Value = "TK1002"; // Example data rows

            wsRooming.Columns().AdjustToContents();
            wsHotels.Columns().AdjustToContents();
            wsFlights.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            var content = stream.ToArray();

            return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "TourImportTemplate.xlsx");
        }

        [HttpGet("sales-import")]
        public async Task<IActionResult> GetSalesImportTemplate()
        {
            using var wb = new XLWorkbook();
            
            // 1. Excursions Sheet
            var wsExc = wb.Worksheets.Add("ExcusionSales");
            var excursions = await _context.Excursions.ToListAsync();

            wsExc.Cell(1, 1).Value = "Dates";
            wsExc.Cell(2, 1).Value = "Prices";
            wsExc.Cell(3, 1).Value = "Code";
            wsExc.Cell(4, 1).Value = "Excursion Name";
            wsExc.Cell(4, 1).Style.Font.Italic = true;
            wsExc.Cell(4, 1).Style.Font.FontColor = XLColor.Gray;

            int col = 2;
            foreach (var ex in excursions)
            {
                wsExc.Cell(2, col).Value = ex.SalePrice;
                // Row 3: TourCode as the primary identifier
                wsExc.Cell(3, col).Value = !string.IsNullOrEmpty(ex.TourCode) ? ex.TourCode : ex.Name;
                // Row 4: Full name for user reference (italic, gray)
                wsExc.Cell(4, col).Value = ex.Name;
                wsExc.Cell(4, col).Style.Font.Italic = true;
                wsExc.Cell(4, col).Style.Font.FontColor = XLColor.Gray;
                col++;
            }
            if (col > 2)
            {
                wsExc.Range(3, 1, 3, col - 1).Style.Font.Bold = true;
            }

            // Passenger data starts at row 5 — add checkbox-style data validation
            wsExc.Cell(5, 1).Value = "Passenger Name";
            if (col > 2)
            {
                // Add TRUE/FALSE dropdown validation for the passenger grid (rows 5-500, columns 2+)
                var dvRange = wsExc.Range(5, 2, 500, col - 1);
                var dv = dvRange.CreateDataValidation();
                dv.AllowedValues = XLAllowedValues.List;
                dv.List("TRUE,FALSE");
            }

            // 2. Base Services Sheet
            var wsBase = wb.Worksheets.Add("BaseServices");
            var baseHeaders = new[] { "Base Service", "Revenue", "Expense", "Other", "per/Pax", "UnitPrice", "Adult", "Children", "Infant", "Total" };
            for (int i = 0; i < baseHeaders.Length; i++)
            {
                wsBase.Cell(1, i + 1).Value = baseHeaders[i];
                wsBase.Cell(1, i + 1).Style.Font.Bold = true;
            }

            // Checkbox validations for Revenue, Expense, Other, per/Pax (Cols 2-5)
            var baseDvRange = wsBase.Range(2, 2, 100, 5);
            var baseDv = baseDvRange.CreateDataValidation();
            baseDv.AllowedValues = XLAllowedValues.List;
            baseDv.List("TRUE,FALSE");

            // Sample Row 1: Agency Fee
            wsBase.Cell(2, 1).Value = "Agency Fee";
            wsBase.Cell(2, 2).Value = "TRUE";  // Revenue
            wsBase.Cell(2, 3).Value = "FALSE"; // Expense
            wsBase.Cell(2, 4).Value = "FALSE"; // Other
            wsBase.Cell(2, 5).Value = "TRUE";  // per/Pax
            wsBase.Cell(2, 6).Value = 200;     // UnitPrice
            wsBase.Cell(2, 7).Value = 36;      // Adult
            wsBase.Cell(2, 8).Value = 9;       // Children
            wsBase.Cell(2, 9).Value = 3;       // Infant
            wsBase.Cell(2, 10).Value = 8100;   // Total

            // Sample Row 2: CityTax
            wsBase.Cell(3, 1).Value = "CityTax";
            wsBase.Cell(3, 2).Value = "TRUE";  // Revenue
            wsBase.Cell(3, 3).Value = "FALSE"; // Expense
            wsBase.Cell(3, 4).Value = "FALSE"; // Other
            wsBase.Cell(3, 5).Value = "TRUE";  // per/Pax
            wsBase.Cell(3, 6).Value = 30;      // UnitPrice
            wsBase.Cell(3, 7).Value = 36;      // Adult
            wsBase.Cell(3, 8).Value = 9;       // Children
            wsBase.Cell(3, 9).Value = 3;       // Infant
            wsBase.Cell(3, 10).Value = 1080;   // Total

            wsExc.Columns().AdjustToContents();
            wsBase.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            var content = stream.ToArray();

            return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "SalesImportTemplate.xlsx");
        }

        [HttpPost("generate-publish-templates")]
        public IActionResult GeneratePublishTemplates()
        {
            var outputDir = Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "importfiles");
            var publicDir = Path.Combine(Directory.GetCurrentDirectory(), "..", "MyDmc.Web", "public", "templates");
            var wwwrootDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "templates");

            foreach (var dir in new[] { outputDir, publicDir, wwwrootDir })
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }

            // 1. Master Data Import Template (MasterData_Import_Template_v2.xlsx)
            using (var wbMaster = new XLWorkbook())
            {
                var wsHotels = wbMaster.Worksheets.Add("Hotels");
                string[] hotelHeaders = new[] {
                    "Hotel Name", "Location", "Star Rating", "Pricing Basis (Pax/Room)", 
                    "Single Room Rate (€)", "Single Pax Rate (€)", 
                    "Double Room Rate (€)", "Double Pax Rate (€)", 
                    "Twin Room Rate (€)", "Twin Pax Rate (€)", 
                    "Triple Room Rate (€)", "Triple Pax Rate (€)", 
                    "Contact Name", "Contact Role", "Email", "Phone"
                };

                for (int i = 0; i < hotelHeaders.Length; i++)
                {
                    wsHotels.Cell(1, i + 1).Value = hotelHeaders[i];
                    wsHotels.Cell(1, i + 1).Style.Font.Bold = true;
                }

                var dvBasis = wsHotels.Range(2, 4, 1000, 4).CreateDataValidation();
                dvBasis.AllowedValues = XLAllowedValues.List;
                dvBasis.List("Pax,Room");

                wsHotels.Cell(2, 1).Value = "Hotel Canada"; wsHotels.Cell(2, 2).Value = "Budapest"; wsHotels.Cell(2, 3).Value = 4; wsHotels.Cell(2, 4).Value = "Pax";
                wsHotels.Cell(2, 5).Value = 62.00; wsHotels.Cell(2, 6).Value = 62.00; wsHotels.Cell(2, 7).Value = 92.00; wsHotels.Cell(2, 8).Value = 46.00;
                wsHotels.Cell(2, 9).Value = 92.00; wsHotels.Cell(2, 10).Value = 46.00; wsHotels.Cell(2, 11).Value = 120.00; wsHotels.Cell(2, 12).Value = 40.00;
                wsHotels.Cell(2, 13).Value = "János Kovács"; wsHotels.Cell(2, 14).Value = "Reservation Manager"; wsHotels.Cell(2, 15).Value = "janos@hotelcanada.hu"; wsHotels.Cell(2, 16).Value = "+36 1 234 5678";

                wsHotels.Cell(3, 1).Value = "Hotel Allegro"; wsHotels.Cell(3, 2).Value = "Vienna"; wsHotels.Cell(3, 3).Value = 4; wsHotels.Cell(3, 4).Value = "Pax";
                wsHotels.Cell(3, 5).Value = 77.00; wsHotels.Cell(3, 6).Value = 77.00; wsHotels.Cell(3, 7).Value = 84.00; wsHotels.Cell(3, 8).Value = 42.00;
                wsHotels.Cell(3, 9).Value = 84.00; wsHotels.Cell(3, 10).Value = 42.00; wsHotels.Cell(3, 11).Value = 111.00; wsHotels.Cell(3, 12).Value = 37.00;
                wsHotels.Cell(3, 13).Value = "Markus Weber"; wsHotels.Cell(3, 14).Value = "Front Desk"; wsHotels.Cell(3, 15).Value = "m.weber@allegro-vienna.at"; wsHotels.Cell(3, 16).Value = "+43 1 987 6543";

                wsHotels.Cell(4, 1).Value = "Hotel Olympik"; wsHotels.Cell(4, 2).Value = "Prague"; wsHotels.Cell(4, 3).Value = 4; wsHotels.Cell(4, 4).Value = "Room";
                wsHotels.Cell(4, 5).Value = 72.00; wsHotels.Cell(4, 6).Value = 72.00; wsHotels.Cell(4, 7).Value = 80.00; wsHotels.Cell(4, 8).Value = 40.00;
                wsHotels.Cell(4, 9).Value = 80.00; wsHotels.Cell(4, 10).Value = 40.00; wsHotels.Cell(4, 11).Value = 108.00; wsHotels.Cell(4, 12).Value = 36.00;
                wsHotels.Cell(4, 13).Value = "Eva Dvořáková"; wsHotels.Cell(4, 14).Value = "Sales Director"; wsHotels.Cell(4, 15).Value = "eva@olympik.cz"; wsHotels.Cell(4, 16).Value = "+420 283 001 111";

                wsHotels.Columns().AdjustToContents();

                var file = Path.Combine(outputDir, "MasterData_Import_Template_v2.xlsx");
                wbMaster.SaveAs(file);
            }

            // 2. Rooming Import Template (Orta Avrupa -BVP_PVB05072026_importroomingV4.xlsx)
            using (var wbRooming = new XLWorkbook())
            {
                var wsTours = wbRooming.Worksheets.Add("Tours");
                string[] tourHeaders = new[] { "Tour Code", "Project", "Destination", "Arrival Date", "End Date", "Adults", "Children", "Infants", "Pax", "Status (Default: Draft)" };
                for (int i = 0; i < tourHeaders.Length; i++)
                {
                    wsTours.Cell(1, i + 1).Value = tourHeaders[i];
                    wsTours.Cell(1, i + 1).Style.Font.Bold = true;
                }
                wsTours.Cell(2, 1).Value = "BVP05072026"; wsTours.Cell(2, 2).Value = "PRJ-BVP1"; wsTours.Cell(2, 3).Value = "Budapest-Vienna-Prague";
                wsTours.Cell(2, 4).Value = "05.07.2026"; wsTours.Cell(2, 5).Value = "12.07.2026"; wsTours.Cell(2, 6).Value = 27; wsTours.Cell(2, 7).Value = 2;
                wsTours.Cell(2, 8).Value = 1; wsTours.Cell(2, 9).Value = 30; wsTours.Cell(2, 10).Value = "Draft";

                var wsRoom = wbRooming.Worksheets.Add("Rooming");
                string[] roomHeaders = new[] { "BookingRef", "Yolcu Adı", "Yolcu Soyadı", "Cinsiyet", "Oda Tipi", "Pax Type", "Pasaport No", "Pasaport Type", "Doğum Tarihi", "Vize No", "Telefon" };
                for (int i = 0; i < roomHeaders.Length; i++)
                {
                    wsRoom.Cell(1, i + 1).Value = roomHeaders[i];
                    wsRoom.Cell(1, i + 1).Style.Font.Bold = true;
                }

                var dvPax = wsRoom.Range(2, 6, 1000, 6).CreateDataValidation();
                dvPax.AllowedValues = XLAllowedValues.List;
                dvPax.List("Adult,Children,Infant");

                wsRoom.Cell(2, 1).Value = "BKG-01-BVP05072026"; wsRoom.Cell(2, 2).Value = "Ahmet"; wsRoom.Cell(2, 3).Value = "Yılmaz"; wsRoom.Cell(2, 4).Value = "Bay"; wsRoom.Cell(2, 5).Value = "Double"; wsRoom.Cell(2, 6).Value = "Adult"; wsRoom.Cell(2, 7).Value = "U10000001";
                wsRoom.Cell(3, 1).Value = "BKG-01-BVP05072026"; wsRoom.Cell(3, 2).Value = "Ayşe"; wsRoom.Cell(3, 3).Value = "Yılmaz"; wsRoom.Cell(3, 4).Value = "Bayan"; wsRoom.Cell(3, 5).Value = "Double"; wsRoom.Cell(3, 6).Value = "Adult"; wsRoom.Cell(3, 7).Value = "U10000002";
                wsRoom.Cell(4, 1).Value = "BKG-02-BVP05072026"; wsRoom.Cell(4, 2).Value = "Mehmet"; wsRoom.Cell(4, 3).Value = "Kaya"; wsRoom.Cell(4, 4).Value = "Bay"; wsRoom.Cell(4, 5).Value = "Triple"; wsRoom.Cell(4, 6).Value = "Adult"; wsRoom.Cell(4, 7).Value = "U10000003";
                wsRoom.Cell(5, 1).Value = "BKG-02-BVP05072026"; wsRoom.Cell(5, 2).Value = "Fatma"; wsRoom.Cell(5, 3).Value = "Kaya"; wsRoom.Cell(5, 4).Value = "Bayan"; wsRoom.Cell(5, 5).Value = "Triple"; wsRoom.Cell(5, 6).Value = "Adult"; wsRoom.Cell(5, 7).Value = "U10000004";
                wsRoom.Cell(6, 1).Value = "BKG-02-BVP05072026"; wsRoom.Cell(6, 2).Value = "Can"; wsRoom.Cell(6, 3).Value = "Kaya"; wsRoom.Cell(6, 4).Value = "Bay"; wsRoom.Cell(6, 5).Value = "Triple"; wsRoom.Cell(6, 6).Value = "Children"; wsRoom.Cell(6, 7).Value = "U10000005";

                wsTours.Columns().AdjustToContents();
                wsRoom.Columns().AdjustToContents();

                var file = Path.Combine(outputDir, "Orta Avrupa -BVP_PVB05072026_importroomingV4.xlsx");
                wbRooming.SaveAs(file);
            }

            // 3. Excursion Sales Import Template (Orta Avrupa -BVP_PVB05072026_importSalesV4.xlsx)
            // ClosedXML generated with 100% genuine Excel formulas and interactive dropdown checkboxes
            using (var wbSales = new XLWorkbook())
            {
                var wsExc = wbSales.Worksheets.Add("ExcusionSales");

                wsExc.Cell(1, 1).Value = "Dates";
                wsExc.Cell(1, 2).Value = "06.07.2026";
                wsExc.Cell(1, 3).Value = "08.07.2026";
                wsExc.Cell(1, 4).Value = "10.07.2026";

                wsExc.Cell(2, 1).Value = "Prices";
                wsExc.Cell(2, 2).Value = 25.00;
                wsExc.Cell(2, 3).Value = 45.00;
                wsExc.Cell(2, 4).Value = 35.00;

                wsExc.Cell(3, 1).Value = "Code";
                wsExc.Cell(3, 2).Value = "PRG-CASTLE";
                wsExc.Cell(3, 3).Value = "BUD-CRUISE";
                wsExc.Cell(3, 4).Value = "VIE-SCHONBRUNN";

                wsExc.Cell(4, 1).Value = "Passenger Name";
                wsExc.Cell(4, 2).Value = "Prague Castle Guided Tour";
                wsExc.Cell(4, 3).Value = "Budapest Danube Dinner Cruise";
                wsExc.Cell(4, 4).Value = "Schönbrunn Palace Tour";

                wsExc.Row(1).Style.Font.Bold = true;
                wsExc.Row(2).Style.Font.Bold = true;
                wsExc.Row(3).Style.Font.Bold = true;
                wsExc.Row(4).Style.Font.Bold = true;

                string[] passengers = new[] { "Ahmet Yılmaz", "Ayşe Yılmaz", "Mehmet Kaya", "Fatma Kaya", "Can Kaya (CHD)" };
                for (int r = 0; r < passengers.Length; r++)
                {
                    int row = r + 5;
                    var nameCell = wsExc.Cell(row, 1);
                    nameCell.Value = passengers[r];

                    bool isChild = passengers[r].Contains("(CHD)");
                    if (isChild)
                    {
                        var rowRange = wsExc.Range(row, 1, row, 4);
                        rowRange.Style.Font.FontColor = XLColor.Red;
                        rowRange.Style.Font.Bold = true;
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFBEB");
                    }

                    for (int c = 2; c <= 4; c++)
                    {
                        var cell = wsExc.Cell(row, c);
                        cell.Value = (r < 2 && c <= 3) || (r >= 2 && c >= 3) ? "☑" : "☐";
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                }

                // Interactive Data Validation Dropdown Checkboxes
                var dvExc = wsExc.Range(5, 2, 9, 4).CreateDataValidation();
                dvExc.AllowedValues = XLAllowedValues.List;
                dvExc.List("\"☐,☑\"");

                int countRow = 11;
                int totalRow = 12;

                wsExc.Cell(countRow, 1).Value = "Count";
                wsExc.Cell(countRow, 1).Style.Font.Bold = true;

                wsExc.Cell(totalRow, 1).Value = "Total Amount";
                wsExc.Cell(totalRow, 1).Style.Font.Bold = true;

                for (int col = 2; col <= 4; col++)
                {
                    string colLetter = wsExc.Column(col).ColumnLetter();

                    var countCell = wsExc.Cell(countRow, col);
                    countCell.FormulaA1 = $"COUNTIF({colLetter}5:{colLetter}9, \"☑\") + COUNTIF({colLetter}5:{colLetter}9, TRUE)";
                    countCell.Style.Font.Bold = true;
                    countCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    var totalCell = wsExc.Cell(totalRow, col);
                    totalCell.FormulaA1 = $"{colLetter}{countRow}*{colLetter}2";
                    totalCell.Style.Font.Bold = true;
                    totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }

                // Base Services Sheet
                var wsBase = wbSales.Worksheets.Add("BaseServices");
                string[] baseHeaders = new[] { "Base Service", "Revenue", "Expense", "Other", "per/Pax", "UnitPrice", "Adult", "Children", "Infant", "Total" };
                for (int i = 0; i < baseHeaders.Length; i++)
                {
                    wsBase.Cell(1, i + 1).Value = baseHeaders[i];
                    wsBase.Row(1).Style.Font.Bold = true;
                }

                wsBase.Cell(2, 1).Value = "Agency Fee"; wsBase.Cell(2, 2).Value = "☑"; wsBase.Cell(2, 3).Value = "☐"; wsBase.Cell(2, 4).Value = "☐"; wsBase.Cell(2, 5).Value = "☑";
                wsBase.Cell(2, 6).Value = 250.00; wsBase.Cell(2, 7).Value = 27; wsBase.Cell(2, 8).Value = 2; wsBase.Cell(2, 9).Value = 1; wsBase.Cell(2, 10).Value = 7000.00;

                wsBase.Cell(3, 1).Value = "CityTax"; wsBase.Cell(3, 2).Value = "☐"; wsBase.Cell(3, 3).Value = "☑"; wsBase.Cell(3, 4).Value = "☐"; wsBase.Cell(3, 5).Value = "☑";
                wsBase.Cell(3, 6).Value = 2.50; wsBase.Cell(3, 7).Value = 27; wsBase.Cell(3, 8).Value = 2; wsBase.Cell(3, 9).Value = 0; wsBase.Cell(3, 10).Value = 435.00;

                var dvBase = wsBase.Range(2, 2, 10, 5).CreateDataValidation();
                dvBase.AllowedValues = XLAllowedValues.List;
                dvBase.List("\"☐,☑\"");

                wsExc.Columns().AdjustToContents();
                wsBase.Columns().AdjustToContents();

                var file = Path.Combine(outputDir, "Orta Avrupa -BVP_PVB05072026_importSalesV4.xlsx");
                wbSales.SaveAs(file);
            }

            return Ok(new { Message = "All 3 official final import templates generated cleanly via ClosedXML in Publish/260829/importfiles!" });
        }
    }
}
