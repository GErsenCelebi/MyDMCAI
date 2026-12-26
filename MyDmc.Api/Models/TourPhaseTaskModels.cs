using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models
{
    [Table("Tour_PhaseTaskTemplates")]
    public class TourPhaseTaskTemplate : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(60)]
        public string TourStatusCode { get; set; } = string.Empty;

        [MaxLength(60)]
        public string PhaseLaneKey { get; set; } = string.Empty;

        [Required, MaxLength(80)]
        public string TaskCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        [Required, MaxLength(60)]
        public string AssignedRoleKey { get; set; } = "BackOffice";

        /// <summary>RoleQueue | TourAssignedGuide | TourOwner</summary>
        [Required, MaxLength(40)]
        public string AssignmentStrategy { get; set; } = "RoleQueue";

        /// <summary>HoursAfterStatusChange | DaysAfterStatusChange | DaysBeforeArrival | DaysAfterReturn</summary>
        [Required, MaxLength(40)]
        public string DeadlineRuleType { get; set; } = "HoursAfterStatusChange";

        public int DeadlineOffsetValue { get; set; } = 48;

        public bool IsDeadlineEditable { get; set; } = true;
        public string EditableByRolesJson { get; set; } = "[\"Administrator\",\"OperationsManager\",\"Manager\"]";
        public bool IsMandatoryForNextTransition { get; set; }

        [MaxLength(20)]
        public string Priority { get; set; } = "Medium";

        public int SortOrder { get; set; } = 1;
        public bool IsActive { get; set; } = true;
        public int Version { get; set; } = 1;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Tour_TaskInstances")]
    public class TourTaskInstance : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }
        public int ProjectId { get; set; }
        public int? TemplateId { get; set; }

        [Required, MaxLength(60)]
        public string TourStatusCode { get; set; } = string.Empty;

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        [Required, MaxLength(60)]
        public string AssignedRoleKey { get; set; } = "BackOffice";

        public int? AssignedUserId { get; set; }

        /// <summary>Open | InProgress | Blocked | Completed | Skipped</summary>
        [Required, MaxLength(24)]
        public string Status { get; set; } = "Open";

        [MaxLength(20)]
        public string Priority { get; set; } = "Medium";

        public DateTime OriginalDueAtUtc { get; set; } = DateTime.UtcNow.AddHours(48);
        public DateTime DueAtUtc { get; set; } = DateTime.UtcNow.AddHours(48);
        public bool IsDeadlineEditable { get; set; } = true;
        public bool IsMandatoryForNextTransition { get; set; }

        [MaxLength(500)]
        public string? DeadlineOverrideReason { get; set; }

        public DateTime? CompletedAtUtc { get; set; }
        public int? CompletedByUserId { get; set; }

        [MaxLength(80)]
        public string? TransitionCorrelationId { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
