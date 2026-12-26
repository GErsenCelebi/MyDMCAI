using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantCapabilityMatrixPrecedenceTests
    {
        private static (MyDmcDbContext Db, TenantCapabilityService Svc) Build()
        {
            var tCtx = new TenantContext();
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase("Cap_" + Guid.NewGuid().ToString("N")).Options,
                null, tCtx);
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 200 });
            return (db, new TenantCapabilityService(db, cache, tCtx));
        }

        [Theory]
        [InlineData(false, true, "ForceOn", true, false)]
        [InlineData(false, true, "InheritPlan", true, false)]
        [InlineData(false, false, "ForceOff", true, false)]
        [InlineData(true, true, "InheritPlan", true, true)]
        [InlineData(true, false, "InheritPlan", true, false)]
        [InlineData(true, false, "ForceOn", true, true)]
        [InlineData(true, true, "ForceOff", true, false)]
        [InlineData(true, true, "ForceOn", false, false)]
        public void EvaluateFormula_Handles_All_8_Precedence_Combinations(
            bool killSwitch, bool planDefault, string ov, bool roleAllowed, bool expected)
        {
            var (_, svc) = Build();
            Assert.Equal(expected, svc.EvaluateFormula(killSwitch, planDefault, ov, roleAllowed));
        }

        [Fact]
        public async Task Quota_Check_Enforces_MaxUsers_And_MaxActiveToursPerYear()
        {
            var (db, svc) = Build();
            db.PlatformSubscriptionPlans.Add(new PlatformSubscriptionPlan
            {
                PlanKey = "Starter", DisplayName = "Starter", MaxUsers = 2, MaxActiveToursPerYear = 1,
                IncludedCapabilitiesJson = "[\"Core.JsonWorkflowStateMachine\"]"
            });
            db.PlatformTenants.Add(new PlatformTenant
            {
                Id = 10, Slug = "starter-dmc", DisplayName = "Starter DMC", PlanTier = "Starter", Status = "Active"
            });
            db.Users.AddRange(
                new User { TenantId = 10, Email = "u1@s.com", Password = "p", Role = "Administrator", IsActive = true },
                new User { TenantId = 10, Email = "u2@s.com", Password = "p", Role = "Manager", IsActive = true }
            );
            db.Tours.Add(new Tour { TenantId = 10, TourCode = "T-1", ArrivalDate = DateTime.UtcNow.AddDays(10), EndDate = DateTime.UtcNow.AddDays(15) });
            await db.SaveChangesAsync();

            var userQ = await svc.CheckQuotaAsync(10, "MaxUsers");
            Assert.False(userQ.Allowed);
            Assert.Equal(2, userQ.Current);
            Assert.Equal(2, userQ.Limit);
            Assert.Equal("Growth", userQ.UpgradePlan);

            var tourQ = await svc.CheckQuotaAsync(10, "MaxActiveToursPerYear");
            Assert.False(tourQ.Allowed);
            Assert.Equal(1, tourQ.Current);
            Assert.Equal(1, tourQ.Limit);
        }

        [Fact]
        public async Task GlobalKillSwitch_And_TenantOverride_Invalidate_Cache_Immediately()
        {
            var (db, svc) = Build();
            db.PlatformSubscriptionPlans.Add(new PlatformSubscriptionPlan
            {
                PlanKey = "Starter", DisplayName = "Starter", IncludedCapabilitiesJson = "[]"
            });
            db.PlatformGlobalCapabilityFlags.Add(new PlatformGlobalCapabilityFlag
            {
                CapabilityKey = "Finance.WhatIfScenarioSimulator", DisplayName = "What-If", GlobalKillSwitchEnabled = true
            });
            db.PlatformTenants.Add(new PlatformTenant { Id = 5, Slug = "demo", DisplayName = "Demo", PlanTier = "Starter", Status = "Active" });
            await db.SaveChangesAsync();

            Assert.False(await svc.IsEnabledAsync(5, "Finance.WhatIfScenarioSimulator"));

            db.PlatformTenantFeatureOverrides.Add(new PlatformTenantFeatureOverride
            {
                TenantId = 5, CapabilityKey = "Finance.WhatIfScenarioSimulator", OverrideState = "ForceOn"
            });
            await db.SaveChangesAsync();
            svc.InvalidateTenantCache(5);
            Assert.True(await svc.IsEnabledAsync(5, "Finance.WhatIfScenarioSimulator"));

            var g = await db.PlatformGlobalCapabilityFlags.FirstAsync();
            g.GlobalKillSwitchEnabled = false;
            await db.SaveChangesAsync();
            svc.InvalidateAllCaches();
            Assert.False(await svc.IsEnabledAsync(5, "Finance.WhatIfScenarioSimulator"));
        }
    }
}
