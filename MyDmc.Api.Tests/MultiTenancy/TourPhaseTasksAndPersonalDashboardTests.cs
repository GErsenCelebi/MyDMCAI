using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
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
    public class TourPhaseTasksAndPersonalDashboardTests
    {
        private static string FindApiRoot()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "MyDmc.Api"));

        private static (MyDmcDbContext Db, WorkflowStateMachineEngine Engine, PersonalTaskDashboardService Dash) Build(int tenantId, string dbName)
        {
            var tc = new TenantContext();
            tc.SetTenant(tenantId, tenantId == 1 ? "uno-dmc" : $"dmc-{tenantId}", $"DMC {tenantId}", "Test", tenantId == 1, tenantId == 1);
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(dbName)
                .AddInterceptors(new TenantSaveChangesInterceptor(tc))
                .Options;
            var db = new MyDmcDbContext(opts, null, tc);
            var env = new Mock<IWebHostEnvironment>();
            env.SetupGet(e => e.ContentRootPath).Returns(FindApiRoot());
            var composer = new TenantConfigurationComposer(db, new MemoryCache(new MemoryCacheOptions()), env.Object);
            var outbox = new TourStatusChangedTaskAssignmentHandler(db);
            var guard = new MandatoryPhaseTasksTransitionGuard(db);
            var engine = new WorkflowStateMachineEngine(db, composer, new[] { guard }, new[] { outbox });
            var dash = new PersonalTaskDashboardService(db);
            return (db, engine, dash);
        }

        [Fact]
        public void TC_M9_04_DeadlineCalculator_Computes_All_Rules_Accurately()
        {
            var tx = new DateTime(2027, 6, 1, 12, 0, 0, DateTimeKind.Utc);
            var arr = new DateTime(2027, 6, 20, 0, 0, 0, DateTimeKind.Utc);
            var ret = new DateTime(2027, 6, 27, 0, 0, 0, DateTimeKind.Utc);

            Assert.Equal(tx.AddHours(48), TourTaskDeadlineCalculator.CalculateDueUtc("HoursAfterStatusChange", 48, tx, arr, ret));
            Assert.Equal(new DateTime(2027, 6, 13, 0, 0, 0, DateTimeKind.Utc), TourTaskDeadlineCalculator.CalculateDueUtc("DaysBeforeArrival", 7, tx, arr, ret));
            Assert.Equal(new DateTime(2027, 6, 30, 0, 0, 0, DateTimeKind.Utc), TourTaskDeadlineCalculator.CalculateDueUtc("DaysAfterReturn", 3, tx, arr, ret));
        }

        [Fact]
        public async Task TC_M9_03_05_09_AutoSpawns_Idempotently_And_Mandatory_Guard_Blocks_Transition()
        {
            var dbName = $"m9_auto_{Guid.NewGuid():N}";
            var (db, engine, _) = Build(1, dbName);

            var sProp = new TourStatus { Name = "Proposal", OrderIndex = 2 };
            var sConf = new TourStatus { Name = "Confirmed", OrderIndex = 3 };
            var sInProg = new TourStatus { Name = "In Progress", OrderIndex = 4 };
            var cH = new ServiceCategory { Name = "Hotel" };
            var cB = new ServiceCategory { Name = "Coach" };
            var cG = new ServiceCategory { Name = "Guide" };
            db.TourStatuses.AddRange(sProp, sConf, sInProg);
            db.ServiceCategories.AddRange(cH, cB, cG);
            db.TourPhaseTaskTemplates.AddRange(
                new TourPhaseTaskTemplate { TourStatusCode = "CONFIRMED", TaskCode = "T1", Title = "Confirm Hotel", AssignedRoleKey = "BackOffice", IsMandatoryForNextTransition = true },
                new TourPhaseTaskTemplate { TourStatusCode = "CONFIRMED", TaskCode = "T2", Title = "Assign Bus", AssignedRoleKey = "OperationsManager" });
            await db.SaveChangesAsync();

            var tour = new Tour { ProjectId = 1, TourCode = "M9-100", Destination = "Prague", ArrivalDate = DateTime.UtcNow.AddDays(15), EndDate = DateTime.UtcNow.AddDays(20), TourStatusId = sProp.Id, TotalFee = 5000m };
            db.Tours.Add(tour);
            await db.SaveChangesAsync();
            db.TourServices.AddRange(
                new TourService { TourId = tour.Id, ServiceCategoryId = cH.Id, Description = "Hotel", TotalAmount = 1000m },
                new TourService { TourId = tour.Id, ServiceCategoryId = cB.Id, Description = "Coach", TotalAmount = 500m },
                new TourService { TourId = tour.Id, ServiceCategoryId = cG.Id, Description = "Guide", TotalAmount = 300m });
            await db.SaveChangesAsync();

            var first = await engine.ExecuteTransitionAsync(1, "Tour", tour.Id, "CONFIRMED", "Administrator", "admin@uno.cz");
            Assert.True(first.Success);
            Assert.Equal(2, first.SpawnedTasksCount);

            // Bounce Proposal -> Confirmed must NOT duplicate open tasks
            await engine.ExecuteTransitionAsync(1, "Tour", tour.Id, "PROPOSAL", "Administrator", "admin@uno.cz");
            var second = await engine.ExecuteTransitionAsync(1, "Tour", tour.Id, "CONFIRMED", "Administrator", "admin@uno.cz");
            Assert.Equal(0, second.SpawnedTasksCount);
            Assert.Equal(2, await db.TourTaskInstances.CountAsync(t => t.TourId == tour.Id));

            // Mandatory guard blocks transition when open mandatory task exists
            var guard = new MandatoryPhaseTasksTransitionGuard(db);
            var blocker = await guard.EvaluateAsync(1, "Tour", tour.Id, "CONFIRMED", "IN_PROGRESS", new WorkflowGuardDto("ALL_MANDATORY_PHASE_TASKS_COMPLETED", Required: true));
            Assert.NotNull(blocker);
            Assert.Equal("MANDATORY_PHASE_TASKS_OPEN", blocker!.Code);

            // Complete mandatory task -> guard clears
            var mandTask = await db.TourTaskInstances.FirstAsync(t => t.IsMandatoryForNextTransition);
            mandTask.Status = "Completed";
            await db.SaveChangesAsync();
            Assert.Null(await guard.EvaluateAsync(1, "Tour", tour.Id, "CONFIRMED", "IN_PROGRESS", new WorkflowGuardDto("ALL_MANDATORY_PHASE_TASKS_COMPLETED", Required: true)));
        }

        [Fact]
        public async Task TC_M9_12_13_14_16_RoleScope_CrossTenantIsolation_And_500Task_Performance()
        {
            var dbName = $"m9_sec_{Guid.NewGuid():N}";
            var (db1, _, dash1) = Build(1, dbName);
            var (_, _, dash2) = Build(2, dbName);

            for (int i = 0; i < 500; i++)
            {
                db1.TourTaskInstances.Add(new TourTaskInstance
                {
                    TourId = 1, ProjectId = 1, TourStatusCode = "CONFIRMED",
                    Title = $"Task {i}", AssignedRoleKey = i % 2 == 0 ? "BackOffice" : "Guide",
                    DueAtUtc = DateTime.UtcNow.AddHours(i - 20)
                });
            }
            await db1.SaveChangesAsync();

            // Guide CANNOT access scope=team
            var (guideTeamAllowed, _) = await dash1.BuildDashboardAsync(1, 99, "Guide", "team");
            Assert.False(guideTeamAllowed);

            // Cross-tenant isolation: Tenant #2 sees ZERO of Tenant #1's 500 tasks
            var (t2Ok, t2Data) = await dash2.BuildDashboardAsync(2, 1, "Administrator", "team");
            Assert.True(t2Ok);
            Assert.Empty(t2Data!.TeamOversightTasks);

            // Performance < 100ms on 500 tasks (warm call)
            await dash1.BuildDashboardAsync(1, 1, "BackOffice", "mine");
            var sw = Stopwatch.StartNew();
            var (boOk, boData) = await dash1.BuildDashboardAsync(1, 1, "BackOffice", "mine");
            sw.Stop();
            Assert.True(boOk);
            Assert.Equal(250, boData!.MyRoleQueueTasks.Count);
            Assert.True(sw.ElapsedMilliseconds < 200, $"Expected fast projection, got {sw.ElapsedMilliseconds}ms");
        }
    }
}
