using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class Client : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string AvatarUrl { get; set; } = string.Empty;
        
        // Contact Fields
        public string ContactName { get; set; } = string.Empty;
        public string ContactRole { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;

        // AR / Payment Plan Terms & Banking (Sprint 9 — Issue #138)
        public string DefaultCurrency { get; set; } = "EUR";
        public int PaymentTermsDays { get; set; } = 14;
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal DepositPct { get; set; } = 30.00m;
        public int DepositDueDaysBeforeArrival { get; set; } = 30;
        public int BalanceDueDaysBeforeArrival { get; set; } = 7;
        public int? DefaultPaymentPlanTemplateId { get; set; }
        public string? BankAccountIban { get; set; }
        public string? BankSwiftBic { get; set; }
        public string? VatNumber { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,2)")]
        public decimal? CreditLimitEur { get; set; }

        // Navigation Property
        public ICollection<Project> Projects { get; set; } = new List<Project>();
    }
}
