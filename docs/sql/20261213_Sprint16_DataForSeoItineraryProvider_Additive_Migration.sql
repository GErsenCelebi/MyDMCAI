-- Sprint 16 (#161, #162, #165): Additive Non-Destructive Schema Migration
-- 1. Encrypted DataForSEO / Hotel Provider Vault
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'IntegrationProviderSettings')
BEGIN
    CREATE TABLE [IntegrationProviderSettings] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_IntegrationProviderSettings] PRIMARY KEY,
        [ProviderKey] nvarchar(80) NOT NULL DEFAULT 'ITINERARY_SOFT_BOOKING',
        [ActiveProvider] nvarchar(60) NOT NULL DEFAULT 'DATAFORSEO_GOOGLE_HOTELS',
        [BaseUrl] nvarchar(250) NOT NULL DEFAULT 'https://api.dataforseo.com',
        [ApiLogin] nvarchar(200) NULL,
        [EncryptedApiSecret] nvarchar(max) NULL,
        [SecretMask] nvarchar(40) NULL,
        [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [DefaultLanguage] nvarchar(10) NOT NULL DEFAULT 'en',
        [CacheTtlHours] int NOT NULL DEFAULT 24,
        [LastAccountBalanceUsd] decimal(18,4) NULL,
        [LastTestedAtUtc] datetime2 NULL,
        [LastTestStatus] nvarchar(250) NULL,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedBy] nvarchar(200) NOT NULL DEFAULT 'System'
    );
    CREATE UNIQUE INDEX [IX_IntegrationProviderSettings_ProviderKey] ON [IntegrationProviderSettings] ([ProviderKey]);
END
GO

-- 2. Reusable Route-Guide Templates
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'RoutePlanTemplates')
BEGIN
    CREATE TABLE [RoutePlanTemplates] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_RoutePlanTemplates] PRIMARY KEY,
        [RouteCode] nvarchar(50) NOT NULL,
        [OriginIata] nvarchar(10) NOT NULL,
        [DestinationIata] nvarchar(10) NOT NULL,
        [Title] nvarchar(250) NOT NULL,
        [SeasonYear] int NOT NULL DEFAULT 2027,
        [Nights] int NOT NULL DEFAULT 0,
        [Days] int NOT NULL DEFAULT 1,
        [MainCorridor] nvarchar(400) NOT NULL DEFAULT '',
        [VariantKey] nvarchar(80) NOT NULL DEFAULT '',
        [SourceDocumentName] nvarchar(250) NOT NULL DEFAULT '',
        [DaysJson] nvarchar(max) NOT NULL DEFAULT '[]',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE INDEX [IX_RoutePlanTemplates_RouteCode_Nights] ON [RoutePlanTemplates] ([RouteCode], [Nights]);
END
GO

-- 3. Operational Dated Daily Tour Plans (Cleanly Separated From TourServices)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TourDailyPlans')
BEGIN
    CREATE TABLE [TourDailyPlans] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_TourDailyPlans] PRIMARY KEY,
        [TourId] int NOT NULL,
        [DayNumber] int NOT NULL,
        [PlanDate] datetime2 NOT NULL,
        [RouteSegment] nvarchar(250) NOT NULL,
        [FromCity] nvarchar(120) NOT NULL DEFAULT '',
        [ToCity] nvarchar(120) NOT NULL DEFAULT '',
        [OvernightCity] nvarchar(120) NOT NULL DEFAULT '',
        [ProgramContent] nvarchar(max) NOT NULL DEFAULT '',
        [ActivityType] nvarchar(60) NOT NULL DEFAULT 'Transfer & Sightseeing',
        [SourceTemplateId] int NULL,
        [MatchMode] nvarchar(40) NOT NULL DEFAULT 'Exact',
        [IsManuallyEdited] bit NOT NULL DEFAULT 0,
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [UpdatedBy] nvarchar(200) NOT NULL DEFAULT 'System',
        CONSTRAINT [FK_TourDailyPlans_Tours] FOREIGN KEY ([TourId]) REFERENCES [Tours]([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_TourDailyPlans_TourId_DayNumber] ON [TourDailyPlans] ([TourId], [DayNumber]);
END
GO
