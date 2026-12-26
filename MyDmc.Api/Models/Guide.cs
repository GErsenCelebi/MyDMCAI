using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class Guide : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;
        public string? CustomFieldsJson { get; set; }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Language { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public decimal DailyRate { get; set; }

        // AP / Payment Plan Terms & Banking (Sprint 9 — Issue #138)
        public string DefaultCurrency { get; set; } = "EUR";
        public int PaymentTermsDays { get; set; } = 14;
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal DepositPct { get; set; } = 0.00m;
        public int DepositDueDaysBeforeArrival { get; set; } = 0;
        public int BalanceDueDaysBeforeArrival { get; set; } = -7;
        public int? DefaultPaymentPlanTemplateId { get; set; }
        public string? BankAccountIban { get; set; }
        public string? BankSwiftBic { get; set; }
        public string? VatNumber { get; set; }
    }
}
