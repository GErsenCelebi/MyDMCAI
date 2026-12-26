using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data.Interceptors
{
    /// <summary>
    /// Ring 4 support: stamps SQL Server SESSION_CONTEXT('TenantId') and SESSION_CONTEXT('IsSuperAdminBypass')
    /// whenever a SQL Server connection is opened, enabling native MSSQL Row-Level Security policies when active.
    /// </summary>
    public class TenantSessionContextConnectionInterceptor : DbConnectionInterceptor
    {
        private readonly ITenantContext _tenantContext;

        public TenantSessionContextConnectionInterceptor(ITenantContext tenantContext)
        {
            _tenantContext = tenantContext;
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            if (IsSqlServerConnection(connection))
            {
                TryApplySessionContext(connection);
            }
            base.ConnectionOpened(connection, eventData);
        }

        public override async Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (IsSqlServerConnection(connection))
            {
                await TryApplySessionContextAsync(connection, cancellationToken);
            }
            await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
        }

        private static bool IsSqlServerConnection(DbConnection connection)
        {
            var typeName = connection.GetType().FullName ?? string.Empty;
            return typeName.Contains("SqlConnection", StringComparison.OrdinalIgnoreCase);
        }

        private void TryApplySessionContext(DbConnection connection)
        {
            try
            {
                if (connection.State != ConnectionState.Open) return;
                using var cmd = connection.CreateCommand();
                cmd.CommandText =
                    "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tid, @read_only = 0; " +
                    "EXEC sys.sp_set_session_context @key = N'IsSuperAdminBypass', @value = @bypass, @read_only = 0;";
                AddParam(cmd, "@tid", _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1);
                AddParam(cmd, "@bypass", _tenantContext.IsSuperAdminBypass ? 1 : 0);
                cmd.ExecuteNonQuery();
            }
            catch
            {
                // Non-fatal: Rings 1-3 remain fully active even if session context call is unavailable.
            }
        }

        private async Task TryApplySessionContextAsync(DbConnection connection, CancellationToken ct)
        {
            try
            {
                if (connection.State != ConnectionState.Open) return;
                await using var cmd = connection.CreateCommand();
                cmd.CommandText =
                    "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tid, @read_only = 0; " +
                    "EXEC sys.sp_set_session_context @key = N'IsSuperAdminBypass', @value = @bypass, @read_only = 0;";
                AddParam(cmd, "@tid", _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1);
                AddParam(cmd, "@bypass", _tenantContext.IsSuperAdminBypass ? 1 : 0);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal: Rings 1-3 remain fully active even if session context call is unavailable.
            }
        }

        private static void AddParam(DbCommand cmd, string name, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
    }
}
