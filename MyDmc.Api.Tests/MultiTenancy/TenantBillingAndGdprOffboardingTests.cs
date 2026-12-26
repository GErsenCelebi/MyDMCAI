using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Moq;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantBillingAndGdprOffboardingTests
    {
        [Fact]
        public async Task BillingWebhook_Is_Idempotent_ExportZip_Isolates_Tenant_And_GdprOffboard_Preserves_Siblings()
        {
            var tc = new TenantContext();
            tc.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, true);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase($"m8_{Guid.NewGuid():N}").Options,
                null, tc);
            var env = new Mock<IWebHostEnvironment>();
            env.SetupGet(e => e.ContentRootPath).Returns(Path.GetTempPath());
            var svc = new TenantBillingAndPortabilityService(db, tc, env.Object);

            db.PlatformTenants.AddRange(
                new PlatformTenant { Id = 1, Slug = "uno-dmc", DisplayName = "Uno DMC", PlanTier = "Enterprise", IsPrimaryDefault = true },
                new PlatformTenant { Id = 3, Slug = "iberia-dmc", DisplayName = "Iberia DMC", PlanTier = "Starter", IsPrimaryDefault = false });
            db.PlatformSubscriptionPlans.Add(new PlatformSubscriptionPlan { PlanKey = "Growth", DisplayName = "Growth", MonthlyPriceEur = 399m, MaxUsers = 25, MaxActiveToursPerYear = 300, MaxStorageGb = 50, MonthlyAiTokens = 3_000_000 });
            db.Clients.Add(new Client { Id = 1, TenantId = 1, Name = "UNO_CLIENT" });
            db.Clients.Add(new Client { Id = 2, TenantId = 3, Name = "IBERIA_CLIENT" });
            await db.SaveChangesAsync();

            var r1 = await svc.ProcessWebhookAsync(new BillingWebhookRequest("evt_123", "invoice.paid", 3, "Growth"));
            Assert.True(r1.Success);
            Assert.False(r1.DuplicateIgnored);

            var r2 = await svc.ProcessWebhookAsync(new BillingWebhookRequest("evt_123", "invoice.paid", 3, "Growth"));
            Assert.True(r2.Success);
            Assert.True(r2.DuplicateIgnored);
            Assert.Equal(1, await db.PlatformBillingInvoices.IgnoreQueryFilters().CountAsync(i => i.TenantId == 3));

            tc.SetTenant(3, "iberia-dmc", "Iberia DMC", "Test", false, false);
            var zipBytes = await svc.BuildPortabilityZipAsync(3);
            using (var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
            {
                var clientsEntry = zip.GetEntry("data/clients.json");
                Assert.NotNull(clientsEntry);
                using var sr = new StreamReader(clientsEntry!.Open());
                var text = await sr.ReadToEndAsync();
                Assert.Contains("IBERIA_CLIENT", text);
                Assert.DoesNotContain("UNO_CLIENT", text);
            }

            tc.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, true);
            var off = await svc.OffboardTenantGdprAsync(3, "superadmin@mydmc.ai", "GDPR Art. 17 erasure request");
            Assert.True(off.Success);
            Assert.True(off.SecretsShredded);
            Assert.Null(await db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == 3));
            Assert.NotNull(await db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == 1));
            Assert.Equal(1, await db.Clients.IgnoreQueryFilters().CountAsync(c => c.TenantId == 1));
        }
    }
}
