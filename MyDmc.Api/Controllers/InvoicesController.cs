using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class InvoicesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService? _ledgerService;
        private readonly IMediator? _mediator;
        private readonly IFeatureFlagService? _featureFlags;

        public InvoicesController(
            MyDmcDbContext context,
            ITourFinancialLedgerService? ledgerService = null,
            IMediator? mediator = null,
            IFeatureFlagService? featureFlags = null)
        {
            _context = context;
            _ledgerService = ledgerService;
            _mediator = mediator;
            _featureFlags = featureFlags;
        }

        private string? GetCorrelationId() => Request?.Headers["X-Correlation-Id"].FirstOrDefault();

        private ITourFinancialLedgerService ResolveLedgerService() =>
            _ledgerService ?? new TourFinancialLedgerService(_context, _mediator, null, _featureFlags);

        // GET: api/Invoices?tourId=5
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Invoice>>> GetInvoices([FromQuery] int? tourId)
        {
            var query = _context.Invoices
                .Include(i => i.Lines)
                .AsQueryable();

            if (tourId.HasValue)
            {
                query = query.Where(i => i.TourId == tourId.Value);
            }

            return await query.ToListAsync();
        }

        // GET: api/Invoices/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Invoice>> GetInvoice(int id)
        {
            var invoice = await _context.Invoices
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == id);

            if (invoice == null)
            {
                return NotFound();
            }

            return invoice;
        }

        // PUT: api/Invoices/5
        [HttpPut("{id}")]
        public async Task<IActionResult> PutInvoice(int id, Invoice invoice)
        {
            if (id != invoice.Id)
            {
                return BadRequest();
            }

            var tour = invoice.TourId.HasValue
                ? await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == invoice.TourId.Value)
                : null;
            if (tour != null && tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot modify invoices while accounting is locked." });
            }

            _context.Entry(invoice).State = EntityState.Modified;

            try
            {
                await _context.SaveChangesAsync();
                if (invoice.TourId.HasValue)
                {
                    await ResolveLedgerService().RecalculateLedgerAsync(invoice.TourId.Value, "InvoiceUpdated", GetCorrelationId(), writeOutbox: false);
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!InvoiceExists(id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }

            return NoContent();
        }

        // POST: api/Invoices
        [HttpPost]
        public async Task<ActionResult<Invoice>> PostInvoice(Invoice invoice)
        {
            var tour = invoice.TourId.HasValue
                ? await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == invoice.TourId.Value)
                : null;
            if (tour != null && tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot create invoices while accounting is locked." });
            }

            if (invoice.Lines != null && invoice.Lines.Count > 0)
            {
                foreach (var line in invoice.Lines)
                {
                    if (line.LineTotal == 0m && line.Quantity != 0m && line.UnitPrice != 0m)
                    {
                        line.LineTotal = Math.Round(line.Quantity * line.UnitPrice, 2);
                    }
                }
                if (invoice.TotalAmount == 0m)
                {
                    invoice.TotalAmount = Math.Round(invoice.Lines.Sum(l => l.LineTotal), 2);
                }
            }

            // Sprint M12 (#80): Invoices default to Done on upload with full uploader attribution
            invoice.IsFinanciallyDone = true;
            var rawUserName = Request?.Headers["X-User-Name"].FirstOrDefault();
            invoice.UploadedByName = !string.IsNullOrWhiteSpace(rawUserName)
                ? Uri.UnescapeDataString(rawUserName)
                : (User?.Identity?.Name ?? "User");
            invoice.UploadedByRole = Request?.Headers["X-User-Role"].FirstOrDefault() ?? "User";
            if (int.TryParse(Request?.Headers["X-User-Id"].FirstOrDefault(), out var hdrUid))
                invoice.UploadedByUserId = hdrUid;
            invoice.UploadedAtUtc ??= DateTime.UtcNow;

            _context.Invoices.Add(invoice);
            await _context.SaveChangesAsync();

            if (tour != null && invoice.TourId.HasValue)
            {
                await ResolveLedgerService().RecalculateLedgerAsync(invoice.TourId.Value, "InvoiceCreated", GetCorrelationId(), writeOutbox: false);
            }

            return CreatedAtAction("GetInvoice", new { id = invoice.Id }, invoice);
        }

        // DELETE: api/Invoices/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteInvoice(int id)
        {
            var invoice = await _context.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id);
            if (invoice == null)
            {
                return NotFound();
            }

            var tour = invoice.TourId.HasValue
                ? await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == invoice.TourId.Value)
                : null;
            if (tour != null && tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot delete invoices while accounting is locked." });
            }

            int? tourId = invoice.TourId;
            if (invoice.Lines.Any())
            {
                _context.InvoiceLines.RemoveRange(invoice.Lines);
            }
            _context.Invoices.Remove(invoice);
            await _context.SaveChangesAsync();

            if (tour != null && tourId.HasValue)
            {
                await ResolveLedgerService().RecalculateLedgerAsync(tourId.Value, "InvoiceDeleted", GetCorrelationId(), writeOutbox: false);
            }

            return NoContent();
        }

        // POST: api/Invoices/5/reconcile
        [HttpPost("{id}/reconcile")]
        public async Task<IActionResult> ReconcileInvoice(int id)
        {
            var result = await ResolveLedgerService().ReconcileInvoiceAsync(id, GetCorrelationId());
            if (result == null)
            {
                return NotFound(new { error = $"Invoice #{id} not found." });
            }

            return Ok(result);
        }

        // POST: api/Invoices/backfill-lines
        [HttpPost("backfill-lines")]
        public async Task<IActionResult> BackfillInvoiceLines([FromQuery] int? tourId = null)
        {
            var result = await ResolveLedgerService().BackfillLegacyInvoiceLinesAsync(tourId);
            return Ok(result);
        }

        // GET: api/Invoices/tour/5/pohoda-ppd-preview
        [HttpGet("tour/{tourId}/pohoda-ppd-preview")]
        [MyDmc.Api.Filters.RequiresCapability("Accounting.PohodaXmlAdapter")]
        public async Task<IActionResult> GetPohodaPpdPreview(int tourId)
        {
            if (_featureFlags != null)
            {
                var pohodaEnabled = await _featureFlags.IsEnabledAsync("Accounting.PohodaXmlAdapter");
                if (!pohodaEnabled)
                {
                    return StatusCode(403, new
                    {
                        code = "CapabilityDisabled",
                        feature = "Accounting.PohodaXmlAdapter",
                        error = "POHODA XML accounting adapter is not enabled for this tenant."
                    });
                }
            }

            var preview = await ResolveLedgerService().BuildPohodaPpdPreviewAsync(tourId);
            if (preview == null)
            {
                return NotFound(new { error = $"Tour #{tourId} not found." });
            }

            return Ok(preview);
        }

        private bool InvoiceExists(int id)
        {
            return _context.Invoices.Any(e => e.Id == id);
        }
    }
}
