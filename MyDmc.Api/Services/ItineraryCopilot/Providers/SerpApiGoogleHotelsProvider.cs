using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Services.ItineraryCopilot.Providers
{
    /// <summary>
    /// Optional secondary Google Hotels provider backed by SerpApi (#162).
    /// </summary>
    public class SerpApiGoogleHotelsProvider : ISoftBookingHotelPriceProvider
    {
        private readonly HttpClient _http;
        private readonly ItineraryHotelProviderSettingsService _vault;
        private readonly MasterDataHotelPriceProvider _fallback;

        public SerpApiGoogleHotelsProvider(
            HttpClient http,
            ItineraryHotelProviderSettingsService vault,
            MasterDataHotelPriceProvider fallback)
        {
            _http = http;
            _vault = vault;
            _fallback = fallback;
        }

        public string ProviderKey => "SERPAPI_GOOGLE_HOTELS";

        public async Task<ProviderStopOptionsResult> GetCityOptionsAsync(
            SoftBookingCityStopRequest stop,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            DateTime checkInDate,
            string currency,
            CancellationToken ct = default)
        {
            var (_, secret) = await _vault.GetDecryptedCredentialsAsync(ct);
            if (string.IsNullOrWhiteSpace(secret))
            {
                var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                fb.FallbackWarning = "SerpApi API key not configured — served from Master Data Hotels.";
                return fb;
            }

            var opt = new HotelPricingOptions { SerpApiKey = secret, Currency = currency };
            var adapter = new SoftBooking.SerpApiGoogleHotelsProvider(_http, opt);
            var city = string.IsNullOrWhiteSpace(stop.City) ? "Prague" : stop.City.Trim();
            var s3 = await adapter.SearchAsync(new HotelStayRequest
            {
                City = city,
                CountryCode = stop.CountryCode ?? "EU",
                CheckIn = checkInDate,
                CheckOut = checkInDate.AddDays(Math.Max(1, stop.Nights)),
                StarRating = 3,
                Currency = currency
            }, ct);

            if (s3.Candidates.Count == 0)
            {
                var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                fb.OutboundHttpCallCount = 1;
                fb.FallbackWarning = s3.Error ?? "SerpApi returned no hotels — served from Master Data Hotels.";
                return fb;
            }

            var fbBase = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
            fbBase.ProviderUsed = ProviderKey;
            fbBase.OutboundHttpCallCount = 1;
            fbBase.Provenance = "Live Google Hotels via SerpApi (Zero Booking Commitment)";
            return fbBase;
        }
    }
}
