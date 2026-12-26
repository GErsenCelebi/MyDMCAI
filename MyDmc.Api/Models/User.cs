using MyDmc.Common.Security;
namespace MyDmc.Api.Models
{
    public class User : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = "Administrator";
        public int? GuideId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class LoginRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string? TenantSlug { get; set; }
        public bool IsPlatformLogin { get; set; } = false;
    }

    public class LoginResponse
    {
        public bool Success { get; set; }
        public string? Error { get; set; }
        public string? Token { get; set; }
        public UserSessionDto? User { get; set; }
    }

    public class UserSessionDto
    {
        public string Email { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public int? GuideId { get; set; }
        public int TenantId { get; set; } = 0;
        public string TenantSlug { get; set; } = "uno-dmc";
        public string? SmartAgentName { get; set; }
        public bool IsPlatformLogin { get; set; } = false;
        public string? Token { get; set; }
        public string LoginTime { get; set; } = string.Empty;
    }
}
