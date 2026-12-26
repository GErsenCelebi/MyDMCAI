using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    [Route("api/cashflow/what-if")]
    [ApiController]
    [MyDmc.Api.Filters.RequiresCapability("Finance.WhatIfScenarioSimulator")]
    public class WhatIfScenarioController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public WhatIfScenarioController(MyDmcDbContext context)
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

        private static bool CanSave(string role) =>
            role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
            || role.Equals("Accountant", StringComparison.OrdinalIgnoreCase);

        [HttpPost("simulate")]
        public async Task<IActionResult> Simulate([FromBody] WhatIfSimulationRequest req, CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            return Ok(await new WhatIfScenarioService(_context).SimulateAsync(req ?? new WhatIfSimulationRequest(), ct));
        }

        [HttpGet("scenarios")]
        public async Task<IActionResult> GetScenarios(CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsAuthorized(role)) return StatusCode(403, new { error = "Access Denied." });
            return Ok(await new WhatIfScenarioService(_context).GetSavedScenariosAsync(ct));
        }

        [HttpPost("scenarios")]
        public async Task<IActionResult> SaveScenario([FromBody] CashFlowScenario scenario, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanSave(role)) return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can save scenarios." });
            return Ok(await new WhatIfScenarioService(_context).SaveScenarioAsync(scenario, email, ct));
        }

        [HttpDelete("scenarios/{id:int}")]
        public async Task<IActionResult> DeleteScenario(int id, CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!CanSave(role)) return StatusCode(403, new { error = "Access Denied." });
            var ok = await new WhatIfScenarioService(_context).DeleteScenarioAsync(id, ct);
            return ok ? NoContent() : NotFound();
        }
    }
}
