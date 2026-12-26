using MyDmc.Common.Security;
using System.Collections.Generic;

namespace MyDmc.Api.Models
{
    public class TransportCompany : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;
        public string? CustomFieldsJson { get; set; }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        
        // Contact Fields
        public string ContactName { get; set; } = string.Empty;
        public string ContactRole { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public int FleetSize { get; set; }
        public decimal DailyRate { get; set; }  // Daily rate for the transport company vehicle

        // AP / Payment Plan Terms & Banking (Sprint 9 — Issue #138)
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

        [System.Text.Json.Serialization.JsonIgnore]
        public ICollection<Driver>? Drivers { get; set; }
    }
}
