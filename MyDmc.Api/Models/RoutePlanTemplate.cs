using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    /// <summary>
    /// Reusable seasonal route-guide template extracted from posters/PDF/DOCX/XLSX (Sprint 16 #165).
    /// </summary>
    [Table("RoutePlanTemplates")]
    public class RoutePlanTemplate : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(50)]
        public string RouteCode { get; set; } = string.Empty;

        [Required, MaxLength(10)]
        public string OriginIata { get; set; } = string.Empty;

        [Required, MaxLength(10)]
        public string DestinationIata { get; set; } = string.Empty;

        [Required, MaxLength(250)]
        public string Title { get; set; } = string.Empty;

        public int SeasonYear { get; set; } = 2027;

        public int Nights { get; set; }

        public int Days { get; set; }

        [MaxLength(400)]
        public string MainCorridor { get; set; } = string.Empty;

        [MaxLength(80)]
        public string VariantKey { get; set; } = string.Empty;

        [MaxLength(250)]
        public string SourceDocumentName { get; set; } = string.Empty;

        public string DaysJson { get; set; } = "[]";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
