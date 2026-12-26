using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;

namespace MyDmc.Api.Services.Ai
{
    public interface ITenantHotelSourcingResolver
    {
        string BuildTenantHotelCacheKey(int tenantId, string provider, string city, DateTime checkIn, int nights);
        Task<(string Mode, int ContractedCount, int TotalHotels)> GetTenantSourcingStatusAsync(int tenantId, CancellationToken ct = default);
    }

    public class TenantHotelSourcingResolver : ITenantHotelSourcingResolver
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantLlmRouter _router;

        public TenantHotelSourcingResolver(MyDmcDbContext db, ITenantLlmRouter router)
        {
            _db = db;
            _router = router;
        }

        public string BuildTenantHotelCacheKey(int tenantId, string provider, string city, DateTime checkIn, int nights)
            => $"mydmc:t:{tenantId}:hotel:{provider.Trim().ToLowerInvariant()}:{city.Trim().ToLowerInvariant()}:{checkIn:yyyy-MM-dd}:{nights}";

        public async Task<(string Mode, int ContractedCount, int TotalHotels)> GetTenantSourcingStatusAsync(int tenantId, CancellationToken ct = default)
        {
            var cfg = await _router.GetOrCreateConfigAsync(tenantId, ct);
            var total = await _db.Hotels.AsNoTracking().CountAsync(ct);
            var contracted = await _db.Hotels.AsNoTracking()
                .CountAsync(h => h.DoubleRoomRate > 0 || h.DoublePaxRate > 0 || h.SingleRoomRate > 0 || h.SinglePaxRate > 0, ct);
            return (cfg.HotelSourcingMode, contracted, total);
        }
    }
}
