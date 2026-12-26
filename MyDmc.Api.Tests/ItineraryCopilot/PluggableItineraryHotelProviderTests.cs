using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.ItineraryCopilot;
using MyDmc.Api.Services.ItineraryCopilot.Providers;
using Xunit;

namespace MyDmc.Api.Tests.ItineraryCopilot
{
    public class PluggableItineraryHotelProviderTests
    {
        private sealed class RecordingHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public int CallCount { get; private set; }
            public List<string> RequestedUris { get; } = new();

            public RecordingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                CallCount++;
                RequestedUris.Add(request.RequestUri?.ToString() ?? string.Empty);
                return Task.FromResult(_responder(request));
            }
        }

        private static MyDmcDbContext CreateInMemoryDb()
        {
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase($"UnoProviderVaultTests_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(opts);
        }

        private static IDistributedCache CreateMemoryDistributedCache() =>
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

        private static IConfiguration EmptyConfig() =>
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        [Fact]
        public async Task UseExistingMasterDataHotelsOnly_True_MakesZeroOutboundHttpCalls_AndUsesMasterDataHotels()
        {
            await using var db = CreateInMemoryDb();
            db.Hotels.AddRange(
                new Hotel { Name = "Master Prague Old Town 3*", Location = "Prague, CZ", StarRating = 3, SingleRoomRate = 68m, DoubleRoomRate = 88m, DoubleRate = 88m, TripleRoomRate = 114m },
                new Hotel { Name = "Master Vienna Hof 4*", Location = "Vienna, AT", StarRating = 4, SingleRoomRate = 89m, DoubleRoomRate = 116m, DoubleRate = 116m, TripleRoomRate = 0m }
            );
            await db.SaveChangesAsync();

            var vault = new ItineraryHotelProviderSettingsService(db, new EphemeralDataProtectionProvider(), EmptyConfig());
            await vault.SaveAsync(new UpdateItineraryHotelProviderRequest
            {
                ActiveProvider = ItineraryHotelProviderSettingsService.ProviderDataForSeo,
                ApiLogin = "dfs@uno-dmc.cz",
                ApiSecret = "super-secret-password-9876",
                BaseUrl = "https://api.dataforseo.com"
            }, "admin@uno-dmc.cz", "Administrator");

            var handler = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException("HTTP call MUST NOT execute in MASTER_DATA_ONLY mode."));
            var master = new MasterDataHotelPriceProvider(db);
            var dfs = new DataForSeoGoogleHotelsProvider(new HttpClient(handler), CreateMemoryDistributedCache(), vault, master);

            var gw = new RateHawkSoftBookingGateway(db, CreateMemoryDistributedCache(), vault, master, dfs);
            var matrix = await gw.BuildSoftBookingMatrixAsync(new SoftBookingMatrixRequest
            {
                TotalPax = 36,
                UseExistingMasterDataHotelsOnly = true,
                Stops = new List<SoftBookingCityStopRequest>
                {
                    new() { City = "Prague", CountryCode = "CZ", Nights = 2 },
                    new() { City = "Vienna", CountryCode = "AT", Nights = 2 }
                }
            });

            Assert.Equal("MASTER_DATA_ONLY", matrix.ProviderUsed);
            Assert.Equal(0, handler.CallCount);
            Assert.Equal(0, matrix.OutboundHttpCallCount);
            Assert.True(matrix.ZeroHardBookingCallsVerified);
            Assert.Equal(6, matrix.MatrixTiers.Count);
            Assert.Contains(matrix.MatrixTiers.First().CityHotels, h => h.HotelName.Contains("Master Prague", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task DataForSeoProvider_ParsesValidGoogleHotelsJson_Caches24Hours_AndAvoidsSecondCall()
        {
            await using var db = CreateInMemoryDb();
            var vault = new ItineraryHotelProviderSettingsService(db, new EphemeralDataProtectionProvider(), EmptyConfig());
            await vault.SaveAsync(new UpdateItineraryHotelProviderRequest
            {
                ActiveProvider = ItineraryHotelProviderSettingsService.ProviderDataForSeo,
                ApiLogin = "dfs-live@uno-dmc.cz",
                ApiSecret = "dfs-secret-xyz123",
                BaseUrl = "https://api.dataforseo.com"
            }, "admin@uno-dmc.cz", "Administrator");

            const string dfsPayload = """
            {
              "status_code": 20000,
              "status_message": "Ok.",
              "tasks": [
                {
                  "status_code": 20000,
                  "status_message": "Ok.",
                  "result": [
                    {
                      "items": [
                        { "hotel_identifier": "h_p3_1", "title": "Hotel Ibis Praha Old Town", "stars": 3, "prices": { "price": 84.50 }, "reviews": { "value": 4.4, "votes_count": 1200 } },
                        { "hotel_identifier": "h_p3_2", "title": "Archibald At The Charles Bridge", "stars": 3, "prices": { "price": 96.00 }, "reviews": { "value": 4.6, "votes_count": 900 } },
                        { "hotel_identifier": "h_p4_1", "title": "Grandior Hotel Prague", "stars": 4, "prices": { "price": 128.00 }, "reviews": { "value": 4.7, "votes_count": 2100 } },
                        { "hotel_identifier": "h_p4_2", "title": "K+K Hotel Central", "stars": 4, "prices": { "price": 144.00 }, "reviews": { "value": 4.6, "votes_count": 850 } }
                      ]
                    }
                  ]
                }
              ]
            }
            """;

            var cache = CreateMemoryDistributedCache();
            var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(dfsPayload, Encoding.UTF8, "application/json")
            });
            var master = new MasterDataHotelPriceProvider(db);
            var dfs = new DataForSeoGoogleHotelsProvider(new HttpClient(handler), cache, vault, master);
            var gw = new RateHawkSoftBookingGateway(db, cache, vault, master, dfs);

            var req = new SoftBookingMatrixRequest
            {
                TotalPax = 36,
                UseExistingMasterDataHotelsOnly = false,
                ExactCheckInDate = new DateTime(2027, 5, 12),
                Stops = new List<SoftBookingCityStopRequest>
                {
                    new() { City = "Prague", CountryCode = "CZ", Nights = 3 }
                }
            };

            var first = await gw.BuildSoftBookingMatrixAsync(req);
            Assert.Equal("DATAFORSEO_GOOGLE_HOTELS", first.ProviderUsed);
            Assert.Equal(1, handler.CallCount);
            Assert.Equal(1, first.OutboundHttpCallCount);
            Assert.Equal(0, first.CacheHitCount);
            Assert.Contains(first.MatrixTiers.First().CityHotels, h => h.HotelName.Contains("Ibis Praha", StringComparison.OrdinalIgnoreCase));

            var second = await gw.BuildSoftBookingMatrixAsync(req);
            Assert.Equal("DATAFORSEO_GOOGLE_HOTELS", second.ProviderUsed);
            Assert.Equal(1, handler.CallCount); // Strictly served from 24h DistributedCache!
            Assert.Equal(0, second.OutboundHttpCallCount);
            Assert.Equal(1, second.CacheHitCount);
        }

        [Fact]
        public async Task DataForSeoProvider_On40104ErrorOrTimeout_FallsBackGracefullyToMasterData_WithWarningBanner()
        {
            await using var db = CreateInMemoryDb();
            db.Hotels.Add(new Hotel { Name = "Fallback Vienna Plaza 4*", Location = "Vienna", StarRating = 4, DoubleRoomRate = 112m, DoubleRate = 112m, TripleRoomRate = 0m });
            await db.SaveChangesAsync();

            var vault = new ItineraryHotelProviderSettingsService(db, new EphemeralDataProtectionProvider(), EmptyConfig());
            await vault.SaveAsync(new UpdateItineraryHotelProviderRequest
            {
                ActiveProvider = ItineraryHotelProviderSettingsService.ProviderDataForSeo,
                ApiLogin = "dfs-pending@uno-dmc.cz",
                ApiSecret = "dfs-secret-pending",
                BaseUrl = "https://api.dataforseo.com"
            }, "admin@uno-dmc.cz", "Administrator");

            const string error40104Json = """
            {
              "status_code": 40104,
              "status_message": "Account verification required before live Google Hotels queries.",
              "tasks": []
            }
            """;

            var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(error40104Json, Encoding.UTF8, "application/json")
            });
            var master = new MasterDataHotelPriceProvider(db);
            var dfs = new DataForSeoGoogleHotelsProvider(new HttpClient(handler), CreateMemoryDistributedCache(), vault, master);
            var gw = new RateHawkSoftBookingGateway(db, CreateMemoryDistributedCache(), vault, master, dfs);

            var res = await gw.BuildSoftBookingMatrixAsync(new SoftBookingMatrixRequest
            {
                TotalPax = 36,
                UseExistingMasterDataHotelsOnly = false,
                Stops = new List<SoftBookingCityStopRequest>
                {
                    new() { City = "Vienna", CountryCode = "AT", Nights = 2 }
                }
            });

            Assert.Equal("MASTER_DATA_ONLY", res.ProviderUsed);
            Assert.False(string.IsNullOrWhiteSpace(res.FallbackWarning));
            Assert.Contains("40104", res.FallbackWarning);
            Assert.Equal(6, res.MatrixTiers.Count);
        }

        [Theory]
        [InlineData("Viewer", 403)]
        [InlineData("Accountant", 403)]
        [InlineData("Guide", 403)]
        [InlineData("Manager", 403)]
        [InlineData("Administrator", 200)]
        public async Task VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(string role, int expectedStatus)
        {
            await using var db = CreateInMemoryDb();
            var vault = new ItineraryHotelProviderSettingsService(db, new EphemeralDataProtectionProvider(), EmptyConfig());
            const string rawSecret = "UltraSecretDataForSeoKey-9911";

            await vault.SaveAsync(new UpdateItineraryHotelProviderRequest
            {
                ActiveProvider = ItineraryHotelProviderSettingsService.ProviderDataForSeo,
                ApiLogin = "vault@uno-dmc.cz",
                ApiSecret = rawSecret
            }, "admin@uno-dmc.cz", "Administrator");

            // Secret is encrypted at rest and never exposed in AuditLogs or DB SecretMask
            var dbRow = await db.IntegrationProviderSettings.AsNoTracking().FirstAsync();
            Assert.NotNull(dbRow.EncryptedApiSecret);
            Assert.NotEqual(rawSecret, dbRow.EncryptedApiSecret);
            Assert.DoesNotContain(rawSecret, dbRow.EncryptedApiSecret);
            Assert.Equal("••••••••9911", dbRow.SecretMask);

            var logs = await db.AuditLogs.AsNoTracking().ToListAsync();
            Assert.DoesNotContain(logs, l => (l.Summary ?? string.Empty).Contains(rawSecret, StringComparison.Ordinal));

            var controller = new IntegrationSettingsController(vault)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            controller.HttpContext.Request.Headers["X-User-Role"] = role;
            controller.HttpContext.Request.Headers["X-User-Email"] = $"{role.ToLowerInvariant()}@uno-dmc.cz";

            var result = await controller.Get(CancellationToken.None);
            if (expectedStatus == 403)
            {
                var obj = Assert.IsType<ObjectResult>(result);
                Assert.Equal(403, obj.StatusCode);
            }
            else
            {
                var ok = Assert.IsType<OkObjectResult>(result);
                var dto = Assert.IsType<ItineraryHotelProviderSettingsDto>(ok.Value);
                Assert.Equal("••••••••9911", dto.SecretMask);
                Assert.True(dto.HasSecret);
            }
        }
    }
}
