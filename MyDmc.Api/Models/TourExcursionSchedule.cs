using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models
{
    /// <summary>
    /// Sprint M12B (#85): Bi-directional operating day-slot assignment linking excursions/packages to a Tour's DayNumber &amp; TimeSlotType.
    /// Unique constraint on (TenantId, TourId, DayNumber, TimeSlotType) enforces max 1 DayTrip + max 1 NightProgramme per day.
    /// </summary>
    [Table("TourExcursionSchedules")]
    public class TourExcursionSchedule : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }

        public int DayNumber { get; set; }

        public DateTime ScheduledDate { get; set; }

        /// <summary>DayTrip | NightProgramme</summary>
        [Required, MaxLength(24)]
        public string TimeSlotType { get; set; } = "DayTrip";

        public int? ExcursionId { get; set; }

        public int? ExcursionPackageId { get; set; }

        [MaxLength(200)]
        public string ExcursionName { get; set; } = string.Empty;

        /// <summary>Itinerary | SalesPortal</summary>
        [MaxLength(32)]
        public string Source { get; set; } = "SalesPortal";

        [MaxLength(200)]
        public string UpdatedBy { get; set; } = "System";

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [System.Text.Json.Serialization.JsonIgnore]
        public Tour? Tour { get; set; }
    }
}
