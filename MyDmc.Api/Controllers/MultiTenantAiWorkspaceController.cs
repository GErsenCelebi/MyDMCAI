using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Ai;
using MyDmc.Api.Services.Ai;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record UpdateAiWorkspaceConfigRequest(
        string RoutingTier,
        string ByokProvider,
        string? ByokApiKeyPlaintext,
        string PersonaCurrency,
        decimal DefaultTargetMarginPct,
        string DefaultLanguage,
        string AllowedCorridorsJson,
        string HotelSourcingMode);

    public sealed record SaveOverlayRequest(
        string SystemPromptAppend,
        string? TerminologyMapJson = "{}",
        string? DeterministicParamJson = "{}",
        string? FewShotOverridesJson = "[]",
        string? BlockedPatternsRegex = "");

    public sealed record IngestTenantDocRequest(
        string Namespace,
        string SourceKey,
        string Title,
        string Content,
        string? MetadataJson = "{}");

    public sealed record VectorSearchRequest(string Query, string? Namespace = null, int TopK = 5, bool IncludePlatformShared = true);

    [Route("api")]
    [ApiController]
    public class MultiTenantAiWorkspaceController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantLlmRouter _router;
        private readonly IMinimalSecretCipher _cipher;
        private readonly ITenantSchemaPromptHydrator _hydrator;
        private readonly ITenantVectorIndexService _vectors;
        private readonly IPlatformAiSkillDispatcher _dispatcher;
        private readonly ITenantHotelSourcingResolver _sourcing;

        public MultiTenantAiWorkspaceController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantLlmRouter router,
            IMinimalSecretCipher cipher,
            ITenantSchemaPromptHydrator hydrator,
            ITenantVectorIndexService vectors,
            IPlatformAiSkillDispatcher dispatcher,
            ITenantHotelSourcingResolver sourcing)
        {
            _db = db;
            _tenantContext = tenantContext;
            _router = router;
            _cipher = cipher;
            _hydrator = hydrator;
            _vectors = vectors;
            _dispatcher = dispatcher;
            _sourcing = sourcing;
        }

        private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Viewer";
        private string CurrentEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email") ?? "system@mydmc.ai";

        [HttpGet("ai/workspace/config")]
        public async Task<IActionResult> GetConfig(CancellationToken ct)
        {
            var cfg = await _router.GetOrCreateConfigAsync(_tenantContext.TenantId, ct);
            var sourcingStatus = await _sourcing.GetTenantSourcingStatusAsync(_tenantContext.TenantId, ct);
            return Ok(new
            {
                cfg.TenantId,
                cfg.RoutingTier,
                cfg.ByokProvider,
                hasByokKey = !string.IsNullOrWhiteSpace(cfg.ByokApiKeyEncrypted),
                cfg.ByokKeyMask,
                cfg.PersonaCurrency,
                cfg.DefaultTargetMarginPct,
                cfg.DefaultLanguage,
                cfg.AllowedCorridorsJson,
                cfg.HotelSourcingMode,
                sourcingStatus = new { mode = sourcingStatus.Mode, contractedCount = sourcingStatus.ContractedCount, totalHotels = sourcingStatus.TotalHotels },
                cfg.UpdatedAtUtc
            });
        }

        [HttpPut("ai/workspace/config")]
        public async Task<IActionResult> UpdateConfig([FromBody] UpdateAiWorkspaceConfigRequest req, CancellationToken ct)
        {
            if (CurrentRole is not ("Administrator" or "SuperAdmin" or "Manager"))
                return StatusCode(403, new { error = "Only Administrator/Manager can update AI workspace config." });

            var cfg = await _router.GetOrCreateConfigAsync(_tenantContext.TenantId, ct);
            cfg.RoutingTier = string.IsNullOrWhiteSpace(req.RoutingTier) ? cfg.RoutingTier : req.RoutingTier;
            cfg.ByokProvider = string.IsNullOrWhiteSpace(req.ByokProvider) ? cfg.ByokProvider : req.ByokProvider;
            cfg.PersonaCurrency = string.IsNullOrWhiteSpace(req.PersonaCurrency) ? cfg.PersonaCurrency : req.PersonaCurrency;
            cfg.DefaultTargetMarginPct = req.DefaultTargetMarginPct;
            cfg.DefaultLanguage = string.IsNullOrWhiteSpace(req.DefaultLanguage) ? cfg.DefaultLanguage : req.DefaultLanguage;
            cfg.AllowedCorridorsJson = string.IsNullOrWhiteSpace(req.AllowedCorridorsJson) ? cfg.AllowedCorridorsJson : req.AllowedCorridorsJson;
            cfg.HotelSourcingMode = string.IsNullOrWhiteSpace(req.HotelSourcingMode) ? cfg.HotelSourcingMode : req.HotelSourcingMode;

            if (!string.IsNullOrWhiteSpace(req.ByokApiKeyPlaintext))
            {
                cfg.ByokApiKeyEncrypted = _cipher.Encrypt(req.ByokApiKeyPlaintext, _tenantContext.TenantId);
                cfg.ByokKeyMask = _cipher.Mask(req.ByokApiKeyPlaintext);
            }

            cfg.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return Ok(new { saved = true, cfg.RoutingTier, cfg.ByokProvider, cfg.ByokKeyMask, hasByokKey = !string.IsNullOrWhiteSpace(cfg.ByokApiKeyEncrypted) });
        }

        [HttpGet("ai/workspace/usage")]
        public async Task<IActionResult> GetUsage(CancellationToken ct)
            => Ok(await _router.GetUsageSummaryAsync(_tenantContext.TenantId, ct));

        [HttpGet("ai/workspace/hydrated-context")]
        public async Task<IActionResult> GetHydratedContext(CancellationToken ct)
            => Ok(await _hydrator.BuildHydratedContextAsync(_tenantContext.TenantId, ct));

        [HttpGet("ai/skills")]
        public async Task<IActionResult> ListSkills(CancellationToken ct)
        {
            var skills = await _db.AiPlatformSkillRegistries.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SortOrder)
                .ToListAsync(ct);
            var overlays = await _db.AiTenantSkillOverlays.AsNoTracking()
                .Where(o => o.TenantId == _tenantContext.TenantId && o.Status == "Published")
                .ToListAsync(ct);

            return Ok(skills.Select(s =>
            {
                var ov = overlays.FirstOrDefault(o => o.SkillKey == s.SkillKey);
                return new
                {
                    s.SkillKey,
                    s.DisplayName,
                    s.CapabilityFlagKey,
                    s.Category,
                    s.Description,
                    s.SupportsDryRun,
                    activeOverlayVersion = ov?.Version
                };
            }));
        }

        [HttpPost("ai/skills/{skillKey}/execute")]
        public async Task<IActionResult> ExecuteSkill(string skillKey, [FromBody] SkillExecutionRequest req, CancellationToken ct)
        {
            var execReq = req with { SkillKey = skillKey };
            var result = await _dispatcher.ExecuteSkillAsync(_tenantContext.TenantId, CurrentRole, CurrentEmail, execReq, ct);
            return Ok(result);
        }

        [HttpGet("ai/overlays/{skillKey}")]
        public async Task<IActionResult> ListOverlays(string skillKey, CancellationToken ct)
        {
            var list = await _db.AiTenantSkillOverlays.AsNoTracking()
                .Where(o => o.TenantId == _tenantContext.TenantId && o.SkillKey == skillKey)
                .OrderByDescending(o => o.Version)
                .ToListAsync(ct);
            return Ok(list);
        }

        [HttpPost("ai/overlays/{skillKey}")]
        public async Task<IActionResult> SaveOverlay(string skillKey, [FromBody] SaveOverlayRequest req, CancellationToken ct)
        {
            var ov = await _dispatcher.SaveAndPublishOverlayAsync(
                _tenantContext.TenantId, skillKey, req.SystemPromptAppend,
                req.TerminologyMapJson ?? "{}", req.DeterministicParamJson ?? "{}",
                req.FewShotOverridesJson ?? "[]", req.BlockedPatternsRegex ?? "",
                CurrentEmail, ct);
            return Ok(ov);
        }

        [HttpPost("ai/overlays/{skillKey}/rollback/{version:int}")]
        public async Task<IActionResult> RollbackOverlay(string skillKey, int version, CancellationToken ct)
        {
            try
            {
                var ov = await _dispatcher.RollbackOverlayAsync(_tenantContext.TenantId, skillKey, version, CurrentEmail, ct);
                return Ok(ov);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        [HttpGet("ai/kb/tenant-documents")]
        public async Task<IActionResult> ListTenantDocuments(CancellationToken ct)
        {
            var docs = await _db.AiVectorIndex.AsNoTracking()
                .Where(x => x.TenantId == _tenantContext.TenantId && x.VisibilityScope == "TenantPrivate")
                .OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new { x.Id, x.Namespace, x.SourceKey, x.Title, x.ContentSnippet, x.VisibilityScope, x.CreatedAtUtc })
                .ToListAsync(ct);
            return Ok(docs);
        }

        [HttpPost("ai/kb/tenant-documents")]
        public async Task<IActionResult> IngestDocument([FromBody] IngestTenantDocRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.SourceKey) || string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Content))
                return BadRequest(new { error = "SourceKey, Title, and Content are required." });

            var entry = await _vectors.IngestTenantDocumentAsync(
                _tenantContext.TenantId, req.Namespace, req.SourceKey, req.Title, req.Content, req.MetadataJson, ct);
            return Ok(new { entry.Id, entry.TenantId, entry.Namespace, entry.SourceKey, entry.Title, entry.VisibilityScope, vectorBytes = entry.VectorFp16.Length });
        }

        [HttpPost("ai/kb/search")]
        public async Task<IActionResult> SearchKb([FromBody] VectorSearchRequest req, CancellationToken ct)
        {
            var hits = await _vectors.SearchAsync(_tenantContext.TenantId, req.Query, req.Namespace, req.TopK, req.IncludePlatformShared, ct);
            return Ok(hits);
        }

        // Minimal tenant-scoped /api/ai-bridge/* federation endpoints (#20)
        [HttpGet("ai-bridge/openapi.json")]
        public IActionResult AiBridgeOpenApi() => Ok(new
        {
            openapi = "3.1.0",
            info = new { title = "MyDMC.ai Tenant AI Bridge", version = "1.0.0" },
            tenantId = _tenantContext.TenantId,
            paths = new { capabilities = "/api/ai-bridge/capabilities", kbSearch = "/api/ai-bridge/kb/search" }
        });

        [HttpGet("ai-bridge/capabilities")]
        public async Task<IActionResult> AiBridgeCapabilities(CancellationToken ct)
        {
            var skills = await _db.AiPlatformSkillRegistries.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SortOrder)
                .Select(s => new { s.SkillKey, s.DisplayName, s.Category })
                .ToListAsync(ct);
            return Ok(new { tenantId = _tenantContext.TenantId, skillsCount = skills.Count, skills });
        }

        [HttpPost("ai-bridge/kb/search")]
        public async Task<IActionResult> AiBridgeKbSearch([FromBody] VectorSearchRequest req, CancellationToken ct)
            => Ok(await _vectors.SearchAsync(_tenantContext.TenantId, req.Query, req.Namespace, req.TopK, req.IncludePlatformShared, ct));
    }
}
