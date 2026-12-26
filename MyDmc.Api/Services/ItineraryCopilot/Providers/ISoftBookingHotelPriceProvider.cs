using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Services.ItineraryCopilot;

namespace MyDmc.Api.Services.ItineraryCopilot.Providers
{
    public class ProviderStopOptionsResult
    {
        public string ProviderUsed { get; set; } = "MASTER_DATA_ONLY";
        public string Provenance { get; set; } = string.Empty;
        public string? FallbackWarning { get; set; }
        public int CacheHitCount { get; set; }
        public int OutboundHttpCallCount { get; set; }
        public List<SoftBookingHotelOptionDto> Options { get; set; } = new();
    }

    public class HotelDetailsLookupRequest
    {
        public string HotelIdentifier { get; set; } = string.Empty;
        public string HotelName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string? CountryCode { get; set; }
        public DateTime? CheckInDate { get; set; }
        public int Nights { get; set; } = 2;
    }

    public interface ISoftBookingHotelPriceProvider
    {
        string ProviderKey { get; }
        Task<ProviderStopOptionsResult> GetCityOptionsAsync(
            SoftBookingCityStopRequest stop,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            DateTime checkInDate,
            string currency,
            CancellationToken ct = default);
    }
}
