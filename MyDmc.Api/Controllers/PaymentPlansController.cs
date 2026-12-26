using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api")]
    public class PaymentPlansController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService? _ledgerService;

        public PaymentPlansController(MyDmcDbContext context, ITourFinancialLedgerService? ledgerService = null)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        private string CurrentRole => (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();

        private bool IsFinanceWriteAllowed() =>
            string.Equals(CurrentRole, "Administrator", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "Accountant", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "Manager", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "TourAdmin", StringComparison.OrdinalIgnoreCase);

        // GET: api/payment-plans/templates?direction=1
        [HttpGet("payment-plans/templates")]
        public async Task<IActionResult> GetTemplates([FromQuery] CashflowDirection? direction = null)
        {
            var engine = new PaymentPlanEngineService(_context, _ledgerService);
            await engine.EnsureDefaultTemplatesSeededAsync();

            var query = _context.PaymentPlanTemplates
                .Include(t => t.Rules.OrderBy(r => r.SequenceNo))
                .Where(t => t.IsActive)
                .AsQueryable();

            if (direction.HasValue)
            {
                query = query.Where(t => t.Direction == direction.Value);
            }

            var items = await query.OrderBy(t => t.Direction).ThenByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync();
            return Ok(items);
        }

        // POST: api/payment-plans/templates
        [HttpPost("payment-plans/templates")]
        public async Task<IActionResult> CreateTemplate([FromBody] PaymentPlanTemplate template)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden." });
            if (template == null || string.IsNullOrWhiteSpace(template.Name))
                return BadRequest(new { error = "Template name is required." });

            template.Id = 0;
            template.CreatedAtUtc = DateTime.UtcNow;
            if (template.Rules != null)
            {
                int seq = 1;
                foreach (var r in template.Rules)
                {
                    r.Id = 0;
                    if (r.SequenceNo <= 0) r.SequenceNo = seq;
                    seq++;
                }
            }

            _context.PaymentPlanTemplates.Add(template);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetTemplates), new { id = template.Id }, template);
        }

        // PUT: api/payment-plans/templates/5
        [HttpPut("payment-plans/templates/{id}")]
        public async Task<IActionResult> UpdateTemplate(int id, [FromBody] PaymentPlanTemplate updated)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden." });
            var existing = await _context.PaymentPlanTemplates.Include(t => t.Rules).FirstOrDefaultAsync(t => t.Id == id);
            if (existing == null) return NotFound();

            existing.Name = updated.Name;
            existing.Direction = updated.Direction;
            existing.CounterpartyType = updated.CounterpartyType;
            existing.IsDefault = updated.IsDefault;
            existing.IsActive = updated.IsActive;

            if (updated.Rules != null)
            {
                _context.PaymentPlanInstallmentRules.RemoveRange(existing.Rules);
                existing.Rules = updated.Rules.Select((r, idx) => new PaymentPlanInstallmentRule
                {
                    TemplateId = existing.Id,
                    SequenceNo = r.SequenceNo > 0 ? r.SequenceNo : idx + 1,
                    Label = r.Label,
                    MilestoneStage = r.MilestoneStage,
                    Percentage = r.Percentage,
                    AnchorType = r.AnchorType,
                    OffsetDays = r.OffsetDays
                }).ToList();
            }

            await _context.SaveChangesAsync();
            return Ok(existing);
        }

        // DELETE: api/payment-plans/templates/5
        [HttpDelete("payment-plans/templates/{id}")]
        public async Task<IActionResult> DeleteTemplate(int id)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden." });
            var existing = await _context.PaymentPlanTemplates.FindAsync(id);
            if (existing == null) return NotFound();
            _context.PaymentPlanTemplates.Remove(existing);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        // POST: api/tours/5/payment-plans/generate  &  api/tours/5/payment-plans/generate-ar
        [HttpPost("tours/{tourId}/payment-plans/generate")]
        [HttpPost("tours/{tourId}/payment-plans/generate-ar")]
        public async Task<IActionResult> GenerateArPlan(int tourId, [FromBody] GenerateArPlanRequest? request = null)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden: Guides cannot generate AR payment plans." });

            try
            {
                var engine = new PaymentPlanEngineService(_context, _ledgerService);
                var created = await engine.GenerateArPlanAsync(tourId, request ?? new GenerateArPlanRequest());
                return StatusCode(201, new
                {
                    tourId,
                    count = created.Count,
                    totalPlanned = Math.Round(created.Sum(m => m.Amount), 2),
                    milestones = created
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { error = ex.Message });
            }
            catch (InvalidOperationException ex) when (ex.Message == "TOUR_ACCOUNTING_CLOSED")
            {
                return Conflict(new { code = "TOUR_ACCOUNTING_CLOSED", error = "Tour accounting is closed. Cannot modify payment plans while sealed." });
            }
            catch (InvalidOperationException ex) when (ex.Message == "ZERO_REVENUE")
            {
                return BadRequest(new { error = "Contracted package revenue must be greater than zero to generate an AR plan." });
            }
        }

        // POST: api/tours/5/payment-plans/generate-supplier-ap & api/tours/5/payment-plans/generate-ap
        [HttpPost("tours/{tourId}/payment-plans/generate-supplier-ap")]
        [HttpPost("tours/{tourId}/payment-plans/generate-ap")]
        public async Task<IActionResult> GenerateApPlan(int tourId, [FromBody] GenerateApPlanRequest? request = null)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden: Guides cannot schedule supplier payables." });

            try
            {
                var engine = new PaymentPlanEngineService(_context, _ledgerService);
                var created = await engine.GenerateApPlanFromServicesAsync(tourId, request);
                return StatusCode(201, new
                {
                    tourId,
                    count = created.Count,
                    totalPlanned = Math.Round(created.Sum(m => m.Amount), 2),
                    milestones = created
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { error = ex.Message });
            }
            catch (InvalidOperationException ex) when (ex.Message == "TOUR_ACCOUNTING_CLOSED")
            {
                return Conflict(new { code = "TOUR_ACCOUNTING_CLOSED", error = "Tour accounting is closed. Cannot modify payment plans while sealed." });
            }
        }

        // POST: api/tours/5/payment-plans/rebalance-ar
        [HttpPost("tours/{tourId}/payment-plans/rebalance-ar")]
        public async Task<IActionResult> RebalanceAr(int tourId)
        {
            if (!IsFinanceWriteAllowed()) return StatusCode(403, new { error = "Forbidden." });

            try
            {
                var engine = new PaymentPlanEngineService(_context, _ledgerService);
                var updated = await engine.RebalanceFinalArInstallmentAsync(tourId);
                if (updated == null) return NotFound(new { error = $"Tour #{tourId} not found or no AR milestones to rebalance." });
                return Ok(updated);
            }
            catch (InvalidOperationException ex) when (ex.Message == "TOUR_ACCOUNTING_CLOSED")
            {
                return Conflict(new { code = "TOUR_ACCOUNTING_CLOSED", error = "Tour accounting is closed." });
            }
        }

        // GET: api/tours/5/cashflow-summary
        [HttpGet("tours/{tourId}/cashflow-summary")]
        public async Task<IActionResult> GetTourCashflowSummary(int tourId)
        {
            if (string.Equals(CurrentRole, "Guide", StringComparison.OrdinalIgnoreCase))
                return StatusCode(403, new { error = "Guides are not permitted to access tour cashflow summaries." });

            var engine = new PaymentPlanEngineService(_context, _ledgerService);
            var summary = await engine.GetTourCashflowSummaryAsync(tourId);
            if (summary == null) return NotFound(new { error = $"Tour #{tourId} not found." });
            return Ok(summary);
        }

        // GET: api/counterparties/lookup
        [HttpGet("counterparties/lookup")]
        public async Task<IActionResult> LookupCounterparties([FromQuery] string? type = null, [FromQuery] string? search = null)
        {
            var resolver = new UnifiedCounterpartyResolver(_context);
            var items = await resolver.GetDirectoryAsync(type, search);
            return Ok(items);
        }
    }
}
