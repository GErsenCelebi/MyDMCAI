using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.ItineraryCopilot;
using Xunit;

namespace MyDmc.Api.Tests.ItineraryCopilot
{
    public class RateHawkHardBookingSafetyAndApTests
    {
        private sealed class FakeFeatureFlagService : IFeatureFlagService
        {
            public bool HardBookingEnabled { get; set; }

            public bool IsEnabled(string key) =>
                key == FeatureFlagKeys.RateHawkLiveHardBooking && HardBookingEnabled;

            public Task<bool> IsEnabledAsync(string key) => Task.FromResult(IsEnabled(key));
            public Task<bool> IsEnabledForContextAsync(string key, string? role, string? tenantId) => Task.FromResult(IsEnabled(key));
            public Task<Dictionary<string, bool>> GetAllFlagsMapAsync() => Task.FromResult(new Dictionary<string, bool> { [FeatureFlagKeys.RateHawkLiveHardBooking] = HardBookingEnabled });
            public Task<List<FeatureFlag>> GetAllFlagsAsync() => Task.FromResult(new List<FeatureFlag>());
            public Task<FeatureFlag?> SetFlagAsync(string key, bool isEnabled, string updatedBy) => Task.FromResult<FeatureFlag?>(null);
            public Task<FeatureFlag?> SetFlagAsync(string key, bool isEnabled, string updatedBy, string? allowedRoles, string? allowedTenants) => Task.FromResult<FeatureFlag?>(null);
        }

