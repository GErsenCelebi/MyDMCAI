using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public enum InvoiceType
    {
        ClientSalesAR = 1,
        SupplierExpenseAP = 2,
        CashReceiptVoucher = 3,
        CashDisbursementVoucher = 4
    }

    public enum ReconciliationStatus
    {
        Pending = 0,
        MatchedClean = 1,
        DiscrepancyUnderGrace = 2,
        DiscrepancyFlagged = 3,
        Resolved = 4
    }

    public enum CashflowDirection
    {
        Inflow = 1,
        Outflow = 2
    }

    public enum InvoicePaymentStatus
    {
        Unpaid = 0,
        Partial = 1,
        Paid = 2,
        Overdue = 3
    }

    public enum MilestoneStatus
    {
        Pending = 0,
        PartiallySettled = 1,
        Settled = 2,
        Overdue = 3,
        Cancelled = 4
    }

    /// <summary>
    /// DDD Aggregate Root maintaining single-source-of-truth financial telemetry for each Tour (Issues #114, #116).
    /// Segregates OptionalExcursionRevenue strictly by PaymentMethod so physical Cash EUR matches POHODA PPD.
    /// </summary>
    public class TourFinancialLedger : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ContractedPackageRevenue { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal OptionalExcursionRevenue { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal CashExcursionRevenue { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal CreditCardExcursionRevenue { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal AgencyOfficeExcursionRevenue { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal NetCashHandover { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ContractedHotelCost { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ContractedTransportCost { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ContractedGuideCost { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ContractedEntranceCost { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal GuideCommissionsPayable { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalInvoicedClientAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalBilledSupplierAmount { get; set; }

        public bool IsAccountingSealed { get; set; }

        public DateTime LastCalculatedUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(120)]
        public string? LastTriggerReason { get; set; }

        [NotMapped]
        public decimal TotalGrossRevenue => Math.Round(ContractedPackageRevenue + OptionalExcursionRevenue, 2);

        [NotMapped]
        public decimal TotalDirectCosts => Math.Round(
            ContractedHotelCost + ContractedTransportCost + ContractedGuideCost + ContractedEntranceCost + GuideCommissionsPayable, 2);

        [NotMapped]
        public decimal GrossProfit => Math.Round(TotalGrossRevenue - TotalDirectCosts, 2);

        [NotMapped]
        public decimal ProfitMarginPct => TotalGrossRevenue > 0m
            ? Math.Round((GrossProfit / TotalGrossRevenue) * 100m, 2)
            : 0m;

        [NotMapped]
        public decimal CostVariance => Math.Round(
            TotalBilledSupplierAmount - (ContractedHotelCost + ContractedTransportCost + ContractedGuideCost + ContractedEntranceCost), 2);

        [JsonIgnore]
        public Tour? Tour { get; set; }
    }

    /// <summary>
    /// Strongly-typed invoice line linked to operational TourService for 1% variance reconciliation (Issue #115).
    /// Coexists additively alongside legacy Invoice.LinesJson.
    /// </summary>
    public class InvoiceLine : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int InvoiceId { get; set; }

        public int? TourServiceId { get; set; }

        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Quantity { get; set; } = 1m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal LineTotal { get; set; }

        [JsonIgnore]
        public Invoice? Invoice { get; set; }

        [JsonIgnore]
        public TourService? TourService { get; set; }
    }

    /// <summary>
    /// Tour liquidity schedule tracking expected Inflow (client deposits/balances) and Outflow (supplier prepayments) (Issue #115).
    /// </summary>
    public class CashflowMilestone : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int? TourId { get; set; }

        public int? ProjectId { get; set; }

        public CashflowDirection Direction { get; set; } = CashflowDirection.Inflow;

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? Counterparty { get; set; }

        [MaxLength(64)]
        public string? UnifiedCounterpartyKey { get; set; }

        [MaxLength(40)]
        public string? CounterpartyType { get; set; }

        public int? CounterpartyId { get; set; }

        [MaxLength(40)]
        public string MilestoneStage { get; set; } = "Custom"; // Deposit | Interim | FinalBalance | Prepayment | UmbrellaDeposit | Custom

        [MaxLength(40)]
        public string SourceType { get; set; } = "Manual"; // Manual | ArPaymentPlan | ApSchedule | UmbrellaDeposit | DepositDrawdown | RateHawkAp

        public int? LinkedInvoiceId { get; set; }

        public int? LinkedTourServiceId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal SettledAmount { get; set; } = 0m;

        [NotMapped]
        public decimal PlannedAmount
        {
            get => Amount;
            set => Amount = value;
        }

        [NotMapped]
        public decimal RemainingBalance => Math.Max(0m, Math.Round(Amount - SettledAmount, 2));

        [Column(TypeName = "decimal(5,2)")]
        public decimal ProbabilityWeightPct { get; set; } = 100.00m;

        public MilestoneStatus Status { get; set; } = MilestoneStatus.Pending;

        public int? InstallmentIndex { get; set; }

        [MaxLength(40)]
        public string? PaymentMethod { get; set; }

        [Column(TypeName = "decimal(18,6)")]
        public decimal ExchangeRateToEur { get; set; } = 1.000000m;

        [Column(TypeName = "decimal(18,4)")]
        public decimal ExchangeRateToCzk { get; set; } = 25.0000m;

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        public DateTime DueDate { get; set; } = DateTime.UtcNow;

        public bool IsSettled { get; set; }

        public DateTime? SettledAtUtc { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [JsonIgnore]
        public Tour? Tour { get; set; }
    }

    /// <summary>
    /// SQL Server Transactional Outbox persistence record for reactive domain events (Issue #113, #116).
    /// </summary>
    public class DomainEventOutboxMessage : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public long Id { get; set; }

        public Guid MessageId { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(150)]
        public string EventType { get; set; } = string.Empty;

        public int? AggregateTourId { get; set; }

        [MaxLength(100)]
        public string? CorrelationId { get; set; }

        public string PayloadJson { get; set; } = "{}";

        public DateTime OccurredOnUtc { get; set; } = DateTime.UtcNow;

        public DateTime? ProcessedOnUtc { get; set; }

        [MaxLength(30)]
        public string Status { get; set; } = "Processed";

        [MaxLength(500)]
        public string? Error { get; set; }
    }
}
