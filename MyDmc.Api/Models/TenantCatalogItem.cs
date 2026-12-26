using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models
{
    [Table("TenantCatalogItems", Schema = "dbo")]
    public class TenantCatalogItem : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(80)]
        public string CatalogKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(80)]
        public string ItemCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Label { get; set; } = string.Empty;

        public int SortOrder { get; set; }
        public string? MetadataJson { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
