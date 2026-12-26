using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PassengersController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IFeatureFlagService? _featureFlags;
        private readonly IMediator? _mediator;

        public PassengersController(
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

        // GET: api/Passengers?tourId=1
        [HttpGet]
        public async Task<IActionResult> GetPassengers([FromQuery] int? tourId)
        {
            var query = _context.Passengers.AsQueryable();
            if (tourId.HasValue)
            {
                query = query.Where(p => p.TourId == tourId.Value);
            }
            return Ok(await query.ToListAsync());
        }

        // GET: api/Passengers/5
        [HttpGet("{id}")]
        public async Task<IActionResult> GetPassenger(int id)
        {
            var passenger = await _context.Passengers.FindAsync(id);
            if (passenger == null) return NotFound();
            return Ok(passenger);
        }

        // POST: api/Passengers
        [HttpPost]
        public async Task<IActionResult> CreatePassenger([FromBody] Passenger passenger)
        {
            var tour = await _context.Tours.FindAsync(passenger.TourId);
            if (tour == null)
            {
                return BadRequest("Invalid TourId.");
            }

            if (!PassengerAgeHelper.HasPaxClassification(passenger.DateOfBirth, passenger.PaxType))
            {
                return BadRequest(PassengerAgeHelper.BothBlankErrorMessage);
            }

            DateTime refDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;
            passenger.PaxType = PassengerAgeHelper.DeterminePaxType(passenger.DateOfBirth, passenger.PaxType, refDate);

            _context.Passengers.Add(passenger);
            await _context.SaveChangesAsync();

            // Recalculate tour pax
            await RecalculateTourPax(passenger.TourId, "Added", 1);

            return CreatedAtAction(nameof(GetPassenger), new { id = passenger.Id }, passenger);
        }

        // PUT: api/Passengers/5
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdatePassenger(int id, [FromBody] Passenger passenger)
        {
            if (id != passenger.Id) return BadRequest();

            if (!PassengerAgeHelper.HasPaxClassification(passenger.DateOfBirth, passenger.PaxType))
            {
                return BadRequest(PassengerAgeHelper.BothBlankErrorMessage);
            }

            var dbP = await _context.Passengers.FindAsync(id);
            if (dbP == null) return NotFound();

            var tour = await _context.Tours.FindAsync(dbP.TourId);
            DateTime refDate = (tour != null && tour.ArrivalDate != default) ? tour.ArrivalDate : DateTime.Today;

            dbP.FirstName = passenger.FirstName;
            dbP.LastName = passenger.LastName;
            dbP.Gender = passenger.Gender;
            dbP.NationalId = passenger.NationalId;
            dbP.DateOfBirth = passenger.DateOfBirth;
            dbP.Phone = passenger.Phone;
            dbP.PassportNo = passenger.PassportNo;
            dbP.PassportType = passenger.PassportType;
            dbP.VisaNo = passenger.VisaNo;
            dbP.RoomType = passenger.RoomType;
            dbP.RoomNumber = passenger.RoomNumber;
            dbP.Address = passenger.Address;
            dbP.Pax = passenger.Pax > 0 ? passenger.Pax : 1;
            dbP.PaxType = PassengerAgeHelper.DeterminePaxType(passenger.DateOfBirth, passenger.PaxType, refDate);

            _context.Entry(dbP).State = EntityState.Modified;
            await _context.SaveChangesAsync();

            // Recalculate tour pax
            await RecalculateTourPax(dbP.TourId, "Updated", 0);

            return NoContent();
        }

        // DELETE: api/Passengers/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeletePassenger(int id)
        {
            var passenger = await _context.Passengers.FindAsync(id);
            if (passenger == null) return NotFound();

            int tourId = passenger.TourId;
            _context.Passengers.Remove(passenger);
            await _context.SaveChangesAsync();

            // Recalculate tour pax
            await RecalculateTourPax(tourId, "Deleted", -1);

            return NoContent();
        }

        private async Task RecalculateTourPax(int tourId, string changeType = "Updated", int passengerDelta = 0)
        {
            var tour = await _context.Tours.FindAsync(tourId);
            if (tour == null) return;

            var passengers = await _context.Passengers
                .Where(p => p.TourId == tourId)
                .ToListAsync();

            var staffKeywords = new[] { "driver", "guide", "rehber", "kaptan", "sofor", "şöför" };
            var payingPassengers = passengers.Where(p =>
            {
                var fullName = $"{p.FirstName} {p.LastName}".ToLower();
                return !staffKeywords.Any(kw => fullName.Contains(kw));
            }).ToList();

            int adultCount = 0;
            int childCount = 0;
            int infantCount = 0;

            DateTime refDate = tour.ArrivalDate != default ? tour.ArrivalDate : DateTime.Today;

            foreach (var p in payingPassengers)
            {
                string pType = PassengerAgeHelper.HasPaxClassification(p.DateOfBirth, p.PaxType)
                    ? PassengerAgeHelper.DeterminePaxType(p.DateOfBirth, p.PaxType, refDate)
                    : "Adult";
                if (pType == "Infant") infantCount += 1;
                else if (pType == "Children") childCount += 1;
                else adultCount += 1;
            }

            bool fix72 = IsFlagEnabled(FeatureFlagKeys.Fix72_CanonicalBaseFeeSync);
            bool fix75 = IsFlagEnabled(FeatureFlagKeys.Fix75_StructuredServicePaxAndGuards);

            if (!fix72 && !fix75 && tour.BaseFee == 0)
            {
                tour.BaseFee = 250m;
            }
            tour.Adults = adultCount;
            tour.Children = childCount;
            tour.Infants = infantCount;
            tour.Pax = fix75 ? (adultCount + childCount + infantCount) : (adultCount + childCount);
            tour.TotalFee = (adultCount * tour.BaseFee) + (childCount * tour.BaseFee * 0.5m);

            await _context.SaveChangesAsync();

            if (_mediator != null)
            {
                await _mediator.Publish(new PassengerManifestChangedEvent(tourId, changeType, passengerDelta, GetCorrelationId()));
            }
        }
    }
}
