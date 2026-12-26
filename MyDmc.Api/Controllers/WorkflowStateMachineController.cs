using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record WorkflowEvaluateRequest(string EntityType, int EntityId, string ToStatusCode);
    public sealed record WorkflowTransitionRequest(string EntityType, int EntityId, string ToStatusCode);

    [Route("api/workflows/state-machine")]
    [ApiController]
    public class WorkflowStateMachineController : ControllerBase
    {
        private readonly IWorkflowStateMachineEngine _engine;
        private readonly ITenantContext _tenantContext;

        public WorkflowStateMachineController(IWorkflowStateMachineEngine engine, ITenantContext tenantContext)
        {
            _engine = engine;
            _tenantContext = tenantContext;
        }

        private string CurrentRole =>
            User.FindFirstValue(ClaimTypes.Role) ??
            User.FindFirstValue("role") ??
            "Viewer";

        private string CurrentEmail =>
            User.FindFirstValue(ClaimTypes.Email) ??
            User.FindFirstValue("email") ??
            "system@mydmc.ai";

        private string CurrentName =>
            User.FindFirstValue(ClaimTypes.Name) ??
            User.FindFirstValue("name") ??
            CurrentEmail;

        [HttpGet]
        public async Task<IActionResult> GetStateMachine(CancellationToken ct)
        {
            var sm = await _engine.GetStateMachineAsync(_tenantContext.TenantId, ct);
            return Ok(sm);
        }

        [HttpPost("evaluate")]
        public async Task<IActionResult> Evaluate([FromBody] WorkflowEvaluateRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.EntityType) || req.EntityId <= 0 || string.IsNullOrWhiteSpace(req.ToStatusCode))
                return BadRequest(new { error = "EntityType, EntityId, and ToStatusCode are required." });

            var result = await _engine.EvaluateTransitionAsync(
                _tenantContext.TenantId, req.EntityType, req.EntityId, req.ToStatusCode, CurrentRole, ct);
            return Ok(result);
        }

        [HttpPost("transition")]
        public async Task<IActionResult> Execute([FromBody] WorkflowTransitionRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.EntityType) || req.EntityId <= 0 || string.IsNullOrWhiteSpace(req.ToStatusCode))
                return BadRequest(new { error = "EntityType, EntityId, and ToStatusCode are required." });

            var result = await _engine.ExecuteTransitionAsync(
                _tenantContext.TenantId, req.EntityType, req.EntityId, req.ToStatusCode,
                CurrentRole, CurrentEmail, CurrentName, ct);

            if (!result.Success)
            {
                if (!result.Evaluation.RoleAllowed) return StatusCode(403, result);
                return Conflict(result);
            }

            return Ok(result);
        }

        [HttpGet("sla-warnings")]
        public async Task<IActionResult> GetSlaWarnings(CancellationToken ct)
        {
            var warnings = await _engine.EvaluateSlaWarningsAsync(_tenantContext.TenantId, ct);
            return Ok(warnings);
        }
    }
}
