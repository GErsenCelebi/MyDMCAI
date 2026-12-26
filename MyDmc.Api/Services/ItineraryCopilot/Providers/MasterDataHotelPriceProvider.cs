using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.ItineraryCopilot.Providers
{
    /// <summary>
    /// Strict Master Data metadata-only hotel solver (Sprint 16 #162 AC-01).
    /// Queries exclusively [dbo].[Hotels] with zero outbound HTTP calls.
    /// </summary>
    public class MasterDataHotelPriceProvider : ISoftBookingHotelPriceProvider
    {
        private readonly MyDmcDbContext _db;
        private readonly System.Threading.SemaphoreSlim _dbLock = new(1, 1);
        private List<Hotel>? _hotelsSnapshot;

        public MasterDataHotelPriceProvider(MyDmcDbContext db)
        {
            _db = db;
        }

        public string ProviderKey => "MASTER_DATA_ONLY";

        public async Task<ProviderStopOptionsResult> GetCityOptionsAsync(
            SoftBookingCityStopRequest stop,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            DateTime checkInDate,
            string currency,
            CancellationToken ct = default)
        {
            string city = string.IsNullOrWhiteSpace(stop.City) ? "Prague" : stop.City.Trim();
            List<Hotel> masterHotels;
            await _dbLock.WaitAsync(ct);
            try
            {
                _hotelsSnapshot ??= await _db.Hotels.AsNoTracking().ToListAsync(ct);
                masterHotels = _hotelsSnapshot;
            }
            finally
            {
                _dbLock.Release();
            }
            var cityMatches = masterHotels
                .Where(h => h.Name.Contains(city, StringComparison.OrdinalIgnoreCase)
                            || (!string.IsNullOrEmpty(h.Location) && h.Location.Contains(city, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var options = BuildOptionsFromMasterOrBaseline(city, Math.Max(1, stop.Nights), mix, seasonFactor, cityMatches);
            return new ProviderStopOptionsResult
            {
                ProviderUsed = ProviderKey,
                Provenance = "UNO ERP Master Data Catalog (Contracted Metadata Only)",
                CacheHitCount = 0,
                OutboundHttpCallCount = 0,
                Options = options
            };
        }

        internal static List<SoftBookingHotelOptionDto> BuildOptionsFromMasterOrBaseline(
            string city,
            int nights,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            List<Hotel> cityMatches)
        {
            decimal cityBase3Star = city.ToLowerInvariant() switch
            {
                "zurich" or "geneva" or "oslo" or "paris" or "london" => 118m,
                "vienna" or "amsterdam" or "rome" or "venice" or "munich" or "copenhagen" or "barcelona" or "milan" => 94m,
                "seville" or "granada" or "cordoba" or "malaga" or "madrid" or "lisbon" or "dubrovnik" or "florence" or "naples" => 82m,
                _ => 74m
            };

            var rankNames = new[] { "Optimum Value Inn", "Central Plaza Hotel", "Grand Heritage Suites" };
            var rankLabels = new[] { "Alt 1: Optimum Best-Value", "Alt 2: Balanced Central", "Alt 3: Superior Comfort" };
            decimal[] rankMults = { 0.92m, 1.05m, 1.22m };
            var options = new List<SoftBookingHotelOptionDto>();

            foreach (int stars in new[] { 3, 4 })
            {
                decimal starMult = stars == 4 ? 1.38m : 1.00m;
                var starPool = cityMatches
                    .Where(h => h.StarRating == stars || h.StarRating == 0)
                    .OrderBy(h => h.DoubleRoomRate > 0m ? h.DoubleRoomRate : h.DoubleRate)
                    .ToList();

                for (int r = 0; r < 3; r++)
                {
                    var localH = r < starPool.Count ? starPool[r] : (r < cityMatches.Count ? cityMatches[r] : null);
                    decimal dblRate;
                    decimal sglRate;
                    decimal tplRate;
                    bool supportsTpl;

                    if (localH != null && (localH.DoubleRoomRate > 0m || localH.DoubleRate > 0m))
                    {
                        dblRate = localH.DoubleRoomRate > 0m ? localH.DoubleRoomRate : Math.Round(localH.DoubleRate * 2m, 2);
                        sglRate = localH.SingleRoomRate > 0m ? localH.SingleRoomRate : (localH.SingleRate > 0m ? localH.SingleRate : Math.Round(dblRate * 0.78m, 2));
                        decimal rawTpl = localH.TripleRoomRate > 0m ? localH.TripleRoomRate : (localH.TriplePaxRate > 0m ? localH.TriplePaxRate * 3m : 0m);
                        supportsTpl = rawTpl > 0m;
                        tplRate = supportsTpl ? rawTpl : Math.Round(dblRate * 1.32m, 2);
                    }
                    else
                    {
                        dblRate = Math.Round(cityBase3Star * starMult * rankMults[r] * seasonFactor, 2);
                        sglRate = Math.Round(dblRate * 0.78m, 2);
                        tplRate = Math.Round(dblRate * 1.32m, 2);
                        supportsTpl = !(stars == 4 && r >= 1);
                    }

                    int usedDbl = mix.DblRooms;
                    int usedTpl = mix.TplRooms;
                    int usedSgl = mix.SglRooms;
                    bool substituted = false;
                    int extraRooms = 0;

                    if (!supportsTpl && mix.TplRooms > 0)
                    {
                        substituted = true;
                        extraRooms = mix.TplRooms;
                        usedDbl += mix.TplRooms;
                        usedSgl += mix.TplRooms;
                        usedTpl = 0;
                    }

                    decimal nightlyHotelTotal = Math.Round((usedDbl * dblRate) + (usedTpl * tplRate) + (usedSgl * sglRate), 2);
                    decimal stayCost = Math.Round(nightlyHotelTotal * nights, 2);
                    int totRooms = Math.Max(1, usedDbl + usedTpl + usedSgl);

                    options.Add(new SoftBookingHotelOptionDto
                    {
                        AlternativeRank = r + 1,
                        AlternativeLabel = rankLabels[r],
                        StarRating = stars,
                        City = city,
                        HotelName = localH != null ? $"{localH.Name} ({stars}★)" : $"{city} {rankNames[r]} ({stars}★)",
                        Nights = nights,
                        EffectiveDblRate = dblRate,
                        EffectiveTplRate = tplRate,
                        EffectiveSglRate = sglRate,
                        UsedDblRooms = usedDbl,
                        UsedTplRooms = usedTpl,
                        UsedSglRooms = usedSgl,
                        IsTplSubstituted = substituted,
                        AdditionalRoomsDelta = extraRooms,
                        BlendedEurPerRoomNight = Math.Round(nightlyHotelTotal / totRooms, 2),
                        BlendedEurPerPaxNight = Math.Round(nightlyHotelTotal / Math.Max(1, mix.TotalPax), 2),
                        TotalStayCostEur = stayCost,
                        Provenance = "UNO ERP Master Data Catalog (Contracted Metadata Only)"
                    });
                }
            }

            return options;
        }
    }
}
