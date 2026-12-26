using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Common.Security;

namespace MyDmc.Api.Middleware
{
    public sealed record ResolvedTenantCacheEntry(
        int TenantId,
        string Slug,
        string DisplayName,
        string PlanTier,
        string Status,
        bool IsPrimaryDefault,
        bool LegacyStorageFallbackEnabled,
        string ResolutionSource,
        bool IsControlPlane,
        bool NotFound = false);

    /// <summary>
    /// In-process 4-step deterministic tenant resolver (zero external YARP sidecar needed on MonsterASP).
    /// Step 1: Exact custom domain lookup in [dbo].[Platform_TenantDomains]
    /// Step 2: Subdomain extraction ({slug}.mydmc.ai; admin.mydmc.ai -> SuperAdmin Control Plane)
    /// Step 3: Primary Host Fallback (uno-dmc.cz, site84253.siteasp.net, localhost -> Tenant #001)
    /// Step 4: Cryptographic JWT tid anti-spoof guard is enforced immediately after in MyDmcApiAuthMiddleware.
    /// </summary>
    public class TenantResolutionMiddleware
    {
        public const string TenantHostHeader = "X-Tenant-Host";
        public const string TenantSlugHeader = "X-Tenant-Slug";
        public const string ResolvedTenantIdHeader = "X-Resolved-Tenant-Id";
        public const string ResolvedTenantSlugHeader = "X-Resolved-Tenant-Slug";
        public const string CacheKeyPrefix = "tenant_host_v1:";
        public const string SlugCacheKeyPrefix = "tenant_slug_v1:";

        private static readonly string[] PrimaryFallbackHosts = new[]
        {
            "uno-dmc.cz",
            "www.uno-dmc.cz",
            "site84253.siteasp.net",
            "unodmc.runasp.net",
            "localhost",
            "127.0.0.1"
        };

        private readonly RequestDelegate _next;
        private readonly ILogger<TenantResolutionMiddleware> _logger;

        public TenantResolutionMiddleware(RequestDelegate next, ILogger<TenantResolutionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public static void InvalidateHostCache(IMemoryCache cache, string hostname)
        {
            if (string.IsNullOrWhiteSpace(hostname)) return;
            cache.Remove(CacheKeyPrefix + hostname.Trim().ToLowerInvariant());
        }

        public static void InvalidateSlugCache(IMemoryCache cache, string slug)
        {
            if (string.IsNullOrWhiteSpace(slug)) return;
            cache.Remove(SlugCacheKeyPrefix + slug.Trim().ToLowerInvariant());
        }

        public async Task InvokeAsync(
            HttpContext context,
            ITenantContext tenantContext,
            IMemoryCache memoryCache,
            IWebHostEnvironment env)
        {
            var host = ExtractNormalizedHost(context, env);
            var hasExplicitHostOverride = !string.IsNullOrWhiteSpace(context.Request.Headers[TenantHostHeader].FirstOrDefault()) &&
                (env.IsDevelopment() || env.EnvironmentName.Equals("Testing", StringComparison.OrdinalIgnoreCase));
            var slugHeader = context.Request.Headers[TenantSlugHeader].FirstOrDefault()?.Trim().ToLowerInvariant();
            var isSubdomainHost = host.EndsWith(".mydmc.ai", StringComparison.OrdinalIgnoreCase) &&
                !host.Equals("app.mydmc.ai", StringComparison.OrdinalIgnoreCase) &&
                !host.Equals("www.mydmc.ai", StringComparison.OrdinalIgnoreCase);

            ResolvedTenantCacheEntry? resolved = null;
            if (!hasExplicitHostOverride && !isSubdomainHost && !string.IsNullOrWhiteSpace(slugHeader))
            {
                var slugCacheKey = SlugCacheKeyPrefix + slugHeader;
                if (!memoryCache.TryGetValue(slugCacheKey, out resolved) || resolved == null)
                {
                    resolved = await ResolveBySlugFromDatabaseAsync(slugHeader, context.RequestServices);
                    var dur = resolved.NotFound ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(10);
                    memoryCache.Set(slugCacheKey, resolved, new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = dur,
                        Size = 1
                    });
                }
            }
            else
            {
                var cacheKey = CacheKeyPrefix + host;
                if (!memoryCache.TryGetValue(cacheKey, out resolved) || resolved == null)
                {
                    resolved = await ResolveFromDatabaseAsync(host, context.RequestServices);
                    var cacheDuration = resolved.NotFound ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(10);
                    memoryCache.Set(cacheKey, resolved, new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = cacheDuration,
                        Size = 1
                    });
                }
            }

