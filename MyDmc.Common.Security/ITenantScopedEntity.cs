using System;

namespace MyDmc.Common.Security
{
    /// <summary>
    /// Marker interface for every shared-MSSQL entity scoped to a single DMC tenant.
    /// Automatically enforced by Ring 1 (EF Core Global Query Filters) and Ring 2 (TenantSaveChangesInterceptor).
    /// </summary>
    public interface ITenantScopedEntity
    {
        int TenantId { get; set; }
    }

    /// <summary>
    /// Raised when any query, mutation, storage access, or raw SQL operation attempts to cross tenant boundaries.
    /// </summary>
    public class TenantSecurityException : UnauthorizedAccessException
    {
        public string Code { get; }

        public TenantSecurityException(string message, string code = "TenantBoundaryViolation")
            : base(message)
        {
            Code = code;
        }
    }
}
