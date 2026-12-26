using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    /// <summary>
    /// Dated operational daily Parkur/Program entry for Tour Calendar ONLY — strictly separate from financial TourServices (Sprint 16 #165).
    /// </summary>
    [Table("TourDailyPlans")]
    public class TourDailyPlan : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }

        public int DayNumber { get; set; }

        public DateTime PlanDate { get; set; }

        [Required, MaxLength(250)]
        public string RouteSegment { get; set; } = string.Empty;

        [MaxLength(120)]
        public string FromCity { get; set; } = string.Empty;

        [MaxLength(120)]
        public string ToCity { get; set; } = string.Empty;

        [MaxLength(120)]
        public string OvernightCity { get; set; } = string.Empty;

        public string ProgramContent { get; set; } = string.Empty;

        [MaxLength(60)]
        public string ActivityType { get; set; } = "Transfer & Sightseeing";

        public int? SourceTemplateId { get; set; }

        [MaxLength(40)]
        public string MatchMode { get; set; } = "Exact"; // Exact | Adapted | Reversed | Manual

        public bool IsManuallyEdited { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(200)]
        public string UpdatedBy { get; set; } = "System";

        [System.Text.Json.Serialization.JsonIgnore]
        public Tour? Tour { get; set; }
    }
}
