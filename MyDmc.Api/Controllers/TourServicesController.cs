using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TourServicesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IFeatureFlagService? _featureFlags;
        private readonly IMediator? _mediator;

        public TourServicesController(
            MyDmcDbContext context,
            IFeatureFlagService? featureFlags = null,
            IMediator? mediator = null)
        {
            _context = context;
            _featureFlags = featureFlags;
            _mediator = mediator;
        }

        private string? GetCorrelationId() => Request?.Headers["X-Correlation-Id"].FirstOrDefault();

        private bool IsFlagEnabled(string key) => _featureFlags?.IsEnabled(key) ?? false;

        // GET: api/TourServices?tourId=1
        [HttpGet]
        public async Task<ActionResult<IEnumerable<TourService>>> GetTourServices([FromQuery] int? tourId)
        {
            var query = _context.TourServices
                .Include(ts => ts.ServiceCategory)
                .AsQueryable();

            if (tourId.HasValue)
            {
                query = query.Where(ts => ts.TourId == tourId.Value);
            }

            return await query.ToListAsync();
        }

        // GET: api/TourServices/5
        [HttpGet("{id}")]
        public async Task<ActionResult<TourService>> GetTourService(int id)
        {
            var tourService = await _context.TourServices
                .Include(ts => ts.ServiceCategory)
                .FirstOrDefaultAsync(ts => ts.Id == id);

            if (tourService == null)
            {
                return NotFound();
            }

            return tourService;
        }

        // POST: api/TourServices
        [HttpPost]
        public async Task<ActionResult<TourService>> PostTourService(TourService tourService)
        {
            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);
            bool fix78 = IsFlagEnabled(FeatureFlagKeys.Fix78_HotelStaffDatesAndCalendarDedup);

            // Validate TourId exists
            var parentTour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourService.TourId);
            if (parentTour == null)
            {
                return BadRequest("Invalid TourId. Tour does not exist.");
            }

            if (fix78 && parentTour.AccountingClosed)
            {
                return BadRequest(new { error = "Tour accounting is closed. Cannot add services while accounting is locked." });
            }

            // Default ServiceCategoryId if not supplied
            if (tourService.ServiceCategoryId == 0)
            {
                var category = await _context.ServiceCategories.FirstOrDefaultAsync();
                tourService.ServiceCategoryId = category?.Id ?? 1;
            }

            // [#78] Normalize/sync hotel stay dates, recompute TotalNights, and block exact duplicate hotel room services
            if (fix78 && tourService.ServiceCategoryId == 1)
            {
                var effStart = (tourService.StartDate ?? tourService.ServiceDate)?.Date;
                var effEnd = (tourService.EndDate ?? tourService.ServiceEndDate)?.Date;

                if (effStart.HasValue)
                {
                    tourService.StartDate = effStart.Value;
                    tourService.ServiceDate = effStart.Value;
                }
                if (effEnd.HasValue)
                {
                    tourService.EndDate = effEnd.Value;
                    tourService.ServiceEndDate = effEnd.Value;
                }
                if (effStart.HasValue && effEnd.HasValue)
                {
                    tourService.TotalNights = Math.Max(1, (effEnd.Value - effStart.Value).Days);
                }

                if (tourService.HotelId.HasValue && effStart.HasValue && effEnd.HasValue)
                {
                    string normRoomType = (tourService.RoomType ?? string.Empty).Trim().ToLowerInvariant();
                    string normDesc = (tourService.Description ?? string.Empty).Trim().ToLowerInvariant();

                    var existingHotelRows = await _context.TourServices
                        .AsNoTracking()
                        .Where(ts => ts.TourId == tourService.TourId
                                  && ts.ServiceCategoryId == 1
                                  && ts.HotelId == tourService.HotelId)
                        .ToListAsync();

                    bool isDuplicate = existingHotelRows.Any(ts =>
                    {
                        var existingStart = (ts.StartDate ?? ts.ServiceDate)?.Date;
                        var existingEnd = (ts.EndDate ?? ts.ServiceEndDate)?.Date;
                        if (existingStart != effStart || existingEnd != effEnd)
                            return false;

                        string existingRoomType = (ts.RoomType ?? string.Empty).Trim().ToLowerInvariant();
                        if (!string.IsNullOrEmpty(normRoomType) || !string.IsNullOrEmpty(existingRoomType))
                        {
                            return string.Equals(existingRoomType, normRoomType, StringComparison.Ordinal);
                        }

                        string existingDesc = (ts.Description ?? string.Empty).Trim().ToLowerInvariant();
                        return !string.IsNullOrEmpty(normDesc) && string.Equals(existingDesc, normDesc, StringComparison.Ordinal);
                    });

                    if (isDuplicate)
                    {
                        return Conflict(new
                        {
                            error = $"Duplicate hotel room service already exists for {tourService.RoomType} ({effStart:yyyy-MM-dd} to {effEnd:yyyy-MM-dd})."
                        });
                    }
                }
            }

            // [#75] Category-8 Invoiced Fee structured pax computation & positive quantity guard
            if (fix75 && tourService.ServiceCategoryId == 8)
            {
                bool hasStructuredPax = tourService.AdultCount.HasValue || tourService.ChildCount.HasValue || tourService.InfantCount.HasValue;
                if (hasStructuredPax)
                {
                    if ((tourService.AdultCount ?? 0) < 0 || (tourService.ChildCount ?? 0) < 0 || (tourService.InfantCount ?? 0) < 0)
                    {
                        return BadRequest(new { error = "Passenger counts (AdultCount, ChildCount, InfantCount) cannot be negative." });
                    }
                    tourService.Quantity = (tourService.AdultCount ?? 0) + (0.5m * (tourService.ChildCount ?? 0));
                    tourService.TotalAmount = Math.Round(tourService.Quantity * tourService.UnitPrice, 2);
                }

                if (tourService.Quantity <= 0)
                {
                    return BadRequest(new { error = "Invoiced Fee service must have a positive passenger quantity (> 0)." });
                }
            }

            // Auto-calculate TotalNights if dates provided and TotalNights is null/0
            if ((!tourService.TotalNights.HasValue || tourService.TotalNights.Value <= 0) &&
                tourService.ServiceDate.HasValue && tourService.ServiceEndDate.HasValue)
            {
                var diff = (tourService.ServiceEndDate.Value.Date - tourService.ServiceDate.Value.Date).Days;
                if (diff > 0) tourService.TotalNights = diff;
            }

            // Auto-calculate TotalAmount if 0 or not provided
            if (tourService.TotalAmount == 0)
            {
                if (tourService.ServiceCategoryId == 1 && tourService.RoomCount.HasValue && tourService.RoomCount > 0)
                {
                    int paxPerRoom = tourService.PricingBasis == "Room" ? 1 :
                        (tourService.RoomType?.Contains("Triple", StringComparison.OrdinalIgnoreCase) == true ||
                         tourService.RoomType?.Contains("DBL+EB", StringComparison.OrdinalIgnoreCase) == true ? 3 :
                         (tourService.RoomType?.Contains("Single", StringComparison.OrdinalIgnoreCase) == true ? 1 : 2));

                    decimal nights = tourService.TotalNights.HasValue && tourService.TotalNights > 0
                        ? tourService.TotalNights.Value
                        : (tourService.Quantity > 0 ? tourService.Quantity : 1);

                    tourService.TotalAmount = tourService.RoomCount.Value * paxPerRoom * nights * tourService.UnitPrice;
                    if (tourService.DiscountAmount.HasValue && tourService.DiscountAmount.Value > 0)
                    {
                        tourService.TotalAmount = Math.Max(0, tourService.TotalAmount - tourService.DiscountAmount.Value);
                    }
                }
                else
                {
                    tourService.TotalAmount = tourService.Quantity * tourService.UnitPrice;
                }
            }

            // Default provenance to ManualEntry if not explicitly tagged
            if (string.IsNullOrWhiteSpace(tourService.SourceType))
            {
                tourService.SourceType = ExcursionSalesSyncService.SourceManualEntry;
            }

            _context.TourServices.Add(tourService);
            await _context.SaveChangesAsync();

            // Synchronize parent Tour BaseFee flag
            var svcCat = await _context.ServiceCategories.FirstOrDefaultAsync(sc => sc.Id == tourService.ServiceCategoryId);
            if (fix72)
            {
                var tourServices = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .AsNoTracking()
                    .Where(ts => ts.TourId == tourService.TourId)
                    .ToListAsync();

                if (TourBaseFeeSyncHelper.IsCanonicalBaseFeeRow(tourService, tourServices, svcCat))
                {
                    var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == tourService.TourId);
                    if (tour != null)
                    {
                        tour.BaseFee = tourService.UnitPrice;
                        tour.TotalFee = tourService.TotalAmount;
                        await _context.SaveChangesAsync();
                    }
                }
            }
            else
            {
                bool isBaseFeeService = tourService.ServiceCategoryId == 8 ||
                    (svcCat != null && svcCat.IsBase && svcCat.IsRevenue && !svcCat.IsOperational) ||
                    (tourService.Description != null && tourService.Description.StartsWith("Base Tour Fee"));

                if (isBaseFeeService && tourService.IsRevenue == true)
                {
                    var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == tourService.TourId);
                    if (tour != null)
                    {
                        tour.BaseFee = tourService.UnitPrice;
                        tour.TotalFee = tourService.TotalAmount;
                        await _context.SaveChangesAsync();
                    }
                }
            }

            if (_mediator != null)
            {
                await _mediator.Publish(new TourServiceModifiedEvent(
                    tourService.TourId,
                    tourService.Id,
                    "Created",
                    AffectsSupplierCost: tourService.IsRevenue != true,
                    CorrelationId: GetCorrelationId()));
            }

            return CreatedAtAction(nameof(GetTourService), new { id = tourService.Id }, tourService);
        }

        // PUT: api/TourServices/5
        [HttpPut("{id}")]
        public async Task<IActionResult> PutTourService(int id, TourService tourService)
        {
            if (id != tourService.Id)
            {
                return BadRequest();
            }

            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);
            bool fix78 = IsFlagEnabled(FeatureFlagKeys.Fix78_HotelStaffDatesAndCalendarDedup);

            TourService? existingTracked = null;
            TourService? existingSnapshot = null;

            if (fix75)
            {
                existingTracked = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .FirstOrDefaultAsync(ts => ts.Id == id);
                if (existingTracked == null)
                {
                    return NotFound();
                }
            }
            else if (fix78 || fix72)
            {
                existingSnapshot = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(ts => ts.Id == id);
                if (existingSnapshot == null)
                {
                    return NotFound();
                }
            }

            var priorRow = existingTracked ?? existingSnapshot;
            int effectiveTourId = priorRow?.TourId ?? tourService.TourId;

            if (fix78)
            {
                var parentTour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == effectiveTourId);
                if (parentTour != null && parentTour.AccountingClosed)
                {
                    return BadRequest(new { error = "Tour accounting is closed. Cannot modify services while accounting is locked." });
                }
            }

            bool wasCanonicalBefore = false;
            if (fix72 && priorRow != null)
            {
                var allBefore = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .AsNoTracking()
                    .Where(ts => ts.TourId == effectiveTourId)
                    .ToListAsync();
                wasCanonicalBefore = TourBaseFeeSyncHelper.IsCanonicalBaseFeeRow(priorRow, allBefore, priorRow.ServiceCategory);
            }

            int targetCategoryId = tourService.ServiceCategoryId > 0
                ? tourService.ServiceCategoryId
                : (priorRow?.ServiceCategoryId ?? 0);

            // [#78] Normalize/sync hotel stay dates and ALWAYS recompute TotalNights on PUT
            if (fix78 && targetCategoryId == 1)
            {
                DateTime? effStart;
                if (priorRow != null && tourService.StartDate.HasValue && tourService.StartDate.Value.Date != priorRow.StartDate?.Date)
                    effStart = tourService.StartDate.Value.Date;
                else if (priorRow != null && tourService.ServiceDate.HasValue && tourService.ServiceDate.Value.Date != priorRow.ServiceDate?.Date)
                    effStart = tourService.ServiceDate.Value.Date;
                else
                    effStart = (tourService.StartDate ?? tourService.ServiceDate)?.Date;

                DateTime? effEnd;
                if (priorRow != null && tourService.EndDate.HasValue && tourService.EndDate.Value.Date != priorRow.EndDate?.Date)
                    effEnd = tourService.EndDate.Value.Date;
                else if (priorRow != null && tourService.ServiceEndDate.HasValue && tourService.ServiceEndDate.Value.Date != priorRow.ServiceEndDate?.Date)
                    effEnd = tourService.ServiceEndDate.Value.Date;
                else
                    effEnd = (tourService.EndDate ?? tourService.ServiceEndDate)?.Date;

                if (effStart.HasValue)
                {
                    tourService.StartDate = effStart.Value;
                    tourService.ServiceDate = effStart.Value;
                }
                if (effEnd.HasValue)
                {
                    tourService.EndDate = effEnd.Value;
                    tourService.ServiceEndDate = effEnd.Value;
                }
                if (effStart.HasValue && effEnd.HasValue)
                {
                    tourService.TotalNights = Math.Max(1, (effEnd.Value - effStart.Value).Days);
                }
            }

            // [#75] Category-8 Invoiced Fee structured pax computation & positive quantity guard
            if (fix75 && targetCategoryId == 8)
            {
                bool hasStructuredPax = tourService.AdultCount.HasValue || tourService.ChildCount.HasValue || tourService.InfantCount.HasValue;
                if (hasStructuredPax)
                {
                    if ((tourService.AdultCount ?? 0) < 0 || (tourService.ChildCount ?? 0) < 0 || (tourService.InfantCount ?? 0) < 0)
                    {
                        return BadRequest(new { error = "Passenger counts (AdultCount, ChildCount, InfantCount) cannot be negative." });
                    }
                    tourService.Quantity = (tourService.AdultCount ?? 0) + (0.5m * (tourService.ChildCount ?? 0));
                    tourService.TotalAmount = Math.Round(tourService.Quantity * tourService.UnitPrice, 2);
                }

                if (tourService.Quantity <= 0)
                {
                    return BadRequest(new { error = "Invoiced Fee service must have a positive passenger quantity (> 0)." });
                }
            }

            // Auto-calculate TotalNights if dates provided and TotalNights is null/0
            if ((!tourService.TotalNights.HasValue || tourService.TotalNights.Value <= 0) &&
                tourService.ServiceDate.HasValue && tourService.ServiceEndDate.HasValue)
            {
                var diff = (tourService.ServiceEndDate.Value.Date - tourService.ServiceDate.Value.Date).Days;
                if (diff > 0) tourService.TotalNights = diff;
            }

            // Recalculate TotalAmount if 0
            if (tourService.TotalAmount == 0)
            {
                if (targetCategoryId == 1 && tourService.RoomCount.HasValue && tourService.RoomCount > 0)
                {
                    int paxPerRoom = tourService.PricingBasis == "Room" ? 1 :
                        (tourService.RoomType?.Contains("Triple", StringComparison.OrdinalIgnoreCase) == true ||
                         tourService.RoomType?.Contains("DBL+EB", StringComparison.OrdinalIgnoreCase) == true ? 3 :
                         (tourService.RoomType?.Contains("Single", StringComparison.OrdinalIgnoreCase) == true ? 1 : 2));

                    decimal nights = tourService.TotalNights.HasValue && tourService.TotalNights > 0
                        ? tourService.TotalNights.Value
                        : (tourService.Quantity > 0 ? tourService.Quantity : 1);

                    tourService.TotalAmount = tourService.RoomCount.Value * paxPerRoom * nights * tourService.UnitPrice;
                    if (tourService.DiscountAmount.HasValue && tourService.DiscountAmount.Value > 0)
                    {
                        tourService.TotalAmount = Math.Max(0, tourService.TotalAmount - tourService.DiscountAmount.Value);
                    }
                }
                else
                {
                    tourService.TotalAmount = tourService.Quantity * tourService.UnitPrice;
                }
            }

            TourService entityToSync;
            if (fix75 && existingTracked != null)
            {
                // Explicit property updates on tracked DB entity so unsubmitted columns like SourceType are NEVER clobbered
                if (tourService.TourId > 0) existingTracked.TourId = tourService.TourId;
                if (tourService.ServiceCategoryId > 0 && existingTracked.ServiceCategoryId != tourService.ServiceCategoryId)
                {
                    existingTracked.ServiceCategoryId = tourService.ServiceCategoryId;
                    existingTracked.ServiceCategory = null;
                }
                existingTracked.Description = tourService.Description ?? string.Empty;
                existingTracked.Quantity = tourService.Quantity;
                existingTracked.UnitPrice = tourService.UnitPrice;
                existingTracked.TotalAmount = tourService.TotalAmount;

                if (tourService.AdultCount.HasValue || tourService.ChildCount.HasValue || tourService.InfantCount.HasValue)
                {
                    existingTracked.AdultCount = tourService.AdultCount ?? 0;
                    existingTracked.ChildCount = tourService.ChildCount ?? 0;
                    existingTracked.InfantCount = tourService.InfantCount ?? 0;
                }

                existingTracked.ServiceDate = tourService.ServiceDate;
                existingTracked.ServiceEndDate = tourService.ServiceEndDate;
                existingTracked.FlightNo = tourService.FlightNo;
                existingTracked.FromAirport = tourService.FromAirport;
                existingTracked.ToAirport = tourService.ToAirport;

                existingTracked.HotelId = tourService.HotelId;
                existingTracked.DriverId = tourService.DriverId;
                existingTracked.GuideId = tourService.GuideId;
                existingTracked.ExcursionId = tourService.ExcursionId;
                existingTracked.TransportCompanyId = tourService.TransportCompanyId;
                if (tourService.ExcursionPackageId.HasValue)
                {
                    existingTracked.ExcursionPackageId = tourService.ExcursionPackageId;
                }
                existingTracked.VendorId = tourService.VendorId;

                existingTracked.RoomType = tourService.RoomType;
                existingTracked.RoomCount = tourService.RoomCount;
                existingTracked.StartDate = tourService.StartDate;
                existingTracked.EndDate = tourService.EndDate;
                existingTracked.TotalNights = tourService.TotalNights;

                existingTracked.DblEbCount = tourService.DblEbCount;
                existingTracked.DblEbRate = tourService.DblEbRate;

                existingTracked.IncludeGuideRoom = tourService.IncludeGuideRoom;
                existingTracked.GuideStartDate = tourService.GuideStartDate;
                existingTracked.GuideEndDate = tourService.GuideEndDate;
                existingTracked.GuideNights = tourService.GuideNights;
                existingTracked.GuideRate = tourService.GuideRate;
                existingTracked.GuideTotal = tourService.GuideTotal;

                existingTracked.IncludeDriverRoom = tourService.IncludeDriverRoom;
                existingTracked.DriverStartDate = tourService.DriverStartDate;
                existingTracked.DriverEndDate = tourService.DriverEndDate;
                existingTracked.DriverNights = tourService.DriverNights;
                existingTracked.DriverRate = tourService.DriverRate;
                existingTracked.DriverTotal = tourService.DriverTotal;

                existingTracked.DiscountAmount = tourService.DiscountAmount;
                existingTracked.DiscountNotes = tourService.DiscountNotes;
                existingTracked.PricingBasis = tourService.PricingBasis;

                if (tourService.IsRevenue.HasValue)
                {
                    existingTracked.IsRevenue = tourService.IsRevenue;
                }

                // Never clobber existing provenance SourceType
                if (string.IsNullOrWhiteSpace(existingTracked.SourceType))
                {
                    existingTracked.SourceType = !string.IsNullOrWhiteSpace(tourService.SourceType)
                        ? tourService.SourceType
                        : ExcursionSalesSyncService.SourceManualEntry;
                }

                entityToSync = existingTracked;
            }
            else
            {
                _context.Entry(tourService).State = EntityState.Modified;
                entityToSync = tourService;
            }

            try
            {
                await _context.SaveChangesAsync();

                // Synchronize parent Tour BaseFee flag
                var putSvcCat = await _context.ServiceCategories.FirstOrDefaultAsync(sc => sc.Id == entityToSync.ServiceCategoryId);
                if (fix72)
                {
                    var tourServices = await _context.TourServices
                        .Include(ts => ts.ServiceCategory)
                        .AsNoTracking()
                        .Where(ts => ts.TourId == entityToSync.TourId)
                        .ToListAsync();

                    bool isCanonicalNow = TourBaseFeeSyncHelper.IsCanonicalBaseFeeRow(entityToSync, tourServices, putSvcCat);
                    if (isCanonicalNow)
                    {
                        var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == entityToSync.TourId);
                        if (tour != null)
                        {
                            tour.BaseFee = entityToSync.UnitPrice;
                            tour.TotalFee = entityToSync.TotalAmount;
                            await _context.SaveChangesAsync();
                        }
                    }
                    else if (wasCanonicalBefore)
                    {
                        await TourBaseFeeSyncHelper.SyncTourBaseFeeFromCanonicalRowsAsync(_context, entityToSync.TourId);
                    }
                }
                else
                {
                    bool isBaseFee = entityToSync.ServiceCategoryId == 8 ||
                        (putSvcCat != null && putSvcCat.IsBase && putSvcCat.IsRevenue && !putSvcCat.IsOperational) ||
                        (entityToSync.Description != null && entityToSync.Description.StartsWith("Base Tour Fee"));

                    if (isBaseFee && entityToSync.IsRevenue == true)
                    {
                        var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == entityToSync.TourId);
                        if (tour != null)
                        {
                            tour.BaseFee = entityToSync.UnitPrice;
                            tour.TotalFee = entityToSync.TotalAmount;
                            await _context.SaveChangesAsync();
                        }
                    }
                }
                if (_mediator != null)
                {
                    await _mediator.Publish(new TourServiceModifiedEvent(
                        entityToSync.TourId,
                        entityToSync.Id,
                        "Updated",
                        AffectsSupplierCost: entityToSync.IsRevenue != true,
                        CorrelationId: GetCorrelationId()));
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!TourServiceExists(id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }

            return NoContent();
        }

        // DELETE: api/TourServices/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteTourService(int id)
        {
            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix78 = IsFlagEnabled(FeatureFlagKeys.Fix78_HotelStaffDatesAndCalendarDedup);

            var tourService = await _context.TourServices
                .Include(ts => ts.ServiceCategory)
                .FirstOrDefaultAsync(ts => ts.Id == id);
            if (tourService == null)
            {
                return NotFound();
            }

            if (fix78)
            {
                var parentTour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourService.TourId);
                if (parentTour != null && parentTour.AccountingClosed)
                {
                    return BadRequest(new { error = "Tour accounting is closed. Cannot delete services while accounting is locked." });
                }
            }

            bool wasCanonicalBaseFee = false;
            bool wasNonTaxCat8 = false;
            if (fix72)
            {
                var allBeforeDelete = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .AsNoTracking()
                    .Where(ts => ts.TourId == tourService.TourId)
                    .ToListAsync();
                wasCanonicalBaseFee = TourBaseFeeSyncHelper.IsCanonicalBaseFeeRow(tourService, allBeforeDelete, tourService.ServiceCategory);
                wasNonTaxCat8 = tourService.ServiceCategoryId == TourBaseFeeSyncHelper.InvoicedFeeCategoryId
                    && !TourBaseFeeSyncHelper.IsCityTaxOrSecondaryFee(tourService);
            }

            bool isBaseFeeService = tourService.ServiceCategoryId == 8 ||
                (tourService.ServiceCategory != null && tourService.ServiceCategory.IsBase && tourService.ServiceCategory.IsRevenue && !tourService.ServiceCategory.IsOperational) ||
                (tourService.Description != null && tourService.Description.StartsWith("Base Tour Fee"));

            int tourId = tourService.TourId;
            int deletedSvcId = tourService.Id;

            _context.TourServices.Remove(tourService);
            await _context.SaveChangesAsync();

            if (fix72)
            {
                if (wasCanonicalBaseFee || wasNonTaxCat8)
                {
                    await TourBaseFeeSyncHelper.SyncTourBaseFeeFromCanonicalRowsAsync(_context, tourId);
                }
            }
            else if (isBaseFeeService)
            {
                var remainingBaseSvc = await _context.TourServices
                    .AnyAsync(ts => ts.TourId == tourId && ts.Id != deletedSvcId &&
                        (ts.ServiceCategoryId == 8 || (ts.ServiceCategory != null && ts.ServiceCategory.IsBase && ts.ServiceCategory.IsRevenue && !ts.ServiceCategory.IsOperational)));
                if (!remainingBaseSvc)
                {
                    var tour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == tourId);
                    if (tour != null)
                    {
                        tour.BaseFee = 0;
                        tour.TotalFee = 0;
                        await _context.SaveChangesAsync();
                    }
                }
            }

            if (_mediator != null)
            {
                await _mediator.Publish(new TourServiceModifiedEvent(
                    tourId,
                    deletedSvcId,
                    "Deleted",
                    AffectsSupplierCost: tourService.IsRevenue != true,
                    CorrelationId: GetCorrelationId()));
            }

            return NoContent();
        }

        // POST: api/TourServices/auto-generate-hotels/5
        [HttpPost("auto-generate-hotels/{tourId}")]
        public async Task<IActionResult> AutoGenerateHotels(int tourId)
        {
            if (IsFlagEnabled(FeatureFlagKeys.Fix76_DisableRoomingAutoHotels))
            {
                return BadRequest(new
                {
                    error = "Automatic hardcoded hotel generation is disabled. Please add contracted hotels manually or via a workbook containing a Hotels sheet."
                });
            }

            var tour = await _context.Tours.FindAsync(tourId);
            if (tour == null) return NotFound("Tour not found");

            var tourPassengers = await _context.Passengers
                .Where(p => p.TourId == tourId)
                .ToListAsync();

            if (!tourPassengers.Any())
            {
                return BadRequest("No passengers or room assignments found for this tour.");
            }

            // Correct Adults/Children/Pax from actual passengers using 12-year-old criteria
            DateTime refDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;
            int pChildren = tourPassengers.Count(p => PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, refDate));
            int pAdults = tourPassengers.Count(p => !PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, refDate) && !(p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK"))));
            int pInfants = tourPassengers.Count(p => p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK") || p.PaxType.ToUpper().Contains("INF")));

            if (pAdults + pChildren + pInfants > 0)
            {
                tour.Adults = pAdults;
                tour.Children = pChildren;
                tour.Infants = pInfants;
                tour.Pax = pAdults + pChildren + pInfants;
                if (tour.BaseFee > 0)
                {
                    tour.TotalFee = (tour.Adults * tour.BaseFee) + (tour.Children * tour.BaseFee * 0.5m);
                }
            }

            // Calculate rooms needed from passengers
            int dblPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("DOUBLE"));
            int twnPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("TWIN"));
            int sglPax = tourPassengers.Count(p => p.RoomType != null && p.RoomType.ToUpper().Contains("SINGLE"));
            int trnPPax = tourPassengers.Count(p => p.RoomType != null && (p.RoomType.ToUpper().Contains("TRIPLE") || p.RoomType.ToUpper().Contains("TRP") || p.RoomType.ToUpper().Contains("DBL+CHLD") || p.RoomType.ToUpper().Contains("DBL+EB")));

            int doubleRooms = (int)Math.Ceiling(dblPax / 2.0);
            int twinRooms = (int)Math.Ceiling(twnPax / 2.0);
            int singleRooms = sglPax;
            int tripleRooms = (int)Math.Ceiling(trnPPax / 3.0);

            // Remove existing hotel services for this tour
            var oldHotels = await _context.TourServices
                .Where(ts => ts.TourId == tourId && ts.ServiceCategoryId == 1)
                .ToListAsync();
            if (oldHotels.Any())
            {
                _context.TourServices.RemoveRange(oldHotels);
            }

            int totalTourNights = Math.Max(1, (int)(tour.EndDate.Date - tour.ArrivalDate.Date).TotalDays);
            int city3Nights = Math.Max(1, totalTourNights - 4); // City 1: 2 nts, City 2: 2 nts, City 3: remainder (e.g. 3 nts)

            var itinerary = new List<(string HotelName, int Nights)>
            {
                ("Hotel Canada", 2),
                ("Hotel Allegro", 2),
                ("Hotel Olympik", city3Nights)
            };

            DateTime curDate = tour.ArrivalDate.Date;
            var createdServices = new List<TourService>();

            foreach (var item in itinerary)
            {
                var dbHotel = await _context.Hotels.FirstOrDefaultAsync(h => h.Name.ToLower() == item.HotelName.ToLower());
                if (dbHotel == null)
                {
                    dbHotel = new Hotel
                    {
                        Name = item.HotelName,
                        Location = "Budapest-Vienna-Prague",
                        StarRating = 4,
                        SingleRate = 60,
                        DoubleRate = 45,
                        TwinRate = 45,
                        TripleRate = 40
                    };
                    _context.Hotels.Add(dbHotel);
                    await _context.SaveChangesAsync();
                }

                DateTime sDate = curDate;
                DateTime eDate = curDate.AddDays(item.Nights);
                curDate = eDate;

                void AddHotelRoom(int count, string rType, decimal roomRate, decimal paxRate)
                {
                    if (count > 0)
                    {
                        int paxPerRoom = rType == "Single" ? 1 : (rType == "Triple" ? 3 : 2);
                        string hotelBasis = (dbHotel.PricingBasis ?? "Pax").Trim();
                        bool isRoomBasis = hotelBasis.Equals("Room", StringComparison.OrdinalIgnoreCase);

                        decimal unitPrice;
                        decimal totalCost;

                        if (isRoomBasis)
                        {
                            unitPrice = roomRate > 0 ? roomRate : (paxRate > 0 ? paxRate * paxPerRoom : (rType == "Single" ? dbHotel.SingleRate : (rType == "Triple" ? dbHotel.TripleRate * 3 : dbHotel.DoubleRate * 2)));
                            if (unitPrice <= 0) unitPrice = 90m;
                            totalCost = count * item.Nights * unitPrice;
                        }
                        else
                        {
                            unitPrice = paxRate > 0 ? paxRate : (roomRate > 0 ? roomRate / paxPerRoom : (rType == "Single" ? dbHotel.SingleRate : (rType == "Triple" ? dbHotel.TripleRate : dbHotel.DoubleRate)));
                            if (unitPrice <= 0) unitPrice = 45m;
                            totalCost = count * paxPerRoom * item.Nights * unitPrice;
                        }

                        var ts = new TourService
                        {
                            TourId = tour.Id,
                            ServiceCategoryId = 1, // Hotel
                            Description = $"{item.HotelName} ({rType} Room)",
                            StartDate = sDate,
                            EndDate = eDate,
                            ServiceDate = sDate,
                            ServiceEndDate = eDate,
                            TotalNights = item.Nights,
                            RoomCount = count,
                            RoomType = rType,
                            Quantity = item.Nights,
                            UnitPrice = unitPrice,
                            PricingBasis = isRoomBasis ? "Room" : "Pax",
                            TotalAmount = totalCost,
                            HotelId = dbHotel.Id,
                            IsRevenue = false
                        };
                        _context.TourServices.Add(ts);
                        createdServices.Add(ts);
                    }
                }

                AddHotelRoom(doubleRooms, "Double", dbHotel.DoubleRoomRate, dbHotel.DoublePaxRate);
                AddHotelRoom(singleRooms, "Single", dbHotel.SingleRoomRate, dbHotel.SinglePaxRate);
                AddHotelRoom(tripleRooms, "Triple", dbHotel.TripleRoomRate, dbHotel.TriplePaxRate);
                AddHotelRoom(twinRooms, "Twin", dbHotel.TwinRoomRate, dbHotel.TwinPaxRate);
            }

            await _context.SaveChangesAsync();

            if (_mediator != null)
            {
                await _mediator.Publish(new TourServiceModifiedEvent(
                    tour.Id,
                    null,
                    "AutoGeneratedHotels",
                    AffectsSupplierCost: true,
                    CorrelationId: GetCorrelationId()));
            }

            return Ok(new { 
                Message = "Hotel services auto-generated successfully", 
                TourId = tour.Id, 
                Pax = tour.Pax,
                Adults = tour.Adults,
                Children = tour.Children,
                CreatedCount = createdServices.Count 
            });
        }

        private bool TourServiceExists(int id)
        {
            return _context.TourServices.Any(e => e.Id == id);
        }
    }
}
