/* ============================================================================
   UNO ERP Sprints 09–15 Additive & 100% Idempotent SQL Server Migration
   Safe for LocalDB (UnoErpDb) & MonsterASP (db63111): Zero DROP/DELETE.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Sprint 09: Counterparty AR/AP terms, Payment Plan Engine & Allocations (#138, #139)
IF COL_LENGTH(N'[dbo].[Clients]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Clients] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
IF COL_LENGTH(N'[dbo].[Clients]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Clients] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[Clients]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Clients] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
IF COL_LENGTH(N'[dbo].[Clients]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Clients] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
IF COL_LENGTH(N'[dbo].[Clients]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Clients] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
IF COL_LENGTH(N'[dbo].[Clients]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Clients] ADD [DefaultPaymentPlanTemplateId] int NULL;
IF COL_LENGTH(N'[dbo].[Clients]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Clients] ADD [BankAccountIban] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[Clients]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Clients] ADD [BankSwiftBic] nvarchar(24) NULL;
IF COL_LENGTH(N'[dbo].[Clients]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Clients] ADD [VatNumber] nvarchar(32) NULL;
IF COL_LENGTH(N'[dbo].[Clients]', N'CreditLimitEur') IS NULL ALTER TABLE [dbo].[Clients] ADD [CreditLimitEur] decimal(18,2) NULL;
GO

IF COL_LENGTH(N'[dbo].[Hotels]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
IF COL_LENGTH(N'[dbo].[Hotels]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Hotels] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[Hotels]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
IF COL_LENGTH(N'[dbo].[Hotels]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 45;
IF COL_LENGTH(N'[dbo].[Hotels]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[Hotels]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DefaultPaymentPlanTemplateId] int NULL;
IF COL_LENGTH(N'[dbo].[Hotels]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BankAccountIban] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[Hotels]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BankSwiftBic] nvarchar(24) NULL;
IF COL_LENGTH(N'[dbo].[Hotels]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Hotels] ADD [VatNumber] nvarchar(32) NULL;

IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DepositPct') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DefaultPaymentPlanTemplateId] int NULL;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BankAccountIban] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BankSwiftBic] nvarchar(24) NULL;
IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'VatNumber') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [VatNumber] nvarchar(32) NULL;

IF COL_LENGTH(N'[dbo].[Guides]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Guides] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
IF COL_LENGTH(N'[dbo].[Guides]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Guides] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[Guides]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Guides] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 0.00;
IF COL_LENGTH(N'[dbo].[Guides]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Guides] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 0;
IF COL_LENGTH(N'[dbo].[Guides]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Guides] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT -7;
IF COL_LENGTH(N'[dbo].[Guides]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Guides] ADD [DefaultPaymentPlanTemplateId] int NULL;
IF COL_LENGTH(N'[dbo].[Guides]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Guides] ADD [BankAccountIban] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[Guides]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Guides] ADD [BankSwiftBic] nvarchar(24) NULL;
IF COL_LENGTH(N'[dbo].[Guides]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Guides] ADD [VatNumber] nvarchar(32) NULL;

IF COL_LENGTH(N'[dbo].[Vendors]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
IF COL_LENGTH(N'[dbo].[Vendors]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Vendors] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
IF COL_LENGTH(N'[dbo].[Vendors]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
IF COL_LENGTH(N'[dbo].[Vendors]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
IF COL_LENGTH(N'[dbo].[Vendors]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
IF COL_LENGTH(N'[dbo].[Vendors]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DefaultPaymentPlanTemplateId] int NULL;
IF COL_LENGTH(N'[dbo].[Vendors]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BankAccountIban] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[Vendors]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BankSwiftBic] nvarchar(24) NULL;
IF COL_LENGTH(N'[dbo].[Vendors]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Vendors] ADD [VatNumber] nvarchar(32) NULL;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Invoices]') AND name = N'TourId' AND is_nullable = 0)
    ALTER TABLE [dbo].[Invoices] ALTER COLUMN [TourId] int NULL;
IF COL_LENGTH(N'[dbo].[Invoices]', N'ProjectId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [ProjectId] int NULL;
IF COL_LENGTH(N'[dbo].[Invoices]', N'PaidAmount') IS NULL ALTER TABLE [dbo].[Invoices] ADD [PaidAmount] decimal(18,2) NOT NULL DEFAULT 0;
IF COL_LENGTH(N'[dbo].[Invoices]', N'PaymentStatus') IS NULL ALTER TABLE [dbo].[Invoices] ADD [PaymentStatus] int NOT NULL DEFAULT 0;
IF COL_LENGTH(N'[dbo].[Invoices]', N'UnifiedCounterpartyKey') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UnifiedCounterpartyKey] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[Invoices]', N'CounterpartyType') IS NULL ALTER TABLE [dbo].[Invoices] ADD [CounterpartyType] nvarchar(40) NULL;
IF COL_LENGTH(N'[dbo].[Invoices]', N'CounterpartyId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [CounterpartyId] int NULL;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[CashflowMilestones]') AND name = N'TourId' AND is_nullable = 0)
    ALTER TABLE [dbo].[CashflowMilestones] ALTER COLUMN [TourId] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'ProjectId') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [ProjectId] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'UnifiedCounterpartyKey') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [UnifiedCounterpartyKey] nvarchar(64) NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'CounterpartyType') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [CounterpartyType] nvarchar(40) NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'CounterpartyId') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [CounterpartyId] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'MilestoneStage') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [MilestoneStage] nvarchar(40) NOT NULL DEFAULT 'Custom';
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'SourceType') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [SourceType] nvarchar(40) NOT NULL DEFAULT 'Manual';
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'LinkedInvoiceId') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [LinkedInvoiceId] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'LinkedTourServiceId') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [LinkedTourServiceId] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'SettledAmount') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [SettledAmount] decimal(18,2) NOT NULL DEFAULT 0;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'ProbabilityWeightPct') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [ProbabilityWeightPct] decimal(5,2) NOT NULL DEFAULT 100.00;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'Status') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [Status] int NOT NULL DEFAULT 0;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'InstallmentIndex') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [InstallmentIndex] int NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'PaymentMethod') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [PaymentMethod] nvarchar(40) NULL;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'ExchangeRateToEur') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [ExchangeRateToEur] decimal(18,6) NOT NULL DEFAULT 1.000000;
IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'ExchangeRateToCzk') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [ExchangeRateToCzk] decimal(18,4) NOT NULL DEFAULT 25.0000;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PaymentPlanTemplates')
BEGIN
    CREATE TABLE [dbo].[PaymentPlanTemplates] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Direction] int NOT NULL DEFAULT 1,
        [CounterpartyType] nvarchar(40) NULL,
        [IsDefault] bit NOT NULL DEFAULT 0,
        [IsActive] bit NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [PK_PaymentPlanTemplates] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PaymentPlanInstallmentRules')
BEGIN
    CREATE TABLE [dbo].[PaymentPlanInstallmentRules] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [TemplateId] int NOT NULL,
        [SequenceNo] int NOT NULL DEFAULT 1,
        [Label] nvarchar(120) NOT NULL,
        [MilestoneStage] nvarchar(40) NOT NULL DEFAULT 'Deposit',
        [Percentage] decimal(5,2) NOT NULL DEFAULT 100.00,
        [AnchorType] int NOT NULL DEFAULT 2,
        [OffsetDays] int NOT NULL DEFAULT -30,
        CONSTRAINT [PK_PaymentPlanInstallmentRules] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentPlanInstallmentRules_Templates] FOREIGN KEY ([TemplateId]) REFERENCES [dbo].[PaymentPlanTemplates]([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PaymentAllocations')
BEGIN
    CREATE TABLE [dbo].[PaymentAllocations] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [ProjectId] int NULL,
        [TourId] int NULL,
        [CashflowMilestoneId] int NULL,
        [SourceUmbrellaMilestoneId] int NULL,
        [InvoiceId] int NULL,
        [TreasuryTransactionId] int NULL,
        [Direction] int NOT NULL DEFAULT 1,
        [AllocatedAmount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [ExchangeRateToEur] decimal(18,6) NOT NULL DEFAULT 1.000000,
        [AllocatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [PaymentMethod] nvarchar(40) NOT NULL DEFAULT 'Bank Transfer',
        [ReferenceNo] nvarchar(100) NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
        CONSTRAINT [PK_PaymentAllocations] PRIMARY KEY ([Id])
    );
    CREATE INDEX [IX_PaymentAllocations_TourId] ON [dbo].[PaymentAllocations] ([TourId]);
    CREATE INDEX [IX_PaymentAllocations_ProjectId] ON [dbo].[PaymentAllocations] ([ProjectId]);
END;
GO

IF EXISTS (SELECT * FROM sys.tables WHERE name = 'RolePermissions')
BEGIN
    MERGE [dbo].[RolePermissions] AS tgt
    USING (VALUES
        ('Accountant', 'Dashboard', 1, 0, 0, 0),
        ('Accountant', 'Projects', 1, 1, 1, 0),
        ('Accountant', 'Tours', 1, 1, 1, 0),
        ('Accountant', 'Finance & Treasury', 1, 1, 1, 0),
        ('Accountant', 'Invoices', 1, 1, 1, 0),
        ('Accountant', 'Reports', 1, 1, 1, 0),
        ('Accountant', 'OPEX & Overhead', 1, 1, 1, 0),
        ('Accountant', 'Payroll Detail', 1, 1, 1, 0),
        ('Accountant', 'Master Data', 1, 0, 1, 0)
    ) AS src ([RoleName], [ScreenKey], [CanView], [CanEntry], [CanUpdate], [CanDelete])
    ON tgt.[RoleName] = src.[RoleName] AND tgt.[ScreenKey] = src.[ScreenKey]
    WHEN NOT MATCHED THEN
        INSERT ([RoleName], [ScreenKey], [CanView], [CanEntry], [CanUpdate], [CanDelete])
        VALUES (src.[RoleName], src.[ScreenKey], src.[CanView], src.[CanEntry], src.[CanUpdate], src.[CanDelete]);
END;
GO

-- =============================================================================
-- SPRINT 10: Treasury Accounts, Bank Import, Guide Cash Handovers & OPEX (#143, #144)
-- =============================================================================
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TreasuryAccounts')
BEGIN
    CREATE TABLE [dbo].[TreasuryAccounts] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_TreasuryAccounts] PRIMARY KEY,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [AccountType] int NOT NULL DEFAULT 1,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [BankName] nvarchar(120) NULL,
        [Iban] nvarchar(64) NULL,
        [SwiftBic] nvarchar(24) NULL,
        [OpeningBalance] decimal(18,2) NOT NULL DEFAULT 0,
        [CurrentBalance] decimal(18,2) NOT NULL DEFAULT 0,
        [MinimumBufferThreshold] decimal(18,2) NOT NULL DEFAULT 0,
        [AllowOverdraft] bit NOT NULL DEFAULT 1,
        [IsActive] bit NOT NULL DEFAULT 1,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE UNIQUE INDEX [IX_TreasuryAccounts_Code] ON [dbo].[TreasuryAccounts] ([Code]);
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'BankImportBatches')
BEGIN
    CREATE TABLE [dbo].[BankImportBatches] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_BankImportBatches] PRIMARY KEY,
        [TreasuryAccountId] int NOT NULL,
        [FileName] nvarchar(200) NOT NULL,
        [Format] nvarchar(20) NOT NULL DEFAULT 'CSV',
        [TotalRows] int NOT NULL DEFAULT 0,
        [ImportedRows] int NOT NULL DEFAULT 0,
        [SkippedDuplicates] int NOT NULL DEFAULT 0,
        [ImportedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
        [ImportedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TreasuryTransactions')
BEGIN
    CREATE TABLE [dbo].[TreasuryTransactions] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_TreasuryTransactions] PRIMARY KEY,
        [TreasuryAccountId] int NOT NULL,
        [TransactionDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [Direction] int NOT NULL DEFAULT 1,
        [Amount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [ExchangeRateToEur] decimal(18,6) NOT NULL DEFAULT 1.000000,
        [ExchangeRateToCzk] decimal(18,4) NOT NULL DEFAULT 25.0000,
        [CounterpartyName] nvarchar(200) NOT NULL DEFAULT '',
        [UnifiedCounterpartyKey] nvarchar(64) NULL,
        [VariableSymbol] nvarchar(40) NULL,
        [ExternalTransactionHash] nvarchar(128) NULL,
        [ReconciliationState] int NOT NULL DEFAULT 0,
        [LinkedTourId] int NULL,
        [LinkedProjectId] int NULL,
        [LinkedOpexId] int NULL,
        [BankImportBatchId] int NULL,
        [SuggestedMilestoneId] int NULL,
        [SuggestedInvoiceId] int NULL,
        [InternalVoucherNo] nvarchar(40) NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [FK_TreasuryTransactions_TreasuryAccounts] FOREIGN KEY ([TreasuryAccountId]) REFERENCES [dbo].[TreasuryAccounts]([Id])
    );
    CREATE UNIQUE INDEX [IX_TreasuryTransactions_ExternalTransactionHash]
        ON [dbo].[TreasuryTransactions] ([ExternalTransactionHash])
        WHERE [ExternalTransactionHash] IS NOT NULL;
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'GuideCashHandovers')
BEGIN
    CREATE TABLE [dbo].[GuideCashHandovers] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_GuideCashHandovers] PRIMARY KEY,
        [TourId] int NOT NULL,
        [GuideId] int NULL,
        [GrossCashEur] decimal(18,2) NOT NULL DEFAULT 0,
        [GuideCommissionEur] decimal(18,2) NOT NULL DEFAULT 0,
        [ExpectedNetHandoverEur] decimal(18,2) NOT NULL DEFAULT 0,
        [ActualReceivedEur] decimal(18,2) NOT NULL DEFAULT 0,
        [VarianceEur] decimal(18,2) NOT NULL DEFAULT 0,
        [TargetSafeAccountId] int NOT NULL,
        [TreasuryTransactionId] int NULL,
        [DiscrepancyNotes] nvarchar(500) NULL,
        [Status] nvarchar(30) NOT NULL DEFAULT 'Settled',
        [ConfirmedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
        [ConfirmedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexCategories')
BEGIN
    CREATE TABLE [dbo].[OpexCategories] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OpexCategories] PRIMARY KEY,
        [Code] nvarchar(40) NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [IsPayrollConfidential] bit NOT NULL DEFAULT 0,
        [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [IsActive] bit NOT NULL DEFAULT 1
    );
    CREATE UNIQUE INDEX [IX_OpexCategories_Code] ON [dbo].[OpexCategories] ([Code]);
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexRecurringTemplates')
BEGIN
    CREATE TABLE [dbo].[OpexRecurringTemplates] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OpexRecurringTemplates] PRIMARY KEY,
        [CategoryId] int NOT NULL,
        [Title] nvarchar(150) NOT NULL,
        [PayeeName] nvarchar(150) NOT NULL DEFAULT '',
        [Amount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [Frequency] nvarchar(20) NOT NULL DEFAULT 'Monthly',
        [DueDayOfMonth] int NOT NULL DEFAULT 5,
        [PreferredTreasuryAccountId] int NULL,
        [IsPayrollConfidential] bit NOT NULL DEFAULT 0,
        [IsActive] bit NOT NULL DEFAULT 1,
        [StartDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [EndDate] datetime2 NULL
    );
END;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexExpenseItems')
BEGIN
    CREATE TABLE [dbo].[OpexExpenseItems] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OpexExpenseItems] PRIMARY KEY,
        [CategoryId] int NOT NULL,
        [RecurringTemplateId] int NULL,
        [PeriodMonth] nvarchar(7) NOT NULL,
        [Title] nvarchar(160) NOT NULL,
        [PayeeName] nvarchar(160) NOT NULL DEFAULT '',
        [Amount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [ExchangeRateToEur] decimal(18,6) NOT NULL DEFAULT 1.000000,
        [DueDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [IsPaid] bit NOT NULL DEFAULT 0,
        [PaidAtUtc] datetime2 NULL,
        [TreasuryTransactionId] int NULL,
        [IsPayrollConfidential] bit NOT NULL DEFAULT 0,
        [Notes] nvarchar(500) NULL,
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT [FK_OpexExpenseItems_OpexCategories] FOREIGN KEY ([CategoryId]) REFERENCES [dbo].[OpexCategories]([Id])
    );
    CREATE UNIQUE INDEX [IX_OpexExpenseItems_RecurringTemplateId_PeriodMonth]
        ON [dbo].[OpexExpenseItems] ([RecurringTemplateId], [PeriodMonth])
        WHERE [RecurringTemplateId] IS NOT NULL;
END;
GO

-- =============================================================================
-- SPRINT 12: CNB/ECB FX Rate Snapshots (#147)
-- =============================================================================
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'FxRateSnapshots')
BEGIN
    CREATE TABLE [dbo].[FxRateSnapshots] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_FxRateSnapshots] PRIMARY KEY,
        [BaseCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
        [QuoteCurrency] nvarchar(10) NOT NULL,
        [Rate] decimal(18,6) NOT NULL,
        [RateDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
        [Source] nvarchar(40) NOT NULL DEFAULT 'CNB_ECB_Seed',
        [UpdatedBy] nvarchar(255) NOT NULL DEFAULT 'System',
        [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
    CREATE UNIQUE INDEX [IX_FxRateSnapshots_Pair_Date]
        ON [dbo].[FxRateSnapshots] ([BaseCurrency], [QuoteCurrency], [RateDate]);
END;
GO

-- =============================================================================
-- SPRINT 13: Non-Destructive What-If Cash-Flow Scenarios (#150)
-- =============================================================================
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'CashFlowScenarios')
BEGIN
    CREATE TABLE [dbo].[CashFlowScenarios] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CashFlowScenarios] PRIMARY KEY,
        [Name] nvarchar(120) NOT NULL,
        [Description] nvarchar(300) NULL,
        [HorizonDays] int NOT NULL DEFAULT 90,
        [ArCollectionDelayDays] int NOT NULL DEFAULT 0,
        [FxShockPctCzk] decimal(8,2) NOT NULL DEFAULT 0,
        [FxShockPctUsd] decimal(8,2) NOT NULL DEFAULT 0,
        [ProposalConversionDeltaPct] decimal(8,2) NOT NULL DEFAULT 0,
        [ApDeferralDays] int NOT NULL DEFAULT 0,
        [OpexDeltaPct] decimal(8,2) NOT NULL DEFAULT 0,
        [CreatedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
    );
END;
GO
