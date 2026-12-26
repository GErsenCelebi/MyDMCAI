using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public enum PlanAnchorType
    {
        ConfirmationDate = 1,
        ArrivalDate = 2,
        DepartureDate = 3,
        InvoiceDate = 4
    }

    public class PaymentPlanTemplate : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public CashflowDirection Direction { get; set; } = CashflowDirection.Inflow;

        [MaxLength(40)]
        public string? CounterpartyType { get; set; } = "Client";

        public bool IsDefault { get; set; } = false;

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public List<PaymentPlanInstallmentRule> Rules { get; set; } = new();
    }

    public class PaymentPlanInstallmentRule : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TemplateId { get; set; }

        public int SequenceNo { get; set; } = 1;

        [Required]
        [MaxLength(120)]
        public string Label { get; set; } = "Installment";

        [MaxLength(40)]
        public string MilestoneStage { get; set; } = "Deposit";

        [Column(TypeName = "decimal(5,2)")]
        public decimal Percentage { get; set; } = 100.00m;

        public PlanAnchorType AnchorType { get; set; } = PlanAnchorType.ArrivalDate;

        /// <summary>
        /// Negative = days before anchor (e.g. -30 = T-30d); Positive = days after anchor (e.g. +14 = Invoice + 14d).
        /// </summary>
        public int OffsetDays { get; set; } = -30;

        [JsonIgnore]
        public PaymentPlanTemplate? Template { get; set; }
    }
}
