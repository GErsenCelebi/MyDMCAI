using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class TreasuryDomainException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public TreasuryDomainException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    public class TreasurySummaryDto
    {
        public decimal TotalLiquidityEur { get; set; }
        public decimal BankLiquidityEur { get; set; }
        public decimal SafeLiquidityEur { get; set; }
        public decimal PosClearingEur { get; set; }
        public decimal GuideCashInTransitEur { get; set; }
        public int UnreconciledBankLinesCount { get; set; }
        public int PendingHandoverToursCount { get; set; }
        public List<TreasuryAccountDto> Accounts { get; set; } = new();
    }

    public class TreasuryAccountDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public TreasuryAccountType AccountType { get; set; }
        public string AccountTypeLabel { get; set; } = string.Empty;
        public string Currency { get; set; } = "EUR";
        public string? BankName { get; set; }
        public string? Iban { get; set; }
        public string? SwiftBic { get; set; }
        public decimal OpeningBalance { get; set; }
        public decimal CurrentBalance { get; set; }
        public decimal BalanceEur { get; set; }
        public decimal MinimumBufferThreshold { get; set; }
        public bool BelowBufferThreshold { get; set; }
        public bool AllowOverdraft { get; set; }
        public bool IsActive { get; set; }
    }

    public class CreateTreasuryAccountRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public TreasuryAccountType AccountType { get; set; } = TreasuryAccountType.BankAccount;
        public string Currency { get; set; } = "EUR";
        public string? BankName { get; set; }
        public string? Iban { get; set; }
        public string? SwiftBic { get; set; }
        public decimal OpeningBalance { get; set; }
        public decimal MinimumBufferThreshold { get; set; }
        public bool AllowOverdraft { get; set; } = true;
    }

    public class CreateTreasuryTransactionRequest
    {
        public int TreasuryAccountId { get; set; }
        public DateTime? TransactionDate { get; set; }
        public TreasuryTransactionDirection Direction { get; set; } = TreasuryTransactionDirection.Inflow;
        public decimal Amount { get; set; }
        public string? Currency { get; set; }
        public decimal? ExchangeRateToEur { get; set; }
        public decimal? ExchangeRateToCzk { get; set; }
        public string CounterpartyName { get; set; } = string.Empty;
        public string? VariableSymbol { get; set; }
        public int? LinkedTourId { get; set; }
        public int? LinkedProjectId { get; set; }
        public string? InternalVoucherNo { get; set; }
        public string? Notes { get; set; }
    }

    public class TransferBetweenAccountsRequest
    {
        public int FromAccountId { get; set; }
        public int ToAccountId { get; set; }
        public decimal Amount { get; set; }
        public decimal? TargetAmount { get; set; }
        public decimal? FxRate { get; set; }
        public DateTime? TransactionDate { get; set; }
        public string? Notes { get; set; }
    }

    public class ReconcileTransactionRequest
    {
        public int? MilestoneId { get; set; }
        public int? InvoiceId { get; set; }
        public bool MarkIgnored { get; set; } = false;
        public string? Notes { get; set; }
    }

    public class GuideCashQueueItemDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string TourName { get; set; } = string.Empty;
        public int? GuideId { get; set; }
        public string GuideName { get; set; } = string.Empty;
        public decimal GrossCashEur { get; set; }
        public decimal ExcludedCreditCardEur { get; set; }
        public decimal ExcludedAgencyOfficeEur { get; set; }
        public decimal GuideCommissionRatePct { get; set; }
        public decimal GuideCommissionEur { get; set; }
        public decimal ExpectedNetHandoverEur { get; set; }
        public decimal? ActualReceivedEur { get; set; }
        public decimal? VarianceEur { get; set; }
        public string Status { get; set; } = "InCustody";
        public string? VoucherNo { get; set; }
        public int CashTicketCount { get; set; }
        public int ExcludedNonCashCount { get; set; }
        public DateTime? ConfirmedAtUtc { get; set; }
        public string? ConfirmedBy { get; set; }
    }

    public class SettleGuideCashHandoverRequest
    {
        public int? TargetSafeAccountId { get; set; }
        public decimal? ActualReceivedEur { get; set; }
        public string? DiscrepancyNotes { get; set; }
    }

    public class TreasuryAccountService
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService? _ledgerService;

        public TreasuryAccountService(MyDmcDbContext context, ITourFinancialLedgerService? ledgerService = null)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public static decimal GetDefaultRateToEur(string? currency)
        {
            return (currency ?? "EUR").Trim().ToUpperInvariant() switch
            {
                "EUR" => 1.000000m,
                "CZK" => 0.040000m,
                "USD" => 0.920000m,
                "GBP" => 1.170000m,
                "TRY" => 0.027000m,
                _ => 1.000000m
            };
        }

        public static decimal GetDefaultRateToCzk(string? currency)
        {
            return (currency ?? "EUR").Trim().ToUpperInvariant() switch
            {
                "EUR" => 25.0000m,
                "CZK" => 1.0000m,
                "USD" => 23.0000m,
                "GBP" => 29.2500m,
                "TRY" => 0.6800m,
                _ => 25.0000m
            };
        }

        public async Task EnsureSeedAccountsAsync(CancellationToken ct = default)
        {
            if (await _context.TreasuryAccounts.AnyAsync(ct))
            {
                return;
            }

            var seeds = new[]
            {
                new TreasuryAccount
                {
                    Code = "CSOB-EUR",
                    Name = "CSOB Main EUR",
                    AccountType = TreasuryAccountType.BankAccount,
                    Currency = "EUR",
                    BankName = "CSOB Czech Republic",
                    Iban = "CZ6503000000190001234567",
                    SwiftBic = "CEKOCZPP",
                    OpeningBalance = 120000.00m,
                    CurrentBalance = 120000.00m,
                    MinimumBufferThreshold = 25000.00m,
                    AllowOverdraft = true,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new TreasuryAccount
                {
                    Code = "CSOB-CZK",
                    Name = "CSOB Operating CZK",
                    AccountType = TreasuryAccountType.BankAccount,
                    Currency = "CZK",
                    BankName = "CSOB Czech Republic",
                    Iban = "CZ1103000000190009876543",
                    SwiftBic = "CEKOCZPP",
                    OpeningBalance = 1250000.00m,
                    CurrentBalance = 1250000.00m,
                    MinimumBufferThreshold = 250000.00m,
                    AllowOverdraft = true,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new TreasuryAccount
                {
                    Code = "SAFE-EUR",
                    Name = "Prague HQ Physical Safe EUR",
                    AccountType = TreasuryAccountType.PhysicalSafe,
                    Currency = "EUR",
                    OpeningBalance = 15000.00m,
                    CurrentBalance = 15000.00m,
                    MinimumBufferThreshold = 2000.00m,
                    AllowOverdraft = false,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new TreasuryAccount
                {
                    Code = "SAFE-USD",
                    Name = "Prague HQ Physical Safe USD",
                    AccountType = TreasuryAccountType.PhysicalSafe,
                    Currency = "USD",
                    OpeningBalance = 8000.00m,
                    CurrentBalance = 8000.00m,
                    MinimumBufferThreshold = 1000.00m,
                    AllowOverdraft = false,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                }
            };

            _context.TreasuryAccounts.AddRange(seeds);
            await _context.SaveChangesAsync(ct);
        }

        public async Task<TreasurySummaryDto> GetSummaryAsync(CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);
            var accounts = await _context.TreasuryAccounts
                .AsNoTracking()
                .OrderBy(a => a.AccountType)
                .ThenBy(a => a.Id)
                .ToListAsync(ct);

            var accountDtos = accounts.Select(a =>
            {
                decimal rate = GetDefaultRateToEur(a.Currency);
                decimal balEur = Math.Round(a.CurrentBalance * rate, 2);
                return new TreasuryAccountDto
                {
                    Id = a.Id,
                    Code = a.Code,
                    Name = a.Name,
                    AccountType = a.AccountType,
                    AccountTypeLabel = a.AccountType.ToString(),
                    Currency = a.Currency,
                    BankName = a.BankName,
                    Iban = a.Iban,
                    SwiftBic = a.SwiftBic,
                    OpeningBalance = a.OpeningBalance,
                    CurrentBalance = a.CurrentBalance,
                    BalanceEur = balEur,
                    MinimumBufferThreshold = a.MinimumBufferThreshold,
                    BelowBufferThreshold = a.CurrentBalance < a.MinimumBufferThreshold,
                    AllowOverdraft = a.AllowOverdraft,
                    IsActive = a.IsActive
                };
            }).ToList();

            decimal bankEur = accountDtos.Where(a => a.AccountType == TreasuryAccountType.BankAccount).Sum(a => a.BalanceEur);
            decimal safeEur = accountDtos.Where(a => a.AccountType == TreasuryAccountType.PhysicalSafe).Sum(a => a.BalanceEur);
            decimal posEur = accountDtos.Where(a => a.AccountType == TreasuryAccountType.PosClearing).Sum(a => a.BalanceEur);

            var guideQueue = await GetGuideCashQueueAsync(ct);
            var pendingQueue = guideQueue.Where(q => q.Status == "InCustody").ToList();
            int unreconciledCount = await _context.TreasuryTransactions
                .AsNoTracking()
                .CountAsync(t => t.ReconciliationState == TreasuryReconciliationState.Unmatched, ct);

            return new TreasurySummaryDto
            {
                TotalLiquidityEur = Math.Round(bankEur + safeEur + posEur, 2),
                BankLiquidityEur = Math.Round(bankEur, 2),
                SafeLiquidityEur = Math.Round(safeEur, 2),
                PosClearingEur = Math.Round(posEur, 2),
                GuideCashInTransitEur = Math.Round(pendingQueue.Sum(q => q.ExpectedNetHandoverEur), 2),
                UnreconciledBankLinesCount = unreconciledCount,
                PendingHandoverToursCount = pendingQueue.Count,
                Accounts = accountDtos
            };
        }

        public async Task<TreasuryAccount> CreateAccountAsync(CreateTreasuryAccountRequest req, string actorEmail, string actorRole, CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);
            if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
            {
                throw new TreasuryDomainException(400, "INVALID_ACCOUNT", "Account Code and Name are required.");
            }
            string code = req.Code.Trim().ToUpperInvariant();
            if (await _context.TreasuryAccounts.AnyAsync(a => a.Code.ToUpper() == code, ct))
            {
                throw new TreasuryDomainException(409, "DUPLICATE_ACCOUNT_CODE", $"Treasury account code '{code}' already exists.");
            }
            if (req.AccountType == TreasuryAccountType.PhysicalSafe && req.OpeningBalance < 0m)
            {
                throw new TreasuryDomainException(422, "SAFE_NEGATIVE_BALANCE", "Physical safe cannot start with a negative balance.");
            }

            var account = new TreasuryAccount
            {
                Code = code,
                Name = req.Name.Trim(),
                AccountType = req.AccountType,
                Currency = string.IsNullOrWhiteSpace(req.Currency) ? "EUR" : req.Currency.Trim().ToUpperInvariant(),
                BankName = req.BankName?.Trim(),
                Iban = req.Iban?.Trim(),
                SwiftBic = req.SwiftBic?.Trim(),
                OpeningBalance = Math.Round(req.OpeningBalance, 2),
                CurrentBalance = Math.Round(req.OpeningBalance, 2),
                MinimumBufferThreshold = Math.Round(req.MinimumBufferThreshold, 2),
                AllowOverdraft = req.AccountType != TreasuryAccountType.PhysicalSafe && req.AllowOverdraft,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.TreasuryAccounts.Add(account);
            await _context.SaveChangesAsync(ct);
            await WriteAuditAsync(actorEmail, actorRole, "CREATE", "TreasuryAccount", account.Id.ToString(), $"Created treasury account {account.Code} ({account.Currency})", ct);
            return account;
        }

        public async Task<List<TreasuryTransaction>> GetTransactionsAsync(
            int? accountId = null,
            TreasuryReconciliationState? reconciliationState = null,
            DateTime? from = null,
            DateTime? to = null,
            int take = 200,
            CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);
            var q = _context.TreasuryTransactions
                .Include(t => t.TreasuryAccount)
                .AsNoTracking()
                .AsQueryable();

            if (accountId.HasValue) q = q.Where(t => t.TreasuryAccountId == accountId.Value);
            if (reconciliationState.HasValue) q = q.Where(t => t.ReconciliationState == reconciliationState.Value);
            if (from.HasValue) q = q.Where(t => t.TransactionDate >= from.Value);
            if (to.HasValue) q = q.Where(t => t.TransactionDate <= to.Value);

            return await q.OrderByDescending(t => t.TransactionDate)
                .ThenByDescending(t => t.Id)
                .Take(Math.Clamp(take, 1, 1000))
                .ToListAsync(ct);
        }

        public async Task<TreasuryTransaction> RecordTransactionAsync(
            CreateTreasuryTransactionRequest req,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);
            if (req.Amount <= 0m)
            {
                throw new TreasuryDomainException(400, "INVALID_AMOUNT", "Transaction amount must be positive.");
            }

            var account = await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == req.TreasuryAccountId, ct);
            if (account == null)
            {
                throw new TreasuryDomainException(404, "ACCOUNT_NOT_FOUND", $"Treasury account #{req.TreasuryAccountId} not found.");
            }

            decimal roundedAmt = Math.Round(req.Amount, 2);
            decimal signedDelta = req.Direction == TreasuryTransactionDirection.Outflow ? -roundedAmt : roundedAmt;

            if (req.Direction == TreasuryTransactionDirection.Outflow &&
                (!account.AllowOverdraft || account.AccountType == TreasuryAccountType.PhysicalSafe) &&
                account.CurrentBalance - roundedAmt < 0m)
            {
                throw new TreasuryDomainException(
                    422,
                    "INSUFFICIENT_FUNDS_SAFE",
                    $"Overdraft blocked on '{account.Name}' ({account.Code}). Current balance is {account.CurrentBalance:N2} {account.Currency}; cannot withdraw {roundedAmt:N2} {account.Currency}.");
            }

            string currency = string.IsNullOrWhiteSpace(req.Currency) ? account.Currency : req.Currency.Trim().ToUpperInvariant();
            string? voucher = req.InternalVoucherNo;
            if (string.IsNullOrWhiteSpace(voucher) && account.AccountType == TreasuryAccountType.PhysicalSafe)
            {
                voucher = $"SAFE-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            }

            account.CurrentBalance = Math.Round(account.CurrentBalance + signedDelta, 2);

            var tx = new TreasuryTransaction
            {
                TreasuryAccountId = account.Id,
                TransactionDate = req.TransactionDate ?? DateTime.UtcNow,
                Direction = req.Direction,
                Amount = roundedAmt,
                Currency = currency,
                ExchangeRateToEur = req.ExchangeRateToEur ?? GetDefaultRateToEur(currency),
                ExchangeRateToCzk = req.ExchangeRateToCzk ?? GetDefaultRateToCzk(currency),
                CounterpartyName = string.IsNullOrWhiteSpace(req.CounterpartyName) ? "Counterparty" : req.CounterpartyName.Trim(),
                VariableSymbol = req.VariableSymbol?.Trim(),
                LinkedTourId = req.LinkedTourId,
                LinkedProjectId = req.LinkedProjectId,
                InternalVoucherNo = voucher,
                Notes = req.Notes?.Trim(),
                ReconciliationState = (req.LinkedTourId.HasValue || req.LinkedProjectId.HasValue || account.AccountType == TreasuryAccountType.PhysicalSafe)
                    ? TreasuryReconciliationState.ManuallyAllocated
                    : TreasuryReconciliationState.Unmatched,
                CreatedBy = actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.TreasuryTransactions.Add(tx);
            await _context.SaveChangesAsync(ct);

            await WriteAuditAsync(
                actorEmail,
                actorRole,
                "CREATE",
                "TreasuryTransaction",
                tx.Id.ToString(),
                $"Recorded {tx.Direction} of {tx.Amount:N2} {tx.Currency} on {account.Code} ({tx.CounterpartyName})",
                ct);

            tx.TreasuryAccount = account;
            return tx;
        }

        public async Task<(TreasuryTransaction Outgoing, TreasuryTransaction Incoming)> TransferBetweenAccountsAsync(
            TransferBetweenAccountsRequest req,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);
            if (req.FromAccountId == req.ToAccountId)
            {
                throw new TreasuryDomainException(400, "SAME_ACCOUNT", "Source and destination treasury accounts must be different.");
            }
            if (req.Amount <= 0m)
            {
                throw new TreasuryDomainException(400, "INVALID_AMOUNT", "Transfer amount must be positive.");
            }

            var fromAccount = await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == req.FromAccountId, ct);
            var toAccount = await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == req.ToAccountId, ct);
            if (fromAccount == null || toAccount == null)
            {
                throw new TreasuryDomainException(404, "ACCOUNT_NOT_FOUND", "One or both treasury accounts were not found.");
            }

            decimal srcAmount = Math.Round(req.Amount, 2);
            if ((!fromAccount.AllowOverdraft || fromAccount.AccountType == TreasuryAccountType.PhysicalSafe) &&
                fromAccount.CurrentBalance - srcAmount < 0m)
            {
                throw new TreasuryDomainException(
                    422,
                    "INSUFFICIENT_FUNDS_SAFE",
                    $"Transfer blocked: '{fromAccount.Name}' balance is {fromAccount.CurrentBalance:N2} {fromAccount.Currency}, insufficient for {srcAmount:N2}.");
            }

            decimal fxRate;
            decimal dstAmount;
            if (req.TargetAmount.HasValue && req.TargetAmount.Value > 0m)
            {
                dstAmount = Math.Round(req.TargetAmount.Value, 2);
                fxRate = Math.Round(dstAmount / srcAmount, 6);
            }
            else if (req.FxRate.HasValue && req.FxRate.Value > 0m)
            {
                fxRate = req.FxRate.Value;
                dstAmount = Math.Round(srcAmount * fxRate, 2);
            }
            else
            {
                decimal fromEur = GetDefaultRateToEur(fromAccount.Currency);
                decimal toEur = GetDefaultRateToEur(toAccount.Currency);
                fxRate = Math.Round(fromEur / toEur, 6);
                dstAmount = Math.Round(srcAmount * fxRate, 2);
            }

            string refNo = $"XFER-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            DateTime txDate = req.TransactionDate ?? DateTime.UtcNow;

            fromAccount.CurrentBalance = Math.Round(fromAccount.CurrentBalance - srcAmount, 2);
            toAccount.CurrentBalance = Math.Round(toAccount.CurrentBalance + dstAmount, 2);

            var outTx = new TreasuryTransaction
            {
                TreasuryAccountId = fromAccount.Id,
                TransactionDate = txDate,
                Direction = TreasuryTransactionDirection.Outflow,
                Amount = srcAmount,
                Currency = fromAccount.Currency,
                ExchangeRateToEur = GetDefaultRateToEur(fromAccount.Currency),
                ExchangeRateToCzk = GetDefaultRateToCzk(fromAccount.Currency),
                CounterpartyName = $"Transfer -> {toAccount.Code}",
                InternalVoucherNo = refNo,
                ReconciliationState = TreasuryReconciliationState.ManuallyAllocated,
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? $"FX transfer @ {fxRate:F4}" : req.Notes.Trim(),
                CreatedBy = actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            };

            var inTx = new TreasuryTransaction
            {
                TreasuryAccountId = toAccount.Id,
                TransactionDate = txDate,
                Direction = TreasuryTransactionDirection.Inflow,
                Amount = dstAmount,
                Currency = toAccount.Currency,
                ExchangeRateToEur = GetDefaultRateToEur(toAccount.Currency),
                ExchangeRateToCzk = GetDefaultRateToCzk(toAccount.Currency),
                CounterpartyName = $"Transfer <- {fromAccount.Code}",
                InternalVoucherNo = refNo,
                ReconciliationState = TreasuryReconciliationState.ManuallyAllocated,
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? $"FX transfer @ {fxRate:F4}" : req.Notes.Trim(),
                CreatedBy = actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.TreasuryTransactions.AddRange(outTx, inTx);
            await _context.SaveChangesAsync(ct);

            await WriteAuditAsync(
                actorEmail,
                actorRole,
                "CREATE",
                "TreasuryTransfer",
                refNo,
                $"Transferred {srcAmount:N2} {fromAccount.Currency} from {fromAccount.Code} to {toAccount.Code} ({dstAmount:N2} {toAccount.Currency})",
                ct);

            outTx.TreasuryAccount = fromAccount;
            inTx.TreasuryAccount = toAccount;
            return (outTx, inTx);
        }

        public async Task<TreasuryTransaction> ReconcileTransactionAsync(
            int transactionId,
            ReconcileTransactionRequest req,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            var tx = await _context.TreasuryTransactions.Include(t => t.TreasuryAccount)
                .FirstOrDefaultAsync(t => t.Id == transactionId, ct);
            if (tx == null)
            {
                throw new TreasuryDomainException(404, "TRANSACTION_NOT_FOUND", $"Treasury transaction #{transactionId} not found.");
            }

            if (req.MarkIgnored)
            {
                tx.ReconciliationState = TreasuryReconciliationState.Ignored;
                tx.Notes = string.IsNullOrWhiteSpace(req.Notes) ? tx.Notes : $"{tx.Notes} | {req.Notes.Trim()}";
                await _context.SaveChangesAsync(ct);
                await WriteAuditAsync(actorEmail, actorRole, "UPDATE", "TreasuryTransaction", tx.Id.ToString(), $"Marked transaction #{tx.Id} as Ignored", ct);
                return tx;
            }

            if (!req.MilestoneId.HasValue && !req.InvoiceId.HasValue)
            {
                throw new TreasuryDomainException(400, "MISSING_TARGET", "Specify a MilestoneId or InvoiceId to reconcile.");
            }

            var allocService = new PaymentAllocationService(_context);
            decimal amtEur = Math.Round(tx.Amount * tx.ExchangeRateToEur, 2);

            await allocService.AllocatePaymentAsync(new AllocatePaymentRequest
            {
                CashflowMilestoneId = req.MilestoneId,
                InvoiceId = req.InvoiceId,
                Amount = amtEur,
                Currency = "EUR",
                ExchangeRateToEur = 1.000000m,
                PaymentMethod = tx.TreasuryAccount?.AccountType == TreasuryAccountType.PhysicalSafe ? "Cash EUR" : "Bank Transfer",
                PaymentDateUtc = tx.TransactionDate,
                ReferenceNo = tx.VariableSymbol ?? tx.InternalVoucherNo ?? $"TX-{tx.Id}",
                Notes = req.Notes ?? $"Matched from Treasury TX #{tx.Id}",
                AllowOverpayment = true
            }, actorEmail, ct);

            if (req.MilestoneId.HasValue)
            {
                var ms = await _context.CashflowMilestones.AsNoTracking().FirstOrDefaultAsync(m => m.Id == req.MilestoneId.Value, ct);
                if (ms != null)
                {
                    tx.LinkedTourId ??= ms.TourId;
                    tx.LinkedProjectId ??= ms.ProjectId;
                }
            }
            if (req.InvoiceId.HasValue)
            {
                var inv = await _context.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == req.InvoiceId.Value, ct);
                if (inv != null)
                {
                    tx.LinkedTourId ??= inv.TourId;
                }
            }

            tx.SuggestedMilestoneId = req.MilestoneId ?? tx.SuggestedMilestoneId;
            tx.SuggestedInvoiceId = req.InvoiceId ?? tx.SuggestedInvoiceId;
            tx.ReconciliationState = TreasuryReconciliationState.ManuallyAllocated;
            await _context.SaveChangesAsync(ct);

            await WriteAuditAsync(actorEmail, actorRole, "UPDATE", "TreasuryTransaction", tx.Id.ToString(),
                $"Reconciled TX #{tx.Id} ({tx.Amount:N2} {tx.Currency}) against Milestone={req.MilestoneId}, Invoice={req.InvoiceId}", ct);

            return tx;
        }

        public async Task<List<GuideCashQueueItemDto>> GetGuideCashQueueAsync(CancellationToken ct = default)
        {
            var sales = await _context.TourExcursionSales
                .AsNoTracking()
                .ToListAsync(ct);

            var existingHandovers = await _context.GuideCashHandovers
                .AsNoTracking()
                .ToListAsync(ct);

            var settledByTour = existingHandovers
                .Where(h => string.Equals(h.Status, "Settled", StringComparison.OrdinalIgnoreCase))
                .GroupBy(h => h.TourId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First());

            var tourIds = sales.Select(s => s.TourId)
                .Concat(settledByTour.Keys)
                .Distinct()
                .ToList();

            if (tourIds.Count == 0)
            {
                return new List<GuideCashQueueItemDto>();
            }

            var tours = await _context.Tours
                .AsNoTracking()
                .Where(t => tourIds.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, ct);

            var guideServices = await _context.TourServices
                .AsNoTracking()
                .Where(ts => tourIds.Contains(ts.TourId) && ts.GuideId.HasValue)
                .ToListAsync(ct);

            var guideIds = guideServices.Where(ts => ts.GuideId.HasValue).Select(ts => ts.GuideId!.Value).Distinct().ToList();
            var guidesById = await _context.Guides
                .AsNoTracking()
                .Where(g => guideIds.Contains(g.Id))
                .ToDictionaryAsync(g => g.Id, g => g.Name, ct);

            var guideByTour = guideServices
                .GroupBy(ts => ts.TourId)
                .ToDictionary(g => g.Key, g => g.First());

            var result = new List<GuideCashQueueItemDto>();

            foreach (var tourId in tourIds)
            {
                if (!tours.TryGetValue(tourId, out var tour)) continue;

                var tourSales = sales.Where(s => s.TourId == tourId).ToList();
                decimal cashGross = Math.Round(tourSales
                    .Where(s => IsCashPaymentMethod(s.PaymentMethod))
                    .Sum(s => s.UnitPrice), 2);
                decimal cardEur = Math.Round(tourSales
                    .Where(s => string.Equals(s.PaymentMethod?.Trim(), "Credit Card", StringComparison.OrdinalIgnoreCase))
                    .Sum(s => s.UnitPrice), 2);
                decimal agencyEur = Math.Round(tourSales
                    .Where(s => string.Equals(s.PaymentMethod?.Trim(), "Agency Office", StringComparison.OrdinalIgnoreCase))
                    .Sum(s => s.UnitPrice), 2);

                int cashCount = tourSales.Count(s => IsCashPaymentMethod(s.PaymentMethod));
                int nonCashCount = tourSales.Count - cashCount;

                if (cashGross <= 0m && !settledByTour.ContainsKey(tourId))
                {
                    continue;
                }

                decimal commPct = tour.GuideCommission > 0m ? tour.GuideCommission : 10.00m;
                decimal totalExcursionGross = Math.Round(cashGross + cardEur + agencyEur, 2);
                decimal guideCommission = Math.Round(totalExcursionGross * (commPct / 100m), 2);
                decimal expectedNet = Math.Round(Math.Max(0m, cashGross - guideCommission), 2);

                guideByTour.TryGetValue(tourId, out var guideSvc);
                string guideName = (guideSvc?.GuideId.HasValue == true && guidesById.TryGetValue(guideSvc.GuideId.Value, out var gn))
                    ? gn
                    : (guideSvc?.Description ?? "Tour Guide");
                int? guideId = guideSvc?.GuideId;

                if (settledByTour.TryGetValue(tourId, out var settled))
                {
                    result.Add(new GuideCashQueueItemDto
                    {
                        TourId = tourId,
                        TourCode = tour.TourCode,
                        TourName = tour.Destination,
                        GuideId = settled.GuideId ?? guideId,
                        GuideName = guideName,
                        GrossCashEur = settled.GrossCashEur,
                        ExcludedCreditCardEur = cardEur,
                        ExcludedAgencyOfficeEur = agencyEur,
                        GuideCommissionRatePct = commPct,
                        GuideCommissionEur = settled.GuideCommissionEur,
                        ExpectedNetHandoverEur = settled.ExpectedNetHandoverEur,
                        ActualReceivedEur = settled.ActualReceivedEur,
                        VarianceEur = settled.VarianceEur,
                        Status = "Settled",
                        VoucherNo = $"GCH-{tour.TourCode}",
                        CashTicketCount = cashCount,
                        ExcludedNonCashCount = nonCashCount,
                        ConfirmedAtUtc = settled.ConfirmedAtUtc,
                        ConfirmedBy = settled.ConfirmedBy
                    });
                }
                else
                {
                    result.Add(new GuideCashQueueItemDto
                    {
                        TourId = tourId,
                        TourCode = tour.TourCode,
                        TourName = tour.Destination,
                        GuideId = guideId,
                        GuideName = guideName,
                        GrossCashEur = cashGross,
                        ExcludedCreditCardEur = cardEur,
                        ExcludedAgencyOfficeEur = agencyEur,
                        GuideCommissionRatePct = commPct,
                        GuideCommissionEur = guideCommission,
                        ExpectedNetHandoverEur = expectedNet,
                        Status = "InCustody",
                        CashTicketCount = cashCount,
                        ExcludedNonCashCount = nonCashCount
                    });
                }
            }

            return result
                .OrderBy(r => r.Status == "Settled" ? 1 : 0)
                .ThenByDescending(r => r.ExpectedNetHandoverEur)
                .ToList();
        }

        public async Task<GuideCashHandover> SettleGuideCashHandoverAsync(
            int tourId,
            SettleGuideCashHandoverRequest req,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            await EnsureSeedAccountsAsync(ct);

            bool alreadySettled = await _context.GuideCashHandovers
                .AnyAsync(h => h.TourId == tourId && h.Status == "Settled", ct);
            if (alreadySettled)
            {
                throw new TreasuryDomainException(
                    409,
                    "DUPLICATE_GUIDE_HANDOVER",
                    $"Guide physical cash handover for Tour #{tourId} has already been settled.");
            }

            var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null)
            {
                throw new TreasuryDomainException(404, "TOUR_NOT_FOUND", $"Tour #{tourId} not found.");
            }

            var sales = await _context.TourExcursionSales
                .Where(s => s.TourId == tourId)
                .ToListAsync(ct);

            var cashSales = sales.Where(s => IsCashPaymentMethod(s.PaymentMethod)).ToList();
            decimal grossCashEur = Math.Round(cashSales.Sum(s => s.UnitPrice), 2);
            if (grossCashEur <= 0m)
            {
                throw new TreasuryDomainException(400, "NO_CASH_CUSTODY", $"Tour {tour.TourCode} has zero 'Cash EUR' excursion sales eligible for safe handover.");
            }

            decimal totalOptionalRev = Math.Round(sales.Sum(s => s.UnitPrice), 2);
            decimal commPct = tour.GuideCommission > 0m ? tour.GuideCommission : 10.00m;
            decimal guideCommissionEur = Math.Round(totalOptionalRev * (commPct / 100m), 2);
            decimal expectedNet = Math.Round(Math.Max(0m, grossCashEur - guideCommissionEur), 2);
            decimal actualReceived = req.ActualReceivedEur.HasValue
                ? Math.Round(req.ActualReceivedEur.Value, 2)
                : expectedNet;

            if (actualReceived <= 0m)
            {
                throw new TreasuryDomainException(400, "INVALID_HANDOVER_AMOUNT", "Actual received cash handover must be positive.");
            }

            var targetSafe = req.TargetSafeAccountId.HasValue
                ? await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == req.TargetSafeAccountId.Value, ct)
                : await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Code == "SAFE-EUR", ct)
                  ?? await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.AccountType == TreasuryAccountType.PhysicalSafe, ct);

            if (targetSafe == null)
            {
                throw new TreasuryDomainException(404, "SAFE_NOT_FOUND", "Target Physical Safe treasury account was not found.");
            }

            var guideSvc = await _context.TourServices
                .AsNoTracking()
                .FirstOrDefaultAsync(ts => ts.TourId == tourId && ts.GuideId.HasValue, ct);

            string? resolvedGuideName = null;
            if (guideSvc?.GuideId.HasValue == true)
            {
                resolvedGuideName = await _context.Guides
                    .AsNoTracking()
                    .Where(g => g.Id == guideSvc.GuideId.Value)
                    .Select(g => g.Name)
                    .FirstOrDefaultAsync(ct);
            }

            string voucherNo = $"GCH-{tour.TourCode}-{DateTime.UtcNow:yyyyMMddHHmm}";
            targetSafe.CurrentBalance = Math.Round(targetSafe.CurrentBalance + actualReceived, 2);

            var tx = new TreasuryTransaction
            {
                TreasuryAccountId = targetSafe.Id,
                TransactionDate = DateTime.UtcNow,
                Direction = TreasuryTransactionDirection.Inflow,
                Amount = actualReceived,
                Currency = "EUR",
                ExchangeRateToEur = 1.000000m,
                ExchangeRateToCzk = 25.0000m,
                CounterpartyName = resolvedGuideName ?? $"Guide Custody ({tour.TourCode})",
                LinkedTourId = tour.Id,
                LinkedProjectId = tour.ProjectId,
                InternalVoucherNo = voucherNo,
                ReconciliationState = TreasuryReconciliationState.ManuallyAllocated,
                Notes = string.IsNullOrWhiteSpace(req.DiscrepancyNotes)
                    ? $"Guide cash handover for Tour {tour.TourCode} (Gross Cash €{grossCashEur:N2} - Commission €{guideCommissionEur:N2})"
                    : req.DiscrepancyNotes.Trim(),
                CreatedBy = actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            };
            _context.TreasuryTransactions.Add(tx);
            await _context.SaveChangesAsync(ct);

            foreach (var cs in cashSales)
            {
                cs.IsSettled = true;
                cs.SettledAt = DateTime.UtcNow;
                cs.SettledBy = actorEmail;
            }

            var handover = new GuideCashHandover
            {
                TourId = tour.Id,
                GuideId = guideSvc?.GuideId,
                GrossCashEur = grossCashEur,
                GuideCommissionEur = guideCommissionEur,
                ExpectedNetHandoverEur = expectedNet,
                ActualReceivedEur = actualReceived,
                VarianceEur = Math.Round(actualReceived - expectedNet, 2),
                TargetSafeAccountId = targetSafe.Id,
                TreasuryTransactionId = tx.Id,
                DiscrepancyNotes = req.DiscrepancyNotes?.Trim(),
                Status = "Settled",
                ConfirmedBy = actorEmail,
                ConfirmedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow
            };
            _context.GuideCashHandovers.Add(handover);
            await _context.SaveChangesAsync(ct);

            if (_ledgerService != null)
            {
                await _ledgerService.RecalculateLedgerAsync(tour.Id, "GuideCashHandoverSettled", ct: ct);
            }

            await WriteAuditAsync(
                actorEmail,
                actorRole,
                "CREATE",
                "GuideCashHandover",
                handover.Id.ToString(),
                $"Settled Guide Cash Handover for Tour {tour.TourCode}: Expected €{expectedNet:N2}, Received €{actualReceived:N2} -> Safe {targetSafe.Code}",
                ct);

            return handover;
        }

        public static bool IsCashPaymentMethod(string? method)
        {
            if (string.IsNullOrWhiteSpace(method)) return true;
            var m = method.Trim();
            return m.Equals("Cash EUR", StringComparison.OrdinalIgnoreCase)
                || m.Equals("Cash", StringComparison.OrdinalIgnoreCase);
        }

        private async Task WriteAuditAsync(string actorEmail, string actorRole, string action, string entityName, string entityId, string summary, CancellationToken ct)
        {
            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = action,
                EntityName = entityName,
                EntityId = entityId,
                Summary = summary,
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(ct);
        }
    }
}
