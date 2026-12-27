using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;
using MyDmc.Api.Services.RoutePlanning;

namespace MyDmc.Api.Controllers
{
    public class InstantiateTourFromItineraryRequest
    {
        public string? TourCode { get; set; }
        public DateTime? ArrivalDate { get; set; }
        public int? Pax { get; set; }
        public decimal? BaseFee { get; set; }
    }
    public class ItineraryDayScheduleItem
    {
        public int DayNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string OvernightCity { get; set; } = string.Empty;
        public string MealsIncluded { get; set; } = "Breakfast";
        public string TransitLeg { get; set; } = string.Empty;
        public double DrivingHours { get; set; }
        public bool MandatoryRestStopInserted { get; set; } = false;
        public string? RestStopLocation { get; set; }
        public string Description { get; set; } = string.Empty;
        // Sprint M11 (#69/#70 — Track A): Unified Hotel Picker supplier ID pass-through
        public int? HotelId { get; set; }
        public string? HotelName { get; set; }
        public long? RateHawkHid { get; set; }
        public string? DataForSeoHotelId { get; set; }
        public string? HotelSource { get; set; }
        public decimal? HotelNightlyRateEur { get; set; }
    }

    [Route("api/[controller]")]
    [ApiController]
    public class ProjectItinerariesController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IStorageService? _storageService;
        private readonly IMediator? _mediator;
        private readonly ProjectItineraryRouteService? _itineraryRouteService;

        public ProjectItinerariesController(
            MyDmcDbContext context,
            IStorageService? storageService = null,
            IMediator? mediator = null,
            ProjectItineraryRouteService? itineraryRouteService = null)
        {
            _context = context;
            _storageService = storageService;
            _mediator = mediator;
            _itineraryRouteService = itineraryRouteService;
        }

        // GET: api/projectitineraries?projectId=5063
        [HttpGet]
        public async Task<ActionResult<IEnumerable<object>>> GetProjectItineraries([FromQuery] int? projectId)
        {
            var query = _context.ProjectItineraries.AsQueryable();

            if (projectId.HasValue)
            {
                query = query.Where(i => i.ProjectId == projectId.Value);

                // Auto-seed sample itineraries for Project 5063 (Orta Avrupa -BVP) if empty
                if (projectId.Value == 5063 && !await _context.ProjectItineraries.AnyAsync(i => i.ProjectId == 5063))
                {
                    await SeedInitialBvpItinerariesAsync(5063);
                    query = _context.ProjectItineraries.Where(i => i.ProjectId == projectId.Value);
                }
            }

            var list = await query
                .OrderByDescending(i => i.IsPrimary)
                .ThenByDescending(i => i.UpdatedAt)
                .ToListAsync();

            var ids = list.Select(i => i.Id).ToList();
            var linkedCounts = ids.Count == 0
                ? new Dictionary<int, int>()
                : await _context.Tours.AsNoTracking()
                    .Where(t => t.OriginItineraryId != null && ids.Contains(t.OriginItineraryId.Value))
                    .GroupBy(t => t.OriginItineraryId!.Value)
                    .ToDictionaryAsync(g => g.Key, g => g.Count());

            var enriched = list.Select(i => new
            {
                i.Id,
                i.ProjectId,
                i.Title,
                i.ItineraryCode,
                i.Destination,
                i.DurationDays,
                i.DurationNights,
                i.Season,
                i.TargetPax,
                i.EstimatedCostPerPax,
                i.EstimatedSellPricePerPax,
                i.TargetMarginPct,
                i.Status,
                i.IsPrimary,
                i.Description,
                i.DaysJson,
                i.CreatedAt,
                i.UpdatedAt,
                LinkedToursCount = linkedCounts.GetValueOrDefault(i.Id, 0)
            }).ToList();

            return Ok(enriched);
        }

        // GET: api/projectitineraries/5
        [HttpGet("{id}")]
        public async Task<ActionResult<ProjectItinerary>> GetProjectItinerary(int id)
        {
            var item = await _context.ProjectItineraries.FindAsync(id);
            if (item == null)
            {
                return NotFound();
            }
            return Ok(item);
        }

