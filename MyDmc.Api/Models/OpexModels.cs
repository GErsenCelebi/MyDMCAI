using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public class OpexCategory : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(40)]
        public string Code { get; set; } = string.Empty;

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        public bool IsPayrollConfidential { get; set; } = false;

        [MaxLength(10)]
        public string DefaultCurrency { get; set; } = "EUR";

        public bool IsActive { get; set; } = true;
    }

    public class OpexRecurringTemplate : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int CategoryId { get; set; }

        [Required, MaxLength(150)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(150)]
        public string PayeeName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [MaxLength(20)]
        public string Frequency { get; set; } = "Monthly"; // Monthly | Quarterly | Annual

        public int DueDayOfMonth { get; set; } = 5;

        public int? PreferredTreasuryAccountId { get; set; }

        public bool IsPayrollConfidential { get; set; } = false;

        public bool IsActive { get; set; } = true;

        public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;

        public DateTime? EndDate { get; set; }
    }

    public class OpexExpenseItem : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int CategoryId { get; set; }

        public int? RecurringTemplateId { get; set; }

        [Required, MaxLength(7)]
        public string PeriodMonth { get; set; } = DateTime.UtcNow.ToString("yyyy-MM");

        [Required, MaxLength(160)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(160)]
        public string PayeeName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [Column(TypeName = "decimal(18,6)")]
        public decimal ExchangeRateToEur { get; set; } = 1.000000m;

        public DateTime DueDate { get; set; } = DateTime.UtcNow.Date;

        public bool IsPaid { get; set; } = false;

        public DateTime? PaidAtUtc { get; set; }

        public int? TreasuryTransactionId { get; set; }

        public bool IsPayrollConfidential { get; set; } = false;

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public OpexCategory? Category { get; set; }
    }
}