            if (resolved.NotFound)
            {
                var path = context.Request.Path.Value ?? string.Empty;
                if (path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(
                        "{\"code\":\"TenantNotFound\",\"error\":\"No active DMC tenant matches the requested host.\"}");
                    return;
                }
            }

            tenantContext.SetTenant(
                resolved.TenantId,
                resolved.Slug,
                resolved.DisplayName,
                resolved.ResolutionSource,
                resolved.IsPrimaryDefault,
                resolved.LegacyStorageFallbackEnabled,
                resolved.PlanTier,
                resolved.IsControlPlane);

            // Suspended tenant write-lock (HTTP 423 Locked) while preserving read-only & auth/org/billing access
            if (string.Equals(resolved.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
            {
                var reqPath = (context.Request.Path.Value ?? string.Empty).ToLowerInvariant();
                var isMutation = HttpMethods.IsPost(context.Request.Method) ||
                                 HttpMethods.IsPut(context.Request.Method) ||
                                 HttpMethods.IsPatch(context.Request.Method) ||
                                 HttpMethods.IsDelete(context.Request.Method);
                var isExempt = reqPath.StartsWith("/api/auth/") ||
                               reqPath.StartsWith("/api/platform/") ||
                               reqPath.StartsWith("/api/tenant/organization") ||
                               reqPath.StartsWith("/api/billing/") ||
                               !reqPath.StartsWith("/api/");
                if (isMutation && !isExempt)
                {
                    context.Response.StatusCode = StatusCodes.Status423Locked;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(
                        "{\"code\":\"TenantSuspended\",\"error\":\"Workspace is suspended. Operational mutations are locked.\"}");
                    return;
                }
            }

            context.Response.OnStarting(() =>
            {
                context.Response.Headers[ResolvedTenantIdHeader] = tenantContext.TenantId.ToString();
                context.Response.Headers[ResolvedTenantSlugHeader] = tenantContext.TenantSlug;
                return Task.CompletedTask;
            });

            await _next(context);
        }

        private static string ExtractNormalizedHost(HttpContext context, IWebHostEnvironment env)
        {
            // Allow X-Tenant-Host override in Development/Testing or when gateway secret is provided
            var overrideHost = context.Request.Headers[TenantHostHeader].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(overrideHost) &&
                (env.IsDevelopment() || env.EnvironmentName.Equals("Testing", StringComparison.OrdinalIgnoreCase)))
            {
                return StripPort(overrideHost);
            }

            return StripPort(context.Request.Host.Host);
        }

        private static string StripPort(string rawHost)
        {
            var h = (rawHost ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(h)) return "localhost";
            var colonIdx = h.IndexOf(':');
            if (colonIdx > 0 && !h.StartsWith('['))
            {
                h = h.Substring(0, colonIdx);
            }
            return h;
        }

        private async Task<ResolvedTenantCacheEntry> ResolveBySlugFromDatabaseAsync(string slug, IServiceProvider services)
        {
            var db = services.GetService<MyDmcDbContext>();
            if (db == null)
            {
                return DefaultUnoFallback("NoDbContextFallback");
            }

            try
            {
                var tenant = await db.PlatformTenants.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Slug.ToLower() == slug && t.Status != "Archived");
                if (tenant != null)
                {
                    return new ResolvedTenantCacheEntry(
                        tenant.Id, tenant.Slug, tenant.DisplayName, tenant.PlanTier, tenant.Status,
                        tenant.IsPrimaryDefault, tenant.LegacyStorageFallbackEnabled,
                        "SlugHeader", false);
                }

                return new ResolvedTenantCacheEntry(
                    0, string.Empty, string.Empty, string.Empty, "NotFound",
                    false, false, "SlugHeaderNotFound", false, NotFound: true);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Platform_Tenants slug lookup failed for '{Slug}'", slug);
                return new ResolvedTenantCacheEntry(
                    0, string.Empty, string.Empty, string.Empty, "NotFound",
                    false, false, "SlugHeaderError", false, NotFound: true);
            }
        }

