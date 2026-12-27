using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record ToggleDirectContractRequest(bool HasDirectContract);

    [Route("api/[controller]")]
    [ApiController]
    public class HotelsController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly ITenantContext? _tenantContext;
        private readonly ITenantCapabilityService? _capabilities;
        private readonly IMetadataHotelCatalogSyncService? _catalogSync;

        public HotelsController(
            MyDmcDbContext context,
            ITenantContext? tenantContext = null,
            ITenantCapabilityService? capabilities = null,
            IMetadataHotelCatalogSyncService? catalogSync = null)
        {
            _context = context;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
            _catalogSync = catalogSync;
        }

        private int ActiveTenantId => _tenantContext != null && _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;

        [HttpGet]
        public async Task<ActionResult<IEnumerable<Hotel>>> GetHotels(
            [FromQuery] string? city = null,
            [FromQuery] string? stars = null,
            [FromQuery] string? source = null,
            [FromQuery] string? region = null)
        {
            var query = _context.Hotels.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(city))
            {
                var c = MetadataHotelCatalogSyncService.NormalizeCity(city);
                query = query.Where(h => (h.CityNormalized != null && h.CityNormalized.Contains(c)) ||
                                         (h.Location != null && h.Location.ToLower().Contains(c)));
            }

            if (!string.IsNullOrWhiteSpace(region))
            {
                var r = region.Trim().ToUpperInvariant();
                query = query.Where(h => h.RegionCode != null && h.RegionCode.ToUpper() == r);
            }

            if (!string.IsNullOrWhiteSpace(stars))
            {
                var parsedStars = stars
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => int.TryParse(s, out var v) ? v : -1)
                    .Where(v => v >= 1 && v <= 5)
                    .ToList();
                if (parsedStars.Count > 0)
                    query = query.Where(h => parsedStars.Contains(h.StarRating));
            }

            if (!string.IsNullOrWhiteSpace(source) && !source.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var s = source.Trim().ToUpperInvariant();
                query = s switch
                {
                    "CONTRACTED" => query.Where(h => h.HasDirectContract),
                    "RH" => query.Where(h => h.IsRateHawkSynced),
                    "DFS" => query.Where(h => h.IsDataForSeoSynced),
                    _ => query.Where(h => h.SupplierSource.ToUpper().Contains(s))
                };
            }

            return await query.OrderBy(h => h.Name).ToListAsync();
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<Hotel>> GetHotel(int id)
        {
            var hotel = await _context.Hotels.FindAsync(id);
            if (hotel == null) return NotFound();
            return hotel;
        }

        [HttpPost]
        public async Task<ActionResult<Hotel>> PostHotel(Hotel hotel)
        {
            if (string.IsNullOrWhiteSpace(hotel.CityNormalized) && !string.IsNullOrWhiteSpace(hotel.Location))
                hotel.CityNormalized = MetadataHotelCatalogSyncService.NormalizeCity(hotel.Location);
            hotel.SupplierSource = MetadataHotelCatalogSyncService.ComputeSupplierSource(
                hotel.HasDirectContract, hotel.IsRateHawkSynced, hotel.IsDataForSeoSynced);

            _context.Hotels.Add(hotel);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetHotel), new { id = hotel.Id }, hotel);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> PutHotel(int id, Hotel hotel)
        {
            if (id != hotel.Id) return BadRequest();
            if (string.IsNullOrWhiteSpace(hotel.CityNormalized) && !string.IsNullOrWhiteSpace(hotel.Location))
                hotel.CityNormalized = MetadataHotelCatalogSyncService.NormalizeCity(hotel.Location);
            hotel.SupplierSource = MetadataHotelCatalogSyncService.ComputeSupplierSource(
                hotel.HasDirectContract, hotel.IsRateHawkSynced, hotel.IsDataForSeoSynced);

            _context.Entry(hotel).State = EntityState.Modified;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!HotelExists(id)) return NotFound();
                else throw;
            }
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteHotel(int id)
        {
            var hotel = await _context.Hotels.FindAsync(id);
            if (hotel == null) return NotFound();
            _context.Hotels.Remove(hotel);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        [HttpPost("supplier-sync")]
        public async Task<IActionResult> SyncRegionalHotels([FromBody] RegionalHotelSyncRequest req, CancellationToken ct)
        {
            if (_catalogSync == null)
                return StatusCode(500, new { error = "MetadataHotelCatalogSyncService is not registered." });

            if (_capabilities != null)
            {
                var enabled = await _capabilities.IsEnabledAsync(ActiveTenantId, "Sourcing.MetadataHotelCatalogSync", null, ct);
                if (!enabled)
                {
                    return StatusCode(403, new
                    {
                        code = "CapabilityDisabled",
                        capability = "Sourcing.MetadataHotelCatalogSync",
                        error = "Unified hotel supplier sync is disabled for this tenant plan."
                    });
                }
            }

            var result = await _catalogSync.SyncRegionalHotelsAsync(ActiveTenantId, req ?? new RegionalHotelSyncRequest(), ct);
            return Ok(result);
        }

        [HttpPost("{id:int}/refresh-supplier-rate")]
        public async Task<IActionResult> RefreshSupplierRate(int id, [FromBody] RefreshHotelRateRequest? req, CancellationToken ct)
        {
            if (_catalogSync == null)
                return StatusCode(500, new { error = "MetadataHotelCatalogSyncService is not registered." });

            var result = await _catalogSync.RefreshSingleHotelRateAsync(ActiveTenantId, id, req ?? new RefreshHotelRateRequest(), ct);
            if (result == null)
                return NotFound(new { error = $"Hotel #{id} not found in active tenant workspace." });

            return Ok(result);
        }

        [HttpPatch("{id:int}/direct-contract")]
        public async Task<IActionResult> ToggleDirectContract(int id, [FromBody] ToggleDirectContractRequest req)
        {
            var hotel = await _context.Hotels.FirstOrDefaultAsync(h => h.Id == id);
            if (hotel == null) return NotFound();

            hotel.HasDirectContract = req.HasDirectContract;
            hotel.SupplierSource = MetadataHotelCatalogSyncService.ComputeSupplierSource(
                hotel.HasDirectContract, hotel.IsRateHawkSynced, hotel.IsDataForSeoSynced);
            await _context.SaveChangesAsync();

            return Ok(new { hotel.Id, hotel.HasDirectContract, hotel.SupplierSource });
        }

        private bool HotelExists(int id)
        {
            return _context.Hotels.Any(e => e.Id == id);
        }

        [HttpPost("FixFields")]
        public async Task<IActionResult> FixFields()
        {
            var hotels = await _context.Hotels.ToListAsync();
            int count = 0;
            foreach (var h in hotels)
            {
                if (h.Phone != null && h.Phone.Contains("@") && (string.IsNullOrEmpty(h.Email) || h.Email == "-"))
                {
                    h.Email = h.Phone;
                    h.Phone = "-";
                    count++;
                }
            }
            await _context.SaveChangesAsync();
            return Ok(new { fixedCount = count });
        }
    }
}
