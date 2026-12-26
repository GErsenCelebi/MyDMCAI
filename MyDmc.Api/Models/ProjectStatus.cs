using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class ProjectStatus : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int OrderIndex { get; set; }
    }
}
