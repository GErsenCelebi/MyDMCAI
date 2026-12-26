using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class ServiceCategory : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // "Expense" or "Revenue"
        public string Classification { get; set; } = "Standard"; // "Standard", "Extra", "Other"
        public bool IsActive { get; set; } = true;

        public bool IsBase { get; set; }
        public bool IsRevenue { get; set; }
        public bool IsOperational { get; set; }
        public bool IsCost { get; set; }
        public bool IsExpandable { get; set; }
    }
}
