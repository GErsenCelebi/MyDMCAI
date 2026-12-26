using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    public class BankStatementRawImportRequest
    {
        public int TreasuryAccountId { get; set; }
        public string FileName { get; set; } = "statement.csv";
        public string RawContent { get; set; } = string.Empty;
    }

    [Route("api/[controller]")]
    [ApiController]
    public class TreasuryController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService? _ledgerService;

        public TreasuryController(MyDmcDbContext context, ITourFinancialLedgerService? ledgerService = null)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        private (string Email, string Role) GetActor()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? "system@uno-dmc.cz").Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return (email, role);
        }

        private bool IsTreasuryAuthorized(string role)
        {
            return role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Accountant", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Manager", StringComparison.OrdinalIgnoreCase);
        }

        private bool CanMutateTreasury(string role)
        {
            return role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Accountant", StringComparison.OrdinalIgnoreCase);
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary(CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsTreasuryAuthorized(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Accountants, and Managers can inspect Treasury balances." });
            }
            var svc = new TreasuryAccountService(_context, _ledgerService);
            return Ok(await svc.GetSummaryAsync(ct));
        }

        [HttpGet("accounts")]
        public async Task<IActionResult> GetAccounts(CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsTreasuryAuthorized(role))
            {
                return StatusCode(403, new { error = "Access Denied." });
            }
            var svc = new TreasuryAccountService(_context, _ledgerService);
            var summary = await svc.GetSummaryAsync(ct);
            return Ok(summary.Accounts);
        }

        [HttpPost("accounts")]
        public async Task<IActionResult> CreateAccount([FromBody] CreateTreasuryAccountRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can create treasury accounts." });
            }
            try
            {
                var svc = new TreasuryAccountService(_context, _ledgerService);
                return Ok(await svc.CreateAccountAsync(req, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetTransactions(
            [FromQuery] int? accountId = null,
            [FromQuery] TreasuryReconciliationState? state = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] int take = 200,
            CancellationToken ct = default)
        {
            var (_, role) = GetActor();
            if (!IsTreasuryAuthorized(role))
            {
                return StatusCode(403, new { error = "Access Denied." });
            }
            var svc = new TreasuryAccountService(_context, _ledgerService);
            return Ok(await svc.GetTransactionsAsync(accountId, state, from, to, take, ct));
        }

        [HttpPost("transactions")]
        public async Task<IActionResult> RecordTransaction([FromBody] CreateTreasuryTransactionRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can record treasury movements." });
            }
            try
            {
                var svc = new TreasuryAccountService(_context, _ledgerService);
                return Ok(await svc.RecordTransactionAsync(req, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("transfer")]
        public async Task<IActionResult> Transfer([FromBody] TransferBetweenAccountsRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can execute treasury transfers." });
            }
            try
            {
                var svc = new TreasuryAccountService(_context, _ledgerService);
                var (outgoing, incoming) = await svc.TransferBetweenAccountsAsync(req, email, role, ct);
                return Ok(new { outgoing, incoming });
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("transactions/{id:int}/reconcile")]
        public async Task<IActionResult> ReconcileTransaction(int id, [FromBody] ReconcileTransactionRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied." });
            }
            try
            {
                var svc = new TreasuryAccountService(_context, _ledgerService);
                return Ok(await svc.ReconcileTransactionAsync(id, req, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("bank-import")]
        public async Task<IActionResult> ImportRawStatement([FromBody] BankStatementRawImportRequest req, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can import bank statements." });
            }
            try
            {
                var svc = new BankStatementImportService(_context);
                return Ok(await svc.ImportStatementAsync(req.TreasuryAccountId, req.FileName, req.RawContent, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpPost("bank-import/upload")]
        public async Task<IActionResult> UploadStatementFile([FromForm] int treasuryAccountId, IFormFile file, CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied." });
            }
            if (file == null || file.Length == 0)
            {
                return BadRequest(new { error = "Bank statement file is required." });
            }

            try
            {
                using var reader = new StreamReader(file.OpenReadStream());
                string rawContent = await reader.ReadToEndAsync(ct);
                var svc = new BankStatementImportService(_context);
                return Ok(await svc.ImportStatementAsync(treasuryAccountId, file.FileName, rawContent, email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        [HttpGet("guide-cash-queue")]
        public async Task<IActionResult> GetGuideCashQueue(CancellationToken ct)
        {
            var (_, role) = GetActor();
            if (!IsTreasuryAuthorized(role))
            {
                return StatusCode(403, new { error = "Access Denied." });
            }
            var svc = new TreasuryAccountService(_context, _ledgerService);
            return Ok(await svc.GetGuideCashQueueAsync(ct));
        }

        [HttpPost("guide-cash-handover/{tourId:int}")]
        public async Task<IActionResult> SettleGuideCashHandover(
            int tourId,
            [FromBody] SettleGuideCashHandoverRequest? req,
            CancellationToken ct)
        {
            var (email, role) = GetActor();
            if (!CanMutateTreasury(role))
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators and Accountants can settle physical Guide Cash Handovers." });
            }
            try
            {
                var svc = new TreasuryAccountService(_context, _ledgerService);
                return Ok(await svc.SettleGuideCashHandoverAsync(tourId, req ?? new SettleGuideCashHandoverRequest(), email, role, ct));
            }
            catch (TreasuryDomainException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }
    }
}
