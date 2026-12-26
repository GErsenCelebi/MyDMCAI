using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace MyDmc.Api.Models
{
    public class UserActivitySession : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public int? UserId { get; set; }
        [MaxLength(255)]
        public string UserEmail { get; set; } = string.Empty;
        [MaxLength(255)]
        public string UserName { get; set; } = string.Empty;
        [MaxLength(100)]
        public string UserRole { get; set; } = string.Empty;
        [MaxLength(100)]
        public string SessionKey { get; set; } = string.Empty;
        public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime LastActiveAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? EndedAtUtc { get; set; }
        public int ActiveSeconds { get; set; } = 0;
        public int HeartbeatCount { get; set; } = 0;
        [MaxLength(30)]
        public string DeviceType { get; set; } = "Desktop";
        [MaxLength(500)]
        public string LastPath { get; set; } = "/";
        [MaxLength(100)]
        public string PrimaryModule { get; set; } = "General";
    }

    public class UserActivityMinuteBucket : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        public int Id { get; set; }
        public int? UserId { get; set; }
        [MaxLength(255)]
        public string UserEmail { get; set; } = string.Empty;
        [MaxLength(255)]
        public string UserName { get; set; } = string.Empty;
        [MaxLength(100)]
        public string UserRole { get; set; } = string.Empty;
        public DateTime MinuteBucketUtc { get; set; }
        [MaxLength(10)]
        public string PragueDate { get; set; } = string.Empty; // yyyy-MM-dd in Europe/Prague
        [MaxLength(100)]
        public string ModuleName { get; set; } = "General";
        [MaxLength(500)]
        public string RoutePath { get; set; } = "/";
        [MaxLength(30)]
        public string DeviceType { get; set; } = "Desktop";
        [MaxLength(100)]
        public string SessionKey { get; set; } = string.Empty;
    }

    public class ActivityHeartbeatRequest
    {
        public string SessionKey { get; set; } = string.Empty;
        public string RoutePath { get; set; } = "/";
        public string? ModuleName { get; set; }
        public string DeviceType { get; set; } = "Desktop";
        public DateTime? ClientTimestampUtc { get; set; }
    }

    public class ActivityEndRequest
    {
        public string SessionKey { get; set; } = string.Empty;
    }

    public class UserHoursReportDto
    {
        public string FromDate { get; set; } = string.Empty;
        public string ToDate { get; set; } = string.Empty;
        public string Timezone { get; set; } = "Europe/Prague";
        public int IdleTimeoutMinutes { get; set; } = 10;
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public UserHoursSummaryDto Summary { get; set; } = new();
        public List<UserHoursRowDto> Users { get; set; } = new();
    }

    public class UserHoursSummaryDto
    {
        public int TotalActiveMinutes { get; set; }
        public double TotalActiveHours { get; set; }
        public int TotalSessionSpanMinutes { get; set; }
        public double TotalSessionSpanHours { get; set; }
        public int TotalSessions { get; set; }
        public int TotalAuditActions { get; set; }
        public int ActiveUsersCount { get; set; }
        public int TotalUsersCount { get; set; }
        public double AverageDailyActiveHours { get; set; }
        public string TopModule { get; set; } = "N/A";
        public List<UserModuleUsageDto> ModuleTotals { get; set; } = new();
    }

    public class UserHoursRowDto
    {
        public int? UserId { get; set; }
        public string UserEmail { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string UserRole { get; set; } = string.Empty;
        public int ActiveMinutes { get; set; }
        public double ActiveHours { get; set; }
        public int SessionSpanMinutes { get; set; }
        public double SessionSpanHours { get; set; }
        public int ActiveDays { get; set; }
        public int SessionCount { get; set; }
        public int AuditActionCount { get; set; }
        public string PrimaryModule { get; set; } = "N/A";
        public DateTime? LastSeenUtc { get; set; }
        public List<string> DevicesUsed { get; set; } = new();
        public List<UserModuleUsageDto> Modules { get; set; } = new();
        public List<UserDailyUsageDto> Days { get; set; } = new();
    }

    public class UserModuleUsageDto
    {
        public string ModuleName { get; set; } = string.Empty;
        public int ActiveMinutes { get; set; }
        public double ActiveHours { get; set; }
        public double SharePct { get; set; }
        public List<UserRouteUsageDto> Routes { get; set; } = new();
    }

    public class UserRouteUsageDto
    {
        public string RoutePath { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public int ActiveMinutes { get; set; }
        public double ActiveHours { get; set; }
    }

    public class UserDailyUsageDto
    {
        public string Date { get; set; } = string.Empty;
        public int ActiveMinutes { get; set; }
        public double ActiveHours { get; set; }
        public int SessionSpanMinutes { get; set; }
        public double SessionSpanHours { get; set; }
        public DateTime? FirstSeenUtc { get; set; }
        public DateTime? LastSeenUtc { get; set; }
        public int SessionCount { get; set; }
        public int AuditActionCount { get; set; }
        public string PrimaryModule { get; set; } = "N/A";
        public List<UserModuleUsageDto> Modules { get; set; } = new();
        public List<UserRouteUsageDto> Routes { get; set; } = new();
        public List<UserSessionSliceDto> Sessions { get; set; } = new();
    }

    public class UserSessionSliceDto
    {
        public string SessionKey { get; set; } = string.Empty;
        public DateTime StartedAtUtc { get; set; }
        public DateTime LastActiveAtUtc { get; set; }
        public DateTime? EndedAtUtc { get; set; }
        public int DurationMinutes { get; set; }
        public int ActiveMinutes { get; set; }
        public string DeviceType { get; set; } = "Desktop";
        public string PrimaryModule { get; set; } = "General";
        public string LastPath { get; set; } = "/";
    }
}
