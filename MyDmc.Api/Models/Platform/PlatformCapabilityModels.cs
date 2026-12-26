using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models.Platform
{
    [Table("Platform_SubscriptionPlans", Schema = "dbo")]
    public class PlatformSubscriptionPlan
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(40)]
        public string PlanKey { get; set; } = string.Empty; // Starter | Growth | Enterprise

        [Required]
        [MaxLength(120)]
        public string DisplayName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal MonthlyPriceEur { get; set; }

        public int MaxUsers { get; set; } = 5;
        public int MaxActiveToursPerYear { get; set; } = 50;
        public int MaxStorageGb { get; set; } = 5;
        public int MonthlyAiTokens { get; set; } = 300000;

        [Required]
        public string IncludedCapabilitiesJson { get; set; } = "[]";

        public int SortOrder { get; set; }
    }

    [Table("Platform_GlobalCapabilityFlags", Schema = "dbo")]
    public class PlatformGlobalCapabilityFlag
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(120)]
        public string CapabilityKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string DisplayName { get; set; } = string.Empty;

        [MaxLength(60)]
        public string Category { get; set; } = "Core";

        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        public bool GlobalKillSwitchEnabled { get; set; } = true;

        [MaxLength(200)]
        public string? UpdatedBy { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Platform_TenantFeatureMatrix", Schema = "dbo")]
    public class PlatformTenantFeatureOverride
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        [Required]
        [MaxLength(120)]
        public string CapabilityKey { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string OverrideState { get; set; } = "InheritPlan"; // InheritPlan | ForceOn | ForceOff

        [MaxLength(200)]
        public string? UpdatedBy { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Platform_TenantQuotas", Schema = "dbo")]
    public class PlatformTenantQuota
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        public int? MaxUsersOverride { get; set; }
        public int? MaxActiveToursOverride { get; set; }
        public int? MaxStorageGbOverride { get; set; }
        public int? MonthlyAiTokensOverride { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Platform_TenantRolePermissions", Schema = "dbo")]
    public class PlatformTenantRolePermission
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        [Required]
        [MaxLength(60)]
        public string RoleName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string ScreenKey { get; set; } = string.Empty;

        public bool CanView { get; set; }
        public bool CanEntry { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }
        public bool MaskPayrollDetail { get; set; }
    }
}
