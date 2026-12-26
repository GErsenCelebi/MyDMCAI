using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class ParsedBankLine
    {
        public DateTime TransactionDate { get; set; }
        public TreasuryTransactionDirection Direction { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public string CounterpartyName { get; set; } = string.Empty;
        public string? VariableSymbol { get; set; }
        public string? Notes { get; set; }
        public string ExternalHash { get; set; } = string.Empty;
    }

    public class BankImportResultDto
    {
        public int BatchId { get; set; }
        public int TreasuryAccountId { get; set; }
        public string Format { get; set; } = "CSV";
        public string FileName { get; set; } = string.Empty;
        public int TotalRows { get; set; }
        public int ImportedRows { get; set; }
        public int SkippedDuplicates { get; set; }
        public int AutoMatchedCount { get; set; }
        public List<TreasuryTransaction> Transactions { get; set; } = new();
    }

    public class BankStatementImportService
    {
        private readonly MyDmcDbContext _context;

        public BankStatementImportService(MyDmcDbContext context)
        {
            _context = context;
        }

        public async Task<BankImportResultDto> ImportStatementAsync(
            int treasuryAccountId,
            string fileName,
            string rawContent,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            var treasurySvc = new TreasuryAccountService(_context);
            await treasurySvc.EnsureSeedAccountsAsync(ct);

            var account = await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == treasuryAccountId, ct);
            if (account == null)
            {
                throw new TreasuryDomainException(404, "ACCOUNT_NOT_FOUND", $"Treasury account #{treasuryAccountId} not found.");
            }
            if (string.IsNullOrWhiteSpace(rawContent))
            {
                throw new TreasuryDomainException(400, "EMPTY_STATEMENT", "Bank statement payload cannot be empty.");
            }

            string format = DetectFormat(fileName, rawContent);
            var parsedLines = format == "ABO_GPC"
                ? ParseAboGpc(rawContent, account)
                : ParseCsv(rawContent, account);

            if (parsedLines.Count == 0)
            {
                throw new TreasuryDomainException(400, "NO_PARSABLE_ROWS", $"No valid bank movement rows were found in {fileName}.");
            }

            var batch = new BankImportBatch
            {
                TreasuryAccountId = account.Id,
                FileName = string.IsNullOrWhiteSpace(fileName) ? $"statement_{DateTime.UtcNow:yyyyMMddHHmm}.{format.ToLowerInvariant()}" : fileName.Trim(),
                Format = format,
                TotalRows = parsedLines.Count,
                ImportedRows = 0,
                SkippedDuplicates = 0,
                ImportedBy = actorEmail,
                ImportedAtUtc = DateTime.UtcNow
            };
            _context.BankImportBatches.Add(batch);
            await _context.SaveChangesAsync(ct);

            var existingHashes = await _context.TreasuryTransactions
                .AsNoTracking()
                .Where(t => t.ExternalTransactionHash != null)
                .Select(t => t.ExternalTransactionHash!)
                .ToListAsync(ct);
            var seenHashes = new HashSet<string>(existingHashes, StringComparer.OrdinalIgnoreCase);

            var openMilestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => !m.IsSettled && m.Status != MilestoneStatus.Cancelled)
                .ToListAsync(ct);
            var openInvoices = await _context.Invoices
                .AsNoTracking()
                .Where(i => i.PaymentStatus != InvoicePaymentStatus.Paid)
                .ToListAsync(ct);

            var createdTransactions = new List<TreasuryTransaction>();
            int skippedDuplicates = 0;
            int autoMatchedCount = 0;

            foreach (var line in parsedLines)
            {
                if (seenHashes.Contains(line.ExternalHash))
                {
                    skippedDuplicates++;
                    continue;
                }
                seenHashes.Add(line.ExternalHash);

                var (suggestedInvoiceId, suggestedMilestoneId, linkedTourId, linkedProjectId, state) =
                    SuggestMatch(line, openInvoices, openMilestones);

                if (state == TreasuryReconciliationState.AutoMatched)
                {
                    autoMatchedCount++;
                }

                decimal signedDelta = line.Direction == TreasuryTransactionDirection.Outflow ? -line.Amount : line.Amount;
                account.CurrentBalance = Math.Round(account.CurrentBalance + signedDelta, 2);

                var tx = new TreasuryTransaction
                {
                    TreasuryAccountId = account.Id,
                    TransactionDate = line.TransactionDate,
                    Direction = line.Direction,
                    Amount = line.Amount,
                    Currency = line.Currency,
                    ExchangeRateToEur = TreasuryAccountService.GetDefaultRateToEur(line.Currency),
                    ExchangeRateToCzk = TreasuryAccountService.GetDefaultRateToCzk(line.Currency),
                    CounterpartyName = line.CounterpartyName,
                    VariableSymbol = line.VariableSymbol,
                    ExternalTransactionHash = line.ExternalHash,
                    ReconciliationState = state,
                    SuggestedInvoiceId = suggestedInvoiceId,
                    SuggestedMilestoneId = suggestedMilestoneId,
                    LinkedTourId = linkedTourId,
                    LinkedProjectId = linkedProjectId,
                    BankImportBatchId = batch.Id,
                    Notes = line.Notes,
                    CreatedBy = actorEmail,
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.TreasuryTransactions.Add(tx);
                createdTransactions.Add(tx);
            }

            batch.ImportedRows = createdTransactions.Count;
            batch.SkippedDuplicates = skippedDuplicates;
            await _context.SaveChangesAsync(ct);

            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "CREATE",
                EntityName = "BankImportBatch",
                EntityId = batch.Id.ToString(),
                Summary = $"Imported {batch.Format} bank statement '{batch.FileName}' into {account.Code}: {batch.ImportedRows} imported, {batch.SkippedDuplicates} skipped duplicates",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(ct);

            return new BankImportResultDto
            {
                BatchId = batch.Id,
                TreasuryAccountId = account.Id,
                Format = format,
                FileName = batch.FileName,
                TotalRows = batch.TotalRows,
                ImportedRows = batch.ImportedRows,
                SkippedDuplicates = batch.SkippedDuplicates,
                AutoMatchedCount = autoMatchedCount,
                Transactions = createdTransactions
            };
        }

        private static string DetectFormat(string? fileName, string rawContent)
        {
            if (!string.IsNullOrWhiteSpace(fileName) &&
                (fileName.EndsWith(".gpc", StringComparison.OrdinalIgnoreCase) ||
                 fileName.EndsWith(".abo", StringComparison.OrdinalIgnoreCase)))
            {
                return "ABO_GPC";
            }

            var firstNonEmpty = rawContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.TrimStart() ?? "";
            if (firstNonEmpty.StartsWith("074", StringComparison.Ordinal) || firstNonEmpty.StartsWith("075", StringComparison.Ordinal))
            {
                return "ABO_GPC";
            }

            return "CSV";
        }

        private static List<ParsedBankLine> ParseCsv(string rawContent, TreasuryAccount account)
        {
            var lines = rawContent
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            if (lines.Count == 0) return new List<ParsedBankLine>();

            char sep = lines[0].Contains(';') ? ';' : ',';
            var headers = SplitCsvLine(lines[0], sep).Select(h => h.Trim().ToLowerInvariant()).ToList();

            int dateIdx = FindHeaderIndex(headers, "date", "bookingdate", "transactiondate", "datum");
            int amountIdx = FindHeaderIndex(headers, "amount", "castka", "value", "sum");
            int dirIdx = FindHeaderIndex(headers, "direction", "type", "drcr");
            int ccyIdx = FindHeaderIndex(headers, "currency", "mena", "ccy");
            int partnerIdx = FindHeaderIndex(headers, "counterparty", "partner", "partnername", "name", "protiucet", "nazev");
            int vsIdx = FindHeaderIndex(headers, "variablesymbol", "vs", "reference", "ref");
            int noteIdx = FindHeaderIndex(headers, "note", "description", "memo", "poznamka");

            int startRow = (dateIdx >= 0 || amountIdx >= 0) ? 1 : 0;
            if (startRow == 0)
            {
                // Positional CSV fallback: Date,Amount,Currency,Counterparty,VS,Note
                dateIdx = 0; amountIdx = 1; ccyIdx = 2; partnerIdx = 3; vsIdx = 4; noteIdx = 5;
            }

            var result = new List<ParsedBankLine>();
            for (int r = startRow; r < lines.Count; r++)
            {
                var cols = SplitCsvLine(lines[r], sep);
                if (cols.Count < 2) continue;

                string rawDate = dateIdx >= 0 && dateIdx < cols.Count ? cols[dateIdx].Trim() : string.Empty;
                string rawAmount = amountIdx >= 0 && amountIdx < cols.Count ? cols[amountIdx].Trim().Replace(" ", "").Replace(",", ".") : "0";
                if (!decimal.TryParse(rawAmount, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal signedAmt) || signedAmt == 0m)
                {
                    continue;
                }

                DateTime txDate = ParseFlexibleDate(rawDate);
                var direction = signedAmt < 0m
                    ? TreasuryTransactionDirection.Outflow
                    : TreasuryTransactionDirection.Inflow;

                if (dirIdx >= 0 && dirIdx < cols.Count)
                {
                    var d = cols[dirIdx].Trim().ToLowerInvariant();
                    if (d.Contains("out") || d.Contains("debit") || d == "d") direction = TreasuryTransactionDirection.Outflow;
                    else if (d.Contains("in") || d.Contains("credit") || d == "c") direction = TreasuryTransactionDirection.Inflow;
                }

                decimal absAmt = Math.Round(Math.Abs(signedAmt), 2);
                string ccy = ccyIdx >= 0 && ccyIdx < cols.Count && !string.IsNullOrWhiteSpace(cols[ccyIdx])
                    ? cols[ccyIdx].Trim().ToUpperInvariant()
                    : account.Currency;
                string partner = partnerIdx >= 0 && partnerIdx < cols.Count && !string.IsNullOrWhiteSpace(cols[partnerIdx])
                    ? cols[partnerIdx].Trim()
                    : "Bank Counterparty";
                string? vs = vsIdx >= 0 && vsIdx < cols.Count && !string.IsNullOrWhiteSpace(cols[vsIdx])
                    ? cols[vsIdx].Trim()
                    : null;
                string? note = noteIdx >= 0 && noteIdx < cols.Count && !string.IsNullOrWhiteSpace(cols[noteIdx])
                    ? cols[noteIdx].Trim()
                    : null;

                result.Add(new ParsedBankLine
                {
                    TransactionDate = txDate,
                    Direction = direction,
                    Amount = absAmt,
                    Currency = ccy,
                    CounterpartyName = partner,
                    VariableSymbol = vs,
                    Notes = note,
                    ExternalHash = ComputeHash(account.Id, txDate, direction, absAmt, ccy, vs, partner)
                });
            }

            return result;
        }

        private static List<ParsedBankLine> ParseAboGpc(string rawContent, TreasuryAccount account)
        {
            var lines = rawContent
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            var result = new List<ParsedBankLine>();
            foreach (var rawLine in lines)
            {
                if (!rawLine.StartsWith("075", StringComparison.Ordinal) || rawLine.Length < 97)
                {
                    continue;
                }

                // Standard Czech ABO (.gpc) 075 detail record positions (0-indexed):
                // 48..60: Amount in halere (12 chars)
                // 60..61: Accounting code ('1'=debit, '2'=credit, '4'=storno debit, '5'=storno credit)
                // 61..71: Variable symbol (10 chars)
                // 91..97: Valuta date DDMMYY
                // 97..117: Counterparty name (optional)
                string amtSlice = rawLine.Substring(48, 12).Trim();
                if (!long.TryParse(amtSlice, out long halere) || halere <= 0)
                {
                    continue;
                }

                decimal amount = Math.Round(halere / 100m, 2);
                char codeChar = rawLine[60];
                var direction = (codeChar == '1' || codeChar == '4')
                    ? TreasuryTransactionDirection.Outflow
                    : TreasuryTransactionDirection.Inflow;

                string vs = rawLine.Substring(61, 10).TrimStart('0').Trim();
                if (string.IsNullOrWhiteSpace(vs)) vs = null;

                string dateSlice = rawLine.Substring(91, 6);
                DateTime txDate = DateTime.TryParseExact(dateSlice, "ddMMyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate)
                    ? parsedDate
                    : DateTime.UtcNow.Date;

                string partner = rawLine.Length > 97
                    ? rawLine.Substring(97, Math.Min(20, rawLine.Length - 97)).Trim()
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(partner))
                {
                    partner = string.IsNullOrWhiteSpace(vs) ? "ABO Counterparty" : $"ABO VS {vs}";
                }

                result.Add(new ParsedBankLine
                {
                    TransactionDate = txDate,
                    Direction = direction,
                    Amount = amount,
                    Currency = account.Currency,
                    CounterpartyName = partner,
                    VariableSymbol = vs,
                    Notes = $"Czech ABO .gpc import (code {codeChar})",
                    ExternalHash = ComputeHash(account.Id, txDate, direction, amount, account.Currency, vs, partner)
                });
            }

            return result;
        }

        private static (int? InvoiceId, int? MilestoneId, int? TourId, int? ProjectId, TreasuryReconciliationState State)
            SuggestMatch(ParsedBankLine line, List<Invoice> openInvoices, List<CashflowMilestone> openMilestones)
        {
            if (!string.IsNullOrWhiteSpace(line.VariableSymbol))
            {
                string vsDigits = new string(line.VariableSymbol.Where(char.IsDigit).ToArray());
                var invMatch = openInvoices.FirstOrDefault(i =>
                    !string.IsNullOrWhiteSpace(i.InvoiceNo) &&
                    (i.InvoiceNo.Equals(line.VariableSymbol, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrEmpty(vsDigits) && new string(i.InvoiceNo.Where(char.IsDigit).ToArray()) == vsDigits)));

                if (invMatch != null)
                {
                    var linkedMs = openMilestones.FirstOrDefault(m => m.LinkedInvoiceId == invMatch.Id || m.TourId == invMatch.TourId);
                    return (invMatch.Id, linkedMs?.Id, invMatch.TourId, linkedMs?.ProjectId, TreasuryReconciliationState.AutoMatched);
                }
            }

            // Soft match by counterparty + amount proximity (within EUR 2)
            decimal eurAmt = Math.Round(line.Amount * TreasuryAccountService.GetDefaultRateToEur(line.Currency), 2);
            var expectedDir = line.Direction == TreasuryTransactionDirection.Inflow ? CashflowDirection.Inflow : CashflowDirection.Outflow;
            var msMatch = openMilestones.FirstOrDefault(m =>
                m.Direction == expectedDir &&
                Math.Abs(m.RemainingBalance - eurAmt) <= 2.00m &&
                !string.IsNullOrWhiteSpace(m.Counterparty) &&
                line.CounterpartyName.Contains(m.Counterparty, StringComparison.OrdinalIgnoreCase));

            if (msMatch != null)
            {
                return (msMatch.LinkedInvoiceId, msMatch.Id, msMatch.TourId, msMatch.ProjectId, TreasuryReconciliationState.AutoMatched);
            }

            return (null, null, null, null, TreasuryReconciliationState.Unmatched);
        }

        private static string ComputeHash(
            int accountId,
            DateTime date,
            TreasuryTransactionDirection direction,
            decimal amount,
            string currency,
            string? vs,
            string counterparty)
        {
            string payload = $"{accountId}|{date:yyyy-MM-dd}|{direction}|{amount:F2}|{currency.ToUpperInvariant()}|{vs ?? ""}|{counterparty.Trim().ToLowerInvariant()}";
            using var sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(bytes);
        }

        private static int FindHeaderIndex(List<string> headers, params string[] candidates)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                string norm = headers[i].Replace("_", "").Replace(" ", "");
                if (candidates.Any(c => norm.Contains(c, StringComparison.OrdinalIgnoreCase)))
                    return i;
            }
            return -1;
        }

        private static DateTime ParseFlexibleDate(string raw)
        {
            if (DateTime.TryParseExact(raw, new[] { "yyyy-MM-dd", "dd.MM.yyyy", "dd/MM/yyyy", "ddMMyyyy", "yyyyMMdd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                return dt;
            }
            return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fallback)
                ? fallback
                : DateTime.UtcNow.Date;
        }

        private static List<string> SplitCsvLine(string line, char sep)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;
            foreach (char ch in line)
            {
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (ch == sep && !inQuotes)
                {
                    fields.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
            fields.Add(sb.ToString());
            return fields;
        }
    }
}
