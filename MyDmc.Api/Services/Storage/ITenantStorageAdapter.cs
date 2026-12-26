using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Storage
{
    public interface ITenantStorageAdapter
    {
        string GetTenantRootPath();
        string SanitizeSegment(string raw);
        string ResolveTenantWritePath(params string[] relativeSegments);
        string? ResolveExistingFilePath(string relativeOrAbsolutePath, params string[] fallbackRelativeSegments);
        Task<string> WriteFileAsync(string[] relativeSegments, byte[] content, CancellationToken ct = default);
        Task<string> WriteStreamAsync(string[] relativeSegments, Stream stream, CancellationToken ct = default);
    }

    /// <summary>
    /// Minimal path-jailed tenant storage adapter required by M1 (#31).
    /// Writes strictly inside App_Data/Tenants/{TenantSlug}/ and rejects any traversal attempt.
    /// Reads check the active tenant jail first, then transparently fall back to legacy wwwroot/Storage
    /// ONLY when LegacyStorageFallbackEnabled is true (Tenant #001 = Uno DMC Czechia).
    /// </summary>
    public class TenantStorageAdapter : ITenantStorageAdapter
    {
        private readonly ITenantContext _tenantContext;
        private readonly string _tenantBaseRoot;
        private readonly string _legacyWwwrootStorage;
        private readonly string? _configuredLegacyRoot;

        public TenantStorageAdapter(
            ITenantContext tenantContext,
            IWebHostEnvironment env,
            IConfiguration configuration)
        {
            _tenantContext = tenantContext;
            var configuredTenantRoot = configuration["StorageSettings:TenantRootPath"];
            var contentRoot = string.IsNullOrWhiteSpace(env.ContentRootPath)
                ? Directory.GetCurrentDirectory()
                : env.ContentRootPath;

            _tenantBaseRoot = string.IsNullOrWhiteSpace(configuredTenantRoot)
                ? Path.Combine(contentRoot, "App_Data", "Tenants")
                : (Path.IsPathRooted(configuredTenantRoot)
                    ? configuredTenantRoot
                    : Path.Combine(contentRoot, configuredTenantRoot));

            var webRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
                ? Path.Combine(contentRoot, "wwwroot")
                : env.WebRootPath;

            _legacyWwwrootStorage = Path.GetFullPath(Path.Combine(webRoot, "Storage"));

            var legacyCfg = configuration["StorageSettings:LegacyRootPath"] ?? configuration["StorageSettings:RootPath"];
            if (!string.IsNullOrWhiteSpace(legacyCfg))
            {
                _configuredLegacyRoot = Path.GetFullPath(
                    Path.IsPathRooted(legacyCfg) ? legacyCfg : Path.Combine(contentRoot, legacyCfg));
            }
        }

        public string GetTenantRootPath()
        {
            var safeSlug = SanitizeSegment(_tenantContext.TenantSlug);
            var tenantRoot = Path.GetFullPath(Path.Combine(_tenantBaseRoot, safeSlug));
            var baseFull = EnsureTrailingSeparator(Path.GetFullPath(_tenantBaseRoot));

            if (!tenantRoot.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(tenantRoot, Path.GetFullPath(_tenantBaseRoot), StringComparison.OrdinalIgnoreCase))
            {
                throw new TenantSecurityException($"Invalid tenant storage root escape attempt for '{safeSlug}'.", "StoragePathViolation");
            }

            if (!Directory.Exists(tenantRoot))
            {
                Directory.CreateDirectory(tenantRoot);
            }

            return tenantRoot;
        }

        public string SanitizeSegment(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Unnamed";
            if (raw.Contains("..", StringComparison.Ordinal) || raw.Contains('\0'))
            {
                throw new TenantSecurityException($"Path traversal sequence detected in storage segment '{raw}'.", "StoragePathViolation");
            }

            string sanitized = Regex.Replace(raw, @"[\\/:*?""<>|&()]", "-");
            sanitized = Regex.Replace(sanitized, @"\s+", "-");
            sanitized = Regex.Replace(sanitized, @"-+", "-").Trim('-');
            return string.IsNullOrWhiteSpace(sanitized) ? "Unnamed" : sanitized;
        }

        public string ResolveTenantWritePath(params string[] relativeSegments)
        {
            if (relativeSegments == null || relativeSegments.Length == 0)
            {
                throw new TenantSecurityException("Storage target path cannot be empty.", "StoragePathViolation");
            }

            var tenantRoot = GetTenantRootPath();
            var tenantRootPrefix = EnsureTrailingSeparator(tenantRoot);

            var combined = tenantRoot;
            for (int i = 0; i < relativeSegments.Length; i++)
            {
                var raw = relativeSegments[i] ?? string.Empty;
                if (raw.Contains("..", StringComparison.Ordinal) || raw.Contains('\0') || Path.IsPathRooted(raw))
                {
                    throw new TenantSecurityException($"Storage path traversal rejected: '{raw}'.", "StoragePathViolation");
                }

                var isLast = i == relativeSegments.Length - 1;
                var seg = isLast ? ValidateFileName(raw) : SanitizeSegment(raw);
                combined = Path.Combine(combined, seg);
            }

            var fullTarget = Path.GetFullPath(combined);
            if (!fullTarget.StartsWith(tenantRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new TenantSecurityException($"Storage path escapes tenant jail '{_tenantContext.TenantSlug}'.", "StoragePathViolation");
            }

            return fullTarget;
        }

        public string? ResolveExistingFilePath(string relativeOrAbsolutePath, params string[] fallbackRelativeSegments)
        {
            var tenantRoot = GetTenantRootPath();
            var tenantRootPrefix = EnsureTrailingSeparator(tenantRoot);

            if (!string.IsNullOrWhiteSpace(relativeOrAbsolutePath))
            {
                if (relativeOrAbsolutePath.Contains("..", StringComparison.Ordinal) || relativeOrAbsolutePath.Contains('\0'))
                {
                    throw new TenantSecurityException("Path traversal rejected during storage read.", "StoragePathViolation");
                }

                // 1. Absolute path inside current tenant jail?
                if (Path.IsPathRooted(relativeOrAbsolutePath))
                {
                    var full = Path.GetFullPath(relativeOrAbsolutePath);
                    if (full.StartsWith(tenantRootPrefix, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                    {
                        return full;
                    }

                    // 2. Legacy absolute fallback allowed ONLY for Tenant #001 (LegacyStorageFallbackEnabled)
                    if (_tenantContext.LegacyStorageFallbackEnabled && IsInsideAllowedLegacyRoot(full) && File.Exists(full))
                    {
                        return full;
                    }

                    // Reject cross-tenant absolute paths outright
                    if (!full.StartsWith(tenantRootPrefix, StringComparison.OrdinalIgnoreCase) &&
                        !IsInsideAllowedLegacyRoot(full))
                    {
                        throw new TenantSecurityException("Cross-tenant or out-of-jail storage read denied.", "StoragePathViolation");
                    }
                }
                else
                {
                    var cleanRel = relativeOrAbsolutePath.TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar);
                    var tenantCandidate = Path.GetFullPath(Path.Combine(tenantRoot, cleanRel));
                    if (!tenantCandidate.StartsWith(tenantRootPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new TenantSecurityException("Relative storage read escapes tenant jail.", "StoragePathViolation");
                    }
                    if (File.Exists(tenantCandidate))
                    {
                        return tenantCandidate;
                    }

                    if (_tenantContext.LegacyStorageFallbackEnabled)
                    {
                        var legacyMatch = TryFindInLegacyRoots(cleanRel);
                        if (legacyMatch != null) return legacyMatch;
                    }
                }
            }

            // 3. Segment-based lookup in tenant jail then legacy fallback
            if (fallbackRelativeSegments != null && fallbackRelativeSegments.Length > 0)
            {
                var relPath = Path.Combine(fallbackRelativeSegments);
                if (relPath.Contains("..", StringComparison.Ordinal))
                {
                    throw new TenantSecurityException("Path traversal rejected in fallback storage segments.", "StoragePathViolation");
                }

                var tenantCandidate = Path.GetFullPath(Path.Combine(tenantRoot, relPath));
                if (tenantCandidate.StartsWith(tenantRootPrefix, StringComparison.OrdinalIgnoreCase) && File.Exists(tenantCandidate))
                {
                    return tenantCandidate;
                }

                if (_tenantContext.LegacyStorageFallbackEnabled)
                {
                    return TryFindInLegacyRoots(relPath);
                }
            }

            return null;
        }

        public async Task<string> WriteFileAsync(string[] relativeSegments, byte[] content, CancellationToken ct = default)
        {
            var target = ResolveTenantWritePath(relativeSegments);
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            await File.WriteAllBytesAsync(target, content, ct);
            return target;
        }

        public async Task<string> WriteStreamAsync(string[] relativeSegments, Stream stream, CancellationToken ct = default)
        {
            var target = ResolveTenantWritePath(relativeSegments);
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            if (stream.CanSeek) stream.Position = 0;
            using var fs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            await stream.CopyToAsync(fs, ct);
            return target;
        }

        private string? TryFindInLegacyRoots(string relativePath)
        {
            var wwwrootCand = Path.GetFullPath(Path.Combine(_legacyWwwrootStorage, relativePath));
            if (wwwrootCand.StartsWith(EnsureTrailingSeparator(_legacyWwwrootStorage), StringComparison.OrdinalIgnoreCase) &&
                File.Exists(wwwrootCand))
            {
                return wwwrootCand;
            }

            if (!string.IsNullOrWhiteSpace(_configuredLegacyRoot))
            {
                var cfgCand = Path.GetFullPath(Path.Combine(_configuredLegacyRoot, relativePath));
                if (cfgCand.StartsWith(EnsureTrailingSeparator(_configuredLegacyRoot), StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(cfgCand))
                {
                    return cfgCand;
                }
            }

            return null;
        }

        private bool IsInsideAllowedLegacyRoot(string fullPath)
        {
            if (fullPath.StartsWith(EnsureTrailingSeparator(_legacyWwwrootStorage), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrWhiteSpace(_configuredLegacyRoot) &&
                fullPath.StartsWith(EnsureTrailingSeparator(_configuredLegacyRoot), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private static string ValidateFileName(string raw)
        {
            var name = Path.GetFileName(raw);
            if (string.IsNullOrWhiteSpace(name) || name.Contains("..", StringComparison.Ordinal) || name != raw.Trim())
            {
                throw new TenantSecurityException($"Unsafe file name rejected: '{raw}'.", "StoragePathViolation");
            }
            return name;
        }

        private static string EnsureTrailingSeparator(string path)
        {
            return path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;
        }
    }
}
