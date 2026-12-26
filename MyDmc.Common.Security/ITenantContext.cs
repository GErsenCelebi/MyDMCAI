namespace MyDmc.Common.Security
{
    public interface ITenantContext
    {
        int TenantId { get; }
        string TenantSlug { get; }
        string DisplayName { get; }
        string PlanTier { get; }
        string ResolutionSource { get; }
        bool IsResolved { get; }
        bool IsPrimaryDefault { get; }
        bool LegacyStorageFallbackEnabled { get; }
        bool IsControlPlane { get; }
        bool IsSuperAdminBypass { get; }
        string? ImpersonationSessionId { get; }

        void SetTenant(
            int tenantId,
            string slug,
            string displayName,
            string resolutionSource,
            bool isPrimaryDefault,
            bool legacyStorageFallbackEnabled,
            string planTier = "Enterprise",
            bool isControlPlane = false);

        void EnableSuperAdminBypass(string? impersonationSessionId = null);
        void DisableSuperAdminBypass();
        IDisposable BeginSuperAdminBypassScope(string? impersonationSessionId = null);
        IDisposable BeginTenantScope(int tenantId, string slug, string displayName = "", bool legacyStorageFallbackEnabled = false);
    }

    public class TenantContext : ITenantContext
    {
        public int TenantId { get; private set; } = 1;
        public string TenantSlug { get; private set; } = "uno-dmc";
        public string DisplayName { get; private set; } = "Uno DMC Czechia";
        public string PlanTier { get; private set; } = "Enterprise";
        public string ResolutionSource { get; private set; } = "Default";
        public bool IsResolved { get; private set; }
        public bool IsPrimaryDefault { get; private set; } = true;
        public bool LegacyStorageFallbackEnabled { get; private set; } = true;
        public bool IsControlPlane { get; private set; }
        public bool IsSuperAdminBypass { get; private set; }
        public string? ImpersonationSessionId { get; private set; }

        public void SetTenant(
            int tenantId,
            string slug,
            string displayName,
            string resolutionSource,
            bool isPrimaryDefault,
            bool legacyStorageFallbackEnabled,
            string planTier = "Enterprise",
            bool isControlPlane = false)
        {
            TenantId = tenantId > 0 ? tenantId : 1;
            TenantSlug = string.IsNullOrWhiteSpace(slug) ? "uno-dmc" : slug.Trim().ToLowerInvariant();
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? TenantSlug : displayName.Trim();
            ResolutionSource = string.IsNullOrWhiteSpace(resolutionSource) ? "Unknown" : resolutionSource.Trim();
            IsPrimaryDefault = isPrimaryDefault;
            LegacyStorageFallbackEnabled = legacyStorageFallbackEnabled;
            PlanTier = string.IsNullOrWhiteSpace(planTier) ? "Enterprise" : planTier.Trim();
            IsControlPlane = isControlPlane;
            IsResolved = true;
        }

        public void EnableSuperAdminBypass(string? impersonationSessionId = null)
        {
            IsSuperAdminBypass = true;
            if (!string.IsNullOrWhiteSpace(impersonationSessionId))
            {
                ImpersonationSessionId = impersonationSessionId.Trim();
            }
        }

        public void DisableSuperAdminBypass()
        {
            IsSuperAdminBypass = false;
            ImpersonationSessionId = null;
        }

        public IDisposable BeginSuperAdminBypassScope(string? impersonationSessionId = null)
        {
            var prevBypass = IsSuperAdminBypass;
            var prevImp = ImpersonationSessionId;
            EnableSuperAdminBypass(impersonationSessionId);
            return new ActionScope(() =>
            {
                IsSuperAdminBypass = prevBypass;
                ImpersonationSessionId = prevImp;
            });
        }

        public IDisposable BeginTenantScope(int tenantId, string slug, string displayName = "", bool legacyStorageFallbackEnabled = false)
        {
            var prevId = TenantId;
            var prevSlug = TenantSlug;
            var prevName = DisplayName;
            var prevSrc = ResolutionSource;
            var prevDefault = IsPrimaryDefault;
            var prevLegacy = LegacyStorageFallbackEnabled;
            var prevPlan = PlanTier;
            var prevCp = IsControlPlane;
            var prevResolved = IsResolved;

            SetTenant(tenantId, slug, string.IsNullOrWhiteSpace(displayName) ? slug : displayName, "ScopedOverride", tenantId == 1, legacyStorageFallbackEnabled, prevPlan, false);
            return new ActionScope(() =>
            {
                TenantId = prevId;
                TenantSlug = prevSlug;
                DisplayName = prevName;
                ResolutionSource = prevSrc;
                IsPrimaryDefault = prevDefault;
                LegacyStorageFallbackEnabled = prevLegacy;
                PlanTier = prevPlan;
                IsControlPlane = prevCp;
                IsResolved = prevResolved;
            });
        }

        private sealed class ActionScope : IDisposable
        {
            private Action? _onDispose;
            public ActionScope(Action onDispose) => _onDispose = onDispose;
            public void Dispose()
            {
                _onDispose?.Invoke();
                _onDispose = null;
            }
        }
    }
}
