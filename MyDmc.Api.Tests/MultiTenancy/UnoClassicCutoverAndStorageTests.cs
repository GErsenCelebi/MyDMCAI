using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MyDmc.Api.Data;
using MyDmc.Api.Data.Bootstrap;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class UnoClassicCutoverAndStorageTests
    {
        [Fact]
        public async Task UnoTenant001CutoverSeeder_Is_Idempotent_And_Seeds_Preset_V1()
        {
            var dbName = "Cutover_" + Guid.NewGuid().ToString("N");
            var tenantCtx = new TenantContext();
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;

            using var db = new MyDmcDbContext(opts, null, tenantCtx);
            var contentRoot = FindMyDmcApiRoot();

            // Run twice to prove strict idempotency
            var tid1 = await UnoTenant001CutoverSeeder.BackfillAndSeedAsync(db, tenantCtx, contentRoot, NullLogger.Instance);
            var tid2 = await UnoTenant001CutoverSeeder.BackfillAndSeedAsync(db, tenantCtx, contentRoot, NullLogger.Instance);

            Assert.Equal(1, tid1);
            Assert.Equal(1, tid2);

            Assert.Single(await db.PlatformTenants.ToListAsync());
            var tenant = await db.PlatformTenants.FirstAsync();
            Assert.Equal("uno-dmc", tenant.Slug);
            Assert.True(tenant.IsPrimaryDefault);
            Assert.True(tenant.LegacyStorageFallbackEnabled);

            var domains = await db.PlatformTenantDomains.Select(d => d.Hostname).ToListAsync();
            Assert.Contains("uno-dmc.cz", domains);
            Assert.Contains("site84253.siteasp.net", domains);

            var presets = await db.PlatformTenantConfigurations
                .Where(c => c.TenantId == 1 && c.ConfigDomain == "Preset" && c.Status == "Published")
                .ToListAsync();
            Assert.Single(presets);
            Assert.Contains("UnoClassicCompatibilityPreset", presets[0].PayloadJson);

            var pohoda = await db.FeatureFlags.FirstOrDefaultAsync(f => f.Key == "Accounting.PohodaXmlAdapter");
            Assert.NotNull(pohoda);
            Assert.True(pohoda!.IsEnabled);
        }

        [Fact]
        public async Task TenantStorageAdapter_Jails_Writes_Blocks_Traversal_And_Allows_Legacy_Fallback_Only_For_Uno()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "MyDmcStorageTest_" + Guid.NewGuid().ToString("N"));
            var wwwrootStorage = Path.Combine(tempRoot, "wwwroot", "Storage");
            var legacyFile = Path.Combine(wwwrootStorage, "PRJ-OLD", "TOUR-1", "Invoice", "legacy.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(legacyFile)!);
            await File.WriteAllBytesAsync(legacyFile, Encoding.UTF8.GetBytes("LEGACY-PDF"));

            try
            {
                var envMock = new Mock<IWebHostEnvironment>();
                envMock.SetupGet(e => e.ContentRootPath).Returns(tempRoot);
                envMock.SetupGet(e => e.WebRootPath).Returns(Path.Combine(tempRoot, "wwwroot"));

                var cfg = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["StorageSettings:TenantRootPath"] = Path.Combine(tempRoot, "App_Data", "Tenants"),
                        ["StorageSettings:LegacyRootPath"] = wwwrootStorage
                    })
                    .Build();

                // Tenant #1 (Uno DMC, LegacyStorageFallbackEnabled = true)
                var unoCtx = new TenantContext();
                unoCtx.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, legacyStorageFallbackEnabled: true);
                var unoStorage = new TenantStorageAdapter(unoCtx, envMock.Object, cfg);

                var written = await unoStorage.WriteFileAsync(
                    new[] { "PRJ-NEW", "TOUR-2", "Invoice", "new.pdf" },
                    Encoding.UTF8.GetBytes("NEW-UNO-PDF"));
                Assert.Contains(Path.Combine("App_Data", "Tenants", "uno-dmc"), written);
                Assert.True(File.Exists(written));

                // Legacy read succeeds for Tenant #1
                var foundLegacy = unoStorage.ResolveExistingFilePath("", "PRJ-OLD", "TOUR-1", "Invoice", "legacy.pdf");
                Assert.Equal(Path.GetFullPath(legacyFile), foundLegacy);

                // Path traversal blocked
                Assert.Throws<TenantSecurityException>(() =>
                    unoStorage.ResolveTenantWritePath("..", "nordic-dmc", "secret.pdf"));
                Assert.Throws<TenantSecurityException>(() =>
                    unoStorage.ResolveExistingFilePath("../../etc/passwd"));

                // Tenant #2 (Nordic DMC, LegacyStorageFallbackEnabled = false) CANNOT read UNO legacy file
                var nordicCtx = new TenantContext();
                nordicCtx.SetTenant(2, "nordic-dmc", "Nordic DMC", "Test", false, legacyStorageFallbackEnabled: false);
                var nordicStorage = new TenantStorageAdapter(nordicCtx, envMock.Object, cfg);

                var deniedLegacy = nordicStorage.ResolveExistingFilePath("", "PRJ-OLD", "TOUR-1", "Invoice", "legacy.pdf");
                Assert.Null(deniedLegacy);

                Assert.Throws<TenantSecurityException>(() =>
                    nordicStorage.ResolveExistingFilePath(written));
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static string FindMyDmcApiRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "MyDmc.Api");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "MyDmc.Api.csproj")))
                {
                    return candidate;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate MyDmc.Api root directory.");
        }
    }
}
