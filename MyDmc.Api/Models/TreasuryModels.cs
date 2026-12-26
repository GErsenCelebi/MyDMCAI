using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public enum TreasuryAccountType
    {
        BankAccount = 1,
        PhysicalSafe = 2,
        PosClearing = 3
    }

    public enum TreasuryTransactionDirection
    {
        Inflow = 1,
        Outflow = 2,
        InternalTransfer = 3
    }

    public enum TreasuryReconciliationState
    {
        Unmatched = 0,
        AutoMatched = 1,
        ManuallyAllocated = 2,
        Ignored = 3
    }

    public class TreasuryAccount : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(40)]
        public string Code { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public TreasuryAccountType AccountType { get; set; } = TreasuryAccountType.BankAccount;

        [Required, MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [MaxLength(120)]
        public string? BankName { get; set; }

        [MaxLength(64)]
        public string? Iban { get; set; }

        [MaxLength(24)]
        public string? SwiftBic { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal OpeningBalance { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal CurrentBalance { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal MinimumBufferThreshold { get; set; } = 0m;

        public bool AllowOverdraft { get; set; } = true;

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public class BankImportBatch : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TreasuryAccountId { get; set; }

        [Required, MaxLength(200)]
        public string FileName { get; set; } = string.Empty;

        [MaxLength(20)]
        public string Format { get; set; } = "CSV"; // CSV | ABO_GPC

        public int TotalRows { get; set; }
        public int ImportedRows { get; set; }
        public int SkippedDuplicates { get; set; }

        [MaxLength(255)]
        public string ImportedBy { get; set; } = "Accountant";

        public DateTime ImportedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public class TreasuryTransaction : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TreasuryAccountId { get; set; }

        public DateTime TransactionDate { get; set; } = DateTime.UtcNow;

        public TreasuryTransactionDirection Direction { get; set; } = TreasuryTransactionDirection.Inflow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        [Column(TypeName = "decimal(18,6)")]
        public decimal ExchangeRateToEur { get; set; } = 1.000000m;

        [Column(TypeName = "decimal(18,4)")]
        public decimal ExchangeRateToCzk { get; set; } = 25.0000m;

        [MaxLength(200)]
        public string CounterpartyName { get; set; } = string.Empty;

        [MaxLength(64)]
        public string? UnifiedCounterpartyKey { get; set; }

        [MaxLength(40)]
        public string? VariableSymbol { get; set; }

        [MaxLength(128)]
        public string? ExternalTransactionHash { get; set; }

        public TreasuryReconciliationState ReconciliationState { get; set; } = TreasuryReconciliationState.Unmatched;

        public int? LinkedTourId { get; set; }
        public int? LinkedProjectId { get; set; }
        public int? LinkedOpexId { get; set; }
        public int? BankImportBatchId { get; set; }
        public int? SuggestedMilestoneId { get; set; }
        public int? SuggestedInvoiceId { get; set; }

        [MaxLength(40)]
        public string? InternalVoucherNo { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [MaxLength(255)]
        public string CreatedBy { get; set; } = "Accountant";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public TreasuryAccount? TreasuryAccount { get; set; }
    }

    public class GuideCashHandover : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }

        public int? GuideId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal GrossCashEur { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal GuideCommissionEur { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ExpectedNetHandoverEur { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ActualReceivedEur { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal VarianceEur { get; set; }

        public int TargetSafeAccountId { get; set; }

        public int? TreasuryTransactionId { get; set; }

        [MaxLength(500)]
        public string? DiscrepancyNotes { get; set; }

        [MaxLength(30)]
        public string Status { get; set; } = "Settled"; // InCustody | Settled

        [MaxLength(255)]
        public string ConfirmedBy { get; set; } = "Accountant";

        public DateTime ConfirmedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
