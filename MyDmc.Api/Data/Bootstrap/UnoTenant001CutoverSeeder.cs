using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data.Tenancy;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Ai;
using MyDmc.Api.Models.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data.Bootstrap
{
    /// <summary>
    /// Idempotent Day-1 invisible cutover seeder for Tenant #001 (Uno DMC Czechia).
    /// Runs strictly inside Data\Bootstrap (schema DDL) after legacy Program.cs table patches.
    /// Guarantees 100% row & primary-key ID preservation across all existing UNO tables.
    /// </summary>
    public static class UnoTenant001CutoverSeeder
    {
        public static async Task<int> BackfillAndSeedAsync(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            string contentRootPath,
            ILogger logger,
            CancellationToken ct = default,
            IConfiguration? configuration = null)
        {
            using var bypass = tenantContext.BeginSuperAdminBypassScope("startup-cutover-seeder");

            if (db.Database.IsSqlServer())
            {
                await EnsureLegacyMigrationColumnsAsync(db, ct);
                await EnsurePlatformTablesAsync(db, ct);
                await EnsureTenantIdColumnsAndIndexesAsync(db, logger, ct);
            }
            else
            {
                await db.Database.EnsureCreatedAsync(ct);
            }

            // 1. Seed Tenant #001 (Uno DMC Czechia)
            var presetJson = LoadPresetJson(contentRootPath);
            string brandingJson = ExtractBrandingJson(presetJson);

            var tenant1 = await db.PlatformTenants.FirstOrDefaultAsync(t => t.Slug == "uno-dmc", ct);
            if (tenant1 == null)
            {
                tenant1 = new PlatformTenant
                {
                    Slug = "uno-dmc",
                    DisplayName = "Uno DMC Czechia",
                    LegalName = "Uno DMC s.r.o.",
                    PlanTier = "Enterprise",
                    Status = "Active",
                    IsPrimaryDefault = true,
                    DefaultCurrency = "EUR",
                    DefaultTimezone = "Europe/Prague",
                    DefaultLocale = "en",
                    LegacyStorageFallbackEnabled = true,
                    BrandingJson = brandingJson,
                    PublishedConfigVersion = 1,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };

                if (db.Database.IsSqlServer())
                {
                    // Ensure Tenant #001 gets Id = 1 deterministically
                    var existingId1 = await db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == 1, ct);
                    if (existingId1 == null)
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
IF NOT EXISTS (SELECT 1 FROM [dbo].[Platform_Tenants] WHERE [Id] = 1)
BEGIN
    SET IDENTITY_INSERT [dbo].[Platform_Tenants] ON;
    INSERT INTO [dbo].[Platform_Tenants]
        ([Id], [Slug], [DisplayName], [LegalName], [PlanTier], [Status], [IsPrimaryDefault],
         [DefaultCurrency], [DefaultTimezone], [DefaultLocale], [LegacyStorageFallbackEnabled],
         [BrandingJson], [PublishedConfigVersion], [CreatedAtUtc], [UpdatedAtUtc])
    VALUES
        (1, N'uno-dmc', N'Uno DMC Czechia', N'Uno DMC s.r.o.', N'Enterprise', N'Active', 1,
         N'EUR', N'Europe/Prague', N'en', 1, {0}, 1, GETUTCDATE(), GETUTCDATE());
    SET IDENTITY_INSERT [dbo].[Platform_Tenants] OFF;
END", new object[] { brandingJson }, ct);
                        tenant1 = await db.PlatformTenants.FirstAsync(t => t.Id == 1, ct);
                    }
                    else
                    {
                        tenant1 = existingId1;
                    }
                }
                else
                {
                    tenant1.Id = 1;
                    db.PlatformTenants.Add(tenant1);
                    await db.SaveChangesAsync(ct);
                }
            }
            else if (string.IsNullOrWhiteSpace(tenant1.BrandingJson))
            {
                tenant1.BrandingJson = brandingJson;
                tenant1.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            // 2. Seed Tenant #001 Domains (uno-dmc.cz, site84253.siteasp.net, localhost, etc.)
            var unoDomains = new (string Host, string Type, bool IsPrimary)[]
            {
                ("uno-dmc.cz", "CustomDomain", true),
                ("www.uno-dmc.cz", "LegacyAlias", false),
                ("site84253.siteasp.net", "LegacyAlias", false),
                ("unodmc.runasp.net", "LegacyAlias", false),
                ("uno-dmc.mydmc.ai", "Subdomain", false),
                ("localhost", "LegacyAlias", false),
                ("127.0.0.1", "LegacyAlias", false)
            };

            foreach (var (host, domainType, isPrimary) in unoDomains)
            {
                var exists = await db.PlatformTenantDomains.AnyAsync(d => d.Hostname.ToLower() == host, ct);
                if (!exists)
                {
                    db.PlatformTenantDomains.Add(new PlatformTenantDomain
                    {
                        TenantId = tenant1.Id,
                        Hostname = host,
                        DomainType = domainType,
                        IsPrimary = isPrimary,
                        IsVerified = true,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }
            }
            await db.SaveChangesAsync(ct);

            // 3. Seed UnoClassicCompatibilityPreset.json as Published v1 for Tenant #001
            var presetExists = await db.PlatformTenantConfigurations.AnyAsync(
                c => c.TenantId == tenant1.Id && c.ConfigDomain == "Preset" && c.Version == 1, ct);
            if (!presetExists)
            {
                var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(presetJson))).ToLowerInvariant();
                db.PlatformTenantConfigurations.Add(new PlatformTenantConfiguration
                {
                    TenantId = tenant1.Id,
                    ConfigDomain = "Preset",
                    Version = 1,
                    Status = "Published",
                    PayloadJson = presetJson,
                    Checksum = checksum,
                    PublishedBy = "system-cutover-seeder",
                    PublishedAtUtc = DateTime.UtcNow,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync(ct);
            }

            // 4. Ensure Accounting.PohodaXmlAdapter flag exists and is enabled for Tenant #001
            var pohodaFlag = await db.FeatureFlags.FirstOrDefaultAsync(
                f => f.TenantId == tenant1.Id && f.Key == "Accounting.PohodaXmlAdapter", ct);
            if (pohodaFlag == null)
            {
                db.FeatureFlags.Add(new FeatureFlag
                {
                    TenantId = tenant1.Id,
                    Key = "Accounting.PohodaXmlAdapter",
                    DisplayName = "POHODA XML Accounting Adapter",
                    Description = "Enables Stormware POHODA XML accounting export for Czechia DMC operations (Tenant #001).",
                    Layer = "Backend",
                    Category = "Accounting",
                    IsEnabled = true,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = "system-cutover-seeder"
                });
                await db.SaveChangesAsync(ct);
            }

            // 5. Sprint M2/M3/M10: Seed SuperAdmin, promote platform operator, Layer-3 strategy binding for Tenant #001, Plans & Global Capabilities
            await SeedPlatformControlPlaneAndCapabilitiesAsync(db, tenant1.Id, configuration, ct);

            logger.LogInformation("UnoTenant001CutoverSeeder complete: Tenant #{TenantId} ({Slug}) active with UnoClassicCompatibilityPreset v1.",
                tenant1.Id, tenant1.Slug);
            return tenant1.Id;
        }

        private static async Task EnsureLegacyMigrationColumnsAsync(MyDmcDbContext db, CancellationToken ct)
        {
            const string sql = @"
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourServices')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DriverStartDate') ALTER TABLE [TourServices] ADD [DriverStartDate] datetime2 NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DriverEndDate') ALTER TABLE [TourServices] ADD [DriverEndDate] datetime2 NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DriverNights') ALTER TABLE [TourServices] ADD [DriverNights] int NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DriverRate') ALTER TABLE [TourServices] ADD [DriverRate] decimal(18,2) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DriverTotal') ALTER TABLE [TourServices] ADD [DriverTotal] decimal(18,2) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'GuideStartDate') ALTER TABLE [TourServices] ADD [GuideStartDate] datetime2 NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'GuideEndDate') ALTER TABLE [TourServices] ADD [GuideEndDate] datetime2 NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'GuideNights') ALTER TABLE [TourServices] ADD [GuideNights] int NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'GuideRate') ALTER TABLE [TourServices] ADD [GuideRate] decimal(18,2) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'GuideTotal') ALTER TABLE [TourServices] ADD [GuideTotal] decimal(18,2) NULL;
END;
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Hotels')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'DblEbPaxRate') ALTER TABLE [Hotels] ADD [DblEbPaxRate] decimal(18,2) NOT NULL DEFAULT (0);
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'DblEbRate') ALTER TABLE [Hotels] ADD [DblEbRate] decimal(18,2) NOT NULL DEFAULT (0);
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'DblEbRoomRate') ALTER TABLE [Hotels] ADD [DblEbRoomRate] decimal(18,2) NOT NULL DEFAULT (0);
    -- Sprint M11 (#69 — Track A): Unified Metadata Hotel Supplier Sync (RH / DFS)
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'SupplierSource') ALTER TABLE [Hotels] ADD [SupplierSource] nvarchar(30) NOT NULL DEFAULT N'CONTRACTED';
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'HasDirectContract') ALTER TABLE [Hotels] ADD [HasDirectContract] bit NOT NULL DEFAULT (1);
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'IsRateHawkSynced') ALTER TABLE [Hotels] ADD [IsRateHawkSynced] bit NOT NULL DEFAULT (0);
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'IsDataForSeoSynced') ALTER TABLE [Hotels] ADD [IsDataForSeoSynced] bit NOT NULL DEFAULT (0);
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'RateHawkHid') ALTER TABLE [Hotels] ADD [RateHawkHid] bigint NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'RateHawkHotelSlug') ALTER TABLE [Hotels] ADD [RateHawkHotelSlug] nvarchar(180) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'DataForSeoHotelId') ALTER TABLE [Hotels] ADD [DataForSeoHotelId] nvarchar(120) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'CityNormalized') ALTER TABLE [Hotels] ADD [CityNormalized] nvarchar(100) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'CountryCode') ALTER TABLE [Hotels] ADD [CountryCode] nvarchar(10) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'RegionCode') ALTER TABLE [Hotels] ADD [RegionCode] nvarchar(60) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'ReviewScore') ALTER TABLE [Hotels] ADD [ReviewScore] decimal(4,2) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'LastBenchmarkDblRateEur') ALTER TABLE [Hotels] ADD [LastBenchmarkDblRateEur] decimal(18,2) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Hotels') AND name = 'LastSupplierSyncAtUtc') ALTER TABLE [Hotels] ADD [LastSupplierSyncAtUtc] datetime2 NULL;
END;
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourServices')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'RateHawkHid') ALTER TABLE [TourServices] ADD [RateHawkHid] bigint NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'DataForSeoHotelId') ALTER TABLE [TourServices] ADD [DataForSeoHotelId] nvarchar(120) NULL;
END;
-- Sprint M4: Dynamic Metadata CustomFieldsJson + TenantCatalogItems
DECLARE @cfTables TABLE (Tbl sysname);
INSERT INTO @cfTables VALUES (N'Hotels'),(N'Guides'),(N'Drivers'),(N'TransportCompanies'),(N'Excursions'),(N'Vendors'),(N'Projects'),(N'Tours'),(N'TourServices');
DECLARE @cfTbl sysname;
DECLARE cf_cur CURSOR LOCAL FAST_FORWARD FOR SELECT Tbl FROM @cfTables;
OPEN cf_cur;
FETCH NEXT FROM cf_cur INTO @cfTbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF EXISTS (SELECT 1 FROM sys.tables WHERE name = @cfTbl) AND NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[' + @cfTbl + N']') AND name = N'CustomFieldsJson')
    BEGIN
        DECLARE @cfSql nvarchar(max) = N'ALTER TABLE [dbo].[' + @cfTbl + N'] ADD [CustomFieldsJson] nvarchar(max) NULL;';
        EXEC sp_executesql @cfSql;
    END;
    FETCH NEXT FROM cf_cur INTO @cfTbl;
