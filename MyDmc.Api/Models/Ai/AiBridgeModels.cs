using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MyDmc.Common.Security;

namespace MyDmc.Api.Models.Ai
{
    /// <summary>
    /// Tenant-bound scoped Bearer API key for the bi-directional ChatGPT REST Bridge (Sprint M11 — #72).
    /// Raw plaintext keys (`mydmc_brg_...`) are shown ONCE at generation and never persisted.
    /// </summary>
    [Table("AiBridgeApiKeys")]
    public class AiBridgeApiKey : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(32)]
        public string KeyPrefix { get; set; } = string.Empty;

        [Required, MaxLength(128)]
        public string KeyHashSha256 { get; set; } = string.Empty;

        public string ScopesJson { get; set; } = "[\"bridge:capabilities:read\",\"bridge:kb:read\"]";

        public int RateLimitPerMinute { get; set; } = 60;

        public DateTime? ExpiresAtUtc { get; set; }

        public bool IsRevoked { get; set; } = false;

        public DateTime? RevokedAtUtc { get; set; }

        public DateTime? LastUsedAtUtc { get; set; }

        [MaxLength(200)]
        public string CreatedByEmail { get; set; } = "system@mydmc.ai";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Staged human-in-the-loop proposal submitted via ChatGPT Bridge (Sprint M11 — #73).
    /// External bridge keys can ONLY insert Pending proposals; human JWT approval is mandatory to apply.
    /// </summary>
    [Table("AiBridgeProposals")]
    public class AiBridgeProposal : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        /// <summary>KB_NEW_SOP | KB_UPDATE_SOP | AI_OVERLAY_PATCH | RULE_PARAMETER_PATCH | OPERATIONAL_ACTION_DRAFT</summary>
        [Required, MaxLength(60)]
        public string ProposalType { get; set; } = "KB_UPDATE_SOP";

        /// <summary>ALIGNED | MISSING_IN_ERP | OUTDATED_IN_ERP | CONFLICTING | ERP_HAS_NEWER_REALITY</summary>
        [MaxLength(40)]
        public string Classification { get; set; } = "MISSING_IN_ERP";

        [MaxLength(160)]
        public string TargetEntityKey { get; set; } = string.Empty;

        public int? TargetKnowledgeItemId { get; set; }

        [Required, MaxLength(240)]
        public string Title { get; set; } = string.Empty;

        public string CurrentErpSnapshotJson { get; set; } = "{}";

        public string ProposedContentJson { get; set; } = "{}";

        public string ExternalRationale { get; set; } = string.Empty;

        /// <summary>Pending | Approved | Rejected</summary>
        [Required, MaxLength(24)]
        public string Status { get; set; } = "Pending";

        [MaxLength(40)]
        public string SubmittedByKeyPrefix { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? ReviewedByEmail { get; set; }

        public string? ReviewNote { get; set; }

        public int? ResultingVersionNumber { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? ReviewedAtUtc { get; set; }
    }

    /// <summary>
    /// Immutable version history snapshot for tenant AiKnowledgeItems supporting 1-click rollback (Sprint M11 — #73).
    /// </summary>
    [Table("AiKnowledgeItemVersions")]
    public class AiKnowledgeItemVersion : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int KnowledgeItemId { get; set; }

        public int VersionNumber { get; set; } = 1;

        [Required, MaxLength(500)]
        public string QuestionPattern { get; set; } = string.Empty;

        public string Keywords { get; set; } = string.Empty;

        public string AnswerMarkdown { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Category { get; set; } = "General";

        [MaxLength(100)]
        public string? SubTopic { get; set; }

        /// <summary>Manual | ChatGPTBridge | Rollback | MarkdownSync</summary>
        [MaxLength(40)]
        public string ChangeSource { get; set; } = "ChatGPTBridge";

        [MaxLength(500)]
        public string ChangeSummary { get; set; } = string.Empty;

        [MaxLength(200)]
        public string CreatedByEmail { get; set; } = "system@mydmc.ai";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Read-only dry-run mutual evaluation scorecard (Sprint M11 — #73).
    /// </summary>
    [Table("AiBridgeEvaluationRuns")]
    public class AiBridgeEvaluationRun : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        /// <summary>Finance | TourBudgeting | Quotation | General</summary>
        [Required, MaxLength(40)]
        public string Domain { get; set; } = "General";

        public string Prompt { get; set; } = string.Empty;

        public string AnswerSummary { get; set; } = string.Empty;

        [MaxLength(100)]
        public string InvokedToolName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(5,2)")]
        public decimal AlignmentScorePct { get; set; } = 100.00m;

        public int ConflictsDetected { get; set; } = 0;

        [Column(TypeName = "decimal(4,2)")]
        public decimal ConfidenceScore { get; set; } = 1.00m;

        public int LatencyMs { get; set; } = 0;

        public string AppliedRulesJson { get; set; } = "[]";

        public string DatapointsJson { get; set; } = "[]";

        public bool DryRun { get; set; } = true;

        [MaxLength(200)]
        public string CreatedBy { get; set; } = "bridge";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
