using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Integrations;

namespace MyDmc.Api.Controllers
{
    [Route("api/settings/integrations/itinerary-hotel-provider")]
    [ApiController]
    public class IntegrationSettingsController : ControllerBase
    {
        private readonly ItineraryHotelProviderSettingsService _service;

        public IntegrationSettingsController(ItineraryHotelProviderSettingsService service)
        {
            _service = service;
        }

        private (string Email, string Role, bool IsAdmin) GetCaller()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? string.Empty).Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            bool isAdmin = role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                           || role.Equals("Admin", StringComparison.OrdinalIgnoreCase);
            return (email, role, isAdmin);
        }

        [HttpGet]
        public async Task<IActionResult> Get(CancellationToken ct)
        {
            var (_, _, isAdmin) = GetCaller();
            if (!isAdmin) return StatusCode(403, new { error = "Forbidden: Only Administrators can inspect external integration credentials." });
            return Ok(await _service.GetMaskedAsync(ct));
        }

        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateItineraryHotelProviderRequest req, CancellationToken ct)
        {
            var (email, role, isAdmin) = GetCaller();
            if (!isAdmin) return StatusCode(403, new { error = "Forbidden: Only Administrators can modify external integration credentials." });
            return Ok(await _service.SaveAsync(req ?? new UpdateItineraryHotelProviderRequest(), email, role, ct));
        }

        [HttpPost("test-connection")]
        public async Task<IActionResult> TestConnection(CancellationToken ct)
        {
            var (email, role, isAdmin) = GetCaller();
            if (!isAdmin) return StatusCode(403, new { error = "Forbidden: Only Administrators can test external integration credentials." });
            return Ok(await _service.TestConnectionAsync(email, role, ct));
        }
    }
}
