using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;
using MyDmc.Api.Services.Tours;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/tours/{tourId}/excursion-sales")]
    public class TourExcursionSalesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IMediator? _mediator;
        private readonly ITourItineraryExcursionSyncService? _scheduleSync;

        public TourExcursionSalesController(
            MyDmcDbContext context,
            IMediator? mediator = null,
            ITourItineraryExcursionSyncService? scheduleSync = null)
        {
            _context = context;
            _mediator = mediator;
            _scheduleSync = scheduleSync;
        }

        private ITourItineraryExcursionSyncService ResolveScheduleSync() =>
            _scheduleSync ?? new TourItineraryExcursionSyncService(_context);

        private string? GetCorrelationId() => Request?.Headers["X-Correlation-Id"].FirstOrDefault();

        internal static HashSet<int>? ParsePersistedIdList(string? json)
        {
            if (json == null) return null;
            if (string.IsNullOrWhiteSpace(json)) return new HashSet<int>();
            try
            {
                var ids = JsonSerializer.Deserialize<List<int>>(json);
                return ids == null
                    ? new HashSet<int>()
                    : new HashSet<int>(ids.Where(id => id > 0));
            }
            catch
            {
                return new HashSet<int>();
            }
        }

        internal static string SerializeIdList(IEnumerable<int>? ids)
        {
            var normalized = (ids ?? Enumerable.Empty<int>())
                .Where(id => id > 0)
                .Distinct()
                .OrderBy(id => id)
                .ToList();
            return JsonSerializer.Serialize(normalized);
        }

        // PUT: api/tours/{tourId}/excursion-sales/schedule (Sprint M12B #85)
        [HttpPut("schedule")]
        public async Task<IActionResult> ScheduleExcursion(int tourId, [FromBody] ScheduleExcursionRequest req, CancellationToken ct)
        {
            if (req == null) return BadRequest(new { error = "Schedule request payload is required." });
            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Email) ?? "system";
            var syncSvc = ResolveScheduleSync();
            var result = await syncSvc.ScheduleExcursionAsync(tourId, req, actorEmail, ct);
            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new
                {
                    code = result.ErrorCode,
                    error = result.ErrorMessage,
                    conflictingExcursionName = result.ConflictingExcursionName,
                    dayNumber = req.DayNumber
                });
            }

            return Ok(new
            {
                schedule = result.Schedule,
                operatingDays = await syncSvc.GetOperatingDaysAsync(tourId, ct),
                schedules = await syncSvc.GetSchedulesAsync(tourId, ct)
            });
        }

        // DELETE: api/tours/{tourId}/excursion-sales/schedule/{scheduleId}
        [HttpDelete("schedule/{scheduleId:int}")]
        public async Task<IActionResult> RemoveExcursionSchedule(int tourId, int scheduleId, CancellationToken ct)
        {
            var syncSvc = ResolveScheduleSync();
            var removed = await syncSvc.RemoveScheduleAsync(tourId, scheduleId, ct);
            if (!removed) return NotFound(new { error = "Schedule entry not found." });
            return Ok(new
            {
                removed = true,
                scheduleId,
                operatingDays = await syncSvc.GetOperatingDaysAsync(tourId, ct),
                schedules = await syncSvc.GetSchedulesAsync(tourId, ct)
            });
        }

        private bool IsPlaceholder() => false;
        [HttpGet]
        public async Task<IActionResult> GetExcursionSales(int tourId)
        {
            var tour = await _context.Tours
                .Include(t => t.Project)
                .Include(t => t.Passengers)
                .Include(t => t.TourServices)
                    .ThenInclude(ts => ts.ServiceCategory)
                .FirstOrDefaultAsync(t => t.Id == tourId);

            if (tour == null)
            {
                return NotFound(new { error = $"Tour #{tourId} not found." });
            }

            // Determine Guide Name
            string guideName = "Unassigned Guide";
            var guideService = tour.TourServices.FirstOrDefault(ts =>
                ts.GuideId.HasValue ||
                ts.ServiceCategoryId == 4 ||
                (ts.ServiceCategory?.Name != null && ts.ServiceCategory.Name.ToLower().Contains("guide")));

            if (guideService != null)
            {
                if (guideService.GuideId.HasValue)
                {
                    var g = await _context.Guides.FindAsync(guideService.GuideId.Value);
                    if (g != null && !string.IsNullOrWhiteSpace(g.Name))
                    {
                        guideName = g.Name;
                    }
                }
                if (guideName == "Unassigned Guide" && !string.IsNullOrWhiteSpace(guideService.Description))
                {
                    guideName = guideService.Description.Replace("Guide:", "").Trim();
                }
            }

            decimal commissionRate = tour.GuideCommission > 0 ? tour.GuideCommission : 10.00m;

            var allExcursions = await _context.Excursions
                .OrderBy(e => e.Id)
                .ToListAsync();

            var activePackages = await _context.ExcursionPackages
                .Include(p => p.PackageItems)
                    .ThenInclude(pi => pi.Excursion)
                .Where(p => p.IsActive)
                .OrderBy(p => p.Id)
                .ToListAsync();

            var existingSales = await _context.TourExcursionSales
                .Where(s => s.TourId == tourId)
                .ToListAsync();

            var salesByExcursion = existingSales
                .Where(s => s.ExcursionId.HasValue)
                .GroupBy(s => s.ExcursionId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            var salesByPackage = existingSales
                .Where(s => s.ExcursionPackageId.HasValue)
                .GroupBy(s => s.ExcursionPackageId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());

            // Reconciliation diagnostics between TourServices (Cat 6) and TourExcursionSales
            var excServices = (tour.TourServices ?? new List<TourService>())
                .Where(ts => ts.ServiceCategoryId == 6 || ts.ExcursionId != null || ts.ExcursionPackageId != null)
                .ToList();

            var excRevServices = excServices.Where(ts => ts.IsRevenue == true).ToList();
            var excCostServices = excServices.Where(ts => ts.IsRevenue == false).ToList();

            decimal servicesRevenueTotal = Math.Round(excRevServices.Sum(ts => ts.TotalAmount), 2);
            decimal servicesCostTotal = Math.Round(excCostServices.Sum(ts => ts.TotalAmount), 2);
            var serviceExcursionIds = excRevServices
                .Where(ts => ts.ExcursionId.HasValue)
                .Select(ts => ts.ExcursionId!.Value)
                .Distinct()
                .ToList();

            var matrixCheck = ExcursionSalesSyncService.VerifyHorizontalAndVerticalTotals(existingSales);
            decimal salesLedgerTotal = matrixCheck.HorizontalSum;
            decimal variance = Math.Round(servicesRevenueTotal - salesLedgerTotal, 2);

            string mode;
            bool isInSync;
            if (existingSales.Count == 0 && servicesRevenueTotal == 0m)
            {
                mode = "Empty";
                isInSync = true;
            }
            else if (existingSales.Count == 0 && servicesRevenueTotal > 0m)
            {
                mode = "ManualServicesOnly";
                isInSync = false;
            }
            else if (Math.Abs(variance) < 0.01m && matrixCheck.IsMatrixConsistent)
            {
                mode = "Synced";
                isInSync = true;
            }
            else
            {
                mode = "OutOfSync";
                isInSync = false;
            }

            // Build excursion & package catalog lists — honor explicit per-tour customization strictly (even empty [])
            // while keeping smart initial defaults for untouched tours (where JSON columns are NULL).
            var serviceExcIdSet = new HashSet<int>(serviceExcursionIds);
            bool hasTourSpecificExcursions = salesByExcursion.Any() || serviceExcIdSet.Any();
            var persistedExcIds = ParsePersistedIdList(tour.SelectedExcursionIdsJson);
            var persistedPkgIds = ParsePersistedIdList(tour.SelectedPackageIdsJson);
            bool hasCustomExcursionSelection = persistedExcIds != null;
            bool hasCustomPackageSelection = persistedPkgIds != null;
            bool hasCustomCatalogSelection = hasCustomExcursionSelection || hasCustomPackageSelection;

            var excursionsList = allExcursions.Select(e =>
            {
                decimal effectivePrice = e.SalePrice > 0 ? e.SalePrice : (e.Price > 0 ? e.Price : 35.00m);
                string code = !string.IsNullOrWhiteSpace(e.TourCode) ? e.TourCode : (!string.IsNullOrWhiteSpace(e.Name) ? e.Name : $"EXC-{e.Id}");
                bool isSelected = hasCustomExcursionSelection
                    ? persistedExcIds!.Contains(e.Id)
                    : salesByExcursion.ContainsKey(e.Id) ||
                      serviceExcIdSet.Contains(e.Id) ||
                      (!hasTourSpecificExcursions && (
                          code == "BDP-Boat" || code == "PRG-KV" || code == "VN-Hallst" || code == "PRG-Folk" ||
                          e.Name.ToLower().Contains("danube") || e.Name.ToLower().Contains("karlovy") ||
                          e.Name.ToLower().Contains("hallstatt") || e.Name.ToLower().Contains("folklore")));

                var syncSvc = ResolveScheduleSync();
                var slotType = syncSvc.ClassifyTimeSlotType(e, e.TimeSlotType);
                return new
                {
                    id = e.Id,
                    name = e.Name,
                    code = code,
                    type = e.Type ?? "Excursion",
                    timeSlotType = slotType,
                    price = e.Price,
                    salePrice = effectivePrice,
                    isSelected = isSelected,
                    soldCount = salesByExcursion.ContainsKey(e.Id) ? salesByExcursion[e.Id] : 0
                };
            }).ToList();

            var packagesList = activePackages.Select(p =>
            {
                string code = !string.IsNullOrWhiteSpace(p.Code) ? p.Code : $"PACK-{p.Id}";
                bool isSelected = hasCustomPackageSelection
                    ? persistedPkgIds!.Contains(p.Id)
                    : true;

                return new
                {
                    id = p.Id,
                    name = p.Name,
                    code = code,
                    salePrice = p.SalePrice,
                    currency = p.Currency,
                    destination = p.Destination,
                    description = p.Description,
                    isSelected = isSelected,
                    itemCount = p.PackageItems.Count,
                    soldCount = salesByPackage.ContainsKey(p.Id) ? salesByPackage[p.Id] : 0,
                    items = p.PackageItems.OrderBy(pi => pi.DisplayOrder).Select(pi => new
                    {
                        id = pi.Id,
                        excursionId = pi.ExcursionId,
                        excursionName = pi.Excursion?.Name ?? $"Excursion #{pi.ExcursionId}",
                        dayNumber = pi.DefaultDayNumber,
                        displayOrder = pi.DisplayOrder,
                        allocationPct = pi.RevenueAllocationPercentage
                    }).ToList()
                };
            }).ToList();

            var selectedExcursionIds = excursionsList.Where(x => x.isSelected).Select(x => x.id).ToList();
            var selectedPackageIds = packagesList.Where(x => x.isSelected).Select(x => x.id).ToList();

            // Build passenger rooming list — ALWAYS evaluate passenger age against tour.ArrivalDate (not DateTime.Today)
            var passengers = (tour.Passengers ?? new List<Passenger>())
                .OrderBy(p => p.RoomNumber ?? 999)
                .ThenBy(p => p.LastName)
                .ThenBy(p => p.FirstName)
                .Select(p =>
                {
                    string roomStr = p.RoomNumber.HasValue
                        ? $"{(string.IsNullOrWhiteSpace(p.RoomType) ? "Room" : p.RoomType)} #{p.RoomNumber}"
                        : (!string.IsNullOrWhiteSpace(p.RoomType) ? p.RoomType : "Room TBD");

                    string paxType = ExcursionSalesSyncService.ResolvePaxTypeAtArrival(p, tour.ArrivalDate);
                    bool isChild = string.Equals(paxType, "Children", StringComparison.OrdinalIgnoreCase);
                    bool isInfant = string.Equals(paxType, "Infant", StringComparison.OrdinalIgnoreCase);

                    return new
                    {
                        id = p.Id,
                        name = string.IsNullOrWhiteSpace(p.Name) ? $"{p.FirstName} {p.LastName}".Trim() : p.Name,
                        firstName = p.FirstName,
                        lastName = p.LastName,
                        room = roomStr,
                        roomNumber = p.RoomNumber,
                        roomType = p.RoomType,
                        paxType = paxType,
                        isChild = isChild,
                        isInfant = isInfant
                    };
                }).ToList();

            bool isSettled = existingSales.Any(s => s.IsSettled);
            DateTime? settledAt = existingSales.FirstOrDefault(s => s.SettledAt.HasValue)?.SettledAt;
            string? settledBy = existingSales.FirstOrDefault(s => !string.IsNullOrEmpty(s.SettledBy))?.SettledBy;

            var scheduleSync = ResolveScheduleSync();
            try { await scheduleSync.SyncItineraryExcursionsToSchedulesAsync(tourId); } catch { }
            var operatingDays = await scheduleSync.GetOperatingDaysAsync(tourId);
            var schedules = await scheduleSync.GetSchedulesAsync(tourId);
            bool isItineraryScoped = schedules.Count > 0;

            return Ok(new
            {
                tourId = tour.Id,
                tourCode = tour.TourCode,
                destination = tour.Destination,
                arrivalDate = tour.ArrivalDate,
                endDate = tour.EndDate,
                accountingClosed = tour.AccountingClosed,
                isItineraryScoped = isItineraryScoped,
                operatingDays = operatingDays,
                schedules = schedules,
                projectCode = tour.Project?.ProjectCode ?? $"PRJ-{tour.ProjectId}",
                projectName = tour.Project?.Description ?? "",
                guideName = guideName,
                guideCommissionRate = commissionRate,
                paxCount = passengers.Count > 0 ? passengers.Count : tour.Pax,
                isSettled = isSettled,
                settledAt = settledAt,
                settledBy = settledBy,
                reconciliation = new
                {
                    mode = mode,
                    isInSync = isInSync,
                    isMatrixConsistent = matrixCheck.IsMatrixConsistent,
                    servicesRevenueTotal = servicesRevenueTotal,
                    servicesCostTotal = servicesCostTotal,
                    servicesExcursionCount = excRevServices.Count,
                    salesLedgerTotal = salesLedgerTotal,
                    horizontalTotal = matrixCheck.HorizontalSum,
                    verticalTotal = matrixCheck.VerticalSum,
                    variance = variance,
                    serviceExcursionIds = serviceExcursionIds
                },
                passengers = passengers,
                hasCustomCatalogSelection = hasCustomCatalogSelection,
                selectedExcursionIds = selectedExcursionIds,
                selectedPackageIds = selectedPackageIds,
                excursions = excursionsList,
                packages = packagesList,
                sales = existingSales.Select(s => new
                {
                    id = s.Id,
                    passengerId = s.PassengerId,
                    excursionId = s.ExcursionId,
                    excursionPackageId = s.ExcursionPackageId,
                    unitPrice = s.UnitPrice,
                    isCustomPrice = s.IsCustomPrice,
                    paymentMethod = s.PaymentMethod,
                    isSettled = s.IsSettled
                })
            });
        }

        // PUT: api/tours/6128/excursion-sales/catalog-selection
        [HttpPut("catalog-selection")]
        public async Task<IActionResult> SaveCatalogSelection(int tourId, [FromBody] CatalogSelectionRequest? request)
        {
            if (request == null)
            {
                return BadRequest(new { error = "Request payload cannot be empty." });
            }

            var tour = await _context.Tours.FindAsync(tourId);
            if (tour == null)
            {
                return NotFound(new { error = $"Tour #{tourId} not found." });
            }

            if (tour.AccountingClosed)
            {
                return Conflict(new
                {
                    code = "TOUR_ACCOUNTING_CLOSED",
                    error = $"Tour #{tourId} ({tour.TourCode}) has Accounting Closed. Re-open accounting before changing catalog selection."
                });
            }

            if (request.SelectedExcursionIds != null)
            {
                var validExcIds = await _context.Excursions.Select(e => e.Id).ToListAsync();
                var validExcSet = new HashSet<int>(validExcIds);
                tour.SelectedExcursionIdsJson = SerializeIdList(request.SelectedExcursionIds.Where(id => validExcSet.Contains(id)));
            }

            if (request.SelectedPackageIds != null)
            {
                var validPkgIds = await _context.ExcursionPackages.Where(p => p.IsActive).Select(p => p.Id).ToListAsync();
                var validPkgSet = new HashSet<int>(validPkgIds);
                tour.SelectedPackageIdsJson = SerializeIdList(request.SelectedPackageIds.Where(id => validPkgSet.Contains(id)));
            }

            await _context.SaveChangesAsync();

            var finalExcIds = (ParsePersistedIdList(tour.SelectedExcursionIdsJson) ?? new HashSet<int>()).OrderBy(x => x).ToList();
            var finalPkgIds = (ParsePersistedIdList(tour.SelectedPackageIdsJson) ?? new HashSet<int>()).OrderBy(x => x).ToList();

            return Ok(new
            {
                success = true,
                tourId = tourId,
                hasCustomCatalogSelection = tour.SelectedExcursionIdsJson != null || tour.SelectedPackageIdsJson != null,
                selectedExcursionIds = finalExcIds,
                selectedPackageIds = finalPkgIds
            });
        }

        // POST: api/tours/6128/excursion-sales/bulk-settlement
        [HttpPost("bulk-settlement")]
        public async Task<IActionResult> BulkSettlement(int tourId, [FromBody] BulkSettlementRequest request)
        {
            if (request == null)
            {
                return BadRequest(new { error = "Request payload cannot be empty." });
            }

            var tour = await _context.Tours
                .Include(t => t.Passengers)
                .Include(t => t.TourServices)
                .FirstOrDefaultAsync(t => t.Id == tourId);

            if (tour == null)
            {
                return NotFound(new { error = $"Tour #{tourId} not found." });
            }

            if (tour.AccountingClosed)
            {
                return Conflict(new
                {
                    code = "TOUR_ACCOUNTING_CLOSED",
                    error = $"Tour #{tourId} ({tour.TourCode}) has Accounting Closed. Re-open accounting before modifying excursion sales."
                });
            }

            // Guard against accidental empty-matrix wipe of existing Category 6 Services (Mode 1 protection!)
            var validIncomingItems = (request.Sales ?? new List<ExcursionSaleItemDto>())
                .Where(item => (item.ExcursionPackageId.HasValue && item.ExcursionPackageId.Value > 0) ||
                               (item.ExcursionId.HasValue && item.ExcursionId.Value > 0))
                .ToList();

            decimal existingCat6Revenue = (tour.TourServices ?? new List<TourService>())
                .Where(ts => (ts.ServiceCategoryId == 6 || ts.ExcursionId != null || ts.ExcursionPackageId != null) && ts.IsRevenue == true)
                .Sum(ts => ts.TotalAmount);

            if (validIncomingItems.Count == 0 && existingCat6Revenue > 0m && !request.ConfirmClearAll)
            {
                return Conflict(new
                {
                    code = "EMPTY_SETTLEMENT_WOULD_WIPE_SERVICES",
                    error = $"Blocked: Submitting an empty Excursion Sales matrix would clear €{existingCat6Revenue:F2} of existing Excursion revenue in Services. Populate the passenger matrix or pass confirmClearAll=true explicitly.",
                    existingServicesRevenue = existingCat6Revenue
                });
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            IActionResult result = StatusCode(500, new { error = "Settlement failed." });

            await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    // Serialize concurrent settlements on the same Tour via Ring 3 TenantDapperGuard (safe fallback for InMemory in unit tests)
                    if (_context.Database.IsSqlServer())
                    {
                        var dapperGuard = HttpContext?.RequestServices.GetService<MyDmc.Api.Data.Tenancy.ITenantDapperGuard>();
                        if (dapperGuard != null)
                        {
                            await dapperGuard.QueryAsync(
                                "SELECT [Id] FROM [Tours] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = @Id AND [TenantId] = @TenantId",
                                new { Id = tourId });
                        }
                    }

                    var tourPassengers = (tour.Passengers ?? new List<Passenger>()).ToDictionary(p => p.Id, p => p);
                    var excursionsDict = await _context.Excursions.ToDictionaryAsync(e => e.Id, e => e);
                    var packagesDict = await _context.ExcursionPackages
                        .Include(p => p.PackageItems)
                            .ThenInclude(pi => pi.Excursion)
                        .ToDictionaryAsync(p => p.Id, p => p);

                    var now = DateTime.UtcNow;
                    string settler = !string.IsNullOrWhiteSpace(request.SettledBy) ? request.SettledBy.Trim() : "Guide";

                    var newSales = new List<TourExcursionSale>();
                    var seenKeys = new HashSet<string>();

                    foreach (var item in validIncomingItems)
                    {
                        if (item.UnitPrice < 0m)
                        {
                            await transaction.RollbackAsync();
                            result = BadRequest(new { error = $"Invalid negative UnitPrice ({item.UnitPrice}) for passenger #{item.PassengerId}." });
                            return;
                        }

                        if (!tourPassengers.TryGetValue(item.PassengerId, out var pax))
                        {
                            await transaction.RollbackAsync();
                            result = BadRequest(new { error = $"Passenger #{item.PassengerId} does not belong to Tour #{tourId}." });
                            return;
                        }

                        bool isPackageSale = item.ExcursionPackageId.HasValue && item.ExcursionPackageId.Value > 0;
                        bool isExcursionSale = !isPackageSale && item.ExcursionId.HasValue && item.ExcursionId.Value > 0;

                        decimal basePrice = 0m;
                        string dedupKey;
                        if (isPackageSale)
                        {
                            if (!packagesDict.TryGetValue(item.ExcursionPackageId!.Value, out var pkg))
                            {
                                await transaction.RollbackAsync();
                                result = BadRequest(new { error = $"ExcursionPackage #{item.ExcursionPackageId.Value} not found." });
                                return;
                            }
                            basePrice = pkg.SalePrice;
                            dedupKey = $"{item.PassengerId}:PKG:{pkg.Id}";
                        }
                        else
                        {
                            if (!excursionsDict.TryGetValue(item.ExcursionId!.Value, out var exc))
                            {
                                await transaction.RollbackAsync();
                                result = BadRequest(new { error = $"Excursion #{item.ExcursionId.Value} not found." });
                                return;
                            }
                            basePrice = exc.SalePrice > 0 ? exc.SalePrice : (exc.Price > 0 ? exc.Price : 35.00m);
                            dedupKey = $"{item.PassengerId}:EXC:{exc.Id}";
                        }

                        if (!seenKeys.Add(dedupKey)) continue; // Deduplicate duplicate keys in payload

                        string paxType = ExcursionSalesSyncService.ResolvePaxTypeAtArrival(pax, tour.ArrivalDate);
                        var (effectiveUnitPrice, _, isCustom) = ExcursionSalesSyncService.ResolveEffectiveUnitPrice(
                            basePrice,
                            paxType,
                            item.UnitPrice,
                            item.IsCustomPrice);

                        newSales.Add(new TourExcursionSale
                        {
                            TourId = tourId,
                            PassengerId = item.PassengerId,
                            ExcursionId = isPackageSale ? null : item.ExcursionId,
                            ExcursionPackageId = isPackageSale ? item.ExcursionPackageId : null,
                            UnitPrice = effectiveUnitPrice,
                            IsCustomPrice = isCustom,
                            PaymentMethod = !string.IsNullOrWhiteSpace(item.PaymentMethod) ? item.PaymentMethod : "Cash EUR",
                            IsSettled = true,
                            CreatedAt = now,
                            SettledAt = now,
                            SettledBy = settler
                        });
                    }

                    // Horizontal & Vertical Accuracy Control BEFORE writing
                    var matrixCheck = ExcursionSalesSyncService.VerifyHorizontalAndVerticalTotals(newSales);
                    if (!matrixCheck.IsMatrixConsistent)
                    {
                        await transaction.RollbackAsync();
                        result = UnprocessableEntity(new
                        {
                            code = "MATRIX_SUMMARY_MISMATCH",
                            error = $"Horizontal sum (€{matrixCheck.HorizontalSum:F2}) does not match Vertical sum (€{matrixCheck.VerticalSum:F2}).",
                            horizontalSum = matrixCheck.HorizontalSum,
                            verticalSum = matrixCheck.VerticalSum
                        });
                        return;
                    }

                    // STEP 1: Persist Passenger Sales Ledger (TourExcursionSales)
                    var currentSales = await _context.TourExcursionSales
                        .Where(s => s.TourId == tourId)
                        .ToListAsync();
                    if (currentSales.Any())
                    {
                        _context.TourExcursionSales.RemoveRange(currentSales);
                    }
                    if (newSales.Any())
                    {
                        _context.TourExcursionSales.AddRange(newSales);
                    }

                    // STEP 2 (Chained Backend Sync): Update TourServices (AR Revenue + AP Supplier Cost) + Assert 3-Way Match
                    var syncResult = await ExcursionSalesSyncService.SyncSalesToTourServicesAsync(
                        _context,
                        tour,
                        newSales,
                        excursionsDict,
                        packagesDict,
                        replaceMatchedLegacyServices: newSales.Any() || request.ConfirmClearAll);

                    decimal computedGross = matrixCheck.HorizontalSum;
                    decimal commRate = (tour.GuideCommission > 0 ? tour.GuideCommission : 10.00m) / 100m;
                    decimal computedCommission = Math.Round(computedGross * commRate, 2);
                    decimal computedNet = Math.Round(computedGross - computedCommission, 2);

                    // STEP 3: Record Verified Audit Log Entry
                    string voucherNo = $"GS-{tourId}-{DateTime.UtcNow:yyyyMMdd}";
                    var (actorId, actorName, actorEmail, actorRole) = ResolveActor(settler);

                    _context.AuditLogs.Add(new AuditLog
                    {
                        UserId = actorId,
                        UserName = actorName,
                        UserEmail = actorEmail,
                        UserRole = actorRole,
                        Action = "GUIDE_SETTLEMENT",
                        EntityName = "Tour",
                        EntityId = tourId.ToString(),
                        Summary = $"Guide excursion settlement voucher #{voucherNo} by {settler}: {newSales.Count} tickets, Gross Revenue €{computedGross:F2} (Horizontal=Vertical=Services ✓), Supplier AP €{syncResult.SyncedCostTotal:F2}, Commission €{computedCommission:F2}, Net Cash €{computedNet:F2}.",
                        Timestamp = now
                    });

                    // Persist custom catalog selection submitted with settlement (if provided)
                    if (request.SelectedExcursionIds != null)
                    {
                        tour.SelectedExcursionIdsJson = SerializeIdList(
                            request.SelectedExcursionIds.Where(id => excursionsDict.ContainsKey(id)));
                    }
                    if (request.SelectedPackageIds != null)
                    {
                        tour.SelectedPackageIdsJson = SerializeIdList(
                            request.SelectedPackageIds.Where(id => packagesDict.ContainsKey(id)));
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    decimal cashTotal = Math.Round(newSales.Where(s => string.IsNullOrWhiteSpace(s.PaymentMethod) || s.PaymentMethod.Contains("Cash", StringComparison.OrdinalIgnoreCase)).Sum(s => s.UnitPrice), 2);
                    decimal cardTotal = Math.Round(newSales.Where(s => !string.IsNullOrWhiteSpace(s.PaymentMethod) && (s.PaymentMethod.Contains("Card", StringComparison.OrdinalIgnoreCase) || s.PaymentMethod.Contains("POS", StringComparison.OrdinalIgnoreCase))).Sum(s => s.UnitPrice), 2);
                    decimal agencyTotal = Math.Round(computedGross - cashTotal - cardTotal, 2);

                    if (_mediator != null)
                    {
                        await _mediator.Publish(new ExcursionSaleRecordedEvent(
                            tourId,
                            newSales.Count,
                            computedGross,
                            cashTotal,
                            cardTotal,
                            agencyTotal,
                            GetCorrelationId()));
                    }

                    result = Ok(new
                    {
                        success = true,
                        voucherNo = voucherNo,
                        settledAt = now,
                        settledBy = settler,
                        totalTickets = newSales.Count,
                        totalGross = computedGross,
                        horizontalSum = matrixCheck.HorizontalSum,
                        verticalSum = matrixCheck.VerticalSum,
                        servicesSyncedRevenue = syncResult.SyncedRevenueTotal,
                        servicesSyncedCost = syncResult.SyncedCostTotal,
                        isThreeWayMatchVerified = syncResult.IsThreeWayMatchVerified,
                        guideCommission = computedCommission,
                        netCashHandover = computedNet,
                        salesCount = newSales.Count
                    });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    result = StatusCode(500, new { error = "Settlement failed.", details = ex.Message });
                }
            });

            return result;
        }

        // DELETE: api/tours/6128/excursion-sales/reset
        [HttpDelete("reset")]
        public async Task<IActionResult> ResetSales(int tourId)
        {
            var tour = await _context.Tours.FindAsync(tourId);
            if (tour == null) return NotFound(new { error = $"Tour #{tourId} not found." });
            if (tour.AccountingClosed)
            {
                return Conflict(new { code = "TOUR_ACCOUNTING_CLOSED", error = "Cannot reset sales while Accounting is closed." });
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                using var tx = await _context.Database.BeginTransactionAsync();
                var sales = await _context.TourExcursionSales.Where(s => s.TourId == tourId).ToListAsync();
                if (sales.Any())
                {
                    _context.TourExcursionSales.RemoveRange(sales);
                }

                // Only remove Services generated from ExcursionSalesSync (preserve ManualEntry historical rows!)
                var syncedServices = await _context.TourServices
                    .Where(ts => ts.TourId == tourId && ts.SourceType == ExcursionSalesSyncService.SourceExcursionSalesSync)
                    .ToListAsync();

                if (syncedServices.Any())
                {
                    _context.TourServices.RemoveRange(syncedServices);
                }

                var (actorId, actorName, actorEmail, actorRole) = ResolveActor("Administrator");
                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = actorId,
                    UserName = actorName,
                    UserEmail = actorEmail,
                    UserRole = actorRole,
                    Action = "RESET_EXCURSION_SALES",
                    EntityName = "TourExcursionSale",
                    EntityId = tourId.ToString(),
                    Summary = $"Reset {sales.Count} Excursion Sales and {syncedServices.Count} synced Excursion Services for Tour #{tourId} (ManualEntry services preserved).",
                    Timestamp = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            });

            if (_mediator != null)
            {
                await _mediator.Publish(new ExcursionSaleRecordedEvent(tourId, 0, 0m, 0m, 0m, 0m, GetCorrelationId()));
            }

            return Ok(new { success = true, message = $"Excursion sales for Tour #{tourId} have been reset." });
        }

        private (int UserId, string UserName, string UserEmail, string UserRole) ResolveActor(string fallbackName)
        {
            int userId = 1;
            var idClaim = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(idClaim, out int parsedId)) userId = parsedId;

            string userEmail = User?.FindFirst(ClaimTypes.Email)?.Value
                ?? Request.Headers["X-User-Email"].FirstOrDefault()
                ?? "guide@uno-dmc.cz";
            string userName = User?.FindFirst(ClaimTypes.Name)?.Value
                ?? Request.Headers["X-User-Name"].FirstOrDefault()
                ?? fallbackName;
            string userRole = User?.FindFirst(ClaimTypes.Role)?.Value
                ?? Request.Headers["X-User-Role"].FirstOrDefault()
                ?? "Guide";

            try { userName = Uri.UnescapeDataString(userName); } catch { }
            try { userEmail = Uri.UnescapeDataString(userEmail); } catch { }

            return (userId, userName, userEmail, userRole);
        }
    }

    public class CatalogSelectionRequest
    {
        public List<int>? SelectedExcursionIds { get; set; }
        public List<int>? SelectedPackageIds { get; set; }
    }

    public class BulkSettlementRequest
    {
        public string SettledBy { get; set; } = string.Empty;
        public List<ExcursionSaleItemDto> Sales { get; set; } = new();
        public List<int>? SelectedExcursionIds { get; set; }
        public List<int>? SelectedPackageIds { get; set; }
        public decimal TotalGross { get; set; }
        public decimal GuideCommission { get; set; }
        public decimal NetCashHandover { get; set; }
        public bool ConfirmClearAll { get; set; } = false;
    }

    public class ExcursionSaleItemDto
    {
        public int PassengerId { get; set; }
        public int? ExcursionId { get; set; }
        public int? ExcursionPackageId { get; set; }
        public decimal UnitPrice { get; set; }
        public bool IsCustomPrice { get; set; } = false;
        public string PaymentMethod { get; set; } = "Cash EUR";
    }
}
