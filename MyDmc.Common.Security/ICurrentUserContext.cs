namespace MyDmc.Common.Security
{
    /// <summary>
    /// Scoped per-request authenticated identity context populated from verified HMAC tokens or trusted Gateway headers.
    /// </summary>
    public interface ICurrentUserContext
    {
        int UserId { get; }
        string TenantId { get; }
        string UserRole { get; }
        string Email { get; }
        string UserName { get; }
        int? GuideId { get; }
        string CorrelationId { get; }
        bool IsAuthenticated { get; }

        bool IsAdmin { get; }
        bool IsManager { get; }
        bool IsAccountant { get; }
        bool IsTourAdmin { get; }
        bool IsGuide { get; }

        void Populate(
            int userId,
            string email,
            string userName,
            string role,
            int? guideId,
            string? tenantId = null,
            string? correlationId = null);
    }
}
