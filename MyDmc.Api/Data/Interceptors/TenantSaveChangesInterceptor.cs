using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data.Interceptors
{
    /// <summary>
    /// Ring 2 of the 4-Ring Shared-MSSQL Tenant Isolation Firewall: Write Firewall.
    /// Auto-stamps TenantId on Added rows and blocks any cross-tenant Added/Modified/Deleted mutation.
    /// </summary>
    public class TenantSaveChangesInterceptor : SaveChangesInterceptor
    {
        private readonly ITenantContext _tenantContext;

        public TenantSaveChangesInterceptor(ITenantContext tenantContext)
        {
            _tenantContext = tenantContext;
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            EnforceTenantWriteFirewall(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            EnforceTenantWriteFirewall(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void EnforceTenantWriteFirewall(DbContext? context)
        {
            if (context == null) return;

            var activeTenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var bypass = _tenantContext.IsSuperAdminBypass;

            foreach (var entry in context.ChangeTracker.Entries<ITenantScopedEntity>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (entry.Entity.TenantId <= 0)
                    {
                        entry.Entity.TenantId = activeTenantId;
                    }
                    else if (!bypass && entry.Entity.TenantId != activeTenantId)
                    {
                        throw new TenantSecurityException(
                            $"Cross-tenant INSERT blocked on {entry.Entity.GetType().Name}: entity TenantId={entry.Entity.TenantId}, active TenantId={activeTenantId}.");
                    }
                }
                else if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
                {
                    var originalTenantId = entry.Property(e => e.TenantId).OriginalValue;
                    var currentTenantId = entry.Entity.TenantId;

                    if (!bypass)
                    {
                        if (originalTenantId != activeTenantId || currentTenantId != activeTenantId)
                        {
                            throw new TenantSecurityException(
                                $"Cross-tenant {entry.State.ToString().ToUpperInvariant()} blocked on {entry.Entity.GetType().Name}: original={originalTenantId}, current={currentTenantId}, active={activeTenantId}.");
                        }
                    }
                    else if (currentTenantId <= 0)
                    {
                        entry.Entity.TenantId = originalTenantId > 0 ? originalTenantId : activeTenantId;
                    }
                }
            }
        }
    }
}
