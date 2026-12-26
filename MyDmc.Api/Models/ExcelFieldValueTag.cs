using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    [Table("ExcelFieldValueTags")]
    public class ExcelFieldValueTag : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        public int AllowedValueId { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(AllowedValueId))]
        public ExcelFieldAllowedValue? AllowedValue { get; set; }

        [Required]
        [StringLength(150)]
        public string Tag { get; set; } = string.Empty; // e.g. "C", "Child", "CHD", "Çocuk", "DBL+CHLD"

        [Required]
        [StringLength(150)]
        public string NormalizedTag { get; set; } = string.Empty; // e.g. "c", "child", "chd", "cocuk", "dbl+chld"

        public bool ExactOnly { get; set; } = false; // True for short tags (len <= 2) or single symbols to prevent false substring matches

        [StringLength(50)]
        public string Source { get; set; } = "SystemSeed"; // SystemSeed, AdminConfigured, AiLearned

        public int HitCount { get; set; } = 0;

        [Column(TypeName = "decimal(3,2)")]
        public decimal ConfidenceWeight { get; set; } = 1.0m;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
