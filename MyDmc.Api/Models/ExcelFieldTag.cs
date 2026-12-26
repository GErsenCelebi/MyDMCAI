using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    [Table("ExcelFieldTags")]
    public class ExcelFieldTag : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        public int FieldDefinitionId { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        [ForeignKey(nameof(FieldDefinitionId))]
        public ExcelFieldDefinition? FieldDefinition { get; set; }

        [Required]
        [StringLength(150)]
        public string Tag { get; set; } = string.Empty; // e.g. "DogunGunu", "BirthDay", "Dogum tarihi"

        [Required]
        [StringLength(150)]
        public string NormalizedTag { get; set; } = string.Empty; // stripped diacritics, lowercase

        [StringLength(50)]
        public string Source { get; set; } = "SystemSeed"; // SystemSeed, AdminConfigured, AiLearned

        public int HitCount { get; set; } = 0;

        [Column(TypeName = "decimal(3,2)")]
        public decimal ConfidenceWeight { get; set; } = 1.0m;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
