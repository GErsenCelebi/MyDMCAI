using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ActivityController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        public const int IdleSessionSplitMinutes = 15;

        public ActivityController(MyDmcDbContext context)
        {
            _context = context;
        }

        public static TimeZoneInfo GetPragueTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"); }
            catch
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague"); }
                catch { return TimeZoneInfo.Utc; }
            }
        }

        public static string ToPragueDateString(DateTime utc)
        {
            var ensuredUtc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            var pragueLocal = TimeZoneInfo.ConvertTimeFromUtc(ensuredUtc, GetPragueTimeZone());
            return pragueLocal.ToString("yyyy-MM-dd");
        }

        public static string NormalizeRoutePath(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return "/";
            var trimmed = rawPath.Trim();
            if (trimmed.Length > 480) trimmed = trimmed.Substring(0, 480);
            return trimmed.StartsWith("/") ? trimmed : "/" + trimmed;
        }

        public static string ResolveModuleName(string? routePath, string? explicitModule = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitModule) && !string.Equals(explicitModule, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                return explicitModule.Trim();
            }

            var p = (routePath ?? "/").Trim().ToLowerInvariant();
            if (p.StartsWith("/dashboard/executive")) return "Executive Cockpit";
            if (p.StartsWith("/dashboard")) return "Dashboard";
            if (p.StartsWith("/guide/tours") || p.Contains("tab=excursions")) return "Excursion Sales";
            if (p.Contains("/tours/") && p.StartsWith("/projects/")) return "Tour Details";
            if (p.StartsWith("/projects")) return "Projects";
            if (p.StartsWith("/tours")) return "Tours Board";
            if (p.StartsWith("/tour-calendar")) return "Tour Calendar";
            if (p.StartsWith("/master-data")) return "Master Data";
            if (p.StartsWith("/finance")) return "Finance";
            if (p.StartsWith("/bookings")) return "Bookings";
            if (p.StartsWith("/reports")) return "Reports";
            if (p.StartsWith("/settings")) return "Settings";
            if (p.StartsWith("/audit-logs")) return "Audit Logs";
            return "General";
        }

        private async Task<(int? UserId, string Email, string Name, string Role)> ResolveVerifiedCallerAsync()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? string.Empty).Trim().ToLowerInvariant();
            var rawName = Request?.Headers["X-User-Name"].FirstOrDefault() ?? string.Empty;
            var name = !string.IsNullOrEmpty(rawName) ? Uri.UnescapeDataString(rawName) : email;
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? "User").Trim();

            int? userId = null;
            if (!string.IsNullOrEmpty(email))
            {
                var dbUser = await _context.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Email.ToLower() == email);
                if (dbUser != null)
                {
                    userId = dbUser.Id;
                    if (string.IsNullOrWhiteSpace(name) || name == email) name = dbUser.Name;
                    if (string.IsNullOrWhiteSpace(role) || role == "User") role = dbUser.Role;
                }
            }

            return (userId, email, string.IsNullOrWhiteSpace(name) ? email : name, string.IsNullOrWhiteSpace(role) ? "User" : role);
        }

        // POST: api/Activity/heartbeat
        // Tracks 1 deduplicated active minute per user (prevents multi-tab & multi-device double-counting)
        [HttpPost("heartbeat")]
        public async Task<IActionResult> Heartbeat([FromBody] ActivityHeartbeatRequest? request)
        {
            var caller = await ResolveVerifiedCallerAsync();
            if (string.IsNullOrWhiteSpace(caller.Email))
            {
                return Unauthorized(new { error = "Verified user identity is required for activity tracking." });
            }

            var req = request ?? new ActivityHeartbeatRequest();
            var nowUtc = DateTime.UtcNow;

            // Allow tests/clients within a narrow sanity window? Always trust server clock unless explicitly in Testing env;
            // Server clock prevents clock-skew manipulation.
            var minuteBucketUtc = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, nowUtc.Minute, 0, DateTimeKind.Utc);
            var pragueDate = ToPragueDateString(minuteBucketUtc);
            var routePath = NormalizeRoutePath(req.RoutePath);
            var moduleName = ResolveModuleName(routePath, req.ModuleName);
            var deviceType = string.IsNullOrWhiteSpace(req.DeviceType) ? "Desktop" : req.DeviceType.Trim();
            if (deviceType.Length > 30) deviceType = deviceType.Substring(0, 30);

            var sessionKey = string.IsNullOrWhiteSpace(req.SessionKey)
                ? $"sess-{caller.Email}-{minuteBucketUtc:yyyyMMddHH}"
                : req.SessionKey.Trim();
            if (sessionKey.Length > 100) sessionKey = sessionKey.Substring(0, 100);

            // 1. Server-side 1-minute bucket deduplication: a user can never log >1 active minute in the same UTC clock minute
            bool alreadyRecorded = await _context.UserActivityMinuteBuckets
                .AsNoTracking()
                .AnyAsync(b => b.UserEmail == caller.Email && b.MinuteBucketUtc == minuteBucketUtc);

            bool newlyRecorded = false;
            if (!alreadyRecorded)
            {
                _context.UserActivityMinuteBuckets.Add(new UserActivityMinuteBucket
                {
                    UserId = caller.UserId,
                    UserEmail = caller.Email,
                    UserName = caller.Name,
                    UserRole = caller.Role,
                    MinuteBucketUtc = minuteBucketUtc,
                    PragueDate = pragueDate,
                    ModuleName = moduleName,
                    RoutePath = routePath,
                    DeviceType = deviceType,
                    SessionKey = sessionKey
                });
                newlyRecorded = true;
            }

            // 2. Upsert Session Slice (auto-split if ended or idle gap > 15 min so sleep gaps never inflate session span)
            var session = await _context.UserActivitySessions
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync(s => s.UserEmail == caller.Email && s.SessionKey == sessionKey && s.EndedAtUtc == null);

            if (session != null && (nowUtc - session.LastActiveAtUtc).TotalMinutes > IdleSessionSplitMinutes)
            {
                session.EndedAtUtc = session.LastActiveAtUtc;
                session = null;
            }

            if (session == null)
            {
                session = new UserActivitySession
                {
                    UserId = caller.UserId,
                    UserEmail = caller.Email,
                    UserName = caller.Name,
                    UserRole = caller.Role,
                    SessionKey = sessionKey,
                    StartedAtUtc = nowUtc,
                    LastActiveAtUtc = nowUtc,
                    ActiveSeconds = newlyRecorded ? 60 : 0,
                    HeartbeatCount = 1,
                    DeviceType = deviceType,
                    LastPath = routePath,
                    PrimaryModule = moduleName
                };
                _context.UserActivitySessions.Add(session);
            }
            else
            {
                session.LastActiveAtUtc = nowUtc;
                session.HeartbeatCount += 1;
                session.LastPath = routePath;
                session.PrimaryModule = moduleName;
                session.DeviceType = deviceType;
                if (newlyRecorded)
                {
                    // Strictly cap each increment at 60s so mobile sleep or timer freeze can never inflate active hours
                    session.ActiveSeconds += 60;
                }
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Concurrent multi-tab race on unique (UserEmail, MinuteBucketUtc) index: safe idempotent dedup
                newlyRecorded = false;
            }

            return Ok(new
            {
                recorded = newlyRecorded,
                deduplicated = !newlyRecorded,
                minuteBucketUtc,
                pragueDate,
                moduleName,
                routePath,
                sessionKey
            });
        }

        // POST: api/Activity/end
        [HttpPost("end")]
        public async Task<IActionResult> EndSession([FromBody] ActivityEndRequest? request)
        {
            var caller = await ResolveVerifiedCallerAsync();
            if (string.IsNullOrWhiteSpace(caller.Email))
            {
                return Unauthorized(new { error = "Verified user identity is required." });
            }

            var sessionKey = request?.SessionKey?.Trim();
            if (string.IsNullOrWhiteSpace(sessionKey))
            {
                return Ok(new { ended = false });
            }

            var activeSessions = await _context.UserActivitySessions
                .Where(s => s.UserEmail == caller.Email && s.SessionKey == sessionKey && s.EndedAtUtc == null)
                .ToListAsync();

            var nowUtc = DateTime.UtcNow;
            foreach (var s in activeSessions)
            {
                s.EndedAtUtc = nowUtc;
                if (s.LastActiveAtUtc < s.StartedAtUtc) s.LastActiveAtUtc = nowUtc;
            }

            if (activeSessions.Count > 0)
            {
                await _context.SaveChangesAsync();
            }

            return Ok(new { ended = activeSessions.Count > 0, count = activeSessions.Count });
        }
    }
}
