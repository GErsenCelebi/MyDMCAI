using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record ChangePlanRequest(string PlanKey, string? BillingProvider = "B2BInvoice");
    public sealed record GdprOffboardRequest(string ConfirmationToken, string Reason);

    [Route("api")]
    [ApiController]
    public class TenantBillingAndPortabilityController : ControllerBase
    {
        private readonly ITenantBillingAndPortabilityService _service;
        private readonly ITenantContext _tenantContext;

        public TenantBillingAndPortabilityController(
            ITenantBillingAndPortabilityService service, ITenantContext tenantContext)
        {
            _service = service;
            _tenantContext = tenantContext;
        }

        private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Viewer";
        private string CurrentEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email") ?? "system@mydmc.ai";

        [HttpGet("billing/summary")]
        public async Task<IActionResult> GetSummary(CancellationToken ct)
            => Ok(await _service.GetBillingSummaryAsync(_tenantContext.TenantId, ct));

        [HttpPost("billing/change-plan")]
        public async Task<IActionResult> ChangePlan([FromBody] ChangePlanRequest req, CancellationToken ct)
        {
            if (CurrentRole is not ("Administrator" or "SuperAdmin"))
                return StatusCode(403, new { error = "Administrator role required." });

            var whReq = new BillingWebhookRequest(
                WebhookEventId: $"plan-change-{_tenantContext.TenantId}-{req.PlanKey}-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                EventType: "subscription.plan_changed",
                TenantId: _tenantContext.TenantId,
                PlanKey: req.PlanKey,
                Provider: req.BillingProvider ?? "B2BInvoice");

            var res = await _service.ProcessWebhookAsync(whReq, ct);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        [HttpPost("billing/webhooks/stripe")]
        public async Task<IActionResult> StripeWebhook([FromBody] BillingWebhookRequest req, CancellationToken ct)
        {
            var res = await _service.ProcessWebhookAsync(req, ct);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        [HttpPost("tenant/portability/export")]
        public async Task<IActionResult> ExportPortabilityZip(CancellationToken ct)
        {
            if (CurrentRole is not ("Administrator" or "SuperAdmin"))
                return StatusCode(403, new { error = "Administrator role required for GDPR data portability export." });

            var bytes = await _service.BuildPortabilityZipAsync(_tenantContext.TenantId, ct);
            var fileName = $"mydmc-tenant-{_tenantContext.TenantId}-export-{DateTime.UtcNow:yyyyMMdd}.zip";
            return File(bytes, "application/zip", fileName);
        }

        [HttpPost("platform/tenants/{id:int}/gdpr-offboard")]
        public async Task<IActionResult> GdprOffboard(int id, [FromBody] GdprOffboardRequest req, CancellationToken ct)
        {
            if (!string.Equals(CurrentRole, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
                return StatusCode(403, new { error = "SuperAdmin role required." });

            if (!string.Equals(req.ConfirmationToken, $"CONFIRM-PURGE-{id}", StringComparison.Ordinal))
                return BadRequest(new { error = $"Dual confirmation required: ConfirmationToken must equal 'CONFIRM-PURGE-{id}'." });

            if (string.IsNullOrWhiteSpace(req.Reason))
                return BadRequest(new { error = "Audit reason is required." });

            var res = await _service.OffboardTenantGdprAsync(id, CurrentEmail, req.Reason, ct);
            return res.Success ? Ok(res) : BadRequest(res);
        }
    }
}
