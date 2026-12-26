using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models.Platform
{
    [Table("Platform_TenantSubscriptions")]
    public class PlatformTenantSubscription : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(40)]
        public string PlanKey { get; set; } = "Growth";

        /// <summary>Stripe | B2BInvoice</summary>
        [Required, MaxLength(30)]
        public string BillingProvider { get; set; } = "B2BInvoice";

        /// <summary>Active | PastDue | Cancelled | Trialing</summary>
        [Required, MaxLength(30)]
        public string Status { get; set; } = "Active";

        [Column(TypeName = "decimal(18,2)")]
        public decimal MonthlyPriceEur { get; set; } = 399m;

        [MaxLength(120)]
        public string? ExternalCustomerId { get; set; }

        [MaxLength(120)]
        public string? ExternalSubscriptionId { get; set; }

        public DateTime CurrentPeriodStartUtc { get; set; } = DateTime.UtcNow;
        public DateTime CurrentPeriodEndUtc { get; set; } = DateTime.UtcNow.AddMonths(1);
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Platform_BillingWebhookEvents")]
    public class PlatformBillingWebhookEvent
    {
        [Key]
        public long Id { get; set; }

        [Required, MaxLength(120)]
        public string WebhookEventId { get; set; } = string.Empty;

        [Required, MaxLength(80)]
        public string EventType { get; set; } = string.Empty;

        public int? TargetTenantId { get; set; }

        [MaxLength(40)]
        public string Status { get; set; } = "Processed";

        public string PayloadJson { get; set; } = "{}";
        public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Platform_BillingInvoices")]
    public class PlatformBillingInvoice : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(60)]
        public string InvoiceNumber { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string PlanKey { get; set; } = "Growth";

        [Column(TypeName = "decimal(18,2)")]
        public decimal AmountEur { get; set; }

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [MaxLength(24)]
        public string Status { get; set; } = "Paid";

        public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
