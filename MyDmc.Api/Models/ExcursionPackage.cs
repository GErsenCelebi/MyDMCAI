using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public class ExcursionPackage : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty; // e.g. "Day Tours Pack", "Evening Tours Pack"

        [MaxLength(50)]
        public string Code { get; set; } = string.Empty; // e.g. "PACK-DAY-300"

        public string? Description { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal SalePrice { get; set; } // e.g. 300.00 EUR

        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";

        public string? Destination { get; set; } // "Prague", "Central Europe", etc.

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation Properties
        public ICollection<ExcursionPackageItem> PackageItems { get; set; } = new List<ExcursionPackageItem>();

        [JsonIgnore]
        public ICollection<TourExcursionSale>? Sales { get; set; }
    }
}
