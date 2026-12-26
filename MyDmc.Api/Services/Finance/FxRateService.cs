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
    public class UpsertFxRateRequest
    {
        public string BaseCurrency { get; set; } = "EUR";
        public string QuoteCurrency { get; set; } = "CZK";
        public decimal Rate { get; set; }
        public DateTime? RateDate { get; set; }
        public string? Source { get; set; }
    }

    public class FxRateService
    {
        private readonly MyDmcDbContext _context;

        public FxRateService(MyDmcDbContext context)
        {
            _context = context;
        }

        public async Task EnsureSeedRatesAsync(CancellationToken ct = default)
        {
            if (await _context.FxRateSnapshots.AnyAsync(ct))
            {
                return;
            }

            DateTime today = DateTime.UtcNow.Date;
            _context.FxRateSnapshots.AddRange(
                new FxRateSnapshot { BaseCurrency = "EUR", QuoteCurrency = "CZK", Rate = 25.000000m, RateDate = today, Source = "CNB_ECB_Seed", UpdatedBy = "System Seed" },
                new FxRateSnapshot { BaseCurrency = "EUR", QuoteCurrency = "USD", Rate = 1.087000m, RateDate = today, Source = "CNB_ECB_Seed", UpdatedBy = "System Seed" },
                new FxRateSnapshot { BaseCurrency = "EUR", QuoteCurrency = "GBP", Rate = 0.854700m, RateDate = today, Source = "CNB_ECB_Seed", UpdatedBy = "System Seed" },
                new FxRateSnapshot { BaseCurrency = "EUR", QuoteCurrency = "TRY", Rate = 37.037000m, RateDate = today, Source = "CNB_ECB_Seed", UpdatedBy = "System Seed" }
            );
            await _context.SaveChangesAsync(ct);
        }

        public async Task<List<FxRateSnapshot>> GetLatestRatesAsync(CancellationToken ct = default)
        {
            await EnsureSeedRatesAsync(ct);
            var all = await _context.FxRateSnapshots
                .AsNoTracking()
                .OrderByDescending(r => r.RateDate)
                .ThenByDescending(r => r.Id)
                .ToListAsync(ct);

            return all
                .GroupBy(r => $"{r.BaseCurrency.ToUpperInvariant()}/{r.QuoteCurrency.ToUpperInvariant()}")
                .Select(g => g.First())
                .OrderBy(r => r.QuoteCurrency)
                .ToList();
        }

        public async Task<decimal> GetRateToEurAsync(string? currency, CancellationToken ct = default)
        {
            string ccy = (currency ?? "EUR").Trim().ToUpperInvariant();
            if (ccy == "EUR") return 1.000000m;

            var latest = await GetLatestRatesAsync(ct);
            var direct = latest.FirstOrDefault(r => r.BaseCurrency.Equals("EUR", StringComparison.OrdinalIgnoreCase) && r.QuoteCurrency.Equals(ccy, StringComparison.OrdinalIgnoreCase));
            if (direct != null && direct.Rate > 0m)
            {
                return Math.Round(1m / direct.Rate, 6);
            }

            return TreasuryAccountService.GetDefaultRateToEur(ccy);
        }

        public async Task<FxRateSnapshot> UpsertOverrideAsync(UpsertFxRateRequest req, string actorEmail, string actorRole, CancellationToken ct = default)
        {
            await EnsureSeedRatesAsync(ct);
            if (req.Rate <= 0m)
            {
                throw new TreasuryDomainException(400, "INVALID_FX_RATE", "FX rate must be positive.");
            }

            string b = string.IsNullOrWhiteSpace(req.BaseCurrency) ? "EUR" : req.BaseCurrency.Trim().ToUpperInvariant();
            string q = string.IsNullOrWhiteSpace(req.QuoteCurrency) ? "CZK" : req.QuoteCurrency.Trim().ToUpperInvariant();
            DateTime rateDate = (req.RateDate ?? DateTime.UtcNow.Date).Date;

            var existing = await _context.FxRateSnapshots.FirstOrDefaultAsync(r =>
                r.BaseCurrency.ToUpper() == b && r.QuoteCurrency.ToUpper() == q && r.RateDate == rateDate, ct);

            if (existing != null)
            {
                existing.Rate = Math.Round(req.Rate, 6);
                existing.Source = string.IsNullOrWhiteSpace(req.Source) ? "ManualOverride" : req.Source.Trim();
                existing.UpdatedBy = actorEmail;
                existing.UpdatedAtUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync(ct);
            }
            else
            {
                existing = new FxRateSnapshot
                {
                    BaseCurrency = b,
                    QuoteCurrency = q,
                    Rate = Math.Round(req.Rate, 6),
                    RateDate = rateDate,
                    Source = string.IsNullOrWhiteSpace(req.Source) ? "ManualOverride" : req.Source.Trim(),
                    UpdatedBy = actorEmail,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _context.FxRateSnapshots.Add(existing);
                await _context.SaveChangesAsync(ct);
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "UPDATE",
                EntityName = "FxRateSnapshot",
                EntityId = existing.Id.ToString(),
                Summary = $"Updated FX rate {b}/{q} = {existing.Rate:F6} ({existing.Source})",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(ct);

            return existing;
        }
    }
}
