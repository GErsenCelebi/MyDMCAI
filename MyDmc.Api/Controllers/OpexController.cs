using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    public class PayOpexItemRequest
    {
        public int TreasuryAccountId { get; set; }
    }

    public class MaterializeOpexRequest
    {
        public int HorizonDays { get; set; } = 180;
    }

    [Route("api/[controller]")]
    [ApiController]
    public class OpexController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public OpexController(MyDmcDbContext context)
        {
            _context = context;
        }

        private (string Email, string Role) GetActor()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? "system@uno-dmc.cz").Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return (email, role);
        }

        [HttpGet("summary")]
        [HttpGet("items")]
        public async Task<IActionResult> GetWorkspace([FromQuery] string? month = null, CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.GetWorkspaceAsync(role, month, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpGet("payroll-items")]
        public async Task<IActionResult> GetPayrollItems(CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.GetPayrollItemsStrictAsync(role, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("items")]
        public async Task<IActionResult> CreateItem([FromBody] CreateOpexItemRequest req, CancellationToken ct = default)
        {
            var (email, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.CreateItemAsync(req, email, role, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("templates")]
        public async Task<IActionResult> CreateTemplate([FromBody] CreateOpexTemplateRequest req, CancellationToken ct = default)
        {
            var (email, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.CreateTemplateAsync(req, email, role, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("materialize")]
        public async Task<IActionResult> Materialize([FromBody] MaterializeOpexRequest? req = null, CancellationToken ct = default)
        {
            var (email, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.MaterializeHorizonAsync(req?.HorizonDays ?? 180, email, role, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("items/{id:int}/pay")]
        public async Task<IActionResult> PayItem(int id, [FromBody] PayOpexItemRequest req, CancellationToken ct = default)
        {
            var (email, role) = GetActor();
            try
            {
                var svc = new OpexManagementService(_context);
                return Ok(await svc.PayItemAsync(id, req.TreasuryAccountId, email, role, ct));
            }
            catch (OpexDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }
    }
}
