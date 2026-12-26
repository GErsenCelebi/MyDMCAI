using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Services.Platform;

namespace MyDmc.Api.Services.Workflows
{
    public sealed record ServicePriceCalculationResult(
        string CategoryCode,
        string Label,
        string PricingFormula,
        decimal TotalAmount,
        bool IncludeGuideRoom,
        bool IncludeDriverRoom,
        string VatBucket,
        string GlAccount,
        string VoucherTemplate);

    public sealed record ItineraryRulePreviewResult(
        int Pax,
        int Nights,
        int StarTier,
        int DblRooms,
        int SglRooms,
        int TplRooms,
        string RecommendedVehicle,
        decimal VehicleDailyRateEur,
        int FreeTourLeaders,
        decimal MarginFloorPct,
        IReadOnlyList<string> Corridors,
        IReadOnlyList<string> SourcingWaterfall);

    public interface IServiceMapPricingEngine
    {
        Task<ServicePriceCalculationResult> CalculateServicePriceAsync(
            int tenantId, string categoryCode, int pax, int rooms, int nights, int days, decimal unitRate, CancellationToken ct = default);
    }

    public interface IItineraryWorkflowEngine
    {
        Task<ItineraryRulePreviewResult> PreviewItineraryRulesAsync(
            int tenantId, int pax, int nights, int starTier = 4, CancellationToken ct = default);
    }

    public class ServiceMapAndItineraryEngine : IServiceMapPricingEngine, IItineraryWorkflowEngine
    {
        private readonly ITenantConfigurationComposer _composer;

        public ServiceMapAndItineraryEngine(ITenantConfigurationComposer composer)
        {
            _composer = composer;
        }

        public async Task<ServicePriceCalculationResult> CalculateServicePriceAsync(
            int tenantId, string categoryCode, int pax, int rooms, int nights, int days, decimal unitRate, CancellationToken ct = default)
        {
            var cfg = await _composer.GetEffectiveConfigAsync(tenantId, "ServiceMap", ct);
            using var doc = JsonDocument.Parse(cfg.EffectiveJson);

            string label = categoryCode;
            string formula = "PER_PAX";
            bool guideRoom = false;
            bool driverRoom = false;
            string vatBucket = "STANDARD";
            string glAccount = "518900";
            string voucher = "none";

            if (doc.RootElement.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in cats.EnumerateArray())
                {
                    var code = c.TryGetProperty("code", out var cp) ? cp.GetString() : null;
                    if (!string.Equals(code, categoryCode, StringComparison.OrdinalIgnoreCase)) continue;
                    label = c.TryGetProperty("label", out var lp) ? (lp.GetString() ?? code!) : code!;
                    formula = c.TryGetProperty("pricingFormula", out var fp) ? (fp.GetString() ?? "PER_PAX") : "PER_PAX";
                    guideRoom = c.TryGetProperty("includeGuideRoom", out var grp) && grp.GetBoolean();
                    driverRoom = c.TryGetProperty("includeDriverRoom", out var drp) && drp.GetBoolean();
                    vatBucket = c.TryGetProperty("vatBucket", out var vp) ? (vp.GetString() ?? "STANDARD") : "STANDARD";
                    glAccount = c.TryGetProperty("glAccount", out var gp) ? (gp.GetString() ?? "518900") : "518900";
                    voucher = c.TryGetProperty("voucherTemplate", out var tp) ? (tp.GetString() ?? "none") : "none";
                    break;
                }
            }

            decimal total = formula.ToUpperInvariant() switch
            {
                "PER_ROOM_NIGHT" => Math.Max(0, rooms) * Math.Max(1, nights) * unitRate,
                "PER_PAX_NIGHT" => Math.Max(0, pax) * Math.Max(1, nights) * unitRate,
                "PER_DAY" => Math.Max(1, days) * unitRate,
                "FLAT_GROUP" => unitRate,
                _ => Math.Max(0, pax) * unitRate
            };

            return new ServicePriceCalculationResult(
                categoryCode.ToUpperInvariant(), label, formula, Math.Round(total, 2),
                guideRoom, driverRoom, vatBucket, glAccount, voucher);
        }

        public async Task<ItineraryRulePreviewResult> PreviewItineraryRulesAsync(
            int tenantId, int pax, int nights, int starTier = 4, CancellationToken ct = default)
        {
            var cfg = await _composer.GetEffectiveConfigAsync(tenantId, "Itinerary", ct);
            using var doc = JsonDocument.Parse(cfg.EffectiveJson);
            var root = doc.RootElement;

            int dblPct = 70, sglPct = 15, tplPct = 15;
            if (root.TryGetProperty("roomMix", out var rm))
            {
                if (rm.TryGetProperty("dblPct", out var dp)) dblPct = dp.GetInt32();
                if (rm.TryGetProperty("sglPct", out var sp)) sglPct = sp.GetInt32();
                if (rm.TryGetProperty("tplPct", out var tp)) tplPct = tp.GetInt32();
            }

            int dblRooms = (int)Math.Ceiling((pax * (dblPct / 100.0)) / 2.0);
            int sglRooms = (int)Math.Ceiling(pax * (sglPct / 100.0));
            int tplRooms = (int)Math.Ceiling((pax * (tplPct / 100.0)) / 3.0);

            string vehicle = "Coach 50";
            decimal vehicleRate = 850m;
            if (root.TryGetProperty("vehicleBrackets", out var vb) && vb.ValueKind == JsonValueKind.Array)
            {
                foreach (var b in vb.EnumerateArray())
                {
                    int min = b.TryGetProperty("minPax", out var mn) ? mn.GetInt32() : 0;
                    int max = b.TryGetProperty("maxPax", out var mx) ? mx.GetInt32() : 999;
                    if (pax >= min && pax <= max)
                    {
                        vehicle = b.TryGetProperty("vehicle", out var vn) ? (vn.GetString() ?? vehicle) : vehicle;
                        vehicleRate = b.TryGetProperty("dailyRateEur", out var dr) ? dr.GetDecimal() : vehicleRate;
                        break;
                    }
                }
            }

            int ratio = root.TryGetProperty("freeTourLeaderRatio", out var ftl) ? ftl.GetInt32() : 25;
            int freeLeaders = ratio > 0 ? Math.Max(0, pax / ratio) : 0;

            decimal marginFloor = 18.0m;
            if (root.TryGetProperty("marginFloorsByStar", out var mf) &&
                mf.TryGetProperty(starTier.ToString(), out var mp))
            {
                marginFloor = mp.GetDecimal();
            }

            var corridors = new List<string>();
            if (root.TryGetProperty("corridors", out var cor) && cor.ValueKind == JsonValueKind.Array)
                corridors.AddRange(cor.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(s => !string.IsNullOrEmpty(s)));

            var waterfall = new List<string>();
            if (root.TryGetProperty("sourcingWaterfall", out var wf) && wf.ValueKind == JsonValueKind.Array)
                waterfall.AddRange(wf.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(s => !string.IsNullOrEmpty(s)));

            return new ItineraryRulePreviewResult(
                pax, nights, starTier, dblRooms, sglRooms, tplRooms,
                vehicle, vehicleRate, freeLeaders, marginFloor, corridors, waterfall);
        }
    }
}
