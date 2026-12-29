using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models.Finance
{
    /// <summary>
    /// Sprint M12 (#81): 1:1, 1:N, N:1 join linking uploaded Invoices to TourService expense/revenue lines.
    /// </summary>
    [Table("TourServiceInvoiceLinks")]
    public class TourServiceInvoiceLink : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }

        public int TourServiceId { get; set; }

        public int InvoiceId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal AllocatedAmount { get; set; }

        /// <summary>Manual | AliasMemory | VendorHeuristic | AiSemantic</summary>
        [Required, MaxLength(30)]
        public string MatchMethod { get; set; } = "Manual";

        [Column(TypeName = "decimal(5,4)")]
        public decimal ConfidenceScore { get; set; } = 1.0000m;

        public int? LinkedByUserId { get; set; }

        [MaxLength(150)]
        public string? LinkedByName { get; set; }

        public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Sprint M12 (#81): Tenant-isolated self-learning Supplier -> Service alias memory (Tier-2 deterministic matching, 0 AI tokens).
    /// </summary>
    [Table("Finance_InvoiceServiceAliases")]
    public class FinanceInvoiceServiceAlias : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string NormalizedSupplierName { get; set; } = string.Empty;

        [MaxLength(60)]
        public string? SupplierVatId { get; set; }

        [MaxLength(200)]
        public string? NormalizedInvoiceKeyword { get; set; }

        [Required, MaxLength(200)]
        public string TargetServiceKeyword { get; set; } = string.Empty;

        public int? TargetServiceCategoryId { get; set; }

        public int? DefaultVendorId { get; set; }

        public int HitCount { get; set; } = 1;

        [Column(TypeName = "decimal(5,4)")]
        public decimal ConfidenceWeight { get; set; } = 0.9000m;

        public int? LearnedFromUserId { get; set; }

        public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
