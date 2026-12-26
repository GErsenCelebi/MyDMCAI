using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using MyDmc.Api.Data;
using MyDmc.Api.Data.Interceptors;
using MyDmc.Api.Data.Tenancy;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class WorkflowStateMachineAndDashboardTests
    {
        private sealed class FakeEnv : IWebHostEnvironment
        {
            public string EnvironmentName { get; set; } = "Development";
            public string ApplicationName { get; set; } = "MyDmc.Api";
            public string WebRootPath { get; set; } = "";
            public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
            public string ContentRootPath { get; set; } = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "MyDmc.Api"));
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        private static (MyDmcDbContext Db, TenantConfigurationComposer Composer, WorkflowStateMachineEngine Engine) Build(int tenantId, string dbName)
        {
            var tc = new TenantContext();
            tc.SetTenant(tenantId, tenantId == 1 ? "uno-dmc" : $"dmc-{tenantId}", $"DMC {tenantId}", "Test", tenantId == 1, tenantId == 1);
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(dbName)
                .AddInterceptors(new TenantSaveChangesInterceptor(tc))
                .Options;
            var db = new MyDmcDbContext(opts, null, tc);
            var composer = new TenantConfigurationComposer(db, new MemoryCache(new MemoryCacheOptions()), new FakeEnv());
            var engine = new WorkflowStateMachineEngine(db, composer, Array.Empty<IWorkflowTransitionGuard>(), Array.Empty<IPostTransitionOutboxHandler>());
            return (db, composer, engine);
        }

        [Fact]
        public async Task Transition_Blocks_When_Required_Services_Or_Revenue_Missing_Then_Succeeds_And_Writes_Outbox()
        {
            var dbName = $"wf_sm_{Guid.NewGuid():N}";
            var (db, _, engine) = Build(1, dbName);

            var statusDraft = new TourStatus { Name = "Draft", OrderIndex = 1 };
            var statusProp = new TourStatus { Name = "Proposal", OrderIndex = 2 };
            var statusConf = new TourStatus { Name = "Confirmed", OrderIndex = 3 };
            db.TourStatuses.AddRange(statusDraft, statusProp, statusConf);
            var catHotel = new ServiceCategory { Name = "Hotel" };
            var catBus = new ServiceCategory { Name = "Coach Transport" };
            var catGuide = new ServiceCategory { Name = "Guide" };
            db.ServiceCategories.AddRange(catHotel, catBus, catGuide);
            await db.SaveChangesAsync();

            var tour = new Tour
            {
                ProjectId = 1,
                TourCode = "WF-001",
                Destination = "Prague",
                ArrivalDate = DateTime.UtcNow.AddDays(5),
                EndDate = DateTime.UtcNow.AddDays(10),
                Pax = 20,
                TourStatusId = statusProp.Id,
                TotalFee = 0m
            };
            db.Tours.Add(tour);
            await db.SaveChangesAsync();

            // Blocked: missing accommodation/coach/guide and MIN_PACKAGE_REVENUE
            var blocked = await engine.ExecuteTransitionAsync(1, "Tour", tour.Id, "CONFIRMED", "Administrator", "admin@uno-dmc.cz");
            Assert.False(blocked.Success);
            Assert.Contains(blocked.Evaluation.Blockers, b => b.Code == "MISSING_REQUIRED_SERVICES");
            Assert.Contains(blocked.Evaluation.Blockers, b => b.Code == "BELOW_MIN_PACKAGE_REVENUE");

            // Add required services & revenue
            tour.TotalFee = 15000m;
            db.TourServices.AddRange(
                new TourService { TourId = tour.Id, ServiceCategoryId = catHotel.Id, Description = "Hotel Prague", TotalAmount = 5000m },
                new TourService { TourId = tour.Id, ServiceCategoryId = catBus.Id, Description = "Coach Transfer", TotalAmount = 2000m },
                new TourService { TourId = tour.Id, ServiceCategoryId = catGuide.Id, Description = "Licensed Guide", TotalAmount = 800m });
            await db.SaveChangesAsync();

            var ok = await engine.ExecuteTransitionAsync(1, "Tour", tour.Id, "CONFIRMED", "Administrator", "admin@uno-dmc.cz");
            Assert.True(ok.Success);
            Assert.NotNull(ok.CorrelationId);
            Assert.True(await db.DomainEventOutboxMessages.AnyAsync(m => m.EventType == "TOUR_STATUS_TRANSITIONED" && m.AggregateTourId == tour.Id));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "WorkflowTransition" && a.EntityId == tour.Id.ToString()));
        }

        [Fact]
        public async Task SlaWarnings_Detect_Upcoming_Arrival_And_Custom_Workflow_Isolates_Tenants()
        {
            var dbName = $"wf_sla_{Guid.NewGuid():N}";
            var (db1, composer1, engine1) = Build(1, dbName);
            var (_, composer2, engine2) = Build(2, dbName);

            var s1 = new TourStatus { Name = "Confirmed", OrderIndex = 3 };
            db1.TourStatuses.Add(s1);
            await db1.SaveChangesAsync();
            db1.Tours.Add(new Tour
            {
                ProjectId = 1,
                TourCode = "SLA-001",
                Destination = "Vienna",
                ArrivalDate = DateTime.UtcNow.AddDays(3),
                EndDate = DateTime.UtcNow.AddDays(7),
                Pax = 10,
                TourStatusId = s1.Id
            });
            await db1.SaveChangesAsync();

            var warnings = await engine1.EvaluateSlaWarningsAsync(1);
            Assert.NotEmpty(warnings);
            Assert.Contains(warnings, w => w.RuleKey == "PRE_DEP_GUIDE");

            // Customize Tenant 2 workflow status label without touching Tenant 1
            var customJson = "{\"tourStatuses\":[{\"id\":1,\"code\":\"INQUIRY\",\"label\":\"Custom Inquiry\",\"orderIndex\":1,\"semanticStage\":\"PRE_SALES\",\"color\":\"#22c55e\",\"editable\":true,\"locksFinancials\":false,\"includeInArAp\":false,\"includeInCalendar\":true}]}";
            var draft = await composer2.SaveDraftAsync(2, "Workflow", customJson, "admin@dmc2.io");
            await composer2.PublishDraftAsync(2, "Workflow", draft.Version, "admin@dmc2.io");

            var sm1 = await engine1.GetStateMachineAsync(1);
            var sm2 = await engine2.GetStateMachineAsync(2);
            Assert.Contains(sm1.TourStatuses, s => s.Code == "CONFIRMED");
            Assert.DoesNotContain(sm1.TourStatuses, s => s.Code == "INQUIRY");
            Assert.Single(sm2.TourStatuses);
            Assert.Equal("INQUIRY", sm2.TourStatuses[0].Code);
        }
    }
}
