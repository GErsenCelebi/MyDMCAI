using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    [Table("ExcelFieldAllowedValues")]
    public class ExcelFieldAllowedValue : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        public int FieldDefinitionId { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(FieldDefinitionId))]
        public ExcelFieldDefinition? FieldDefinition { get; set; }

        [Required]
        [StringLength(100)]
        public string CanonicalValue { get; set; } = string.Empty; // e.g. "Children", "DBL+EB", "Female", "Regular"

        [StringLength(150)]
        public string DisplayLabel { get; set; } = string.Empty; // e.g. "Children (Under 12)", "DBL+EB (Double + Extra Bed)"

        public int SortOrder { get; set; } = 0;

        public int Priority { get; set; } = 50; // Higher priority wins on compound strings (e.g. DBL+EB > Double)

        [StringLength(300)]
        public string? ExclusionTokens { get; set; } // Guard tokens (e.g. Male excludes "female,frau,bayan,kadin")

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public List<ExcelFieldValueTag> ValueTags { get; set; } = new();
    }
}
