using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    public class RescheduleMilestoneRequest
    {
        public int MilestoneId { get; set; }
        public DateTime NewDueDate { get; set; }
    }

    [Route("api/cashflow")]
    [ApiController]
    public class CashFlowForecastController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public CashFlowForecastController(MyDmcDbContext context)
        {
            _context = context;
        }

        private (string Email, string Role) GetActor()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? "system@uno-dmc.cz").Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return (email, role);
        }

        private static bool IsAuthorized(string role) =>
            role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
            || role.Equals("Accountant", StringComparison.OrdinalIgnoreCase)
            || role.Equals("Manager", StringComparison.OrdinalIgnoreCase);

        private static bool CanWrite(string role) =>
            role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
            || role.Equals("Accountant", StringComparison.OrdinalIgnoreCase);

        [HttpGet("fx-rates")]
        public async Task<IActionResult> GetFxRates(CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            return Ok(await new FxRateService(_context).GetLatestRatesAsync(ct));
        }

        [HttpPost("fx-rates")]
        public async Task<IActionResult> UpsertFxRate([FromBody] UpsertFxRateRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanWrite(role)) return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can override FX rates." });
            try
            {
                return Ok(await new FxRateService(_context).UpsertOverrideAsync(req, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpGet("calendar")]
        public async Task<IActionResult> GetCalendar(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string granularity = "weekly",
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m,
            CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            return Ok(await new CashFlowForecastService(_context)
                .BuildLiquidityCalendarAsync(from, to, granularity, includeProposals, proposalProbabilityPct, ct));
        }

        [HttpPost("calendar/reschedule-milestone")]
        public async Task<IActionResult> RescheduleMilestone([FromBody] RescheduleMilestoneRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanWrite(role)) return StatusCode(403, new { error = "Access Denied." });
            try
            {
                return Ok(await new CashFlowForecastService(_context)
                    .RescheduleMilestoneAsync(req.MilestoneId, req.NewDueDate, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpGet("forecast")]
        public async Task<IActionResult> GetRollingForecast(
            [FromQuery] int horizonDays = 90,
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m,
            CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            return Ok(await new CashFlowForecastService(_context)
                .BuildRollingForecastAsync(horizonDays, includeProposals, proposalProbabilityPct, ct));
        }

        [HttpGet("deficit-radar")]
        public async Task<IActionResult> GetDeficitRadar(
            [FromQuery] int horizonDays = 90,
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m,
            CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            var forecast = await new CashFlowForecastService(_context)
                .BuildRollingForecastAsync(horizonDays, includeProposals, proposalProbabilityPct, ct);
            return Ok(new
            {
                forecast.HorizonDays,
                forecast.StartingLiquidityEur,
                forecast.ProjectedEndingLiquidityEur,
                forecast.LowestProjectedBalanceEur,
                Alerts = forecast.DeficitAlerts,
                ByCurrency = forecast.ByCurrency
            });
        }
    }
}
