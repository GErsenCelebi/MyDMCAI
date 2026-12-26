using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Platform
{
    public sealed record BillingWebhookRequest(
        string WebhookEventId,
        string EventType,
        int TenantId,
        string PlanKey,
        string? Provider = "Stripe",
        decimal? AmountEur = null);

    public sealed record BillingWebhookResult(
        bool Success,
        bool DuplicateIgnored,
        string Message,
        int TenantId,
        string PlanKey);

    public sealed record GdprOffboardResult(
        bool Success,
        int TenantId,
        string Slug,
        int PurgedRecordsCount,
        bool SecretsShredded,
        string Message);

    public interface ITenantBillingAndPortabilityService
    {
        Task<object> GetBillingSummaryAsync(int tenantId, CancellationToken ct = default);
        Task<BillingWebhookResult> ProcessWebhookAsync(BillingWebhookRequest req, CancellationToken ct = default);
        Task<byte[]> BuildPortabilityZipAsync(int tenantId, CancellationToken ct = default);
        Task<GdprOffboardResult> OffboardTenantGdprAsync(int targetTenantId, string actorEmail, string reason, CancellationToken ct = default);
    }

    public class TenantBillingAndPortabilityService : ITenantBillingAndPortabilityService
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly IWebHostEnvironment _env;

        public TenantBillingAndPortabilityService(
            MyDmcDbContext db, ITenantContext tenantContext, IWebHostEnvironment env)
        {
            _db = db;
            _tenantContext = tenantContext;
            _env = env;
        }

        public async Task<object> GetBillingSummaryAsync(int tenantId, CancellationToken ct = default)
        {
            var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            var plans = await _db.PlatformSubscriptionPlans.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
            var sub = await _db.PlatformTenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
            var invoices = await _db.PlatformBillingInvoices.AsNoTracking()
                .Where(i => i.TenantId == tenantId)
                .OrderByDescending(i => i.IssuedAtUtc)
                .Take(20)
                .ToListAsync(ct);
            var quota = await _db.PlatformTenantQuotas.AsNoTracking().FirstOrDefaultAsync(q => q.TenantId == tenantId, ct);

            return new
            {
                tenantId,
                slug = tenant?.Slug,
                currentPlanKey = sub?.PlanKey ?? tenant?.PlanTier ?? "Growth",
                subscriptionStatus = sub?.Status ?? "Active",
                billingProvider = sub?.BillingProvider ?? "B2BInvoice",
                currentPeriodEndUtc = sub?.CurrentPeriodEndUtc ?? DateTime.UtcNow.AddMonths(1),
                quota = quota == null ? null : new { maxUsers = quota.MaxUsersOverride, maxActiveToursPerYear = quota.MaxActiveToursOverride, maxStorageGb = quota.MaxStorageGbOverride, monthlyAiTokens = quota.MonthlyAiTokensOverride },
                plans,
                invoices
            };
        }

        public async Task<BillingWebhookResult> ProcessWebhookAsync(BillingWebhookRequest req, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(req.WebhookEventId))
                return new BillingWebhookResult(false, false, "WebhookEventId is required.", req.TenantId, req.PlanKey);

            // Idempotency ledger check
            var exists = await _db.PlatformBillingWebhookEvents.AsNoTracking()
                .AnyAsync(e => e.WebhookEventId == req.WebhookEventId, ct);
            if (exists)
                return new BillingWebhookResult(true, true, "Duplicate webhook ignored idempotently.", req.TenantId, req.PlanKey);

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("billing-webhook-sync");

            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == req.TenantId, ct);
            if (tenant == null)
                return new BillingWebhookResult(false, false, $"Tenant {req.TenantId} not found.", req.TenantId, req.PlanKey);

            var plan = await _db.PlatformSubscriptionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PlanKey.ToLower() == req.PlanKey.ToLower(), ct);
            var resolvedPlanKey = plan?.PlanKey ?? req.PlanKey;
            var price = req.AmountEur ?? plan?.MonthlyPriceEur ?? 399m;

            tenant.PlanTier = resolvedPlanKey;
            tenant.UpdatedAtUtc = DateTime.UtcNow;

            var sub = await _db.PlatformTenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == req.TenantId, ct);
            if (sub == null)
            {
                sub = new PlatformTenantSubscription
                {
                    TenantId = req.TenantId, PlanKey = resolvedPlanKey, BillingProvider = req.Provider ?? "Stripe",
                    Status = "Active", MonthlyPriceEur = price,
                    CurrentPeriodStartUtc = DateTime.UtcNow, CurrentPeriodEndUtc = DateTime.UtcNow.AddMonths(1),
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.PlatformTenantSubscriptions.Add(sub);
            }
            else
            {
                sub.PlanKey = resolvedPlanKey;
                sub.BillingProvider = req.Provider ?? sub.BillingProvider;
                sub.MonthlyPriceEur = price;
                sub.Status = "Active";
                sub.UpdatedAtUtc = DateTime.UtcNow;
            }

            if (plan != null)
            {
                var quota = await _db.PlatformTenantQuotas.FirstOrDefaultAsync(q => q.TenantId == req.TenantId, ct);
                if (quota == null)
                {
                    _db.PlatformTenantQuotas.Add(new PlatformTenantQuota
                    {
                        TenantId = req.TenantId, MaxUsersOverride = plan.MaxUsers, MaxActiveToursOverride = plan.MaxActiveToursPerYear,
                        MaxStorageGbOverride = plan.MaxStorageGb, MonthlyAiTokensOverride = plan.MonthlyAiTokens, UpdatedAtUtc = DateTime.UtcNow
                    });
                }
                else
                {
                    quota.MaxUsersOverride = plan.MaxUsers;
                    quota.MaxActiveToursOverride = plan.MaxActiveToursPerYear;
                    quota.MaxStorageGbOverride = plan.MaxStorageGb;
                    quota.MonthlyAiTokensOverride = plan.MonthlyAiTokens;
                    quota.UpdatedAtUtc = DateTime.UtcNow;
                }
            }

            _db.PlatformBillingInvoices.Add(new PlatformBillingInvoice
            {
                TenantId = req.TenantId,
                InvoiceNumber = $"MYDMC-{DateTime.UtcNow:yyyyMMdd}-{req.TenantId}-{Guid.NewGuid():N}"[..28].ToUpperInvariant(),
                PlanKey = resolvedPlanKey,
                AmountEur = price,
                Currency = "EUR",
                Status = "Paid",
                IssuedAtUtc = DateTime.UtcNow
            });

            _db.PlatformBillingWebhookEvents.Add(new PlatformBillingWebhookEvent
            {
                WebhookEventId = req.WebhookEventId,
                EventType = string.IsNullOrWhiteSpace(req.EventType) ? "invoice.paid" : req.EventType,
                TargetTenantId = req.TenantId,
                Status = "Processed",
                PayloadJson = JsonSerializer.Serialize(req),
                ReceivedAtUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return new BillingWebhookResult(true, false, $"Synced plan '{resolvedPlanKey}' and quotas for tenant #{req.TenantId}.", req.TenantId, resolvedPlanKey);
        }

        public async Task<byte[]> BuildPortabilityZipAsync(int tenantId, CancellationToken ct = default)
        {
            var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct)
                ?? throw new InvalidOperationException($"Tenant {tenantId} not found.");

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var manifest = new
                {
                    exportedAtUtc = DateTime.UtcNow,
                    tenantId = tenant.Id,
                    slug = tenant.Slug,
                    displayName = tenant.DisplayName,
                    planTier = tenant.PlanTier,
                    format = "MyDMC.ai GDPR Portability Bundle v1"
                };
                await WriteJsonEntryAsync(zip, "manifest.json", manifest, ct);
                await WriteJsonEntryAsync(zip, "data/projects.json", await _db.Projects.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/tours.json", await _db.Tours.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/clients.json", await _db.Clients.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/hotels.json", await _db.Hotels.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/configurations.json", await _db.PlatformTenantConfigurations.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/task_templates.json", await _db.TourPhaseTaskTemplates.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/task_instances.json", await _db.TourTaskInstances.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);
                await WriteJsonEntryAsync(zip, "data/catalog_items.json", await _db.TenantCatalogItems.AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync(ct), ct);

                // Include jailed tenant storage files if present
                var contentRoot = string.IsNullOrWhiteSpace(_env.ContentRootPath) ? Directory.GetCurrentDirectory() : _env.ContentRootPath;
                var tenantStorageDir = Path.Combine(contentRoot, "App_Data", "Tenants", tenant.Slug);
                if (Directory.Exists(tenantStorageDir))
                {
                    foreach (var file in Directory.GetFiles(tenantStorageDir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(tenantStorageDir, file).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, $"storage/{rel}");
                    }
                }
            }
            return ms.ToArray();
        }

        public async Task<GdprOffboardResult> OffboardTenantGdprAsync(int targetTenantId, string actorEmail, string reason, CancellationToken ct = default)
        {
            using var bypass = _tenantContext.BeginSuperAdminBypassScope("gdpr-offboard");

            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == targetTenantId, ct);
            if (tenant == null)
                return new GdprOffboardResult(false, targetTenantId, "", 0, false, $"Tenant {targetTenantId} not found.");

            if (tenant.IsPrimaryDefault)
                return new GdprOffboardResult(false, targetTenantId, tenant.Slug, 0, false, "Primary default tenant cannot be GDPR-purged.");

            int purged = 0;

            // Shred encrypted BYOK secrets before removal
            var aiCfgs = await _db.AiTenantConfigurations.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            foreach (var c in aiCfgs) { c.ByokApiKeyEncrypted = null; c.ByokKeyMask = null; c.AiBridgeApiKeyHash = null; }
            _db.AiTenantConfigurations.RemoveRange(aiCfgs); purged += aiCfgs.Count;

            var tasks = await _db.TourTaskInstances.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.TourTaskInstances.RemoveRange(tasks); purged += tasks.Count;

            var tpls = await _db.TourPhaseTaskTemplates.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.TourPhaseTaskTemplates.RemoveRange(tpls); purged += tpls.Count;

            var vecs = await _db.AiVectorIndex.Where(x => x.TenantId == targetTenantId && x.VisibilityScope == "TenantPrivate").ToListAsync(ct);
            _db.AiVectorIndex.RemoveRange(vecs); purged += vecs.Count;

            var ovs = await _db.AiTenantSkillOverlays.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.AiTenantSkillOverlays.RemoveRange(ovs); purged += ovs.Count;

            var usage = await _db.AiTenantUsageLedger.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.AiTenantUsageLedger.RemoveRange(usage); purged += usage.Count;

            var budgets = await _db.AiTenantQuotaBudgets.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.AiTenantQuotaBudgets.RemoveRange(budgets); purged += budgets.Count;

            var cats = await _db.TenantCatalogItems.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.TenantCatalogItems.RemoveRange(cats); purged += cats.Count;

            var tours = await _db.Tours.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.Tours.RemoveRange(tours); purged += tours.Count;

            var projects = await _db.Projects.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.Projects.RemoveRange(projects); purged += projects.Count;

            var clients = await _db.Clients.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.Clients.RemoveRange(clients); purged += clients.Count;

            var hotels = await _db.Hotels.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.Hotels.RemoveRange(hotels); purged += hotels.Count;

            var pStatuses = await _db.ProjectStatuses.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.ProjectStatuses.RemoveRange(pStatuses); purged += pStatuses.Count;

            var tStatuses = await _db.TourStatuses.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.TourStatuses.RemoveRange(tStatuses); purged += tStatuses.Count;

            var sCats = await _db.ServiceCategories.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.ServiceCategories.RemoveRange(sCats); purged += sCats.Count;

            var rolePerms = await _db.PlatformTenantRolePermissions.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantRolePermissions.RemoveRange(rolePerms); purged += rolePerms.Count;

            var strat = await _db.PlatformTenantStrategyBindings.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantStrategyBindings.RemoveRange(strat); purged += strat.Count;

            var cfgs = await _db.PlatformTenantConfigurations.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantConfigurations.RemoveRange(cfgs); purged += cfgs.Count;

            var subs = await _db.PlatformTenantSubscriptions.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantSubscriptions.RemoveRange(subs); purged += subs.Count;

            var invs = await _db.PlatformBillingInvoices.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformBillingInvoices.RemoveRange(invs); purged += invs.Count;

            var quotas = await _db.PlatformTenantQuotas.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantQuotas.RemoveRange(quotas); purged += quotas.Count;

            var doms = await _db.PlatformTenantDomains.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.PlatformTenantDomains.RemoveRange(doms); purged += doms.Count;

            var users = await _db.Users.Where(x => x.TenantId == targetTenantId).ToListAsync(ct);
            _db.Users.RemoveRange(users); purged += users.Count;

            var slug = tenant.Slug;
            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = actorEmail,
                ActorRole = "SuperAdmin",
                Action = "GdprOffboardPurge",
                TargetTenantId = targetTenantId,
                Reason = reason,
                MetadataJson = JsonSerializer.Serialize(new { slug, purged }),
                TimestampUtc = DateTime.UtcNow
            });

            _db.PlatformTenants.Remove(tenant);
            purged++;
            await _db.SaveChangesAsync(ct);

            return new GdprOffboardResult(true, targetTenantId, slug, purged, true, $"Tenant '{slug}' offboarded and cryptographic secrets shredded.");
        }

        private static async Task WriteJsonEntryAsync<T>(ZipArchive zip, string path, T payload, CancellationToken ct)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
            await using var s = entry.Open();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions { WriteIndented = true });
            await s.WriteAsync(bytes, ct);
        }
    }
}
