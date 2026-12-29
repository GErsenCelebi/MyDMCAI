using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
using MediatR;
using System.IO;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ToursController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IStorageService _storageService;
        private readonly IFeatureFlagService? _featureFlags;
        private readonly IMediator? _mediator;
        private readonly ITourFinancialLedgerService? _ledgerService;
        private readonly ITenantContext? _tenantContext;
        private readonly ITenantCapabilityService? _capabilities;

        public ToursController(
            MyDmcDbContext context,
            IStorageService storageService,
            IFeatureFlagService? featureFlags = null,
            IMediator? mediator = null,
            ITourFinancialLedgerService? ledgerService = null,
            ITenantContext? tenantContext = null,
            ITenantCapabilityService? capabilities = null)
        {
            _context = context;
            _storageService = storageService;
            _featureFlags = featureFlags;
            _mediator = mediator;
            _ledgerService = ledgerService;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
        }

        private string? GetCorrelationId() => Request?.Headers["X-Correlation-Id"].FirstOrDefault();

        private bool IsFlagEnabled(string key) => _featureFlags?.IsEnabled(key) ?? false;

        // GET: api/Tours?projectId=1&includeArchived=true&maxCompletedAgeDays=30
        [HttpGet]
        public async Task<IActionResult> GetTours(
            [FromQuery] int? projectId,
            [FromQuery] bool includeArchived = true,
            [FromQuery] int maxCompletedAgeDays = 30)
        {
            try
            {
                var query = _context.Tours
                    .Include(t => t.TourStatus)
                    .Include(t => t.Project)
                        .ThenInclude(p => p!.Client)
                    .Include(t => t.TourServices)
                    .AsNoTracking()
                    .AsQueryable();

                if (projectId.HasValue)
                {
                    query = query.Where(t => t.ProjectId == projectId.Value);
                }

                // Guide Role Access Restriction: Guides only see tours they are assigned to
                var userRole = Request?.Headers["X-User-Role"].FirstOrDefault();
                if (string.Equals(userRole, "Guide", StringComparison.OrdinalIgnoreCase))
                {
                    int? currentGuideId = null;
                    if (int.TryParse(Request?.Headers["X-User-Guide-Id"].FirstOrDefault(), out var parsedGId))
                    {
                        currentGuideId = parsedGId;
                    }
                    else
                    {
                        var userEmail = Request?.Headers["X-User-Email"].FirstOrDefault()?.Trim().ToLower();
                        if (!string.IsNullOrEmpty(userEmail))
                        {
                            var dbUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == userEmail || u.Email.Split('@')[0].ToLower() == userEmail);
                            if (dbUser != null) currentGuideId = dbUser.GuideId;
                        }
                    }

                    if (currentGuideId.HasValue)
                    {
                        query = query.Where(t => t.TourServices.Any(ts => ts.GuideId == currentGuideId.Value));
                    }
                    else
                    {
                        query = query.Where(t => false);
                    }
                }

                // Issue #91: Completed/Cancelled tour retention & archived date filtering
                int effectiveMaxAgeDays = maxCompletedAgeDays < 0 ? 30 : maxCompletedAgeDays;
                DateTime minValidDate = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                DateTime archiveCutoffUtc = DateTime.UtcNow.AddDays(-effectiveMaxAgeDays);

                var archivedQuery = query.Where(t =>
                    (t.TourStatusId == 5 || t.TourStatusId == 6) &&
                    ((t.EndDate >= minValidDate ? t.EndDate : t.ArrivalDate) < archiveCutoffUtc));

                int archivedCompletedCount = await archivedQuery.CountAsync(t => t.TourStatusId == 5);
                int archivedCancelledCount = await archivedQuery.CountAsync(t => t.TourStatusId == 6);
                int archivedTotalCount = archivedCompletedCount + archivedCancelledCount;

                if (Response?.Headers != null)
                {
                    Response.Headers["X-Archived-Count"] = archivedTotalCount.ToString();
                    Response.Headers["X-Archived-Completed-Count"] = archivedCompletedCount.ToString();
                    Response.Headers["X-Archived-Cancelled-Count"] = archivedCancelledCount.ToString();
                    Response.Headers["X-Archive-Cutoff-Days"] = effectiveMaxAgeDays.ToString();
                }

                if (!includeArchived)
                {
                    query = query.Where(t =>
                        !(
                            (t.TourStatusId == 5 || t.TourStatusId == 6) &&
                            ((t.EndDate >= minValidDate ? t.EndDate : t.ArrivalDate) < archiveCutoffUtc)
                        ));
                }

                var tours = await query.OrderByDescending(t => t.Id).ToListAsync();
                bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);

                var result = tours.Select(t => new
                {
                    t.Id,
                    t.TourCode,
                    t.Destination,
                    t.ArrivalDate,
                    StartDate = t.ArrivalDate,
                    t.EndDate,
                    t.Pax,
                    t.Adults,
                    t.Children,
                    t.Infants,
                    BaseFee = fix72 ? t.BaseFee : (t.BaseFee > 0 ? t.BaseFee : 250m),
                    t.TotalFee,
                    GuideCommission = t.GuideCommission > 0 ? t.GuideCommission : 10m,
                    t.TourStatusId,
                    t.ProjectId,
                    t.ArrivalFlight,
                    t.DepartureFlight,
                    t.ArrivalAirport,
                    t.DepartureAirport,
                    t.Notes,
                    t.AccountingClosed,
                    t.OriginItineraryId,
                    IsArchived = (t.TourStatusId == 5 || t.TourStatusId == 6) &&
                                 ((t.EndDate >= minValidDate ? t.EndDate : t.ArrivalDate) < archiveCutoffUtc),
                    TourStatus = t.TourStatus != null ? new { t.TourStatus.Id, t.TourStatus.Name, t.TourStatus.OrderIndex } : null,
                    Project = t.Project != null ? new { t.Project.Id, t.Project.ProjectCode, Client = t.Project.Client != null ? new { t.Project.Client.Id, t.Project.Client.Name } : null } : null,
                    MissingMainServices = MainServicesHelper.GetMissingMainServices(t, t.TourServices),
                    TourServices = (t.TourServices ?? new List<TourService>()).Select(ts => new
                    {
                        ts.Id,
                        ts.ServiceCategoryId,
                        ts.GuideId,
                        ts.Description
                    })
                });

                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new {
                    error = ex.Message,
                    innerError = ex.InnerException?.Message,
                    stackTrace = ex.StackTrace
                });
            }
        }

        // GET: api/Tours/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Tour>> GetTour(int id)
        {
            var tour = await _context.Tours
                .Include(t => t.TourStatus)
                .Include(t => t.Project)
                .Include(t => t.TourServices!)
                    .ThenInclude(ts => ts.ServiceCategory)
                .Include(t => t.Bookings)
                .Include(t => t.Passengers)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (tour == null)
            {
                return NotFound();
            }

            // Guide Access Verification: Guides may only view tours they are assigned to
            var tourReqRole = Request?.Headers["X-User-Role"].FirstOrDefault();
            if (string.Equals(tourReqRole, "Guide", StringComparison.OrdinalIgnoreCase))
            {
                int? guideId = null;
                if (int.TryParse(Request?.Headers["X-User-Guide-Id"].FirstOrDefault(), out var parsedGId))
                {
                    guideId = parsedGId;
                }
                else
                {
                    var userEmail = Request?.Headers["X-User-Email"].FirstOrDefault()?.Trim().ToLower();
                    if (!string.IsNullOrEmpty(userEmail))
                    {
                        var dbUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == userEmail || u.Email.Split('@')[0].ToLower() == userEmail);
                        if (dbUser != null) guideId = dbUser.GuideId;
                    }
                }

                bool isAssigned = guideId.HasValue && tour.TourServices != null && tour.TourServices.Any(ts => ts.GuideId == guideId.Value);
                if (!isAssigned)
                {
                    return StatusCode(403, new { error = "Access denied. Guides are only permitted to view tours to which they are assigned." });
                }
            }

            // Auto-heal: If tour.Pax == 0 but passengers exist in database, synchronize pax count automatically
            if (tour.Pax == 0 && tour.Passengers != null && tour.Passengers.Any())
            {
                var payingPax = tour.Passengers.Where(p => 
                    !p.FirstName.ToUpper().Contains("DRIVER") &&
                    !p.FirstName.ToUpper().Contains("GUIDE") &&
                    !p.FirstName.ToUpper().Contains("REHBER") &&
                    !p.FirstName.ToUpper().Contains("KAPTAN") &&
                    !p.FirstName.ToUpper().Contains("SOFOR") &&
                    !p.FirstName.ToUpper().Contains("SOFÖR") &&
                    !p.FirstName.ToUpper().Contains("ŞÖFÖR")).ToList();

                DateTime tourRefDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;
                int pAdultsCount = payingPax.Count(p => !PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, tourRefDate) && !(p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK"))));
                int pChildrenCount = payingPax.Count(p => PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, tourRefDate));
                int pInfantsCount = payingPax.Count(p => p.PaxType != null && (p.PaxType.ToUpper().Contains("INFANT") || p.PaxType.ToUpper().Contains("BEBEK") || p.PaxType.ToUpper().Contains("INF")));

                int totalCount = pAdultsCount + pChildrenCount + pInfantsCount;
                if (totalCount == 0) totalCount = tour.Passengers.Count;

                tour.Adults = pAdultsCount > 0 ? pAdultsCount : totalCount;
                tour.Children = pChildrenCount;
                tour.Infants = pInfantsCount;
                tour.Pax = totalCount;

                if (tour.BaseFee > 0)
                {
                    tour.TotalFee = (tour.Adults * tour.BaseFee) + (tour.Children * tour.BaseFee * 0.5m);
                }

                await _context.SaveChangesAsync();
            }

            tour.MissingMainServices = MainServicesHelper.GetMissingMainServices(tour, tour.TourServices);
            return tour;
        }

        // POST: api/Tours
        [HttpPost]
        public async Task<ActionResult<Tour>> PostTour(Tour tour)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to create tours." });
            }

            // Sprint M3 Quota Guard (MaxActiveToursPerYear)
            var capSvc = HttpContext?.RequestServices?.GetService<MyDmc.Api.Services.Platform.ITenantCapabilityService>();
            var tenantCtx = HttpContext?.RequestServices?.GetService<MyDmc.Common.Security.ITenantContext>();
            if (capSvc != null && tenantCtx != null)
            {
                var q = await capSvc.CheckQuotaAsync(tenantCtx.TenantId, "MaxActiveToursPerYear");
                if (!q.Allowed)
                {
                    return StatusCode(402, new
                    {
                        code = "QuotaExceeded",
                        resource = q.Resource,
                        current = q.Current,
                        limit = q.Limit,
                        upgradePlan = q.UpgradePlan,
                        error = $"Active tour quota exceeded ({q.Current}/{q.Limit}). Upgrade to {q.UpgradePlan}."
                    });
                }
            }
            // Validate ProjectId exists
            if (!await _context.Projects.AnyAsync(p => p.Id == tour.ProjectId))
            {
                return BadRequest("Invalid ProjectId. Project does not exist.");
            }

            // Default TourStatus to Draft if not specified
            if (tour.TourStatusId == 0)
            {
                tour.TourStatusId = 1; // Draft
            }

            // Ensure valid dates
            if (tour.ArrivalDate == default || tour.ArrivalDate.Year < 2000)
            {
                tour.ArrivalDate = DateTime.Today;
            }
            if (tour.EndDate == default || tour.EndDate < tour.ArrivalDate)
            {
                tour.EndDate = tour.ArrivalDate.AddDays(7);
            }

            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);

            // Compute BaseFee if not explicitly set
            if (fix72)
            {
                if (tour.BaseFee == 0 && tour.AdultRate > 0)
                {
                    tour.BaseFee = tour.AdultRate;
                }
            }
            else if (tour.BaseFee == 0 && (tour.AdultRate > 0 || tour.ChildRate > 0 || tour.InfantRate > 0))
            {
                tour.BaseFee = (tour.Adults * tour.AdultRate) + (tour.Children * tour.ChildRate) + (tour.Infants * tour.InfantRate);
            }

            // Ensure Pax is populated/consistent with Adults/Children/Infants
            if (fix75)
            {
                if (tour.Adults > 0 || tour.Children > 0 || tour.Infants > 0)
                {
                    tour.Pax = tour.Adults + tour.Children + tour.Infants;
                }
            }
            else if (tour.Pax == 0 && (tour.Adults > 0 || tour.Children > 0))
            {
                tour.Pax = tour.Adults + tour.Children;
            }

            if (!string.IsNullOrWhiteSpace(tour.Notes))
            {
                tour.Notes = AttributeOperationalNotes(null, tour.Notes, GetCurrentRemarkAuthorHandle());
            }

            _context.Tours.Add(tour);
            await _context.SaveChangesAsync();

            // If tour has BaseFee, also ensure a corresponding TourService (Invoiced Fee / Base Services) is created
            if (tour.BaseFee > 0)
            {
                var invoicedFeeCategory = fix72
                    ? await _context.ServiceCategories.FirstOrDefaultAsync(sc => sc.Id == TourBaseFeeSyncHelper.InvoicedFeeCategoryId)
                    : await _context.ServiceCategories.FirstOrDefaultAsync(sc => sc.Id == 8 || (sc.IsBase && sc.IsRevenue && !sc.IsOperational));
                int catId = invoicedFeeCategory?.Id ?? TourBaseFeeSyncHelper.InvoicedFeeCategoryId;
                decimal qty = tour.Adults + (0.5m * tour.Children);
                if (qty <= 0) qty = tour.Pax > 0 ? tour.Pax : 1;
                decimal total = fix72 ? Math.Round(qty * tour.BaseFee, 2) : qty * tour.BaseFee;

                var baseService = new TourService
                {
                    TourId = tour.Id,
                    ServiceCategoryId = catId,
                    Description = $"Base Tour Fee ({tour.Adults} Adults, {tour.Children} Children)",
                    Quantity = qty,
                    AdultCount = fix75 ? tour.Adults : null,
                    ChildCount = fix75 ? tour.Children : null,
                    InfantCount = fix75 ? tour.Infants : null,
                    UnitPrice = tour.BaseFee,
                    TotalAmount = total,
                    IsRevenue = true
                };
                _context.TourServices.Add(baseService);
                if (fix72 || tour.TotalFee == 0)
                {
                    tour.TotalFee = total;
                }
                await _context.SaveChangesAsync();
            }

            // Ensure tour storage folder is created automatically
            var parentProject = await _context.Projects.FirstOrDefaultAsync(p => p.Id == tour.ProjectId);
            string projCode = parentProject?.ProjectCode ?? "General-Projects";
            // Ensure tour storage folder is created automatically on local server and Google Drive immediately
            string tourCode = !string.IsNullOrWhiteSpace(tour.TourCode) ? tour.TourCode : $"Tour_{tour.Id}";
            if (_storageService != null)
            {
                await _storageService.EnsureTourFoldersAsync(projCode, tourCode);
            }

            if (_mediator != null)
            {
                await _mediator.Publish(new TourServiceModifiedEvent(tour.Id, null, "TourCreated", AffectsSupplierCost: false, CorrelationId: GetCorrelationId()));
            }

            return CreatedAtAction(nameof(GetTour), new { id = tour.Id }, tour);
        }

        // PUT: api/Tours/5
        [HttpPut("{id}")]
        public async Task<IActionResult> PutTour(int id, Tour tour)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify tours." });
            }
            if (id != tour.Id)
            {
                return BadRequest("Tour ID mismatch");
            }

            var existingTour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == id);
            if (existingTour == null)
            {
                return NotFound();
            }

            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);

            decimal prevBaseFee = existingTour.BaseFee;
            int prevAdults = existingTour.Adults;
            int prevChildren = existingTour.Children;
            int prevInfants = existingTour.Infants;
            int prevPax = existingTour.Pax;
            bool prevAccountingClosed = existingTour.AccountingClosed;

            if (!string.IsNullOrEmpty(tour.TourCode)) existingTour.TourCode = tour.TourCode;
            if (!string.IsNullOrEmpty(tour.Destination)) existingTour.Destination = tour.Destination;
            if (tour.ArrivalDate != default) existingTour.ArrivalDate = tour.ArrivalDate;
            if (tour.EndDate != default) existingTour.EndDate = tour.EndDate;
            if (fix75)
            {
                if (tour.Adults > 0 || tour.Children > 0 || tour.Infants > 0)
                {
                    existingTour.Adults = tour.Adults;
                    existingTour.Children = tour.Children;
                    existingTour.Infants = tour.Infants;
                    existingTour.Pax = existingTour.Adults + existingTour.Children + existingTour.Infants;
                }
                else if (tour.Pax > 0)
                {
                    existingTour.Pax = tour.Pax;
                }
            }
            else
            {
                if (tour.Pax > 0) existingTour.Pax = tour.Pax;
                if (tour.Adults > 0) existingTour.Adults = tour.Adults;
                if (tour.Children >= 0) existingTour.Children = tour.Children;
                if (tour.Infants >= 0) existingTour.Infants = tour.Infants;
                if (existingTour.Pax == 0 && (existingTour.Adults > 0 || existingTour.Children > 0))
                {
                    existingTour.Pax = existingTour.Adults + existingTour.Children;
                }
            }
            if (tour.AdultRate > 0) existingTour.AdultRate = tour.AdultRate;
            if (tour.GuideCommission >= 0) existingTour.GuideCommission = tour.GuideCommission > 0 ? tour.GuideCommission : 10.00m;
            if (tour.ChildRate > 0) existingTour.ChildRate = tour.ChildRate;
            if (tour.InfantRate > 0) existingTour.InfantRate = tour.InfantRate;
            if (!string.IsNullOrEmpty(tour.ArrivalFlight)) existingTour.ArrivalFlight = tour.ArrivalFlight;
            if (!string.IsNullOrEmpty(tour.DepartureFlight)) existingTour.DepartureFlight = tour.DepartureFlight;
            if (!string.IsNullOrEmpty(tour.ArrivalAirport)) existingTour.ArrivalAirport = tour.ArrivalAirport;
            if (!string.IsNullOrEmpty(tour.DepartureAirport)) existingTour.DepartureAirport = tour.DepartureAirport;
            if (tour.TourStatusId > 0 && tour.TourStatusId != existingTour.TourStatusId)
            {
                var targetStatus = await _context.TourStatuses.FindAsync(tour.TourStatusId);
                string statusName = targetStatus?.Name ?? $"Status #{tour.TourStatusId}";
                bool isCancelStatus = tour.TourStatusId == 6 || statusName.Contains("Cancel", StringComparison.OrdinalIgnoreCase);

                if (existingTour.TourStatusId == 6 && tour.TourStatusId == 4)
                {
                    return BadRequest(new
                    {
                        message = "Invalid status transition: cannot move a Cancelled tour directly to In Progress."
                    });
                }

                // In case main services are missing (Guide, Hotel booking, transportation, flight #),
                // it won't be possible to move this tour to Confirmed (3), In progress (4), or Completed (5).
                // Cancel state (6) has NO prerequisites and is always allowed.
                if (!isCancelStatus && tour.TourStatusId >= 3 && tour.TourStatusId <= 5)
                {
                    var tourServices = await _context.TourServices
                        .Include(ts => ts.ServiceCategory)
                        .Where(ts => ts.TourId == id)
                        .ToListAsync();

                    var tourForValidation = new Tour
                    {
                        Id = existingTour.Id,
                        ArrivalFlight = !string.IsNullOrEmpty(tour.ArrivalFlight) ? tour.ArrivalFlight : existingTour.ArrivalFlight,
                        DepartureFlight = !string.IsNullOrEmpty(tour.DepartureFlight) ? tour.DepartureFlight : existingTour.DepartureFlight
                    };

                    var missingServices = MainServicesHelper.GetMissingMainServices(tourForValidation, tourServices);
                    if (missingServices.Count > 0)
                    {
                        return BadRequest(new
                        {
                            message = $"Cannot move tour to '{statusName}'. Missing main services: {string.Join(", ", missingServices)}. Please assign Guide, Hotel booking, Transportation, and Flight # first.",
                            missingServices
                        });
                    }

                    // Sprint M12 (#80): Optional Strict Financial Close Gate (default OFF = zero regression)
                    bool isCompletedTarget = tour.TourStatusId == 5 || statusName.Contains("Completed", StringComparison.OrdinalIgnoreCase);
                    if (isCompletedTarget)
                    {
                        bool strictGate = IsFlagEnabled(FeatureFlagKeys.CashFlow_StrictFinancialCloseGate);
                        if (!strictGate && _capabilities != null)
                        {
                            var tid = _tenantContext?.TenantId > 0 ? _tenantContext.TenantId : 1;
                            try { strictGate = await _capabilities.IsEnabledAsync(tid, TourFinancialClosureController.CapabilityKey); }
                            catch { }
                        }
                        if (strictGate)
                        {
                            var openItems = tourServices
                                .Where(s => !string.Equals(s.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase) &&
                                            !string.Equals(s.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase))
                                .Select(s => new
                                {
                                    s.Id,
                                    s.Description,
                                    category = s.ServiceCategory?.Name ?? "General",
                                    isRevenue = s.IsRevenue == true,
                                    s.TotalAmount,
                                    s.FinancialCloseStatus
                                })
                                .ToList();
                            if (openItems.Count > 0)
                            {
                                return BadRequest(new
                                {
                                    code = "UNSETTLED_FINANCIAL_ITEMS",
                                    message = $"Cannot move tour to '{statusName}': {openItems.Count} financial item(s) remain Open (€{openItems.Sum(x => x.TotalAmount):F2}). Expand the Financial Closure Audit Footer to mark them Done or Waived.",
                                    error = $"Cannot move tour to '{statusName}': {openItems.Count} financial item(s) remain Open.",
                                    openCount = openItems.Count,
                                    openAmountEur = Math.Round(openItems.Sum(x => x.TotalAmount), 2),
                                    openItems
                                });
                            }
                        }
                    }
                }
                existingTour.TourStatusId = tour.TourStatusId;
            }
            if (tour.ProjectId > 0) existingTour.ProjectId = tour.ProjectId;
            if (tour.TotalFee > 0) existingTour.TotalFee = tour.TotalFee;
            if (tour.Notes != null)
            {
                existingTour.Notes = AttributeOperationalNotes(existingTour.Notes, tour.Notes, GetCurrentRemarkAuthorHandle());
            }
            existingTour.AccountingClosed = tour.AccountingClosed;

            if (tour.BaseFee >= 0)
            {
                existingTour.BaseFee = tour.BaseFee;
            }

            // Synchronize with TourServices Base Fee item
            if (fix72)
            {
                int baseCatId = TourBaseFeeSyncHelper.InvoicedFeeCategoryId;
                var allTourServicesForSync = await _context.TourServices
                    .Include(ts => ts.ServiceCategory)
                    .Where(ts => ts.TourId == id)
                    .ToListAsync();

                var existingBaseService = TourBaseFeeSyncHelper.FindCanonicalBaseFeeRow(allTourServicesForSync);

                bool baseFeeOrPaxChanged = existingTour.BaseFee != prevBaseFee
                    || existingTour.Adults != prevAdults
                    || existingTour.Children != prevChildren
                    || existingTour.Infants != prevInfants
                    || existingTour.Pax != prevPax;

                if (existingTour.BaseFee > 0)
                {
                    decimal qty = existingTour.Adults + (0.5m * existingTour.Children);
                    if (qty <= 0) qty = existingTour.Pax > 0 ? existingTour.Pax : 1;
                    decimal computedTotal = Math.Round(qty * existingTour.BaseFee, 2);
                    decimal total = (baseFeeOrPaxChanged || existingTour.TotalFee <= 0)
                        ? computedTotal
                        : existingTour.TotalFee;
                    existingTour.TotalFee = total;

                    if (existingBaseService != null)
                    {
                        existingBaseService.Quantity = qty;
                        if (fix75)
                        {
                            existingBaseService.AdultCount = existingTour.Adults;
                            existingBaseService.ChildCount = existingTour.Children;
                            existingBaseService.InfantCount = existingTour.Infants;
                        }
                        existingBaseService.UnitPrice = existingTour.BaseFee;
                        existingBaseService.TotalAmount = total;
                        existingBaseService.Description = $"Base Tour Fee ({existingTour.Adults} Adults, {existingTour.Children} Children)";
                        existingBaseService.IsRevenue = true;
                        _context.Entry(existingBaseService).State = EntityState.Modified;
                    }
                    else
                    {
                        var newBaseService = new TourService
                        {
                            TourId = existingTour.Id,
                            ServiceCategoryId = baseCatId,
                            Description = $"Base Tour Fee ({existingTour.Adults} Adults, {existingTour.Children} Children)",
                            Quantity = qty,
                            AdultCount = fix75 ? existingTour.Adults : null,
                            ChildCount = fix75 ? existingTour.Children : null,
                            InfantCount = fix75 ? existingTour.Infants : null,
                            UnitPrice = existingTour.BaseFee,
                            TotalAmount = total,
                            IsRevenue = true
                        };
                        _context.TourServices.Add(newBaseService);
                    }
                }
                else if (tour.BaseFee == 0 && existingBaseService != null)
                {
                    _context.TourServices.Remove(existingBaseService);
                    existingTour.TotalFee = 0;
                }
            }
            else
            {
                var invoicedFeeCategory = await _context.ServiceCategories.FirstOrDefaultAsync(sc => sc.Id == 8 || (sc.IsBase && sc.IsRevenue && !sc.IsOperational));
                int baseCatId = invoicedFeeCategory?.Id ?? 8;

                var existingBaseService = await _context.TourServices
                    .FirstOrDefaultAsync(ts => ts.TourId == id && (ts.ServiceCategoryId == baseCatId || (ts.ServiceCategory != null && ts.ServiceCategory.IsBase && ts.ServiceCategory.IsRevenue && !ts.ServiceCategory.IsOperational) || ts.Description.StartsWith("Base Tour Fee")));

                if (existingTour.BaseFee > 0)
                {
                    decimal qty = existingTour.Adults + (0.5m * existingTour.Children);
                    if (qty <= 0) qty = existingTour.Pax > 0 ? existingTour.Pax : 1;
                    decimal total = existingTour.TotalFee > 0 ? existingTour.TotalFee : (qty * existingTour.BaseFee);
                    existingTour.TotalFee = total;

                    if (existingBaseService != null)
                    {
                        existingBaseService.Quantity = qty;
                        if (fix75)
                        {
                            existingBaseService.AdultCount = existingTour.Adults;
                            existingBaseService.ChildCount = existingTour.Children;
                            existingBaseService.InfantCount = existingTour.Infants;
                        }
                        existingBaseService.UnitPrice = existingTour.BaseFee;
                        existingBaseService.TotalAmount = total;
                        existingBaseService.Description = $"Base Tour Fee ({existingTour.Adults} Adults, {existingTour.Children} Children)";
                        existingBaseService.IsRevenue = true;
                        _context.Entry(existingBaseService).State = EntityState.Modified;
                    }
                    else
                    {
                        var newBaseService = new TourService
                        {
                            TourId = existingTour.Id,
                            ServiceCategoryId = baseCatId,
                            Description = $"Base Tour Fee ({existingTour.Adults} Adults, {existingTour.Children} Children)",
                            Quantity = qty,
                            AdultCount = fix75 ? existingTour.Adults : null,
                            ChildCount = fix75 ? existingTour.Children : null,
                            InfantCount = fix75 ? existingTour.Infants : null,
                            UnitPrice = existingTour.BaseFee,
                            TotalAmount = total,
                            IsRevenue = true
                        };
                        _context.TourServices.Add(newBaseService);
                    }
                }
                else if (tour.BaseFee == 0 && existingBaseService != null)
                {
                    _context.TourServices.Remove(existingBaseService);
                    existingTour.TotalFee = 0;
                }
            }

            // Ensure updated tour storage folder exists
            var updatedProject = await _context.Projects.FirstOrDefaultAsync(p => p.Id == existingTour.ProjectId);
            string updatedProjCode = updatedProject?.ProjectCode ?? "General-Projects";
            _storageService?.EnsureTourFolders(updatedProjCode, existingTour.TourCode);
            try
            {
                await _context.SaveChangesAsync();

                if (_mediator != null)
                {
                    if (existingTour.AccountingClosed != prevAccountingClosed)
                    {
                        var actor = Request?.Headers["X-User-Name"].FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(actor)) { try { actor = Uri.UnescapeDataString(actor); } catch { } }
                        await _mediator.Publish(new TourAccountingClosedEvent(existingTour.Id, existingTour.AccountingClosed, actor, GetCorrelationId()));
                    }
                    else if (existingTour.BaseFee != prevBaseFee || existingTour.Pax != prevPax || existingTour.Adults != prevAdults || existingTour.Children != prevChildren)
                    {
                        await _mediator.Publish(new TourServiceModifiedEvent(existingTour.Id, null, "TourUpdated", AffectsSupplierCost: false, CorrelationId: GetCorrelationId()));
                    }
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!TourExists(id))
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

        private static readonly System.Text.RegularExpressions.Regex AlreadyAttributedRemarkLineRegex =
            new(@"^[A-Za-z0-9._+-]{2,64}:\s+", System.Text.RegularExpressions.RegexOptions.Compiled);

        private string GetCurrentRemarkAuthorHandle()
        {
            var raw = Request?.Headers["X-User-Email"].FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(raw))
            {
                var nameRaw = Request?.Headers["X-User-Name"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(nameRaw))
                {
                    try { raw = Uri.UnescapeDataString(nameRaw).Trim(); }
                    catch { raw = nameRaw.Trim(); }
                }
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var atIndex = raw.IndexOf('@');
            return atIndex > 0 ? raw.Substring(0, atIndex).Trim() : raw.Trim();
        }

        private static string AttributeOperationalNotes(string? previousNotes, string? incomingNotes, string? authorHandle)
        {
            if (string.IsNullOrWhiteSpace(incomingNotes))
            {
                return string.Empty;
            }

            var normalizedIncoming = incomingNotes.Replace("\r\n", "\n").Replace("\r", "\n");
            if (string.IsNullOrWhiteSpace(authorHandle))
            {
                return normalizedIncoming;
            }

            var existingLines = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(previousNotes))
            {
                var normalizedPrev = previousNotes.Replace("\r\n", "\n").Replace("\r", "\n");
                foreach (var prevLine in normalizedPrev.Split('\n'))
                {
                    var trimmedPrev = prevLine.Trim();
                    if (!string.IsNullOrEmpty(trimmedPrev))
                    {
                        existingLines.Add(trimmedPrev);
                    }
                }
            }

            var lines = normalizedIncoming.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var trimStart = line.TrimStart();
                if (AlreadyAttributedRemarkLineRegex.IsMatch(trimStart))
                {
                    continue;
                }

                if (existingLines.Contains(line.Trim()))
                {
                    continue;
                }

                lines[i] = $"{authorHandle}: {trimStart}";
            }

            return string.Join("\n", lines);
        }

        public class TourNotesDto
        {
            public string? Notes { get; set; }
        }

        // PUT / POST: api/Tours/5/notes
        [HttpPut("{id}/notes")]
        [HttpPost("{id}/notes")]
        public async Task<IActionResult> UpdateTourNotes(int id, [FromBody] TourNotesDto dto)
        {
            var existingTour = await _context.Tours.FirstOrDefaultAsync(t => t.Id == id);
            if (existingTour == null)
            {
                return NotFound();
            }

            var authorHandle = GetCurrentRemarkAuthorHandle();
            existingTour.Notes = AttributeOperationalNotes(existingTour.Notes, dto?.Notes, authorHandle);
            await _context.SaveChangesAsync();

            return Ok(new { success = true, tourId = id, notes = existingTour.Notes, author = authorHandle });
        }

        // DELETE: api/Tours/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteTour(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to delete tours." });
            }
            var userRole = Request?.Headers["X-User-Role"].FirstOrDefault() ?? "";
            if (!string.IsNullOrEmpty(userRole) && !string.Equals(userRole, "Administrator", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Only Administrators are authorized to delete tours." });
            }

            var tour = await _context.Tours
                .Include(t => t.TourServices)
                .Include(t => t.Bookings)
                .Include(t => t.Passengers)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (tour == null)
            {
                return NotFound();
            }

            var excursionSales = await _context.TourExcursionSales.Where(s => s.TourId == id).ToListAsync();
            if (excursionSales.Any()) _context.TourExcursionSales.RemoveRange(excursionSales);

            if (tour.TourServices != null && tour.TourServices.Any()) _context.TourServices.RemoveRange(tour.TourServices);
            if (tour.Bookings != null && tour.Bookings.Any()) _context.Bookings.RemoveRange(tour.Bookings);
            if (tour.Passengers != null && tour.Passengers.Any()) _context.Passengers.RemoveRange(tour.Passengers);

            var invoices = await _context.Invoices.Where(i => i.TourId == id).ToListAsync();
            if (invoices.Any()) _context.Invoices.RemoveRange(invoices);

            var attachments = await _context.TourAttachments.Where(a => a.TourId == id).ToListAsync();
            if (attachments.Any()) _context.TourAttachments.RemoveRange(attachments);

            var ledgers = await _context.TourFinancialLedgers.Where(l => l.TourId == id).ToListAsync();
            if (ledgers.Any()) _context.TourFinancialLedgers.RemoveRange(ledgers);

            var milestones = await _context.CashflowMilestones.Where(m => m.TourId == id).ToListAsync();
            if (milestones.Any()) _context.CashflowMilestones.RemoveRange(milestones);

            _context.Tours.Remove(tour);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // POST: api/Tours/bulk-complete-2025-drafts
        [HttpPost("bulk-complete-2025-drafts")]
        public async Task<IActionResult> BulkComplete2025Drafts()
        {
            var drafts = await _context.Tours
                .Where(t => t.TourStatusId == 1 && (t.ArrivalDate.Year == 2025 || t.EndDate.Year == 2025))
                .ToListAsync();
            foreach (var tour in drafts)
            {
                tour.TourStatusId = 5;
            }
            await _context.SaveChangesAsync();
            return Ok(new { updatedCount = drafts.Count });
        }

        // POST: api/Tours/clean-db-keep-5063-5051
        [HttpPost("clean-db-keep-5063-5051")]
        public async Task<IActionResult> CleanDbKeep5063And5051()
        {
            var services = await _context.TourServices.Where(x => x.TourId != 5051).ToListAsync();
            var bookings = await _context.Bookings.Where(x => x.TourId != 5051).ToListAsync();
            var passengers = await _context.Passengers.Where(x => x.TourId != 5051).ToListAsync();
            var invoices = await _context.Invoices.Where(x => x.TourId != 5051).ToListAsync();
            var tours = await _context.Tours.Where(x => x.Id != 5051).ToListAsync();
            var projects = await _context.Projects.Where(x => x.Id != 5063).ToListAsync();

            _context.TourServices.RemoveRange(services);
            _context.Bookings.RemoveRange(bookings);
            _context.Passengers.RemoveRange(passengers);
            _context.Invoices.RemoveRange(invoices);
            _context.Tours.RemoveRange(tours);
            _context.Projects.RemoveRange(projects);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Database cleaned successfully. Kept Project 5063 and Tour 5051.",
                deletedServices = services.Count,
                deletedBookings = bookings.Count,
                deletedPassengers = passengers.Count,
                deletedInvoices = invoices.Count,
                deletedTours = tours.Count,
                deletedProjects = projects.Count
            });
        }

        // GET: api/Tours/5/download-sales-template
        [HttpGet("{id}/download-sales-template")]
        public async Task<IActionResult> DownloadSalesTemplate(int id)
        {
            var tour = await _context.Tours
                .Include(t => t.Project)
                .Include(t => t.Passengers)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (tour == null) return NotFound("Tour not found");

            // Load ALL excursions without restricting/truncating
            var tourExcursions = await _context.Excursions
                .OrderBy(e => e.Id)
                .ToListAsync();

            using var workbook = new XLWorkbook();

            // Sheet 1: ExcursionSales (round-trip aligned with TourImportController)
            var wsExc = workbook.Worksheets.Add("ExcursionSales");
            wsExc.Cell(1, 1).Value = "Dates";
            wsExc.Cell(2, 1).Value = "Prices";
            wsExc.Cell(3, 1).Value = "Code";
            wsExc.Cell(4, 1).Value = "Excursion Name";
            wsExc.Cell(5, 1).Value = "Passenger Name";

            for (int r = 1; r <= 5; r++) wsExc.Row(r).Style.Font.Bold = true;

            for (int i = 0; i < tourExcursions.Count; i++)
            {
                var exc = tourExcursions[i];
                int col = i + 2;
                wsExc.Cell(1, col).Value = ""; // Keep dates blank

                if (exc.SalePrice > 0 || exc.Price > 0)
                {
                    wsExc.Cell(2, col).Value = exc.SalePrice > 0 ? exc.SalePrice : exc.Price;
                }
                else
                {
                    wsExc.Cell(2, col).Value = "";
                }

                string codeVal = !string.IsNullOrEmpty(exc.TourCode) ? exc.TourCode.Trim() : exc.Name.Trim();
                wsExc.Cell(3, col).Value = codeVal;
                wsExc.Cell(4, col).Value = exc.Name.Trim();
            }

            int totalCol = tourExcursions.Count + 2;
            int childCol = tourExcursions.Count + 3;
            wsExc.Cell(4, totalCol).Value = "Total";
            wsExc.Cell(4, childCol).Value = "Child";

            int dataStartRow = 6;
            int rowIdx = dataStartRow;
            var sortedPassengers = tour.Passengers != null
                ? tour.Passengers.OrderBy(p => p.Id).ToList()
                : new List<Passenger>();

            string firstExcColLetter = tourExcursions.Count > 0 ? wsExc.Column(2).ColumnLetter() : "B";
            string lastExcColLetter = tourExcursions.Count > 0 ? wsExc.Column(tourExcursions.Count + 1).ColumnLetter() : "B";
            string childColLetter = wsExc.Column(childCol).ColumnLetter();

            foreach (var p in sortedPassengers)
            {
                // Keep passenger names clean (no " (CHD)" suffix) so re-import matches 100% by PassengerId
                string pName = $"{p.FirstName} {p.LastName}".Trim();
                bool isChild = PassengerAgeHelper.IsChild(p.DateOfBirth, p.PaxType, tour.ArrivalDate);

                var nameCell = wsExc.Cell(rowIdx, 1);
                nameCell.Value = pName;

                if (isChild)
                {
                    var rowRange = wsExc.Range(rowIdx, 1, rowIdx, childCol);
                    rowRange.Style.Font.FontColor = XLColor.Red;
                    rowRange.Style.Font.Bold = true;
                    rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFBEB");
                }

                for (int i = 0; i < tourExcursions.Count; i++)
                {
                    var cell = wsExc.Cell(rowIdx, i + 2);
                    cell.Value = false;
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }

                // Horizontal Row Total formula (automatically applies 50% child discount when Child=TRUE)
                if (tourExcursions.Count > 0)
                {
                    wsExc.Cell(rowIdx, totalCol).FormulaA1 =
                        $"SUMPRODUCT(--({firstExcColLetter}{rowIdx}:{lastExcColLetter}{rowIdx}=TRUE),${firstExcColLetter}$2:${lastExcColLetter}$2)*IF({childColLetter}{rowIdx}=TRUE,0.5,1)";
                }
                wsExc.Cell(rowIdx, childCol).Value = isChild;

                rowIdx++;
            }

            if (sortedPassengers.Count > 0 && tourExcursions.Count > 0)
            {
                int lastPaxRow = rowIdx - 1;
                int countRowIdx = lastPaxRow + 2; // Blank row at lastPaxRow + 1
                int totalRowIdx = lastPaxRow + 3;

                wsExc.Cell(countRowIdx, 1).Value = "Count";
                wsExc.Cell(countRowIdx, 1).Style.Font.Bold = true;

                wsExc.Cell(totalRowIdx, 1).Value = "Total Amount";
                wsExc.Cell(totalRowIdx, 1).Style.Font.Bold = true;

                for (int i = 0; i < tourExcursions.Count; i++)
                {
                    int col = i + 2;
                    string colLetter = wsExc.Column(col).ColumnLetter();

                    var countCell = wsExc.Cell(countRowIdx, col);
                    countCell.FormulaA1 = $"COUNTIF({colLetter}{dataStartRow}:{colLetter}{lastPaxRow}, TRUE)";
                    countCell.Style.Font.Bold = true;
                    countCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    // Vertical column total incorporating 50% child discount
                    var totalCell = wsExc.Cell(totalRowIdx, col);
                    totalCell.FormulaA1 = $"(COUNTIFS({colLetter}{dataStartRow}:{colLetter}{lastPaxRow}, TRUE, ${childColLetter}${dataStartRow}:${childColLetter}${lastPaxRow}, FALSE) + 0.5*COUNTIFS({colLetter}{dataStartRow}:{colLetter}{lastPaxRow}, TRUE, ${childColLetter}${dataStartRow}:${childColLetter}${lastPaxRow}, TRUE))*{colLetter}2";
                    totalCell.Style.Font.Bold = true;
                    totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }

                // Grand Total Horizontal & Vertical cross-check cells
                string totalColLetter = wsExc.Column(totalCol).ColumnLetter();
                wsExc.Cell(countRowIdx, totalCol).FormulaA1 = $"SUM({totalColLetter}{dataStartRow}:{totalColLetter}{lastPaxRow})";
                wsExc.Cell(countRowIdx, totalCol).Style.Font.Bold = true;
                wsExc.Cell(totalRowIdx, totalCol).FormulaA1 = $"SUM({firstExcColLetter}{totalRowIdx}:{lastExcColLetter}{totalRowIdx})";
                wsExc.Cell(totalRowIdx, totalCol).Style.Font.Bold = true;
            }

            wsExc.Columns().AdjustToContents();

            // Sheet 2: BaseServices
            var wsBase = workbook.Worksheets.Add("BaseServices");
            string[] baseHeaders = new string[] { "Base Service", "Revenue", "Expense", "Other", "per/Pax", "UnitPrice", "Adult", "Children", "Infant", "Total" };
            for (int c = 0; c < baseHeaders.Length; c++)
            {
                wsBase.Cell(1, c + 1).Value = baseHeaders[c];
            }
            wsBase.Row(1).Style.Font.Bold = true;

            string[] defaultServices = new string[] { "Agency Fee", "CityTax" };
            for (int r = 0; r < defaultServices.Length; r++)
            {
                int rNum = r + 2;
                wsBase.Cell(rNum, 1).Value = defaultServices[r];
                for (int col = 2; col <= 5; col++)
                {
                    var cell = wsBase.Cell(rNum, col);
                    cell.Value = "☐"; // Unchecked checkbox symbol
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
            }

            var dvBase = wsBase.Range(2, 2, defaultServices.Length + 1, 5).CreateDataValidation();
            dvBase.List("\"☐,☑\"");

            wsBase.Columns().AdjustToContents();

            string projectCode = tour.Project?.ProjectCode ?? tour.Project?.Description ?? "PRJ";
            if (projectCode.Contains(" ")) projectCode = projectCode.Trim();
            string tourCode = tour.TourCode ?? "TOUR";
            string fileName = $"{projectCode}_{tourCode}_importSales.xlsx";

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Seek(0, SeekOrigin.Begin);

            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        public class AccountingClosedDto
        {
            public bool AccountingClosed { get; set; }
        }

        // PATCH: api/tours/5/accounting-closed
        [HttpPatch("{id}/accounting-closed")]
        public async Task<IActionResult> UpdateAccountingClosed(int id, [FromBody] AccountingClosedDto request)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify tour accounting status." });
            }

            var tour = await _context.Tours.FindAsync(id);
            if (tour == null)
            {
                return NotFound();
            }

            tour.AccountingClosed = request.AccountingClosed;
            await _context.SaveChangesAsync();

            if (_mediator != null)
            {
                var actor = Request?.Headers["X-User-Name"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(actor)) { try { actor = Uri.UnescapeDataString(actor); } catch { } }
                await _mediator.Publish(new TourAccountingClosedEvent(tour.Id, tour.AccountingClosed, actor, GetCorrelationId()));
            }
            else if (_ledgerService != null)
            {
                await _ledgerService.RecalculateLedgerAsync(tour.Id, tour.AccountingClosed ? "TourAccountingClosed" : "TourAccountingReopened", GetCorrelationId());
            }

            return Ok(new
            {
                tourId = tour.Id,
                accountingClosed = tour.AccountingClosed,
                message = tour.AccountingClosed ? "Accounting audit marked as closed / completed." : "Accounting audit reopened."
            });
        }

        // =========================================================================
        // MODERNIZATION DDD FINANCIAL LEDGER & CASHFLOW MILESTONES (Issues #114, #115)
        // =========================================================================

        // GET: api/tours/5/ledger (and alias api/tours/5/financial-ledger)
        [HttpGet("{id}/ledger")]
        [HttpGet("{id}/financial-ledger")]
        public async Task<IActionResult> GetTourLedger(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to access full tour financial ledgers." });
            }

            var service = _ledgerService ?? new TourFinancialLedgerService(_context, _mediator, null, _featureFlags);
            var ledger = await service.GetLedgerAsync(id, autoRecalculateIfMissing: true);
            if (ledger == null)
            {
                return NotFound(new { error = $"Tour #{id} not found." });
            }

            return Ok(ledger);
        }

        // POST: api/tours/5/ledger/recalculate
        [HttpPost("{id}/ledger/recalculate")]
        [HttpPost("{id}/financial-ledger/recalculate")]
        public async Task<IActionResult> RecalculateTourLedger(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to recalculate tour financial ledgers." });
            }

            var service = _ledgerService ?? new TourFinancialLedgerService(_context, _mediator, null, _featureFlags);
            var ledger = await service.RecalculateLedgerAsync(id, "ManualRecalculation", GetCorrelationId());
            if (ledger == null)
            {
                return NotFound(new { error = $"Tour #{id} not found." });
            }

            return Ok(ledger);
        }

        // GET: api/tours/5/cashflow-milestones
        [HttpGet("{id}/cashflow-milestones")]
        public async Task<ActionResult<IEnumerable<CashflowMilestone>>> GetCashflowMilestones(int id)
        {
            var tourExists = await _context.Tours.AnyAsync(t => t.Id == id);
            if (!tourExists)
            {
                return NotFound(new { error = $"Tour #{id} not found." });
            }

            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.TourId == id)
                .OrderBy(m => m.DueDate)
                .ThenBy(m => m.Id)
                .ToListAsync();

            return Ok(milestones);
        }

        // POST: api/tours/5/cashflow-milestones
        [HttpPost("{id}/cashflow-milestones")]
        public async Task<ActionResult<CashflowMilestone>> CreateCashflowMilestone(int id, [FromBody] CashflowMilestone milestone)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to manage cashflow milestones." });
            }

            var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (tour == null)
            {
                return NotFound(new { error = $"Tour #{id} not found." });
            }
            if (tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot add cashflow milestones while locked." });
            }
            if (milestone == null || string.IsNullOrWhiteSpace(milestone.Title))
            {
                return BadRequest(new { error = "Milestone title is required." });
            }

            milestone.Id = 0;
            milestone.TourId = id;
            milestone.CreatedAtUtc = DateTime.UtcNow;
            if (milestone.IsSettled && !milestone.SettledAtUtc.HasValue)
            {
                milestone.SettledAtUtc = DateTime.UtcNow;
            }

            _context.CashflowMilestones.Add(milestone);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetCashflowMilestones), new { id }, milestone);
        }

        // PUT: api/tours/5/cashflow-milestones/12
        [HttpPut("{id}/cashflow-milestones/{milestoneId}")]
        public async Task<IActionResult> UpdateCashflowMilestone(int id, int milestoneId, [FromBody] CashflowMilestone updated)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify cashflow milestones." });
            }

            var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (tour == null) return NotFound(new { error = $"Tour #{id} not found." });
            if (tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot modify cashflow milestones while locked." });
            }

            var existing = await _context.CashflowMilestones
                .FirstOrDefaultAsync(m => m.Id == milestoneId && m.TourId == id);
            if (existing == null)
            {
                return NotFound(new { error = $"Cashflow milestone #{milestoneId} not found for Tour #{id}." });
            }

            existing.Direction = updated.Direction;
            existing.Title = updated.Title;
            existing.Counterparty = updated.Counterparty;
            existing.Amount = updated.Amount;
            existing.Currency = string.IsNullOrWhiteSpace(updated.Currency) ? "EUR" : updated.Currency;
            existing.DueDate = updated.DueDate;
            existing.Notes = updated.Notes;

            if (updated.IsSettled && !existing.IsSettled)
            {
                existing.IsSettled = true;
                existing.SettledAtUtc = updated.SettledAtUtc ?? DateTime.UtcNow;
            }
            else if (!updated.IsSettled)
            {
                existing.IsSettled = false;
                existing.SettledAtUtc = null;
            }

            await _context.SaveChangesAsync();
            return Ok(existing);
        }

        // DELETE: api/tours/5/cashflow-milestones/12
        [HttpDelete("{id}/cashflow-milestones/{milestoneId}")]
        public async Task<IActionResult> DeleteCashflowMilestone(int id, int milestoneId)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to delete cashflow milestones." });
            }

            var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (tour == null) return NotFound(new { error = $"Tour #{id} not found." });
            if (tour.AccountingClosed)
            {
                return Conflict(new { error = "Tour accounting is closed. Cannot delete cashflow milestones while locked." });
            }

            var existing = await _context.CashflowMilestones
                .FirstOrDefaultAsync(m => m.Id == milestoneId && m.TourId == id);
            if (existing == null)
            {
                return NotFound(new { error = $"Cashflow milestone #{milestoneId} not found for Tour #{id}." });
            }

            _context.CashflowMilestones.Remove(existing);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        private bool TourExists(int id)
        {
            return _context.Tours.Any(e => e.Id == id);
        }
    }
}
