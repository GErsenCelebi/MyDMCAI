using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Finance;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    /// <summary>
    /// Sprint M12 (#81): 4-Tier Self-Learning Invoice-to-Expense Matching &amp; Alias Memory API.
    /// </summary>
    [ApiController]
    [Route("api")]
    public class InvoiceMatchingController : ControllerBase
    {
        private readonly IInvoiceExpenseMatcherService _matcher;
        private readonly ITenantContext _tenantContext;

        public InvoiceMatchingController(IInvoiceExpenseMatcherService matcher, ITenantContext tenantContext)
        {
            _matcher = matcher;
            _tenantContext = tenantContext;
        }

        private int ActiveTenantId => _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;

        private FinanceActorInfo ResolveActor()
        {
            int? uid = null;
            if (int.TryParse(Request?.Headers["X-User-Id"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed))
                uid = parsed;
            var rawName = Request?.Headers["X-User-Name"].FirstOrDefault();
            var name = !string.IsNullOrWhiteSpace(rawName) ? Uri.UnescapeDataString(rawName) : (User?.Identity?.Name ?? "User");
            var email = Request?.Headers["X-User-Email"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            var role = Request?.Headers["X-User-Role"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Role) ?? "User";
            return new FinanceActorInfo(uid, name, email, role);
        }

        [HttpPost("tours/{tourId:int}/invoices/match-candidates")]
        public async Task<IActionResult> SuggestMatchCandidates(int tourId, [FromBody] MatchCandidatesRequest req, CancellationToken ct)
        {
            var candidates = await _matcher.SuggestMatchesAsync(ActiveTenantId, tourId, req ?? new MatchCandidatesRequest(), ct);
            return Ok(new { tourId, count = candidates.Count, candidates });
        }

        [HttpPost("tours/{tourId:int}/invoices/links")]
        public async Task<IActionResult> CreateLink(int tourId, [FromBody] CreateInvoiceServiceLinkRequest req, CancellationToken ct)
        {
            if (req == null || req.InvoiceId <= 0 || req.TourServiceId <= 0)
                return BadRequest(new { error = "InvoiceId and TourServiceId are required." });

            var res = await _matcher.CreateLinkAsync(ActiveTenantId, tourId, req, ResolveActor(), ct);
            if (!res.Success) return StatusCode(res.StatusCode, new { error = res.Error });
            return Ok(new { link = res.Link, learnedAlias = res.LearnedAlias });
        }

        [HttpDelete("tours/{tourId:int}/invoice-links/{linkId:int}")]
        public async Task<IActionResult> DeleteLink(int tourId, int linkId, CancellationToken ct)
        {
            var res = await _matcher.DeleteLinkAsync(ActiveTenantId, tourId, linkId, ResolveActor(), ct);
            if (!res.Success) return NotFound(new { error = res.Error });
            return Ok(new { deleted = true, linkId });
        }

        [HttpGet("finance/invoice-aliases")]
        public async Task<IActionResult> ListAliases(CancellationToken ct)
        {
            var items = await _matcher.ListAliasesAsync(ActiveTenantId, ct);
            return Ok(items);
        }

        [HttpDelete("finance/invoice-aliases/{id:int}")]
        public async Task<IActionResult> DeleteAlias(int id, CancellationToken ct)
        {
            var ok = await _matcher.DeleteAliasAsync(ActiveTenantId, id, ct);
            return ok ? Ok(new { deleted = true, id }) : NotFound(new { error = "Alias not found." });
        }
    }
}
