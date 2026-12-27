using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Ai;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Ai
{
    public sealed record CreateBridgeApiKeyRequest(
        string Name,
        List<string>? Scopes = null,
        int RateLimitPerMinute = 60,
        DateTime? ExpiresAtUtc = null);

    public sealed record BridgeApiKeyCreatedResult(
        int Id,
        string Name,
        string KeyPrefix,
        string PlaintextKey,
        IReadOnlyList<string> Scopes,
        int RateLimitPerMinute,
        DateTime? ExpiresAtUtc,
        DateTime CreatedAtUtc);

    public sealed record BridgeApiKeySummary(
        int Id,
        string Name,
        string KeyPrefix,
        IReadOnlyList<string> Scopes,
        int RateLimitPerMinute,
        DateTime? ExpiresAtUtc,
        bool IsRevoked,
        DateTime? RevokedAtUtc,
        DateTime? LastUsedAtUtc,
        string CreatedByEmail,
        DateTime CreatedAtUtc);

    public sealed record BridgeKeyValidationResult(
        bool IsValid,
        int StatusCode,
        string? ErrorCode,
        string? ErrorMessage,
        AiBridgeApiKey? KeyEntity,
        IReadOnlyList<string> Scopes);

    public sealed record BridgeCompareRuleItem(
        string Key,
        string Topic,
        string ExpectedSummary,
        string? Category = null);

    public sealed record BridgeCompareRulesRequest(List<BridgeCompareRuleItem> Rules);

    public sealed record BridgeCompareRuleResultItem(
        string Key,
        string Topic,
        string Classification, // ALIGNED | MISSING_IN_ERP | OUTDATED_IN_ERP | CONFLICTING | ERP_HAS_NEWER_REALITY
        int? MatchedKnowledgeItemId,
        string? CurrentErpSnippet,
        string Rationale);

    public sealed record BridgeEvaluateRequest(
        string Domain,
        string Prompt,
        List<string>? ExpectedKeywords = null);

    public sealed record BridgeCreateProposalRequest(
        string ProposalType,
        string Classification,
        string? TargetEntityKey,
        int? TargetKnowledgeItemId,
        string Title,
        string? ProposedContentJson,
        string? ExternalRationale);

    public sealed record BridgeApproveProposalRequest(
        string? ReviewNote = null,
        string? EditedProposedContentJson = null);

    public sealed record BridgeRejectProposalRequest(string ReviewNote);

    public interface IAiBridgeService
    {
        Task<BridgeApiKeyCreatedResult> CreateApiKeyAsync(int tenantId, string actorEmail, CreateBridgeApiKeyRequest req, CancellationToken ct = default);
        Task<List<BridgeApiKeySummary>> ListApiKeysAsync(int tenantId, CancellationToken ct = default);
        Task<bool> RevokeApiKeyAsync(int tenantId, int keyId, CancellationToken ct = default);
        Task<BridgeKeyValidationResult> ValidateApiKeyAsync(int expectedTenantId, string rawKey, string? requiredScope, CancellationToken ct = default);
        object BuildOpenApi31Spec(string baseUrl);
        Task<object> GetTenantCapabilitiesAsync(int tenantId, CancellationToken ct = default);
        Task<object> GetKbDigestAsync(int tenantId, int page, int pageSize, string? category, CancellationToken ct = default);
        Task<object> SearchKbAsync(int tenantId, string query, string? namespaceName, int topK, bool includePlatformShared, CancellationToken ct = default);
        Task<List<BridgeCompareRuleResultItem>> CompareRulesAsync(int tenantId, BridgeCompareRulesRequest req, CancellationToken ct = default);
        Task<object> GetRealizedBenchmarksAsync(int tenantId, CancellationToken ct = default);
        Task<AiBridgeEvaluationRun> EvaluateAgentAsync(int tenantId, string actor, BridgeEvaluateRequest req, CancellationToken ct = default);
        Task<List<AiBridgeEvaluationRun>> RunBenchmarkSuiteAsync(int tenantId, string actor, CancellationToken ct = default);
        Task<List<AiBridgeEvaluationRun>> ListEvaluationRunsAsync(int tenantId, int take = 30, CancellationToken ct = default);
        Task<AiBridgeProposal> CreateProposalAsync(int tenantId, string submittedByKeyPrefix, BridgeCreateProposalRequest req, CancellationToken ct = default);
        Task<List<AiBridgeProposal>> ListProposalsAsync(int tenantId, string? status, CancellationToken ct = default);
        Task<object> GetProposalFeedbackAsync(int tenantId, int take = 30, CancellationToken ct = default);
        Task<(bool Success, string? Error, AiBridgeProposal? Proposal, int? VersionNumber)> ApproveProposalAsync(int tenantId, int proposalId, string reviewerEmail, BridgeApproveProposalRequest req, CancellationToken ct = default);
        Task<(bool Success, string? Error, AiBridgeProposal? Proposal)> RejectProposalAsync(int tenantId, int proposalId, string reviewerEmail, BridgeRejectProposalRequest req, CancellationToken ct = default);
        Task<List<AiKnowledgeItemVersion>> ListKbVersionsAsync(int tenantId, int knowledgeItemId, CancellationToken ct = default);
        Task<(bool Success, string? Error, AiKnowledgeItem? Item, int? RestoredVersion)> RollbackKbItemAsync(int tenantId, int knowledgeItemId, int targetVersion, string reviewerEmail, CancellationToken ct = default);
    }

    /// <summary>
    /// Sprint M11 (#72, #73 — Track B): @Enterprise-DAI Tenant-Bound ChatGPT Bi-Directional REST &amp; Governance Bridge.
    /// Enforces SHA-256 tenant-bound API keys, sliding-window rate limits, PII/Payroll masking,
    /// dry-run mutual evaluation, staged human-in-the-loop proposals, and immutable KB versioning/rollback.
    /// </summary>
    public class AiBridgeService : IAiBridgeService
    {
        public static readonly string[] DefaultScopes = new[]
        {
            "bridge:capabilities:read",
            "bridge:kb:read",
            "bridge:kb:propose",
            "bridge:agent:evaluate",
            "bridge:insights:read"
        };

        private const int MaxDigestPayloadBytes = 82_000;
        private static readonly Regex StripEmailRegex = new(@"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}", RegexOptions.Compiled);

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantSchemaPromptHydrator _hydrator;
        private readonly ITenantVectorIndexService _vectors;
        private readonly IKnowledgeRetrievalService _knowledge;
        private readonly IMemoryCache _cache;
        private readonly ILogger<AiBridgeService>? _logger;

        public AiBridgeService(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantSchemaPromptHydrator hydrator,
            ITenantVectorIndexService vectors,
            IKnowledgeRetrievalService knowledge,
            IMemoryCache cache,
            ILogger<AiBridgeService>? logger = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _hydrator = hydrator;
            _vectors = vectors;
            _knowledge = knowledge;
            _cache = cache;
            _logger = logger;
        }

        public static string HashSha256(string input)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string GenerateRawBridgeKey()
        {
            var bytes = RandomNumberGenerator.GetBytes(24);
            var token = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            return $"mydmc_brg_{token}";
        }

        private static List<string> ParseScopes(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return DefaultScopes.ToList();
            try
            {
                var list = JsonSerializer.Deserialize<List<string>>(json);
                return list != null && list.Count > 0 ? list : DefaultScopes.ToList();
            }
            catch
            {
                return DefaultScopes.ToList();
            }
        }

        public async Task<BridgeApiKeyCreatedResult> CreateApiKeyAsync(
            int tenantId,
            string actorEmail,
            CreateBridgeApiKeyRequest req,
            CancellationToken ct = default)
        {
            var rawKey = GenerateRawBridgeKey();
            var prefix = rawKey.Length >= 18 ? rawKey[..18] : rawKey;
            var scopes = (req.Scopes != null && req.Scopes.Count > 0
                    ? req.Scopes.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : DefaultScopes.ToList());

            var entity = new AiBridgeApiKey
            {
                TenantId = tenantId,
                Name = string.IsNullOrWhiteSpace(req.Name) ? "ChatGPT Bridge Key" : req.Name.Trim(),
                KeyPrefix = prefix,
                KeyHashSha256 = HashSha256(rawKey),
                ScopesJson = JsonSerializer.Serialize(scopes),
                RateLimitPerMinute = Math.Clamp(req.RateLimitPerMinute <= 0 ? 60 : req.RateLimitPerMinute, 1, 600),
                ExpiresAtUtc = req.ExpiresAtUtc,
                IsRevoked = false,
                CreatedByEmail = string.IsNullOrWhiteSpace(actorEmail) ? "admin" : actorEmail.Trim(),
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.AiBridgeApiKeys.Add(entity);
            await _db.SaveChangesAsync(ct);

            return new BridgeApiKeyCreatedResult(
                entity.Id,
                entity.Name,
                entity.KeyPrefix,
                rawKey,
                scopes,
                entity.RateLimitPerMinute,
                entity.ExpiresAtUtc,
                entity.CreatedAtUtc);
        }

        public async Task<List<BridgeApiKeySummary>> ListApiKeysAsync(int tenantId, CancellationToken ct = default)
        {
            var rows = await _db.AiBridgeApiKeys.AsNoTracking()
                .Where(k => k.TenantId == tenantId)
                .OrderByDescending(k => k.CreatedAtUtc)
                .ToListAsync(ct);

            return rows.Select(k => new BridgeApiKeySummary(
                k.Id,
                k.Name,
                k.KeyPrefix,
                ParseScopes(k.ScopesJson),
                k.RateLimitPerMinute,
                k.ExpiresAtUtc,
                k.IsRevoked,
                k.RevokedAtUtc,
                k.LastUsedAtUtc,
                k.CreatedByEmail,
                k.CreatedAtUtc)).ToList();
        }

        public async Task<bool> RevokeApiKeyAsync(int tenantId, int keyId, CancellationToken ct = default)
        {
            var row = await _db.AiBridgeApiKeys
                .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.Id == keyId, ct);
            if (row == null) return false;
            row.IsRevoked = true;
            row.RevokedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return true;
        }

        public async Task<BridgeKeyValidationResult> ValidateApiKeyAsync(
            int expectedTenantId,
            string rawKey,
            string? requiredScope,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(rawKey) || !rawKey.StartsWith("mydmc_brg_", StringComparison.OrdinalIgnoreCase))
            {
                return new BridgeKeyValidationResult(false, 401, "InvalidBridgeKey", "Malformed bridge API key.", null, Array.Empty<string>());
            }

            var hash = HashSha256(rawKey.Trim());
            AiBridgeApiKey? keyEntity;
            using (_tenantContext.BeginSuperAdminBypassScope("bridge-key-lookup"))
            {
                keyEntity = await _db.AiBridgeApiKeys.FirstOrDefaultAsync(k => k.KeyHashSha256 == hash, ct);
            }

            if (keyEntity == null)
            {
                return new BridgeKeyValidationResult(false, 401, "InvalidBridgeKey", "Bridge API key not recognized.", null, Array.Empty<string>());
            }

            if (keyEntity.TenantId != expectedTenantId)
            {
                _logger?.LogWarning("Cross-tenant AI bridge key attempt: keyTenant={KeyTenant}, requestTenant={ReqTenant}, keyPrefix={Prefix}",
                    keyEntity.TenantId, expectedTenantId, keyEntity.KeyPrefix);
                return new BridgeKeyValidationResult(false, 403, "CrossTenantForbidden", "Bridge API key is bound to a different tenant.", null, Array.Empty<string>());
            }

            if (keyEntity.IsRevoked)
            {
                return new BridgeKeyValidationResult(false, 401, "RevokedBridgeKey", "Bridge API key has been revoked.", null, Array.Empty<string>());
            }

            if (keyEntity.ExpiresAtUtc.HasValue && keyEntity.ExpiresAtUtc.Value <= DateTime.UtcNow)
            {
                return new BridgeKeyValidationResult(false, 401, "ExpiredBridgeKey", "Bridge API key has expired.", null, Array.Empty<string>());
            }

            // Sliding 1-minute window rate limiter using bounded IMemoryCache (Size = 1)
            var bucket = DateTime.UtcNow.ToString("yyyyMMddHHmm");
            var rlCacheKey = $"brg_rl:{keyEntity.Id}:{bucket}";
            var currentHits = _cache.TryGetValue(rlCacheKey, out int existing) ? existing : 0;
            var limit = Math.Max(1, keyEntity.RateLimitPerMinute);
            if (currentHits >= limit)
            {
                return new BridgeKeyValidationResult(false, 429, "RateLimitExceeded", $"Bridge API key rate limit ({limit}/min) exceeded.", keyEntity, Array.Empty<string>());
            }
            _cache.Set(rlCacheKey, currentHits + 1, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2),
                Size = 1
            });

            var scopes = ParseScopes(keyEntity.ScopesJson);
            if (!string.IsNullOrWhiteSpace(requiredScope) &&
                !scopes.Contains(requiredScope, StringComparer.OrdinalIgnoreCase) &&
                !scopes.Contains("bridge:*", StringComparer.OrdinalIgnoreCase))
            {
                return new BridgeKeyValidationResult(false, 403, "InsufficientScope", $"Bridge API key is missing required scope '{requiredScope}'.", keyEntity, scopes);
            }

            keyEntity.LastUsedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return new BridgeKeyValidationResult(true, 200, null, null, keyEntity, scopes);
        }

        public object BuildOpenApi31Spec(string baseUrl)
        {
            var serverUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://mydmc.ai" : baseUrl.TrimEnd('/');
            return new
            {
                openapi = "3.1.0",
                info = new
                {
                    title = "MyDMC.AI Tenant Bi-Directional AI Bridge",
                    version = "1.0.0",
                    description = "Tenant-bound REST bridge for read-only introspection, mutual rule auditing, dry-run evaluation, and staged human-in-the-loop KB/overlay proposals. Direct writes are forbidden."
                },
                servers = new[] { new { url = serverUrl } },
                components = new
                {
                    securitySchemes = new
                    {
                        bridgeBearer = new
                        {
                            type = "http",
                            scheme = "bearer",
                            bearerFormat = "mydmc_brg_..."
                        }
                    }
                },
                security = new[] { new Dictionary<string, string[]> { ["bridgeBearer"] = Array.Empty<string>() } },
                paths = new Dictionary<string, object>
                {
                    ["/api/ai-bridge/capabilities"] = new
                    {
                        get = new
                        {
                            operationId = "getCapabilities",
                            summary = "List live tenant skills, statuses, service categories, and corridors",
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Tenant capability snapshot" } }
                        }
                    },
                    ["/api/ai-bridge/kb/digest"] = new
                    {
                        get = new
                        {
                            operationId = "getKbDigest",
                            summary = "Paginated tenant KB digest (strictly < 85 KB per page)",
                            parameters = new object[]
                            {
                                new { name = "page", @in = "query", schema = new { type = "integer", @default = 1 } },
                                new { name = "pageSize", @in = "query", schema = new { type = "integer", @default = 20, maximum = 40 } },
                                new { name = "category", @in = "query", schema = new { type = "string" } }
                            },
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Paginated KB digest" } }
                        }
                    },
                    ["/api/ai-bridge/kb/search"] = new
                    {
                        post = new
                        {
                            operationId = "searchKb",
                            summary = "Semantic & keyword search across tenant KB and shared platform knowledge",
                            requestBody = new
                            {
                                required = true,
                                content = new Dictionary<string, object>
                                {
                                    ["application/json"] = new { schema = new { type = "object", required = new[] { "query" }, properties = new { query = new { type = "string" }, topK = new { type = "integer", @default = 5 } } } }
                                }
                            },
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Matched KB excerpts" } }
                        }
                    },
                    ["/api/ai-bridge/compare-rules"] = new
                    {
                        post = new
                        {
                            operationId = "compareRules",
                            summary = "5-way rule alignment check (ALIGNED, MISSING_IN_ERP, OUTDATED_IN_ERP, CONFLICTING, ERP_HAS_NEWER_REALITY)",
                            requestBody = new
                            {
                                required = true,
                                content = new Dictionary<string, object>
                                {
                                    ["application/json"] = new { schema = new { type = "object", required = new[] { "rules" }, properties = new { rules = new { type = "array", items = new { type = "object" } } } } }
                                }
                            },
                            responses = new Dictionary<string, object> { ["200"] = new { description = "5-way comparison result" } }
                        }
                    },
                    ["/api/ai-bridge/insights/realized-benchmarks"] = new
                    {
                        get = new
                        {
                            operationId = "getRealizedBenchmarks",
                            summary = "PII- and payroll-masked operational aggregates",
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Anonymized aggregate KPIs" } }
                        }
                    },
                    ["/api/ai-bridge/agent/evaluate"] = new
                    {
                        post = new
                        {
                            operationId = "evaluateAgent",
                            summary = "Read-only dry-run evaluation of tenant smart agent",
                            requestBody = new
                            {
                                required = true,
                                content = new Dictionary<string, object>
                                {
                                    ["application/json"] = new { schema = new { type = "object", required = new[] { "domain", "prompt" }, properties = new { domain = new { type = "string" }, prompt = new { type = "string" }, expectedKeywords = new { type = "array", items = new { type = "string" } } } } }
                                }
                            },
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Dry-run evaluation scorecard" } }
                        }
                    },
                    ["/api/ai-bridge/proposals"] = new
                    {
                        post = new
                        {
                            operationId = "submitProposal",
                            summary = "Stage a Pending human-in-the-loop proposal (never mutates live data)",
                            requestBody = new
                            {
                                required = true,
                                content = new Dictionary<string, object>
                                {
                                    ["application/json"] = new { schema = new { type = "object", required = new[] { "proposalType", "title" }, properties = new { proposalType = new { type = "string" }, classification = new { type = "string" }, targetEntityKey = new { type = "string" }, title = new { type = "string" }, proposedContentJson = new { type = "string" }, externalRationale = new { type = "string" } } } }
                                }
                            },
                            responses = new Dictionary<string, object> { ["201"] = new { description = "Pending proposal created" } }
                        }
                    },
                    ["/api/ai-bridge/proposals/feedback"] = new
                    {
                        get = new
                        {
                            operationId = "getProposalFeedback",
                            summary = "Fetch human approval/rejection feedback loop",
                            responses = new Dictionary<string, object> { ["200"] = new { description = "Reviewed proposals feedback" } }
                        }
                    }
                }
            };
        }

        public async Task<object> GetTenantCapabilitiesAsync(int tenantId, CancellationToken ct = default)
        {
            var hydrated = await _hydrator.BuildHydratedContextAsync(tenantId, ct);
            var skills = await _db.AiPlatformSkillRegistries.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SortOrder)
                .Select(s => new { s.SkillKey, s.DisplayName, s.Category, s.SupportsDryRun })
                .ToListAsync(ct);

            var activeOverlays = await _db.AiTenantSkillOverlays.AsNoTracking()
                .Where(o => o.TenantId == tenantId && o.Status == "Published")
                .GroupBy(o => o.SkillKey)
                .Select(g => new { SkillKey = g.Key, LatestVersion = g.Max(x => x.Version) })
                .ToListAsync(ct);

            var kbCount = await _db.AiKnowledgeItems.AsNoTracking()
                .CountAsync(k => k.TenantId == tenantId && k.IsActive, ct);

            return new
            {
                tenantId,
                smartAgentName = hydrated.SmartAgentName,
                currency = hydrated.Currency,
                configVersionStamp = hydrated.ConfigVersionStamp,
                tourStatusCodes = hydrated.TourStatusCodes,
                serviceCategoryCodes = hydrated.ServiceCategoryCodes,
                corridors = hydrated.Corridors,
                knowledgeItemCount = kbCount,
                skillsCount = skills.Count,
                skills,
                activeOverlays
            };
        }

        public async Task<object> GetKbDigestAsync(int tenantId, int page, int pageSize, string? category, CancellationToken ct = default)
        {
            var safePage = Math.Max(1, page);
            var safeSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 40);

            var q = _db.AiKnowledgeItems.AsNoTracking()
                .Where(k => k.TenantId == tenantId && k.IsActive);

            if (!string.IsNullOrWhiteSpace(category))
            {
                var normCat = category.Trim().ToLowerInvariant();
                q = q.Where(k => k.Category.ToLower() == normCat);
            }

            var totalCount = await q.CountAsync(ct);
            var rawItems = await q
                .OrderBy(k => k.Id)
                .Skip((safePage - 1) * safeSize)
                .Take(safeSize)
                .Select(k => new
                {
                    k.Id,
                    k.Category,
                    k.SubTopic,
                    k.QuestionPattern,
                    k.Keywords,
                    k.AnswerMarkdown,
                    k.UpdatedAt
                })
                .ToListAsync(ct);

            // Enforce strict < 85 KB payload budget per response page
            var items = new List<object>();
            var runningBytes = 512;
            foreach (var k in rawItems)
            {
                var excerpt = k.AnswerMarkdown.Length > 1200 ? k.AnswerMarkdown[..1200] + "..." : k.AnswerMarkdown;
                var candidate = new
                {
                    k.Id,
                    k.Category,
                    k.SubTopic,
                    k.QuestionPattern,
                    k.Keywords,
                    excerpt,
                    k.UpdatedAt
                };
                var itemBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(candidate));
                if (items.Count > 0 && runningBytes + itemBytes > MaxDigestPayloadBytes)
                {
                    break;
                }
                items.Add(candidate);
                runningBytes += itemBytes;
            }

            return new
            {
                tenantId,
                page = safePage,
                pageSize = safeSize,
                totalCount,
                returnedCount = items.Count,
                approxPayloadBytes = runningBytes,
                items
            };
        }

        public async Task<object> SearchKbAsync(int tenantId, string query, string? namespaceName, int topK, bool includePlatformShared, CancellationToken ct = default)
        {
            var safeTopK = Math.Clamp(topK <= 0 ? 5 : topK, 1, 15);
            var vectorHits = await _vectors.SearchAsync(tenantId, query, namespaceName, safeTopK, includePlatformShared, ct);
            var kwHits = await _db.AiKnowledgeItems.AsNoTracking()
                .Where(k => k.TenantId == tenantId && k.IsActive &&
                            (k.QuestionPattern.Contains(query) || k.Keywords.Contains(query) || k.AnswerMarkdown.Contains(query)))
                .OrderByDescending(k => k.UpdatedAt)
                .Take(safeTopK)
                .Select(k => new
                {
                    k.Id,
                    k.Category,
                    k.SubTopic,
                    k.QuestionPattern,
                    excerpt = k.AnswerMarkdown.Length > 600 ? k.AnswerMarkdown.Substring(0, 600) + "..." : k.AnswerMarkdown,
                    k.UpdatedAt
                })
                .ToListAsync(ct);

            return new { tenantId, query, vectorHits, knowledgeHits = kwHits };
        }

        public async Task<List<BridgeCompareRuleResultItem>> CompareRulesAsync(
            int tenantId,
            BridgeCompareRulesRequest req,
            CancellationToken ct = default)
        {
            var kbItems = await _db.AiKnowledgeItems.AsNoTracking()
                .Where(k => k.TenantId == tenantId && k.IsActive)
                .ToListAsync(ct);

            var results = new List<BridgeCompareRuleResultItem>();
            foreach (var rule in req.Rules ?? new List<BridgeCompareRuleItem>())
            {
                var topicTokens = Tokenize(rule.Topic + " " + rule.Key);
                var expectedTokens = Tokenize(rule.ExpectedSummary);

                AiKnowledgeItem? best = null;
                int bestTopicOverlap = 0;
                foreach (var k in kbItems)
                {
                    var kTokens = Tokenize(k.QuestionPattern + " " + k.Keywords + " " + k.SubTopic);
                    var overlap = topicTokens.Count(t => kTokens.Contains(t));
                    if (overlap > bestTopicOverlap)
                    {
                        bestTopicOverlap = overlap;
                        best = k;
                    }
                }

                if (best == null || bestTopicOverlap == 0)
                {
                    results.Add(new BridgeCompareRuleResultItem(
                        rule.Key, rule.Topic, "MISSING_IN_ERP", null, null,
                        "No matching tenant KB SOP found for this rule topic."));
                    continue;
                }

                var answerTokens = Tokenize(best.AnswerMarkdown + " " + best.QuestionPattern);
                var expectedMatchCount = expectedTokens.Count == 0 ? 1 : expectedTokens.Count(t => answerTokens.Contains(t));
                var ratio = expectedTokens.Count == 0 ? 1.0 : (double)expectedMatchCount / expectedTokens.Count;

                var hasNegationConflict = (rule.ExpectedSummary.Contains("must", StringComparison.OrdinalIgnoreCase) &&
                                           best.AnswerMarkdown.Contains("optional", StringComparison.OrdinalIgnoreCase)) ||
                                          (rule.ExpectedSummary.Contains("forbidden", StringComparison.OrdinalIgnoreCase) &&
                                           best.AnswerMarkdown.Contains("allowed", StringComparison.OrdinalIgnoreCase));

                string classification;
                string rationale;
                if (hasNegationConflict)
                {
                    classification = "CONFLICTING";
                    rationale = $"Policy wording conflict detected against KB #{best.Id}.";
                }
                else if (ratio >= 0.65)
                {
                    classification = "ALIGNED";
                    rationale = $"Matched KB #{best.Id} with {Math.Round(ratio * 100)}% terminology alignment.";
                }
                else if (best.UpdatedAt >= DateTime.UtcNow.AddDays(-7) && ratio >= 0.30)
                {
                    classification = "ERP_HAS_NEWER_REALITY";
                    rationale = $"KB #{best.Id} was updated recently ({best.UpdatedAt:yyyy-MM-dd}) and reflects newer operational rules.";
                }
                else
                {
                    classification = "OUTDATED_IN_ERP";
                    rationale = $"KB #{best.Id} matched topic ({bestTopicOverlap} terms) but only {Math.Round(ratio * 100)}% of expected criteria.";
                }

                var snippet = best.AnswerMarkdown.Length > 320 ? best.AnswerMarkdown[..320] + "..." : best.AnswerMarkdown;
                results.Add(new BridgeCompareRuleResultItem(rule.Key, rule.Topic, classification, best.Id, snippet, rationale));
            }

            return results;
        }

        public async Task<object> GetRealizedBenchmarksAsync(int tenantId, CancellationToken ct = default)
        {
            // STRICT PII & PAYROLL MASKING: Only aggregated operational metrics.
            // Zero user names, emails, passports, phone numbers, guide salaries, or individual payroll rows.
            var tours = await _db.Tours.AsNoTracking()
                .Where(t => t.TenantId == tenantId)
                .Select(t => new { t.Destination, t.Pax, t.TotalFee, t.BaseFee, t.AccountingClosed })
                .ToListAsync(ct);

            var hotels = await _db.Hotels.AsNoTracking()
                .Where(h => h.TenantId == tenantId)
                .Select(h => new { h.StarRating, h.DoubleRoomRate, h.LastBenchmarkDblRateEur, h.HasDirectContract })
                .ToListAsync(ct);

            var totalTours = tours.Count;
            var totalPax = tours.Sum(t => t.Pax);
            var avgPaxPerTour = totalTours > 0 ? Math.Round((decimal)totalPax / totalTours, 1) : 0m;
            var avgFeePerTour = totalTours > 0 ? Math.Round(tours.Average(t => t.TotalFee), 2) : 0m;
            var contractedHotelsCount = hotels.Count(h => h.HasDirectContract);
            var avgContractDbl = hotels.Where(h => h.DoubleRoomRate > 0).Select(h => h.DoubleRoomRate).DefaultIfEmpty(0m).Average();
            var avgBenchmarkDbl = hotels.Where(h => h.LastBenchmarkDblRateEur.HasValue && h.LastBenchmarkDblRateEur > 0)
                .Select(h => h.LastBenchmarkDblRateEur!.Value).DefaultIfEmpty(0m).Average();

            var topDestinations = tours
                .Where(t => !string.IsNullOrWhiteSpace(t.Destination))
                .GroupBy(t => t.Destination.Trim())
                .Select(g => new { destination = g.Key, tourCount = g.Count(), totalPax = g.Sum(x => x.Pax) })
                .OrderByDescending(g => g.tourCount)
                .Take(10)
                .ToList();

            return new
            {
                tenantId,
                privacyMask = "PII_AND_PAYROLL_MASKED",
                generatedAtUtc = DateTime.UtcNow,
                aggregates = new
                {
                    totalTours,
                    closedToursCount = tours.Count(t => t.AccountingClosed),
                    totalPax,
                    avgPaxPerTour,
                    avgTourTotalFeeEur = avgFeePerTour,
                    totalCatalogHotels = hotels.Count,
                    contractedHotelsCount,
                    avgContractedDoubleRateEur = Math.Round(avgContractDbl, 2),
                    avgBenchmarkDoubleRateEur = Math.Round(avgBenchmarkDbl, 2)
                },
                topDestinations
            };
        }

        public async Task<AiBridgeEvaluationRun> EvaluateAgentAsync(
            int tenantId,
            string actor,
            BridgeEvaluateRequest req,
            CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            var safeDomain = string.IsNullOrWhiteSpace(req.Domain) ? "General" : req.Domain.Trim();
            var safePrompt = StripEmailRegex.Replace(req.Prompt ?? string.Empty, "[redacted]");

            // Read-only dry-run: query KB items + hydrated context without mutating any business entities
            var hydrated = await _hydrator.BuildHydratedContextAsync(tenantId, ct);
            var kbMatches = await _db.AiKnowledgeItems.AsNoTracking()
                .Where(k => k.TenantId == tenantId && k.IsActive)
                .ToListAsync(ct);

            var pTokens = Tokenize(safePrompt);
            var topMatches = kbMatches
                .Select(k => new { Item = k, Score = pTokens.Count(t => Tokenize(k.QuestionPattern + " " + k.Keywords + " " + k.AnswerMarkdown).Contains(t)) })
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .Take(3)
                .ToList();

            var combinedAnswer = topMatches.Count > 0
                ? string.Join(" | ", topMatches.Select(m => m.Item.QuestionPattern))
                : $"{hydrated.SmartAgentName} dry-run grounded in {hydrated.ServiceCategoryCodes.Count} categories & {hydrated.TourStatusCodes.Count} statuses.";

            decimal alignment = 100m;
            int conflicts = 0;
            if (req.ExpectedKeywords != null && req.ExpectedKeywords.Count > 0)
            {
                var corpus = (combinedAnswer + " " + string.Join(" ", topMatches.Select(m => m.Item.AnswerMarkdown))).ToLowerInvariant();
                var matched = req.ExpectedKeywords.Count(kw => corpus.Contains(kw.Trim().ToLowerInvariant()));
                alignment = Math.Round((decimal)matched / req.ExpectedKeywords.Count * 100m, 2);
                conflicts = req.ExpectedKeywords.Count - matched;
            }
            else if (topMatches.Count == 0)
            {
                alignment = 75m;
            }

            sw.Stop();
            var run = new AiBridgeEvaluationRun
            {
                TenantId = tenantId,
                Domain = safeDomain,
                Prompt = safePrompt.Length > 2000 ? safePrompt[..2000] : safePrompt,
                AnswerSummary = combinedAnswer.Length > 1500 ? combinedAnswer[..1500] : combinedAnswer,
                InvokedToolName = topMatches.Count > 0 ? "kb_retrieval_dry_run" : "hydrated_context_dry_run",
                AlignmentScorePct = alignment,
                ConflictsDetected = conflicts,
                ConfidenceScore = Math.Round(Math.Clamp(alignment / 100m, 0.1m, 1.0m), 2),
                LatencyMs = (int)Math.Max(1, sw.ElapsedMilliseconds),
                AppliedRulesJson = JsonSerializer.Serialize(topMatches.Select(m => new { m.Item.Id, m.Item.Category, m.Item.QuestionPattern })),
                DatapointsJson = JsonSerializer.Serialize(new { hydrated.Currency, hydrated.ConfigVersionStamp, matchedKbCount = topMatches.Count }),
                DryRun = true,
                CreatedBy = string.IsNullOrWhiteSpace(actor) ? "bridge" : actor,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.AiBridgeEvaluationRuns.Add(run);
            await _db.SaveChangesAsync(ct);
            return run;
        }

        public async Task<List<AiBridgeEvaluationRun>> RunBenchmarkSuiteAsync(int tenantId, string actor, CancellationToken ct = default)
        {
            var probes = new[]
            {
                new BridgeEvaluateRequest("Finance", "How does VAT and margin calculation work for tour settlements?", new List<string> { "vat", "margin", "tour" }),
                new BridgeEvaluateRequest("TourBudgeting", "What are the mandatory cost categories for a group tour budget?", new List<string> { "hotel", "bus", "guide" }),
                new BridgeEvaluateRequest("Quotation", "How do we generate a quotation from a project itinerary?", new List<string> { "itinerary", "quotation", "hotel" })
            };

            var runs = new List<AiBridgeEvaluationRun>();
            foreach (var p in probes)
            {
                runs.Add(await EvaluateAgentAsync(tenantId, actor, p, ct));
            }
            return runs;
        }

        public async Task<List<AiBridgeEvaluationRun>> ListEvaluationRunsAsync(int tenantId, int take = 30, CancellationToken ct = default)
        {
            return await _db.AiBridgeEvaluationRuns.AsNoTracking()
                .Where(r => r.TenantId == tenantId)
                .OrderByDescending(r => r.CreatedAtUtc)
                .Take(Math.Clamp(take, 1, 100))
                .ToListAsync(ct);
        }

        public async Task<AiBridgeProposal> CreateProposalAsync(
            int tenantId,
            string submittedByKeyPrefix,
            BridgeCreateProposalRequest req,
            CancellationToken ct = default)
        {
            string currentSnapshotJson = "{}";
            if (req.TargetKnowledgeItemId.HasValue)
            {
                var existing = await _db.AiKnowledgeItems.AsNoTracking()
                    .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.Id == req.TargetKnowledgeItemId.Value, ct);
                if (existing != null)
                {
                    currentSnapshotJson = JsonSerializer.Serialize(new
                    {
                        existing.Id,
                        existing.Category,
                        existing.SubTopic,
                        existing.QuestionPattern,
                        existing.Keywords,
                        existing.AnswerMarkdown
                    });
                }
            }

            var proposal = new AiBridgeProposal
            {
                TenantId = tenantId,
                ProposalType = string.IsNullOrWhiteSpace(req.ProposalType) ? "KB_UPDATE_SOP" : req.ProposalType.Trim(),
                Classification = string.IsNullOrWhiteSpace(req.Classification) ? "MISSING_IN_ERP" : req.Classification.Trim(),
                TargetEntityKey = req.TargetEntityKey?.Trim() ?? string.Empty,
                TargetKnowledgeItemId = req.TargetKnowledgeItemId,
                Title = string.IsNullOrWhiteSpace(req.Title) ? "Untitled AI Proposal" : req.Title.Trim(),
                CurrentErpSnapshotJson = currentSnapshotJson,
                ProposedContentJson = string.IsNullOrWhiteSpace(req.ProposedContentJson) ? "{}" : req.ProposedContentJson.Trim(),
                ExternalRationale = req.ExternalRationale?.Trim() ?? string.Empty,
                Status = "Pending",
                SubmittedByKeyPrefix = string.IsNullOrWhiteSpace(submittedByKeyPrefix) ? "human" : submittedByKeyPrefix,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.AiBridgeProposals.Add(proposal);
            await _db.SaveChangesAsync(ct);
            return proposal;
        }

        public async Task<List<AiBridgeProposal>> ListProposalsAsync(int tenantId, string? status, CancellationToken ct = default)
        {
            var q = _db.AiBridgeProposals.AsNoTracking().Where(p => p.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(status))
            {
                var norm = status.Trim().ToLowerInvariant();
                q = q.Where(p => p.Status.ToLower() == norm);
            }
            return await q.OrderByDescending(p => p.CreatedAtUtc).ToListAsync(ct);
        }

        public async Task<object> GetProposalFeedbackAsync(int tenantId, int take = 30, CancellationToken ct = default)
        {
            var items = await _db.AiBridgeProposals.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.Status != "Pending")
                .OrderByDescending(p => p.ReviewedAtUtc ?? p.CreatedAtUtc)
                .Take(Math.Clamp(take, 1, 100))
                .Select(p => new
                {
                    p.Id,
                    p.ProposalType,
                    p.TargetEntityKey,
                    p.Title,
                    p.Status,
                    p.ReviewNote,
                    p.ResultingVersionNumber,
                    p.ReviewedAtUtc
                })
                .ToListAsync(ct);

            return new { tenantId, feedbackCount = items.Count, items };
        }

        public async Task<(bool Success, string? Error, AiBridgeProposal? Proposal, int? VersionNumber)> ApproveProposalAsync(
            int tenantId,
            int proposalId,
            string reviewerEmail,
            BridgeApproveProposalRequest req,
            CancellationToken ct = default)
        {
            var proposal = await _db.AiBridgeProposals
                .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == proposalId, ct);
            if (proposal == null) return (false, "Proposal not found.", null, null);
            if (!string.Equals(proposal.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                return (false, $"Proposal is already {proposal.Status}.", proposal, proposal.ResultingVersionNumber);

            var effectiveJson = !string.IsNullOrWhiteSpace(req.EditedProposedContentJson)
                ? req.EditedProposedContentJson.Trim()
                : proposal.ProposedContentJson;

            int versionNumber = 1;
            if (string.Equals(proposal.ProposalType, "AI_OVERLAY_PATCH", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(proposal.ProposalType, "RULE_PARAMETER_PATCH", StringComparison.OrdinalIgnoreCase))
            {
                var skillKey = !string.IsNullOrWhiteSpace(proposal.TargetEntityKey) ? proposal.TargetEntityKey : "general_copilot";
                var latestVer = await _db.AiTenantSkillOverlays.AsNoTracking()
                    .Where(o => o.TenantId == tenantId && o.SkillKey == skillKey)
                    .Select(o => (int?)o.Version)
                    .MaxAsync(ct) ?? 0;
                versionNumber = latestVer + 1;

                var (promptAppend, detParam) = ExtractOverlayPatchFields(effectiveJson);
                _db.AiTenantSkillOverlays.Add(new AiTenantSkillOverlay
                {
                    TenantId = tenantId,
                    SkillKey = skillKey,
                    Version = versionNumber,
                    Status = "Published",
                    SystemPromptAppend = promptAppend,
                    DeterministicParamJson = detParam,
                    UpdatedByEmail = reviewerEmail,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                _hydrator.EvictTenantContext(tenantId);
            }
            else
            {
                // KB_NEW_SOP | KB_UPDATE_SOP -> write to AiKnowledgeItems + immutable AiKnowledgeItemVersions
                var (qPattern, keywords, answerMd, category, subTopic) = ExtractKbFields(effectiveJson, proposal.Title);
                AiKnowledgeItem? kbItem = null;
                if (proposal.TargetKnowledgeItemId.HasValue)
                {
                    kbItem = await _db.AiKnowledgeItems
                        .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.Id == proposal.TargetKnowledgeItemId.Value, ct);
                }

                if (kbItem == null)
                {
                    kbItem = new AiKnowledgeItem
                    {
                        TenantId = tenantId,
                        SourceType = "ChatGPTBridge",
                        SourceFile = $"bridge-proposal-{proposal.Id}",
                        Category = category,
                        SubTopic = subTopic,
                        QuestionPattern = qPattern,
                        Keywords = keywords,
                        AnswerMarkdown = answerMd,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _db.AiKnowledgeItems.Add(kbItem);
                    await _db.SaveChangesAsync(ct);
                    versionNumber = 1;
                }
                else
                {
                    // Snapshot prior state if no version row exists yet
                    var maxVer = await _db.AiKnowledgeItemVersions.AsNoTracking()
                        .Where(v => v.TenantId == tenantId && v.KnowledgeItemId == kbItem.Id)
                        .Select(v => (int?)v.VersionNumber)
                        .MaxAsync(ct) ?? 0;

                    if (maxVer == 0)
                    {
                        _db.AiKnowledgeItemVersions.Add(new AiKnowledgeItemVersion
                        {
                            TenantId = tenantId,
                            KnowledgeItemId = kbItem.Id,
                            VersionNumber = 1,
                            QuestionPattern = kbItem.QuestionPattern,
                            Keywords = kbItem.Keywords,
                            AnswerMarkdown = kbItem.AnswerMarkdown,
                            Category = kbItem.Category,
                            SubTopic = kbItem.SubTopic,
                            ChangeSource = "Manual",
                            ChangeSummary = "Baseline snapshot prior to ChatGPT Bridge update",
                            CreatedByEmail = reviewerEmail,
                            CreatedAtUtc = DateTime.UtcNow
                        });
                        maxVer = 1;
                    }

                    kbItem.QuestionPattern = qPattern;
                    kbItem.Keywords = keywords;
                    kbItem.AnswerMarkdown = answerMd;
                    kbItem.Category = category;
                    kbItem.SubTopic = subTopic;
                    kbItem.UpdatedAt = DateTime.UtcNow;
                    versionNumber = maxVer + 1;
                }

                _db.AiKnowledgeItemVersions.Add(new AiKnowledgeItemVersion
                {
                    TenantId = tenantId,
                    KnowledgeItemId = kbItem.Id,
                    VersionNumber = versionNumber,
                    QuestionPattern = kbItem.QuestionPattern,
                    Keywords = kbItem.Keywords,
                    AnswerMarkdown = kbItem.AnswerMarkdown,
                    Category = kbItem.Category,
                    SubTopic = kbItem.SubTopic,
                    ChangeSource = "ChatGPTBridge",
                    ChangeSummary = $"Approved proposal #{proposal.Id}: {proposal.Title}",
                    CreatedByEmail = reviewerEmail,
                    CreatedAtUtc = DateTime.UtcNow
                });

                proposal.TargetKnowledgeItemId = kbItem.Id;
                _knowledge.InvalidateCache();
            }

            proposal.Status = "Approved";
            proposal.ProposedContentJson = effectiveJson;
            proposal.ReviewedByEmail = reviewerEmail;
            proposal.ReviewNote = req.ReviewNote?.Trim();
            proposal.ResultingVersionNumber = versionNumber;
            proposal.ReviewedAtUtc = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            return (true, null, proposal, versionNumber);
        }

        public async Task<(bool Success, string? Error, AiBridgeProposal? Proposal)> RejectProposalAsync(
            int tenantId,
            int proposalId,
            string reviewerEmail,
            BridgeRejectProposalRequest req,
            CancellationToken ct = default)
        {
            var proposal = await _db.AiBridgeProposals
                .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == proposalId, ct);
            if (proposal == null) return (false, "Proposal not found.", null);
            if (!string.Equals(proposal.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                return (false, $"Proposal is already {proposal.Status}.", proposal);

            proposal.Status = "Rejected";
            proposal.ReviewedByEmail = reviewerEmail;
            proposal.ReviewNote = string.IsNullOrWhiteSpace(req.ReviewNote) ? "Rejected by reviewer." : req.ReviewNote.Trim();
            proposal.ReviewedAtUtc = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            return (true, null, proposal);
        }

        public async Task<List<AiKnowledgeItemVersion>> ListKbVersionsAsync(int tenantId, int knowledgeItemId, CancellationToken ct = default)
        {
            return await _db.AiKnowledgeItemVersions.AsNoTracking()
                .Where(v => v.TenantId == tenantId && v.KnowledgeItemId == knowledgeItemId)
                .OrderByDescending(v => v.VersionNumber)
                .ToListAsync(ct);
        }

        public async Task<(bool Success, string? Error, AiKnowledgeItem? Item, int? RestoredVersion)> RollbackKbItemAsync(
            int tenantId,
            int knowledgeItemId,
            int targetVersion,
            string reviewerEmail,
            CancellationToken ct = default)
        {
            var kbItem = await _db.AiKnowledgeItems
                .FirstOrDefaultAsync(k => k.TenantId == tenantId && k.Id == knowledgeItemId, ct);
            if (kbItem == null) return (false, "Knowledge item not found.", null, null);

            var verRow = await _db.AiKnowledgeItemVersions.AsNoTracking()
                .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.KnowledgeItemId == knowledgeItemId && v.VersionNumber == targetVersion, ct);
            if (verRow == null) return (false, $"Version v{targetVersion} not found.", null, null);

            var maxVer = await _db.AiKnowledgeItemVersions.AsNoTracking()
                .Where(v => v.TenantId == tenantId && v.KnowledgeItemId == knowledgeItemId)
                .Select(v => (int?)v.VersionNumber)
                .MaxAsync(ct) ?? targetVersion;

            kbItem.QuestionPattern = verRow.QuestionPattern;
            kbItem.Keywords = verRow.Keywords;
            kbItem.AnswerMarkdown = verRow.AnswerMarkdown;
            kbItem.Category = verRow.Category;
            kbItem.SubTopic = verRow.SubTopic;
            kbItem.UpdatedAt = DateTime.UtcNow;

            var newVersionNum = maxVer + 1;
            _db.AiKnowledgeItemVersions.Add(new AiKnowledgeItemVersion
            {
                TenantId = tenantId,
                KnowledgeItemId = kbItem.Id,
                VersionNumber = newVersionNum,
                QuestionPattern = kbItem.QuestionPattern,
                Keywords = kbItem.Keywords,
                AnswerMarkdown = kbItem.AnswerMarkdown,
                Category = kbItem.Category,
                SubTopic = kbItem.SubTopic,
                ChangeSource = "Rollback",
                ChangeSummary = $"Rolled back to snapshot v{targetVersion}",
                CreatedByEmail = reviewerEmail,
                CreatedAtUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            _knowledge.InvalidateCache();
            return (true, null, kbItem, newVersionNum);
        }

        private static (string QuestionPattern, string Keywords, string AnswerMarkdown, string Category, string? SubTopic) ExtractKbFields(string json, string fallbackTitle)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                string? GetStr(string name) =>
                    root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

                var q = GetStr("questionPattern") ?? GetStr("QuestionPattern") ?? fallbackTitle;
                var kw = GetStr("keywords") ?? GetStr("Keywords") ?? fallbackTitle.ToLowerInvariant();
                var md = GetStr("answerMarkdown") ?? GetStr("AnswerMarkdown") ?? GetStr("content") ?? json;
                var cat = GetStr("category") ?? GetStr("Category") ?? "Governance";
                var sub = GetStr("subTopic") ?? GetStr("SubTopic");
                return (q, kw, md, cat, sub);
            }
            catch
            {
                return (fallbackTitle, fallbackTitle.ToLowerInvariant(), json, "Governance", null);
            }
        }

        private static (string SystemPromptAppend, string DeterministicParamJson) ExtractOverlayPatchFields(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var promptAppend = root.TryGetProperty("systemPromptAppend", out var sp) && sp.ValueKind == JsonValueKind.String
                    ? sp.GetString() ?? string.Empty
                    : json;
                var detParam = root.TryGetProperty("deterministicParamJson", out var dp)
                    ? (dp.ValueKind == JsonValueKind.String ? dp.GetString() ?? "{}" : dp.GetRawText())
                    : "{}";
                return (promptAppend, detParam);
            }
            catch
            {
                return (json, "{}");
            }
        }

        private static HashSet<string> Tokenize(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return Regex.Split(text.ToLowerInvariant(), @"[^a-z0-9]+")
                .Where(w => w.Length >= 3)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
    }
}
