using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using System;
using System.IO;
using System.Threading.Tasks;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Services;
using Xunit;

namespace MyDmc.Api.Tests.Controllers
{
    public class TourImportControllerTests
    {
        private MyDmcDbContext GetInMemoryDbContext()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            return new MyDmcDbContext(options);
        }

        [Fact]
        public async Task Test_Import_OrtaAvrupa_ReturnsPax()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object);

            string filePath = @"C:\Users\ecele\Downloads\Orta Avrupa BVP_BVP06092926_rooming.xlsx";
            if (!File.Exists(filePath))
            {
                Assert.Fail("File does not exist: " + filePath);
                return;
            }

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream);
            memoryStream.Position = 0;
            var fileMock = new FormFile(memoryStream, 0, memoryStream.Length, "roomingFile", Path.GetFileName(filePath));

            var actionResult = await controller.Import(roomingFile: fileMock);
            var okResult = Assert.IsType<OkObjectResult>(actionResult);
            
            // Serialize value to inspect
            string json = System.Text.Json.JsonSerializer.Serialize(okResult.Value);
            Console.WriteLine("Import Result: " + json);
            
            var tour = await context.Tours.Include(t => t.Passengers).FirstOrDefaultAsync();
            Assert.NotNull(tour);
            Console.WriteLine($"Tour Code: {tour.TourCode}, Pax: {tour.Pax}, Adults: {tour.Adults}, Children: {tour.Children}, Passengers Count: {tour.Passengers?.Count}");
            Assert.True(tour.Pax > 0, $"Expected Pax > 0 but got {tour.Pax}. Passengers count in db: {tour.Passengers?.Count}");
        }

        [Fact]
        public async Task Test_Import_PVB16082026_Rooming()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object);

            string filePath = @"C:\Users\ecele\Downloads\Orta Avrupa BVP_PVB16082026_rooming.xlsx";
            if (!File.Exists(filePath))
            {
                Assert.Fail("File does not exist: " + filePath);
                return;
            }

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream);
            memoryStream.Position = 0;
            var fileMock = new FormFile(memoryStream, 0, memoryStream.Length, "roomingFile", Path.GetFileName(filePath));

            var actionResult = await controller.Import(roomingFile: fileMock);
            var okResult = Assert.IsType<OkObjectResult>(actionResult);

            var tour = await context.Tours.Include(t => t.Passengers).FirstOrDefaultAsync();
            Assert.NotNull(tour);
            Assert.Equal("PVB16082026", tour.TourCode);
            Assert.Equal(46, tour.Pax);
            Assert.Equal(40, tour.Adults);
            Assert.Equal(6, tour.Children);
            Assert.Equal(0, tour.Infants);
            Assert.Equal(46, tour.Passengers?.Count);
            
            int childCount = tour.Passengers?.Count(p => p.PaxType == "Children") ?? 0;
            Assert.Equal(6, childCount);
        }

        [Fact]
        public async Task Test_Import_RejectsRooming_WhenBothDoBAndPaxTypeBlank()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object);

            using var wb = new ClosedXML.Excel.XLWorkbook();
            var ws = wb.Worksheets.Add("Rooming");
            ws.Cell(1, 1).Value = "BookingRef";
            ws.Cell(1, 2).Value = "FirstName";
            ws.Cell(1, 3).Value = "LastName";
            ws.Cell(1, 4).Value = "DateOfBirth";
            ws.Cell(1, 5).Value = "PaxType";

            // Row 2: Valid passenger with DoB
            ws.Cell(2, 1).Value = "BK-001";
            ws.Cell(2, 2).Value = "Alice";
            ws.Cell(2, 3).Value = "Smith";
            ws.Cell(2, 4).Value = "15.03.1990";
            ws.Cell(2, 5).Value = "";

            // Row 3: Invalid passenger: BOTH DoB and PaxType are BLANK!
            ws.Cell(3, 1).Value = "BK-002";
            ws.Cell(3, 2).Value = "Bob";
            ws.Cell(3, 3).Value = "Jones";
            ws.Cell(3, 4).Value = "";
            ws.Cell(3, 5).Value = "";

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            ms.Position = 0;

            var fileMock = new FormFile(ms, 0, ms.Length, "roomingFile", "Orta_Avrupa_BVP_TESTBLANK_rooming.xlsx");

            var actionResult = await controller.Import(roomingFile: fileMock);
            var badRequest = Assert.IsType<BadRequestObjectResult>(actionResult);

            string json = System.Text.Json.JsonSerializer.Serialize(badRequest.Value);
            Assert.Contains("Both DoB and PaxType fields are blank please fill one at least of them", json);

            // Verify NO data was imported into the database
            Assert.Empty(context.Tours);
            Assert.Empty(context.Passengers);
        }
