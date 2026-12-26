using System;
using System.Collections.Generic;

namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    /// <summary>One overnight stay block in a single city (consecutive nights in the same hotel).</summary>
    public class ItineraryStayLeg
    {
        public int Order { get; set; }
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public string Country { get; set; } = string.Empty;
        public int Nights { get; set; }
        public DateTime? CheckIn { get; set; }
        public DateTime? CheckOut { get; set; }
        public string? AreaHint { get; set; }          // e.g. "near Santa Maria Novella"
        public bool IsTransitOnly { get; set; }         // 0-night day visit / pass-through
        public double Latitude { get; set; }
        public double Longitude { get; set; }
    }

    public class ItineraryRoomMix
    {
        public int DblRooms { get; set; }
        public int TplRooms { get; set; }
        public int SglRooms { get; set; }
        public int TotalRooms => DblRooms + TplRooms + SglRooms;
        public int CapacityPax => (DblRooms * 2) + (TplRooms * 3) + SglRooms;
        public string Source { get; set; } = "Default"; // Document | Prompt | Statistical
    }

    /// <summary>Structured brief extracted from a prompt, an RFP document or a saved ProjectItinerary.</summary>
    public class ItineraryBrief
    {
        public string Title { get; set; } = string.Empty;
        public string? SourceFile { get; set; }
        public string? SourceItineraryCode { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int TotalNights { get; set; }
        public int TotalPax { get; set; }
        public ItineraryRoomMix RoomMix { get; set; } = new();
        public List<int> StarPreferences { get; set; } = new() { 3, 4 };
        public string MealPlan { get; set; } = "breakfast";
        public List<ItineraryStayLeg> Legs { get; set; } = new();
        public List<string> DayTripCities { get; set; } = new();
        public List<string> UnrecognizedPlaces { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public string ExtractionMethod { get; set; } = "Deterministic";
        public double Confidence { get; set; }
        public string RouteLabel => string.Join(" → ", Legs.ConvertAll(l => l.IsTransitOnly ? $"({l.City})" : $"{l.City} {l.Nights}N"));
    }

    /// <summary>Machine-readable hotel stay request produced for every overnight leg and star category.</summary>
    public class HotelStayRequest
    {
        public string RequestId { get; set; } = string.Empty;
        public int LegOrder { get; set; }
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public DateTime CheckIn { get; set; }
        public DateTime CheckOut { get; set; }
        public int Nights { get; set; }
        public int StarRating { get; set; }
        public int DblRooms { get; set; }
        public int TplRooms { get; set; }
        public int SglRooms { get; set; }
        public int TotalPax { get; set; }
        public string MealPlan { get; set; } = "breakfast";
        public string Currency { get; set; } = "EUR";
        public string? AreaHint { get; set; }
        public double CityCenterLat { get; set; }
        public double CityCenterLon { get; set; }
    }

    /// <summary>A hotel candidate as returned by a price provider (one room for 2 adults, per night).</summary>
    public class HotelPriceCandidate
    {
        public string HotelName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public int StarRating { get; set; }
        public decimal NightlyRateDouble { get; set; }      // € per room per night (2 adults)
        public decimal? NightlyRateSingle { get; set; }
        public decimal? NightlyRateTriple { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public double? DistanceToCenterKm { get; set; }
        public double? GuestRating { get; set; }
        public int? ReviewCount { get; set; }
        public string? Address { get; set; }
        public string? Link { get; set; }
        public string? ProviderHotelId { get; set; }
        public string Provider { get; set; } = string.Empty;  // SerpApi-GoogleHotels | DataForSEO-GoogleHotels | MasterData | Estimate
        public bool IsEstimate { get; set; }
        public bool RoomTypeRatesEstimated { get; set; }
    }

    public class SoftBookingHotelChoice
    {
        public int AlternativeRank { get; set; }
        public string AlternativeLabel { get; set; } = string.Empty;
        public HotelStayRequest Request { get; set; } = new();
        public HotelPriceCandidate Hotel { get; set; } = new();
        public decimal DblRate { get; set; }
        public decimal TplRate { get; set; }
        public decimal SglRate { get; set; }
        public decimal NightlyTotal { get; set; }
        public decimal StayTotal { get; set; }
    }

    public class SoftBookingPackageTier
    {
        public string TierKey { get; set; } = string.Empty;
        public int StarRating { get; set; }
        public int AlternativeRank { get; set; }
        public string AlternativeLabel { get; set; } = string.Empty;
        public decimal TotalHotelCostEur { get; set; }
        public decimal HotelCostPerPaxEur { get; set; }
        public decimal BlendedEurPerRoomNight { get; set; }
        public decimal BlendedEurPerPaxNight { get; set; }
        public decimal SuggestedSellPerPaxEur { get; set; }
        public bool ContainsEstimates { get; set; }
        public List<SoftBookingHotelChoice> CityHotels { get; set; } = new();
    }

    public class SoftBookingQuoteResult
    {
        public ItineraryBrief Brief { get; set; } = new();
        public List<HotelStayRequest> HotelRequests { get; set; } = new();
        public List<SoftBookingPackageTier> Tiers { get; set; } = new();
        public string PrimaryProvider { get; set; } = string.Empty;
        public bool LiveProviderConfigured { get; set; }
        public bool AnyEstimates { get; set; }
        public decimal TargetMarginPct { get; set; } = 20m;
        public List<string> ProviderMessages { get; set; } = new();
        public DateTime QuotedAtUtc { get; set; } = DateTime.UtcNow;
        public bool ZeroBookingCalls { get; set; } = true;
        public int ElapsedMs { get; set; }
        public string Markdown { get; set; } = string.Empty;
        public int? SavedItineraryId { get; set; }
        public string? SavedItineraryCode { get; set; }
    }
}
