using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;

namespace MyDmc.Api.Models
{
    public class FeatureFlag : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }

        [Required]
        [MaxLength(120)]
        public string Key { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string DisplayName { get; set; } = string.Empty;

        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        public int? IssueNumber { get; set; }

        [Required]
        [MaxLength(30)]
        public string Layer { get; set; } = "Backend";

        [Required]
        [MaxLength(50)]
        public string Category { get; set; } = "Release29112026";

        [MaxLength(255)]
        public string? AllowedRoles { get; set; }

        public string? AllowedTenants { get; set; }

        public bool IsEnabled { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [MaxLength(255)]
        public string? UpdatedBy { get; set; }
    }
}
