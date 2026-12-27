using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Ai
{
    public class AiBridgeSecurityAndVersioningTests
    {
        private static (MyDmcDbContext Db, TenantContext TenantCtx, AiBridgeService Bridge, Mock<ITenantCapabilityService> Caps) CreateHarness(int tenantId = 10)
        {
            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(tenantId, $"t-{tenantId}", $"Tenant {tenantId}", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M11B_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tenantCtx);
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 500 });

            var hydrator = new Mock<ITenantSchemaPromptHydrator>();
            hydrator.Setup(h => h.BuildHydratedContextAsync(It.IsAny<int>(), default))
                .ReturnsAsync((int tid, System.Threading.CancellationToken _) => new TenantHydratedAiContext(
                    tid, "1.1.1.1.1.1", "tenant: 10", 12,
                    new[] { "Draft", "Confirmed" }, new[] { "Hotel", "Bus", "Guide" },
                    new[] { "EU-CENTRAL" }, "EUR", "Test Smart Agent"));

            var vectors = new Mock<ITenantVectorIndexService>();
            vectors.Setup(v => v.SearchAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<bool>(), default))
                .ReturnsAsync(new List<VectorSearchHit>());

            var kb = new Mock<IKnowledgeRetrievalService>();
            var caps = new Mock<ITenantCapabilityService>();
            caps.Setup(c => c.IsEnabledAsync(It.IsAny<int>(), AiBridgeController.BridgeCapabilityKey, It.IsAny<string?>(), default))
                .ReturnsAsync(true);

            var bridge = new AiBridgeService(db, tenantCtx, hydrator.Object, vectors.Object, kb.Object, cache);
            return (db, tenantCtx, bridge, caps);
        }

        [Fact]
        public async Task TC_M11B_01_ApiKey_Is_TenantBound_Hashed_And_Revocable()
        {
            var (db, _, bridge, _) = CreateHarness(10);
            var created = await bridge.CreateApiKeyAsync(10, "admin@t10.example", new CreateBridgeApiKeyRequest("GPT Key", RateLimitPerMinute: 2));

            Assert.StartsWith("mydmc_brg_", created.PlaintextKey);
            var stored = await db.AiBridgeApiKeys.FirstAsync(k => k.Id == created.Id);
            Assert.NotEqual(created.PlaintextKey, stored.KeyHashSha256);

            // Same tenant OK
            var okCheck = await bridge.ValidateApiKeyAsync(10, created.PlaintextKey, "bridge:kb:read");
            Assert.True(okCheck.IsValid);

            // Cross-tenant BLOCKED (403)
            var crossCheck = await bridge.ValidateApiKeyAsync(20, created.PlaintextKey, "bridge:kb:read");
            Assert.False(crossCheck.IsValid);
            Assert.Equal(403, crossCheck.StatusCode);

            // Rate limit triggers 429 on 3rd call (limit = 2/min)
            var second = await bridge.ValidateApiKeyAsync(10, created.PlaintextKey, "bridge:kb:read");
            Assert.True(second.IsValid);
            var third = await bridge.ValidateApiKeyAsync(10, created.PlaintextKey, "bridge:kb:read");
            Assert.False(third.IsValid);
            Assert.Equal(429, third.StatusCode);

            // Revocation blocks immediately (401)
            Assert.True(await bridge.RevokeApiKeyAsync(10, created.Id));
            var revoked = await bridge.ValidateApiKeyAsync(10, created.PlaintextKey, "bridge:kb:read");
            Assert.False(revoked.IsValid);
            Assert.Equal(401, revoked.StatusCode);
        }

        [Fact]
        public async Task TC_M11B_02_Bridge_Key_Cannot_Invoke_Human_Governance_Approve_Endpoint()
        {
            var (_, tCtx, bridge, caps) = CreateHarness(10);
            var controller = new AiBridgeController(bridge, tCtx, caps.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            controller.HttpContext.Items["IsBridgeApiKeyAuth"] = true;
            controller.HttpContext.Items["BridgeApiKeyRaw"] = "mydmc_brg_dummy";

            var result = await controller.ApproveProposal(1, new BridgeApproveProposalRequest(), default);
            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, obj.StatusCode);
        }

        [Fact]
        public async Task TC_M11B_03_OpenApi31_And_KbDigest_Stay_Under_Size_Budgets()
        {
            var (db, _, bridge, _) = CreateHarness(10);
            for (int i = 0; i < 30; i++)
            {
                db.AiKnowledgeItems.Add(new AiKnowledgeItem
                {
                    TenantId = 10, Category = "Governance", QuestionPattern = $"Rule {i}?",
                    Keywords = "rule, vat, tour", AnswerMarkdown = new string('A', 2000), IsActive = true
                });
            }
            await db.SaveChangesAsync();

            var oasJson = JsonSerializer.Serialize(bridge.BuildOpenApi31Spec("https://mydmc.ai"));
            Assert.True(oasJson.Length < 90_000);
            Assert.Contains("3.1.0", oasJson);

            var digestJson = JsonSerializer.Serialize(await bridge.GetKbDigestAsync(10, 1, 40, null));
            Assert.True(digestJson.Length < 85_000);
        }

        [Fact]
        public async Task TC_M11B_04_RealizedBenchmarks_Masks_PII_And_Payroll()
        {
            var (db, _, bridge, _) = CreateHarness(10);
            db.Users.Add(new User { TenantId = 10, Name = "SecretGuide", Email = "secret@example.com", Password = "pw", Role = "Guide" });
            db.Tours.Add(new Tour { TenantId = 10, TourCode = "T1", Destination = "Prague", Pax = 30, TotalFee = 15000m });
            await db.SaveChangesAsync();

            var json = JsonSerializer.Serialize(await bridge.GetRealizedBenchmarksAsync(10));
            Assert.Contains("PII_AND_PAYROLL_MASKED", json);
            Assert.DoesNotContain("secret@example.com", json);
            Assert.DoesNotContain("SecretGuide", json);
        }

        [Fact]
        public async Task TC_M11B_05_Proposal_Approve_Creates_Immutable_Version_And_Rollback_Restores()
        {
            var (db, _, bridge, _) = CreateHarness(10);
            var existing = new AiKnowledgeItem
            {
                TenantId = 10, Category = "Finance", QuestionPattern = "VAT rate?",
                Keywords = "vat", AnswerMarkdown = "Old VAT rule v1", IsActive = true
            };
            db.AiKnowledgeItems.Add(existing);
            await db.SaveChangesAsync();

            var prop = await bridge.CreateProposalAsync(10, "mydmc_brg_test", new BridgeCreateProposalRequest(
                "KB_UPDATE_SOP", "OUTDATED_IN_ERP", "vat-rule", existing.Id,
                "Update VAT Rule",
                JsonSerializer.Serialize(new { questionPattern = "VAT rate?", keywords = "vat", answerMarkdown = "New VAT rule v2", category = "Finance" }),
                "Updated regulation"));

            var approve = await bridge.ApproveProposalAsync(10, prop.Id, "admin@t10.example", new BridgeApproveProposalRequest("Looks good"));
            Assert.True(approve.Success);
            Assert.Equal(2, approve.VersionNumber);
            Assert.Equal("New VAT rule v2", (await db.AiKnowledgeItems.FindAsync(existing.Id))!.AnswerMarkdown);

            var rollback = await bridge.RollbackKbItemAsync(10, existing.Id, 1, "admin@t10.example");
            Assert.True(rollback.Success);
            Assert.Equal(3, rollback.RestoredVersion);
            Assert.Equal("Old VAT rule v1", rollback.Item!.AnswerMarkdown);
        }
    }
}
