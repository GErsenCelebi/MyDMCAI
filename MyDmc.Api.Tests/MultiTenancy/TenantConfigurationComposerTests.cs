using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantConfigurationComposerTests
    {
        private static (MyDmcDbContext Db, TenantConfigurationComposer Composer) Build()
        {
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase("Cfg_" + Guid.NewGuid().ToString("N")).Options,
                null, new TenantContext());
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 200 });

            var repoRoot = FindApiRoot();
            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.ContentRootPath).Returns(repoRoot);
            return (db, new TenantConfigurationComposer(db, cache, envMock.Object));
        }

        [Fact]
        public void Rfc7396_MergePatch_Merges_Recursively_And_Deletes_Null_Keys()
        {
            var (_, composer) = Build();
            var target = JsonNode.Parse("{\"a\":1,\"nested\":{\"x\":10,\"y\":20},\"arr\":[1,2]}")!.AsObject();
            var patch = JsonNode.Parse("{\"nested\":{\"y\":null,\"z\":30},\"arr\":[9]}")!.AsObject();

            var merged = composer.ApplyRfc7396MergePatch(target, patch);
            Assert.Equal(1, merged["a"]!.GetValue<int>());
            Assert.Equal(10, merged["nested"]!["x"]!.GetValue<int>());
            Assert.Null(merged["nested"]!["y"]);
            Assert.Equal(30, merged["nested"]!["z"]!.GetValue<int>());
            Assert.Equal(9, merged["arr"]![0]!.GetValue<int>());
        }

        [Fact]
        public async Task Publish_And_Rollback_Affect_Only_Target_Tenant_With_Zero_Sibling_Impact()
        {
            var (db, composer) = Build();
            db.PlatformTenants.AddRange(
                new PlatformTenant { Id = 1, Slug = "uno-dmc", DisplayName = "Uno DMC", Status = "Active" },
                new PlatformTenant { Id = 2, Slug = "nordic-dmc", DisplayName = "Nordic DMC", Status = "Active" }
            );
            await db.SaveChangesAsync();

            var v1Draft = await composer.SaveDraftAsync(2, "Itinerary", "{\"freeTourLeaderRatio\":15}", "admin@nordic.co.uk");
            await composer.PublishDraftAsync(2, "Itinerary", v1Draft.Version, "admin@nordic.co.uk");

            var effT2v1 = await composer.GetEffectiveConfigAsync(2, "Itinerary");
            var effT1 = await composer.GetEffectiveConfigAsync(1, "Itinerary");
            Assert.Contains("\"freeTourLeaderRatio\":15", effT2v1.EffectiveJson);
            Assert.Contains("\"freeTourLeaderRatio\":25", effT1.EffectiveJson); // Unchanged sibling!

            var v2Draft = await composer.SaveDraftAsync(2, "Itinerary", "{\"freeTourLeaderRatio\":40}", "admin@nordic.co.uk");
            await composer.PublishDraftAsync(2, "Itinerary", v2Draft.Version, "admin@nordic.co.uk");
            var effT2v2 = await composer.GetEffectiveConfigAsync(2, "Itinerary");
            Assert.Contains("\"freeTourLeaderRatio\":40", effT2v2.EffectiveJson);

            var diff = await composer.DiffVersionsAsync(2, "Itinerary", v1Draft.Version, v2Draft.Version);
            Assert.Contains(diff.Changes, c => c.Path == "freeTourLeaderRatio" && c.ChangeType == "Modified");

            await composer.RollbackToVersionAsync(2, "Itinerary", v1Draft.Version, "admin@nordic.co.uk");
            var effRolledBack = await composer.GetEffectiveConfigAsync(2, "Itinerary");
            Assert.Contains("\"freeTourLeaderRatio\":15", effRolledBack.EffectiveJson);
        }

        private static string FindApiRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var c = Path.Combine(dir.FullName, "MyDmc.Api");
                if (Directory.Exists(c)) return c;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("MyDmc.Api root not found.");
        }
    }
}
