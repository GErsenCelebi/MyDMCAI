using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Tours;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Tours
{
    public class ExcursionDaySlotAndItinerarySyncTests
    {
        private static (MyDmcDbContext Db, TourItineraryExcursionSyncService Svc, Tour Tour) CreateHarness()
        {
            var tCtx = new TenantContext();
            tCtx.SetTenant(10, "sync-dmc", "Sync DMC", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M12B_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tCtx);

            var tour = new Tour
            {
                Id = 500, TenantId = 10, TourCode = "SYNC-500", Destination = "Prague",
                ArrivalDate = new DateTime(2027, 6, 1), EndDate = new DateTime(2027, 6, 5), Pax = 30
            };
            db.Tours.Add(tour);
            db.Excursions.AddRange(
                new Excursion { Id = 1, TenantId = 10, Name = "Karlovy Vary Day Trip", Type = "Excursion", TimeSlotType = "DayTrip", SalePrice = 65m },
                new Excursion { Id = 2, TenantId = 10, Name = "Cesky Krumlov Day Trip", Type = "Excursion", TimeSlotType = "DayTrip", SalePrice = 70m },
                new Excursion { Id = 3, TenantId = 10, Name = "Folklore Dinner Show", Type = "Dinner", TimeSlotType = "NightProgramme", SalePrice = 55m },
                new Excursion { Id = 4, TenantId = 10, Name = "Vltava Night Cruise", Type = "Cruise", TimeSlotType = "NightProgramme", SalePrice = 50m });
            db.SaveChanges();

            return (db, new TourItineraryExcursionSyncService(db), tour);
        }

        [Fact]
        public async Task One_DayTrip_And_One_NightProgramme_On_Same_Day_Passes_And_Syncs_DailyPlan()
        {
            var (db, svc, _) = CreateHarness();
            var r1 = await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 2, TimeSlotType: "DayTrip", ExcursionId: 1), "guide@example.com");
            var r2 = await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 2, TimeSlotType: "NightProgramme", ExcursionId: 3), "guide@example.com");

            Assert.True(r1.Success);
            Assert.True(r2.Success);

            var plan = await db.TourDailyPlans.FirstOrDefaultAsync(p => p.TourId == 500 && p.DayNumber == 2);
            Assert.NotNull(plan);
            Assert.Contains("Karlovy Vary Day Trip", plan!.ProgramContent);
            Assert.Contains("Folklore Dinner Show", plan.ProgramContent);
        }

        [Fact]
        public async Task Second_DayTrip_Or_Second_NightProgramme_Same_Day_Returns_409_ExcursionSlotClash()
        {
            var (_, svc, _) = CreateHarness();
            Assert.True((await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 3, TimeSlotType: "DayTrip", ExcursionId: 1), "guide@example.com")).Success);
            Assert.True((await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 3, TimeSlotType: "NightProgramme", ExcursionId: 3), "guide@example.com")).Success);

            var dayClash = await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 3, TimeSlotType: "DayTrip", ExcursionId: 2), "guide@example.com");
            Assert.False(dayClash.Success);
            Assert.Equal(409, dayClash.StatusCode);
            Assert.Equal("ExcursionSlotClash", dayClash.ErrorCode);

            var nightClash = await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 3, TimeSlotType: "NightProgramme", ExcursionId: 4), "guide@example.com");
            Assert.False(nightClash.Success);
            Assert.Equal(409, nightClash.StatusCode);
            Assert.Equal("ExcursionSlotClash", nightClash.ErrorCode);
        }

        [Fact]
        public async Task Out_Of_Range_Date_Is_Rejected_With_400()
        {
            var (_, svc, _) = CreateHarness();
            var res = await svc.ScheduleExcursionAsync(500, new ScheduleExcursionRequest(DayNumber: 9, ScheduledDate: new DateTime(2027, 6, 20), ExcursionId: 1), "guide@example.com");
            Assert.False(res.Success);
            Assert.Equal(400, res.StatusCode);
            Assert.Equal("OutOfTourDateRange", res.ErrorCode);
        }
    }
}
