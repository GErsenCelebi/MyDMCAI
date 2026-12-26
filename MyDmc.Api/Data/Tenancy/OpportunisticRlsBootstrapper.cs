using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MyDmc.Api.Data.Tenancy
{
    public sealed record RlsActivationResult(bool Active, string Mode, int ProtectedTablesCount, string Message);

    public static class OpportunisticRlsBootstrapper
    {
        public static RlsActivationResult LastResult { get; private set; } =
            new(false, "Pending", 0, "RLS bootstrap not yet executed.");

        public static readonly string[] CoreProtectedTables = new[]
        {
            "Projects",
            "Tours",
            "TourServices",
            "Passengers",
            "Invoices",
            "CashflowMilestones",
            "Users",
            "Hotels",
            "Clients",
            "AuditLogs"
        };

        public static async Task<RlsActivationResult> ApplyAsync(
            MyDmcDbContext db,
            IConfiguration configuration,
            ILogger logger,
            CancellationToken ct = default)
        {
            if (!db.Database.IsSqlServer())
            {
                LastResult = new RlsActivationResult(false, "Rings1To3_NonSqlServer", 0, "Non-SQL Server provider; Rings 1-3 Active.");
                return LastResult;
            }

            if (configuration.GetValue<bool>("MultiTenancy:SimulateRestrictedSharedMssql"))
            {
                logger.LogInformation("Ring 4: Native MSSQL RLS skipped (MultiTenancy:SimulateRestrictedSharedMssql=true); Rings 1-3 Active.");
                LastResult = new RlsActivationResult(
                    false,
                    "Rings1To3_SimulatedRestricted",
                    0,
                    "Simulated restricted shared MSSQL mode; Rings 1-3 Active.");
                return LastResult;
            }

            var conn = db.Database.GetDbConnection();
            var openedHere = false;
            try
            {
                if (conn.State != ConnectionState.Open)
                {
                    await conn.OpenAsync(ct);
                    openedHere = true;
                }

                // Check permission without throwing on restricted MonsterASP shared MSSQL logins
                int hasPerm = 0;
                await using (var permCmd = conn.CreateCommand())
                {
                    permCmd.CommandText = "SELECT CAST(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'ALTER ANY SECURITY POLICY') AS int);";
                    var obj = await permCmd.ExecuteScalarAsync(ct);
                    hasPerm = obj != null && obj != DBNull.Value ? Convert.ToInt32(obj) : 0;
                }

                if (hasPerm != 1)
                {
                    logger.LogInformation("Ring 4: Native MSSQL RLS skipped (restricted shared MSSQL login); Rings 1-3 Active.");
                    LastResult = new RlsActivationResult(
                        false,
                        "Rings1To3_RestrictedLogin",
                        0,
                        "Shared MSSQL login lacks ALTER ANY SECURITY POLICY; Rings 1-3 Active.");
                    return LastResult;
                }

                // Determine which core tables exist with a TenantId column
                var eligibleTables = new List<string>();
                foreach (var tbl in CoreProtectedTables)
                {
                    await using var chkCmd = conn.CreateCommand();
                    chkCmd.CommandText =
                        "SELECT CASE WHEN EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[" + tbl + "]') AND name = N'TenantId') THEN 1 ELSE 0 END;";
                    var exists = Convert.ToInt32(await chkCmd.ExecuteScalarAsync(ct));
                    if (exists == 1)
                    {
                        eligibleTables.Add(tbl);
                    }
                }

                if (eligibleTables.Count == 0)
                {
                    LastResult = new RlsActivationResult(false, "Rings1To3_NoEligibleTables", 0, "No eligible tables found for RLS.");
                    return LastResult;
                }

                // Drop existing policy first so predicate TVF can be safely recreated/updated
                var dropPolicySql = @"
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'MyDmcTenantIsolationPolicy')
    DROP SECURITY POLICY [dbo].[MyDmcTenantIsolationPolicy];";
                await ExecuteDdlAsync(conn, dropPolicySql, ct);

                var createFnSql = @"
IF OBJECT_ID(N'[dbo].[fn_MyDmcTenantAccessPredicate]', N'IF') IS NOT NULL
    DROP FUNCTION [dbo].[fn_MyDmcTenantAccessPredicate];";
                await ExecuteDdlAsync(conn, createFnSql, ct);

                var fnBodySql = @"
CREATE FUNCTION [dbo].[fn_MyDmcTenantAccessPredicate](@TenantId int)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_accessResult
WHERE
    CAST(SESSION_CONTEXT(N'IsSuperAdminBypass') AS int) = 1
    OR SESSION_CONTEXT(N'TenantId') IS NULL
    OR @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS int);";
                await ExecuteDdlAsync(conn, fnBodySql, ct);

                var sb = new StringBuilder();
                sb.AppendLine("CREATE SECURITY POLICY [dbo].[MyDmcTenantIsolationPolicy]");
                for (int i = 0; i < eligibleTables.Count; i++)
                {
                    var t = eligibleTables[i];
                    sb.AppendLine($"    ADD FILTER PREDICATE [dbo].[fn_MyDmcTenantAccessPredicate]([TenantId]) ON [dbo].[{t}],");
                    sb.Append($"    ADD BLOCK PREDICATE [dbo].[fn_MyDmcTenantAccessPredicate]([TenantId]) ON [dbo].[{t}]");
                    if (i < eligibleTables.Count - 1) sb.AppendLine(",");
                    else sb.AppendLine();
                }
                sb.AppendLine("WITH (STATE = ON);");
                await ExecuteDdlAsync(conn, sb.ToString(), ct);

                logger.LogInformation("Ring 4: Native MSSQL RLS Active across {Count} core tables.", eligibleTables.Count);
                LastResult = new RlsActivationResult(
                    true,
                    "Rings1To4_NativeRlsActive",
                    eligibleTables.Count,
                    $"Ring 4 Native MSSQL RLS active on {eligibleTables.Count} tables.");
                return LastResult;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Ring 4: Native MSSQL RLS bootstrap skipped due to DDL constraint; Rings 1-3 remain active.");
                LastResult = new RlsActivationResult(
                    false,
                    "Rings1To3_FallbackOnError",
                    0,
                    $"RLS skipped ({ex.Message}); Rings 1-3 Active.");
                return LastResult;
            }
            finally
            {
                if (openedHere) await conn.CloseAsync();
            }
        }

        private static async Task ExecuteDdlAsync(System.Data.Common.DbConnection conn, string sql, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
