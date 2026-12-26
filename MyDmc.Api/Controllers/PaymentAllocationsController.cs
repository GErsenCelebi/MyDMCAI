using System;
using System.Linq;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/finance/allocations")]
    public class PaymentAllocationsController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IMediator? _mediator;

        public PaymentAllocationsController(MyDmcDbContext context, IMediator? mediator = null)
        {
            _context = context;
            _mediator = mediator;
        }

        private string CurrentRole => (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
        private string ActorEmail => Request?.Headers["X-User-Email"].FirstOrDefault() ?? "accountant@uno-dmc.cz";

        private bool CanAllocate() =>
            string.Equals(CurrentRole, "Administrator", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "Accountant", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "Manager", StringComparison.OrdinalIgnoreCase)
            || string.Equals(CurrentRole, "TourAdmin", StringComparison.OrdinalIgnoreCase);

        // GET: api/finance/allocations?projectId=&tourId=
        [HttpGet]
        public async Task<IActionResult> GetAllocations([FromQuery] int? projectId = null, [FromQuery] int? tourId = null)
        {
            if (string.Equals(CurrentRole, "Guide", StringComparison.OrdinalIgnoreCase))
                return StatusCode(403, new { error = "Forbidden." });

            var query = _context.PaymentAllocations.AsNoTracking().AsQueryable();
            if (projectId.HasValue) query = query.Where(a => a.ProjectId == projectId.Value);
            if (tourId.HasValue) query = query.Where(a => a.TourId == tourId.Value);
            return Ok(await query.OrderByDescending(a => a.AllocatedAtUtc).ToListAsync());
        }

        // POST: api/finance/allocations
        [HttpPost]
        public async Task<IActionResult> Allocate([FromBody] AllocatePaymentRequest request)
        {
            if (!CanAllocate()) return StatusCode(403, new { error = "Forbidden: Guides cannot allocate payments." });
            if (request == null) return BadRequest(new { error = "Payload required." });

            try
            {
                var svc = new PaymentAllocationService(_context, _mediator);
                var result = await svc.AllocatePaymentAsync(request, ActorEmail);
                return Ok(result);
            }
            catch (AllocationValidationException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        // POST: api/finance/allocations/drawdown-project-deposit
        [HttpPost("drawdown-project-deposit")]
        public async Task<IActionResult> DrawdownProjectDeposit([FromBody] DrawdownProjectDepositRequest request)
        {
            if (!CanAllocate()) return StatusCode(403, new { error = "Forbidden: Guides cannot allocate deposit pools." });
            if (request == null) return BadRequest(new { error = "Payload required." });

            try
            {
                var svc = new PaymentAllocationService(_context, _mediator);
                var result = await svc.DrawdownProjectDepositAsync(request, ActorEmail);
                return Ok(result);
            }
            catch (AllocationValidationException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }
    }
}