        private async Task<ResolvedTenantCacheEntry> ResolveFromDatabaseAsync(string host, IServiceProvider services)
        {
            var db = services.GetService<MyDmcDbContext>();
            if (db == null)
            {
                return DefaultUnoFallback("NoDbContextFallback");
            }

            try
            {
                // Step 1: Exact Custom Domain / Alias Lookup in [dbo].[Platform_TenantDomains]
                var domainMatch = await db.PlatformTenantDomains
                    .AsNoTracking()
                    .Include(d => d.Tenant)
                    .FirstOrDefaultAsync(d => d.Hostname.ToLower() == host && d.IsVerified);

                if (domainMatch?.Tenant != null &&
                    !string.Equals(domainMatch.Tenant.Status, "Archived", StringComparison.OrdinalIgnoreCase))
                {
                    var t = domainMatch.Tenant;
                    return new ResolvedTenantCacheEntry(
                        t.Id, t.Slug, t.DisplayName, t.PlanTier, t.Status,
                        t.IsPrimaryDefault, t.LegacyStorageFallbackEnabled,
                        "CustomDomain", false);
                }

                // Step 2: Subdomain extraction ({slug}.mydmc.ai)
                const string suffix = ".mydmc.ai";
                if (host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    var slug = host.Substring(0, host.Length - suffix.Length).Trim('.');
                    if (string.Equals(slug, "admin", StringComparison.OrdinalIgnoreCase))
                    {
                        var primary = await db.PlatformTenants.AsNoTracking()
                            .FirstOrDefaultAsync(t => t.IsPrimaryDefault && t.Status == "Active");
                        return new ResolvedTenantCacheEntry(
                            primary?.Id ?? 1,
                            primary?.Slug ?? "uno-dmc",
                            primary?.DisplayName ?? "MyDMC.ai Control Plane",
                            primary?.PlanTier ?? "Enterprise",
                            "Active",
                            true,
                            primary?.LegacyStorageFallbackEnabled ?? true,
                            "ControlPlane",
                            true);
                    }

                    if (!string.IsNullOrWhiteSpace(slug))
                    {
                        var subTenant = await db.PlatformTenants.AsNoTracking()
                            .FirstOrDefaultAsync(t => t.Slug.ToLower() == slug.ToLower() && t.Status != "Archived");
                        if (subTenant != null)
                        {
                            return new ResolvedTenantCacheEntry(
                                subTenant.Id, subTenant.Slug, subTenant.DisplayName, subTenant.PlanTier, subTenant.Status,
                                subTenant.IsPrimaryDefault, subTenant.LegacyStorageFallbackEnabled,
                                "Subdomain", false);
                        }

                        // Unknown *.mydmc.ai subdomain must fail closed (404 TenantNotFound)
                        return new ResolvedTenantCacheEntry(
                            0, string.Empty, string.Empty, string.Empty, "NotFound",
                            false, false, "SubdomainNotFound", false, NotFound: true);
                    }
                }

                // Step 3: Primary Host Fallback (Invisible UNO Cutover on uno-dmc.cz / site84253.siteasp.net / localhost)
                if (PrimaryFallbackHosts.Contains(host, StringComparer.OrdinalIgnoreCase) || !host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    var defaultTenant = await db.PlatformTenants.AsNoTracking()
                        .OrderByDescending(t => t.IsPrimaryDefault)
                        .ThenBy(t => t.Id)
                        .FirstOrDefaultAsync(t => t.Status == "Active");

                    if (defaultTenant != null)
                    {
                        return new ResolvedTenantCacheEntry(
                            defaultTenant.Id, defaultTenant.Slug, defaultTenant.DisplayName, defaultTenant.PlanTier, defaultTenant.Status,
                            defaultTenant.IsPrimaryDefault, defaultTenant.LegacyStorageFallbackEnabled,
                            "PrimaryHostFallback", false);
                    }
                }

                return DefaultUnoFallback("PrimaryHostFallback");
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Platform_Tenants lookup fallback activated for host '{Host}'", host);
                return DefaultUnoFallback("ExceptionFallback");
            }
        }

        private static ResolvedTenantCacheEntry DefaultUnoFallback(string source) =>
            new(1, "uno-dmc", "Uno DMC Czechia", "Enterprise", "Active", true, true, source, false);
    }
}
