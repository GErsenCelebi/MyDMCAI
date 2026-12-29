using System.Security.Claims;
using System.Text;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services
{
    public class MyDmcApiAuthMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<MyDmcApiAuthMiddleware> _logger;

        private static readonly string[] WhitelistedPaths = new[]
        {
            "/api/auth/login",
            "/api/health",
            "/api/tenant/bootstrap",
            "/api/tenant/directory",
            "/api/tenant/logo",
            "/api/platform/organization/logo/file",
            "/api/public/landing-config",
            "/api/public/media",
            "/api/ai-bridge/openapi.json",
            "/openapi",
            "/scalar",
            "/swagger",
            "/favicon.ico",
            "/favicon-16x16.png",
            "/favicon-32x32.png",
            "/apple-touch-icon.png",
            "/icon-192.png",
            "/icon-512.png",
            "/dmsagent-ai-horizontal-dark.png",
            "/dmsagent-ai-horizontal-light.png",
            "/dmsagent-ai-icon-badge.png",
            "/dmsagent-ai-icon-transparent.png",
            "/dmsagent-ai-full-dark.png",
            "/dmsagent-ai-full-transparent.png",
            "/logo.png",
            "/mydmc-logo.svg"
        };

        private static readonly string[] AdminOnlyDiagnosticPaths = new[]
        {
            "/api/debug-env",
            "/api/projects/debug-env"
        };

        public MyDmcApiAuthMiddleware(RequestDelegate next, ILogger<MyDmcApiAuthMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(
            HttpContext context,
            ITokenService tokenService,
            IWebHostEnvironment env,
            IMyDmcTokenValidator? tokenValidator = null,
            ICurrentUserContext? currentUser = null,
            ITenantContext? tenantContext = null)
        {
            var correlationId = context.Request.Headers[MyDmcGatewayHeaders.CorrelationId].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(correlationId))
            {
                correlationId = Guid.NewGuid().ToString("N");
                context.Request.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
            }

            context.Response.OnStarting(() =>
            {
                context.Response.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
                return Task.CompletedTask;
            });

            if (HttpMethods.IsOptions(context.Request.Method))
            {
                await _next(context);
                return;
            }

            var path = context.Request.Path.Value ?? "";

            // Non-API requests (static files, Next.js SPA) are handled by static files and fallback
            if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                await _next(context);
                return;
            }

            // Publicly allowed API paths (e.g. login)
            if (WhitelistedPaths.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase) || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            {
                await _next(context);
                return;
            }

            // Sprint M11 (#72): Pass tenant-bound ChatGPT Bridge API keys to AiBridgeController
            // (which enforces SHA-256 tenant binding, scopes, rate limits, and STRICT human-JWT-only governance).
            if (path.StartsWith("/api/ai-bridge/", StringComparison.OrdinalIgnoreCase))
            {
                var rawBridgeKey = context.Request.Headers["X-Bridge-Api-Key"].FirstOrDefault()?.Trim();
                if (string.IsNullOrWhiteSpace(rawBridgeKey))
                {
                    var hdrAuth = context.Request.Headers["Authorization"].FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(hdrAuth) && hdrAuth.StartsWith("Bearer mydmc_brg_", StringComparison.OrdinalIgnoreCase))
                    {
                        rawBridgeKey = hdrAuth.Substring("Bearer ".Length).Trim();
                    }
                }
                if (!string.IsNullOrWhiteSpace(rawBridgeKey) && rawBridgeKey.StartsWith("mydmc_brg_", StringComparison.OrdinalIgnoreCase))
                {
                    context.Items["IsBridgeApiKeyAuth"] = true;
                    context.Items["BridgeApiKeyRaw"] = rawBridgeKey;
                    await _next(context);
                    return;
                }
            }

            UserTokenClaims? claims = null;

            // 1. Trusted Gateway pass-through: accept verified X-User-* headers ONLY when X-Gateway-Key matches cluster secret (constant-time)
            var suppliedGatewayKey = context.Request.Headers[MyDmcGatewayHeaders.GatewayKey].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(suppliedGatewayKey) && tokenValidator != null && tokenValidator.ValidateClusterSecret(suppliedGatewayKey))
            {
                var gwEmail = context.Request.Headers[MyDmcGatewayHeaders.UserEmail].FirstOrDefault();
                var gwRole = context.Request.Headers[MyDmcGatewayHeaders.UserRole].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(gwEmail) && !string.IsNullOrWhiteSpace(gwRole))
                {
                    var gwNameRaw = context.Request.Headers[MyDmcGatewayHeaders.UserName].FirstOrDefault();
                    var gwTenant = context.Request.Headers[MyDmcGatewayHeaders.TenantId].FirstOrDefault();
                    int.TryParse(context.Request.Headers[MyDmcGatewayHeaders.UserId].FirstOrDefault(), out var gwUserId);
                    int? gwGuideId = int.TryParse(context.Request.Headers[MyDmcGatewayHeaders.UserGuideId].FirstOrDefault(), out var parsedGuideId)
                        ? parsedGuideId
                        : null;

                    claims = new UserTokenClaims
                    {
                        UserId = gwUserId > 0 ? gwUserId : 1,
                        Email = SafeUnescape(gwEmail).Trim().ToLowerInvariant(),
                        Name = !string.IsNullOrWhiteSpace(gwNameRaw) ? SafeUnescape(gwNameRaw).Trim() : gwEmail.Trim(),
                        Role = gwRole.Trim(),
                        GuideId = gwGuideId,
                        TenantId = string.IsNullOrWhiteSpace(gwTenant) ? MyDmcGatewayHeaders.DefaultTenantId : gwTenant.Trim(),
                        TenantNumericId = int.TryParse(gwTenant, out var parsedGwTid) && parsedGwTid > 0 ? parsedGwTid : (tenantContext?.TenantId ?? 1)
                    };
                }
            }

            // 2. Direct API authentication (preserves 100% direct localhost:8001 HMAC Bearer / X-Auth-Token / uno_token cookie compatibility)
            if (claims == null)
            {
                string? token = null;
                var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
                if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    token = authHeader.Substring("Bearer ".Length).Trim();
                }

                if (string.IsNullOrEmpty(token))
                {
                    token = context.Request.Headers[MyDmcGatewayHeaders.AuthToken].FirstOrDefault();
                }

                if (string.IsNullOrEmpty(token) && context.Request.Cookies.TryGetValue(MyDmcGatewayHeaders.AuthCookieName, out var cookieToken))
                {
                    token = cookieToken;
                }

                // [BUG-66 FIX]: Block anonymous API access
                if (string.IsNullOrEmpty(token))
                {
                    _logger.LogWarning("Anonymous API request rejected with HTTP 401 on {Path}", path);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"Unauthorized: Valid authentication token required to access UNO ERP API.\"}");
                    return;
                }

                claims = tokenService.ValidateToken(token);
                if (claims == null && env.IsDevelopment() && token.StartsWith("local-session-", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var b64 = token.Substring("local-session-".Length);
                        var email = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                        var roleHeader = context.Request.Headers[MyDmcGatewayHeaders.UserRole].FirstOrDefault();
                        var nameHeader = context.Request.Headers[MyDmcGatewayHeaders.UserName].FirstOrDefault();
                        claims = new UserTokenClaims
                        {
                            UserId = 1,
                            Email = email,
                            Name = !string.IsNullOrEmpty(nameHeader) ? SafeUnescape(nameHeader) : email,
                            Role = !string.IsNullOrEmpty(roleHeader) ? roleHeader : "Administrator",
                            TenantId = MyDmcGatewayHeaders.DefaultTenantId
                        };
                    }
                    catch { }
                }

                if (claims == null)
                {
                    _logger.LogWarning("Invalid or expired API token rejected with HTTP 401 on {Path}", path);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"Unauthorized: Authentication token is invalid or expired.\"}");
                    return;
                }
            }

            // [#48 HARDENING] Enforce active account status in DB even when presenting a previously issued valid token
            try
            {
                var db = context.RequestServices.GetService<MyDmc.Api.Data.MyDmcDbContext>();
                if (db != null && !string.IsNullOrWhiteSpace(claims.Email))
                {
                    var normEmail = claims.Email.Trim().ToLowerInvariant();
                    var dbUser = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                        Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.Users),
                        u => u.Email.ToLower() == normEmail);
                    if (dbUser != null && !dbUser.IsActive)
                    {
                        _logger.LogWarning("Deactivated user '{Email}' rejected with HTTP 401 on {Path}", normEmail, path);
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync("{\"error\":\"Unauthorized: This user account has been deactivated.\"}");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Skipping DB active-user check for synthetic/test host context.");
            }

            // Step 4 — Cryptographic JWT tid Anti-Spoof Guard
            var resolvedTenantId = (tenantContext != null && tenantContext.TenantId > 0) ? tenantContext.TenantId : 1;
            var tokenTenantId = ResolveNumericTenantId(claims);
            var isAuditedSuperAdminImpersonation =
                string.Equals(claims.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(claims.ImpersonationSessionId);
            var isSuperAdminControlPlaneRequest =
                string.Equals(claims.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
                (path.StartsWith("/api/platform/", StringComparison.OrdinalIgnoreCase) ||
                 path.Equals("/api/platform", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/api/featureflags", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/api/activity/", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/api/auth/profile", StringComparison.OrdinalIgnoreCase));

            if (tenantContext != null && tenantContext.IsResolved && tokenTenantId != resolvedTenantId)
            {
                if (isAuditedSuperAdminImpersonation)
                {
                    tenantContext.EnableSuperAdminBypass(claims.ImpersonationSessionId);
                }
                else if (isSuperAdminControlPlaneRequest)
                {
                    // Allow SuperAdmin control-plane & chrome calls regardless of stale X-Tenant-Slug header;
                    // tenant operational routes like /api/projects still require audited impersonation.
                }
                else
                {
                    _logger.LogWarning(
                        "TenantBoundaryViolation: token tid={TokenTenantId} does not match resolved host tenant={HostTenantId} on {Path}",
                        tokenTenantId, resolvedTenantId, path);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(
                        $"{{\"code\":\"TenantBoundaryViolation\",\"error\":\"Forbidden: Token tenant does not match resolved host tenant.\",\"tokenTenantId\":{tokenTenantId},\"hostTenantId\":{resolvedTenantId}}}");
                    return;
                }
            }

            var tenantId = !string.IsNullOrWhiteSpace(tenantContext?.TenantSlug)
                ? tenantContext.TenantSlug
                : (string.IsNullOrWhiteSpace(claims.TenantId) ? MyDmcGatewayHeaders.DefaultTenantId : claims.TenantId);

            // [BUG-68 FIX]: Overwrite request headers with cryptographically verified identity
            context.Request.Headers[MyDmcGatewayHeaders.UserId] = claims.UserId.ToString();
            context.Request.Headers[MyDmcGatewayHeaders.TenantId] = tenantId;
            context.Request.Headers[MyDmcGatewayHeaders.UserRole] = claims.Role;
            context.Request.Headers[MyDmcGatewayHeaders.UserEmail] = claims.Email;
            context.Request.Headers[MyDmcGatewayHeaders.UserName] = Uri.EscapeDataString(claims.Name ?? string.Empty);
            context.Request.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
            if (claims.GuideId.HasValue)
            {
                context.Request.Headers[MyDmcGatewayHeaders.UserGuideId] = claims.GuideId.Value.ToString();
            }
            else
            {
                context.Request.Headers.Remove(MyDmcGatewayHeaders.UserGuideId);
            }

            // Populate scoped ICurrentUserContext
            currentUser?.Populate(
                claims.UserId,
                claims.Email,
                claims.Name ?? string.Empty,
                claims.Role,
                claims.GuideId,
                tenantId,
                correlationId);

            // Populate ClaimsPrincipal
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, claims.UserId.ToString()),
                new Claim(ClaimTypes.Name, claims.Name ?? string.Empty),
                new Claim(ClaimTypes.Email, claims.Email ?? string.Empty),
                new Claim(ClaimTypes.Role, claims.Role ?? string.Empty),
                new Claim("tenant_id", tenantId),
                new Claim("tid", resolvedTenantId.ToString())
            }, "UnoTokenAuth");

            context.User = new ClaimsPrincipal(identity);

            // Enforce Administrator-only gate on /api/debug-env and /api/projects/debug-env
            if (AdminOnlyDiagnosticPaths.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase) || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            {
                bool isAdmin = string.Equals(claims.Role, "Administrator", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(claims.Role, "Admin", StringComparison.OrdinalIgnoreCase);
                if (!isAdmin)
                {
                    _logger.LogWarning("Non-Admin role '{Role}' rejected with HTTP 403 on diagnostics endpoint {Path}", claims.Role, path);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"Forbidden: Administrator role required to access diagnostic endpoints.\"}");
                    return;
                }
            }

            await _next(context);
        }

        private static int ResolveNumericTenantId(UserTokenClaims claims)
        {
            if (claims.TenantNumericId > 0) return claims.TenantNumericId;
            if (string.IsNullOrWhiteSpace(claims.TenantId)) return 1;
            var raw = claims.TenantId.Trim().ToLowerInvariant();
            if (raw is "default" or "uno-dmc" or "1") return 1;
            return int.TryParse(raw, out var parsed) && parsed > 0 ? parsed : 1;
        }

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
