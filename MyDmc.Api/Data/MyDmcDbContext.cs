using System.Reflection;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Ai;
using MyDmc.Api.Models.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data
{
    public class MyDmcDbContext : DbContext
    {
        private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor? _httpContextAccessor;
        private readonly ITenantContext? _tenantContext;

        /// <summary>
        /// Evaluated dynamically per DbContext instance by EF Core Global Query Filters (Ring 1).
        /// </summary>
        public int CurrentTenantId => (_tenantContext != null && _tenantContext.TenantId > 0) ? _tenantContext.TenantId : 1;

        /// <summary>
        /// When true (startup seeders or audited SuperAdmin impersonation), Ring 1 filter is bypassed.
        /// </summary>
        public bool BypassTenantFilter => _tenantContext?.IsSuperAdminBypass ?? false;

        public MyDmcDbContext(
            DbContextOptions<MyDmcDbContext> options,
            Microsoft.AspNetCore.Http.IHttpContextAccessor? httpContextAccessor = null,
            ITenantContext? tenantContext = null) : base(options)
        {
            _httpContextAccessor = httpContextAccessor;
            _tenantContext = tenantContext;
        }

        // Platform multi-tenant registry (portable [dbo].[Platform_*] tables)
        public DbSet<PlatformTenant> PlatformTenants { get; set; } = null!;
        public DbSet<PlatformTenantDomain> PlatformTenantDomains { get; set; } = null!;
        public DbSet<PlatformTenantConfiguration> PlatformTenantConfigurations { get; set; } = null!;
        public DbSet<PlatformAuditLog> PlatformAuditLogs { get; set; } = null!;
        public DbSet<PlatformTenantStrategyBinding> PlatformTenantStrategyBindings { get; set; } = null!;
        public DbSet<PlatformSubscriptionPlan> PlatformSubscriptionPlans { get; set; } = null!;
        public DbSet<PlatformGlobalCapabilityFlag> PlatformGlobalCapabilityFlags { get; set; } = null!;
        public DbSet<PlatformTenantFeatureOverride> PlatformTenantFeatureOverrides { get; set; } = null!;
        public DbSet<PlatformTenantQuota> PlatformTenantQuotas { get; set; } = null!;
        public DbSet<PlatformTenantRolePermission> PlatformTenantRolePermissions { get; set; } = null!;
        public DbSet<PlatformTenantSubscription> PlatformTenantSubscriptions { get; set; } = null!;
        public DbSet<PlatformBillingWebhookEvent> PlatformBillingWebhookEvents { get; set; } = null!;
        public DbSet<PlatformBillingInvoice> PlatformBillingInvoices { get; set; } = null!;

        // Sprint M7 Multi-Tenant AI Platform (portable [dbo].[Ai_*] tables)
        public DbSet<AiPlatformSkillRegistry> AiPlatformSkillRegistries { get; set; } = null!;
        public DbSet<AiTenantSkillBinding> AiTenantSkillBindings { get; set; } = null!;
        public DbSet<AiTenantSkillOverlay> AiTenantSkillOverlays { get; set; } = null!;
        public DbSet<AiVectorIndexEntry> AiVectorIndex { get; set; } = null!;
        public DbSet<AiTenantConfiguration> AiTenantConfigurations { get; set; } = null!;
        public DbSet<AiTenantUsageLedger> AiTenantUsageLedger { get; set; } = null!;
        public DbSet<AiTenantQuotaBudget> AiTenantQuotaBudgets { get; set; } = null!;

        // Sprint M9 Role-Based Tour Phase Task Management
        public DbSet<TourPhaseTaskTemplate> TourPhaseTaskTemplates { get; set; } = null!;
        public DbSet<TourTaskInstance> TourTaskInstances { get; set; } = null!;

        // Core domain
        public DbSet<Client> Clients { get; set; } = null!;
        public DbSet<Project> Projects { get; set; } = null!;
        public DbSet<Tour> Tours { get; set; } = null!;
        public DbSet<Passenger> Passengers { get; set; } = null!;
        public DbSet<TourStatus> TourStatuses { get; set; } = null!;
        public DbSet<ProjectStatus> ProjectStatuses { get; set; } = null!;
        public DbSet<ServiceCategory> ServiceCategories { get; set; } = null!;
        public DbSet<TourService> TourServices { get; set; } = null!;

        // Master data
        public DbSet<Hotel> Hotels { get; set; } = null!;
        public DbSet<Guide> Guides { get; set; } = null!;
        public DbSet<TransportCompany> TransportCompanies { get; set; } = null!;
        public DbSet<Driver> Drivers { get; set; } = null!;
        public DbSet<Excursion> Excursions { get; set; } = null!;
        public DbSet<Vendor> Vendors { get; set; } = null!;
        public DbSet<ExcursionVendor> ExcursionVendors { get; set; } = null!;

        // Bookings & Collections & Invoices & Users
        public DbSet<Booking> Bookings { get; set; } = null!;
        public DbSet<Collection> Collections { get; set; } = null!;
        public DbSet<SalesTracker> SalesTrackers { get; set; } = null!;
        public DbSet<Invoice> Invoices { get; set; } = null!;
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;
        public DbSet<RolePermission> RolePermissions { get; set; } = null!;
        public DbSet<TourStatusCheckpoint> TourStatusCheckpoints { get; set; } = null!;
        public DbSet<AiKnowledgeItem> AiKnowledgeItems { get; set; } = null!;
        public DbSet<TourAttachment> TourAttachments { get; set; } = null!;
        public DbSet<TourExcursionSale> TourExcursionSales { get; set; } = null!;
        public DbSet<ProjectItinerary> ProjectItineraries { get; set; } = null!;
        public DbSet<ExcursionPackage> ExcursionPackages { get; set; } = null!;
        public DbSet<ExcursionPackageItem> ExcursionPackageItems { get; set; } = null!;
        public DbSet<FeatureFlag> FeatureFlags { get; set; } = null!;
        public DbSet<UserActivitySession> UserActivitySessions { get; set; } = null!;
        public DbSet<UserActivityMinuteBucket> UserActivityMinuteBuckets { get; set; } = null!;
        public DbSet<ExcelFieldDefinition> ExcelFieldDefinitions { get; set; } = null!;
        public DbSet<ExcelFieldTag> ExcelFieldTags { get; set; } = null!;
        public DbSet<ExcelFieldAllowedValue> ExcelFieldAllowedValues { get; set; } = null!;
        public DbSet<ExcelFieldValueTag> ExcelFieldValueTags { get; set; } = null!;

        // Modernization DDD Financial Ledger, AR/AP Invoice Lines, Cashflow Milestones & Outbox
        public DbSet<TourFinancialLedger> TourFinancialLedgers { get; set; } = null!;
        public DbSet<InvoiceLine> InvoiceLines { get; set; } = null!;
        public DbSet<CashflowMilestone> CashflowMilestones { get; set; } = null!;
        public DbSet<DomainEventOutboxMessage> DomainEventOutboxMessages { get; set; } = null!;

        // Cash Flow Phase 1 AR/AP Sub-Ledgers & Payment Plans (Sprints 9 — Issues #138, #139)
        public DbSet<PaymentPlanTemplate> PaymentPlanTemplates { get; set; } = null!;
        public DbSet<PaymentPlanInstallmentRule> PaymentPlanInstallmentRules { get; set; } = null!;
        public DbSet<PaymentAllocation> PaymentAllocations { get; set; } = null!;

        // Cash Flow Phase 2 Treasury, Bank Import, Guide Cash Handover & OPEX (Sprint 10 — Issues #143, #144)
        public DbSet<TreasuryAccount> TreasuryAccounts { get; set; } = null!;
        public DbSet<BankImportBatch> BankImportBatches { get; set; } = null!;
        public DbSet<TreasuryTransaction> TreasuryTransactions { get; set; } = null!;
        public DbSet<GuideCashHandover> GuideCashHandovers { get; set; } = null!;
        public DbSet<OpexCategory> OpexCategories { get; set; } = null!;
        public DbSet<OpexRecurringTemplate> OpexRecurringTemplates { get; set; } = null!;
        public DbSet<OpexExpenseItem> OpexExpenseItems { get; set; } = null!;

        // Cash Flow Phase 3 FX Rate Snapshots & Rolling Forecast (Sprint 12 — Issue #147)
        public DbSet<FxRateSnapshot> FxRateSnapshots { get; set; } = null!;

        // Cash Flow Phase 4 What-If Scenarios (Sprint 13 — Issue #150)
        public DbSet<CashFlowScenario> CashFlowScenarios { get; set; } = null!;

        // Sprint 16 (#161/#162/#165): Encrypted DataForSEO Provider Vault & Route-Guide Daily Tour Plans
        public DbSet<IntegrationProviderSetting> IntegrationProviderSettings { get; set; } = null!;
        public DbSet<RoutePlanTemplate> RoutePlanTemplates { get; set; } = null!;
        public DbSet<TourDailyPlan> TourDailyPlans { get; set; } = null!;
        public DbSet<TenantCatalogItem> TenantCatalogItems { get; set; } = null!;

        // Sprint M11 (#72/#73 — Track B): Tenant-Bound ChatGPT Bridge, Proposals, KB Versioning & Evaluation Harness
        public DbSet<AiBridgeApiKey> AiBridgeApiKeys { get; set; } = null!;
        public DbSet<AiBridgeProposal> AiBridgeProposals { get; set; } = null!;
        public DbSet<AiKnowledgeItemVersion> AiKnowledgeItemVersions { get; set; } = null!;
        public DbSet<AiBridgeEvaluationRun> AiBridgeEvaluationRuns { get; set; } = null!;

        // Sprint M12 (#80/#81/#85/#88): Financial Closure Links, Self-Learning Aliases & Excursion Day-Slot Schedules
        public DbSet<MyDmc.Api.Models.Finance.TourServiceInvoiceLink> TourServiceInvoiceLinks { get; set; } = null!;
        public DbSet<MyDmc.Api.Models.Finance.FinanceInvoiceServiceAlias> FinanceInvoiceServiceAliases { get; set; } = null!;
        public DbSet<TourExcursionSchedule> TourExcursionSchedules { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<UserActivityMinuteBucket>(entity =>
            {
                entity.HasIndex(b => new { b.TenantId, b.UserEmail, b.MinuteBucketUtc }).IsUnique();
                entity.HasIndex(b => b.PragueDate);
            });

            modelBuilder.Entity<UserActivitySession>(entity =>
            {
                entity.HasIndex(s => new { s.UserEmail, s.SessionKey });
                entity.HasIndex(s => s.StartedAtUtc);
            });

            modelBuilder.Entity<FeatureFlag>(entity =>
            {
                entity.HasIndex(f => new { f.TenantId, f.Key }).IsUnique();
                entity.Property(f => f.Key).HasMaxLength(120).IsRequired();
                entity.Property(f => f.DisplayName).HasMaxLength(200).IsRequired();
                entity.Property(f => f.Description).HasMaxLength(500);
                entity.Property(f => f.Layer).HasMaxLength(30).IsRequired();
                entity.Property(f => f.Category).HasMaxLength(50).HasDefaultValue("Release29112026");
                entity.Property(f => f.AllowedRoles).HasMaxLength(255);
            });

            modelBuilder.Entity<TourFinancialLedger>(entity =>
            {
                entity.HasIndex(l => new { l.TenantId, l.TourId }).IsUnique();
                entity.HasOne(l => l.Tour)
                    .WithOne()
                    .HasForeignKey<TourFinancialLedger>(l => l.TourId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<InvoiceLine>(entity =>
            {
                entity.HasIndex(il => il.InvoiceId);
                entity.HasIndex(il => il.TourServiceId);
                entity.HasOne(il => il.Invoice)
                    .WithMany(i => i.Lines)
                    .HasForeignKey(il => il.InvoiceId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(il => il.TourService)
                    .WithMany()
                    .HasForeignKey(il => il.TourServiceId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<CashflowMilestone>(entity =>
            {
                entity.HasIndex(m => m.TourId);
                entity.HasIndex(m => m.ProjectId);
                entity.HasIndex(m => m.DueDate);
                entity.HasIndex(m => m.UnifiedCounterpartyKey);
                entity.HasOne(m => m.Tour)
                    .WithMany()
                    .HasForeignKey(m => m.TourId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PaymentPlanTemplate>(entity =>
            {
                entity.HasMany(t => t.Rules)
                    .WithOne(r => r.Template)
                    .HasForeignKey(r => r.TemplateId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PaymentAllocation>(entity =>
            {
                entity.HasIndex(a => a.TourId);
                entity.HasIndex(a => a.ProjectId);
                entity.HasIndex(a => a.CashflowMilestoneId);
                entity.HasIndex(a => a.InvoiceId);
                entity.HasOne(a => a.CashflowMilestone)
                    .WithMany()
                    .HasForeignKey(a => a.CashflowMilestoneId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.NoAction);
                entity.HasOne(a => a.Invoice)
                    .WithMany()
                    .HasForeignKey(a => a.InvoiceId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<DomainEventOutboxMessage>(entity =>
            {
                entity.HasIndex(m => m.MessageId).IsUnique();
                entity.HasIndex(m => m.AggregateTourId);
                entity.HasIndex(m => m.Status);
            });

            modelBuilder.Entity<ExcelFieldDefinition>(entity =>
            {
                entity.HasIndex(d => new { d.TenantId, d.EntityScope, d.FieldKey }).IsUnique();
            });

            modelBuilder.Entity<ExcelFieldTag>(entity =>
            {
                entity.HasIndex(t => t.NormalizedTag);
                entity.HasOne(t => t.FieldDefinition)
                    .WithMany(d => d.Tags)
                    .HasForeignKey(t => t.FieldDefinitionId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ExcelFieldAllowedValue>(entity =>
            {
                entity.HasIndex(v => new { v.FieldDefinitionId, v.CanonicalValue }).IsUnique();
                entity.HasOne(v => v.FieldDefinition)
                    .WithMany(d => d.AllowedValues)
                    .HasForeignKey(v => v.FieldDefinitionId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ExcelFieldValueTag>(entity =>
            {
                entity.HasIndex(vt => vt.NormalizedTag);
                entity.HasOne(vt => vt.AllowedValue)
                    .WithMany(v => v.ValueTags)
                    .HasForeignKey(vt => vt.AllowedValueId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ProjectItinerary>().Property(x => x.EstimatedCostPerPax).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<ProjectItinerary>().Property(x => x.EstimatedSellPricePerPax).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<ProjectItinerary>().Property(x => x.TargetMarginPct).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<ProjectItinerary>()
                .HasOne(x => x.Project)
                .WithMany(p => p.Itineraries)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ExcursionPackage>().Property(x => x.SalePrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<ExcursionPackageItem>().Property(x => x.RevenueAllocationPercentage).HasColumnType("decimal(5,2)");

            modelBuilder.Entity<ExcursionPackageItem>()
                .HasOne(pi => pi.ExcursionPackage)
                .WithMany(p => p.PackageItems)
                .HasForeignKey(pi => pi.ExcursionPackageId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ExcursionPackageItem>()
                .HasOne(pi => pi.Excursion)
                .WithMany()
                .HasForeignKey(pi => pi.ExcursionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TourExcursionSale>()
                .HasOne(s => s.ExcursionPackage)
                .WithMany(p => p.Sales)
                .HasForeignKey(s => s.ExcursionPackageId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<TourService>()
                .HasOne(ts => ts.Vendor)
                .WithMany()
                .HasForeignKey(ts => ts.VendorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<TourService>()
                .HasOne(ts => ts.ExcursionPackage)
                .WithMany()
                .HasForeignKey(ts => ts.ExcursionPackageId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<Driver>().Property(x => x.DailyRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Excursion>().Property(x => x.Price).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Excursion>().Property(x => x.SalePrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Guide>().Property(x => x.DailyRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.SingleRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.DoubleRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.TwinRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.TripleRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.DblEbRoomRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.DblEbPaxRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.ReviewScore).HasColumnType("decimal(4,2)");
            modelBuilder.Entity<Hotel>().Property(x => x.LastBenchmarkDblRateEur).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Hotel>(entity =>
            {
                entity.HasIndex(h => new { h.TenantId, h.RateHawkHid })
                    .HasFilter("[RateHawkHid] IS NOT NULL");
                entity.HasIndex(h => new { h.TenantId, h.DataForSeoHotelId })
                    .HasFilter("[DataForSeoHotelId] IS NOT NULL");
                entity.HasIndex(h => new { h.TenantId, h.CityNormalized, h.StarRating });
            });
            modelBuilder.Entity<Project>().Property(x => x.ApproxBudget).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<TourService>().Property(x => x.Quantity).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<TourExcursionSale>().Property(x => x.UnitPrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<TransportCompany>().Property(x => x.DailyRate).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<TreasuryAccount>(entity =>
            {
                entity.HasIndex(a => new { a.TenantId, a.Code }).IsUnique();
            });

            modelBuilder.Entity<BankImportBatch>(entity =>
            {
                entity.HasIndex(b => b.TreasuryAccountId);
            });

            modelBuilder.Entity<TreasuryTransaction>(entity =>
            {
                entity.HasIndex(t => t.TreasuryAccountId);
                entity.HasIndex(t => t.TransactionDate);
                entity.HasIndex(t => t.LinkedTourId);
                entity.HasIndex(t => t.ExternalTransactionHash)
                    .IsUnique()
                    .HasFilter("[ExternalTransactionHash] IS NOT NULL");
                entity.HasOne(t => t.TreasuryAccount)
                    .WithMany()
                    .HasForeignKey(t => t.TreasuryAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<GuideCashHandover>(entity =>
            {
                entity.HasIndex(g => g.TourId);
                entity.HasIndex(g => g.Status);
            });

            modelBuilder.Entity<OpexCategory>(entity =>
            {
                entity.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
            });

            modelBuilder.Entity<OpexRecurringTemplate>(entity =>
            {
                entity.HasIndex(r => r.CategoryId);
            });

            modelBuilder.Entity<OpexExpenseItem>(entity =>
            {
                entity.HasIndex(e => e.CategoryId);
                entity.HasIndex(e => e.DueDate);
                entity.HasIndex(e => new { e.RecurringTemplateId, e.PeriodMonth })
                    .IsUnique()
                    .HasFilter("[RecurringTemplateId] IS NOT NULL");
                entity.HasOne(e => e.Category)
                    .WithMany()
                    .HasForeignKey(e => e.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<FxRateSnapshot>(entity =>
            {
                entity.HasIndex(f => new { f.TenantId, f.BaseCurrency, f.QuoteCurrency, f.RateDate }).IsUnique();
            });

            modelBuilder.Entity<CashFlowScenario>(entity =>
            {
                entity.HasIndex(s => s.Name);
            });

            modelBuilder.Entity<IntegrationProviderSetting>(entity =>
            {
                entity.HasIndex(p => new { p.TenantId, p.ProviderKey }).IsUnique();
            });

            modelBuilder.Entity<RoutePlanTemplate>(entity =>
            {
                entity.HasIndex(r => new { r.RouteCode, r.Nights });
            });

            modelBuilder.Entity<TourDailyPlan>(entity =>
            {
                entity.HasIndex(d => new { d.TenantId, d.TourId, d.DayNumber }).IsUnique();
                entity.HasOne(d => d.Tour)
                    .WithMany()
                    .HasForeignKey(d => d.TourId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<TenantCatalogItem>(entity =>
            {
                entity.HasIndex(c => new { c.TenantId, c.CatalogKey, c.ItemCode }).IsUnique();
            });

            modelBuilder.Entity<AiBridgeApiKey>(entity =>
            {
                entity.HasIndex(k => k.KeyHashSha256).IsUnique();
                entity.HasIndex(k => new { k.TenantId, k.IsRevoked });
            });

            modelBuilder.Entity<AiBridgeProposal>(entity =>
            {
                entity.HasIndex(p => new { p.TenantId, p.Status, p.CreatedAtUtc });
            });

            modelBuilder.Entity<AiKnowledgeItemVersion>(entity =>
            {
                entity.HasIndex(v => new { v.TenantId, v.KnowledgeItemId, v.VersionNumber }).IsUnique();
            });

            modelBuilder.Entity<AiBridgeEvaluationRun>(entity =>
            {
                entity.HasIndex(e => new { e.TenantId, e.Domain, e.CreatedAtUtc });
            });

            foreach (var relationship in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            {
                // Preserve explicitly configured Cascade / SetNull relationships; default remaining FKs to Restrict
                if (relationship.DeleteBehavior != DeleteBehavior.Cascade && relationship.DeleteBehavior != DeleteBehavior.SetNull)
                {
                    relationship.DeleteBehavior = DeleteBehavior.Restrict;
                }
            }

            // Seed ServiceCategories
            modelBuilder.Entity<ServiceCategory>().HasData(
                new ServiceCategory { Id = 1, Name = "Hotel", Type = "Expense", Classification = "Standard" },
                new ServiceCategory { Id = 2, Name = "Flight", Type = "Expense", Classification = "Standard" },
                new ServiceCategory { Id = 3, Name = "Transport", Type = "Expense", Classification = "Standard" },
                new ServiceCategory { Id = 4, Name = "Guide", Type = "Expense", Classification = "Standard" },
                new ServiceCategory { Id = 5, Name = "Driver", Type = "Expense", Classification = "Standard" },
                new ServiceCategory { Id = 6, Name = "Excursion", Type = "Revenue", Classification = "Extra" },
                new ServiceCategory { Id = 7, Name = "Tour Package Fee", Type = "Revenue", Classification = "Extra" },
                new ServiceCategory { Id = 8, Name = "Client Flat Invoice", Type = "Revenue", Classification = "Extra" },
                new ServiceCategory { Id = 9, Name = "Parking", Type = "Expense", Classification = "Other" },
                new ServiceCategory { Id = 10, Name = "Tips", Type = "Expense", Classification = "Other" },
                new ServiceCategory { Id = 11, Name = "City Tax", Type = "Revenue", Classification = "Other" }
            );

            // Seed TourStatuses
            modelBuilder.Entity<TourStatus>().HasData(
                new TourStatus { Id = 1, Name = "Draft", OrderIndex = 1 },
                new TourStatus { Id = 2, Name = "Proposal", OrderIndex = 2 },
                new TourStatus { Id = 3, Name = "Confirmed", OrderIndex = 3 },
                new TourStatus { Id = 4, Name = "In Progress", OrderIndex = 4 },
                new TourStatus { Id = 5, Name = "Completed", OrderIndex = 5 },
                new TourStatus { Id = 6, Name = "Cancelled", OrderIndex = 6 }
            );

            // Seed ProjectStatuses
            modelBuilder.Entity<ProjectStatus>().HasData(
                new ProjectStatus { Id = 1, Name = "Draft", OrderIndex = 1 },
                new ProjectStatus { Id = 2, Name = "Planning", OrderIndex = 2 },
                new ProjectStatus { Id = 3, Name = "Active", OrderIndex = 3 },
                new ProjectStatus { Id = 4, Name = "On Hold", OrderIndex = 4 },
                new ProjectStatus { Id = 5, Name = "Completed", OrderIndex = 5 },
                new ProjectStatus { Id = 6, Name = "Cancelled", OrderIndex = 6 }
            );

            // Seed missing master data
            modelBuilder.Entity<TransportCompany>().HasData(new TransportCompany { Id = 1, Name = "Sample Transport Co.", Email = "info@transport.com", FleetSize = 15, DailyRate = 150m });
            modelBuilder.Entity<Driver>().HasData(new Driver { Id = 1, Name = "John Doe", PhoneNumber = "123-456-7890", DailyRate = 50m, TransportCompanyId = 1 });
            modelBuilder.Entity<Vendor>().HasData(new Vendor { Id = 1, Name = "Sample Vendor", Email = "vendor@test.com", ServiceType = "Catering" });
            modelBuilder.Entity<Excursion>().HasData(new Excursion { Id = 1, Name = "City Tour", Type = "Half Day", Price = 30m, SalePrice = 50m });
            modelBuilder.Entity<Guide>().HasData(new Guide { Id = 1, Name = "Jane Smith", Language = "English", PhoneNumber = "098-765-4321", DailyRate = 100m });

            // Seed Users
            modelBuilder.Entity<User>().HasData(
                new User { Id = 1, Email = "evren@uno-dmc.cz", Password = "FenerliDerya@1907", Name = "Evren", Role = "Administrator", IsActive = true, CreatedAt = DateTime.SpecifyKind(new DateTime(2026, 8, 1, 0, 0, 0), DateTimeKind.Utc) },
                new User { Id = 2, Email = "gersencelebi@gmail.com", Password = "FenerliErsen@1907", Name = "G. Ersen Çelebi", Role = "Administrator", IsActive = true, CreatedAt = DateTime.SpecifyKind(new DateTime(2026, 8, 1, 0, 0, 0), DateTimeKind.Utc) },
                new User { Id = 3, Email = "tuana@uno-dmc.cz", Password = "medCezir@1993", Name = "Tuana", Role = "Administrator", IsActive = true, CreatedAt = DateTime.SpecifyKind(new DateTime(2026, 8, 12, 0, 0, 0), DateTimeKind.Utc) },
                new User { Id = 4, Email = "deniz.evren@uno-dmc.cz", Password = "FenerliDeniz@1907", Name = "Deniz Evren", Role = "Administrator", IsActive = true, CreatedAt = DateTime.SpecifyKind(new DateTime(2026, 8, 12, 0, 0, 0), DateTimeKind.Utc) }
            );
            // Platform multi-tenant registry indexes
            modelBuilder.Entity<PlatformTenant>(entity =>
            {
                entity.HasIndex(t => t.Slug).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantDomain>(entity =>
            {
                entity.HasIndex(d => d.Hostname).IsUnique();
                entity.HasIndex(d => d.TenantId);
            });
            modelBuilder.Entity<PlatformTenantConfiguration>(entity =>
            {
                entity.HasIndex(c => new { c.TenantId, c.ConfigDomain, c.Version }).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantStrategyBinding>(entity =>
            {
                entity.HasIndex(b => new { b.TenantId, b.ContractName }).IsUnique();
            });
            modelBuilder.Entity<PlatformAuditLog>(entity =>
            {
                entity.HasIndex(a => a.TargetTenantId);
                entity.HasIndex(a => a.TimestampUtc);
            });
            modelBuilder.Entity<PlatformSubscriptionPlan>(entity =>
            {
                entity.HasIndex(p => p.PlanKey).IsUnique();
            });
            modelBuilder.Entity<PlatformGlobalCapabilityFlag>(entity =>
            {
                entity.HasIndex(f => f.CapabilityKey).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantFeatureOverride>(entity =>
            {
                entity.HasIndex(o => new { o.TenantId, o.CapabilityKey }).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantQuota>(entity =>
            {
                entity.HasIndex(q => q.TenantId).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantRolePermission>(entity =>
            {
                entity.HasIndex(r => new { r.TenantId, r.RoleName, r.ScreenKey }).IsUnique();
            });
            modelBuilder.Entity<PlatformTenantSubscription>(entity =>
            {
                entity.HasIndex(s => s.TenantId).IsUnique();
            });
            modelBuilder.Entity<PlatformBillingWebhookEvent>(entity =>
            {
                entity.HasIndex(e => e.WebhookEventId).IsUnique();
            });
            modelBuilder.Entity<PlatformBillingInvoice>(entity =>
            {
                entity.HasIndex(i => new { i.TenantId, i.IssuedAtUtc });
            });
            modelBuilder.Entity<AiPlatformSkillRegistry>(entity =>
            {
                entity.HasIndex(s => s.SkillKey).IsUnique();
            });
            modelBuilder.Entity<AiTenantSkillBinding>(entity =>
            {
                entity.HasIndex(b => new { b.TenantId, b.SkillKey }).IsUnique();
            });
            modelBuilder.Entity<AiTenantSkillOverlay>(entity =>
            {
                entity.HasIndex(o => new { o.TenantId, o.SkillKey, o.Version }).IsUnique();
            });
            modelBuilder.Entity<AiVectorIndexEntry>(entity =>
            {
                entity.HasIndex(v => new { v.TenantId, v.VisibilityScope, v.Namespace });
            });
            modelBuilder.Entity<AiTenantConfiguration>(entity =>
            {
                entity.HasIndex(c => c.TenantId).IsUnique();
            });
            modelBuilder.Entity<AiTenantQuotaBudget>(entity =>
            {
                entity.HasIndex(b => new { b.TenantId, b.YearMonth }).IsUnique();
            });
            modelBuilder.Entity<TourPhaseTaskTemplate>(entity =>
            {
                entity.HasIndex(t => new { t.TenantId, t.TourStatusCode, t.IsActive });
            });
            modelBuilder.Entity<TourTaskInstance>(entity =>
            {
                entity.HasIndex(t => new { t.TenantId, t.TourId, t.TourStatusCode });
                entity.HasIndex(t => new { t.TenantId, t.AssignedRoleKey, t.AssignedUserId, t.Status });
            });

            // Sprint M12 indexes & unique constraints
            modelBuilder.Entity<MyDmc.Api.Models.Finance.TourServiceInvoiceLink>(entity =>
            {
                entity.HasIndex(l => new { l.TenantId, l.TourId });
                entity.HasIndex(l => new { l.TenantId, l.TourServiceId });
                entity.HasIndex(l => new { l.TenantId, l.InvoiceId });
            });

            modelBuilder.Entity<MyDmc.Api.Models.Finance.FinanceInvoiceServiceAlias>(entity =>
            {
                entity.HasIndex(a => new { a.TenantId, a.NormalizedSupplierName });
                entity.HasIndex(a => new { a.TenantId, a.SupplierVatId });
            });

            modelBuilder.Entity<TourExcursionSchedule>(entity =>
            {
                entity.HasIndex(s => new { s.TenantId, s.TourId, s.DayNumber, s.TimeSlotType }).IsUnique();
                entity.HasIndex(s => new { s.TenantId, s.TourId });
            });

            // Ring 1 — EF Core Global Query Filters for every ITenantScopedEntity
            var applyFilterMethod = typeof(MyDmcDbContext)
                .GetMethod(nameof(ApplyTenantQueryFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                if (typeof(ITenantScopedEntity).IsAssignableFrom(entityType.ClrType))
                {
                    if (entityType.ClrType == typeof(AiVectorIndexEntry))
                    {
                        // Ai_VectorIndex allows reading PlatformShared + caller's TenantPrivate (Ring 2 still blocks cross-tenant writes)
                        modelBuilder.Entity<AiVectorIndexEntry>()
                            .HasQueryFilter(e => BypassTenantFilter || e.TenantId == CurrentTenantId || e.VisibilityScope == "PlatformShared");
                    }
                    else
                    {
                        applyFilterMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, new object[] { modelBuilder });
                    }
                    modelBuilder.Entity(entityType.ClrType).Property(nameof(ITenantScopedEntity.TenantId)).HasDefaultValue(1);
                    modelBuilder.Entity(entityType.ClrType).HasIndex(nameof(ITenantScopedEntity.TenantId));
                }
            }
        }

        private void ApplyTenantQueryFilter<TEntity>(ModelBuilder modelBuilder)
            where TEntity : class, ITenantScopedEntity
        {
            modelBuilder.Entity<TEntity>().HasQueryFilter(e => BypassTenantFilter || e.TenantId == CurrentTenantId);
        }

        private void EnsureTenantIdStamped()
        {
            var activeTenantId = CurrentTenantId;
            foreach (var entry in ChangeTracker.Entries<ITenantScopedEntity>())
            {
                if (entry.State == EntityState.Added && entry.Entity.TenantId <= 0)
                {
                    entry.Entity.TenantId = activeTenantId;
                }
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            EnsureTenantIdStamped();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            EnsureTenantIdStamped();
            var auditEntries = new List<AuditLog>();

            var entries = ChangeTracker.Entries()
                .Where(e => e.Entity is not AuditLog && 
                           (e.State == EntityState.Added || e.State == EntityState.Modified || e.State == EntityState.Deleted))
                .ToList();

            var trackedEntities = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Project", "Tour", "Hotel", "Guide", "Driver", "TransportCompany", "Excursion", "ServiceCategory", "Client", "Vendor",
                "TourService", "TourExcursionSale", "Booking", "Passenger"
            };

            var addedEntries = new List<(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry, AuditLog Log)>();

            // Resolve actor
            string userName = "G. Ersen Çelebi";
            string userEmail = "gersencelebi@gmail.com";
            string userRole = "Administrator";
            int userId = 2;

            var httpContext = _httpContextAccessor?.HttpContext;
            if (httpContext != null)
            {
                if (httpContext.Request.Headers.TryGetValue("X-User-Id", out var uidH) && int.TryParse(uidH.ToString(), out var parsedUid) && parsedUid > 0)
                    userId = parsedUid;
                if (httpContext.Request.Headers.TryGetValue("X-User-Email", out var emailH) && !string.IsNullOrWhiteSpace(emailH))
                    userEmail = Uri.UnescapeDataString(emailH.ToString());
                if (httpContext.Request.Headers.TryGetValue("X-User-Name", out var nameH) && !string.IsNullOrWhiteSpace(nameH))
                    userName = Uri.UnescapeDataString(nameH.ToString());
                if (httpContext.Request.Headers.TryGetValue("X-User-Role", out var roleH) && !string.IsNullOrWhiteSpace(roleH))
                    userRole = Uri.UnescapeDataString(roleH.ToString());
            }

            foreach (var entry in entries)
            {
                var entityType = entry.Entity.GetType();
                var entityName = entityType.Name;

                if (!trackedEntities.Contains(entityName))
                    continue;

                string action = entry.State switch
                {
                    EntityState.Added => "CREATE",
                    EntityState.Modified => "UPDATE",
                    EntityState.Deleted => "DELETE",
                    _ => ""
                };

                var primaryKey = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
                var pkVal = primaryKey?.CurrentValue?.ToString() ?? "";
                var entityId = pkVal;

                var tourIdProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "TourId");
                if (tourIdProp?.CurrentValue != null && (entityName == "TourService" || entityName == "Booking" || entityName == "Passenger"))
                {
                    entityId = tourIdProp.CurrentValue.ToString() ?? pkVal;
                }

                var nameProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Name" || p.Metadata.Name == "TourCode" || p.Metadata.Name == "ProjectCode" || p.Metadata.Name == "Description" || p.Metadata.Name == "ServiceType");
                var nameVal = nameProp?.CurrentValue?.ToString() ?? $"{entityName} #{pkVal}";

                if (entityName == "Passenger")
                {
                    var fn = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "FirstName")?.CurrentValue?.ToString() ?? "";
                    var ln = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "LastName")?.CurrentValue?.ToString() ?? "";
                    nameVal = $"{fn} {ln}".Trim();
                    if (string.IsNullOrEmpty(nameVal)) nameVal = $"Passenger #{pkVal}";
                }

                string summary = action switch
                {
                    "CREATE" => entityName switch
                    {
                        "TourService" => $"Added service '{nameVal}' to Tour #{entityId}",
                        "Booking" => $"Created booking '{nameVal}' for Tour #{entityId}",
                        "Passenger" => $"Added passenger {nameVal} to Tour #{entityId}",
                        _ => $"Created {entityName.ToLower()} {nameVal}"
                    },
                    "UPDATE" => entityName switch
                    {
                        "TourService" => $"Updated service '{nameVal}' on Tour #{entityId}",
                        "Booking" => $"Updated booking '{nameVal}' on Tour #{entityId}",
                        "Passenger" => $"Updated passenger {nameVal} on Tour #{entityId}",
                        _ => $"Updated {entityName.ToLower()} {nameVal}"
                    },
                    "DELETE" => entityName switch
                    {
                        "TourService" => $"Deleted service '{nameVal}' from Tour #{entityId}",
                        "Booking" => $"Deleted booking '{nameVal}' from Tour #{entityId}",
                        "Passenger" => $"Deleted passenger {nameVal} from Tour #{entityId}",
                        _ => $"Deleted {entityName.ToLower()} {nameVal}"
                    },
                    _ => $"{action} {entityName}"
                };

                string? oldValuesJson = null;
                string? newValuesJson = null;

                if (entry.State == EntityState.Modified)
                {
                    var oldValues = new Dictionary<string, object?>();
                    var newValues = new Dictionary<string, object?>();

                    foreach (var prop in entry.Properties)
                    {
                        if (prop.IsModified && prop.Metadata.Name != "Id")
                        {
                            oldValues[prop.Metadata.Name] = prop.OriginalValue;
                            newValues[prop.Metadata.Name] = prop.CurrentValue;
                        }
                    }

                    if (oldValues.Count > 0)
                    {
                        oldValuesJson = System.Text.Json.JsonSerializer.Serialize(oldValues);
                        newValuesJson = System.Text.Json.JsonSerializer.Serialize(newValues);
                    }
                }

                var entryTenantId = entry.Entity is ITenantScopedEntity scoped && scoped.TenantId > 0
                    ? scoped.TenantId
                    : CurrentTenantId;

                var log = new AuditLog
                {
                    TenantId = entryTenantId,
                    UserId = userId,
                    UserName = userName,
                    UserEmail = userEmail,
                    UserRole = userRole,
                    Action = action,
                    EntityName = entityName,
                    EntityId = entityId,
                    Summary = summary,
                    OldValuesJson = oldValuesJson,
                    NewValuesJson = newValuesJson,
                    Timestamp = DateTime.UtcNow
                };

                auditEntries.Add(log);

                if (entry.State == EntityState.Added)
                {
                    addedEntries.Add((entry, log));
                }
            }

            var result = await base.SaveChangesAsync(cancellationToken);

            if (auditEntries.Count > 0)
            {
                foreach (var (entry, log) in addedEntries)
                {
                    var tourIdProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "TourId");
                    if (tourIdProp?.CurrentValue != null && (log.EntityName == "TourService" || log.EntityName == "Booking" || log.EntityName == "Passenger"))
                    {
                        log.EntityId = tourIdProp.CurrentValue.ToString() ?? log.EntityId;
                    }
                    else
                    {
                        var primaryKey = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
                        if (primaryKey?.CurrentValue != null)
                        {
                            log.EntityId = primaryKey.CurrentValue.ToString() ?? "";
                        }
                    }
                }

                AuditLogs.AddRange(auditEntries);
                await base.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }
}
