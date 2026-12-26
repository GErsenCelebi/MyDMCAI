using MyDmc.Common.Security;

namespace MyDmc.Api.Services
{
    public class UserTokenClaims
    {
        public int UserId { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public int? GuideId { get; set; }
        public string TenantId { get; set; } = MyDmcGatewayHeaders.DefaultTenantId;
        public int TenantNumericId { get; set; } = 1;
        public string? ImpersonationSessionId { get; set; }
        public long IssuedAt { get; set; }
        public long ExpiresAt { get; set; }
    }

    public interface ITokenService
    {
        string GenerateToken(
            int userId,
            string email,
            string name,
            string role,
            int? guideId,
            TimeSpan? lifetime = null,
            int tenantNumericId = 1,
            string? tenantSlug = null,
            string? impersonationSessionId = null);

        UserTokenClaims? ValidateToken(string token);
    }

    public class TokenService : ITokenService
    {
        private readonly IMyDmcTokenValidator _validator;

        public TokenService(IConfiguration configuration, IMyDmcTokenValidator? validator = null)
        {
            _validator = validator ?? new MyDmcHmacTokenValidator(configuration);
        }

        public string GenerateToken(
            int userId,
            string email,
            string name,
            string role,
            int? guideId,
            TimeSpan? lifetime = null,
            int tenantNumericId = 1,
            string? tenantSlug = null,
            string? impersonationSessionId = null)
        {
            var tidString = string.IsNullOrWhiteSpace(tenantSlug)
                ? (tenantNumericId == 1 ? MyDmcGatewayHeaders.DefaultTenantId : tenantNumericId.ToString())
                : tenantSlug.Trim().ToLowerInvariant();
            return _validator.GenerateToken(
                userId, email, name, role, guideId, lifetime,
                tenantId: tidString,
                tenantNumericId: tenantNumericId > 0 ? tenantNumericId : 1,
                impersonationSessionId: impersonationSessionId);
        }

        public UserTokenClaims? ValidateToken(string token)
        {
            var claims = _validator.ValidateToken(token);
            if (claims == null) return null;

            return new UserTokenClaims
            {
                UserId = claims.UserId,
                Email = claims.Email,
                Name = claims.Name,
                Role = claims.Role,
                GuideId = claims.GuideId,
                TenantId = claims.TenantId,
                TenantNumericId = claims.TenantNumericId > 0 ? claims.TenantNumericId : 1,
                ImpersonationSessionId = claims.ImpersonationSessionId,
                IssuedAt = claims.IssuedAt,
                ExpiresAt = claims.ExpiresAt
            };
        }
    }
}
