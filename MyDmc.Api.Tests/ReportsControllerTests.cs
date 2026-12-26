using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using Xunit;

namespace MyDmc.Api.Tests
{
    public class ReportsControllerTests
    {
        private MyDmcDbContext GetInMemoryDbContext()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            return new MyDmcDbContext(options);
        }

        private static ControllerContext BuildContextWithRole(string email, string name, string role)
        {
            var http = new DefaultHttpContext();
            http.Request.Headers["X-User-Email"] = email;
            http.Request.Headers["X-User-Name"] = Uri.EscapeDataString(name);
            http.Request.Headers["X-User-Role"] = role;
            return new ControllerContext { HttpContext = http };
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_ActivityHeartbeat_DeduplicatesSameMinuteAcrossMultipleTabs()
        {
            var context = GetInMemoryDbContext();
            context.Users.Add(new User { Id = 2, Email = "gersencelebi@gmail.com", Name = "G. Ersen Çelebi", Role = "Administrator", IsActive = true });
            await context.SaveChangesAsync();

            var controller = new ActivityController(context)
            {
                ControllerContext = BuildContextWithRole("gersencelebi@gmail.com", "G. Ersen Çelebi", "Administrator")
            };

            // Simulate 3 simultaneous browser tabs sending heartbeats in the same clock minute
            var r1 = await controller.Heartbeat(new ActivityHeartbeatRequest { SessionKey = "tab-1", RoutePath = "/tours", DeviceType = "Desktop" }) as OkObjectResult;
            var r2 = await controller.Heartbeat(new ActivityHeartbeatRequest { SessionKey = "tab-2", RoutePath = "/projects", DeviceType = "Desktop" }) as OkObjectResult;
            var r3 = await controller.Heartbeat(new ActivityHeartbeatRequest { SessionKey = "tab-3", RoutePath = "/master-data", DeviceType = "Mobile" }) as OkObjectResult;

            Assert.NotNull(r1);
            Assert.NotNull(r2);
            Assert.NotNull(r3);

            // Exactly ONE minute bucket should exist (zero multi-tab double counting!)
            var buckets = await context.UserActivityMinuteBuckets.ToListAsync();
            Assert.Single(buckets);
            Assert.Equal("Tours Board", buckets[0].ModuleName);
            Assert.Equal("gersencelebi@gmail.com", buckets[0].UserEmail);
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_ReportsUserHours_EnforcesAdminAndManagerRbac()
        {
            var context = GetInMemoryDbContext();

            var tourAdminCtrl = new ReportsController(context) { ControllerContext = BuildContextWithRole("tuana@uno-dmc.cz", "Tuana", "TourAdmin") };
            var guideCtrl = new ReportsController(context) { ControllerContext = BuildContextWithRole("guideersen@uno-dmc.cz", "Guide Ersen", "Guide") };
            var managerCtrl = new ReportsController(context) { ControllerContext = BuildContextWithRole("deniz.evren@uno-dmc.cz", "Deniz", "Manager") };
            var adminCtrl = new ReportsController(context) { ControllerContext = BuildContextWithRole("gersencelebi@gmail.com", "Ersen", "Administrator") };

            var tourAdminRes = await tourAdminCtrl.GetUserHoursReport() as ObjectResult;
            var guideRes = await guideCtrl.GetUserHoursReport() as ObjectResult;
            var managerRes = await managerCtrl.GetUserHoursReport() as OkObjectResult;
            var adminRes = await adminCtrl.GetUserHoursReport() as OkObjectResult;

            Assert.NotNull(tourAdminRes);
            Assert.Equal(403, tourAdminRes.StatusCode);

            Assert.NotNull(guideRes);
            Assert.Equal(403, guideRes.StatusCode);

            Assert.NotNull(managerRes);
            Assert.Equal(200, managerRes.StatusCode);

            Assert.NotNull(adminRes);
            Assert.Equal(200, adminRes.StatusCode);
        }

        [Fact]
        [Trait("Suite", "CurrentSprintApi")]
        public async Task Test_ReportsUserHours_ComputesExactHierarchicalSumsAndExcelExport()
        {
            var context = GetInMemoryDbContext();
            context.Users.AddRange(
                new User { Id = 1, Email = "gersencelebi@gmail.com", Name = "G. Ersen Çelebi", Role = "Administrator", IsActive = true },
                new User { Id = 2, Email = "tuana@uno-dmc.cz", Name = "Tuana", Role = "TourAdmin", IsActive = true }
            );

            var day1 = new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);
            var day2 = new DateTime(2026, 11, 21, 10, 0, 0, DateTimeKind.Utc);

            // Seed 3 active minutes for Ersen across 2 days & 2 modules, and 2 active minutes for Tuana
            context.UserActivityMinuteBuckets.AddRange(
                new UserActivityMinuteBucket { UserId = 1, UserEmail = "gersencelebi@gmail.com", UserName = "G. Ersen Çelebi", UserRole = "Administrator", MinuteBucketUtc = day1, PragueDate = "2026-11-20", ModuleName = "Tours Board", RoutePath = "/tours", DeviceType = "Desktop", SessionKey = "s1" },
                new UserActivityMinuteBucket { UserId = 1, UserEmail = "gersencelebi@gmail.com", UserName = "G. Ersen Çelebi", UserRole = "Administrator", MinuteBucketUtc = day1.AddMinutes(1), PragueDate = "2026-11-20", ModuleName = "Excursion Sales", RoutePath = "/projects/5063/tours/6098?tab=excursions", DeviceType = "Mobile", SessionKey = "s1" },
                new UserActivityMinuteBucket { UserId = 1, UserEmail = "gersencelebi@gmail.com", UserName = "G. Ersen Çelebi", UserRole = "Administrator", MinuteBucketUtc = day2, PragueDate = "2026-11-21", ModuleName = "Tours Board", RoutePath = "/tours", DeviceType = "Desktop", SessionKey = "s2" },
                new UserActivityMinuteBucket { UserId = 2, UserEmail = "tuana@uno-dmc.cz", UserName = "Tuana", UserRole = "TourAdmin", MinuteBucketUtc = day1, PragueDate = "2026-11-20", ModuleName = "Master Data", RoutePath = "/master-data", DeviceType = "Desktop", SessionKey = "s3" },
                new UserActivityMinuteBucket { UserId = 2, UserEmail = "tuana@uno-dmc.cz", UserName = "Tuana", UserRole = "TourAdmin", MinuteBucketUtc = day1.AddMinutes(1), PragueDate = "2026-11-20", ModuleName = "Master Data", RoutePath = "/master-data", DeviceType = "Desktop", SessionKey = "s3" }
            );

            context.UserActivitySessions.AddRange(
                new UserActivitySession { UserId = 1, UserEmail = "gersencelebi@gmail.com", UserName = "G. Ersen Çelebi", UserRole = "Administrator", SessionKey = "s1", StartedAtUtc = day1, LastActiveAtUtc = day1.AddMinutes(5), ActiveSeconds = 120, HeartbeatCount = 2, DeviceType = "Desktop", PrimaryModule = "Tours Board", LastPath = "/tours" },
                new UserActivitySession { UserId = 1, UserEmail = "gersencelebi@gmail.com", UserName = "G. Ersen Çelebi", UserRole = "Administrator", SessionKey = "s2", StartedAtUtc = day2, LastActiveAtUtc = day2.AddMinutes(1), ActiveSeconds = 60, HeartbeatCount = 1, DeviceType = "Desktop", PrimaryModule = "Tours Board", LastPath = "/tours" },
                new UserActivitySession { UserId = 2, UserEmail = "tuana@uno-dmc.cz", UserName = "Tuana", UserRole = "TourAdmin", SessionKey = "s3", StartedAtUtc = day1, LastActiveAtUtc = day1.AddMinutes(3), ActiveSeconds = 120, HeartbeatCount = 2, DeviceType = "Desktop", PrimaryModule = "Master Data", LastPath = "/master-data" }
            );

            await context.SaveChangesAsync();

            var controller = new ReportsController(context)
            {
                ControllerContext = BuildContextWithRole("gersencelebi@gmail.com", "G. Ersen Çelebi", "Administrator")
            };

            var res = await controller.GetUserHoursReport("2026-11-20", "2026-11-21", "All", null, true) as OkObjectResult;
            Assert.NotNull(res);
            var dto = Assert.IsType<UserHoursReportDto>(res.Value);

            // Verify exact Grand SUM integrity across all hierarchy levels
            Assert.Equal(5, dto.Summary.TotalActiveMinutes);
            Assert.Equal(dto.Users.Sum(u => u.ActiveMinutes), dto.Summary.TotalActiveMinutes);
            Assert.Equal(2, dto.Summary.ActiveUsersCount);

            var ersen = dto.Users.Single(u => u.UserEmail == "gersencelebi@gmail.com");
            Assert.Equal(3, ersen.ActiveMinutes);
            Assert.Equal(2, ersen.ActiveDays);
            Assert.Equal(ersen.Modules.Sum(m => m.ActiveMinutes), ersen.ActiveMinutes);
            Assert.Equal(ersen.Days.Sum(d => d.ActiveMinutes), ersen.ActiveMinutes);
            Assert.All(ersen.Modules, m => Assert.Equal(m.ActiveMinutes, m.Routes.Sum(r => r.ActiveMinutes)));

            // Verify 3-sheet ClosedXML Excel Export
            var fileRes = await controller.ExportUserHoursReport("2026-11-20", "2026-11-21", "All", null, true) as FileContentResult;
            Assert.NotNull(fileRes);
            Assert.True(fileRes.FileContents.Length > 500);
            Assert.Equal((byte)'P', fileRes.FileContents[0]);
            Assert.Equal((byte)'K', fileRes.FileContents[1]);

            using var ms = new MemoryStream(fileRes.FileContents);
            using var wb = new XLWorkbook(ms);
            Assert.Equal(3, wb.Worksheets.Count);
            Assert.True(wb.Worksheets.Contains("User Summary (SUMs)"));
            Assert.True(wb.Worksheets.Contains("Daily Breakdown"));
            Assert.True(wb.Worksheets.Contains("Module & Route Detail"));
        }
    }
}
