using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public class FxRateSnapshot : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(10)]
        public string BaseCurrency { get; set; } = "EUR";

        [Required, MaxLength(10)]
        public string QuoteCurrency { get; set; } = "CZK";

        [Column(TypeName = "decimal(18,6)")]
        public decimal Rate { get; set; } = 25.000000m; // 1 Base = Rate Quote

        public DateTime RateDate { get; set; } = DateTime.UtcNow.Date;

        [MaxLength(40)]
        public string Source { get; set; } = "CNB_ECB_Seed"; // CNB_ECB_Seed | ManualOverride

        [MaxLength(255)]
        public string UpdatedBy { get; set; } = "System";

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
