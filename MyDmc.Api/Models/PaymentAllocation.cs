using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public class PaymentAllocation : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int? ProjectId { get; set; }

        public int? TourId { get; set; }

        public int? CashflowMilestoneId { get; set; }

        public int? SourceUmbrellaMilestoneId { get; set; }

        public int? InvoiceId { get; set; }

        public int? TreasuryTransactionId { get; set; }

        public CashflowDirection Direction { get; set; } = CashflowDirection.Inflow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal AllocatedAmount { get; set; }

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [Column(TypeName = "decimal(18,6)")]
        public decimal ExchangeRateToEur { get; set; } = 1.000000m;

        public DateTime AllocatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(40)]
        public string PaymentMethod { get; set; } = "Bank Transfer";

        [MaxLength(100)]
        public string? ReferenceNo { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(255)]
        public string CreatedBy { get; set; } = "Accountant";

        [JsonIgnore]
        public CashflowMilestone? CashflowMilestone { get; set; }

        [JsonIgnore]
        public Invoice? Invoice { get; set; }
    }
}
