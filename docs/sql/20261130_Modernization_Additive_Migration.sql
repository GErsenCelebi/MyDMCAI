/* ============================================================================
   UNO ERP Modernization — Additive & 100% Idempotent SQL Server Migration
   Date: 2026-11-30 | Branch: feature/modernization | Issues: #109, #113-#116, #126
   Target: SQL Server (LocalDB / MonsterASP db63111)
   SAFETY GUARANTEE: Zero DROP TABLE, Zero DROP COLUMN, Zero DELETE statements.
   Safe to execute repeatedly against live Production 29112026 databases.
   ============================================================================ */

SET NOCOUNT ON;
SET XACT_ABORT ON;

PRINT '=== [1/8] Creating [dbo].[Uno_DistributedCache] (Microsoft.Extensions.Caching.SqlServer) ===';
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Uno_DistributedCache' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[Uno_DistributedCache] (
        [Id]                         nvarchar(449) COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL,
        [Value]                      varbinary(max) NOT NULL,
        [ExpiresAtTime]              datetimeoffset NOT NULL,
        [SlidingExpirationInSeconds] bigint NULL,
        [AbsoluteExpiration]         datetimeoffset NULL,
        CONSTRAINT [PK_Uno_DistributedCache] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    CREATE NONCLUSTERED INDEX [Index_ExpiresAtTime]
        ON [dbo].[Uno_DistributedCache] ([ExpiresAtTime] ASC);
END
GO

PRINT '=== [2/8] Extending [dbo].[FeatureFlags] with Category, AllowedRoles, AllowedTenants ===';
IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'Category') IS NULL
BEGIN
    ALTER TABLE [dbo].[FeatureFlags]
        ADD [Category] nvarchar(50) NOT NULL CONSTRAINT [DF_FeatureFlags_Category] DEFAULT 'Release29112026';
END

IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'AllowedRoles') IS NULL
BEGIN
    ALTER TABLE [dbo].[FeatureFlags]
        ADD [AllowedRoles] nvarchar(255) NULL;
END

IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'AllowedTenants') IS NULL
BEGIN
    ALTER TABLE [dbo].[FeatureFlags]
        ADD [AllowedTenants] nvarchar(max) NULL;
END
GO

PRINT '=== [3/8] Seeding 6 Modernization Feature Flags Idempotently (12 Release29112026 flags untouched) ===';
IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'FeatureFlags' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'UseYarpApiGateway')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'UseYarpApiGateway', N'YARP API Gateway Routing', N'Routes client API traffic through Uno.Gateway (YARP Reverse Proxy) with centralized HMAC validation and X-Gateway-Key cluster verification.', 102, N'Gateway', N'Modernization', 0, GETUTCDATE(), N'Modernization Migration');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'RateHawkLiveHardBooking')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'RateHawkLiveHardBooking', N'RateHawk Live Hard Booking', N'Enables live DMC credit debits on RateHawk B2B API. When disabled (default), forces staging-safe booking tokens.', 105, N'Backend', N'Modernization', 0, GETUTCDATE(), N'Modernization Migration');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'PohodaMServerDirectSync')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'PohodaMServerDirectSync', N'POHODA mServer Direct Sync', N'Gates direct HTTP POHODA mServer sync (port 3880). Falls back to Windows-1250 XML export when disabled.', 103, N'Backend', N'Modernization', 0, GETUTCDATE(), N'Modernization Migration');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'AiCopilotV2Engine')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'AiCopilotV2Engine', N'AI Copilot V2 Deterministic Engine', N'Activates sub-4-second DeterministicPackageBuilder + parallel tool pipeline for Itinerary Copilot proposals.', 105, N'Backend', N'Modernization', 1, GETUTCDATE(), N'Modernization Migration');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'SqlServerDistributedCache')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'SqlServerDistributedCache', N'SQL Server Distributed Cache', N'Activates MonsterASP SQL Server IDistributedCache ([dbo].[Uno_DistributedCache]) with graceful in-memory fallback.', 103, N'Backend', N'Modernization', 1, GETUTCDATE(), N'Modernization Migration');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[FeatureFlags] WHERE [Key] = N'ModularFrontendCrud')
        INSERT INTO [dbo].[FeatureFlags] ([Key], [DisplayName], [Description], [IssueNumber], [Layer], [Category], [IsEnabled], [UpdatedAt], [UpdatedBy])
        VALUES (N'ModularFrontendCrud', N'Modular Frontend CRUD Core', N'Incrementally activates generic typed <DataTable<T>> and useGenericCrud<T> on eligible CRM catalog screens.', 104, N'Frontend', N'Modernization', 0, GETUTCDATE(), N'Modernization Migration');
