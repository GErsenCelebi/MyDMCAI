using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReportsController : ControllerBase
    {
        private readonly MyDmcDbContext _context;

        public ReportsController(MyDmcDbContext context)
        {
            _context = context;
        }

        private bool IsReportAuthorized()
        {
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Accountant", StringComparison.OrdinalIgnoreCase);
        }

        private static (string FromDate, string ToDate, DateTime FromUtc, DateTime ToUtcExclusive) ParsePragueDateRange(string? from, string? to)
        {
            var tz = ActivityController.GetPragueTimeZone();
            var nowPrague = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;

            DateTime fromLocal = nowPrague.AddDays(-29);
            DateTime toLocal = nowPrague;

            if (!string.IsNullOrWhiteSpace(from) && DateTime.TryParseExact(from.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedFrom))
            {
                fromLocal = parsedFrom.Date;
            }
            if (!string.IsNullOrWhiteSpace(to) && DateTime.TryParseExact(to.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTo))
            {
                toLocal = parsedTo.Date;
            }

            if (toLocal < fromLocal)
            {
                (fromLocal, toLocal) = (toLocal, fromLocal);
            }

            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), tz);
            var toUtcExclusive = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(toLocal.AddDays(1), DateTimeKind.Unspecified), tz);

            return (fromLocal.ToString("yyyy-MM-dd"), toLocal.ToString("yyyy-MM-dd"), fromUtc, toUtcExclusive);
        }

        private async Task<UserHoursReportDto> BuildUserHoursReportAsync(
            string? from,
            string? to,
            string? role,
            string? search,
            bool includeInactive)
        {
            var (fromDate, toDate, fromUtc, toUtcExclusive) = ParsePragueDateRange(from, to);

            var allUsers = await _context.Users.AsNoTracking().ToListAsync();
            var userByEmail = allUsers
                .Where(u => !string.IsNullOrWhiteSpace(u.Email))
                .GroupBy(u => u.Email.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First());

            var buckets = await _context.UserActivityMinuteBuckets
                .AsNoTracking()
                .Where(b => string.Compare(b.PragueDate, fromDate) >= 0 && string.Compare(b.PragueDate, toDate) <= 0)
                .ToListAsync();

            var sessions = await _context.UserActivitySessions
                .AsNoTracking()
                .Where(s => s.LastActiveAtUtc >= fromUtc && s.StartedAtUtc < toUtcExclusive)
                .ToListAsync();

            var auditLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a => a.Timestamp >= fromUtc && a.Timestamp < toUtcExclusive && !string.IsNullOrEmpty(a.UserEmail))
                .Select(a => new { Email = a.UserEmail.ToLower(), a.Timestamp })
                .ToListAsync();

            // Audit action counts per (email, pragueDate)
            var auditByEmailDate = auditLogs
                .GroupBy(a => (Email: a.Email.Trim().ToLowerInvariant(), Date: ActivityController.ToPragueDateString(a.Timestamp)))
                .ToDictionary(g => g.Key, g => g.Count());

            var auditTotalByEmail = auditLogs
                .GroupBy(a => a.Email.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.Count());

            // Collect universe of emails
            var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in buckets) emails.Add(b.UserEmail.Trim().ToLowerInvariant());
            foreach (var s in sessions) emails.Add(s.UserEmail.Trim().ToLowerInvariant());
            if (includeInactive)
            {
                foreach (var u in allUsers.Where(u => u.IsActive && !string.IsNullOrWhiteSpace(u.Email)))
                {
                    emails.Add(u.Email.Trim().ToLowerInvariant());
                }
            }

            var roleFilter = (role ?? string.Empty).Trim();
            var searchFilter = (search ?? string.Empty).Trim().ToLowerInvariant();

            var userRows = new List<UserHoursRowDto>();

            foreach (var email in emails)
            {
                var uBuckets = buckets.Where(b => string.Equals(b.UserEmail, email, StringComparison.OrdinalIgnoreCase)).ToList();
                var uSessions = sessions.Where(s => string.Equals(s.UserEmail, email, StringComparison.OrdinalIgnoreCase)).ToList();

                userByEmail.TryGetValue(email, out var dbUser);
                var displayName = dbUser?.Name
                    ?? uBuckets.FirstOrDefault()?.UserName
                    ?? uSessions.FirstOrDefault()?.UserName
                    ?? email;
                var userRole = dbUser?.Role
                    ?? uBuckets.FirstOrDefault()?.UserRole
                    ?? uSessions.FirstOrDefault()?.UserRole
                    ?? "User";
                var userId = dbUser?.Id ?? uBuckets.FirstOrDefault()?.UserId ?? uSessions.FirstOrDefault()?.UserId;

                if (!string.IsNullOrEmpty(roleFilter) && !string.Equals(roleFilter, "All", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(userRole, roleFilter, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                if (!string.IsNullOrEmpty(searchFilter))
                {
                    bool matches = displayName.ToLowerInvariant().Contains(searchFilter)
                        || email.Contains(searchFilter)
                        || userRole.ToLowerInvariant().Contains(searchFilter);
                    if (!matches) continue;
                }

                int userActiveMinutes = uBuckets.Count; // Each unique UTC minute bucket = 1 exact active minute

                // Compute per-module SUMs + exact route breakdown for this user
                var userModules = uBuckets
                    .GroupBy(b => string.IsNullOrWhiteSpace(b.ModuleName) ? "General" : b.ModuleName)
                    .Select(mg => new UserModuleUsageDto
                    {
                        ModuleName = mg.Key,
                        ActiveMinutes = mg.Count(),
                        ActiveHours = Math.Round(mg.Count() / 60.0, 2),
                        SharePct = userActiveMinutes > 0 ? Math.Round((mg.Count() * 100.0) / userActiveMinutes, 1) : 0,
                        Routes = mg
                            .GroupBy(b => string.IsNullOrWhiteSpace(b.RoutePath) ? "/" : b.RoutePath)
                            .Select(rg => new UserRouteUsageDto
                            {
                                RoutePath = rg.Key,
                                ModuleName = mg.Key,
                                ActiveMinutes = rg.Count(),
                                ActiveHours = Math.Round(rg.Count() / 60.0, 2)
                            })
                            .OrderByDescending(r => r.ActiveMinutes)
                            .ThenBy(r => r.RoutePath)
                            .ToList()
                    })
                    .OrderByDescending(m => m.ActiveMinutes)
                    .ThenBy(m => m.ModuleName)
                    .ToList();

                // Group sessions by PragueDate of StartedAtUtc
                var sessionsByDate = uSessions
                    .GroupBy(s => ActivityController.ToPragueDateString(s.StartedAtUtc))
                    .ToDictionary(g => g.Key, g => g.ToList());

                var allDatesForUser = new HashSet<string>(uBuckets.Select(b => b.PragueDate));
                foreach (var dk in sessionsByDate.Keys)
                {
                    if (string.Compare(dk, fromDate) >= 0 && string.Compare(dk, toDate) <= 0)
                        allDatesForUser.Add(dk);
                }

                var dailyRows = new List<UserDailyUsageDto>();
                int userTotalSpanMinutes = 0;

                foreach (var dateKey in allDatesForUser.OrderByDescending(d => d))
                {
                    var dBuckets = uBuckets.Where(b => b.PragueDate == dateKey).ToList();
                    sessionsByDate.TryGetValue(dateKey, out var dSessions);
                    dSessions ??= new List<UserActivitySession>();

                    int dayActiveMins = dBuckets.Count;

                    var sessionSlices = dSessions
                        .OrderBy(s => s.StartedAtUtc)
                        .Select(s =>
                        {
                            var endRef = s.EndedAtUtc.HasValue && s.EndedAtUtc.Value > s.LastActiveAtUtc
                                ? s.LastActiveAtUtc
                                : (s.EndedAtUtc ?? s.LastActiveAtUtc);
                            int spanMins = Math.Max(1, (int)Math.Ceiling((endRef - s.StartedAtUtc).TotalMinutes));
                            int sliceActiveMins = Math.Max(1, (int)Math.Round(s.ActiveSeconds / 60.0));
                            return new UserSessionSliceDto
                            {
                                SessionKey = s.SessionKey,
                                StartedAtUtc = DateTime.SpecifyKind(s.StartedAtUtc, DateTimeKind.Utc),
                                LastActiveAtUtc = DateTime.SpecifyKind(s.LastActiveAtUtc, DateTimeKind.Utc),
                                EndedAtUtc = s.EndedAtUtc.HasValue ? DateTime.SpecifyKind(s.EndedAtUtc.Value, DateTimeKind.Utc) : null,
                                DurationMinutes = Math.Max(spanMins, sliceActiveMins),
                                ActiveMinutes = sliceActiveMins,
                                DeviceType = s.DeviceType,
                                PrimaryModule = s.PrimaryModule,
                                LastPath = s.LastPath
                            };
                        })
                        .ToList();

                    DateTime? firstSeen = null;
                    DateTime? lastSeen = null;
                    if (dBuckets.Count > 0)
                    {
                        firstSeen = DateTime.SpecifyKind(dBuckets.Min(b => b.MinuteBucketUtc), DateTimeKind.Utc);
                        lastSeen = DateTime.SpecifyKind(dBuckets.Max(b => b.MinuteBucketUtc).AddMinutes(1), DateTimeKind.Utc);
                    }
                    if (dSessions.Count > 0)
                    {
                        var sMin = DateTime.SpecifyKind(dSessions.Min(s => s.StartedAtUtc), DateTimeKind.Utc);
                        var sMax = DateTime.SpecifyKind(dSessions.Max(s => s.LastActiveAtUtc), DateTimeKind.Utc);
                        if (!firstSeen.HasValue || sMin < firstSeen.Value) firstSeen = sMin;
                        if (!lastSeen.HasValue || sMax > lastSeen.Value) lastSeen = sMax;
                    }

                    int daySpanMins = sessionSlices.Count > 0
                        ? sessionSlices.Sum(s => s.DurationMinutes)
                        : dayActiveMins;
                    if (daySpanMins < dayActiveMins) daySpanMins = dayActiveMins;
                    userTotalSpanMinutes += daySpanMins;

                    var dayModules = dBuckets
                        .GroupBy(b => string.IsNullOrWhiteSpace(b.ModuleName) ? "General" : b.ModuleName)
                        .Select(mg => new UserModuleUsageDto
                        {
                            ModuleName = mg.Key,
                            ActiveMinutes = mg.Count(),
                            ActiveHours = Math.Round(mg.Count() / 60.0, 2),
                            SharePct = dayActiveMins > 0 ? Math.Round((mg.Count() * 100.0) / dayActiveMins, 1) : 0
                        })
                        .OrderByDescending(m => m.ActiveMinutes)
                        .ToList();

                    var dayRoutes = dBuckets
                        .GroupBy(b => new { Path = string.IsNullOrWhiteSpace(b.RoutePath) ? "/" : b.RoutePath, Mod = string.IsNullOrWhiteSpace(b.ModuleName) ? "General" : b.ModuleName })
                        .Select(rg => new UserRouteUsageDto
                        {
                            RoutePath = rg.Key.Path,
                            ModuleName = rg.Key.Mod,
                            ActiveMinutes = rg.Count(),
                            ActiveHours = Math.Round(rg.Count() / 60.0, 2)
                        })
                        .OrderByDescending(r => r.ActiveMinutes)
                        .ToList();

                    auditByEmailDate.TryGetValue((email, dateKey), out int dayAuditCount);

                    dailyRows.Add(new UserDailyUsageDto
                    {
                        Date = dateKey,
                        ActiveMinutes = dayActiveMins,
                        ActiveHours = Math.Round(dayActiveMins / 60.0, 2),
                        SessionSpanMinutes = daySpanMins,
                        SessionSpanHours = Math.Round(daySpanMins / 60.0, 2),
                        FirstSeenUtc = firstSeen,
                        LastSeenUtc = lastSeen,
                        SessionCount = Math.Max(sessionSlices.Count, dayActiveMins > 0 ? 1 : 0),
                        AuditActionCount = dayAuditCount,
                        PrimaryModule = dayModules.FirstOrDefault()?.ModuleName ?? "N/A",
                        Modules = dayModules,
                        Routes = dayRoutes,
                        Sessions = sessionSlices
                    });
                }

                DateTime? userLastSeen = dailyRows.Where(d => d.LastSeenUtc.HasValue).Select(d => d.LastSeenUtc).OrderByDescending(d => d).FirstOrDefault();
                var devices = uBuckets.Select(b => b.DeviceType)
                    .Concat(uSessions.Select(s => s.DeviceType))
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                auditTotalByEmail.TryGetValue(email, out int userAuditCount);

                userRows.Add(new UserHoursRowDto
                {
                    UserId = userId,
                    UserEmail = email,
                    UserName = displayName,
                    UserRole = userRole,
                    ActiveMinutes = userActiveMinutes,
                    ActiveHours = Math.Round(userActiveMinutes / 60.0, 2),
                    SessionSpanMinutes = userTotalSpanMinutes,
                    SessionSpanHours = Math.Round(userTotalSpanMinutes / 60.0, 2),
                    ActiveDays = dailyRows.Count(d => d.ActiveMinutes > 0),
                    SessionCount = dailyRows.Sum(d => d.SessionCount),
                    AuditActionCount = userAuditCount,
                    PrimaryModule = userModules.FirstOrDefault()?.ModuleName ?? "N/A",
                    LastSeenUtc = userLastSeen,
                    DevicesUsed = devices,
                    Modules = userModules,
                    Days = dailyRows
                });
            }

            userRows = userRows
                .OrderByDescending(u => u.ActiveMinutes)
                .ThenByDescending(u => u.AuditActionCount)
                .ThenBy(u => u.UserName)
                .ToList();

            // Grand Total SUMs across all filtered users
            int grandActiveMins = userRows.Sum(u => u.ActiveMinutes);
            int grandSpanMins = userRows.Sum(u => u.SessionSpanMinutes);
            int grandSessions = userRows.Sum(u => u.SessionCount);
            int grandAudits = userRows.Sum(u => u.AuditActionCount);
            int activeUsersCount = userRows.Count(u => u.ActiveMinutes > 0);
            int distinctActiveDays = userRows.SelectMany(u => u.Days).Where(d => d.ActiveMinutes > 0).Select(d => d.Date).Distinct().Count();

            var filteredEmailSet = new HashSet<string>(userRows.Select(u => u.UserEmail), StringComparer.OrdinalIgnoreCase);
            var moduleTotals = buckets
                .Where(b => filteredEmailSet.Contains(b.UserEmail))
                .GroupBy(b => string.IsNullOrWhiteSpace(b.ModuleName) ? "General" : b.ModuleName)
                .Select(mg => new UserModuleUsageDto
                {
                    ModuleName = mg.Key,
                    ActiveMinutes = mg.Count(),
                    ActiveHours = Math.Round(mg.Count() / 60.0, 2),
                    SharePct = grandActiveMins > 0 ? Math.Round((mg.Count() * 100.0) / grandActiveMins, 1) : 0
                })
                .OrderByDescending(m => m.ActiveMinutes)
                .ToList();

            return new UserHoursReportDto
            {
                FromDate = fromDate,
                ToDate = toDate,
                Timezone = "Europe/Prague",
                IdleTimeoutMinutes = 10,
                GeneratedAtUtc = DateTime.UtcNow,
                Summary = new UserHoursSummaryDto
                {
                    TotalActiveMinutes = grandActiveMins,
                    TotalActiveHours = Math.Round(grandActiveMins / 60.0, 2),
                    TotalSessionSpanMinutes = grandSpanMins,
                    TotalSessionSpanHours = Math.Round(grandSpanMins / 60.0, 2),
                    TotalSessions = grandSessions,
                    TotalAuditActions = grandAudits,
                    ActiveUsersCount = activeUsersCount,
                    TotalUsersCount = userRows.Count,
                    AverageDailyActiveHours = distinctActiveDays > 0 ? Math.Round((grandActiveMins / 60.0) / distinctActiveDays, 2) : 0,
                    TopModule = moduleTotals.FirstOrDefault()?.ModuleName ?? "N/A",
                    ModuleTotals = moduleTotals
                },
                Users = userRows
            };
        }

        // GET: api/Reports/user-hours?from=2026-11-01&to=2026-11-24&role=All&includeInactive=true
        [HttpGet("user-hours")]
        public async Task<IActionResult> GetUserHoursReport(
            [FromQuery] string? from = null,
            [FromQuery] string? to = null,
            [FromQuery] string? role = null,
            [FromQuery] string? search = null,
            [FromQuery] bool includeInactive = true)
        {
            if (!IsReportAuthorized())
            {
                return StatusCode(403, new { error = "Access denied. Reports module is restricted to Administrators and Managers." });
            }

            var report = await BuildUserHoursReportAsync(from, to, role, search, includeInactive);
            return Ok(report);
        }

        // GET: api/Reports/user-hours/export?from=2026-11-01&to=2026-11-24&role=All
        [HttpGet("user-hours/export")]
        public async Task<IActionResult> ExportUserHoursReport(
            [FromQuery] string? from = null,
            [FromQuery] string? to = null,
            [FromQuery] string? role = null,
            [FromQuery] string? search = null,
            [FromQuery] bool includeInactive = true)
        {
            if (!IsReportAuthorized())
            {
                return StatusCode(403, new { error = "Access denied. Reports export is restricted to Administrators and Managers." });
            }

            var report = await BuildUserHoursReportAsync(from, to, role, search, includeInactive);

            using var wb = new XLWorkbook();

            // Sheet 1: User Summary (SUMs)
            var ws1 = wb.Worksheets.Add("User Summary (SUMs)");
            string[] headers1 = { "User Name", "Email", "Role", "Active Hours", "Active Mins", "Session Span (Hrs)", "Active Days", "Sessions", "Audit Actions", "Primary Module", "Devices", "Last Seen (UTC)" };
            for (int c = 0; c < headers1.Length; c++)
            {
                var cell = ws1.Cell(1, c + 1);
                cell.Value = headers1[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
                cell.Style.Font.FontColor = XLColor.White;
            }

            int r1 = 2;
            foreach (var u in report.Users)
            {
                ws1.Cell(r1, 1).Value = u.UserName;
                ws1.Cell(r1, 2).Value = u.UserEmail;
                ws1.Cell(r1, 3).Value = u.UserRole;
                ws1.Cell(r1, 4).Value = u.ActiveHours;
                ws1.Cell(r1, 5).Value = u.ActiveMinutes;
                ws1.Cell(r1, 6).Value = u.SessionSpanHours;
                ws1.Cell(r1, 7).Value = u.ActiveDays;
                ws1.Cell(r1, 8).Value = u.SessionCount;
                ws1.Cell(r1, 9).Value = u.AuditActionCount;
                ws1.Cell(r1, 10).Value = u.PrimaryModule;
                ws1.Cell(r1, 11).Value = string.Join(", ", u.DevicesUsed);
                ws1.Cell(r1, 12).Value = u.LastSeenUtc?.ToString("yyyy-MM-dd HH:mm") ?? "-";
                r1++;
            }

            // Grand Total SUM row
            ws1.Cell(r1, 1).Value = "GRAND TOTAL (SUM)";
            ws1.Cell(r1, 4).Value = report.Summary.TotalActiveHours;
            ws1.Cell(r1, 5).Value = report.Summary.TotalActiveMinutes;
            ws1.Cell(r1, 6).Value = report.Summary.TotalSessionSpanHours;
            ws1.Cell(r1, 8).Value = report.Summary.TotalSessions;
            ws1.Cell(r1, 9).Value = report.Summary.TotalAuditActions;
            ws1.Row(r1).Style.Font.Bold = true;
            ws1.Row(r1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            ws1.Columns().AdjustToContents();

            // Sheet 2: Daily Breakdown
            var ws2 = wb.Worksheets.Add("Daily Breakdown");
            string[] headers2 = { "Date (Prague)", "User Name", "Email", "Role", "Active Hours", "Active Mins", "Session Span (Hrs)", "Sessions", "Audit Actions", "Primary Module", "First Seen (UTC)", "Last Seen (UTC)" };
            for (int c = 0; c < headers2.Length; c++)
            {
                var cell = ws2.Cell(1, c + 1);
                cell.Value = headers2[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
                cell.Style.Font.FontColor = XLColor.White;
            }
            int r2 = 2;
            foreach (var u in report.Users)
            {
                foreach (var d in u.Days)
                {
                    ws2.Cell(r2, 1).Value = d.Date;
                    ws2.Cell(r2, 2).Value = u.UserName;
                    ws2.Cell(r2, 3).Value = u.UserEmail;
                    ws2.Cell(r2, 4).Value = u.UserRole;
                    ws2.Cell(r2, 5).Value = d.ActiveHours;
                    ws2.Cell(r2, 6).Value = d.ActiveMinutes;
                    ws2.Cell(r2, 7).Value = d.SessionSpanHours;
                    ws2.Cell(r2, 8).Value = d.SessionCount;
                    ws2.Cell(r2, 9).Value = d.AuditActionCount;
                    ws2.Cell(r2, 10).Value = d.PrimaryModule;
                    ws2.Cell(r2, 11).Value = d.FirstSeenUtc?.ToString("HH:mm") ?? "-";
                    ws2.Cell(r2, 12).Value = d.LastSeenUtc?.ToString("HH:mm") ?? "-";
                    r2++;
                }
            }
            ws2.Columns().AdjustToContents();

            // Sheet 3: Module & Route Granularity
            var ws3 = wb.Worksheets.Add("Module & Route Detail");
            string[] headers3 = { "User Name", "Email", "Module", "Screen Route", "Active Hours", "Active Mins" };
            for (int c = 0; c < headers3.Length; c++)
            {
                var cell = ws3.Cell(1, c + 1);
                cell.Value = headers3[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
                cell.Style.Font.FontColor = XLColor.White;
            }
            int r3 = 2;
            foreach (var u in report.Users)
            {
                foreach (var m in u.Modules)
                {
                    foreach (var rt in m.Routes)
                    {
                        ws3.Cell(r3, 1).Value = u.UserName;
                        ws3.Cell(r3, 2).Value = u.UserEmail;
                        ws3.Cell(r3, 3).Value = m.ModuleName;
                        ws3.Cell(r3, 4).Value = rt.RoutePath;
                        ws3.Cell(r3, 5).Value = rt.ActiveHours;
                        ws3.Cell(r3, 6).Value = rt.ActiveMinutes;
                        r3++;
                    }
                }
            }
            ws3.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            var fileName = $"UNO_ERP_User_Hours_Report_{report.FromDate}_to_{report.ToDate}.xlsx";
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        // R1: Customer AR Aging
        [HttpGet("ar-aging")]
        public async Task<IActionResult> GetArAging(
            [FromQuery] DateTime? asOf = null,
            [FromQuery] int? clientId = null,
            [FromQuery] int? projectId = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view AR Aging reports." });

            var svc = new CashFlowPhase1ReportsService(_context);
            return Ok(await svc.BuildArAgingReportAsync(asOf, clientId, projectId));
        }

        [HttpGet("ar-aging/export")]
        public async Task<IActionResult> ExportArAging(
            [FromQuery] DateTime? asOf = null,
            [FromQuery] int? clientId = null,
            [FromQuery] int? projectId = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowPhase1ReportsService(_context);
            var report = await svc.BuildArAgingReportAsync(asOf, clientId, projectId);
            return File(svc.ExportArAgingXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"UNO_ERP_R1_AR_Aging_{report.AsOfDate:yyyyMMdd}.xlsx");
        }

        // R2: Supplier AP Maturity & Prepayment Schedule
        [HttpGet("ap-maturity")]
        public async Task<IActionResult> GetApMaturity(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string? supplierType = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view AP Maturity reports." });

            var svc = new CashFlowPhase1ReportsService(_context);
            return Ok(await svc.BuildApMaturityReportAsync(from, to, supplierType));
        }

        [HttpGet("ap-maturity/export")]
        public async Task<IActionResult> ExportApMaturity(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string? supplierType = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowPhase1ReportsService(_context);
            var report = await svc.BuildApMaturityReportAsync(from, to, supplierType);
            return File(svc.ExportApMaturityXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R2_AP_Maturity.xlsx");
        }

        // R3: Planned vs Actual Cash Variance
        [HttpGet("cash-variance")]
        public async Task<IActionResult> GetCashVariance(
            [FromQuery] int? projectId = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view Cash Variance reports." });

            var svc = new CashFlowPhase1ReportsService(_context);
            return Ok(await svc.BuildCashVarianceReportAsync(projectId, from, to));
        }

        [HttpGet("cash-variance/export")]
        public async Task<IActionResult> ExportCashVariance(
            [FromQuery] int? projectId = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowPhase1ReportsService(_context);
            var report = await svc.BuildCashVarianceReportAsync(projectId, from, to);
            return File(svc.ExportCashVarianceXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R3_Cash_Variance.xlsx");
        }

        // R4: Treasury Position & Multi-Account Ledger (Sprint 10 — Issue #143)
        [HttpGet("treasury-position")]
        [HttpGet("treasury-ledger")]
        public async Task<IActionResult> GetTreasuryPosition(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] int? accountId = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view Treasury Position reports." });

            var svc = new CashFlowPhase2ReportsService(_context);
            return Ok(await svc.BuildTreasuryPositionReportAsync(from, to, accountId));
        }

        [HttpGet("treasury-position/export")]
        [HttpGet("treasury-ledger/export")]
        public async Task<IActionResult> ExportTreasuryPosition(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] int? accountId = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowPhase2ReportsService(_context);
            var report = await svc.BuildTreasuryPositionReportAsync(from, to, accountId);
            return File(svc.ExportTreasuryPositionXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R4_Treasury_Position.xlsx");
        }

        // R5: Corporate OPEX Burn & Net Operating Cash Flow (Sprint 10 — Issue #144 Strict Payroll RBAC)
        [HttpGet("opex-burn")]
        [HttpGet("corporate-cashflow")]
        public async Task<IActionResult> GetCorporateCashFlow(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view Corporate OPEX reports." });

            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? "Manager").Trim();
            var svc = new CashFlowPhase2ReportsService(_context);
            return Ok(await svc.BuildCorporateCashFlowReportAsync(from, to, role));
        }

        [HttpGet("opex-burn/export")]
        [HttpGet("corporate-cashflow/export")]
        public async Task<IActionResult> ExportCorporateCashFlow(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? "Manager").Trim();
            var svc = new CashFlowPhase2ReportsService(_context);
            var report = await svc.BuildCorporateCashFlowReportAsync(from, to, role);
            return File(svc.ExportCorporateCashFlowXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R5_Corporate_CashFlow_OPEX.xlsx");
        }

        // R6: Liquidity Calendar (Sprint 12 — Issue #147)
        [HttpGet("liquidity-calendar")]
        public async Task<IActionResult> GetLiquidityCalendar(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string granularity = "weekly",
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view Liquidity Calendar." });

            var svc = new CashFlowForecastService(_context);
            return Ok(await svc.BuildLiquidityCalendarAsync(from, to, granularity, includeProposals, proposalProbabilityPct));
        }

        [HttpGet("liquidity-calendar/export")]
        public async Task<IActionResult> ExportLiquidityCalendar(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string granularity = "weekly",
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowForecastService(_context);
            var report = await svc.BuildLiquidityCalendarAsync(from, to, granularity, includeProposals, proposalProbabilityPct);
            return File(svc.ExportLiquidityCalendarXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R6_Liquidity_Calendar.xlsx");
        }

        // R7: Rolling Cash-Flow Forecast & Deficit Early-Warning Radar (Sprint 12 — Issue #147)
        [HttpGet("rolling-forecast")]
        public async Task<IActionResult> GetRollingForecast(
            [FromQuery] int horizonDays = 90,
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can view Rolling Cash-Flow Forecast." });

            var svc = new CashFlowForecastService(_context);
            return Ok(await svc.BuildRollingForecastAsync(horizonDays, includeProposals, proposalProbabilityPct));
        }

        [HttpGet("rolling-forecast/export")]
        public async Task<IActionResult> ExportRollingForecast(
            [FromQuery] int horizonDays = 90,
            [FromQuery] bool includeProposals = true,
            [FromQuery] decimal proposalProbabilityPct = 50m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new CashFlowForecastService(_context);
            var report = await svc.BuildRollingForecastAsync(horizonDays, includeProposals, proposalProbabilityPct);
            return File(svc.ExportRollingForecastXlsx(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"UNO_ERP_R7_Rolling_Forecast_{report.HorizonDays}d.xlsx");
        }

        // R8: What-If Cash-Flow Stress Scenario Comparison (Sprint 13 — Issue #150)
        [HttpGet("what-if")]
        public async Task<IActionResult> GetWhatIfReport(
            [FromQuery] int horizonDays = 90,
            [FromQuery] int arDelayDays = 0,
            [FromQuery] decimal fxShockPctCzk = 0m,
            [FromQuery] decimal fxShockPctUsd = 0m,
            [FromQuery] decimal proposalDeltaPct = 0m,
            [FromQuery] int apDeferralDays = 0,
            [FromQuery] decimal opexDeltaPct = 0m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied: Only Administrators, Managers, and Accountants can run What-If Scenario Simulator." });

            var svc = new WhatIfScenarioService(_context);
            return Ok(await svc.SimulateAsync(new WhatIfSimulationRequest
            {
                HorizonDays = horizonDays,
                ArCollectionDelayDays = arDelayDays,
                FxShockPctCzk = fxShockPctCzk,
                FxShockPctUsd = fxShockPctUsd,
                ProposalConversionDeltaPct = proposalDeltaPct,
                ApDeferralDays = apDeferralDays,
                OpexDeltaPct = opexDeltaPct
            }));
        }

        [HttpGet("what-if/export")]
        public async Task<IActionResult> ExportWhatIfReport(
            [FromQuery] int horizonDays = 90,
            [FromQuery] int arDelayDays = 0,
            [FromQuery] decimal fxShockPctCzk = 0m,
            [FromQuery] decimal fxShockPctUsd = 0m,
            [FromQuery] decimal proposalDeltaPct = 0m,
            [FromQuery] int apDeferralDays = 0,
            [FromQuery] decimal opexDeltaPct = 0m)
        {
            if (!IsReportAuthorized())
                return StatusCode(403, new { error = "Access Denied." });

            var svc = new WhatIfScenarioService(_context);
            var sim = await svc.SimulateAsync(new WhatIfSimulationRequest
            {
                HorizonDays = horizonDays,
                ArCollectionDelayDays = arDelayDays,
                FxShockPctCzk = fxShockPctCzk,
                FxShockPctUsd = fxShockPctUsd,
                ProposalConversionDeltaPct = proposalDeltaPct,
                ApDeferralDays = apDeferralDays,
                OpexDeltaPct = opexDeltaPct
            });
            return File(svc.ExportWhatIfReportXlsx(sim), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "UNO_ERP_R8_WhatIf_Scenario.xlsx");
        }
    }
}
