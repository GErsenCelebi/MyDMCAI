using MyDmc.Common.Security;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public class ExcursionPackageItem : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int ExcursionPackageId { get; set; }
        [JsonIgnore]
        public ExcursionPackage? ExcursionPackage { get; set; }

        public int ExcursionId { get; set; }
        public Excursion? Excursion { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal RevenueAllocationPercentage { get; set; } = 0m;

        public int? DefaultDayNumber { get; set; }
        public int DisplayOrder { get; set; } = 0;
    }
}
