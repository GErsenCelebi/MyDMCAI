using System.Security.Claims;
using System.Text;
using MyDmc.Common.Security;

namespace MyDmc.Gateway.Middleware
{
    /// <summary>
    /// Centralized edge authentication, anti-spoofing, correlation ID propagation, and downstream
    /// trusted header injection middleware for MyDmc.Gateway (Issues #108, #110).
    /// </summary>
    public class GatewayAuthMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GatewayAuthMiddleware> _logger;

        private static readonly string[] WhitelistedApiPaths =
        {
            "/api/auth/login",
            "/api/health",
            "/gateway/health",
            "/openapi",
            "/scalar",
            "/swagger",
            "/favicon.ico",
            "/logo.png"
        };

        private static readonly string[] AdminOnlyDiagnosticPaths =
        {
            "/api/debug-env",
            "/api/projects/debug-env"
        };

        public GatewayAuthMiddleware(RequestDelegate next, ILogger<GatewayAuthMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(
            HttpContext context,
            IMyDmcTokenValidator tokenValidator,
            ICurrentUserContext currentUser,
            IWebHostEnvironment env)
        {
            // Ensure correlation ID exists and is echoed on every response alongside gateway banner
            var correlationId = context.Request.Headers[MyDmcGatewayHeaders.CorrelationId].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(correlationId))
            {
                correlationId = Guid.NewGuid().ToString("N");
                context.Request.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
            }

            context.Response.OnStarting(() =>
            {
                context.Response.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
                context.Response.Headers[MyDmcGatewayHeaders.GatewayProxy] = MyDmcGatewayHeaders.GatewayProxyBanner;
                return Task.CompletedTask;
            });

            if (HttpMethods.IsOptions(context.Request.Method))
            {
                await _next(context);
                return;
            }

            var path = context.Request.Path.Value ?? string.Empty;

            // Explicitly exclude deprecated template endpoint from gateway routing
            if (path.Equals("/weatherforecast", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/weatherforecast/", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            // Capture dev-only hint headers before stripping all untrusted client identity headers
            string? devRoleHint = null;
            string? devNameHint = null;
            if (env.IsDevelopment())
            {
                devRoleHint = context.Request.Headers[MyDmcGatewayHeaders.UserRole].FirstOrDefault();
                devNameHint = context.Request.Headers[MyDmcGatewayHeaders.UserName].FirstOrDefault();
            }

            // CRITICAL ANTI-SPOOFING: Strip ALL client-supplied identity & cluster-trust headers at the edge
            foreach (var header in MyDmcGatewayHeaders.StrippedClientHeaders)
            {
                context.Request.Headers.Remove(header);
            }

            // Non-API routes (SPA HTML, Next.js RSC .txt, static assets, /gateway/health) pass through
            if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                await _next(context);
                return;
            }

            // Whitelisted API routes (e.g., /api/auth/login) pass through without token
            if (WhitelistedApiPaths.Any(p =>
                    path.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            {
                await _next(context);
                return;
            }

            // Extract token from Authorization: Bearer, X-Auth-Token, or uno_token cookie
            string? token = ExtractToken(context);

            if (string.IsNullOrEmpty(token))
            {
                _logger.LogWarning("[MyDmc.Gateway] Anonymous API request rejected (HTTP 401) on {Path} [CorrId={CorrelationId}]", path, correlationId);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"Unauthorized: Valid authentication token required to access UNO ERP API via MyDmc.Gateway.\"}");
                return;
            }

            var claims = tokenValidator.ValidateToken(token);

            // Dev-only local-session-* token support (strictly forbidden in Production)
            if (claims == null && env.IsDevelopment() && token.StartsWith("local-session-", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var b64 = token.Substring("local-session-".Length);
                    var email = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                    claims = new MyDmcTokenClaims
                    {
                        UserId = 1,
                        Email = email.Trim().ToLowerInvariant(),
                        Name = !string.IsNullOrWhiteSpace(devNameHint) ? SafeUnescape(devNameHint) : email,
                        Role = !string.IsNullOrWhiteSpace(devRoleHint) ? devRoleHint.Trim() : "Administrator",
                        TenantId = MyDmcGatewayHeaders.DefaultTenantId
                    };
                }
                catch
                {
                    claims = null;
                }
            }

            if (claims == null)
            {
                _logger.LogWarning("[MyDmc.Gateway] Invalid or expired token rejected (HTTP 401) on {Path} [CorrId={CorrelationId}]", path, correlationId);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"Unauthorized: Authentication token is invalid or expired.\"}");
                return;
            }

            var tenantId = string.IsNullOrWhiteSpace(claims.TenantId)
                ? MyDmcGatewayHeaders.DefaultTenantId
                : claims.TenantId.Trim();

            // Populate scoped identity context
            currentUser.Populate(
                claims.UserId,
                claims.Email,
                claims.Name,
                claims.Role,
                claims.GuideId,
                tenantId,
                correlationId);

            // Enforce Administrator-only gate on diagnostics endpoints (/api/debug-env, /api/projects/debug-env)
            if (AdminOnlyDiagnosticPaths.Any(p =>
                    path.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            {
                if (!currentUser.IsAdmin)
                {
                    _logger.LogWarning("[MyDmc.Gateway] Non-Admin role '{Role}' rejected (HTTP 403) on diagnostics {Path}", claims.Role, path);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"Forbidden: Administrator role required to access diagnostic endpoints.\"}");
                    return;
                }
            }

            // Inject cryptographically verified downstream headers (UTF-8 URI-escaped X-User-Name + cluster secret)
            context.Request.Headers[MyDmcGatewayHeaders.UserId] = claims.UserId.ToString();
            context.Request.Headers[MyDmcGatewayHeaders.TenantId] = tenantId;
            context.Request.Headers[MyDmcGatewayHeaders.UserRole] = claims.Role;
            context.Request.Headers[MyDmcGatewayHeaders.UserEmail] = claims.Email;
            context.Request.Headers[MyDmcGatewayHeaders.UserName] = Uri.EscapeDataString(claims.Name ?? string.Empty);
            context.Request.Headers[MyDmcGatewayHeaders.CorrelationId] = correlationId;
            context.Request.Headers[MyDmcGatewayHeaders.GatewayKey] = tokenValidator.ClusterSecret;

            if (claims.GuideId.HasValue)
            {
                context.Request.Headers[MyDmcGatewayHeaders.UserGuideId] = claims.GuideId.Value.ToString();
            }
            else
            {
                context.Request.Headers.Remove(MyDmcGatewayHeaders.UserGuideId);
            }

            // Populate ClaimsPrincipal on Gateway HttpContext
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, claims.UserId.ToString()),
                new Claim(ClaimTypes.Name, claims.Name ?? string.Empty),
                new Claim(ClaimTypes.Email, claims.Email ?? string.Empty),
                new Claim(ClaimTypes.Role, claims.Role ?? string.Empty),
                new Claim("tenant_id", tenantId)
            }, "UnoGatewayHmacAuth");

            context.User = new ClaimsPrincipal(identity);

            await _next(context);
        }

        private static string? ExtractToken(HttpContext context)
        {
            var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return authHeader.Substring("Bearer ".Length).Trim();
            }

            var xAuth = context.Request.Headers[MyDmcGatewayHeaders.AuthToken].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(xAuth))
            {
                return xAuth.Trim();
            }

            if (context.Request.Cookies.TryGetValue(MyDmcGatewayHeaders.AuthCookieName, out var cookieToken) &&
                !string.IsNullOrWhiteSpace(cookieToken))
            {
                return cookieToken.Trim();
            }

            return null;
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
