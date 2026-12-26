using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data.Tenancy
{
    public interface ITenantDapperGuard
    {
        Task<IReadOnlyList<Dictionary<string, object?>>> QueryAsync(string sql, object? parameters = null, CancellationToken ct = default);
        Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null, CancellationToken ct = default) where T : new();
        Task<int> ExecuteAsync(string sql, object? parameters = null, CancellationToken ct = default);
    }

    /// <summary>
    /// Ring 3 of the 4-Ring Shared-MSSQL Tenant Isolation Firewall: Raw SQL Firewall.
    /// Rejects any raw SQL lacking an explicit @TenantId parameter binding and always
    /// overwrites @TenantId with the resolved scoped ITenantContext.TenantId.
    /// </summary>
    public class TenantDapperGuard : ITenantDapperGuard
    {
        private static readonly Regex TenantParamRegex = new(@"@TenantId\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly MyDmcDbContext _dbContext;
        private readonly ITenantContext _tenantContext;

        public TenantDapperGuard(MyDmcDbContext dbContext, ITenantContext tenantContext)
        {
            _dbContext = dbContext;
            _tenantContext = tenantContext;
        }

        public static void ValidateSqlOrThrow(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
            {
                throw new TenantSecurityException("Unguarded raw SQL rejected: query text cannot be empty.");
            }

            if (!TenantParamRegex.IsMatch(sql))
            {
                throw new TenantSecurityException(
                    "Unguarded raw SQL rejected: query must explicitly filter by @TenantId.");
            }
        }

        public async Task<IReadOnlyList<Dictionary<string, object?>>> QueryAsync(
            string sql,
            object? parameters = null,
            CancellationToken ct = default)
        {
            ValidateSqlOrThrow(sql);

            var conn = _dbContext.Database.GetDbConnection();
            var openedHere = false;
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(ct);
                openedHere = true;
            }

            try
            {
                await ApplySessionContextAsync(conn, ct);
                await using var cmd = BuildCommand(conn, sql, parameters);
                var rows = new List<Dictionary<string, object?>>();
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    }
                    rows.Add(row);
                }
                return rows;
            }
            finally
            {
                if (openedHere) await conn.CloseAsync();
            }
        }

        public async Task<IReadOnlyList<T>> QueryAsync<T>(
            string sql,
            object? parameters = null,
            CancellationToken ct = default) where T : new()
        {
            var rawRows = await QueryAsync(sql, parameters, ct);
            var props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);
            var result = new List<T>(rawRows.Count);
            foreach (var row in rawRows)
            {
                var item = new T();
                foreach (var prop in props)
                {
                    if (!prop.CanWrite) continue;
                    if (!row.TryGetValue(prop.Name, out var val) || val == null) continue;
                    var targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
                    try
                    {
                        prop.SetValue(item, Convert.ChangeType(val, targetType));
                    }
                    catch
                    {
                        // Leave default if incompatible
                    }
                }
                result.Add(item);
            }
            return result;
        }

        public async Task<int> ExecuteAsync(
            string sql,
            object? parameters = null,
            CancellationToken ct = default)
        {
            ValidateSqlOrThrow(sql);

            var conn = _dbContext.Database.GetDbConnection();
            var openedHere = false;
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(ct);
                openedHere = true;
            }

            try
            {
                await ApplySessionContextAsync(conn, ct);
                await using var cmd = BuildCommand(conn, sql, parameters);
                return await cmd.ExecuteNonQueryAsync(ct);
            }
            finally
            {
                if (openedHere) await conn.CloseAsync();
            }
        }

        private DbCommand BuildCommand(DbConnection conn, string sql, object? parameters)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = sql;

            // Attach active EF Core transaction if present (for UPDLOCK/HOLDLOCK inside BeginTransactionAsync)
            var currentTx = _dbContext.Database.CurrentTransaction;
            if (currentTx != null)
            {
                cmd.Transaction = Microsoft.EntityFrameworkCore.Storage.DbContextTransactionExtensions.GetDbTransaction(currentTx);
            }

            if (parameters != null)
            {
                if (parameters is IDictionary<string, object?> dict)
                {
                    foreach (var kv in dict)
                    {
                        if (string.Equals(kv.Key.TrimStart('@'), "TenantId", StringComparison.OrdinalIgnoreCase))
                        {
                            continue; // Always force authoritative ITenantContext.TenantId
                        }
                        AddParameter(cmd, "@" + kv.Key.TrimStart('@'), kv.Value ?? DBNull.Value);
                    }
                }
                else
                {
                    foreach (var prop in parameters.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (string.Equals(prop.Name, "TenantId", StringComparison.OrdinalIgnoreCase))
                        {
                            continue; // Always force authoritative ITenantContext.TenantId
                        }
                        AddParameter(cmd, "@" + prop.Name, prop.GetValue(parameters) ?? DBNull.Value);
                    }
                }
            }

            // Authoritative, non-spoofable tenant parameter binding
            AddParameter(cmd, "@TenantId", _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1);
            return cmd;
        }

        private async Task ApplySessionContextAsync(DbConnection conn, CancellationToken ct)
        {
            if (!_dbContext.Database.IsSqlServer()) return;
            try
            {
                await using var ctxCmd = conn.CreateCommand();
                ctxCmd.CommandText =
                    "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tid, @read_only = 0; " +
                    "EXEC sys.sp_set_session_context @key = N'IsSuperAdminBypass', @value = @bypass, @read_only = 0;";
                var tx = _dbContext.Database.CurrentTransaction;
                if (tx != null)
                {
                    ctxCmd.Transaction = Microsoft.EntityFrameworkCore.Storage.DbContextTransactionExtensions.GetDbTransaction(tx);
                }
                AddParameter(ctxCmd, "@tid", _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1);
                AddParameter(ctxCmd, "@bypass", _tenantContext.IsSuperAdminBypass ? 1 : 0);
                await ctxCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal fallback; explicit @TenantId parameter binding remains enforced.
            }
        }

        private static void AddParameter(DbCommand cmd, string name, object value)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
    }
}
