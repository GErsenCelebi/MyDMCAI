using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Controllers
{
    public class ExcursionVendorDetailDto
    {
        public int VendorId { get; set; }
        public string VendorName { get; set; } = string.Empty;
        public decimal Cost { get; set; }
        public string Notes { get; set; } = string.Empty;
    }

    public class ExcursionPackageItemDto
    {
        public int? Id { get; set; }
        public int ExcursionId { get; set; }
        public string? ExcursionName { get; set; }
        public string? ExcursionCode { get; set; }
        public decimal StandalonePrice { get; set; }
        public decimal StandaloneSalePrice { get; set; }
        public decimal DirectCost { get; set; }
        public decimal RevenueAllocationPercentage { get; set; }
        public int? DefaultDayNumber { get; set; }
        public int DisplayOrder { get; set; }
        public List<ExcursionVendorDetailDto> Vendors { get; set; } = new();
    }

    public class ExcursionPackageDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal SalePrice { get; set; }
        public string Currency { get; set; } = "EUR";
        public string? Destination { get; set; }
        public bool IsActive { get; set; } = true;
        public decimal TotalStandalonePrice { get; set; }
        public decimal TotalSupplierCost { get; set; }
        public decimal ProjectedMarginAmount { get; set; }
        public decimal ProjectedMarginPercentage { get; set; }
        public int ItemCount { get; set; }
        public List<ExcursionPackageItemDto> Items { get; set; } = new();
    }

    public class CreatePackageItemRequest
    {
        public int ExcursionId { get; set; }
        public decimal RevenueAllocationPercentage { get; set; }
        public int? DefaultDayNumber { get; set; }
        public int DisplayOrder { get; set; }
    }

    public class CreateExcursionPackageRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal SalePrice { get; set; }
        public string Currency { get; set; } = "EUR";
        public string? Destination { get; set; }
        public bool IsActive { get; set; } = true;
        public List<CreatePackageItemRequest> Items { get; set; } = new();
    }

    [Route("api/[controller]")]
    [Route("api/excursion-packages")]
    [ApiController]
    public class ExcursionPackagesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public ExcursionPackagesController(MyDmcDbContext context)
        {
            _context = context;
        }

        // GET: api/excursion-packages
        [HttpGet]
        public async Task<ActionResult<IEnumerable<ExcursionPackageDto>>> GetExcursionPackages([FromQuery] bool activeOnly = false)
        {
            // Auto-seed default commercial packages if none exist
            if (!await _context.ExcursionPackages.AnyAsync())
            {
                await SeedInitialExcursionPackagesAsync();
            }

            var query = _context.ExcursionPackages
                .Include(p => p.PackageItems)
                    .ThenInclude(pi => pi.Excursion!)
                        .ThenInclude(e => e.ExcursionVendors!)
                            .ThenInclude(ev => ev.Vendor)
                .AsQueryable();

            if (activeOnly)
            {
                query = query.Where(p => p.IsActive);
            }

            var packages = await query
                .OrderBy(p => p.Name)
                .ToListAsync();

            var result = packages.Select(MapToDto).ToList();
            return Ok(result);
        }

        // GET: api/excursion-packages/5
        [HttpGet("{id}")]
        public async Task<ActionResult<ExcursionPackageDto>> GetExcursionPackage(int id)
        {
            var package = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                    .ThenInclude(pi => pi.Excursion!)
                        .ThenInclude(e => e.ExcursionVendors!)
                            .ThenInclude(ev => ev.Vendor)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (package == null)
            {
                return NotFound(new { error = $"Excursion package #{id} not found." });
            }

            return Ok(MapToDto(package));
        }

        // POST: api/excursion-packages
        [HttpPost]
        public async Task<ActionResult<ExcursionPackageDto>> CreateExcursionPackage([FromBody] CreateExcursionPackageRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new { error = "Package name is required." });
            }

            if (string.IsNullOrWhiteSpace(request.Code))
            {
                request.Code = "PACK-" + Guid.NewGuid().ToString("N")[..6].ToUpper();
            }

            var existingCode = await _context.ExcursionPackages.AnyAsync(p => p.Code.ToLower() == request.Code.ToLower());
            if (existingCode)
            {
                return BadRequest(new { error = $"A package with code '{request.Code}' already exists." });
            }

            var package = new ExcursionPackage
            {
                Name = request.Name.Trim(),
                Code = request.Code.Trim(),
                Description = request.Description,
                SalePrice = request.SalePrice,
                Currency = string.IsNullOrWhiteSpace(request.Currency) ? "EUR" : request.Currency.Trim(),
                Destination = request.Destination,
                IsActive = request.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            if (request.Items != null && request.Items.Count > 0)
            {
                int order = 1;
                foreach (var item in request.Items)
                {
                    package.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionId = item.ExcursionId,
                        RevenueAllocationPercentage = item.RevenueAllocationPercentage,
                        DefaultDayNumber = item.DefaultDayNumber,
                        DisplayOrder = item.DisplayOrder > 0 ? item.DisplayOrder : order++
                    });
                }
            }

            _context.ExcursionPackages.Add(package);
            await _context.SaveChangesAsync();

            // Reload full graph for complete response
            var created = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                    .ThenInclude(pi => pi.Excursion!)
                        .ThenInclude(e => e.ExcursionVendors!)
                            .ThenInclude(ev => ev.Vendor)
                .FirstAsync(p => p.Id == package.Id);

            return CreatedAtAction(nameof(GetExcursionPackage), new { id = package.Id }, MapToDto(created));
        }

        // PUT: api/excursion-packages/5
        [HttpPut("{id}")]
        public async Task<ActionResult<ExcursionPackageDto>> UpdateExcursionPackage(int id, [FromBody] CreateExcursionPackageRequest request)
        {
            var package = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (package == null)
            {
                return NotFound(new { error = $"Excursion package #{id} not found." });
            }

            package.Name = request.Name.Trim();
            package.Code = request.Code.Trim();
            package.Description = request.Description;
            package.SalePrice = request.SalePrice;
            package.Currency = string.IsNullOrWhiteSpace(request.Currency) ? "EUR" : request.Currency.Trim();
            package.Destination = request.Destination;
            package.IsActive = request.IsActive;
            package.UpdatedAt = DateTime.UtcNow;

            // Sync PackageItems
            _context.ExcursionPackageItems.RemoveRange(package.PackageItems);
            package.PackageItems.Clear();

            if (request.Items != null)
            {
                int order = 1;
                foreach (var item in request.Items)
                {
                    package.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionPackageId = package.Id,
                        ExcursionId = item.ExcursionId,
                        RevenueAllocationPercentage = item.RevenueAllocationPercentage,
                        DefaultDayNumber = item.DefaultDayNumber,
                        DisplayOrder = item.DisplayOrder > 0 ? item.DisplayOrder : order++
                    });
                }
            }

            await _context.SaveChangesAsync();

            var updated = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                    .ThenInclude(pi => pi.Excursion!)
                        .ThenInclude(e => e.ExcursionVendors!)
                            .ThenInclude(ev => ev.Vendor)
                .FirstAsync(p => p.Id == package.Id);

            return Ok(MapToDto(updated));
        }

        // DELETE: api/excursion-packages/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteExcursionPackage(int id)
        {
            var package = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (package == null)
            {
                return NotFound(new { error = $"Excursion package #{id} not found." });
            }

            // Check if package was used in sales or services
            bool hasSales = await _context.TourExcursionSales.AnyAsync(s => s.ExcursionPackageId == id);
            bool hasServices = await _context.TourServices.AnyAsync(ts => ts.ExcursionPackageId == id);

            if (hasSales || hasServices)
            {
                // Soft delete to protect historical financial integrity
                package.IsActive = false;
                package.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                return Ok(new { message = $"Package #{id} has historical transactions and was deactivated.", deactivated = true });
            }

            _context.ExcursionPackages.Remove(package);
            await _context.SaveChangesAsync();
            return Ok(new { message = $"Package #{id} deleted successfully.", deleted = true });
        }

        private static ExcursionPackageDto MapToDto(ExcursionPackage p)
        {
            decimal totalStandalone = 0;
            decimal totalSupplierCost = 0;

            var items = new List<ExcursionPackageItemDto>();
            if (p.PackageItems != null)
            {
                foreach (var item in p.PackageItems.OrderBy(i => i.DisplayOrder))
                {
                    var exc = item.Excursion;
                    decimal excSalePrice = exc?.SalePrice ?? 0;
                    decimal excDirectCost = exc?.Price ?? 0;
                    totalStandalone += excSalePrice;

                    var vendors = new List<ExcursionVendorDetailDto>();
                    if (exc?.ExcursionVendors != null && exc.ExcursionVendors.Any())
                    {
                        foreach (var ev in exc.ExcursionVendors)
                        {
                            vendors.Add(new ExcursionVendorDetailDto
                            {
                                VendorId = ev.VendorId,
                                VendorName = ev.Vendor?.Name ?? $"Vendor #{ev.VendorId}",
                                Cost = ev.Cost,
                                Notes = ev.Notes
                            });
                            totalSupplierCost += ev.Cost;
                        }
                    }
                    else
                    {
                        // Fallback to standalone direct cost if no specific vendor defined
                        totalSupplierCost += excDirectCost;
                    }

                    items.Add(new ExcursionPackageItemDto
                    {
                        Id = item.Id,
                        ExcursionId = item.ExcursionId,
                        ExcursionName = exc?.Name ?? $"Excursion #{item.ExcursionId}",
                        ExcursionCode = exc?.TourCode,
                        StandalonePrice = excDirectCost,
                        StandaloneSalePrice = excSalePrice,
                        DirectCost = excDirectCost,
                        RevenueAllocationPercentage = item.RevenueAllocationPercentage,
                        DefaultDayNumber = item.DefaultDayNumber,
                        DisplayOrder = item.DisplayOrder,
                        Vendors = vendors
                    });
                }
            }

            decimal marginAmount = p.SalePrice - totalSupplierCost;
            decimal marginPct = p.SalePrice > 0 ? (marginAmount / p.SalePrice) * 100m : 0;

            return new ExcursionPackageDto
            {
                Id = p.Id,
                Name = p.Name,
                Code = p.Code,
                Description = p.Description,
                SalePrice = p.SalePrice,
                Currency = p.Currency,
                Destination = p.Destination,
                IsActive = p.IsActive,
                TotalStandalonePrice = totalStandalone,
                TotalSupplierCost = totalSupplierCost,
                ProjectedMarginAmount = marginAmount,
                ProjectedMarginPercentage = Math.Round(marginPct, 1),
                ItemCount = items.Count,
                Items = items
            };
        }

        private async Task SeedInitialExcursionPackagesAsync()
        {
            try
            {
                // 1. Ensure vendors exist
                var folklorGarden = await _context.Vendors.FirstOrDefaultAsync(v => v.Name.ToLower().Contains("folklor"));
                if (folklorGarden == null)
                {
                    folklorGarden = new Vendor { Name = "Folklor Garden", ServiceType = "Excursion Venue" };
                    _context.Vendors.Add(folklorGarden);
                    await _context.SaveChangesAsync();
                }

                var vadapark = await _context.Vendors.FirstOrDefaultAsync(v => v.Name.ToLower().Contains("vada"));
                if (vadapark == null)
                {
                    vadapark = new Vendor { Name = "Vadapark Venue", ServiceType = "Excursion Venue" };
                    _context.Vendors.Add(vadapark);
                    await _context.SaveChangesAsync();
                }

                // 2. Ensure Czech Night and Cigan Night have ExcursionVendor mappings
                var czechNight = await _context.Excursions
                    .Include(e => e.ExcursionVendors)
                    .FirstOrDefaultAsync(e => e.Name.ToLower().Contains("czech night") || e.Name.ToLower().Contains("folklor"));

                if (czechNight != null && !czechNight.ExcursionVendors!.Any())
                {
                    _context.ExcursionVendors.Add(new ExcursionVendor
                    {
                        ExcursionId = czechNight.Id,
                        VendorId = folklorGarden.Id,
                        Cost = 35.00m,
                        Notes = "Dinner & Folklore Dance Show"
                    });
                }

                var ciganNight = await _context.Excursions
                    .Include(e => e.ExcursionVendors)
                    .FirstOrDefaultAsync(e => e.Name.ToLower().Contains("cigan") || e.Name.ToLower().Contains("gypsy"));

                if (ciganNight != null && !ciganNight.ExcursionVendors!.Any())
                {
                    _context.ExcursionVendors.Add(new ExcursionVendor
                    {
                        ExcursionId = ciganNight.Id,
                        VendorId = vadapark.Id,
                        Cost = 30.00m,
                        Notes = "Traditional Gypsy Music Banquet"
                    });
                }

                await _context.SaveChangesAsync();

                // 3. Seed Evening Tours Pack (€150.00)
                if (czechNight != null && ciganNight != null)
                {
                    var eveningPack = new ExcursionPackage
                    {
                        Name = "Evening Tours Pack",
                        Code = "PACK-EVE-150",
                        Description = "Prague & Budapest signature evening dinner and folklore experiences",
                        SalePrice = 150.00m,
                        Currency = "EUR",
                        Destination = "Central Europe",
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    };

                    eveningPack.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionId = czechNight.Id,
                        RevenueAllocationPercentage = 50.00m,
                        DefaultDayNumber = 2,
                        DisplayOrder = 1
                    });

                    eveningPack.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionId = ciganNight.Id,
                        RevenueAllocationPercentage = 50.00m,
                        DefaultDayNumber = 4,
                        DisplayOrder = 2
                    });

                    _context.ExcursionPackages.Add(eveningPack);
                }

                // 4. Seed Day Tours Pack (€300.00)
                var dresden = await _context.Excursions.FirstOrDefaultAsync(e => e.Name.ToLower().Contains("dresden"));
                var karlovy = await _context.Excursions.FirstOrDefaultAsync(e => e.Name.ToLower().Contains("karlovy"));
                var boat = await _context.Excursions.FirstOrDefaultAsync(e => e.Name.ToLower().Contains("danube") || e.Name.ToLower().Contains("vltava"));

                if (dresden != null && karlovy != null)
                {
                    var dayPack = new ExcursionPackage
                    {
                        Name = "Day Tours Pack",
                        Code = "PACK-DAY-300",
                        Description = "Comprehensive full-day cultural and scenic excursion package",
                        SalePrice = 300.00m,
                        Currency = "EUR",
                        Destination = "Central Europe",
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    };

                    dayPack.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionId = karlovy.Id,
                        RevenueAllocationPercentage = 35.00m,
                        DefaultDayNumber = 3,
                        DisplayOrder = 1
                    });

                    dayPack.PackageItems.Add(new ExcursionPackageItem
                    {
                        ExcursionId = dresden.Id,
                        RevenueAllocationPercentage = 35.00m,
                        DefaultDayNumber = 5,
                        DisplayOrder = 2
                    });

                    if (boat != null)
                    {
                        dayPack.PackageItems.Add(new ExcursionPackageItem
                        {
                            ExcursionId = boat.Id,
                            RevenueAllocationPercentage = 30.00m,
                            DefaultDayNumber = 6,
                            DisplayOrder = 3
                        });
                    }

                    _context.ExcursionPackages.Add(dayPack);
                }

                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SeedInitialExcursionPackages] Exception: {ex.Message}");
            }
        }
    }
}
