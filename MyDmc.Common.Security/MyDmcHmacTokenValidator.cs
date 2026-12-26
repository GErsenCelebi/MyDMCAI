using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MyDmc.Common.Security
{
    public class MyDmcTokenClaims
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

    public interface IMyDmcTokenValidator
    {
        string GenerateToken(
            int userId,
            string email,
            string name,
            string role,
            int? guideId,
            TimeSpan? lifetime = null,
            string? tenantId = null,
            int tenantNumericId = 1,
            string? impersonationSessionId = null);

        MyDmcTokenClaims? ValidateToken(string? token);

        bool ValidateClusterSecret(string? suppliedSecret);

        string ClusterSecret { get; }
    }

    /// <summary>
    /// Reusable 2-part Base64Url HMAC-SHA256 token generator and constant-time validator.
    /// 100% wire-compatible with MyDmc.Api's Production 30-day TokenService format.
    /// </summary>
    public class MyDmcHmacTokenValidator : IMyDmcTokenValidator
    {
        private readonly byte[] _keyBytes;
        private readonly byte[] _clusterSecretBytes;
        public string ClusterSecret { get; }

        public MyDmcHmacTokenValidator(IConfiguration configuration)
            : this(
                configuration["Auth:SecretKey"] ?? MyDmcGatewayHeaders.DefaultSigningSecret,
                configuration["Gateway:ClusterSecret"] ?? MyDmcGatewayHeaders.DefaultClusterSecret)
        {
        }

        public MyDmcHmacTokenValidator(string signingSecret, string? clusterSecret = null)
        {
            var effectiveSigning = string.IsNullOrWhiteSpace(signingSecret)
                ? MyDmcGatewayHeaders.DefaultSigningSecret
                : signingSecret;
            var effectiveCluster = string.IsNullOrWhiteSpace(clusterSecret)
                ? MyDmcGatewayHeaders.DefaultClusterSecret
                : clusterSecret;

            _keyBytes = Encoding.UTF8.GetBytes(effectiveSigning);
            ClusterSecret = effectiveCluster;
            _clusterSecretBytes = Encoding.UTF8.GetBytes(effectiveCluster);
        }

        public string GenerateToken(
            int userId,
            string email,
            string name,
            string role,
            int? guideId,
            TimeSpan? lifetime = null,
            string? tenantId = null,
            int tenantNumericId = 1,
            string? impersonationSessionId = null)
        {
            var now = DateTimeOffset.UtcNow;
            var exp = now.Add(lifetime ?? TimeSpan.FromDays(30));

            var claims = new MyDmcTokenClaims
            {
                UserId = userId,
                Email = (email ?? string.Empty).Trim().ToLowerInvariant(),
                Name = (name ?? string.Empty).Trim(),
                Role = (role ?? string.Empty).Trim(),
                GuideId = guideId,
                TenantId = string.IsNullOrWhiteSpace(tenantId) ? MyDmcGatewayHeaders.DefaultTenantId : tenantId.Trim(),
                TenantNumericId = tenantNumericId > 0 ? tenantNumericId : 1,
                ImpersonationSessionId = string.IsNullOrWhiteSpace(impersonationSessionId) ? null : impersonationSessionId.Trim(),
                IssuedAt = now.ToUnixTimeSeconds(),
                ExpiresAt = exp.ToUnixTimeSeconds()
            };

            var json = JsonSerializer.Serialize(claims);
            var payloadBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');

            using var hmac = new HMACSHA256(_keyBytes);
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadBase64));
            var signatureBase64 = Convert.ToBase64String(hash)
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');

            return $"{payloadBase64}.{signatureBase64}";
        }

        public MyDmcTokenClaims? ValidateToken(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var parts = token.Split('.');
            if (parts.Length != 2) return null;

            var payloadPart = parts[0];
            var signaturePart = parts[1];
            if (string.IsNullOrEmpty(payloadPart) || string.IsNullOrEmpty(signaturePart)) return null;

            using var hmac = new HMACSHA256(_keyBytes);
            var expectedHash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadPart));
            var expectedSig = Convert.ToBase64String(expectedHash)
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');

            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(signaturePart),
                    Encoding.UTF8.GetBytes(expectedSig)))
            {
                return null;
            }

            try
            {
                var padded = payloadPart.Replace('-', '+').Replace('_', '/');
                switch (padded.Length % 4)
                {
                    case 2: padded += "=="; break;
                    case 3: padded += "="; break;
                }

                var json = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
                var claims = JsonSerializer.Deserialize<MyDmcTokenClaims>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (claims == null) return null;

                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (claims.ExpiresAt < now) return null;

                if (string.IsNullOrWhiteSpace(claims.TenantId))
                {
                    claims.TenantId = MyDmcGatewayHeaders.DefaultTenantId;
                }
                if (claims.TenantNumericId <= 0)
                {
                    claims.TenantNumericId = int.TryParse(claims.TenantId, out var parsedTid) && parsedTid > 0
                        ? parsedTid
                        : 1;
                }

                return claims;
            }
            catch
            {
                return null;
            }
        }

        public bool ValidateClusterSecret(string? suppliedSecret)
        {
            if (string.IsNullOrWhiteSpace(suppliedSecret)) return false;
            var suppliedBytes = Encoding.UTF8.GetBytes(suppliedSecret.Trim());
            return CryptographicOperations.FixedTimeEquals(suppliedBytes, _clusterSecretBytes);
        }
    }
}