        // POST: api/projectitineraries
        [HttpPost]
        public async Task<ActionResult<ProjectItinerary>> CreateProjectItinerary([FromBody] ProjectItinerary item)
        {
            if (item == null) return BadRequest("Itinerary payload is required.");

            var projectExists = await _context.Projects.AnyAsync(p => p.Id == item.ProjectId);
            if (!projectExists)
            {
                return BadRequest($"Project with ID {item.ProjectId} does not exist.");
            }

            if (string.IsNullOrWhiteSpace(item.ItineraryCode))
            {
                var count = await _context.ProjectItineraries.CountAsync(i => i.ProjectId == item.ProjectId);
                item.ItineraryCode = $"ITN-PRJ{item.ProjectId}-{(count + 1):D2}";
            }

            item.CreatedAt = DateTime.UtcNow;
            item.UpdatedAt = DateTime.UtcNow;

            if (item.IsPrimary)
            {
                var others = await _context.ProjectItineraries
                    .Where(i => i.ProjectId == item.ProjectId && i.IsPrimary)
                    .ToListAsync();
                foreach (var o in others)
                {
                    o.IsPrimary = false;
                }
            }
            else
            {
                // If it's the very first itinerary for the project, automatically make it primary
                var existingCount = await _context.ProjectItineraries.CountAsync(i => i.ProjectId == item.ProjectId);
                if (existingCount == 0)
                {
                    item.IsPrimary = true;
                }
            }

            _context.ProjectItineraries.Add(item);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetProjectItinerary), new { id = item.Id }, item);
        }

        // PUT: api/projectitineraries/5
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateProjectItinerary(int id, [FromBody] ProjectItinerary item)
        {
            if (id != item.Id)
            {
                return BadRequest("ID mismatch between route and payload.");
            }

            var existing = await _context.ProjectItineraries.FindAsync(id);
            if (existing == null)
            {
                return NotFound();
            }

            existing.Title = item.Title;
            existing.ItineraryCode = item.ItineraryCode;
            existing.Destination = item.Destination;
            existing.DurationDays = item.DurationDays;
            existing.DurationNights = item.DurationNights;
            existing.Season = item.Season;
            existing.TargetPax = item.TargetPax;
            existing.EstimatedCostPerPax = item.EstimatedCostPerPax;
            existing.EstimatedSellPricePerPax = item.EstimatedSellPricePerPax;
            existing.TargetMarginPct = item.TargetMarginPct;
            existing.Status = item.Status;
            existing.Description = item.Description;
            existing.DaysJson = item.DaysJson;
            existing.UpdatedAt = DateTime.UtcNow;

            if (item.IsPrimary && !existing.IsPrimary)
            {
                var others = await _context.ProjectItineraries
                    .Where(i => i.ProjectId == existing.ProjectId && i.Id != id && i.IsPrimary)
                    .ToListAsync();
                foreach (var o in others)
                {
                    o.IsPrimary = false;
                }
                existing.IsPrimary = true;
            }
            else if (!item.IsPrimary && existing.IsPrimary)
            {
                existing.IsPrimary = false;
            }

            await _context.SaveChangesAsync();
            return Ok(existing);
        }

        // DELETE: api/projectitineraries/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteProjectItinerary(int id)
        {
            var item = await _context.ProjectItineraries.FindAsync(id);
            if (item == null)
            {
                return NotFound();
            }

            _context.ProjectItineraries.Remove(item);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // POST: api/projectitineraries/5/duplicate
        [HttpPost("{id}/duplicate")]
        public async Task<ActionResult<ProjectItinerary>> DuplicateProjectItinerary(int id)
        {
            var existing = await _context.ProjectItineraries.FindAsync(id);
            if (existing == null)
            {
                return NotFound();
            }

            var count = await _context.ProjectItineraries.CountAsync(i => i.ProjectId == existing.ProjectId);
            var clone = new ProjectItinerary
            {
                ProjectId = existing.ProjectId,
                Title = $"{existing.Title} (Copy)",
                ItineraryCode = $"{existing.ItineraryCode}-V{(count + 1)}",
                Destination = existing.Destination,
                DurationDays = existing.DurationDays,
                DurationNights = existing.DurationNights,
                Season = existing.Season,
                TargetPax = existing.TargetPax,
                EstimatedCostPerPax = existing.EstimatedCostPerPax,
                EstimatedSellPricePerPax = existing.EstimatedSellPricePerPax,
                TargetMarginPct = existing.TargetMarginPct,
                Status = "Draft",
                IsPrimary = false,
                Description = existing.Description,
                DaysJson = existing.DaysJson,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.ProjectItineraries.Add(clone);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetProjectItinerary), new { id = clone.Id }, clone);
        }

        // POST: api/projectitineraries/5/set-primary
        [HttpPost("{id}/set-primary")]
        public async Task<IActionResult> SetPrimary(int id)
        {
            var item = await _context.ProjectItineraries.FindAsync(id);
            if (item == null)
            {
                return NotFound();
            }

            var others = await _context.ProjectItineraries
                .Where(i => i.ProjectId == item.ProjectId && i.Id != id && i.IsPrimary)
                .ToListAsync();

            foreach (var o in others)
            {
                o.IsPrimary = false;
            }

            item.IsPrimary = true;
            item.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return Ok(item);
        }

        // POST: api/projectitineraries/5/instantiate-tour
        [HttpPost("{id}/instantiate-tour")]
        public async Task<ActionResult<Tour>> InstantiateTour(
            int id,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] InstantiateTourFromItineraryRequest? request = null)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to instantiate operational tours." });
            }

            var itinerary = await _context.ProjectItineraries.FindAsync(id);
            if (itinerary == null)
            {
                return NotFound(new { error = $"ProjectItinerary #{id} not found." });
            }

            var arrivalDate = request?.ArrivalDate ?? DateTime.UtcNow.Date.AddDays(30);
            int nights = itinerary.DurationNights > 0 ? itinerary.DurationNights : Math.Max(1, itinerary.DurationDays - 1);
            int pax = request?.Pax ?? (itinerary.TargetPax > 0 ? itinerary.TargetPax : 30);
            decimal baseFee = request?.BaseFee ?? itinerary.EstimatedSellPricePerPax;
            decimal totalFee = Math.Round(pax * baseFee, 2);

            string tourCode = !string.IsNullOrWhiteSpace(request?.TourCode)
                ? request.TourCode.Trim()
                : $"{(string.IsNullOrWhiteSpace(itinerary.ItineraryCode) ? $"ITN{itinerary.Id}" : itinerary.ItineraryCode)}-{arrivalDate:yyyyMMdd}";

            var tour = new Tour
            {
                ProjectId = itinerary.ProjectId,
                OriginItineraryId = itinerary.Id,
                TourCode = tourCode,
                Destination = string.IsNullOrWhiteSpace(itinerary.Destination) ? itinerary.Title : itinerary.Destination,
                ArrivalDate = arrivalDate,
                EndDate = arrivalDate.AddDays(nights),
                Pax = pax,
                Adults = pax,
                Children = 0,
                Infants = 0,
                AdultRate = baseFee,
                BaseFee = baseFee,
                TotalFee = totalFee,
                TourStatusId = 1, // Draft
                Notes = $"Instantiated from ProjectItinerary #{itinerary.Id} ({itinerary.ItineraryCode}: {itinerary.Title})"
            };

            _context.Tours.Add(tour);
            await _context.SaveChangesAsync();

            if (baseFee > 0m)
            {
                _context.TourServices.Add(new TourService
                {
                    TourId = tour.Id,
                    ServiceCategoryId = TourBaseFeeSyncHelper.InvoicedFeeCategoryId,
                    Description = $"Base Tour Fee ({tour.Adults} Adults, 0 Children)",
                    Quantity = tour.Adults,
                    AdultCount = tour.Adults,
                    ChildCount = 0,
                    InfantCount = 0,
                    UnitPrice = baseFee,
                    TotalAmount = totalFee,
                    IncludeGuideRoom = false,
                    IncludeDriverRoom = false,
                    DblEbCount = 0,
                    DblEbRate = 0m,
                    IsRevenue = true,
                    SourceType = ExcursionSalesSyncService.SourceManualEntry
                });
                await _context.SaveChangesAsync();
            }

            // Sprint M11 (#69/#70 — Track A): Carry selected unified Hotels (RH/DFS/Contracted) into TourServices
            if (!string.IsNullOrWhiteSpace(itinerary.DaysJson))
            {
                try
                {
                    var days = JsonSerializer.Deserialize<List<ItineraryDayScheduleItem>>(
                        itinerary.DaysJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
                    var groupedHotels = days
                        .Where(d => d.HotelId.HasValue || !string.IsNullOrWhiteSpace(d.HotelName))
                        .GroupBy(d => new { d.HotelId, Name = (d.HotelName ?? string.Empty).Trim(), d.RateHawkHid, d.DataForSeoHotelId })
                        .ToList();

                    if (groupedHotels.Count > 0)
                    {
                        var hotelCatId = await _context.ServiceCategories.AsNoTracking()
                            .Where(c => c.Name.ToLower() == "hotel")
                            .Select(c => c.Id)
                            .FirstOrDefaultAsync();
                        if (hotelCatId == 0) hotelCatId = 1;

                        int roomCount = Math.Max(1, (int)Math.Ceiling(pax / 2.0));
                        foreach (var g in groupedHotels)
                        {
                            var stayNights = Math.Max(1, g.Count());
                            var firstDay = g.OrderBy(d => d.DayNumber).First();
                            var start = arrivalDate.AddDays(Math.Max(0, firstDay.DayNumber - 1));
                            var end = start.AddDays(stayNights);
                            var hEntity = g.Key.HotelId.HasValue
                                ? await _context.Hotels.AsNoTracking().FirstOrDefaultAsync(h => h.Id == g.Key.HotelId.Value)
                                : null;
                            var nightRate = firstDay.HotelNightlyRateEur ?? hEntity?.LastBenchmarkDblRateEur ?? hEntity?.DoubleRoomRate ?? 0m;
                            var rhHid = g.Key.RateHawkHid ?? hEntity?.RateHawkHid;
                            var dfsId = !string.IsNullOrWhiteSpace(g.Key.DataForSeoHotelId) ? g.Key.DataForSeoHotelId : hEntity?.DataForSeoHotelId;

                            _context.TourServices.Add(new TourService
                            {
                                TourId = tour.Id,
                                ServiceCategoryId = hotelCatId,
                                HotelId = hEntity?.Id ?? g.Key.HotelId,
                                RateHawkHid = rhHid,
                                DataForSeoHotelId = dfsId,
                                Description = !string.IsNullOrWhiteSpace(g.Key.Name) ? $"{g.Key.Name} ({stayNights}N)" : (hEntity?.Name ?? "Itinerary Hotel"),
                                RoomType = "Double",
                                RoomCount = roomCount,
                                TotalNights = stayNights,
                                StartDate = start,
                                EndDate = end,
                                ServiceDate = start,
                                ServiceEndDate = end,
                                Quantity = roomCount * stayNights,
                                UnitPrice = nightRate,
                                TotalAmount = Math.Round(roomCount * stayNights * nightRate, 2),
                                IncludeGuideRoom = false,
                                IncludeDriverRoom = false,
                                DblEbCount = 0,
                                DblEbRate = 0m,
                                IsRevenue = false,
                                SourceType = "ManualItinerary"
                            });
                        }
                        await _context.SaveChangesAsync();
                    }
                }
                catch
                {
                    // Non-fatal if legacy DaysJson lacks hotel fields
                }
            }

            if (_storageService != null)
            {
                var parentProject = await _context.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == tour.ProjectId);
                await _storageService.EnsureTourFoldersAsync(parentProject?.ProjectCode ?? "General-Projects", tour.TourCode);
            }

            if (_mediator != null)
            {
                var corrId = Request?.Headers["X-Correlation-Id"].FirstOrDefault();
                await _mediator.Publish(new TourServiceModifiedEvent(tour.Id, null, "InstantiatedFromItinerary", AffectsSupplierCost: false, CorrelationId: corrId));
            }

            if (_itineraryRouteService != null && !string.IsNullOrWhiteSpace(itinerary.DaysJson))
            {
                var updatedBy = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "InstantiateTour";
                await _itineraryRouteService.ApplyItineraryToTourDailyPlanAsync(
                    tour.Id,
                    itinerary.Id,
                    "Forward",
                    forceOverwriteManualEdits: false,
                    updatedBy: updatedBy);
            }

            return Created($"/api/tours/{tour.Id}", tour);
        }

        // POST: api/projectitineraries/import-route-guide/preview
        [HttpPost("import-route-guide/preview")]
        [RequestSizeLimit(25_000_000)]
        public async Task<IActionResult> PreviewImportFromRouteGuide(
            [FromForm] int projectId,
            [FromForm] Microsoft.AspNetCore.Http.IFormFile? file = null,
            [FromForm] string? documentName = null,
            System.Threading.CancellationToken ct = default)
        {
            if (_itineraryRouteService == null)
            {
                return StatusCode(500, new { error = "ProjectItineraryRouteService is not registered." });
            }

            string fileName = !string.IsNullOrWhiteSpace(file?.FileName)
                ? file!.FileName
                : (!string.IsNullOrWhiteSpace(documentName) ? documentName! : "TourRoutes.jpeg");

            byte[] bytes;
            if (file != null && file.Length > 0)
            {
                using var ms = new System.IO.MemoryStream();
                await file.CopyToAsync(ms, ct);
                bytes = ms.ToArray();
            }
            else
            {
                bytes = Array.Empty<byte>();
            }

            try
            {
                var preview = await _itineraryRouteService.PreviewImportFromRouteGuideAsync(projectId, fileName, bytes, ct);
                return Ok(preview);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        // POST: api/projectitineraries/import-route-guide/commit
        [HttpPost("import-route-guide/commit")]
        public async Task<IActionResult> CommitImportedItineraries(
            [FromBody] ProjectItineraryImportCommitRequest req,
            System.Threading.CancellationToken ct = default)
        {
            if (_itineraryRouteService == null)
            {
                return StatusCode(500, new { error = "ProjectItineraryRouteService is not registered." });
            }

            if (req == null || req.ProjectId <= 0 || req.Routes == null || req.Routes.Count == 0)
            {
                return BadRequest(new { error = "Select at least one extracted route to import into project itineraries." });
            }

            try
            {
                var result = await _itineraryRouteService.CommitImportedRoutesAsync(
                    req.ProjectId,
                    req.Routes,
                    req.CreateNewVersionIfExists,
                    ct);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        // GET: api/tours/6834/itinerary-candidates?includeAllProjects=false
        [HttpGet("/api/tours/{tourId}/itinerary-candidates")]
        public async Task<IActionResult> GetTourItineraryCandidates(
            int tourId,
            [FromQuery] bool includeAllProjects = false,
            System.Threading.CancellationToken ct = default)
        {
            if (_itineraryRouteService == null)
            {
                return StatusCode(500, new { error = "ProjectItineraryRouteService is not registered." });
            }

            try
            {
                var result = await _itineraryRouteService.GetItineraryCandidatesForTourAsync(tourId, includeAllProjects, ct);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        // POST: api/tours/6834/apply-itinerary/12
        [HttpPost("/api/tours/{tourId}/apply-itinerary/{itineraryId}")]
        public async Task<IActionResult> ApplyItineraryToTour(
            int tourId,
            int itineraryId,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApplyItineraryToTourRequest? req = null,
            System.Threading.CancellationToken ct = default)
        {
            if (_itineraryRouteService == null)
            {
                return StatusCode(500, new { error = "ProjectItineraryRouteService is not registered." });
            }

            try
            {
                var updatedBy = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "ItineraryMatcher";
                var result = await _itineraryRouteService.ApplyItineraryToTourDailyPlanAsync(
                    tourId,
                    itineraryId,
                    req?.MatchMode,
                    req?.ForceOverwriteManualEdits ?? false,
                    updatedBy,
                    ct);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        private async Task SeedInitialBvpItinerariesAsync(int projectId)
        {
            var bvpDays = new List<ItineraryDayScheduleItem>
            {
                new ItineraryDayScheduleItem { DayNumber = 1, Title = "Arrival in Budapest & Danube Evening Cruise", City = "Budapest", OvernightCity = "Budapest", MealsIncluded = "Dinner", TransitLeg = "Inbound Flight to BUD Airport", DrivingHours = 0.5, Description = "Group arrival at Budapest Ferenc Liszt Airport. Meet & greet with licensed guide and private coach transfer to 4★ hotel. Evening panoramic sightseeing Danube river cruise with welcome drink." },
                new ItineraryDayScheduleItem { DayNumber = 2, Title = "Grand Budapest City Sightseeing & Castle District", City = "Budapest", OvernightCity = "Budapest", MealsIncluded = "Breakfast", TransitLeg = "Budapest Local Circuit", DrivingHours = 1.0, Description = "Full-day guided tour covering Buda Castle, Fisherman's Bastion, Matthias Church, and Heroes' Square. Afternoon visit to Széchenyi Thermal Baths or optional folklore dinner." },
                new ItineraryDayScheduleItem { DayNumber = 3, Title = "Budapest to Vienna via Bratislava Old Town", City = "Bratislava & Vienna", OvernightCity = "Vienna", MealsIncluded = "Breakfast, Lunch", TransitLeg = "Budapest → Bratislava (200 km) → Vienna (80 km)", DrivingHours = 3.5, MandatoryRestStopInserted = true, RestStopLocation = "Bratislava Castle & Historic Centre", Description = "Depart Budapest towards Vienna with a scenic stop in Slovakia's capital, Bratislava. Walking tour of St. Martin's Cathedral and Old Town Square. Afternoon arrival in Vienna." },
                new ItineraryDayScheduleItem { DayNumber = 4, Title = "Imperial Vienna: Schönbrunn Palace & Ringstraße", City = "Vienna", OvernightCity = "Vienna", MealsIncluded = "Breakfast", TransitLeg = "Vienna City Circuit", DrivingHours = 1.0, Description = "Morning guided tour of the Habsburg dynasty's summer residence, Schönbrunn Palace and Gardens. Afternoon drive along Ringstraße viewing State Opera, Parliament, and Hofburg." },
                new ItineraryDayScheduleItem { DayNumber = 5, Title = "Vienna to Prague via Český Krumlov UNESCO Heritage", City = "Český Krumlov & Prague", OvernightCity = "Prague", MealsIncluded = "Breakfast", TransitLeg = "Vienna → Český Krumlov (210 km) → Prague (175 km)", DrivingHours = 4.2, MandatoryRestStopInserted = true, RestStopLocation = "Český Krumlov Historic Center", Description = "Cross into Southern Bohemia. Guided walking tour through the fairy-tale UNESCO town of Český Krumlov. Continue north to Prague, check in to central accommodation." },
                new ItineraryDayScheduleItem { DayNumber = 6, Title = "Prague Castle & Historic Charles Bridge", City = "Prague", OvernightCity = "Prague", MealsIncluded = "Breakfast", TransitLeg = "Prague Walking & Coach Transfer", DrivingHours = 0.5, Description = "Explore Hradčany Prague Castle complex, St. Vitus Cathedral, Golden Lane, Lesser Town (Malá Strana), and stroll across the historic 14th-century Charles Bridge." },
                new ItineraryDayScheduleItem { DayNumber = 7, Title = "Old Town Square, Astronomical Clock & Vltava Cruise", City = "Prague", OvernightCity = "Prague", MealsIncluded = "Breakfast, Dinner", TransitLeg = "Prague City Core", DrivingHours = 0.5, Description = "Discover Prague's Old Town Square (Staroměstské náměstí) and the medieval Astronomical Clock. Afternoon at leisure for shopping. Farewell Czech traditional dinner." },
                new ItineraryDayScheduleItem { DayNumber = 8, Title = "Prague Departure & Outbound Flight", City = "Prague", OvernightCity = "-", MealsIncluded = "Breakfast", TransitLeg = "Hotel → Prague Václav Havel Airport (PRG)", DrivingHours = 0.5, Description = "Breakfast at hotel. Private coach transfer to Prague Airport for outbound flight departure. End of DMC Central Europe services." }
            };

            var vspDays = new List<ItineraryDayScheduleItem>
            {
                new ItineraryDayScheduleItem { DayNumber = 1, Title = "Arrival in Vienna & Imperial Orientation", City = "Vienna", OvernightCity = "Vienna", MealsIncluded = "Dinner", TransitLeg = "Inbound Flight to VIE Airport", DrivingHours = 0.5, Description = "Arrival at Vienna International Airport. Private coach transfer to hotel. Evening welcome dinner in traditional Grinzing wine tavern." },
                new ItineraryDayScheduleItem { DayNumber = 2, Title = "Vienna Classical Heritage & Hofburg Palace", City = "Vienna", OvernightCity = "Vienna", MealsIncluded = "Breakfast", TransitLeg = "Vienna City Tour", DrivingHours = 1.0, Description = "Guided tour of St. Stephen's Cathedral, Hofburg Imperial Apartments, and Belvedere Palace art gallery featuring Gustav Klimt's 'The Kiss'." },
                new ItineraryDayScheduleItem { DayNumber = 3, Title = "Vienna to Salzburg via Wachau Valley & Melk Abbey", City = "Salzburg", OvernightCity = "Salzburg", MealsIncluded = "Breakfast", TransitLeg = "Vienna → Melk (90 km) → Salzburg (215 km)", DrivingHours = 3.5, MandatoryRestStopInserted = true, RestStopLocation = "Melk Benedictine Abbey overlooking Danube", Description = "Scenic drive through UNESCO Wachau wine valley with a visit to the baroque Melk Abbey. Arrive in Mozart's birthplace Salzburg in late afternoon." },
                new ItineraryDayScheduleItem { DayNumber = 4, Title = "Salzburg: Sound of Music & Hohensalzburg Fortress", City = "Salzburg", OvernightCity = "Salzburg", MealsIncluded = "Breakfast", TransitLeg = "Salzburg Walking Tour", DrivingHours = 0.5, Description = "Mirabell Gardens, Getreidegasse, Mozart's birthplace, and funicular ascent to Hohensalzburg Fortress with sweeping Alpine vistas." },
                new ItineraryDayScheduleItem { DayNumber = 5, Title = "Salzburg to Prague via Plzeň Brewery", City = "Plzeň & Prague", OvernightCity = "Prague", MealsIncluded = "Breakfast, Lunch", TransitLeg = "Salzburg → Plzeň (250 km) → Prague (95 km)", DrivingHours = 4.0, MandatoryRestStopInserted = true, RestStopLocation = "Pilsner Urquell Historic Brewery", Description = "Cross the Czech border into Western Bohemia. VIP tour and traditional lunch at Pilsner Urquell Brewery. Early evening arrival in golden Prague." },
                new ItineraryDayScheduleItem { DayNumber = 6, Title = "Prague Royal Circuit & Charles Bridge", City = "Prague", OvernightCity = "Prague", MealsIncluded = "Breakfast, Dinner", TransitLeg = "Prague City Core", DrivingHours = 0.5, Description = "Full-day guided exploration of Prague Castle, Golden Lane, Charles Bridge, Old Town Square, and evening gala cruise on the Vltava River." },
                new ItineraryDayScheduleItem { DayNumber = 7, Title = "Prague Outbound Flight Departure", City = "Prague", OvernightCity = "-", MealsIncluded = "Breakfast", TransitLeg = "Hotel → PRG Airport", DrivingHours = 0.5, Description = "Morning breakfast and souvenir shopping. Private coach transfer to Václav Havel Airport for outbound flight." }
            };

            var itn1 = new ProjectItinerary
            {
                ProjectId = projectId,
                Title = "Classic Central Europe 8D/7N - Budapest, Vienna, Prague",
                ItineraryCode = "ITN-BVP-01",
                Destination = "Budapest → Bratislava → Vienna → Český Krumlov → Prague",
                DurationDays = 8,
                DurationNights = 7,
                Season = "Summer 2026",
                TargetPax = 35,
                EstimatedCostPerPax = 460.00m,
                EstimatedSellPricePerPax = 590.00m,
                TargetMarginPct = 22.03m,
                Status = "Active",
                IsPrimary = true,
                Description = "The flagship Central Europe tripartite capital circuit. Perfectly balanced 8-day flow covering Hungary, Slovakia, Austria, and the Czech Republic with minimal transit deadhead and verified 4★ properties.",
                DaysJson = JsonSerializer.Serialize(bvpDays),
                CreatedAt = DateTime.UtcNow.AddDays(-20),
                UpdatedAt = DateTime.UtcNow.AddDays(-2)
            };

            var itn2 = new ProjectItinerary
            {
                ProjectId = projectId,
                Title = "Imperial Capitals & Alpine Gateway 7D/6N - Vienna, Salzburg, Prague",
                ItineraryCode = "ITN-VSP-02",
                Destination = "Vienna → Wachau → Salzburg → Plzeň → Prague",
                DurationDays = 7,
                DurationNights = 6,
                Season = "Summer 2026",
                TargetPax = 30,
                EstimatedCostPerPax = 540.00m,
                EstimatedSellPricePerPax = 720.00m,
                TargetMarginPct = 25.00m,
                Status = "Proposed",
                IsPrimary = false,
                Description = "Premium cultural and Alpine itinerary featuring Austria's Wachau wine valley, Mozart's Salzburg, Bohemian brewery heritage, and medieval Prague.",
                DaysJson = JsonSerializer.Serialize(vspDays),
                CreatedAt = DateTime.UtcNow.AddDays(-15),
                UpdatedAt = DateTime.UtcNow.AddDays(-1)
            };

            _context.ProjectItineraries.AddRange(itn1, itn2);
            await _context.SaveChangesAsync();
        }
    }
}
