using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.DTOs;
using MyDmc.Api.Services;
using System.Linq;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TourCalendarController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IFeatureFlagService? _featureFlags;

        public TourCalendarController(MyDmcDbContext context, IFeatureFlagService? featureFlags = null)
        {
            _context = context;
            _featureFlags = featureFlags;
        }

        private bool IsFlagEnabled(string key) => _featureFlags?.IsEnabled(key) ?? false;

        [HttpGet]
        public async Task<ActionResult<IEnumerable<TourCalendarEventDTO>>> GetCalendarEvents([FromQuery] TourCalendarFilterRequest filter)
        {
            var query = _context.Tours
                .Include(t => t.TourStatus)
                .Include(t => t.TourServices)
                    .ThenInclude(ts => ts.ServiceCategory)
                .Include(t => t.Bookings)
                .AsNoTracking()
                .Where(t => t.TourStatusId != 6 && (t.TourStatus == null || !t.TourStatus.Name.ToLower().Contains("cancel")))
                .AsQueryable();

            // 1. Apply Base Filters
            if (filter.StartDate.HasValue)
            {
                query = query.Where(t => t.EndDate >= filter.StartDate.Value);
            }
            if (filter.EndDate.HasValue)
            {
                query = query.Where(t => t.ArrivalDate <= filter.EndDate.Value);
            }
            if (filter.TourStatusIds != null && filter.TourStatusIds.Length > 0)
            {
                query = query.Where(t => filter.TourStatusIds.Contains(t.TourStatusId));
            }
            if (filter.ProjectIds != null && filter.ProjectIds.Length > 0)
            {
                query = query.Where(t => filter.ProjectIds.Contains(t.ProjectId));
            }
            if (!string.IsNullOrWhiteSpace(filter.SearchQuery))
            {
                var lowerSearch = filter.SearchQuery.ToLower();
                query = query.Where(t => 
                    (t.TourCode != null && t.TourCode.ToLower().Contains(lowerSearch)) ||
                    (t.Destination != null && t.Destination.ToLower().Contains(lowerSearch))
                );
            }

            // 2. Apply RBAC (Role-Based Access Control)
            // Managers see all; Guides see only tours they are assigned to
            if (!string.IsNullOrEmpty(filter.Role) && filter.Role.Equals("Guide", StringComparison.OrdinalIgnoreCase))
            {
                if (filter.CurrentUserId.HasValue)
                {
                    query = query.Where(t => t.TourServices.Any(ts => ts.GuideId == filter.CurrentUserId.Value));
                }
                else
                {
                    // If Role is Guide but no User ID provided, return empty or unauthorized. We'll return empty.
                    return Ok(new List<TourCalendarEventDTO>());
                }
            }

            if (filter.GuideIds != null && filter.GuideIds.Length > 0)
            {
                query = query.Where(t => t.TourServices.Any(ts => ts.GuideId.HasValue && filter.GuideIds.Contains(ts.GuideId.Value)));
            }

            var tours = await query.ToListAsync();

            // Need guide names to map. Let's fetch all relevant guides from DB.
            var allGuideIds = tours.SelectMany(t => t.TourServices)
                .Where(ts => ts.GuideId.HasValue)
                .Select(ts => ts.GuideId!.Value)
                .Distinct()
                .ToList();

            var guidesDictionary = await _context.Guides
                .Where(g => allGuideIds.Contains(g.Id))
                .ToDictionaryAsync(g => g.Id, g => g.Name);

            // Fetch all relevant hotels from DB to map stays and cities
            var allHotelIds = tours.SelectMany(t => t.TourServices)
                .Where(ts => ts.HotelId.HasValue)
                .Select(ts => ts.HotelId!.Value)
                .Distinct()
                .ToList();

            var hotelsDictionary = await _context.Hotels
                .Where(h => allHotelIds.Contains(h.Id))
                .ToDictionaryAsync(h => h.Id, h => h);

            var result = new List<TourCalendarEventDTO>();
            bool fix78 = IsFlagEnabled(FeatureFlagKeys.Fix78_HotelStaffDatesAndCalendarDedup);

            // 4. Map and Detect Conflicts
            foreach (var tour in tours)
            {
                var assignedGuideIds = tour.TourServices
                    .Where(ts => ts.GuideId.HasValue)
                    .Select(ts => ts.GuideId!.Value)
                    .Distinct()
                    .ToList();

                var assignedGuideNames = assignedGuideIds
                    .Where(id => guidesDictionary.ContainsKey(id))
                    .Select(id => guidesDictionary[id])
                    .ToList();

                List<GuideAssignmentDTO> guideAssignments;
                if (fix78)
                {
                    guideAssignments = tour.TourServices
                        .Where(ts => ts.GuideId.HasValue && guidesDictionary.ContainsKey(ts.GuideId.Value))
                        .GroupBy(ts => new
                        {
                            GuideId = ts.GuideId ?? 0,
                            GuideName = (guidesDictionary[ts.GuideId!.Value] ?? string.Empty).Trim().ToLowerInvariant()
                        })
                        .Select(g =>
                        {
                            var first = g.First();
                            var starts = g
                                .Select(x => (x.StartDate ?? x.ServiceDate)?.Date)
                                .Where(d => d.HasValue)
                                .Select(d => d!.Value)
                                .ToList();
                            var ends = g
                                .Select(x => (x.EndDate ?? x.ServiceEndDate)?.Date)
                                .Where(d => d.HasValue)
                                .Select(d => d!.Value)
                                .ToList();

                            return new GuideAssignmentDTO
                            {
                                GuideId = first.GuideId!.Value,
                                GuideName = guidesDictionary[first.GuideId.Value],
                                StartDate = starts.Any() ? starts.Min() : first.ServiceDate,
                                EndDate = ends.Any() ? ends.Max() : first.ServiceEndDate
                            };
                        })
                        .ToList();
                }
                else
                {
                    guideAssignments = tour.TourServices
                        .Where(ts => ts.GuideId.HasValue && guidesDictionary.ContainsKey(ts.GuideId.Value))
                        .Select(ts => new GuideAssignmentDTO
                        {
                            GuideId = ts.GuideId!.Value,
                            GuideName = guidesDictionary[ts.GuideId.Value],
                            StartDate = ts.ServiceDate,
                            EndDate = ts.ServiceEndDate
                        })
                        .ToList();
                }

                List<HotelStayDTO> hotelStays;
                if (fix78)
                {
                    // [#78] Restrict hotel stay extraction strictly to ServiceCategoryId == 1
                    var hotelServices = tour.TourServices
                        .Where(ts => ts.ServiceCategoryId == 1
                                  && ts.HotelId.HasValue
                                  && hotelsDictionary.ContainsKey(ts.HotelId.Value)
                                  && (ts.StartDate.HasValue || ts.ServiceDate.HasValue))
                        .ToList();

                    static bool IsStaffOrNonStayHotelRowStrict(MyDmc.Api.Models.TourService ts)
                    {
                        if (ts.DriverId != null || ts.GuideId != null)
                            return true;

                        var rt = (ts.RoomType ?? string.Empty).Trim().ToLowerInvariant();
                        var desc = (ts.Description ?? string.Empty).Trim().ToLowerInvariant();

                        static bool HasStaffOrNonStayKeyword(string s) =>
                            s.Contains("driver") || s.Contains("guide") || s.Contains("staff") ||
                            s.Contains("şoför") || s.Contains("sofor") || s.Contains("şöför") || s.Contains("soför") ||
                            s.Contains("rehber") ||
                            s.Contains("discount") || s.Contains("city tax") || s.Contains("citytax") || s.Contains("hotel tax");

                        return HasStaffOrNonStayKeyword(rt) || HasStaffOrNonStayKeyword(desc);
                    }

                    // Evaluate guest-room presence PER HOTEL (not per tour) and merge overlapping/identical date ranges per HotelId
                    var mergedStays = new List<HotelStayDTO>();
                    foreach (var hotelGroup in hotelServices.GroupBy(ts => ts.HotelId!.Value))
                    {
                        var hotelEntity = hotelsDictionary[hotelGroup.Key];

                        var hotelGuestRows = hotelGroup
                            .Where(ts => (ts.RoomCount > 0 || !string.IsNullOrEmpty(ts.RoomType) || ts.TotalNights > 0)
                                      && !IsStaffOrNonStayHotelRowStrict(ts))
                            .ToList();

                        var hotelNonStaffRows = hotelGroup
                            .Where(ts => !IsStaffOrNonStayHotelRowStrict(ts))
                            .ToList();

                        var effectiveForHotel = hotelGuestRows.Any()
                            ? hotelGuestRows
                            : hotelNonStaffRows;

                        if (!effectiveForHotel.Any()) continue;

                        var intervals = effectiveForHotel
                            .Select(ts =>
                            {
                                var start = (ts.StartDate ?? ts.ServiceDate)?.Date;
                                var end = (ts.EndDate ?? ts.ServiceEndDate)?.Date;
                                if (start.HasValue && !end.HasValue && ts.TotalNights.HasValue && ts.TotalNights.Value > 0)
                                {
                                    end = start.Value.AddDays(ts.TotalNights.Value);
                                }
                                return new { Start = start, End = end };
                            })
                            .Where(x => x.Start.HasValue && x.End.HasValue)
                            .Select(x => (Start: x.Start!.Value, End: x.End!.Value < x.Start!.Value ? x.Start!.Value : x.End!.Value))
                            .OrderBy(x => x.Start)
                            .ThenBy(x => x.End)
                            .ToList();

                        var mergedIntervals = new List<(DateTime Start, DateTime End)>();
                        foreach (var interval in intervals)
                        {
                            if (mergedIntervals.Count == 0)
                            {
                                mergedIntervals.Add(interval);
                            }
                            else
                            {
                                var last = mergedIntervals[^1];
                                if (interval.Start <= last.End)
                                {
                                    mergedIntervals[^1] = (last.Start, interval.End > last.End ? interval.End : last.End);
                                }
                                else
                                {
                                    mergedIntervals.Add(interval);
                                }
                            }
                        }

                        foreach (var range in mergedIntervals)
                        {
                            mergedStays.Add(new HotelStayDTO
                            {
                                HotelId = hotelGroup.Key,
                                HotelName = hotelEntity.Name ?? string.Empty,
                                City = hotelEntity.Location ?? string.Empty,
                                StartDate = range.Start,
                                EndDate = range.End
                            });
                        }
                    }

                    hotelStays = mergedStays
                        .OrderBy(s => s.StartDate)
                        .ThenBy(s => ((s.EndDate ?? s.StartDate) - s.StartDate)?.TotalDays ?? 0)
                        .ThenBy(s => s.HotelName)
                        .ToList();
                }
                else
                {
                    // Legacy hotel stays and cities mapping
                    var hotelServices = tour.TourServices
                        .Where(ts => ts.HotelId.HasValue && hotelsDictionary.ContainsKey(ts.HotelId.Value) && (ts.StartDate.HasValue || ts.ServiceDate.HasValue))
                        .ToList();

                    static bool IsStaffOrNonStayHotelRow(MyDmc.Api.Models.TourService ts)
                    {
                        var rt = (ts.RoomType ?? string.Empty).Trim().ToLowerInvariant();
                        var desc = (ts.Description ?? string.Empty).Trim().ToLowerInvariant();
                        return rt.Contains("driver") || rt.Contains("guide") || rt.Contains("staff") ||
                               rt.Contains("discount") || rt.Contains("city tax") || rt.Contains("hotel tax") ||
                               desc.Contains("discount") || desc.Contains("city tax") || desc.Contains("hotel tax") ||
                               desc.Contains("driver room") || desc.Contains("guide room");
                    }

                    var guestRoomServices = hotelServices
                        .Where(ts => (ts.RoomCount > 0 || !string.IsNullOrEmpty(ts.RoomType) || ts.TotalNights > 0) && !IsStaffOrNonStayHotelRow(ts))
                        .ToList();

                    var roomServices = hotelServices
                        .Where(ts => (ts.RoomCount > 0 || !string.IsNullOrEmpty(ts.RoomType) || ts.TotalNights > 0) && !(ts.Description != null && ts.Description.Contains("Discount")))
                        .ToList();

                    var effectiveHotelServices = guestRoomServices.Any()
                        ? guestRoomServices
                        : (roomServices.Any() ? roomServices : hotelServices);

                    hotelStays = effectiveHotelServices
                        .Select(ts => new
                        {
                            HotelId = ts.HotelId!.Value,
                            Hotel = hotelsDictionary[ts.HotelId.Value],
                            StartDate = ts.StartDate ?? ts.ServiceDate,
                            EndDate = ts.EndDate ?? ts.ServiceEndDate,
                            RoomCount = ts.RoomCount ?? 1
                        })
                        .Where(x => x.StartDate.HasValue && x.EndDate.HasValue)
                        .GroupBy(x => new { x.HotelId, StartDate = x.StartDate!.Value.Date, EndDate = x.EndDate!.Value.Date })
                        .OrderBy(g => g.Key.StartDate)
                        .ThenBy(g => (g.Key.EndDate - g.Key.StartDate).TotalDays)
                        .ThenByDescending(g => g.Sum(x => x.RoomCount))
                        .Select(g => new HotelStayDTO
                        {
                            HotelId = g.Key.HotelId,
                            HotelName = g.First().Hotel.Name ?? string.Empty,
                            City = g.First().Hotel.Location ?? string.Empty,
                            StartDate = g.Key.StartDate,
                            EndDate = g.Key.EndDate
                        })
                        .ToList();
                }

                var cities = hotelStays
                    .Select(hs => hs.City)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Distinct()
                    .ToList();

                // Conflict detection (overlapping dates for the same Guide: (TourA.ArrivalDate <= TourB.EndDate) AND (TourA.EndDate >= TourB.ArrivalDate))
                bool hasGuideConflict = false;
                
                foreach(var guideId in assignedGuideIds)
                {
                    // Check if this guide is assigned to any other tour that overlaps with this one
                    var hasOverlap = tours.Any(otherTour => 
                        otherTour.Id != tour.Id && 
                        otherTour.TourServices.Any(ts => 
                            ts.GuideId == guideId && 
                            // Check overlap of the guide's assigned service dates (or fallback to tour dates if null)
                            (ts.ServiceDate ?? otherTour.ArrivalDate) <= (tour.EndDate) && 
                            (ts.ServiceEndDate ?? ts.ServiceDate ?? otherTour.EndDate) >= (tour.ArrivalDate)
                        )
                    );

                    if (hasOverlap)
                    {
                        hasGuideConflict = true;
                        break;
                    }
                }

                result.Add(new TourCalendarEventDTO
                {
                    TourId = tour.Id,
                    ProjectId = tour.ProjectId,
                    TourCode = tour.TourCode ?? string.Empty,
                    Destination = tour.Destination ?? string.Empty,
                    ArrivalDate = tour.ArrivalDate,
                    EndDate = tour.EndDate,
                    Pax = tour.Pax,
                    StatusName = tour.TourStatus?.Name ?? "Unknown",
                    AssignedGuideIds = assignedGuideIds,
                    AssignedGuideNames = assignedGuideNames,
                    GuideAssignments = guideAssignments,
                    HasGuideConflict = hasGuideConflict,
                    HotelStays = hotelStays,
                    Cities = cities,
                    MissingMainServices = MainServicesHelper.GetMissingMainServices(tour, tour.TourServices)
                });
            }

            return Ok(result);
        }
    }
}
