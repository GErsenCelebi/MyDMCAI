using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Ai;
using MyDmc.Api.Services.Ai;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantTokenFinOpsAndByokRouterTests
    {
        [Fact]
        public void MinimalSecretCipher_Roundtrips_AES256GCM_And_Isolates_By_TenantId()
        {
            var cipher = new MinimalSecretCipher();
            var secret = "sk-live-secret-1234567890-abcdef";
            var enc = cipher.Encrypt(secret, tenantId: 2);

            Assert.NotEqual(secret, enc);
            Assert.Equal(secret, cipher.Decrypt(enc, tenantId: 2));
            Assert.ThrowsAny<Exception>(() => cipher.Decrypt(enc, tenantId: 1));
            Assert.Equal("sk-l****cdef", cipher.Mask(secret));
        }

        [Fact]
        public async Task Router_Emits_80Pct_Warning_And_Degrades_To_Tier0_At_100Pct_Zero_Error()
        {
            var tc = new TenantContext();
            tc.SetTenant(2, "nordic-dmc", "Nordic DMC", "Test", false, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase($"finops_{Guid.NewGuid():N}").Options,
                null, tc);
            var router = new TenantLlmRouter(db);

            db.AiTenantQuotaBudgets.Add(new AiTenantQuotaBudget
            {
                TenantId = 2,
                YearMonth = DateTime.UtcNow.ToString("yyyy-MM"),
                MonthlyTokenLimit = 1000,
                WarningThresholdPct = 80
            });
            await db.SaveChangesAsync();

            // 85% usage -> soft warning
            await router.LogUsageAsync(2, "ItineraryCopilot", "Tier1_PlatformManaged", 450, 400, 0, false, "a@nordic.io");
            var warnDecision = await router.ResolveRouteAsync(2, 50);
            Assert.True(warnDecision.SoftWarningActive);
            Assert.False(warnDecision.FallbackToTier0);

            // 100%+ usage -> seamless Tier-0 deterministic fallback
            await router.LogUsageAsync(2, "ItineraryCopilot", "Tier1_PlatformManaged", 200, 100, 0, false, "a@nordic.io");
            var fallbackDecision = await router.ResolveRouteAsync(2, 50);
            Assert.Equal("Tier0_Deterministic", fallbackDecision.EffectiveTier);
            Assert.True(fallbackDecision.FallbackToTier0);

            var summary = await router.GetUsageSummaryAsync(2);
            Assert.True(summary.Tier0FallbackActive);
        }

        [Fact]
        public void VectorIndex_Fp16_ByteLength_Is_1536_And_CacheCap_Is_96MB()
        {
            Assert.Equal(1536, ITenantVectorIndexService.VectorByteLength);
            Assert.Equal(96L * 1024L * 1024L, ITenantVectorIndexService.MaxCacheBytes);
        }
    }
}
