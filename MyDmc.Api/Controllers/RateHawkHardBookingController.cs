using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.ItineraryCopilot;

namespace MyDmc.Api.Controllers
{
    [Route("api/ratehawk/hard-booking")]
    [ApiController]
    [MyDmc.Api.Filters.RequiresCapability("Sourcing.RateHawkLiveHardBooking")]
    public class RateHawkHardBookingController : ControllerBase
    {
        private readonly RateHawkHardBookingService _service;

        public RateHawkHardBookingController(RateHawkHardBookingService service)
        {
            _service = service;
        }

        [HttpGet("status")]
        public IActionResult GetStatus()
        {
            return Ok(_service.GetStatus());
        }

        [HttpPost("prebook-preview")]
        public async Task<IActionResult> PrebookPreview([FromBody] HardBookingPreviewRequest req, CancellationToken ct)
        {
            try
            {
                return Ok(await _service.PrebookPreviewAsync(req, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("commit")]
        public async Task<IActionResult> Commit([FromBody] HardBookingCommitRequest req, CancellationToken ct)
        {
            req.ActorEmail ??= Request?.Headers["X-User-Email"].FirstOrDefault();
            req.ActorName ??= Request?.Headers["X-User-Name"].FirstOrDefault();
            req.ActorRole ??= Request?.Headers["X-User-Role"].FirstOrDefault();
            try
            {
                return Ok(await _service.CommitHardBookingAsync(req, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("cancel")]
        public async Task<IActionResult> Cancel([FromBody] HardBookingCancelRequest req, CancellationToken ct)
        {
            req.ActorEmail ??= Request?.Headers["X-User-Email"].FirstOrDefault();
            req.ActorName ??= Request?.Headers["X-User-Name"].FirstOrDefault();
            req.ActorRole ??= Request?.Headers["X-User-Role"].FirstOrDefault();
            try
            {
                return Ok(await _service.CancelHardBookingAsync(req, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }
    }
}