[Fact]
        public async Task Test_Import_PersistsUploadedFiles_ToStorageImportFolder()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object);

            using var wb = new ClosedXML.Excel.XLWorkbook();
            var wsTours = wb.Worksheets.Add("Tours");
            wsTours.Cell(1, 1).Value = "TourCode";
            wsTours.Cell(1, 2).Value = "ProjectCode";
            wsTours.Cell(1, 3).Value = "Destination";
            wsTours.Cell(2, 1).Value = "TOUR-SYNC-01";
            wsTours.Cell(2, 2).Value = "PRJ-SYNC";
            wsTours.Cell(2, 3).Value = "Prague";

            var wsRooming = wb.Worksheets.Add("Rooming");
            wsRooming.Cell(1, 1).Value = "BookingRef";
            wsRooming.Cell(1, 2).Value = "FirstName";
            wsRooming.Cell(1, 3).Value = "LastName";
            wsRooming.Cell(1, 4).Value = "DateOfBirth";
            wsRooming.Cell(1, 5).Value = "PaxType";
            wsRooming.Cell(2, 1).Value = "BK-001";
            wsRooming.Cell(2, 2).Value = "Alice";
            wsRooming.Cell(2, 3).Value = "Smith";
            wsRooming.Cell(2, 4).Value = "15.03.1990";
            wsRooming.Cell(2, 5).Value = "Adult";

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            ms.Position = 0;

            var fileMock = new FormFile(ms, 0, ms.Length, "roomingFile", "PRJ_SYNC_TOUR-SYNC-01_rooming.xlsx");

            var actionResult = await controller.Import(roomingFile: fileMock);
            var okResult = Assert.IsType<OkObjectResult>(actionResult);

            // Verify folders ensured and import file saved via storage service
            mockStorage.Verify(s => s.EnsureTourFoldersAsync("PRJ-SYNC", "TOUR-SYNC-01"), Times.Once);
            mockStorage.Verify(s => s.SaveImportFileAsync("PRJ-SYNC", "TOUR-SYNC-01", fileMock), Times.Once);
        }

        [Fact]
        public async Task Test_Import_RoomingCsvWithPivotFooter_BeforeHotelBookings_SucceedsWithZeroHotels()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var mockFlags = new Mock<IFeatureFlagService>();
            mockFlags.Setup(f => f.IsEnabled(FeatureFlagKeys.Fix76_DisableRoomingAutoHotels)).Returns(true);

            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object, mockFlags.Object);

            string csvContent =
