using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.ItineraryCopilot;
using Xunit;

namespace MyDmc.Api.Tests.ItineraryCopilot
{
    public class DynamicRouteExtensionTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase($"UnoDynRoutes_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(opts);
        }

        [Fact]
        public async Task DesignNewItinerary_NorthEuropeNordicAndUkOnly_ShouldNeverLoopOrFallbackToBvp()
        {
            using var db = CreateInMemoryDb();
            var rhMock = new Mock<IRateHawkHotelService>();
            rhMock.Setup(r => r.SearchHotelsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                  .ReturnsAsync((string city, DateTime _, DateTime __, int ___, int star, string ____) => new List<RateHawkHotelDto>
                  {
                      new() { Name = $"{city} {star}★ Nordic-UK Hotel", City = city, StarRating = star, NightlyRatePerRoom = star == 4 ? 155m : 112m, Provenance = "DataForSEO / MasterData" }
                  });

            var flagsMock = new Mock<IFeatureFlagService>();
            flagsMock.Setup(f => f.IsEnabled(It.IsAny<string>())).Returns(true);

            var dispatcher = new ItineraryToolDispatcher(db, rhMock.Object, flagsMock.Object);
            var copilot = new ItineraryCopilotAgentService(dispatcher, new DeterministicPackageBuilder(), db, flagsMock.Object);

            var resp = await copilot.ExecuteAsync(new AIChatRequest
            {
                Query = "Design a new 7-day North Europe Cultural tour for 36 pax (18 doubles) with 20% margin (Nordic and UK cities only)",
                Category = "Itinerary",
                Role = "Administrator"
            });

            Assert.NotNull(resp);
            Assert.NotEqual("await_itinerary_briefing", resp.InvokedToolName);
            Assert.NotNull(resp.ItineraryProposal);

            var dest = resp.ItineraryProposal!.Destination;
            Assert.DoesNotContain("Budapest", dest, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Vienna", dest, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Prague", dest, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Brno Historic Center", resp.Answer, StringComparison.OrdinalIgnoreCase);

            // Must include both UK and Nordic hubs!
            var hotelCities = resp.ItineraryProposal.Variants.First().Hotels.Select(h => h.City).ToList();
            Assert.Contains(hotelCities, c => c.Equals("London", StringComparison.OrdinalIgnoreCase) || c.Equals("York", StringComparison.OrdinalIgnoreCase) || c.Equals("Edinburgh", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(hotelCities, c => c.Equals("Copenhagen", StringComparison.OrdinalIgnoreCase) || c.Equals("Stockholm", StringComparison.OrdinalIgnoreCase) || c.Equals("Oslo", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task DesignNewItinerary_UploadedDbRoutePlanTemplate_ShouldExtendRoutesAutomatically()
        {
            using var db = CreateInMemoryDb();
            db.RoutePlanTemplates.Add(new RoutePlanTemplate
            {
                RouteCode = "BASQ-ATL-27",
                OriginIata = "BIO",
                DestinationIata = "OPO",
                Title = "Basque & Atlantic Wine Circuit",
                MainCorridor = "Bilbao - San Sebastian - Porto",
                SeasonYear = 2027,
                Nights = 5,
                Days = 6,
                SourceDocumentName = "CustomRoutes_2027.xlsx",
                DaysJson = "[{\"DayNumber\":1,\"OvernightCity\":\"Bilbao\"},{\"DayNumber\":3,\"OvernightCity\":\"San Sebastian\"},{\"DayNumber\":5,\"OvernightCity\":\"Porto\"}]"
            });
            await db.SaveChangesAsync();

            var rhMock = new Mock<IRateHawkHotelService>();
            rhMock.Setup(r => r.SearchHotelsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                  .ReturnsAsync(new List<RateHawkHotelDto>());

            var flagsMock = new Mock<IFeatureFlagService>();
            flagsMock.Setup(f => f.IsEnabled(It.IsAny<string>())).Returns(true);

            var dispatcher = new ItineraryToolDispatcher(db, rhMock.Object, flagsMock.Object);
            var copilot = new ItineraryCopilotAgentService(dispatcher, new DeterministicPackageBuilder(), db, flagsMock.Object);

            var resp = await copilot.ExecuteAsync(new AIChatRequest
            {
                Query = "Design a new 6-day BASQ-ATL-27 tour for 30 pax",
                Category = "Itinerary",
                Role = "Administrator"
            });

            Assert.NotNull(resp.ItineraryProposal);
            Assert.Equal("Bilbao-San Sebastian-Porto", resp.ItineraryProposal!.Destination);
            var cities = resp.ItineraryProposal.Variants[0].Hotels.Select(h => h.City).ToList();
            Assert.Equal(new[] { "Bilbao", "San Sebastian", "Porto" }, cities);
        }
    }
}