END;
CLOSE cf_cur;
DEALLOCATE cf_cur;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TenantCatalogItems' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[TenantCatalogItems] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT (1),
        [CatalogKey] nvarchar(80) NOT NULL,
        [ItemCode] nvarchar(80) NOT NULL,
        [Label] nvarchar(200) NOT NULL,
        [SortOrder] int NOT NULL DEFAULT 0,
        [MetadataJson] nvarchar(max) NULL,
        [IsActive] bit NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_TenantCatalogItems] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_TenantCatalogItems_Tenant_Catalog_Code] ON [dbo].[TenantCatalogItems] ([TenantId], [CatalogKey], [ItemCode]);
END;";
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        private static async Task EnsurePlatformTablesAsync(MyDmcDbContext db, CancellationToken ct)
        {
            const string sql = @"
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_Tenants' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_Tenants] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [Slug] nvarchar(80) NOT NULL,
        [DisplayName] nvarchar(200) NOT NULL,
        [LegalName] nvarchar(250) NOT NULL DEFAULT '',
        [PlanTier] nvarchar(40) NOT NULL DEFAULT 'Enterprise',
        [Status] nvarchar(40) NOT NULL DEFAULT 'Active',
        [IsPrimaryDefault] bit NOT NULL DEFAULT 0,
        [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [DefaultTimezone] nvarchar(80) NOT NULL DEFAULT 'Europe/Prague',
        [DefaultLocale] nvarchar(20) NOT NULL DEFAULT 'en',
        [LegacyStorageFallbackEnabled] bit NOT NULL DEFAULT 0,
        [BrandingJson] nvarchar(max) NULL,
        [PublishedConfigVersion] int NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_Tenants] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_Tenants_Slug] ON [dbo].[Platform_Tenants] ([Slug]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantDomains' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantDomains] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [Hostname] nvarchar(255) NOT NULL,
        [DomainType] nvarchar(40) NOT NULL DEFAULT 'CustomDomain',
        [IsPrimary] bit NOT NULL DEFAULT 0,
        [IsVerified] bit NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantDomains] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Platform_TenantDomains_Platform_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [dbo].[Platform_Tenants]([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantDomains_Hostname] ON [dbo].[Platform_TenantDomains] ([Hostname]);
    CREATE INDEX [IX_Platform_TenantDomains_TenantId] ON [dbo].[Platform_TenantDomains] ([TenantId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantConfigurations' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantConfigurations] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [ConfigDomain] nvarchar(60) NOT NULL DEFAULT 'Preset',
        [Version] int NOT NULL DEFAULT 1,
        [Status] nvarchar(30) NOT NULL DEFAULT 'Published',
        [PayloadJson] nvarchar(max) NOT NULL,
        [Checksum] nvarchar(128) NULL,
        [PublishedBy] nvarchar(200) NULL,
        [PublishedAtUtc] datetime2 NULL,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantConfigurations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Platform_TenantConfigurations_Platform_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [dbo].[Platform_Tenants]([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantConfigurations_Tenant_Domain_Version]
        ON [dbo].[Platform_TenantConfigurations] ([TenantId], [ConfigDomain], [Version]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_AuditLogs' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_AuditLogs] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [ActorEmail] nvarchar(200) NOT NULL,
        [ActorRole] nvarchar(60) NOT NULL,
        [Action] nvarchar(100) NOT NULL,
        [TargetTenantId] int NULL,
        [Reason] nvarchar(500) NULL,
        [ImpersonationSessionId] nvarchar(100) NULL,
        [MetadataJson] nvarchar(max) NULL,
        [TimestampUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_AuditLogs] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Platform_AuditLogs_TargetTenantId] ON [dbo].[Platform_AuditLogs] ([TargetTenantId]);
    CREATE INDEX [IX_Platform_AuditLogs_TimestampUtc] ON [dbo].[Platform_AuditLogs] ([TimestampUtc]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantStrategyBindings' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantStrategyBindings] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [ContractName] nvarchar(120) NOT NULL,
        [StrategyKey] nvarchar(100) NOT NULL,
        [ConfigJson] nvarchar(max) NULL,
        [IsActive] bit NOT NULL DEFAULT 1,
        [UpdatedBy] nvarchar(200) NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantStrategyBindings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Platform_TenantStrategyBindings_Platform_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [dbo].[Platform_Tenants]([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantStrategyBindings_TenantId_ContractName]
        ON [dbo].[Platform_TenantStrategyBindings] ([TenantId], [ContractName]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_SubscriptionPlans' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_SubscriptionPlans] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [PlanKey] nvarchar(40) NOT NULL,
        [DisplayName] nvarchar(120) NOT NULL,
        [MonthlyPriceEur] decimal(18,2) NOT NULL DEFAULT 0,
        [MaxUsers] int NOT NULL DEFAULT 5,
        [MaxActiveToursPerYear] int NOT NULL DEFAULT 50,
        [MaxStorageGb] int NOT NULL DEFAULT 5,
        [MonthlyAiTokens] int NOT NULL DEFAULT 300000,
        [IncludedCapabilitiesJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [SortOrder] int NOT NULL DEFAULT 1,
        CONSTRAINT [PK_Platform_SubscriptionPlans] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_SubscriptionPlans_PlanKey] ON [dbo].[Platform_SubscriptionPlans] ([PlanKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_GlobalCapabilityFlags' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_GlobalCapabilityFlags] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [CapabilityKey] nvarchar(120) NOT NULL,
        [DisplayName] nvarchar(200) NOT NULL,
        [Category] nvarchar(60) NOT NULL DEFAULT 'Core',
        [Description] nvarchar(500) NOT NULL DEFAULT '',
        [GlobalKillSwitchEnabled] bit NOT NULL DEFAULT 1,
        [UpdatedBy] nvarchar(200) NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_GlobalCapabilityFlags] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_GlobalCapabilityFlags_CapabilityKey] ON [dbo].[Platform_GlobalCapabilityFlags] ([CapabilityKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantFeatureMatrix' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantFeatureMatrix] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [CapabilityKey] nvarchar(120) NOT NULL,
        [OverrideState] nvarchar(20) NOT NULL DEFAULT 'InheritPlan',
        [UpdatedBy] nvarchar(200) NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantFeatureMatrix] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantFeatureMatrix_TenantId_CapabilityKey] ON [dbo].[Platform_TenantFeatureMatrix] ([TenantId], [CapabilityKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantQuotas' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantQuotas] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [MaxUsersOverride] int NULL,
        [MaxActiveToursOverride] int NULL,
        [MaxStorageGbOverride] int NULL,
        [MonthlyAiTokensOverride] int NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantQuotas] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantQuotas_TenantId] ON [dbo].[Platform_TenantQuotas] ([TenantId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantRolePermissions' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantRolePermissions] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL,
        [RoleName] nvarchar(60) NOT NULL,
        [ScreenKey] nvarchar(100) NOT NULL,
        [CanView] bit NOT NULL DEFAULT 0,
        [CanEntry] bit NOT NULL DEFAULT 0,
        [CanUpdate] bit NOT NULL DEFAULT 0,
        [CanDelete] bit NOT NULL DEFAULT 0,
        [MaskPayrollDetail] bit NOT NULL DEFAULT 0,
        CONSTRAINT [PK_Platform_TenantRolePermissions] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantRolePermissions_Tenant_Role_Screen] ON [dbo].[Platform_TenantRolePermissions] ([TenantId], [RoleName], [ScreenKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_PlatformSkillRegistry' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_PlatformSkillRegistry] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [SkillKey] nvarchar(80) NOT NULL,
        [DisplayName] nvarchar(150) NOT NULL,
        [CapabilityFlagKey] nvarchar(120) NOT NULL DEFAULT '',
        [Category] nvarchar(60) NOT NULL DEFAULT 'Core',
        [Description] nvarchar(500) NOT NULL DEFAULT '',
        [BaseSystemPrompt] nvarchar(max) NOT NULL DEFAULT '',
        [SupportsDryRun] bit NOT NULL DEFAULT 1,
        [IsActive] bit NOT NULL DEFAULT 1,
        [SortOrder] int NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_PlatformSkillRegistry] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Ai_PlatformSkillRegistry_SkillKey] ON [dbo].[Ai_PlatformSkillRegistry] ([SkillKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_TenantSkillBindings' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_TenantSkillBindings] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [SkillKey] nvarchar(80) NOT NULL,
        [IsEnabled] bit NOT NULL DEFAULT 1,
        [ActiveOverlayVersion] int NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_TenantSkillBindings] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Ai_TenantSkillBindings_Tenant_Skill] ON [dbo].[Ai_TenantSkillBindings] ([TenantId], [SkillKey]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_TenantSkillOverlays' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_TenantSkillOverlays] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [SkillKey] nvarchar(80) NOT NULL,
        [Version] int NOT NULL DEFAULT 1,
        [Status] nvarchar(20) NOT NULL DEFAULT 'Published',
        [SystemPromptAppend] nvarchar(max) NOT NULL DEFAULT '',
        [TerminologyMapJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [DeterministicParamJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [FewShotOverridesJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [BlockedPatternsRegex] nvarchar(max) NOT NULL DEFAULT '',
        [UpdatedByEmail] nvarchar(200) NOT NULL DEFAULT 'system@mydmc.ai',
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_TenantSkillOverlays] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Ai_TenantSkillOverlays_Tenant_Skill_Version] ON [dbo].[Ai_TenantSkillOverlays] ([TenantId], [SkillKey], [Version]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_VectorIndex' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_VectorIndex] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [VisibilityScope] nvarchar(24) NOT NULL DEFAULT 'TenantPrivate',
        [Namespace] nvarchar(60) NOT NULL DEFAULT 'SOP',
        [EmbeddingModelId] nvarchar(80) NOT NULL DEFAULT 'mydmc-hash-fp16-768-v1',
        [SourceKey] nvarchar(160) NOT NULL,
        [Title] nvarchar(240) NOT NULL,
        [ContentSnippet] nvarchar(max) NOT NULL DEFAULT '',
        [VectorFp16] varbinary(1536) NOT NULL DEFAULT 0x,
        [MetadataJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_VectorIndex] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Ai_VectorIndex_Tenant_Scope_Ns] ON [dbo].[Ai_VectorIndex] ([TenantId], [VisibilityScope], [Namespace]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_TenantAiConfigurations' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_TenantAiConfigurations] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [RoutingTier] nvarchar(40) NOT NULL DEFAULT 'Tier1_PlatformManaged',
        [ByokProvider] nvarchar(40) NOT NULL DEFAULT 'None',
        [ByokApiKeyEncrypted] nvarchar(max) NULL,
        [ByokKeyMask] nvarchar(40) NULL,
        [PersonaCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [DefaultTargetMarginPct] decimal(5,2) NOT NULL DEFAULT 18.00,
        [DefaultLanguage] nvarchar(12) NOT NULL DEFAULT 'en',
        [AllowedCorridorsJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [HotelSourcingMode] nvarchar(32) NOT NULL DEFAULT 'MasterDataOnly',
        [AiBridgeApiKeyHash] nvarchar(128) NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_TenantAiConfigurations] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Ai_TenantAiConfigurations_TenantId] ON [dbo].[Ai_TenantAiConfigurations] ([TenantId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_TenantAiUsageLedger' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_TenantAiUsageLedger] (
        [Id] bigint IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [SkillKey] nvarchar(80) NOT NULL,
        [RoutingTier] nvarchar(40) NOT NULL DEFAULT 'Tier0_Deterministic',
        [InputTokens] int NOT NULL DEFAULT 0,
        [OutputTokens] int NOT NULL DEFAULT 0,
        [VisionPages] int NOT NULL DEFAULT 0,
        [EstimatedCostUsd] decimal(12,6) NOT NULL DEFAULT 0,
        [FallbackToTier0] bit NOT NULL DEFAULT 0,
        [ActorEmail] nvarchar(200) NOT NULL DEFAULT 'system@mydmc.ai',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_TenantAiUsageLedger] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Ai_TenantAiUsageLedger_Tenant_Created] ON [dbo].[Ai_TenantAiUsageLedger] ([TenantId], [CreatedAtUtc]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ai_TenantAiQuotaBudgets' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Ai_TenantAiQuotaBudgets] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [YearMonth] nvarchar(7) NOT NULL,
        [MonthlyTokenLimit] int NOT NULL DEFAULT 3000000,
        [MonthlyVisionPageLimit] int NOT NULL DEFAULT 500,
        [WarningThresholdPct] int NOT NULL DEFAULT 80,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Ai_TenantAiQuotaBudgets] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Ai_TenantAiQuotaBudgets_Tenant_YearMonth] ON [dbo].[Ai_TenantAiQuotaBudgets] ([TenantId], [YearMonth]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Tour_PhaseTaskTemplates' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Tour_PhaseTaskTemplates] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [TourStatusCode] nvarchar(60) NOT NULL,
        [PhaseLaneKey] nvarchar(60) NOT NULL DEFAULT '',
        [TaskCode] nvarchar(80) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NOT NULL DEFAULT '',
        [AssignedRoleKey] nvarchar(60) NOT NULL DEFAULT 'BackOffice',
        [AssignmentStrategy] nvarchar(40) NOT NULL DEFAULT 'RoleQueue',
        [DeadlineRuleType] nvarchar(40) NOT NULL DEFAULT 'HoursAfterStatusChange',
        [DeadlineOffsetValue] int NOT NULL DEFAULT 48,
        [IsDeadlineEditable] bit NOT NULL DEFAULT 1,
        [EditableByRolesJson] nvarchar(max) NOT NULL DEFAULT '[""Administrator"",""OperationsManager"",""Manager""]',
        [IsMandatoryForNextTransition] bit NOT NULL DEFAULT 0,
        [Priority] nvarchar(20) NOT NULL DEFAULT 'Medium',
        [SortOrder] int NOT NULL DEFAULT 1,
        [IsActive] bit NOT NULL DEFAULT 1,
        [Version] int NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Tour_PhaseTaskTemplates] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Tour_PhaseTaskTemplates_Tenant_Status] ON [dbo].[Tour_PhaseTaskTemplates] ([TenantId], [TourStatusCode], [IsActive]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Tour_TaskInstances' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Tour_TaskInstances] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [TourId] int NOT NULL,
        [ProjectId] int NOT NULL,
        [TemplateId] int NULL,
        [TourStatusCode] nvarchar(60) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NOT NULL DEFAULT '',
        [AssignedRoleKey] nvarchar(60) NOT NULL DEFAULT 'BackOffice',
        [AssignedUserId] int NULL,
        [Status] nvarchar(24) NOT NULL DEFAULT 'Open',
        [Priority] nvarchar(20) NOT NULL DEFAULT 'Medium',
        [OriginalDueAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [DueAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [IsDeadlineEditable] bit NOT NULL DEFAULT 1,
        [IsMandatoryForNextTransition] bit NOT NULL DEFAULT 0,
        [DeadlineOverrideReason] nvarchar(500) NULL,
        [CompletedAtUtc] datetime2 NULL,
        [CompletedByUserId] int NULL,
        [TransitionCorrelationId] nvarchar(80) NULL,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Tour_TaskInstances] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Tour_TaskInstances_Tenant_Tour_Status] ON [dbo].[Tour_TaskInstances] ([TenantId], [TourId], [TourStatusCode]);
    CREATE INDEX [IX_Tour_TaskInstances_Tenant_Role_User] ON [dbo].[Tour_TaskInstances] ([TenantId], [AssignedRoleKey], [AssignedUserId], [Status]);
    CREATE UNIQUE INDEX [UX_Tour_TaskInstances_Idempotency] ON [dbo].[Tour_TaskInstances] ([TenantId], [TourId], [TemplateId], [TourStatusCode]) WHERE [TemplateId] IS NOT NULL AND [Status] <> 'Skipped';
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_TenantSubscriptions' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_TenantSubscriptions] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [PlanKey] nvarchar(40) NOT NULL DEFAULT 'Growth',
        [BillingProvider] nvarchar(30) NOT NULL DEFAULT 'B2BInvoice',
        [Status] nvarchar(30) NOT NULL DEFAULT 'Active',
        [MonthlyPriceEur] decimal(18,2) NOT NULL DEFAULT 399,
        [ExternalCustomerId] nvarchar(120) NULL,
        [ExternalSubscriptionId] nvarchar(120) NULL,
        [CurrentPeriodStartUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [CurrentPeriodEndUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_TenantSubscriptions] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_TenantSubscriptions_TenantId] ON [dbo].[Platform_TenantSubscriptions] ([TenantId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_BillingWebhookEvents' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_BillingWebhookEvents] (
        [Id] bigint IDENTITY(1,1) NOT NULL,
        [WebhookEventId] nvarchar(120) NOT NULL,
        [EventType] nvarchar(80) NOT NULL DEFAULT '',
        [TargetTenantId] int NULL,
        [Status] nvarchar(40) NOT NULL DEFAULT 'Processed',
        [PayloadJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [ReceivedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_BillingWebhookEvents] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Platform_BillingWebhookEvents_WebhookEventId] ON [dbo].[Platform_BillingWebhookEvents] ([WebhookEventId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Platform_BillingInvoices' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Platform_BillingInvoices] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [InvoiceNumber] nvarchar(60) NOT NULL,
        [PlanKey] nvarchar(40) NOT NULL DEFAULT 'Growth',
        [AmountEur] decimal(18,2) NOT NULL DEFAULT 0,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [Status] nvarchar(24) NOT NULL DEFAULT 'Paid',
        [IssuedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Platform_BillingInvoices] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Platform_BillingInvoices_Tenant_Issued] ON [dbo].[Platform_BillingInvoices] ([TenantId], [IssuedAtUtc]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AiBridgeApiKeys' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[AiBridgeApiKeys] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [Name] nvarchar(120) NOT NULL,
        [KeyPrefix] nvarchar(32) NOT NULL,
        [KeyHashSha256] nvarchar(128) NOT NULL,
        [ScopesJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [RateLimitPerMinute] int NOT NULL DEFAULT 60,
        [ExpiresAtUtc] datetime2 NULL,
        [IsRevoked] bit NOT NULL DEFAULT 0,
        [RevokedAtUtc] datetime2 NULL,
        [LastUsedAtUtc] datetime2 NULL,
        [CreatedByEmail] nvarchar(200) NOT NULL DEFAULT 'system@mydmc.ai',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_AiBridgeApiKeys] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_AiBridgeApiKeys_KeyHashSha256] ON [dbo].[AiBridgeApiKeys] ([KeyHashSha256]);
    CREATE INDEX [IX_AiBridgeApiKeys_TenantId_IsRevoked] ON [dbo].[AiBridgeApiKeys] ([TenantId], [IsRevoked]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AiBridgeProposals' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[AiBridgeProposals] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [ProposalType] nvarchar(60) NOT NULL DEFAULT 'KB_UPDATE_SOP',
        [Classification] nvarchar(40) NOT NULL DEFAULT 'MISSING_IN_ERP',
        [TargetEntityKey] nvarchar(160) NOT NULL DEFAULT '',
        [TargetKnowledgeItemId] int NULL,
        [Title] nvarchar(240) NOT NULL,
        [CurrentErpSnapshotJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [ProposedContentJson] nvarchar(max) NOT NULL DEFAULT '{{}}',
        [ExternalRationale] nvarchar(max) NOT NULL DEFAULT '',
        [Status] nvarchar(24) NOT NULL DEFAULT 'Pending',
        [SubmittedByKeyPrefix] nvarchar(40) NOT NULL DEFAULT '',
        [ReviewedByEmail] nvarchar(200) NULL,
        [ReviewNote] nvarchar(max) NULL,
        [ResultingVersionNumber] int NULL,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [ReviewedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_AiBridgeProposals] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_AiBridgeProposals_TenantId_Status_Created] ON [dbo].[AiBridgeProposals] ([TenantId], [Status], [CreatedAtUtc]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AiKnowledgeItemVersions' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[AiKnowledgeItemVersions] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [KnowledgeItemId] int NOT NULL,
        [VersionNumber] int NOT NULL DEFAULT 1,
        [QuestionPattern] nvarchar(500) NOT NULL DEFAULT '',
        [Keywords] nvarchar(max) NOT NULL DEFAULT '',
        [AnswerMarkdown] nvarchar(max) NOT NULL DEFAULT '',
        [Category] nvarchar(100) NOT NULL DEFAULT 'General',
        [SubTopic] nvarchar(100) NULL,
        [ChangeSource] nvarchar(40) NOT NULL DEFAULT 'ChatGPTBridge',
        [ChangeSummary] nvarchar(500) NOT NULL DEFAULT '',
        [CreatedByEmail] nvarchar(200) NOT NULL DEFAULT 'system@mydmc.ai',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_AiKnowledgeItemVersions] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_AiKnowledgeItemVersions_Tenant_Item_Version] ON [dbo].[AiKnowledgeItemVersions] ([TenantId], [KnowledgeItemId], [VersionNumber]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AiBridgeEvaluationRuns' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[AiBridgeEvaluationRuns] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [Domain] nvarchar(40) NOT NULL DEFAULT 'General',
        [Prompt] nvarchar(max) NOT NULL DEFAULT '',
        [AnswerSummary] nvarchar(max) NOT NULL DEFAULT '',
        [InvokedToolName] nvarchar(100) NOT NULL DEFAULT '',
        [AlignmentScorePct] decimal(5,2) NOT NULL DEFAULT 100,
        [ConflictsDetected] int NOT NULL DEFAULT 0,
        [ConfidenceScore] decimal(4,2) NOT NULL DEFAULT 1,
        [LatencyMs] int NOT NULL DEFAULT 0,
        [AppliedRulesJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [DatapointsJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [DryRun] bit NOT NULL DEFAULT 1,
        [CreatedBy] nvarchar(200) NOT NULL DEFAULT 'bridge',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_AiBridgeEvaluationRuns] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_AiBridgeEvaluationRuns_Tenant_Domain_Created] ON [dbo].[AiBridgeEvaluationRuns] ([TenantId], [Domain], [CreatedAtUtc]);
END;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Hotels' AND schema_id = SCHEMA_ID('dbo'))
AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Hotels') AND name = 'TenantId')
AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Hotels') AND name = 'RateHawkHid')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Hotels') AND name = 'IX_Hotels_TenantId_RateHawkHid')
        CREATE INDEX [IX_Hotels_TenantId_RateHawkHid] ON [dbo].[Hotels] ([TenantId], [RateHawkHid]) WHERE [RateHawkHid] IS NOT NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Hotels') AND name = 'IX_Hotels_TenantId_DataForSeoHotelId')
        CREATE INDEX [IX_Hotels_TenantId_DataForSeoHotelId] ON [dbo].[Hotels] ([TenantId], [DataForSeoHotelId]) WHERE [DataForSeoHotelId] IS NOT NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Hotels') AND name = 'IX_Hotels_TenantId_CityNorm_Stars')
        CREATE INDEX [IX_Hotels_TenantId_CityNorm_Stars] ON [dbo].[Hotels] ([TenantId], [CityNormalized], [StarRating]);
END;

-- Sprint M12 (#80, #81, #85, #88): Financial Closure Gate, Self-Learning Invoice Matcher & Excursion Day-Slot Sync
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourServices' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    IF COL_LENGTH('dbo.TourServices', 'FinancialCloseStatus') IS NULL ALTER TABLE [dbo].[TourServices] ADD [FinancialCloseStatus] nvarchar(20) NOT NULL DEFAULT 'Open';
    IF COL_LENGTH('dbo.TourServices', 'DoneMethod') IS NULL ALTER TABLE [dbo].[TourServices] ADD [DoneMethod] nvarchar(30) NULL;
    IF COL_LENGTH('dbo.TourServices', 'MarkedDoneByUserId') IS NULL ALTER TABLE [dbo].[TourServices] ADD [MarkedDoneByUserId] int NULL;
    IF COL_LENGTH('dbo.TourServices', 'MarkedDoneByName') IS NULL ALTER TABLE [dbo].[TourServices] ADD [MarkedDoneByName] nvarchar(150) NULL;
    IF COL_LENGTH('dbo.TourServices', 'MarkedDoneByRole') IS NULL ALTER TABLE [dbo].[TourServices] ADD [MarkedDoneByRole] nvarchar(80) NULL;
    IF COL_LENGTH('dbo.TourServices', 'MarkedDoneAtUtc') IS NULL ALTER TABLE [dbo].[TourServices] ADD [MarkedDoneAtUtc] datetime2 NULL;
    IF COL_LENGTH('dbo.TourServices', 'DoneNotes') IS NULL ALTER TABLE [dbo].[TourServices] ADD [DoneNotes] nvarchar(500) NULL;
    IF COL_LENGTH('dbo.TourServices', 'LinkedInvoiceId') IS NULL ALTER TABLE [dbo].[TourServices] ADD [LinkedInvoiceId] int NULL;
    IF COL_LENGTH('dbo.TourServices', 'IsPaid') IS NULL ALTER TABLE [dbo].[TourServices] ADD [IsPaid] bit NOT NULL DEFAULT 0;
    IF COL_LENGTH('dbo.TourServices', 'TimeOfDay') IS NULL ALTER TABLE [dbo].[TourServices] ADD [TimeOfDay] nvarchar(16) NULL;
END;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Invoices' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    IF COL_LENGTH('dbo.Invoices', 'IsFinanciallyDone') IS NULL ALTER TABLE [dbo].[Invoices] ADD [IsFinanciallyDone] bit NOT NULL DEFAULT 1;
    IF COL_LENGTH('dbo.Invoices', 'UploadedByUserId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UploadedByUserId] int NULL;
    IF COL_LENGTH('dbo.Invoices', 'UploadedByName') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UploadedByName] nvarchar(150) NULL;
    IF COL_LENGTH('dbo.Invoices', 'UploadedByRole') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UploadedByRole] nvarchar(80) NULL;
    IF COL_LENGTH('dbo.Invoices', 'UploadedAtUtc') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UploadedAtUtc] datetime2 NULL;
    IF COL_LENGTH('dbo.Invoices', 'SourceAttachmentId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [SourceAttachmentId] int NULL;
END;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Excursions' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    IF COL_LENGTH('dbo.Excursions', 'TimeSlotType') IS NULL ALTER TABLE [dbo].[Excursions] ADD [TimeSlotType] nvarchar(24) NOT NULL DEFAULT 'DayTrip';
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourServiceInvoiceLinks' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[TourServiceInvoiceLinks] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [TourId] int NOT NULL,
        [TourServiceId] int NOT NULL,
        [InvoiceId] int NOT NULL,
        [AllocatedAmount] decimal(18,2) NOT NULL DEFAULT 0,
        [MatchMethod] nvarchar(30) NOT NULL DEFAULT 'Manual',
        [ConfidenceScore] decimal(5,4) NOT NULL DEFAULT 1.0000,
        [LinkedByUserId] int NULL,
        [LinkedByName] nvarchar(150) NULL,
        [LinkedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_TourServiceInvoiceLinks] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_TourServiceInvoiceLinks_Tenant_Tour] ON [dbo].[TourServiceInvoiceLinks] ([TenantId], [TourId]);
    CREATE INDEX [IX_TourServiceInvoiceLinks_Tenant_Service] ON [dbo].[TourServiceInvoiceLinks] ([TenantId], [TourServiceId]);
    CREATE INDEX [IX_TourServiceInvoiceLinks_Tenant_Invoice] ON [dbo].[TourServiceInvoiceLinks] ([TenantId], [InvoiceId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Finance_InvoiceServiceAliases' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Finance_InvoiceServiceAliases] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [NormalizedSupplierName] nvarchar(200) NOT NULL,
        [SupplierVatId] nvarchar(60) NULL,
        [NormalizedInvoiceKeyword] nvarchar(200) NULL,
        [TargetServiceKeyword] nvarchar(200) NOT NULL,
        [TargetServiceCategoryId] int NULL,
        [DefaultVendorId] int NULL,
        [HitCount] int NOT NULL DEFAULT 1,
        [ConfidenceWeight] decimal(5,4) NOT NULL DEFAULT 0.9000,
        [LearnedFromUserId] int NULL,
        [LastUsedUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_Finance_InvoiceServiceAliases] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_Finance_InvoiceServiceAliases_Tenant_Supplier] ON [dbo].[Finance_InvoiceServiceAliases] ([TenantId], [NormalizedSupplierName]);
    CREATE INDEX [IX_Finance_InvoiceServiceAliases_Tenant_Vat] ON [dbo].[Finance_InvoiceServiceAliases] ([TenantId], [SupplierVatId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourExcursionSchedules' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[TourExcursionSchedules] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TenantId] int NOT NULL DEFAULT 1,
        [TourId] int NOT NULL,
        [DayNumber] int NOT NULL,
        [ScheduledDate] datetime2 NOT NULL,
        [TimeSlotType] nvarchar(24) NOT NULL DEFAULT 'DayTrip',
        [ExcursionId] int NULL,
        [ExcursionPackageId] int NULL,
        [ExcursionName] nvarchar(200) NOT NULL DEFAULT '',
        [Source] nvarchar(32) NOT NULL DEFAULT 'SalesPortal',
        [UpdatedBy] nvarchar(200) NOT NULL DEFAULT 'System',
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_TourExcursionSchedules] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [UX_TourExcursionSchedules_Tenant_Tour_Day_Slot] ON [dbo].[TourExcursionSchedules] ([TenantId], [TourId], [DayNumber], [TimeSlotType]);
    CREATE INDEX [IX_TourExcursionSchedules_Tenant_Tour] ON [dbo].[TourExcursionSchedules] ([TenantId], [TourId]);
END;";
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        private static async Task EnsureTenantIdColumnsAndIndexesAsync(MyDmcDbContext db, ILogger logger, CancellationToken ct)
        {
            var tenantScopedTables = db.Model.GetEntityTypes()
                .Where(et => typeof(ITenantScopedEntity).IsAssignableFrom(et.ClrType))
                .Select(et => et.GetTableName())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList();

            var conn = db.Database.GetDbConnection();
            var openedHere = false;
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(ct);
                openedHere = true;
            }

            try
            {
                int addedColumns = 0;
                foreach (var table in tenantScopedTables)
                {
                    var sql = $@"
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = N'{table}' AND schema_id = SCHEMA_ID('dbo'))
AND NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[{table}]') AND name = N'TenantId')
BEGIN
    ALTER TABLE [dbo].[{table}] ADD [TenantId] int NOT NULL CONSTRAINT [DF_{table}_TenantId] DEFAULT (1);
    SELECT 1;
END
ELSE SELECT 0;";
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = sql;
                    var res = await cmd.ExecuteScalarAsync(ct);
                    if (res != null && Convert.ToInt32(res) == 1) addedColumns++;
                }

                // Backfill any NULLs if a table somehow had nullable TenantId (defensive)
                foreach (var table in tenantScopedTables)
                {
                    var sql = $@"
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[{table}]') AND name = N'TenantId' AND is_nullable = 1)
BEGIN
    UPDATE [dbo].[{table}] SET [TenantId] = 1 WHERE [TenantId] IS NULL;
END;";
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = sql;
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                // Ensure composite tenant-scoped unique indexes replace legacy single-tenant unique indexes
                var indexPatches = new[]
                {
                    ("FeatureFlags", "IX_FeatureFlags_Key", "IX_FeatureFlags_TenantId_Key", "CREATE UNIQUE INDEX [IX_FeatureFlags_TenantId_Key] ON [dbo].[FeatureFlags] ([TenantId], [Key]);"),
                    ("TreasuryAccounts", "IX_TreasuryAccounts_Code", "IX_TreasuryAccounts_TenantId_Code", "CREATE UNIQUE INDEX [IX_TreasuryAccounts_TenantId_Code] ON [dbo].[TreasuryAccounts] ([TenantId], [Code]);"),
                    ("OpexCategories", "IX_OpexCategories_Code", "IX_OpexCategories_TenantId_Code", "CREATE UNIQUE INDEX [IX_OpexCategories_TenantId_Code] ON [dbo].[OpexCategories] ([TenantId], [Code]);"),
                    ("IntegrationProviderSettings", "IX_IntegrationProviderSettings_ProviderKey", "IX_IntegrationProviderSettings_TenantId_ProviderKey", "CREATE UNIQUE INDEX [IX_IntegrationProviderSettings_TenantId_ProviderKey] ON [dbo].[IntegrationProviderSettings] ([TenantId], [ProviderKey]);"),
                    ("TourFinancialLedgers", "IX_TourFinancialLedgers_TourId", "IX_TourFinancialLedgers_TenantId_TourId", "CREATE UNIQUE INDEX [IX_TourFinancialLedgers_TenantId_TourId] ON [dbo].[TourFinancialLedgers] ([TenantId], [TourId]);"),
                    ("TourDailyPlans", "IX_TourDailyPlans_TourId_DayNumber", "IX_TourDailyPlans_TenantId_TourId_DayNumber", "CREATE UNIQUE INDEX [IX_TourDailyPlans_TenantId_TourId_DayNumber] ON [dbo].[TourDailyPlans] ([TenantId], [TourId], [DayNumber]);"),
                    ("ExcelFieldDefinitions", "IX_ExcelFieldDefinitions_EntityScope_FieldKey", "IX_ExcelFieldDefinitions_TenantId_EntityScope_FieldKey", "CREATE UNIQUE INDEX [IX_ExcelFieldDefinitions_TenantId_EntityScope_FieldKey] ON [dbo].[ExcelFieldDefinitions] ([TenantId], [EntityScope], [FieldKey]);"),
                    ("FxRateSnapshots", "IX_FxRateSnapshots_BaseCurrency_QuoteCurrency_RateDate", "IX_FxRateSnapshots_TenantId_BaseCurrency_QuoteCurrency_RateDate", "CREATE UNIQUE INDEX [IX_FxRateSnapshots_TenantId_BaseCurrency_QuoteCurrency_RateDate] ON [dbo].[FxRateSnapshots] ([TenantId], [BaseCurrency], [QuoteCurrency], [RateDate]);"),
                    ("UserActivityMinuteBuckets", "IX_UserActivityMinuteBuckets_UserEmail_MinuteBucketUtc", "IX_UserActivityMinuteBuckets_TenantId_UserEmail_MinuteBucketUtc", "CREATE UNIQUE INDEX [IX_UserActivityMinuteBuckets_TenantId_UserEmail_MinuteBucketUtc] ON [dbo].[UserActivityMinuteBuckets] ([TenantId], [UserEmail], [MinuteBucketUtc]);")
                };

                foreach (var (tbl, oldIdx, newIdx, createSql) in indexPatches)
                {
                    var idxSql = $@"
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = N'{tbl}')
AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[{tbl}]') AND name = N'TenantId')
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[{tbl}]') AND name = N'{oldIdx}')
        DROP INDEX [{oldIdx}] ON [dbo].[{tbl}];
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[{tbl}]') AND name = N'{newIdx}')
        {createSql}
END;";
                    try
                    {
                        await using var cmd = conn.CreateCommand();
                        cmd.CommandText = idxSql;
                        await cmd.ExecuteNonQueryAsync(ct);
                    }
                    catch (Exception ex)
                    {
                        logger.LogDebug(ex, "Skipping index patch {NewIdx} on {Table}", newIdx, tbl);
                    }
                }

                // Add TenantId lookup indexes on core high-volume tables
                foreach (var coreTable in OpportunisticRlsBootstrapper.CoreProtectedTables)
                {
                    var coreIdxSql = $@"
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[{coreTable}]') AND name = N'TenantId')
AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[{coreTable}]') AND name = N'IX_{coreTable}_TenantId')
    CREATE INDEX [IX_{coreTable}_TenantId] ON [dbo].[{coreTable}] ([TenantId]);";
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = coreIdxSql;
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                logger.LogInformation("TenantId backfill check complete across {Total} entity tables ({Added} new columns added, all defaulted to Tenant #001).",
                    tenantScopedTables.Count, addedColumns);
            }
            finally
            {
                if (openedHere) await conn.CloseAsync();
            }
        }

        private static string LoadPresetJson(string contentRootPath)
        {
            var candidates = new[]
            {
                Path.Combine(contentRootPath, "Presets", "UnoClassicCompatibilityPreset.json"),
                Path.Combine(AppContext.BaseDirectory, "Presets", "UnoClassicCompatibilityPreset.json")
            };

            foreach (var path in candidates)
            {
                if (File.Exists(path))
                {
                    return File.ReadAllText(path, Encoding.UTF8);
                }
            }

            return JsonSerializer.Serialize(new
            {
                presetKey = "UnoClassicCompatibilityPreset",
                version = 1,
                tenantSlug = "uno-dmc",
                tenantDisplayName = "Uno DMC Czechia",
                isUnoClassic = true,
                branding = new
                {
                    appTitle = "Uno DMC — MyDMC.ai",
                    brandName = "Uno DMC",
                    subtitle = "Travel Operations & DMC Management",
                    logoUrl = "/logo.png",
                    primaryColor = "#2563eb",
                    accentColor = "#0ea5e9",
                    sidebarBg = "#0f172a",
                    isUnoClassic = true
                }
            });
        }

        private static string ExtractBrandingJson(string presetJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(presetJson);
                if (doc.RootElement.TryGetProperty("branding", out var b))
                {
                    return b.GetRawText();
                }
            }
            catch { }

            return "{\"appTitle\":\"Uno DMC — MyDMC.ai\",\"brandName\":\"Uno DMC\",\"subtitle\":\"Travel Operations & DMC Management\",\"logoUrl\":\"/logo.png\",\"primaryColor\":\"#2563eb\",\"accentColor\":\"#0ea5e9\",\"sidebarBg\":\"#0f172a\",\"isUnoClassic\":true}";
        }

        private static async Task SeedPlatformControlPlaneAndCapabilitiesAsync(MyDmcDbContext db, int primaryTenantId, IConfiguration? configuration, CancellationToken ct)
        {
            // Seed SuperAdmin user idempotently
            if (!await db.Users.AnyAsync(u => u.TenantId == primaryTenantId && u.Email.ToLower() == "superadmin@mydmc.ai", ct))
            {
                db.Users.Add(new User
                {
                    TenantId = primaryTenantId,
                    Email = "superadmin@mydmc.ai",
                    Name = "Platform SuperAdmin",
                    Password = "SuperAdmin@MyDmc2027!",
                    Role = "SuperAdmin",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
            }

            // Sprint M10: Promote operator account gersencelebi@gmail.com to SuperAdmin (password only updated from secret config if supplied)
            var operatorUser = await db.Users.FirstOrDefaultAsync(
                u => u.TenantId == primaryTenantId && u.Email.ToLower() == "gersencelebi@gmail.com", ct);
            if (operatorUser != null)
            {
                operatorUser.Role = "SuperAdmin";
                var configuredPass = configuration?["Platform:SuperAdminPassword"];
                if (!string.IsNullOrWhiteSpace(configuredPass))
                {
                    operatorUser.Password = configuredPass.Trim();
                }
            }

            // Seed Layer-3 Strategy Binding for Tenant #001
            if (!await db.PlatformTenantStrategyBindings.AnyAsync(b => b.TenantId == primaryTenantId && b.ContractName == "IAccountingExportAdapter", ct))
            {
                db.PlatformTenantStrategyBindings.Add(new PlatformTenantStrategyBinding
                {
                    TenantId = primaryTenantId,
                    ContractName = "IAccountingExportAdapter",
                    StrategyKey = "PohodaCz",
                    IsActive = true,
                    UpdatedBy = "system-cutover-seeder",
                    UpdatedAtUtc = DateTime.UtcNow
                });
            }

            // Seed 3 Canonical Subscription Plans
            var plans = new[]
            {
                new PlatformSubscriptionPlan
                {
                    PlanKey = "Starter", DisplayName = "Starter DMC", MonthlyPriceEur = 149m,
                    MaxUsers = 5, MaxActiveToursPerYear = 50, MaxStorageGb = 5, MonthlyAiTokens = 300_000, SortOrder = 1,
                    IncludedCapabilitiesJson = "[\"Core.JsonWorkflowStateMachine\",\"Core.JsonServiceMapsAndMetadata\",\"Core.DynamicStatusDashboards\",\"Sourcing.MetadataHotelsOnly\",\"AI.ItineraryCopilot\",\"AI.WorkflowStatusAdvisor\"]"
                },
                new PlatformSubscriptionPlan
                {
                    PlanKey = "Growth", DisplayName = "Growth DMC", MonthlyPriceEur = 399m,
                    MaxUsers = 25, MaxActiveToursPerYear = 300, MaxStorageGb = 50, MonthlyAiTokens = 3_000_000, SortOrder = 2,
                    IncludedCapabilitiesJson = "[\"Core.JsonWorkflowStateMachine\",\"Core.JsonServiceMapsAndMetadata\",\"Core.DynamicStatusDashboards\",\"Sourcing.MetadataHotelsOnly\",\"Sourcing.MetadataHotelCatalogSync\",\"Sourcing.DataForSeoSoftBooking\",\"Finance.CashFlowAndTreasury30_60_90\",\"AI.ItineraryCopilot\",\"AI.RouteGuideVisionDailyPlans\",\"AI.CashFlowFinOpsCopilot\",\"AI.DynamicExcelSchemaMapper\",\"AI.WorkflowStatusAdvisor\"]"
                },
                new PlatformSubscriptionPlan
                {
                    PlanKey = "Enterprise", DisplayName = "Enterprise AI DMC", MonthlyPriceEur = 899m,
                    MaxUsers = 250, MaxActiveToursPerYear = 5000, MaxStorageGb = 500, MonthlyAiTokens = 15_000_000, SortOrder = 3,
                    IncludedCapabilitiesJson = "[\"Core.JsonWorkflowStateMachine\",\"Core.JsonServiceMapsAndMetadata\",\"Core.DynamicStatusDashboards\",\"Sourcing.MetadataHotelsOnly\",\"Sourcing.MetadataHotelCatalogSync\",\"Sourcing.DataForSeoSoftBooking\",\"Sourcing.RateHawkLiveHardBooking\",\"Finance.CashFlowAndTreasury30_60_90\",\"Finance.WhatIfScenarioSimulator\",\"AI.ItineraryCopilot\",\"AI.RouteGuideVisionDailyPlans\",\"AI.CashFlowFinOpsCopilot\",\"AI.DynamicExcelSchemaMapper\",\"AI.WorkflowStatusAdvisor\",\"AI.ChatGptBiDirectionalBridge\"]"
                }
            };
            foreach (var p in plans)
            {
                var existingPlan = await db.PlatformSubscriptionPlans.FirstOrDefaultAsync(x => x.PlanKey == p.PlanKey, ct);
                if (existingPlan == null)
                {
                    db.PlatformSubscriptionPlans.Add(p);
                }
                else if (p.PlanKey is "Growth" or "Enterprise")
                {
                    // Idempotently add new Sprint M11 plan capabilities (NEVER add Website.PublicLandingLive!)
                    var curList = JsonSerializer.Deserialize<List<string>>(existingPlan.IncludedCapabilitiesJson ?? "[]") ?? new List<string>();
                    var targetList = JsonSerializer.Deserialize<List<string>>(p.IncludedCapabilitiesJson) ?? new List<string>();
                    bool changed = false;
                    foreach (var capKey in targetList)
                    {
                        if (!curList.Contains(capKey, StringComparer.OrdinalIgnoreCase))
                        {
                            curList.Add(capKey);
                            changed = true;
                        }
                    }
                    if (changed) existingPlan.IncludedCapabilitiesJson = JsonSerializer.Serialize(curList);
                }
            }

            // Seed Global Capability Flags
            var caps = new (string Key, string Name, string Cat, string Desc)[]
            {
                ("Core.JsonWorkflowStateMachine", "JSON Workflow State Machine", "Core", "Tenant-editable Project/Tour statuses, transition guards & SLA rules."),
                ("Core.JsonServiceMapsAndMetadata", "JSON Service Maps & Dynamic Metadata", "Core", "Custom service categories, formulas, VAT/GL mappings & custom fields."),
                ("Core.DynamicStatusDashboards", "Dynamic Status Dashboards", "Core", "Role-scoped dashboards driven by workflow semanticStage."),
                ("Sourcing.MetadataHotelsOnly", "Contracted Metadata Hotels", "Sourcing", "Direct contracted [dbo].[Hotels] sourcing."),
                ("Sourcing.DataForSeoSoftBooking", "DataForSEO Soft-Booking", "Sourcing", "Live hotel market rate projection for soft-booked itineraries."),
                ("Sourcing.RateHawkLiveHardBooking", "RateHawk Live Hard-Booking", "Sourcing", "Live ETG v3 hotel reservations using tenant credentials."),
                ("Finance.CashFlowAndTreasury30_60_90", "Cash Flow & Treasury 30/60/90", "Finance", "AR/AP plans, bank/safe treasury, FX snapshots & deficit radar."),
                ("Finance.WhatIfScenarioSimulator", "What-If Scenario Simulator (R8)", "Finance", "Non-destructive liquidity simulation studio."),
                ("Accounting.PohodaXmlAdapter", "POHODA XML Accounting Adapter", "Accounting", "Opt-in Czechia Stormware POHODA XML statutory export plugin."),
                ("AI.ItineraryCopilot", "AI Itinerary Copilot", "AI", "Multi-tier package costing & margin synthesis."),
                ("AI.RouteGuideVisionDailyPlans", "AI Route-Guide & Daily Plans", "AI", "PDF/DOCX extraction and automated daily sightseeing plans."),
                ("AI.CashFlowFinOpsCopilot", "AI Cash-Flow & Treasury Copilot", "AI", "Multilingual 10-domain AR/AP/Forecast assistant."),
                ("AI.DynamicExcelSchemaMapper", "AI Dynamic Excel Schema Mapper", "AI", "Self-learning multi-language Excel column resolver."),
                ("AI.WorkflowStatusAdvisor", "AI Workflow Status Advisor", "AI", "Evaluates live JSON workflow guards to explain blocked transitions."),
                ("Core.TourRoleTaskManagement", "Role-Based Tour Phase Tasks", "Core", "Status-triggered task templates, auto-assignment & personal role dashboards."),
                ("Sourcing.MetadataHotelCatalogSync", "Unified Hotel Catalog Sync (RH/DFS)", "Sourcing", "Upserts RateHawk and DataForSEO regional hotels into tenant [dbo].[Hotels] with Contract-Rate Shield."),
                ("AI.ChatGptBiDirectionalBridge", "Bi-Directional ChatGPT AI Bridge", "AI", "Tenant-bound OpenAPI 3.1 REST bridge with dry-run eval, approval queue & KB v1..vN rollback."),
                ("Website.PublicLandingLive", "Public Website Landing Gate (WebsiteLive)", "Website", "Per-tenant public homepage switch at root '/'. Strictly OFF by default across all plans."),
                ("Finance.StrictFinancialCloseGate", "Strict Financial Close Gate", "Finance", "Requires all Expense/Revenue lines Done/Waived before moving a Tour to Completed. Strictly OFF by default across all plans.")
            };
            foreach (var (key, name, cat, desc) in caps)
            {
                if (!await db.PlatformGlobalCapabilityFlags.AnyAsync(x => x.CapabilityKey == key, ct))
                {
                    db.PlatformGlobalCapabilityFlags.Add(new PlatformGlobalCapabilityFlag
                    {
                        CapabilityKey = key,
                        DisplayName = name,
                        Category = cat,
                        Description = desc,
                        GlobalKillSwitchEnabled = true,
                        UpdatedBy = "system-cutover-seeder",
                        UpdatedAtUtc = DateTime.UtcNow
                    });
                }
            }

            // Enable POHODA explicitly for Tenant #001 (Opt-In override)
            if (!await db.PlatformTenantFeatureOverrides.AnyAsync(o => o.TenantId == primaryTenantId && o.CapabilityKey == "Accounting.PohodaXmlAdapter", ct))
            {
                db.PlatformTenantFeatureOverrides.Add(new PlatformTenantFeatureOverride
                {
                    TenantId = primaryTenantId,
                    CapabilityKey = "Accounting.PohodaXmlAdapter",
                    OverrideState = "ForceOn",
                    UpdatedBy = "system-cutover-seeder",
                    UpdatedAtUtc = DateTime.UtcNow
                });
            }

            // Seed default 5-role permissions for Tenant #001 if missing
            if (!await db.PlatformTenantRolePermissions.AnyAsync(r => r.TenantId == primaryTenantId, ct))
            {
                var roles = new (string Role, string Screen, bool V, bool E, bool U, bool D, bool Mask)[]
                {
                    ("Administrator", "Dashboard", true, true, true, true, false),
                    ("Administrator", "Projects", true, true, true, true, false),
                    ("Administrator", "Tours", true, true, true, true, false),
                    ("Administrator", "Finance & Treasury", true, true, true, true, false),
                    ("Administrator", "Payroll Detail", true, true, true, true, false),
                    ("Administrator", "Master Data", true, true, true, true, false),
                    ("Manager", "Dashboard", true, false, false, false, true),
                    ("Manager", "Projects", true, true, true, false, true),
                    ("Manager", "Tours", true, true, true, false, true),
                    ("Manager", "Finance & Treasury", true, false, false, false, true),
                    ("Manager", "Payroll Detail", false, false, false, false, true),
                    ("Accountant", "Dashboard", true, false, false, false, false),
                    ("Accountant", "Finance & Treasury", true, true, true, false, false),
                    ("Accountant", "Payroll Detail", true, true, true, false, false),
                    ("TourAdmin", "Projects", true, true, true, false, true),
                    ("TourAdmin", "Tours", true, true, true, false, true),
                    ("Guide", "Tours", true, true, true, false, true)
                };
                foreach (var (r, s, v, e, u, d, mask) in roles)
                {
                    db.PlatformTenantRolePermissions.Add(new PlatformTenantRolePermission
                    {
                        TenantId = primaryTenantId, RoleName = r, ScreenKey = s,
                        CanView = v, CanEntry = e, CanUpdate = u, CanDelete = d, MaskPayrollDetail = mask
                    });
                }
            }

            // Seed 7 Stateless Platform AI Skills (#46)
            var aiSkills = new (string Key, string Name, string Cap, string Cat, string Desc, int Order)[]
            {
                ("ItineraryCopilot", "Itinerary Copilot", "AI.ItineraryCopilot", "Planning", "Multi-tier package costing & margin synthesis.", 1),
                ("DynamicCorridorSolver", "Dynamic Corridor Solver", "AI.ItineraryCopilot", "Planning", "Solves regional European route corridors from shared & private KB.", 2),
                ("SoftBookingProjector", "Soft-Booking Projector", "Sourcing.DataForSeoSoftBooking", "Sourcing", "Projects hotel market rates over tenant-isolated hotel catalogs.", 3),
                ("AiDailyPlanManager", "AI Daily Plan Manager", "AI.RouteGuideVisionDailyPlans", "Operations", "Generates structured day-by-day sightseeing sequences.", 4),
                ("CashFlowTreasuryCopilot", "Cash-Flow & Treasury Copilot", "AI.CashFlowFinOpsCopilot", "Finance", "Role-safe AR/AP, liquidity & FX guidance.", 5),
                ("RouteGuideDocExtractor", "Route-Guide Doc Extractor", "AI.RouteGuideVisionDailyPlans", "Ingestion", "Extracts structured route blocks from uploaded guides.", 6),
                ("WorkflowStatusAdvisor", "Workflow Status Advisor", "AI.WorkflowStatusAdvisor", "Governance", "Evaluates live JSON workflow transition guards and explains blockers.", 7)
            };
            foreach (var (k, nm, cap, cat, desc, ord) in aiSkills)
            {
                if (!await db.AiPlatformSkillRegistries.AnyAsync(s => s.SkillKey == k, ct))
                {
                    db.AiPlatformSkillRegistries.Add(new AiPlatformSkillRegistry
                    {
                        SkillKey = k, DisplayName = nm, CapabilityFlagKey = cap, Category = cat,
                        Description = desc, BaseSystemPrompt = $"You are MyDMC.ai {nm}. Stay strictly inside caller tenant boundaries.",
                        SupportsDryRun = true, IsActive = true, SortOrder = ord
                    });
                }
            }

            // Seed PlatformShared EU Corridor Knowledge into Ai_VectorIndex
            if (!await db.AiVectorIndex.AnyAsync(v => v.VisibilityScope == "PlatformShared" && v.SourceKey == "eu-corridor-cz-at-hu", ct))
            {
                var vecSvc = new MyDmc.Api.Services.Ai.TenantVectorIndexService(db, new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()));
                var sharedDocs = new (string Key, string Title, string Snippet)[]
                {
                    ("eu-corridor-cz-at-hu", "EU Central Corridor: Prague - Vienna - Budapest", "Classic 7-day Central Europe corridor: Prague (2N), Vienna (2N), Budapest (2N), ideal for 4-star coach groups with 25:1 tour leader ratio."),
                    ("eu-corridor-nordic-capitals", "Nordic Corridor: Copenhagen - Oslo - Stockholm", "Scandinavian capital triangle with ferry crossing, coach transfers, and high-season hotel booking cutoff 45 days prior."),
                    ("eu-corridor-iberia-classic", "Iberia Corridor: Madrid - Seville - Lisbon", "Iberian Peninsula 8-day cultural loop covering Spain and Portugal with regional guides and direct contracted hotels.")
                };
                foreach (var (sk, title, snip) in sharedDocs)
                {
                    db.AiVectorIndex.Add(new AiVectorIndexEntry
                    {
                        TenantId = primaryTenantId,
                        VisibilityScope = "PlatformShared",
                        Namespace = "EU_Corridors",
                        SourceKey = sk,
                        Title = title,
                        ContentSnippet = snip,
                        VectorFp16 = vecSvc.EmbedFp16($"{title}\n{snip}"),
                        MetadataJson = "{\"shared\":true}"
                    });
                }
            }

            await db.SaveChangesAsync(ct);
        }
    }
}