END
GO

PRINT '=== [4/8] Extending [dbo].[Tours] with OriginItineraryId & [dbo].[Invoices] with DDD Finance Columns ===';
IF COL_LENGTH(N'[dbo].[Tours]', N'OriginItineraryId') IS NULL
BEGIN
    ALTER TABLE [dbo].[Tours] ADD [OriginItineraryId] int NULL;
END

IF COL_LENGTH(N'[dbo].[Tours]', N'SelectedExcursionIdsJson') IS NULL
BEGIN
    ALTER TABLE [dbo].[Tours] ADD [SelectedExcursionIdsJson] nvarchar(max) NULL;
END

IF COL_LENGTH(N'[dbo].[Tours]', N'SelectedPackageIdsJson') IS NULL
BEGIN
    ALTER TABLE [dbo].[Tours] ADD [SelectedPackageIdsJson] nvarchar(max) NULL;
END

IF COL_LENGTH(N'[dbo].[Invoices]', N'Type') IS NULL
BEGIN
    ALTER TABLE [dbo].[Invoices] ADD [Type] int NOT NULL CONSTRAINT [DF_Invoices_Type] DEFAULT 1;
END

IF COL_LENGTH(N'[dbo].[Invoices]', N'ExchangeRateToCzk') IS NULL
BEGIN
    ALTER TABLE [dbo].[Invoices] ADD [ExchangeRateToCzk] decimal(18,4) NOT NULL CONSTRAINT [DF_Invoices_ExchangeRateToCzk] DEFAULT 25.0000;
END

IF COL_LENGTH(N'[dbo].[Invoices]', N'ReconciliationStatus') IS NULL
BEGIN
    ALTER TABLE [dbo].[Invoices] ADD [ReconciliationStatus] int NOT NULL CONSTRAINT [DF_Invoices_ReconciliationStatus] DEFAULT 0;
END

IF COL_LENGTH(N'[dbo].[Invoices]', N'VarianceNotes') IS NULL
BEGIN
    ALTER TABLE [dbo].[Invoices] ADD [VarianceNotes] nvarchar(max) NULL;
END

IF COL_LENGTH(N'[dbo].[Invoices]', N'NeedsRecalculation') IS NULL
BEGIN
    ALTER TABLE [dbo].[Invoices] ADD [NeedsRecalculation] bit NOT NULL CONSTRAINT [DF_Invoices_NeedsRecalculation] DEFAULT 0;
END
GO