@"BookingRef,Name,Surname,DoB,Phone,RoomType,PaxType,Pasaport No,Pasaport Type,Gender,Visa#,Phone ,Adress
Room1,ÇİĞDEM ,SÜSLER,16.11.1976,05332818798,Twin Bed,A,,Regular,F,,,
Room1,LAREN ,KODAY,1.07.2010,,Twin Bed,A,,Regular,F,,,
Room2,AHU,KONAK,14.03.1985,05332818798,Twin Bed,A,,Regular,F,,,
Room2,YUSUF SONER,KONAK,31.08.2015,,Twin Bed,A,,Regular,F,,,
Row Labels,Count of Yatak Tipi Notu
French Bed,20
Single Bed,2
Triple Bed,12
Twin Bed,6
Grand Total,40";

            var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
            using var ms = new MemoryStream(bytes);
            var fileMock = new FormFile(ms, 0, bytes.Length, "roomingFile", "Rooming_Before_Hotels.csv");

            var actionResult = await controller.Import(
                roomingFile: fileMock,
                targetTourCode: "BVP20122026",
                autoGenerateHotels: false);

            var okResult = Assert.IsType<OkObjectResult>(actionResult);
            var tour = await context.Tours
                .Include(t => t.Passengers)
                .Include(t => t.TourServices)
                .FirstOrDefaultAsync(t => t.TourCode == "BVP20122026");

            Assert.NotNull(tour);
            Assert.Equal(4, tour.Pax);
            Assert.Equal(4, tour.Passengers.Count);
            Assert.Empty(tour.TourServices); // Zero hotel reservations required or auto-created!
            Assert.Contains(tour.Passengers, p => p.FirstName == "ÇİĞDEM" && p.LastName == "SÜSLER" && p.RoomNumber == 1 && p.RoomType == "Twin");
            Assert.Contains(tour.Passengers, p => p.FirstName == "YUSUF SONER" && p.LastName == "KONAK" && p.RoomNumber == 2 && p.PaxType == "Children");
        }

        [Fact]
        public async Task Test_Import_RoomingXlsxOnSheet1WithPivotFooter_BeforeHotelBookings_SucceedsWithZeroHotels()
        {
            var context = GetInMemoryDbContext();
            var mockStorage = new Mock<IStorageService>();
            var mockLookup = new Mock<ITourProjectLookupService>();
            var mockFlags = new Mock<IFeatureFlagService>();
            mockFlags.Setup(f => f.IsEnabled(FeatureFlagKeys.Fix76_DisableRoomingAutoHotels)).Returns(true);

            var controller = new TourImportController(context, mockStorage.Object, mockLookup.Object, mockFlags.Object);

            using var wb = new ClosedXML.Excel.XLWorkbook();
            var ws = wb.Worksheets.Add("Sheet1"); // Default Excel tab name (not 'Rooming')
            string[] rows = new[]
            {
                "BookingRef,Name,Surname,DoB,Phone,RoomType,PaxType,Pasaport No,Pasaport Type,Gender,Visa#,Phone ,Adress",
                "Room1,ÇİĞDEM ,SÜSLER,16.11.1976,05332818798,Twin Bed,A,,Regular,F,,,",
                "Room1,LAREN ,KODAY,1.07.2010,,Twin Bed,A,,Regular,F,,,",
                "Room2,AHU,KONAK,14.03.1985,05332818798,Twin Bed,A,,Regular,F,,,",
                "Room2,YUSUF SONER,KONAK,31.08.2015,,Twin Bed,A,,Regular,F,,,",
                "Row Labels,Count of Yatak Tipi Notu",
                "French Bed,20",
                "Single Bed,2",
                "Triple Bed,12",
                "Twin Bed,6",
                "Grand Total,40"
            };
            for (int r = 0; r < rows.Length; r++)
            {
                var cols = rows[r].Split(',');
                for (int c = 0; c < cols.Length; c++)
                {
                    ws.Cell(r + 1, c + 1).Value = cols[c];
                }
            }

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            ms.Position = 0;
            var fileMock = new FormFile(ms, 0, ms.Length, "roomingFile", "BVP21122026_Sheet1_Pivot.xlsx");

            var actionResult = await controller.Import(roomingFile: fileMock, autoGenerateHotels: false);
            Assert.IsType<OkObjectResult>(actionResult);

            var tour = await context.Tours
                .Include(t => t.Passengers)
                .Include(t => t.TourServices)
                .FirstOrDefaultAsync(t => t.TourCode == "BVP21122026");

            Assert.NotNull(tour);
            Assert.Equal(4, tour.Pax);
            Assert.Equal(4, tour.Passengers.Count);
            Assert.Empty(tour.TourServices);
        }
    }
}
