using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public class TourService : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;
        public string? CustomFieldsJson { get; set; }

        public int Id { get; set; }
        public int TourId { get; set; }
        public int ServiceCategoryId { get; set; }
        public string Description { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public int? AdultCount { get; set; }
        public int? ChildCount { get; set; }
        public int? InfantCount { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        // Flight details
        public DateTime? ServiceDate { get; set; }
        public DateTime? ServiceEndDate { get; set; }
        public string? FlightNo { get; set; }
        public string? FromAirport { get; set; }
        public string? ToAirport { get; set; }

        // Optional master data FKs
        public int? HotelId { get; set; }
        public int? DriverId { get; set; }
        public int? GuideId { get; set; }
        public int? ExcursionId { get; set; }
        public int? TransportCompanyId { get; set; }
        
        // Excursion package and supplier tracking FKs
        public int? ExcursionPackageId { get; set; }
        public int? VendorId { get; set; }

        // Hotel-specific room allocation
        public string? RoomType { get; set; }
        public int? RoomCount { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? TotalNights { get; set; }

        // Additional Room Types & Rates
        public int? DblEbCount { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? DblEbRate { get; set; }

        // Staff Accommodation: Guide
        public bool? IncludeGuideRoom { get; set; }
        public DateTime? GuideStartDate { get; set; }
        public DateTime? GuideEndDate { get; set; }
        public int? GuideNights { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? GuideRate { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? GuideTotal { get; set; }

        // Staff Accommodation: Driver
        public bool? IncludeDriverRoom { get; set; }
        public DateTime? DriverStartDate { get; set; }
        public DateTime? DriverEndDate { get; set; }
        public int? DriverNights { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? DriverRate { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal? DriverTotal { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? DiscountAmount { get; set; }
        public string? DiscountNotes { get; set; }
        public string? PricingBasis { get; set; }

        public bool? IsRevenue { get; set; }
        public string? SourceType { get; set; } = "ManualEntry";

        // Sprint 15 (#63 / #158): RateHawk Live Hard-Booking & AP Reconciliation Telemetry
        [MaxLength(120)]
        public string? ExternalBookingReference { get; set; }
        [MaxLength(120)]
        public string? PartnerOrderId { get; set; }
        [MaxLength(40)]
        public string? RateHawkStatus { get; set; }
        public DateTime? FreeCancellationDeadlineUtc { get; set; }
        [MaxLength(500)]
        public string? VoucherUrl { get; set; }
        public int? LinkedApMilestoneId { get; set; }
        public bool IsHardBooked { get; set; }

        // Sprint M11 (#69/#70 — Track A): Carry persistent supplier hotel IDs from Manual Itinerary to Tour Service
        public long? RateHawkHid { get; set; }
        [MaxLength(120)]
        public string? DataForSeoHotelId { get; set; }

        // Sprint M12 (#80/#88): Line-level financial closure, attribution, Paid flag & canonical Day/Night slot
        [MaxLength(20)]
        public string FinancialCloseStatus { get; set; } = "Open"; // Open | Done | Waived
        [MaxLength(30)]
        public string? DoneMethod { get; set; } // Manual | CashflowAutoSettled | InvoiceAutoLinked | Waived
        public int? MarkedDoneByUserId { get; set; }
        [MaxLength(150)]
        public string? MarkedDoneByName { get; set; }
        [MaxLength(80)]
        public string? MarkedDoneByRole { get; set; }
        public DateTime? MarkedDoneAtUtc { get; set; }
        [MaxLength(500)]
        public string? DoneNotes { get; set; }
        public int? LinkedInvoiceId { get; set; }
        public bool IsPaid { get; set; } = false;
        [MaxLength(16)]
        public string? TimeOfDay { get; set; } // Day | Night | null

        [System.Text.Json.Serialization.JsonIgnore]
        public Tour? Tour { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public ServiceCategory? ServiceCategory { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public Vendor? Vendor { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public ExcursionPackage? ExcursionPackage { get; set; }
    }
}
