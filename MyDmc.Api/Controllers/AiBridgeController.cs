using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/ai-bridge")]
    public class AiBridgeController : ControllerBase
    {
        public const string BridgeCapabilityKey = "AI.ChatGptBiDirectionalBridge";

        private readonly IAiBridgeService _bridge;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantCapabilityService _capabilities;

        public AiBridgeController(
            IAiBridgeService bridge,
            ITenantContext tenantContext,
            ITenantCapabilityService capabilities)
        {
            _bridge = bridge;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
        }

        private int ActiveTenantId => _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
        private bool IsBridgeKeyRequest => HttpContext?.Items.TryGetValue("IsBridgeApiKeyAuth", out var flag) == true && flag is true;
        private string RawBridgeKey => HttpContext?.Items.TryGetValue("BridgeApiKeyRaw", out var val) == true ? (val as string ?? string.Empty) : string.Empty;
        private string ActorEmail => Request?.Headers["X-User-Email"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Email) ?? "admin";
        private string ActorRole => (Request?.Headers["X-User-Role"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Role) ?? string.Empty).Trim();

        private bool IsAdminOrSuperAdmin() =>
            ActorRole.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
            ActorRole.Equals("Administrator", StringComparison.OrdinalIgnoreCase) ||
            ActorRole.Equals("Admin", StringComparison.OrdinalIgnoreCase);

        private async Task<(IActionResult? Error, string ActorLabel)> AuthorizeAsync(string? requiredScope, bool humanJwtOnly, CancellationToken ct)
        {
            var tenantId = ActiveTenantId;

            if (IsBridgeKeyRequest)
            {
                if (humanJwtOnly)
                {
                    return (StatusCode(StatusCodes.Status403Forbidden, new
                    {
                        code = "HumanJwtRequired",
                        error = "Forbidden: Bridge API keys cannot invoke human governance endpoints."
                    }), string.Empty);
                }

                var capEnabled = await _capabilities.IsEnabledAsync(tenantId, BridgeCapabilityKey, null, ct);
                if (!capEnabled)
                {
                    return (StatusCode(StatusCodes.Status403Forbidden, new
                    {
                        code = "CapabilityDisabled",
                        capability = BridgeCapabilityKey,
                        error = "ChatGPT Bi-Directional Bridge capability is not enabled for this tenant."
                    }), string.Empty);
                }

                var keyCheck = await _bridge.ValidateApiKeyAsync(tenantId, RawBridgeKey, requiredScope, ct);
                if (!keyCheck.IsValid)
                {
                    return (StatusCode(keyCheck.StatusCode, new
                    {
                        code = keyCheck.ErrorCode,
                        error = keyCheck.ErrorMessage
                    }), string.Empty);
                }

                return (null, keyCheck.KeyEntity?.KeyPrefix ?? "bridge");
            }

            // Human JWT path — already validated by MyDmcApiAuthMiddleware
            var capHumanEnabled = await _capabilities.IsEnabledAsync(tenantId, BridgeCapabilityKey, ActorRole, ct);
            if (!capHumanEnabled && !ActorRole.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return (StatusCode(StatusCodes.Status403Forbidden, new
                {
                    code = "CapabilityDisabled",
                    capability = BridgeCapabilityKey,
                    error = "ChatGPT Bi-Directional Bridge capability is not enabled for this tenant."
                }), string.Empty);
            }

            if (humanJwtOnly && !IsAdminOrSuperAdmin() && !ActorRole.Equals("Manager", StringComparison.OrdinalIgnoreCase))
            {
                return (StatusCode(StatusCodes.Status403Forbidden, new
                {
                    code = "AdminRoleRequired",
                    error = "Forbidden: Administrator or Manager role required for AI Governance Studio actions."
                }), string.Empty);
            }

            return (null, ActorEmail);
        }

        // Anonymous OpenAPI 3.1 schema (< 90 KB)
        [HttpGet("openapi.json")]
        public IActionResult GetOpenApi()
        {
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            return Ok(_bridge.BuildOpenApi31Spec(baseUrl));
        }

        // ── Dual-Auth Bridge Endpoints (API Key OR Human JWT) ─────────────────
        [HttpGet("capabilities")]
        public async Task<IActionResult> GetCapabilities(CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync("bridge:capabilities:read", humanJwtOnly: false, ct);
            if (err != null) return err;
            return Ok(await _bridge.GetTenantCapabilitiesAsync(ActiveTenantId, ct));
        }

        [HttpGet("kb/digest")]
        public async Task<IActionResult> GetKbDigest(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? category = null,
            CancellationToken ct = default)
        {
            var (err, _) = await AuthorizeAsync("bridge:kb:read", humanJwtOnly: false, ct);
            if (err != null) return err;
            return Ok(await _bridge.GetKbDigestAsync(ActiveTenantId, page, pageSize, category, ct));
        }

        [HttpPost("kb/search")]
        public async Task<IActionResult> SearchKb([FromBody] VectorSearchRequest req, CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync("bridge:kb:read", humanJwtOnly: false, ct);
            if (err != null) return err;
            if (req == null || string.IsNullOrWhiteSpace(req.Query))
                return BadRequest(new { error = "Query is required." });
            return Ok(await _bridge.SearchKbAsync(ActiveTenantId, req.Query, req.Namespace, req.TopK, req.IncludePlatformShared, ct));
        }

        [HttpPost("compare-rules")]
        public async Task<IActionResult> CompareRules([FromBody] BridgeCompareRulesRequest req, CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync("bridge:kb:read", humanJwtOnly: false, ct);
            if (err != null) return err;
            return Ok(new
            {
                tenantId = ActiveTenantId,
                results = await _bridge.CompareRulesAsync(ActiveTenantId, req ?? new BridgeCompareRulesRequest(new()), ct)
            });
        }

        [HttpGet("insights/realized-benchmarks")]
        public async Task<IActionResult> GetRealizedBenchmarks(CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync("bridge:insights:read", humanJwtOnly: false, ct);
            if (err != null) return err;
            return Ok(await _bridge.GetRealizedBenchmarksAsync(ActiveTenantId, ct));
        }

        [HttpPost("agent/evaluate")]
        public async Task<IActionResult> EvaluateAgent([FromBody] BridgeEvaluateRequest req, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync("bridge:agent:evaluate", humanJwtOnly: false, ct);
            if (err != null) return err;
            if (req == null || string.IsNullOrWhiteSpace(req.Prompt))
                return BadRequest(new { error = "Prompt is required." });
            var run = await _bridge.EvaluateAgentAsync(ActiveTenantId, actor, req, ct);
            return Ok(run);
        }

        [HttpPost("proposals")]
        public async Task<IActionResult> CreateProposal([FromBody] BridgeCreateProposalRequest req, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync("bridge:kb:propose", humanJwtOnly: false, ct);
            if (err != null) return err;
            if (req == null || string.IsNullOrWhiteSpace(req.Title))
                return BadRequest(new { error = "Title is required." });
            var proposal = await _bridge.CreateProposalAsync(ActiveTenantId, actor, req, ct);
            return StatusCode(StatusCodes.Status201Created, proposal);
        }

        [HttpGet("proposals/feedback")]
        public async Task<IActionResult> GetProposalFeedback([FromQuery] int take = 30, CancellationToken ct = default)
        {
            var (err, _) = await AuthorizeAsync("bridge:kb:propose", humanJwtOnly: false, ct);
            if (err != null) return err;
            return Ok(await _bridge.GetProposalFeedbackAsync(ActiveTenantId, take, ct));
        }

        // ── STRICT HUMAN-JWT-ONLY GOVERNANCE ENDPOINTS ────────────────────────
        [HttpGet("keys")]
        public async Task<IActionResult> ListKeys(CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            return Ok(await _bridge.ListApiKeysAsync(ActiveTenantId, ct));
        }

        [HttpPost("keys")]
        public async Task<IActionResult> CreateKey([FromBody] CreateBridgeApiKeyRequest req, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            if (!IsAdminOrSuperAdmin())
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator role required to mint bridge API keys." });
            var created = await _bridge.CreateApiKeyAsync(ActiveTenantId, actor, req ?? new CreateBridgeApiKeyRequest("ChatGPT Bridge Key"), ct);
            return StatusCode(StatusCodes.Status201Created, created);
        }

        [HttpDelete("keys/{id:int}")]
        public async Task<IActionResult> RevokeKey(int id, CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            if (!IsAdminOrSuperAdmin())
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator role required to revoke bridge API keys." });
            var ok = await _bridge.RevokeApiKeyAsync(ActiveTenantId, id, ct);
            return ok ? Ok(new { revoked = true, id }) : NotFound(new { error = "Bridge API key not found." });
        }

        [HttpGet("proposals")]
        public async Task<IActionResult> ListProposals([FromQuery] string? status = null, CancellationToken ct = default)
        {
            var (err, _) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            return Ok(await _bridge.ListProposalsAsync(ActiveTenantId, status, ct));
        }

        [HttpPost("proposals/{id:int}/approve")]
        public async Task<IActionResult> ApproveProposal(int id, [FromBody] BridgeApproveProposalRequest? req, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            if (!IsAdminOrSuperAdmin())
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator role required to approve proposals." });
            var res = await _bridge.ApproveProposalAsync(ActiveTenantId, id, actor, req ?? new BridgeApproveProposalRequest(), ct);
            if (!res.Success) return BadRequest(new { error = res.Error });
            return Ok(new { approved = true, proposal = res.Proposal, versionNumber = res.VersionNumber });
        }

        [HttpPost("proposals/{id:int}/reject")]
        public async Task<IActionResult> RejectProposal(int id, [FromBody] BridgeRejectProposalRequest? req, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            if (!IsAdminOrSuperAdmin())
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator role required to reject proposals." });
            var res = await _bridge.RejectProposalAsync(ActiveTenantId, id, actor, req ?? new BridgeRejectProposalRequest("Rejected."), ct);
            if (!res.Success) return BadRequest(new { error = res.Error });
            return Ok(new { rejected = true, proposal = res.Proposal });
        }

        [HttpGet("kb/{id:int}/versions")]
        public async Task<IActionResult> ListKbVersions(int id, CancellationToken ct)
        {
            var (err, _) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            return Ok(await _bridge.ListKbVersionsAsync(ActiveTenantId, id, ct));
        }

        [HttpPost("kb/{id:int}/rollback/{version:int}")]
        public async Task<IActionResult> RollbackKbItem(int id, int version, CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            if (!IsAdminOrSuperAdmin())
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator role required to rollback KB versions." });
            var res = await _bridge.RollbackKbItemAsync(ActiveTenantId, id, version, actor, ct);
            if (!res.Success) return BadRequest(new { error = res.Error });
            return Ok(new { rolledBack = true, knowledgeItemId = id, restoredFromVersion = version, newVersionNumber = res.RestoredVersion, item = res.Item });
        }

        [HttpGet("evaluations")]
        public async Task<IActionResult> ListEvaluations([FromQuery] int take = 30, CancellationToken ct = default)
        {
            var (err, _) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            return Ok(await _bridge.ListEvaluationRunsAsync(ActiveTenantId, take, ct));
        }

        [HttpPost("evaluations/run-benchmark")]
        public async Task<IActionResult> RunBenchmarkSuite(CancellationToken ct)
        {
            var (err, actor) = await AuthorizeAsync(null, humanJwtOnly: true, ct);
            if (err != null) return err;
            var runs = await _bridge.RunBenchmarkSuiteAsync(ActiveTenantId, actor, ct);
            return Ok(new { executed = runs.Count, runs });
        }
    }
}
