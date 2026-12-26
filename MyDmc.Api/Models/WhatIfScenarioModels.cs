using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public class CashFlowScenario : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Description { get; set; }

        public int HorizonDays { get; set; } = 90;

        public int ArCollectionDelayDays { get; set; } = 0;

        [Column(TypeName = "decimal(8,2)")]
        public decimal FxShockPctCzk { get; set; } = 0m;

        [Column(TypeName = "decimal(8,2)")]
        public decimal FxShockPctUsd { get; set; } = 0m;

        [Column(TypeName = "decimal(8,2)")]
        public decimal ProposalConversionDeltaPct { get; set; } = 0m;

        public int ApDeferralDays { get; set; } = 0;

        [Column(TypeName = "decimal(8,2)")]
        public decimal OpexDeltaPct { get; set; } = 0m;

        [MaxLength(255)]
        public string CreatedBy { get; set; } = "Accountant";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
