using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models.Platform
{
    /// <summary>
    /// Portable [dbo].[Platform_Tenants] master registry (no CREATE SCHEMA requirement on shared MonsterASP MSSQL).
    /// </summary>
    [Table("Platform_Tenants", Schema = "dbo")]
    public class PlatformTenant
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(80)]
        public string Slug { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string DisplayName { get; set; } = string.Empty;

        [MaxLength(250)]
        public string LegalName { get; set; } = string.Empty;

        [Required]
        [MaxLength(40)]
        public string PlanTier { get; set; } = "Enterprise";

        [Required]
        [MaxLength(40)]
        public string Status { get; set; } = "Active";

        public bool IsPrimaryDefault { get; set; }

        [Required]
        [MaxLength(10)]
        public string DefaultCurrency { get; set; } = "EUR";

        [Required]
        [MaxLength(80)]
        public string DefaultTimezone { get; set; } = "Europe/Prague";

        [Required]
        [MaxLength(20)]
        public string DefaultLocale { get; set; } = "en";

        public bool LegacyStorageFallbackEnabled { get; set; }

        public string? BrandingJson { get; set; }

        public int PublishedConfigVersion { get; set; } = 1;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<PlatformTenantDomain> Domains { get; set; } = new List<PlatformTenantDomain>();
        public ICollection<PlatformTenantConfiguration> Configurations { get; set; } = new List<PlatformTenantConfiguration>();
    }

    [Table("Platform_TenantDomains", Schema = "dbo")]
    public class PlatformTenantDomain
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        [Required]
        [MaxLength(255)]
        public string Hostname { get; set; } = string.Empty;

        [Required]
        [MaxLength(40)]
        public string DomainType { get; set; } = "CustomDomain"; // CustomDomain | Subdomain | LegacyAlias

        public bool IsPrimary { get; set; }

        public bool IsVerified { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(TenantId))]
        public PlatformTenant? Tenant { get; set; }
    }

    [Table("Platform_TenantConfigurations", Schema = "dbo")]
    public class PlatformTenantConfiguration
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        [Required]
        [MaxLength(60)]
        public string ConfigDomain { get; set; } = "Preset"; // Preset | Branding | Workflow | ServiceMap | Metadata | Dashboard

        public int Version { get; set; } = 1;

        [Required]
        [MaxLength(30)]
        public string Status { get; set; } = "Published"; // Draft | Published | Archived

        [Required]
        public string PayloadJson { get; set; } = "{}";

        [MaxLength(128)]
        public string? Checksum { get; set; }

        [MaxLength(200)]
        public string? PublishedBy { get; set; }

        public DateTime? PublishedAtUtc { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(TenantId))]
        public PlatformTenant? Tenant { get; set; }
    }

    /// <summary>
    /// Portable [dbo].[Platform_AuditLogs] recording SuperAdmin actions, provisioning, suspensions, and impersonation.
    /// </summary>
    [Table("Platform_AuditLogs", Schema = "dbo")]
    public class PlatformAuditLog
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(200)]
        public string ActorEmail { get; set; } = string.Empty;

        [Required]
        [MaxLength(60)]
        public string ActorRole { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Action { get; set; } = string.Empty;

        public int? TargetTenantId { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }

        [MaxLength(100)]
        public string? ImpersonationSessionId { get; set; }

        public string? MetadataJson { get; set; }

        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Layer-3 Keyed-DI strategy bindings per tenant ([dbo].[Platform_TenantStrategyBindings]).
    /// Allows isolated adapter overrides (e.g., PohodaCz, XeroUk, DatevDe, GenericCsv, DataForSeo, MasterDataOnly)
    /// without touching sibling tenants or PlatformCore code.
    /// </summary>
    [Table("Platform_TenantStrategyBindings", Schema = "dbo")]
    public class PlatformTenantStrategyBinding
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }

        [Required]
        [MaxLength(120)]
        public string ContractName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string StrategyKey { get; set; } = string.Empty;

        public string? ConfigJson { get; set; }

        public bool IsActive { get; set; } = true;

        [MaxLength(200)]
        public string? UpdatedBy { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(TenantId))]
        public PlatformTenant? Tenant { get; set; }
    }
}