        private static MyDmcDbContext CreateDb()
        {
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase($"UnoHardBook_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(opts);
        }

        private static async Task<(Tour tour, TourService hotelSvc)> SeedHotelServiceAsync(MyDmcDbContext db, DateTime arrivalDate)
        {
            var proj = new Project { ProjectCode = "PRJ-HB-1", Description = "HardBooking Project", StartDate = arrivalDate, EndDate = arrivalDate.AddDays(6) };
            db.Projects.Add(proj);
            await db.SaveChangesAsync();

            var hotel = new Hotel { Name = "Hotel Olympik Prague", Location = "Prague", StarRating = 4, DoubleRate = 110m };
            db.Hotels.Add(hotel);
            await db.SaveChangesAsync();

            var tour = new Tour
            {
                ProjectId = proj.Id,
                TourCode = "HB-2026-01",
                Destination = "Prague",
                ArrivalDate = arrivalDate,
                EndDate = arrivalDate.AddDays(3),
                Pax = 20,
                TourStatusId = 3
            };
            db.Tours.Add(tour);
            await db.SaveChangesAsync();

            var svc = new TourService
            {
                TourId = tour.Id,
                ServiceCategoryId = 1,
                HotelId = hotel.Id,
                Description = "Hotel Olympik Prague (3 Nights)",
                Quantity = 3,
                UnitPrice = 1100m,
                TotalAmount = 3300m,
                StartDate = arrivalDate,
                EndDate = arrivalDate.AddDays(3),
                IsRevenue = false
            };
            db.TourServices.Add(svc);
            await db.SaveChangesAsync();

            return (tour, svc);
        }

        [Fact]
        public async Task Commit_WhenRateHawkLiveHardBookingDisabled_ShouldStrictlyReturn403_AndMakeZeroMutations()
        {
            using var db = CreateDb();
            var (_, svc) = await SeedHotelServiceAsync(db, DateTime.UtcNow.Date.AddDays(30));
            var flags = new FakeFeatureFlagService { HardBookingEnabled = false };
            var service = new RateHawkHardBookingService(db, flags);

            var status = service.GetStatus();
            Assert.False(status.LiveHardBookingEnabled);
            Assert.True(status.SafetyLockActive);

            var preview = await service.PrebookPreviewAsync(new HardBookingPreviewRequest { TourServiceId = svc.Id });
            Assert.Equal("DryRunPreviewOnly", preview.Status);
            Assert.Equal(3300m, preview.LockedTotalAmountEur);

            var ex = await Assert.ThrowsAsync<TreasuryDomainException>(() =>
                service.CommitHardBookingAsync(new HardBookingCommitRequest
                {
                    TourServiceId = svc.Id,
                    PartnerOrderId = "PO-LOCK-001"
                }));

            Assert.Equal(403, ex.StatusCode);
            Assert.Equal("RATEHAWK_LIVE_HARD_BOOKING_LOCKED", ex.Code);

            var reloaded = await db.TourServices.AsNoTracking().FirstAsync(x => x.Id == svc.Id);
            Assert.False(reloaded.IsHardBooked);
            Assert.Null(reloaded.LinkedApMilestoneId);
            Assert.Empty(db.CashflowMilestones);
        }

        [Fact]
        public async Task Commit_WhenEnabled_EnforcesPartnerOrderIdIdempotency_AndCreatesApMilestone()
        {
            using var db = CreateDb();
            var (tour, svc) = await SeedHotelServiceAsync(db, DateTime.UtcNow.Date.AddDays(30));
            var flags = new FakeFeatureFlagService { HardBookingEnabled = true };
            var service = new RateHawkHardBookingService(db, flags);

            var first = await service.CommitHardBookingAsync(new HardBookingCommitRequest
            {
                TourServiceId = svc.Id,
                PartnerOrderId = "PO-IDEM-777",
                ActorName = "Admin",
                ActorRole = "Administrator"
            });

            Assert.False(first.IdempotentReplay);
            Assert.Equal("Confirmed", first.RateHawkStatus);
            Assert.NotNull(first.LinkedApMilestoneId);

            // Second call with identical PartnerOrderId must replay idempotently with zero duplicate AP milestones
            var replay = await service.CommitHardBookingAsync(new HardBookingCommitRequest
            {
                TourServiceId = svc.Id,
                PartnerOrderId = "PO-IDEM-777"
            });

            Assert.True(replay.IdempotentReplay);
            Assert.Equal(first.ExternalBookingReference, replay.ExternalBookingReference);
            Assert.Equal(first.LinkedApMilestoneId, replay.LinkedApMilestoneId);
            Assert.Single(db.CashflowMilestones);

            var ms = await db.CashflowMilestones.FirstAsync();
            Assert.Equal(CashflowDirection.Outflow, ms.Direction);
            Assert.Equal("HOTEL:RATEHAWK", ms.UnifiedCounterpartyKey);
            Assert.Equal(3300m, ms.Amount);
            Assert.Equal(tour.Id, ms.TourId);
        }

        [Fact]
        public async Task Cancel_WithinFiveDaysOfDeadline_BlocksWithoutAdminOverride_AndAllowsWithAdminOverride()
        {
            using var db = CreateDb();
            var (_, svc) = await SeedHotelServiceAsync(db, DateTime.UtcNow.Date.AddDays(30));
            var flags = new FakeFeatureFlagService { HardBookingEnabled = true };
            var service = new RateHawkHardBookingService(db, flags);

            await service.CommitHardBookingAsync(new HardBookingCommitRequest
            {
                TourServiceId = svc.Id,
                PartnerOrderId = "PO-CANCEL-999"
            });

            // Move cancellation deadline to 2 days away -> inside 5-day danger window
            var entity = await db.TourServices.FirstAsync(x => x.Id == svc.Id);
            entity.FreeCancellationDeadlineUtc = DateTime.UtcNow.AddDays(2);
            await db.SaveChangesAsync();

            var ex = await Assert.ThrowsAsync<TreasuryDomainException>(() =>
                service.CancelHardBookingAsync(new HardBookingCancelRequest
                {
                    TourServiceId = svc.Id,
                    ForceAdminOverride = false,
                    ActorRole = "Manager"
                }));

            Assert.Equal(409, ex.StatusCode);
            Assert.Equal("CANCELLATION_WINDOW_GUARD", ex.Code);

            // Administrator force override succeeds and cancels linked AP milestone
            await service.CancelHardBookingAsync(new HardBookingCancelRequest
            {
                TourServiceId = svc.Id,
                ForceAdminOverride = true,
                ActorRole = "Administrator",
                Reason = "Supplier switched hotel"
            });

            var reloadedSvc = await db.TourServices.AsNoTracking().FirstAsync(x => x.Id == svc.Id);
            Assert.Equal("Cancelled", reloadedSvc.RateHawkStatus);
            var reloadedMs = await db.CashflowMilestones.AsNoTracking().FirstAsync(m => m.Id == reloadedSvc.LinkedApMilestoneId);
            Assert.Equal(MilestoneStatus.Cancelled, reloadedMs.Status);
        }
    }
}
