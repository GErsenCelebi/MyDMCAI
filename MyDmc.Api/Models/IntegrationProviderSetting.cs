using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    /// <summary>
    /// Encrypted external provider vault entry for Itinerary Soft-Booking hotel availability & pricing (Sprint 16 #161/#162).
    /// Secrets are protected at rest via ASP.NET Core IDataProtectionProvider and never returned unmasked in API JSON.
    /// </summary>
    [Table("IntegrationProviderSettings")]
    public class IntegrationProviderSetting : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required, MaxLength(80)]
        public string ProviderKey { get; set; } = "ITINERARY_SOFT_BOOKING";

        [Required, MaxLength(60)]
        public string ActiveProvider { get; set; } = "DATAFORSEO_GOOGLE_HOTELS"; // DATAFORSEO_GOOGLE_HOTELS | MASTER_DATA_ONLY | SERPAPI_GOOGLE_HOTELS

        [MaxLength(250)]
        public string BaseUrl { get; set; } = "https://api.dataforseo.com";

        [MaxLength(200)]
        public string? ApiLogin { get; set; }

        public string? EncryptedApiSecret { get; set; }

        [MaxLength(40)]
        public string? SecretMask { get; set; }

        [MaxLength(10)]
        public string DefaultCurrency { get; set; } = "EUR";

        [MaxLength(10)]
        public string DefaultLanguage { get; set; } = "en";

        public int CacheTtlHours { get; set; } = 24;

        [Column(TypeName = "decimal(18,4)")]
        public decimal? LastAccountBalanceUsd { get; set; }

        public DateTime? LastTestedAtUtc { get; set; }

        [MaxLength(250)]
        public string? LastTestStatus { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [MaxLength(200)]
        public string UpdatedBy { get; set; } = "System";
    }
}