PRINT '=== [5/8] Creating [dbo].[TourFinancialLedgers] ===';
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourFinancialLedgers' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[TourFinancialLedgers] (
        [Id]                           int IDENTITY(1,1) NOT NULL,
        [TourId]                       int NOT NULL,
        [ContractedPackageRevenue]     decimal(18,2) NOT NULL DEFAULT 0,
        [OptionalExcursionRevenue]     decimal(18,2) NOT NULL DEFAULT 0,
        [CashExcursionRevenue]         decimal(18,2) NOT NULL DEFAULT 0,
        [CreditCardExcursionRevenue]   decimal(18,2) NOT NULL DEFAULT 0,
        [AgencyOfficeExcursionRevenue] decimal(18,2) NOT NULL DEFAULT 0,
        [NetCashHandover]              decimal(18,2) NOT NULL DEFAULT 0,
        [ContractedHotelCost]          decimal(18,2) NOT NULL DEFAULT 0,
        [ContractedTransportCost]      decimal(18,2) NOT NULL DEFAULT 0,
        [ContractedGuideCost]          decimal(18,2) NOT NULL DEFAULT 0,
        [ContractedEntranceCost]       decimal(18,2) NOT NULL DEFAULT 0,
        [GuideCommissionsPayable]      decimal(18,2) NOT NULL DEFAULT 0,
        [TotalInvoicedClientAmount]    decimal(18,2) NOT NULL DEFAULT 0,
        [TotalBilledSupplierAmount]    decimal(18,2) NOT NULL DEFAULT 0,
        [IsAccountingSealed]           bit NOT NULL DEFAULT 0,
        [LastCalculatedUtc]            datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [LastTriggerReason]            nvarchar(120) NULL,
        CONSTRAINT [PK_TourFinancialLedgers] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_TourFinancialLedgers_Tours_TourId] FOREIGN KEY ([TourId]) REFERENCES [dbo].[Tours]([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE NONCLUSTERED INDEX [IX_TourFinancialLedgers_TourId] ON [dbo].[TourFinancialLedgers] ([TourId]);
END
GO

PRINT '=== [6/8] Creating [dbo].[InvoiceLines] ===';
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'InvoiceLines' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[InvoiceLines] (
        [Id]            int IDENTITY(1,1) NOT NULL,
        [InvoiceId]     int NOT NULL,
        [TourServiceId] int NULL,
        [Description]   nvarchar(500) NOT NULL DEFAULT '',
        [Quantity]      decimal(18,2) NOT NULL DEFAULT 1,
        [UnitPrice]     decimal(18,2) NOT NULL DEFAULT 0,
        [LineTotal]     decimal(18,2) NOT NULL DEFAULT 0,
        CONSTRAINT [PK_InvoiceLines] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_InvoiceLines_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [dbo].[Invoices]([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_InvoiceLines_TourServices_TourServiceId] FOREIGN KEY ([TourServiceId]) REFERENCES [dbo].[TourServices]([Id]) ON DELETE SET NULL
    );
    CREATE NONCLUSTERED INDEX [IX_InvoiceLines_InvoiceId] ON [dbo].[InvoiceLines] ([InvoiceId]);
    CREATE NONCLUSTERED INDEX [IX_InvoiceLines_TourServiceId] ON [dbo].[InvoiceLines] ([TourServiceId]);
END
GO

PRINT '=== [7/8] Creating [dbo].[CashflowMilestones] ===';
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'CashflowMilestones' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[CashflowMilestones] (
        [Id]           int IDENTITY(1,1) NOT NULL,
        [TourId]       int NOT NULL,
        [Direction]    int NOT NULL DEFAULT 1,
        [Title]        nvarchar(200) NOT NULL,
        [Counterparty] nvarchar(200) NULL,
        [Amount]       decimal(18,2) NOT NULL DEFAULT 0,
        [Currency]     nvarchar(10) NOT NULL DEFAULT 'EUR',
        [DueDate]      datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [IsSettled]    bit NOT NULL DEFAULT 0,
        [SettledAtUtc] datetime2 NULL,
        [Notes]        nvarchar(500) NULL,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_CashflowMilestones] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_CashflowMilestones_Tours_TourId] FOREIGN KEY ([TourId]) REFERENCES [dbo].[Tours]([Id]) ON DELETE CASCADE
    );
    CREATE NONCLUSTERED INDEX [IX_CashflowMilestones_TourId] ON [dbo].[CashflowMilestones] ([TourId]);
    CREATE NONCLUSTERED INDEX [IX_CashflowMilestones_DueDate] ON [dbo].[CashflowMilestones] ([DueDate]);
END
GO

PRINT '=== [8/8] Creating [dbo].[DomainEventOutboxMessages] ===';
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DomainEventOutboxMessages' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE [dbo].[DomainEventOutboxMessages] (
        [Id]              bigint IDENTITY(1,1) NOT NULL,
        [MessageId]       uniqueidentifier NOT NULL,
        [EventType]       nvarchar(150) NOT NULL,
        [AggregateTourId] int NULL,
        [CorrelationId]   nvarchar(100) NULL,
        [PayloadJson]     nvarchar(max) NOT NULL DEFAULT '{}',
        [OccurredOnUtc]   datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [ProcessedOnUtc]  datetime2 NULL,
        [Status]          nvarchar(30) NOT NULL DEFAULT 'Processed',
        [Error]           nvarchar(500) NULL,
        CONSTRAINT [PK_DomainEventOutboxMessages] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    CREATE UNIQUE NONCLUSTERED INDEX [IX_DomainEventOutboxMessages_MessageId] ON [dbo].[DomainEventOutboxMessages] ([MessageId]);
    CREATE NONCLUSTERED INDEX [IX_DomainEventOutboxMessages_AggregateTourId] ON [dbo].[DomainEventOutboxMessages] ([AggregateTourId]);
    CREATE NONCLUSTERED INDEX [IX_DomainEventOutboxMessages_Status] ON [dbo].[DomainEventOutboxMessages] ([Status]);
END
GO

PRINT '=== UNO ERP Modernization Additive Migration Completed Successfully ===';
