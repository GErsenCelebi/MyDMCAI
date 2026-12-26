using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models.Ai
{
    [Table("Ai_PlatformSkillRegistry")]
    public class AiPlatformSkillRegistry
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(80)]
        public string SkillKey { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string DisplayName { get; set; } = string.Empty;

        [MaxLength(120)]
        public string CapabilityFlagKey { get; set; } = string.Empty;

        [MaxLength(60)]
        public string Category { get; set; } = "Core";

        [MaxLength(500)]
        public string Description { get; set; } = string.Empty;

        public string BaseSystemPrompt { get; set; } = string.Empty;

        public bool SupportsDryRun { get; set; } = true;
        public bool IsActive { get; set; } = true;
        public int SortOrder { get; set; } = 1;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_TenantSkillBindings")]
    public class AiTenantSkillBinding : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(80)]
        public string SkillKey { get; set; } = string.Empty;

        public bool IsEnabled { get; set; } = true;
        public int? ActiveOverlayVersion { get; set; }
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_TenantSkillOverlays")]
    public class AiTenantSkillOverlay : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(80)]
        public string SkillKey { get; set; } = string.Empty;

        public int Version { get; set; } = 1;

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Published";

        public string SystemPromptAppend { get; set; } = string.Empty;
        public string TerminologyMapJson { get; set; } = "{}";
        public string DeterministicParamJson { get; set; } = "{}";
        public string FewShotOverridesJson { get; set; } = "[]";
        public string BlockedPatternsRegex { get; set; } = string.Empty;

        [MaxLength(200)]
        public string UpdatedByEmail { get; set; } = "system@mydmc.ai";

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_VectorIndex")]
    public class AiVectorIndexEntry : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        /// <summary>PlatformShared or TenantPrivate.</summary>
        [Required, MaxLength(24)]
        public string VisibilityScope { get; set; } = "TenantPrivate";

        [Required, MaxLength(60)]
        public string Namespace { get; set; } = "SOP";

        [Required, MaxLength(80)]
        public string EmbeddingModelId { get; set; } = "mydmc-hash-fp16-768-v1";

        [Required, MaxLength(160)]
        public string SourceKey { get; set; } = string.Empty;

        [Required, MaxLength(240)]
        public string Title { get; set; } = string.Empty;

        public string ContentSnippet { get; set; } = string.Empty;

        /// <summary>768 fp16 (Half) values = 1,536 bytes.</summary>
        [MaxLength(1536)]
        public byte[] VectorFp16 { get; set; } = Array.Empty<byte>();

        public string MetadataJson { get; set; } = "{}";
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_TenantAiConfigurations")]
    public class AiTenantConfiguration : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        /// <summary>Tier0_Deterministic | Tier1_PlatformManaged | Tier2_Byok</summary>
        [Required, MaxLength(40)]
        public string RoutingTier { get; set; } = "Tier1_PlatformManaged";

        [MaxLength(40)]
        public string ByokProvider { get; set; } = "None";

        public string? ByokApiKeyEncrypted { get; set; }

        [MaxLength(40)]
        public string? ByokKeyMask { get; set; }

        [MaxLength(10)]
        public string PersonaCurrency { get; set; } = "EUR";

        [Column(TypeName = "decimal(5,2)")]
        public decimal DefaultTargetMarginPct { get; set; } = 18.00m;

        [MaxLength(12)]
        public string DefaultLanguage { get; set; } = "en";

        public string AllowedCorridorsJson { get; set; } = "[\"CZ-AT-HU\",\"EU-CENTRAL\"]";

        /// <summary>MasterDataOnly | DataForSeo | RateHawk</summary>
        [MaxLength(32)]
        public string HotelSourcingMode { get; set; } = "MasterDataOnly";

        [MaxLength(128)]
        public string? AiBridgeApiKeyHash { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_TenantAiUsageLedger")]
    public class AiTenantUsageLedger : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public long Id { get; set; }

        [Required, MaxLength(80)]
        public string SkillKey { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string RoutingTier { get; set; } = "Tier0_Deterministic";

        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public int VisionPages { get; set; }

        [Column(TypeName = "decimal(12,6)")]
        public decimal EstimatedCostUsd { get; set; }

        public bool FallbackToTier0 { get; set; }

        [MaxLength(200)]
        public string ActorEmail { get; set; } = "system@mydmc.ai";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("Ai_TenantAiQuotaBudgets")]
    public class AiTenantQuotaBudget : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(7)]
        public string YearMonth { get; set; } = DateTime.UtcNow.ToString("yyyy-MM");

        public int MonthlyTokenLimit { get; set; } = 3_000_000;
        public int MonthlyVisionPageLimit { get; set; } = 500;
        public int WarningThresholdPct { get; set; } = 80;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
