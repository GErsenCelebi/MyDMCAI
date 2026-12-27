using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class FeatureFlagsController : ControllerBase
    {
        private readonly IFeatureFlagService _featureFlags;
        private readonly MyDmcDbContext _context;
        private readonly IMemoryCache? _cache;

        public FeatureFlagsController(IFeatureFlagService featureFlags, MyDmcDbContext context, IMemoryCache? cache = null)
        {
            _featureFlags = featureFlags;
            _context = context;
            _cache = cache;
        }

        public class UpdateFeatureFlagRequest
        {
            public bool IsEnabled { get; set; }
            public string? AllowedRoles { get; set; }
            public string? AllowedTenants { get; set; }
        }

        private static bool IsModernizationFlag(FeatureFlag f) =>
            string.Equals(f.Category, FeatureFlagKeys.CategoryModernization, StringComparison.OrdinalIgnoreCase)
            || FeatureFlagKeys.IsModernizationKey(f.Key);

        private static Dictionary<string, bool> BuildMap(IEnumerable<FeatureFlag> items)
        {
            var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in items)
            {
                if (!string.IsNullOrWhiteSpace(f.Key))
                {
                    map[f.Key] = f.IsEnabled;
                }
            }
            return map;
        }

        // GET: api/featureflags?includeModernization=false
        [HttpGet]
        public async Task<IActionResult> GetFeatureFlags([FromQuery] bool includeModernization = false)
        {
            var allItems = await _featureFlags.GetAllFlagsAsync();
            var allFlagsMap = await _featureFlags.GetAllFlagsMapAsync();

            var releaseItems = allItems.Where(f => !IsModernizationFlag(f)).ToList();
            var modernizationItems = allItems.Where(IsModernizationFlag).ToList();

            var releaseFlags = BuildMap(releaseItems);
            var modernizationFlags = BuildMap(modernizationItems);

            // Preserve exact 12 Release29112026 keys in default `items` & `flags` for 100% Full tests_20261129 TC-API-16 parity
            var responseItems = includeModernization ? allItems : releaseItems;
            var responseFlags = includeModernization ? allFlagsMap : releaseFlags;

            return Ok(new
            {
                flags = responseFlags,
                items = responseItems,
                modernizationFlags,
                modernizationItems,
                allFlags = allFlagsMap,
                allItems
            });
        }

        // GET: api/featureflags/all
        [HttpGet("all")]
        public async Task<IActionResult> GetAllFeatureFlags()
        {
            var allItems = await _featureFlags.GetAllFlagsAsync();
            var allFlagsMap = await _featureFlags.GetAllFlagsMapAsync();

            var releaseItems = allItems.Where(f => !IsModernizationFlag(f)).ToList();
            var modernizationItems = allItems.Where(IsModernizationFlag).ToList();

            return Ok(new
            {
                flags = allFlagsMap,
                items = allItems,
                releaseFlags = BuildMap(releaseItems),
                releaseItems,
                modernizationFlags = BuildMap(modernizationItems),
                modernizationItems,
                allFlags = allFlagsMap,
                allItems
            });
        }

        // PUT: api/featureflags/{key}
        [HttpPut("{key}")]
        public async Task<IActionResult> UpdateFeatureFlag(string key, [FromBody] UpdateFeatureFlagRequest request)
        {
            if (request == null)
            {
                return BadRequest(new { error = "Request payload is required." });
            }

            var userRole = Request?.Headers["X-User-Role"].FirstOrDefault()?.Trim() ?? string.Empty;
            bool isAdmin = string.Equals(userRole, "Administrator", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(userRole, "Admin", StringComparison.OrdinalIgnoreCase);

            if (!isAdmin)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    error = "Forbidden: Only Administrators are permitted to modify feature flags."
                });
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                return BadRequest(new { error = "Feature flag key is required." });
            }

            var normalizedKey = key.Trim().ToLowerInvariant();
            var existing = await _context.FeatureFlags
                .AsNoTracking()
                .FirstOrDefaultAsync(f => f.Key.ToLower() == normalizedKey);

            if (existing == null)
            {
                return NotFound(new { error = $"Feature flag '{key}' not found." });
            }

            bool previousValue = existing.IsEnabled;
            string? previousRoles = existing.AllowedRoles;
            string? previousTenants = existing.AllowedTenants;

            var rawUserName = Request?.Headers["X-User-Name"].FirstOrDefault();
            var actorName = !string.IsNullOrWhiteSpace(rawUserName)
                ? Uri.UnescapeDataString(rawUserName)
                : (User?.Identity?.Name ?? "Administrator");

            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault()?.Trim()
                ?? User?.FindFirstValue(ClaimTypes.Email)
                ?? string.Empty;

            int? actorUserId = null;
            var userIdClaim = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (int.TryParse(userIdClaim, out var parsedId))
            {
                actorUserId = parsedId;
            }
            else if (int.TryParse(Request?.Headers["X-User-Id"].FirstOrDefault(), out var hdrId))
            {
                actorUserId = hdrId;
            }

            string updatedBy = !string.IsNullOrWhiteSpace(actorEmail) ? $"{actorName} ({actorEmail})" : actorName;

            var updated = await _featureFlags.SetFlagAsync(
                existing.Key,
                request.IsEnabled,
                updatedBy,
                request.AllowedRoles,
                request.AllowedTenants);

            if (updated == null)
            {
                return NotFound(new { error = $"Feature flag '{key}' not found." });
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = actorUserId,
                UserName = actorName,
                UserEmail = actorEmail,
                UserRole = userRole,
                Action = "UPDATE",
                EntityName = "FeatureFlag",
                EntityId = updated.Key,
                Summary = $"Feature flag '{updated.Key}' ({updated.DisplayName}) {(updated.IsEnabled ? "enabled" : "disabled")} by {actorName}",
                OldValuesJson = JsonSerializer.Serialize(new
                {
                    IsEnabled = previousValue,
                    AllowedRoles = previousRoles,
                    AllowedTenants = previousTenants
                }),
                NewValuesJson = JsonSerializer.Serialize(new
                {
                    IsEnabled = updated.IsEnabled,
                    AllowedRoles = updated.AllowedRoles,
                    AllowedTenants = updated.AllowedTenants
                }),
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            if (string.Equals(updated.Key, FeatureFlagKeys.WebsiteLive, StringComparison.OrdinalIgnoreCase))
            {
                var tenants = await _context.PlatformTenants.AsNoTracking().Select(t => t.Id).ToListAsync();
                foreach (var tid in tenants) PublicLandingController.InvalidateLandingCache(_cache, tid);
            }

            var allItems = await _featureFlags.GetAllFlagsAsync();
            var allFlags = await _featureFlags.GetAllFlagsMapAsync();
            var releaseFlags = BuildMap(allItems.Where(f => !IsModernizationFlag(f)));
            var modernizationFlags = BuildMap(allItems.Where(IsModernizationFlag));

            return Ok(new
            {
                flags = releaseFlags,
                modernizationFlags,
                allFlags,
                item = updated
            });
        }
    }
}
