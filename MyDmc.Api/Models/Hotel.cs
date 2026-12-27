using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class Hotel : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;
        public string? CustomFieldsJson { get; set; }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Location { get; set; } = string.Empty;
        public int StarRating { get; set; }
        
        // Contact Fields
        public string? ContactName { get; set; } = string.Empty;
        public string? ContactRole { get; set; } = string.Empty;
        public string? Email { get; set; } = string.Empty;
        public string? Phone { get; set; } = string.Empty;

        // Rate Fields
        public decimal SingleRoomRate { get; set; }
        public decimal SinglePaxRate { get; set; }
        public decimal DoubleRoomRate { get; set; }
        public decimal DoublePaxRate { get; set; }
        public decimal TwinRoomRate { get; set; }
        public decimal TwinPaxRate { get; set; }
        public decimal TripleRoomRate { get; set; }
        public decimal TriplePaxRate { get; set; }

        // 5th Room Type: Double + Extra Bed (DBL+EB)
        public decimal DblEbRoomRate { get; set; }
        public decimal DblEbPaxRate { get; set; }

        public string? PricingBasis { get; set; } = "Pax";

        // Backwards compatibility properties (Pax Rate) — do NOT clobber explicit Room/Pax rates on PUT/POST deserialization
        public decimal SingleRate 
        { 
            get => SinglePaxRate > 0 ? SinglePaxRate : SingleRoomRate; 
            set { if (SinglePaxRate == 0 && value > 0) SinglePaxRate = value; if (SingleRoomRate == 0 && value > 0) SingleRoomRate = value; } 
        }
        public decimal DoubleRate 
        { 
            get => DoublePaxRate > 0 ? DoublePaxRate : (DoubleRoomRate > 0 ? DoubleRoomRate / 2 : 0); 
            set { if (DoublePaxRate == 0 && value > 0) DoublePaxRate = value; if (DoubleRoomRate == 0 && value > 0) DoubleRoomRate = value * 2; } 
        }
        public decimal TwinRate 
        { 
            get => TwinPaxRate > 0 ? TwinPaxRate : (TwinRoomRate > 0 ? TwinRoomRate / 2 : 0); 
            set { if (TwinPaxRate == 0 && value > 0) TwinPaxRate = value; if (TwinRoomRate == 0 && value > 0) TwinRoomRate = value * 2; } 
        }
        public decimal TripleRate 
        { 
            get => TriplePaxRate > 0 ? TriplePaxRate : (TripleRoomRate > 0 ? TripleRoomRate / 3 : 0); 
            set { if (TriplePaxRate == 0 && value > 0) TriplePaxRate = value; if (TripleRoomRate == 0 && value > 0) TripleRoomRate = value * 3; } 
        }
        public decimal DblEbRate 
        { 
            get => DblEbPaxRate > 0 ? DblEbPaxRate : (DblEbRoomRate > 0 ? DblEbRoomRate / 2.5m : 0); 
            set { if (DblEbPaxRate == 0 && value > 0) DblEbPaxRate = value; if (DblEbRoomRate == 0 && value > 0) DblEbRoomRate = value * 2.5m; } 
        }

        // AP / Payment Plan Terms & Banking (Sprint 9 — Issue #138)
        public string DefaultCurrency { get; set; } = "EUR";
        public int PaymentTermsDays { get; set; } = 14;
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal DepositPct { get; set; } = 30.00m;
        public int DepositDueDaysBeforeArrival { get; set; } = 45;
        public int BalanceDueDaysBeforeArrival { get; set; } = 14;
        public int? DefaultPaymentPlanTemplateId { get; set; }
        public string? BankAccountIban { get; set; }
        public string? BankSwiftBic { get; set; }
        public string? VatNumber { get; set; }

        // Sprint M11 (#69 — Track A): Unified Metadata Hotel Supplier Sync (RH / DFS)
        [System.ComponentModel.DataAnnotations.MaxLength(30)]
        public string SupplierSource { get; set; } = "CONTRACTED";
        public bool HasDirectContract { get; set; } = true;
        public bool IsRateHawkSynced { get; set; } = false;
        public bool IsDataForSeoSynced { get; set; } = false;
        public long? RateHawkHid { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(180)]
        public string? RateHawkHotelSlug { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(120)]
        public string? DataForSeoHotelId { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(100)]
        public string? CityNormalized { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(10)]
        public string? CountryCode { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(60)]
        public string? RegionCode { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(4,2)")]
        public decimal? ReviewScore { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,2)")]
        public decimal? LastBenchmarkDblRateEur { get; set; }
        public DateTime? LastSupplierSyncAtUtc { get; set; }
    }
}
