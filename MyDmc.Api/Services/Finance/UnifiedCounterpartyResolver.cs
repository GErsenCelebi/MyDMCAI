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
    public class CounterpartyLookupDto
    {
        public string UnifiedKey { get; set; } = string.Empty;
        public string CounterpartyType { get; set; } = string.Empty;
        public int CounterpartyId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Direction { get; set; } = "AP"; // AR | AP
        public string DefaultCurrency { get; set; } = "EUR";
        public int PaymentTermsDays { get; set; } = 14;
        public decimal DepositPct { get; set; } = 30.00m;
        public int DepositDueDaysBeforeArrival { get; set; } = 30;
        public int BalanceDueDaysBeforeArrival { get; set; } = 7;
        public string? BankAccountIban { get; set; }
        public string? VatNumber { get; set; }
        public decimal? CreditLimitEur { get; set; }
    }

    public class UnifiedCounterpartyResolver
    {
        private readonly MyDmcDbContext _context;

        public UnifiedCounterpartyResolver(MyDmcDbContext context)
        {
            _context = context;
        }

        public static string BuildKey(string counterpartyType, int counterpartyId)
        {
            string norm = (counterpartyType ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "CLIENT" => "CLIENT",
                "HOTEL" => "HOTEL",
                "TRANSPORT" or "TRANSPORTCOMPANY" => "TRANSPORT",
                "GUIDE" => "GUIDE",
                "VENDOR" => "VENDOR",
                "DRIVER" => "DRIVER",
                _ => (counterpartyType ?? "OTHER").Trim().ToUpperInvariant()
            };
            return $"{norm}:{counterpartyId}";
        }

        public async Task<List<CounterpartyLookupDto>> GetDirectoryAsync(string? type = null, string? search = null, CancellationToken ct = default)
        {
            var list = new List<CounterpartyLookupDto>();
            string? filterType = string.IsNullOrWhiteSpace(type) ? null : type.Trim();
            string? q = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();

            if (filterType == null || filterType.Equals("Client", StringComparison.OrdinalIgnoreCase))
            {
                var clients = await _context.Clients.AsNoTracking().ToListAsync(ct);
                list.AddRange(clients.Select(c => new CounterpartyLookupDto
                {
                    UnifiedKey = BuildKey("Client", c.Id),
                    CounterpartyType = "Client",
                    CounterpartyId = c.Id,
                    Name = c.Name,
                    Direction = "AR",
                    DefaultCurrency = c.DefaultCurrency,
                    PaymentTermsDays = c.PaymentTermsDays,
                    DepositPct = c.DepositPct,
                    DepositDueDaysBeforeArrival = c.DepositDueDaysBeforeArrival,
                    BalanceDueDaysBeforeArrival = c.BalanceDueDaysBeforeArrival,
                    BankAccountIban = c.BankAccountIban,
                    VatNumber = c.VatNumber,
                    CreditLimitEur = c.CreditLimitEur
                }));
            }

            if (filterType == null || filterType.Equals("Hotel", StringComparison.OrdinalIgnoreCase))
            {
                var hotels = await _context.Hotels.AsNoTracking().ToListAsync(ct);
                list.AddRange(hotels.Select(h => new CounterpartyLookupDto
                {
                    UnifiedKey = BuildKey("Hotel", h.Id),
                    CounterpartyType = "Hotel",
                    CounterpartyId = h.Id,
                    Name = h.Name,
                    Direction = "AP",
                    DefaultCurrency = h.DefaultCurrency,
                    PaymentTermsDays = h.PaymentTermsDays,
                    DepositPct = h.DepositPct,
                    DepositDueDaysBeforeArrival = h.DepositDueDaysBeforeArrival,
                    BalanceDueDaysBeforeArrival = h.BalanceDueDaysBeforeArrival,
                    BankAccountIban = h.BankAccountIban,
                    VatNumber = h.VatNumber
                }));
            }

            if (filterType == null || filterType.Equals("TransportCompany", StringComparison.OrdinalIgnoreCase) || filterType.Equals("Transport", StringComparison.OrdinalIgnoreCase))
            {
                var transports = await _context.TransportCompanies.AsNoTracking().ToListAsync(ct);
                list.AddRange(transports.Select(t => new CounterpartyLookupDto
                {
                    UnifiedKey = BuildKey("TransportCompany", t.Id),
                    CounterpartyType = "TransportCompany",
                    CounterpartyId = t.Id,
                    Name = t.Name,
                    Direction = "AP",
                    DefaultCurrency = t.DefaultCurrency,
                    PaymentTermsDays = t.PaymentTermsDays,
                    DepositPct = t.DepositPct,
                    DepositDueDaysBeforeArrival = t.DepositDueDaysBeforeArrival,
                    BalanceDueDaysBeforeArrival = t.BalanceDueDaysBeforeArrival,
                    BankAccountIban = t.BankAccountIban,
                    VatNumber = t.VatNumber
                }));
            }

            if (filterType == null || filterType.Equals("Guide", StringComparison.OrdinalIgnoreCase))
            {
                var guides = await _context.Guides.AsNoTracking().ToListAsync(ct);
                list.AddRange(guides.Select(g => new CounterpartyLookupDto
                {
                    UnifiedKey = BuildKey("Guide", g.Id),
                    CounterpartyType = "Guide",
                    CounterpartyId = g.Id,
                    Name = g.Name,
                    Direction = "AP",
                    DefaultCurrency = g.DefaultCurrency,
                    PaymentTermsDays = g.PaymentTermsDays,
                    DepositPct = g.DepositPct,
                    DepositDueDaysBeforeArrival = g.DepositDueDaysBeforeArrival,
                    BalanceDueDaysBeforeArrival = g.BalanceDueDaysBeforeArrival,
                    BankAccountIban = g.BankAccountIban,
                    VatNumber = g.VatNumber
                }));
            }

            if (filterType == null || filterType.Equals("Vendor", StringComparison.OrdinalIgnoreCase))
            {
                var vendors = await _context.Vendors.AsNoTracking().ToListAsync(ct);
                list.AddRange(vendors.Select(v => new CounterpartyLookupDto
                {
                    UnifiedKey = BuildKey("Vendor", v.Id),
                    CounterpartyType = "Vendor",
                    CounterpartyId = v.Id,
                    Name = v.Name,
                    Direction = "AP",
                    DefaultCurrency = v.DefaultCurrency,
                    PaymentTermsDays = v.PaymentTermsDays,
                    DepositPct = v.DepositPct,
                    DepositDueDaysBeforeArrival = v.DepositDueDaysBeforeArrival,
                    BalanceDueDaysBeforeArrival = v.BalanceDueDaysBeforeArrival,
                    BankAccountIban = v.BankAccountIban,
                    VatNumber = v.VatNumber
                }));
            }

            if (q != null)
            {
                list = list.Where(x =>
                    x.Name.ToLowerInvariant().Contains(q) ||
                    x.UnifiedKey.ToLowerInvariant().Contains(q) ||
                    x.CounterpartyType.ToLowerInvariant().Contains(q)).ToList();
            }

            return list.OrderBy(x => x.Direction).ThenBy(x => x.CounterpartyType).ThenBy(x => x.Name).ToList();
        }

        public (string Key, string Type, int? Id, string Name, decimal DepositPct, int DepositDueDays, int BalanceDueDays, string Currency) ResolveForService(
            TourService service,
            IReadOnlyDictionary<int, Hotel> hotels,
            IReadOnlyDictionary<int, TransportCompany> transports,
            IReadOnlyDictionary<int, Guide> guides,
            IReadOnlyDictionary<int, Vendor> vendors)
        {
            if (service.HotelId.HasValue && hotels.TryGetValue(service.HotelId.Value, out var h))
            {
                return (BuildKey("Hotel", h.Id), "Hotel", h.Id, h.Name, h.DepositPct, h.DepositDueDaysBeforeArrival, h.BalanceDueDaysBeforeArrival, h.DefaultCurrency);
            }
            if (service.TransportCompanyId.HasValue && transports.TryGetValue(service.TransportCompanyId.Value, out var tc))
            {
                return (BuildKey("TransportCompany", tc.Id), "TransportCompany", tc.Id, tc.Name, tc.DepositPct, tc.DepositDueDaysBeforeArrival, tc.BalanceDueDaysBeforeArrival, tc.DefaultCurrency);
            }
            if (service.GuideId.HasValue && guides.TryGetValue(service.GuideId.Value, out var g))
            {
                return (BuildKey("Guide", g.Id), "Guide", g.Id, g.Name, g.DepositPct, g.DepositDueDaysBeforeArrival, g.BalanceDueDaysBeforeArrival, g.DefaultCurrency);
            }
            if (service.VendorId.HasValue && vendors.TryGetValue(service.VendorId.Value, out var v))
            {
                return (BuildKey("Vendor", v.Id), "Vendor", v.Id, v.Name, v.DepositPct, v.DepositDueDaysBeforeArrival, v.BalanceDueDaysBeforeArrival, v.DefaultCurrency);
            }

            string fallbackName = !string.IsNullOrWhiteSpace(service.Description) ? service.Description : $"Service #{service.Id}";
            if (fallbackName.Length > 120) fallbackName = fallbackName.Substring(0, 120);
            return ("VENDOR:0", "Vendor", null, fallbackName, 30.00m, 30, 7, "EUR");
        }
    }
}
