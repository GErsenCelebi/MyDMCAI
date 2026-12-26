using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace MyDmc.Common.Security
{
    public class CurrentUserContext : ICurrentUserContext
    {
        private readonly IHttpContextAccessor? _httpContextAccessor;
        private bool _populated;
        private int _userId;
        private string _tenantId = MyDmcGatewayHeaders.DefaultTenantId;
        private string _userRole = string.Empty;
        private string _email = string.Empty;
        private string _userName = string.Empty;
        private int? _guideId;
        private string _correlationId = string.Empty;

        public CurrentUserContext(IHttpContextAccessor? httpContextAccessor = null)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public void Populate(
            int userId,
            string email,
            string userName,
            string role,
            int? guideId,
            string? tenantId = null,
            string? correlationId = null)
        {
            _populated = true;
            _userId = userId;
            _email = (email ?? string.Empty).Trim();
            _userName = (userName ?? string.Empty).Trim();
            _userRole = (role ?? string.Empty).Trim();
            _guideId = guideId;
            _tenantId = string.IsNullOrWhiteSpace(tenantId) ? MyDmcGatewayHeaders.DefaultTenantId : tenantId.Trim();
            _correlationId = string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId.Trim();
        }

        private HttpContext? Http => _httpContextAccessor?.HttpContext;

        public int UserId
        {
            get
            {
                if (_populated) return _userId;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.UserId].FirstOrDefault();
                if (int.TryParse(hdr, out var fromHeader)) return fromHeader;
                var claim = Http?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
                return int.TryParse(claim, out var fromClaim) ? fromClaim : 0;
            }
        }

        public string TenantId
        {
            get
            {
                if (_populated) return _tenantId;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.TenantId].FirstOrDefault();
                return string.IsNullOrWhiteSpace(hdr) ? MyDmcGatewayHeaders.DefaultTenantId : hdr.Trim();
            }
        }

        public string UserRole
        {
            get
            {
                if (_populated) return _userRole;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.UserRole].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(hdr)) return hdr.Trim();
                return Http?.User?.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
            }
        }

        public string Email
        {
            get
            {
                if (_populated) return _email;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.UserEmail].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(hdr)) return SafeUnescape(hdr).Trim();
                return Http?.User?.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            }
        }

        public string UserName
        {
            get
            {
                if (_populated) return _userName;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.UserName].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(hdr)) return SafeUnescape(hdr).Trim();
                return Http?.User?.Identity?.Name ?? string.Empty;
            }
        }

        public int? GuideId
        {
            get
            {
                if (_populated) return _guideId;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.UserGuideId].FirstOrDefault();
                return int.TryParse(hdr, out var parsed) ? parsed : null;
            }
        }

        public string CorrelationId
        {
            get
            {
                if (_populated && !string.IsNullOrWhiteSpace(_correlationId)) return _correlationId;
                var hdr = Http?.Request?.Headers[MyDmcGatewayHeaders.CorrelationId].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(hdr)) return hdr.Trim();
                return Http?.TraceIdentifier ?? string.Empty;
            }
        }

        public bool IsAuthenticated => _populated || !string.IsNullOrWhiteSpace(Email) || !string.IsNullOrWhiteSpace(UserRole);

        public bool IsAdmin =>
            string.Equals(UserRole, "Administrator", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(UserRole, "Admin", StringComparison.OrdinalIgnoreCase);

        public bool IsManager => string.Equals(UserRole, "Manager", StringComparison.OrdinalIgnoreCase);

        public bool IsAccountant => string.Equals(UserRole, "Accountant", StringComparison.OrdinalIgnoreCase);

        public bool IsTourAdmin => string.Equals(UserRole, "TourAdmin", StringComparison.OrdinalIgnoreCase);

        public bool IsGuide => string.Equals(UserRole, "Guide", StringComparison.OrdinalIgnoreCase);

        private static string SafeUnescape(string value)
        {
            try
            {
                return Uri.UnescapeDataString(value);
            }
            catch
            {
                return value;
            }
        }
    }
}
