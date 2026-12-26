using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class Driver : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;
        public string? CustomFieldsJson { get; set; }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public decimal DailyRate { get; set; }

        public int TransportCompanyId { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public TransportCompany? TransportCompany { get; set; }
    }
}
