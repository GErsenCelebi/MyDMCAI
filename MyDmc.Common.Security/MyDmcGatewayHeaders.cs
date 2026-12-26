namespace MyDmc.Common.Security
{
    /// <summary>
    /// Canonical header constants and shared defaults exchanged between MyDmc.Gateway and downstream services.
    /// </summary>
    public static class MyDmcGatewayHeaders
    {
        public const string UserId = "X-User-Id";
        public const string TenantId = "X-Tenant-Id";
        public const string UserRole = "X-User-Role";
        public const string UserEmail = "X-User-Email";
        public const string UserName = "X-User-Name";
        public const string UserGuideId = "X-User-Guide-Id";
        public const string CorrelationId = "X-Correlation-Id";
        public const string GatewayKey = "X-Gateway-Key";
        public const string GatewayProxy = "X-Gateway-Proxy";
        public const string AuthToken = "X-Auth-Token";

        public const string AuthCookieName = "mydmc_token";
        public const string DefaultTenantId = "UNO-CENTRAL-01";
        public const string DefaultClusterSecret = "UnoGatewayClusterSecret_2026_CentralEurope!";
        public const string DefaultSigningSecret = "UnoERP_Secret_Key_Secure_2026_CentralEurope_DMC!#$9071993";
        public const string GatewayProxyBanner = "MyDmc.Gateway/1.0";

        /// <summary>
        /// Identity and cluster headers stripped from untrusted client requests at the gateway boundary (anti-spoofing).
        /// </summary>
        public static readonly string[] StrippedClientHeaders =
        {
            UserId,
            TenantId,
            UserRole,
            UserEmail,
            UserName,
            UserGuideId,
            GatewayKey
        };
    }
}
