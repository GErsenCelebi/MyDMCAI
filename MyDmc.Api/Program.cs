using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Rewrite;
using Microsoft.FeatureManagement;
using System.Text.Json.Serialization;
using MyDmc.Common.Security;
using MyDmc.Api.Data;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.ItineraryCopilot;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var initializeDatabaseOnStartup =
    builder.Configuration.GetValue<bool?>("InitializeDatabaseOnStartup")
    ?? true;

// Add services to the container.
builder.Services.AddControllers().AddJsonOptions(x =>
    x.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

builder.Services.AddHttpContextAccessor();

// Multi-Tenancy Core (Sprint M1: 4-Ring Shared-MSSQL Isolation + 96 MB RAM Cap)
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 2000;
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<MyDmc.Api.Data.Interceptors.TenantSaveChangesInterceptor>();
builder.Services.AddScoped<MyDmc.Api.Data.Interceptors.TenantSessionContextConnectionInterceptor>();
builder.Services.AddScoped<MyDmc.Api.Data.Tenancy.ITenantDapperGuard, MyDmc.Api.Data.Tenancy.TenantDapperGuard>();
builder.Services.AddScoped<MyDmc.Api.Services.Storage.ITenantStorageAdapter, MyDmc.Api.Services.Storage.TenantStorageAdapter>();
builder.Services.AddScoped<MyDmc.Api.Services.Platform.ITenantConfigurationComposer, MyDmc.Api.Services.Platform.TenantConfigurationComposer>();
builder.Services.AddScoped<MyDmc.Api.Services.Platform.ITenantLogoService, MyDmc.Api.Services.Platform.TenantLogoService>();
builder.Services.AddScoped<MyDmc.Api.Services.Platform.ITenantOnboardingOrchestrator, MyDmc.Api.Services.Platform.TenantOnboardingOrchestrator>();
builder.Services.AddScoped<MyDmc.Api.Services.Platform.ITenantCapabilityService, MyDmc.Api.Services.Platform.TenantCapabilityService>();
builder.Services.AddScoped<MyDmc.Api.Services.Platform.ITenantBillingAndPortabilityService, MyDmc.Api.Services.Platform.TenantBillingAndPortabilityService>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.ServiceMapAndItineraryEngine>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IServiceMapPricingEngine>(sp => sp.GetRequiredService<MyDmc.Api.Services.Workflows.ServiceMapAndItineraryEngine>());
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IItineraryWorkflowEngine>(sp => sp.GetRequiredService<MyDmc.Api.Services.Workflows.ServiceMapAndItineraryEngine>());
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IMetadataDynamicSchemaEngine, MyDmc.Api.Services.Workflows.MetadataDynamicSchemaEngine>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IWorkflowStateMachineEngine, MyDmc.Api.Services.Workflows.WorkflowStateMachineEngine>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IPostTransitionOutboxHandler, MyDmc.Api.Services.Workflows.TourStatusChangedTaskAssignmentHandler>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IWorkflowTransitionGuard, MyDmc.Api.Services.Workflows.MandatoryPhaseTasksTransitionGuard>();
builder.Services.AddScoped<MyDmc.Api.Services.Workflows.IPersonalTaskDashboardService, MyDmc.Api.Services.Workflows.PersonalTaskDashboardService>();
builder.Services.AddSingleton<MyDmc.Api.Services.Ai.IMinimalSecretCipher, MyDmc.Api.Services.Ai.MinimalSecretCipher>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.ITenantVectorIndexService, MyDmc.Api.Services.Ai.TenantVectorIndexService>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.ITenantSchemaPromptHydrator, MyDmc.Api.Services.Ai.TenantSchemaPromptHydrator>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.ITenantLlmRouter, MyDmc.Api.Services.Ai.TenantLlmRouter>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.IPlatformAiSkillDispatcher, MyDmc.Api.Services.Ai.PlatformAiSkillDispatcher>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.ITenantHotelSourcingResolver, MyDmc.Api.Services.Ai.TenantHotelSourcingResolver>();
builder.Services.AddScoped<MyDmc.Api.Services.Integrations.IMetadataHotelCatalogSyncService, MyDmc.Api.Services.Integrations.MetadataHotelCatalogSyncService>();
builder.Services.AddScoped<MyDmc.Api.Services.Ai.IAiBridgeService, MyDmc.Api.Services.Ai.AiBridgeService>();
builder.Services.AddScoped<MyDmc.Api.Services.Finance.IInvoiceExpenseMatcherService, MyDmc.Api.Services.Finance.InvoiceExpenseMatcherService>();
builder.Services.AddScoped<MyDmc.Api.Services.Finance.IInvoiceAttachmentAiProcessor, MyDmc.Api.Services.Finance.InvoiceAttachmentAiProcessor>();
builder.Services.AddScoped<MyDmc.Api.Services.Tours.ITourItineraryExcursionSyncService, MyDmc.Api.Services.Tours.TourItineraryExcursionSyncService>();

builder.Services.AddDbContext<MyDmcDbContext>((sp, options) =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlServerOptions => sqlServerOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(5),
            errorNumbersToAdd: null))
    .AddInterceptors(
        sp.GetRequiredService<MyDmc.Api.Data.Interceptors.TenantSaveChangesInterceptor>(),
        sp.GetRequiredService<MyDmc.Api.Data.Interceptors.TenantSessionContextConnectionInterceptor>()));

builder.Services.AddScoped<IStorageService, StorageService>();
builder.Services.AddSingleton<IGoogleDriveStorageService, GoogleDriveStorageService>();
// builder.Services.AddHostedService<StorageMigrationService>(); // Disabled: Prevents local dev projects from syncing to Prod Google Drive
builder.Services.AddHostedService<KnowledgeBaseWatcherService>();
builder.Services.AddScoped<IKnowledgeRetrievalService, LocalKnowledgeRetrievalService>();
builder.Services.AddScoped<ITourProjectLookupService, TourProjectLookupService>();
builder.Services.AddHttpClient<ILocalLlmService, OllamaLlmService>();

// Itinerary Copilot Agent & Tool Pipeline (Sub-4-Second SLA, RateHawk B2B, Deterministic Engine)
builder.Services.AddHttpClient<IRateHawkHotelService, RateHawkHotelService>();
builder.Services.AddSingleton<DeterministicPackageBuilder>();
builder.Services.AddScoped<IItineraryToolDispatcher, ItineraryToolDispatcher>();
builder.Services.AddScoped<IItineraryCopilotAgentService, ItineraryCopilotAgentService>();
// Soft-booking itinerary pipeline: brief extraction → hotel stay requests → live market prices (SerpApi / DataForSEO, read-only)
builder.Services.AddHttpClient("HotelPricing");
builder.Services.AddScoped<MyDmc.Api.Services.ItineraryCopilot.SoftBooking.HotelPricingService>();
builder.Services.AddScoped<MyDmc.Api.Services.ItineraryCopilot.SoftBooking.SoftBookingItineraryService>();
builder.Services.AddScoped<IFeatureFlagService, FeatureFlagService>();
builder.Services.AddSingleton<IMyDmcTokenValidator, MyDmcHmacTokenValidator>();
builder.Services.AddScoped<ICurrentUserContext, CurrentUserContext>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddSingleton<IExcelSchemaResolverService, ExcelSchemaResolverService>();

// Modernization Core: MediatR 12.5.0 Domain Events, DDD Financial Ledger, FeatureManagement & SQL Distributed Cache (Issues #109, #113, #114, #116)
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MyDmcDbContext).Assembly));
builder.Services.AddScoped<ITourFinancialLedgerService, TourFinancialLedgerService>();
builder.Services.AddScoped<UnifiedCounterpartyResolver>();
builder.Services.AddScoped<PaymentPlanEngineService>();
builder.Services.AddScoped<PaymentAllocationService>();
builder.Services.AddScoped<ProjectFinanceAggregationService>();
builder.Services.AddScoped<CashFlowPhase1ReportsService>();
builder.Services.AddScoped<TreasuryAccountService>();
builder.Services.AddScoped<BankStatementImportService>();
builder.Services.AddScoped<OpexManagementService>();
builder.Services.AddScoped<CashFlowPhase2ReportsService>();
builder.Services.AddScoped<FxRateService>();
builder.Services.AddScoped<CashFlowForecastService>();
builder.Services.AddScoped<WhatIfScenarioService>();
builder.Services.AddScoped<MyDmc.Api.Services.CashFlowCopilot.CashFlowCopilotService>();
builder.Services.AddDataProtection();
builder.Services.AddHttpClient("IntegrationVault", c => { c.Timeout = TimeSpan.FromSeconds(15); });
builder.Services.AddScoped<MyDmc.Api.Services.Integrations.ItineraryHotelProviderSettingsService>();
builder.Services.AddScoped<MyDmc.Api.Services.ItineraryCopilot.Providers.MasterDataHotelPriceProvider>();
builder.Services.AddHttpClient<MyDmc.Api.Services.ItineraryCopilot.Providers.DataForSeoGoogleHotelsProvider>(c => { c.Timeout = TimeSpan.FromSeconds(12); });
builder.Services.AddHttpClient<MyDmc.Api.Services.ItineraryCopilot.Providers.SerpApiGoogleHotelsProvider>(c => { c.Timeout = TimeSpan.FromSeconds(12); });
builder.Services.AddScoped<MyDmc.Api.Services.RoutePlanning.RouteGuideExtractorService>();
builder.Services.AddScoped<MyDmc.Api.Services.RoutePlanning.TourRouteMatcherService>();
builder.Services.AddScoped<MyDmc.Api.Services.RoutePlanning.ProjectItineraryRouteService>();
builder.Services.AddScoped<RateHawkSoftBookingGateway>();
builder.Services.AddScoped<RateHawkHardBookingService>();
builder.Services.AddFeatureManagement();

var defaultConnStr = builder.Configuration.GetConnectionString("DefaultConnection");
var useSqlDistributedCache = builder.Configuration.GetValue<bool?>("FeatureFlags:SqlServerDistributedCache") ?? true;
if (useSqlDistributedCache && !string.IsNullOrWhiteSpace(defaultConnStr))
{
    builder.Services.AddDistributedSqlServerCache(options =>
    {
        options.ConnectionString = defaultConnStr;
        options.SchemaName = "dbo";
        options.TableName = "Uno_DistributedCache";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

// Configure CORS for Next.js UI
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll",
        policy =>
        {
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader()
                  .WithExposedHeaders(
                      "X-Archived-Count",
                      "X-Archived-Completed-Count",
                      "X-Archived-Cancelled-Count",
                      "X-Archive-Cutoff-Days",
                      "X-Correlation-Id",
                      "X-Gateway-Proxy",
                      "Content-Disposition");
        });
});

var app = builder.Build();

if (initializeDatabaseOnStartup)
{
    using (var dbScope = app.Services.CreateScope())
    {
        var db = dbScope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
        // Make sure database exists
        db.Database.EnsureCreated();
        
        var patches = new List<string>
        {
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcelFieldDefinitions')
              CREATE TABLE [ExcelFieldDefinitions] (
                  [Id] int IDENTITY(1,1) NOT NULL,
                  [EntityScope] nvarchar(50) NOT NULL,
                  [FieldKey] nvarchar(100) NOT NULL,
                  [DisplayName] nvarchar(150) NOT NULL,
                  [DataType] nvarchar(30) NULL DEFAULT 'String',
                  [IsRequired] bit NOT NULL DEFAULT 0,
                  [DefaultPriority] int NOT NULL DEFAULT 50,
                  [ExclusionTokens] nvarchar(500) NULL,
                  [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  [UpdatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  CONSTRAINT [PK_ExcelFieldDefinitions] PRIMARY KEY ([Id])
              );",
            @"IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_ExcelFieldDefinitions_EntityScope_FieldKey')
              CREATE UNIQUE INDEX [IX_ExcelFieldDefinitions_EntityScope_FieldKey] ON [ExcelFieldDefinitions] ([EntityScope], [FieldKey]);",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcelFieldTags')
              CREATE TABLE [ExcelFieldTags] (
                  [Id] int IDENTITY(1,1) NOT NULL,
                  [FieldDefinitionId] int NOT NULL,
                  [Tag] nvarchar(150) NOT NULL,
                  [NormalizedTag] nvarchar(150) NOT NULL,
                  [Source] nvarchar(50) NULL DEFAULT 'SystemSeed',
                  [HitCount] int NOT NULL DEFAULT 0,
                  [ConfidenceWeight] decimal(3,2) NOT NULL DEFAULT 1.0,
                  [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  CONSTRAINT [PK_ExcelFieldTags] PRIMARY KEY ([Id]),
                  CONSTRAINT [FK_ExcelFieldTags_ExcelFieldDefinitions_FieldDefinitionId] FOREIGN KEY ([FieldDefinitionId]) REFERENCES [ExcelFieldDefinitions] ([Id]) ON DELETE CASCADE
              );",
            @"IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_ExcelFieldTags_NormalizedTag')
              CREATE INDEX [IX_ExcelFieldTags_NormalizedTag] ON [ExcelFieldTags] ([NormalizedTag]);",
            @"UPDATE [ExcelFieldDefinitions] SET [ExclusionTokens] = 'first name,firstname,given name,vorname,pax name,yolcu adi,room,hotel,type,cinsiyet' WHERE [FieldKey] = 'LastName';",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcelFieldAllowedValues')
              CREATE TABLE [ExcelFieldAllowedValues] (
                  [Id] int IDENTITY(1,1) NOT NULL,
                  [FieldDefinitionId] int NOT NULL,
                  [CanonicalValue] nvarchar(100) NOT NULL,
                  [DisplayLabel] nvarchar(150) NOT NULL DEFAULT '',
                  [SortOrder] int NOT NULL DEFAULT 0,
                  [Priority] int NOT NULL DEFAULT 50,
                  [ExclusionTokens] nvarchar(300) NULL,
                  [IsActive] bit NOT NULL DEFAULT 1,
                  [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  CONSTRAINT [PK_ExcelFieldAllowedValues] PRIMARY KEY ([Id]),
                  CONSTRAINT [FK_ExcelFieldAllowedValues_ExcelFieldDefinitions_FieldDefinitionId] FOREIGN KEY ([FieldDefinitionId]) REFERENCES [ExcelFieldDefinitions] ([Id]) ON DELETE CASCADE
              );",
            @"IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_ExcelFieldAllowedValues_FieldDefinitionId_CanonicalValue')
              CREATE UNIQUE INDEX [IX_ExcelFieldAllowedValues_FieldDefinitionId_CanonicalValue] ON [ExcelFieldAllowedValues] ([FieldDefinitionId], [CanonicalValue]);",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcelFieldValueTags')
              CREATE TABLE [ExcelFieldValueTags] (
                  [Id] int IDENTITY(1,1) NOT NULL,
                  [AllowedValueId] int NOT NULL,
                  [Tag] nvarchar(150) NOT NULL,
                  [NormalizedTag] nvarchar(150) NOT NULL,
                  [ExactOnly] bit NOT NULL DEFAULT 0,
                  [Source] nvarchar(50) NULL DEFAULT 'SystemSeed',
                  [HitCount] int NOT NULL DEFAULT 0,
                  [ConfidenceWeight] decimal(3,2) NOT NULL DEFAULT 1.0,
                  [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  CONSTRAINT [PK_ExcelFieldValueTags] PRIMARY KEY ([Id]),
                  CONSTRAINT [FK_ExcelFieldValueTags_ExcelFieldAllowedValues_AllowedValueId] FOREIGN KEY ([AllowedValueId]) REFERENCES [ExcelFieldAllowedValues] ([Id]) ON DELETE CASCADE
              );",
            @"IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_ExcelFieldValueTags_NormalizedTag')
              CREATE INDEX [IX_ExcelFieldValueTags_NormalizedTag] ON [ExcelFieldValueTags] ([NormalizedTag]);",
            @"UPDATE [Passengers] SET [PaxType] = 'Children' WHERE [PaxType] = 'Child';",
            @"IF EXISTS (SELECT * FROM sys.foreign_keys WHERE name = 'FK_Tours_Guides_GuideId') ALTER TABLE [Tours] DROP CONSTRAINT [FK_Tours_Guides_GuideId];",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TourAttachments') CREATE TABLE [TourAttachments] ([Id] int IDENTITY(1,1) NOT NULL, [TourId] int NOT NULL, [FileName] nvarchar(255) NOT NULL, [FilePath] nvarchar(500) NOT NULL, [FileType] nvarchar(100) NULL, [FileSize] bigint NOT NULL DEFAULT 0, [Description] nvarchar(500) NULL, [UploadedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(), CONSTRAINT [PK_TourAttachments] PRIMARY KEY ([Id]));",
            @"IF EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_Tours_GuideId') DROP INDEX [IX_Tours_GuideId] ON [Tours];",
            @"IF EXISTS (SELECT * FROM sys.columns WHERE Name = N'GuideId' AND Object_ID = Object_ID(N'Tours')) ALTER TABLE [Tours] DROP COLUMN [GuideId];",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'ServiceEndDate' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [ServiceEndDate] datetime2 NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'IncludeGuideRoom' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [IncludeGuideRoom] bit NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'IncludeDriverRoom' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [IncludeDriverRoom] bit NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'DblEbRate' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [DblEbRate] decimal(18,2) NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'DblEbCount' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [DblEbCount] int NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'IsRevenue' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [IsRevenue] bit NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'DiscountAmount' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [DiscountAmount] decimal(18,2) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'DiscountNotes' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [DiscountNotes] nvarchar(max) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'PricingBasis' AND Object_ID = Object_ID(N'TourServices')) ALTER TABLE [TourServices] ADD [PricingBasis] nvarchar(50) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'SingleRoomRate' AND Object_ID = Object_ID(N'Hotels'))
              BEGIN
                  ALTER TABLE [Hotels] ADD [SingleRoomRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [SinglePaxRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [DoubleRoomRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [DoublePaxRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [TwinRoomRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [TwinPaxRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [TripleRoomRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [TriplePaxRate] decimal(18,2) NOT NULL DEFAULT 0;
                  ALTER TABLE [Hotels] ADD [PricingBasis] nvarchar(max) NULL DEFAULT 'Pax';
              END",
            @"UPDATE Hotels SET PricingBasis = 'Pax' WHERE PricingBasis IS NULL; UPDATE Hotels SET ContactName = '' WHERE ContactName IS NULL; UPDATE Hotels SET ContactRole = '' WHERE ContactRole IS NULL; UPDATE Hotels SET Email = '' WHERE Email IS NULL; UPDATE Hotels SET Phone = '' WHERE Phone IS NULL; UPDATE Hotels SET Location = '' WHERE Location IS NULL;",
            @"UPDATE ServiceCategories SET Name = 'Invoiced Fee' WHERE Id = 8; UPDATE ServiceCategories SET IsActive = 0 WHERE Id = 7;",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Users') CREATE TABLE [Users] ([Id] int IDENTITY(1,1) NOT NULL, [Email] nvarchar(255) NOT NULL, [Password] nvarchar(255) NOT NULL, [Name] nvarchar(255) NOT NULL, [Role] nvarchar(100) NOT NULL DEFAULT 'Administrator', [IsActive] bit NOT NULL DEFAULT 1, [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(), CONSTRAINT [PK_Users] PRIMARY KEY ([Id]));",
            @"IF NOT EXISTS (SELECT * FROM Users WHERE Email = 'evren@uno-dmc.cz') INSERT INTO Users (Email, Password, Name, Role, IsActive, CreatedAt) VALUES ('evren@uno-dmc.cz', 'FenerliDerya@1907', 'Evren', 'Administrator', 1, GETUTCDATE());",
            @"IF NOT EXISTS (SELECT * FROM Users WHERE Email = 'gersencelebi@gmail.com') INSERT INTO Users (Email, Password, Name, Role, IsActive, CreatedAt) VALUES ('gersencelebi@gmail.com', 'FenerliErsen@1907', 'G. Ersen Çelebi', 'SuperAdmin', 1, GETUTCDATE());",
            @"IF NOT EXISTS (SELECT * FROM Users WHERE Email = 'tuana@uno-dmc.cz') INSERT INTO Users (Email, Password, Name, Role, IsActive, CreatedAt) VALUES ('tuana@uno-dmc.cz', 'medCezir@1993', 'Tuana', 'TourAdmin', 1, GETUTCDATE());",
            @"IF NOT EXISTS (SELECT * FROM Users WHERE Email = 'deniz.evren@uno-dmc.cz') INSERT INTO Users (Email, Password, Name, Role, IsActive, CreatedAt) VALUES ('deniz.evren@uno-dmc.cz', 'FenerliDeniz@1907', 'Deniz Evren', 'Manager', 1, GETUTCDATE());",
            @"UPDATE Users SET Role = 'SuperAdmin' WHERE Email = 'gersencelebi@gmail.com'; UPDATE Users SET Role = 'TourAdmin' WHERE Email = 'tuana@uno-dmc.cz'; UPDATE Users SET Role = 'Manager' WHERE Email = 'deniz.evren@uno-dmc.cz';",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AuditLogs') CREATE TABLE [AuditLogs] ([Id] int IDENTITY(1,1) NOT NULL, [UserId] int NULL, [UserName] nvarchar(255) NOT NULL DEFAULT '', [UserEmail] nvarchar(255) NOT NULL DEFAULT '', [UserRole] nvarchar(100) NOT NULL DEFAULT '', [Action] nvarchar(50) NOT NULL DEFAULT '', [EntityName] nvarchar(100) NOT NULL DEFAULT '', [EntityId] nvarchar(100) NOT NULL DEFAULT '', [Summary] nvarchar(max) NOT NULL DEFAULT '', [OldValuesJson] nvarchar(max) NULL, [NewValuesJson] nvarchar(max) NULL, [Timestamp] datetime2 NOT NULL DEFAULT GETUTCDATE(), CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]));",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'RolePermissions') CREATE TABLE [RolePermissions] ([Id] int IDENTITY(1,1) NOT NULL, [RoleName] nvarchar(100) NOT NULL, [ScreenKey] nvarchar(100) NOT NULL, [CanView] bit NOT NULL DEFAULT 1, [CanEntry] bit NOT NULL DEFAULT 0, [CanUpdate] bit NOT NULL DEFAULT 0, [CanDelete] bit NOT NULL DEFAULT 0, CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([Id]));",
            @"IF NOT EXISTS (SELECT * FROM RolePermissions WHERE ScreenKey = 'AI Knowledge Base') BEGIN INSERT INTO RolePermissions (RoleName, ScreenKey, CanView, CanEntry, CanUpdate, CanDelete) VALUES ('Administrator', 'AI Knowledge Base', 1, 1, 1, 1); INSERT INTO RolePermissions (RoleName, ScreenKey, CanView, CanEntry, CanUpdate, CanDelete) VALUES ('TourAdmin', 'AI Knowledge Base', 1, 1, 1, 0); INSERT INTO RolePermissions (RoleName, ScreenKey, CanView, CanEntry, CanUpdate, CanDelete) VALUES ('Manager', 'AI Knowledge Base', 1, 0, 0, 0); END",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[Tours]') AND name = 'GuideCommission') ALTER TABLE [Tours] ADD [GuideCommission] decimal(18,2) NOT NULL DEFAULT 10.00;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[Tours]') AND name = 'AccountingClosed') ALTER TABLE [Tours] ADD [AccountingClosed] bit NOT NULL DEFAULT 0;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[Tours]') AND name = 'Notes') ALTER TABLE [Tours] ADD [Notes] nvarchar(max) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[Passengers]') AND name = 'RoomNumber') ALTER TABLE [Passengers] ADD [RoomNumber] int NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[Passengers]') AND name = 'PaxType') ALTER TABLE [Passengers] ADD [PaxType] nvarchar(50) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TourStatusCheckpoints') CREATE TABLE [TourStatusCheckpoints] ([Id] int IDENTITY(1,1) NOT NULL, [TargetStatusId] int NOT NULL, [CheckpointKey] nvarchar(100) NOT NULL, [Name] nvarchar(200) NOT NULL, [Description] nvarchar(500) NOT NULL, [IsMandatory] bit NOT NULL DEFAULT 1, [WarningThresholdDays] int NULL, CONSTRAINT [PK_TourStatusCheckpoints] PRIMARY KEY ([Id]));",
            @"IF NOT EXISTS (SELECT 1 FROM [TourStatuses]) BEGIN SET IDENTITY_INSERT [TourStatuses] ON; INSERT INTO [TourStatuses] ([Id], [Name], [OrderIndex]) VALUES (1, 'Draft', 1), (2, 'Proposal', 2), (3, 'Confirmed', 3), (4, 'In Progress', 4), (5, 'Completed', 5), (6, 'Cancelled', 6); SET IDENTITY_INSERT [TourStatuses] OFF; END",
            @"IF NOT EXISTS (SELECT 1 FROM [ProjectStatuses]) BEGIN SET IDENTITY_INSERT [ProjectStatuses] ON; INSERT INTO [ProjectStatuses] ([Id], [Name], [OrderIndex]) VALUES (1, 'Draft', 1), (2, 'Planning', 2), (3, 'Active', 3), (4, 'On Hold', 4), (5, 'Completed', 5), (6, 'Cancelled', 6); SET IDENTITY_INSERT [ProjectStatuses] OFF; END",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AiKnowledgeItems') CREATE TABLE [AiKnowledgeItems] ([Id] int IDENTITY(1,1) NOT NULL, [SourceType] nvarchar(50) NOT NULL DEFAULT 'DocumentationRepo', [SourceFile] nvarchar(250) NULL, [Category] nvarchar(100) NOT NULL DEFAULT 'General', [SubTopic] nvarchar(100) NULL, [TriggerQueries] nvarchar(max) NULL, [QuestionPattern] nvarchar(500) NOT NULL DEFAULT '', [Keywords] nvarchar(max) NOT NULL DEFAULT '', [AnswerMarkdown] nvarchar(max) NOT NULL DEFAULT '', [TargetUrl] nvarchar(250) NULL, [ActionLabel] nvarchar(100) NULL, [IsActive] bit NOT NULL DEFAULT 1, [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(), [UpdatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(), CONSTRAINT [PK_AiKnowledgeItems] PRIMARY KEY ([Id]));",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[AiKnowledgeItems]') AND name = 'SubTopic') ALTER TABLE [AiKnowledgeItems] ADD [SubTopic] nvarchar(100) NULL;",
            @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[AiKnowledgeItems]') AND name = 'TriggerQueries') ALTER TABLE [AiKnowledgeItems] ADD [TriggerQueries] nvarchar(max) NULL;",
            @"IF EXISTS (SELECT * FROM sys.tables WHERE name = 'AiKnowledgeItems') BEGIN UPDATE [AiKnowledgeItems] SET [Keywords] = 'excel, import, project, tour, rooming, sales, master data, scenarios, filename, format' WHERE [Id] IN (268, 328) OR [Keywords] LIKE '%excel%'; END",
            @"UPDATE [Tours] SET [Pax] = [Adults] + [Children] WHERE ([Pax] IS NULL OR [Pax] = 0) AND ([Adults] > 0 OR [Children] > 0);",
            // Baseline CREATE audit logs (idempotent WHERE NOT EXISTS)
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 2, 'G. Ersen Çelebi', 'gersencelebi@gmail.com', 'Administrator', 'CREATE', 'Project', CAST(p.[Id] AS nvarchar(100)), 'Created project ' + COALESCE(p.[ProjectCode], CAST(p.[Id] AS nvarchar(100))), '2026-08-16 08:30:00'
              FROM [Projects] p
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Project' AND a.[EntityId] = CAST(p.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 3, 'Tuana', 'tuana@uno-dmc.cz', 'TourAdmin', 'CREATE', 'Tour', CAST(t.[Id] AS nvarchar(100)), 'Created tour ' + COALESCE(t.[TourCode], CAST(t.[Id] AS nvarchar(100))) + ' (' + COALESCE(t.[Destination], '') + ')', '2026-08-16 09:00:00'
              FROM [Tours] t
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Tour' AND a.[EntityId] = CAST(t.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'Hotel', CAST(h.[Id] AS nvarchar(100)), 'Created hotel ' + COALESCE(h.[Name], CAST(h.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [Hotels] h
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Hotel' AND a.[EntityId] = CAST(h.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'Guide', CAST(g.[Id] AS nvarchar(100)), 'Created guide ' + COALESCE(g.[Name], CAST(g.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [Guides] g
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Guide' AND a.[EntityId] = CAST(g.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'Driver', CAST(d.[Id] AS nvarchar(100)), 'Created driver ' + COALESCE(d.[Name], CAST(d.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [Drivers] d
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Driver' AND a.[EntityId] = CAST(d.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'TransportCompany', CAST(tc.[Id] AS nvarchar(100)), 'Created transport company ' + COALESCE(tc.[Name], CAST(tc.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [TransportCompanies] tc
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'TransportCompany' AND a.[EntityId] = CAST(tc.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'Excursion', CAST(e.[Id] AS nvarchar(100)), 'Created excursion ' + COALESCE(e.[Name], CAST(e.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [Excursions] e
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Excursion' AND a.[EntityId] = CAST(e.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'Client', CAST(c.[Id] AS nvarchar(100)), 'Created client ' + COALESCE(c.[Name], CAST(c.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [Clients] c
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Client' AND a.[EntityId] = CAST(c.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [Timestamp])
              SELECT 1, 'Evren', 'evren@uno-dmc.cz', 'Administrator', 'CREATE', 'ServiceCategory', CAST(sc.[Id] AS nvarchar(100)), 'Created service category ' + COALESCE(sc.[Name], CAST(sc.[Id] AS nvarchar(100))), '2026-06-01 08:00:00'
              FROM [ServiceCategories] sc
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'ServiceCategory' AND a.[EntityId] = CAST(sc.[Id] AS nvarchar(100)) AND a.[Action] = 'CREATE');",
            // TourServices baseline audit logs
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [NewValuesJson], [Timestamp])
              SELECT 3, 'Tuana', 'tuana@uno-dmc.cz', 'TourAdmin', 'CREATE', 'TourService', CAST(ts.[TourId] AS nvarchar(100)), 'Added service ''' + ISNULL(ts.[Description], 'Service #' + CAST(ts.[Id] AS nvarchar(10))) + ''' (Qty: ' + CAST(CAST(ts.[Quantity] AS int) AS nvarchar(10)) + ', Unit: €' + CAST(ts.[UnitPrice] AS nvarchar(20)) + ') to Tour #' + CAST(ts.[TourId] AS nvarchar(10)), '{\""Quantity\"":' + CAST(ts.[Quantity] AS nvarchar(20)) + ',\""UnitPrice\"":' + CAST(ts.[UnitPrice] AS nvarchar(20)) + '}', '2026-08-16 09:15:00'
              FROM [TourServices] ts
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'TourService' AND a.[EntityId] = CAST(ts.[TourId] AS nvarchar(100)) AND a.[Summary] LIKE '%' + ISNULL(ts.[Description], 'Service #' + CAST(ts.[Id] AS nvarchar(10))) + '%');",
            // Bookings baseline audit logs
            @"INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [NewValuesJson], [Timestamp])
              SELECT 3, 'Tuana', 'tuana@uno-dmc.cz', 'TourAdmin', 'CREATE', 'Booking', CAST(b.[TourId] AS nvarchar(100)), 'Created booking ''' + ISNULL(b.[ServiceType], 'Booking #' + CAST(b.[Id] AS nvarchar(10))) + ''' (' + ISNULL(b.[Status], 'Confirmed') + ') for Tour #' + CAST(b.[TourId] AS nvarchar(10)), '{\""Status\"":\""' + ISNULL(b.[Status], 'Confirmed') + '\""}', '2026-08-16 09:20:00'
              FROM [Bookings] b
              WHERE NOT EXISTS (SELECT 1 FROM [AuditLogs] a WHERE a.[EntityName] = 'Booking' AND a.[EntityId] = CAST(b.[TourId] AS nvarchar(100)) AND a.[Summary] LIKE '%' + ISNULL(b.[ServiceType], 'Booking #' + CAST(b.[Id] AS nvarchar(10))) + '%');",
            // TourExcursionSales table
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TourExcursionSales')
              CREATE TABLE [TourExcursionSales] (
                  [Id] int IDENTITY(1,1) NOT NULL,
                  [TourId] int NOT NULL,
                  [PassengerId] int NOT NULL,
                  [ExcursionId] int NOT NULL,
                  [UnitPrice] decimal(18,2) NOT NULL DEFAULT 0,
                  [PaymentMethod] nvarchar(50) NOT NULL DEFAULT 'Cash EUR',
                  [IsSettled] bit NOT NULL DEFAULT 0,
                  [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                  [SettledAt] datetime2 NULL,
                  [SettledBy] nvarchar(255) NULL,
                  CONSTRAINT [PK_TourExcursionSales] PRIMARY KEY ([Id])
              );
              IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_TourExcursionSales_TourId')
                  CREATE INDEX [IX_TourExcursionSales_TourId] ON [TourExcursionSales] ([TourId]);",
            @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ProjectItineraries')
              BEGIN
                  CREATE TABLE [ProjectItineraries] (
                      [Id] int IDENTITY(1,1) NOT NULL,
                      [ProjectId] int NOT NULL,
                      [Title] nvarchar(255) NOT NULL,
                      [ItineraryCode] nvarchar(50) NOT NULL DEFAULT '',
                      [Destination] nvarchar(255) NOT NULL DEFAULT '',
                      [DurationDays] int NOT NULL DEFAULT 1,
                      [DurationNights] int NOT NULL DEFAULT 0,
                      [Season] nvarchar(100) NOT NULL DEFAULT 'All Year',
                      [TargetPax] int NOT NULL DEFAULT 35,
                      [EstimatedCostPerPax] decimal(18,2) NOT NULL DEFAULT 0,
                      [EstimatedSellPricePerPax] decimal(18,2) NOT NULL DEFAULT 0,
                      [TargetMarginPct] decimal(18,2) NOT NULL DEFAULT 20,
                      [Status] nvarchar(50) NOT NULL DEFAULT 'Draft',
                      [IsPrimary] bit NOT NULL DEFAULT 0,
                      [Description] nvarchar(max) NULL,
                      [DaysJson] nvarchar(max) NULL,
                      [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                      [UpdatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                      CONSTRAINT [PK_ProjectItineraries] PRIMARY KEY ([Id]),
                      CONSTRAINT [FK_ProjectItineraries_Projects] FOREIGN KEY ([ProjectId]) REFERENCES [Projects]([Id]) ON DELETE CASCADE
                  );
                  CREATE INDEX [IX_ProjectItineraries_ProjectId] ON [ProjectItineraries] ([ProjectId]);
              END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Users') AND name = 'GuideId')
                  ALTER TABLE [Users] ADD [GuideId] INT NULL;",
              @"IF NOT EXISTS (SELECT 1 FROM [Guides] WHERE [Name] = 'Ersen' OR [Name] = 'Guide Ersen' OR [Name] = 'GuideErsen')
                  INSERT INTO [Guides] ([Name], [Language], [PhoneNumber], [DailyRate]) VALUES ('Ersen', 'Turkish, English', '+90 532 123 4567', 150.00);",
              @"DECLARE @ErsenGId INT = (SELECT TOP 1 [Id] FROM [Guides] WHERE [Name] = 'Ersen' OR [Name] = 'Guide Ersen' OR [Name] = 'GuideErsen' ORDER BY [Id] DESC);
                IF @ErsenGId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM [TourServices] WHERE [GuideId] = @ErsenGId)
                BEGIN
                    IF EXISTS (SELECT 1 FROM [Tours] WHERE [Id] = 5051)
                        INSERT INTO [TourServices] ([TourId], [ServiceCategoryId], [GuideId], [Description], [Quantity], [UnitPrice], [TotalAmount], [IsRevenue])
                        VALUES (5051, 4, @ErsenGId, 'Guide - Ersen', 7, 150.00, 1050.00, 0);
                END;",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcursionPackages')
                BEGIN
                    CREATE TABLE [ExcursionPackages] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [Name] nvarchar(150) NOT NULL,
                        [Code] nvarchar(50) NOT NULL DEFAULT '',
                        [Description] nvarchar(max) NULL,
                        [SalePrice] decimal(18,2) NOT NULL DEFAULT 0,
                        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
                        [Destination] nvarchar(255) NULL,
                        [IsActive] bit NOT NULL DEFAULT 1,
                        [CreatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [UpdatedAt] datetime2 NULL,
                        CONSTRAINT [PK_ExcursionPackages] PRIMARY KEY ([Id])
                    );
                END",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'ExcursionPackageItems')
                BEGIN
                    CREATE TABLE [ExcursionPackageItems] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [ExcursionPackageId] int NOT NULL,
                        [ExcursionId] int NOT NULL,
                        [RevenueAllocationPercentage] decimal(5,2) NOT NULL DEFAULT 0,
                        [DefaultDayNumber] int NULL,
                        [DisplayOrder] int NOT NULL DEFAULT 0,
                        CONSTRAINT [PK_ExcursionPackageItems] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_ExcursionPackageItems_ExcursionPackages] FOREIGN KEY ([ExcursionPackageId]) REFERENCES [ExcursionPackages]([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_ExcursionPackageItems_Excursions] FOREIGN KEY ([ExcursionId]) REFERENCES [Excursions]([Id])
                    );
                    CREATE INDEX [IX_ExcursionPackageItems_ExcursionPackageId] ON [ExcursionPackageItems] ([ExcursionPackageId]);
                    CREATE INDEX [IX_ExcursionPackageItems_ExcursionId] ON [ExcursionPackageItems] ([ExcursionId]);
                END",
              @"IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourExcursionSales') AND name = 'ExcursionId' AND is_nullable = 0)
                    ALTER TABLE [TourExcursionSales] ALTER COLUMN [ExcursionId] INT NULL;",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourExcursionSales') AND name = 'ExcursionPackageId')
                BEGIN
                    ALTER TABLE [TourExcursionSales] ADD [ExcursionPackageId] INT NULL;
                    ALTER TABLE [TourExcursionSales] ADD CONSTRAINT [FK_TourExcursionSales_ExcursionPackages] FOREIGN KEY ([ExcursionPackageId]) REFERENCES [ExcursionPackages]([Id]) ON DELETE SET NULL;
                    CREATE INDEX [IX_TourExcursionSales_ExcursionPackageId] ON [TourExcursionSales] ([ExcursionPackageId]);
                END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'ExcursionPackageId')
                BEGIN
                    ALTER TABLE [TourServices] ADD [ExcursionPackageId] INT NULL;
                    ALTER TABLE [TourServices] ADD CONSTRAINT [FK_TourServices_ExcursionPackages] FOREIGN KEY ([ExcursionPackageId]) REFERENCES [ExcursionPackages]([Id]) ON DELETE SET NULL;
                    CREATE INDEX [IX_TourServices_ExcursionPackageId] ON [TourServices] ([ExcursionPackageId]);
                END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'VendorId')
                BEGIN
                    ALTER TABLE [TourServices] ADD [VendorId] INT NULL;
                    ALTER TABLE [TourServices] ADD CONSTRAINT [FK_TourServices_Vendors] FOREIGN KEY ([VendorId]) REFERENCES [Vendors]([Id]) ON DELETE SET NULL;
                    CREATE INDEX [IX_TourServices_VendorId] ON [TourServices] ([VendorId]);
                END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourServices') AND name = 'SourceType')
                BEGIN
                    ALTER TABLE [TourServices] ADD [SourceType] NVARCHAR(32) NOT NULL CONSTRAINT [DF_TourServices_SourceType] DEFAULT 'ManualEntry';
                END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('TourExcursionSales') AND name = 'IsCustomPrice')
                BEGIN
                    ALTER TABLE [TourExcursionSales] ADD [IsCustomPrice] BIT NOT NULL CONSTRAINT [DF_TourExcursionSales_IsCustomPrice] DEFAULT 0;
                END",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[TourServices]') AND name = 'AdultCount')
                    ALTER TABLE [TourServices] ADD [AdultCount] INT NULL;",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[TourServices]') AND name = 'ChildCount')
                    ALTER TABLE [TourServices] ADD [ChildCount] INT NULL;",
              @"IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[TourServices]') AND name = 'InfantCount')
                    ALTER TABLE [TourServices] ADD [InfantCount] INT NULL;",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'FeatureFlags')
                BEGIN
                    CREATE TABLE [FeatureFlags] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [Key] nvarchar(120) NOT NULL,
                        [DisplayName] nvarchar(200) NOT NULL,
                        [Description] nvarchar(500) NOT NULL DEFAULT '',
                        [IssueNumber] int NULL,
                        [Layer] nvarchar(30) NOT NULL DEFAULT 'Backend',
                        [IsEnabled] bit NOT NULL DEFAULT 0,
                        [UpdatedAt] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [UpdatedBy] nvarchar(255) NULL,
                        CONSTRAINT [PK_FeatureFlags] PRIMARY KEY ([Id])
                    );
                END;
                IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_FeatureFlags_Key' AND object_id = OBJECT_ID(N'[FeatureFlags]'))
                    CREATE UNIQUE INDEX [IX_FeatureFlags_Key] ON [FeatureFlags] ([Key]);",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'UserActivitySessions')
                BEGIN
                    CREATE TABLE [UserActivitySessions] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [UserId] int NULL,
                        [UserEmail] nvarchar(255) NOT NULL DEFAULT '',
                        [UserName] nvarchar(255) NOT NULL DEFAULT '',
                        [UserRole] nvarchar(100) NOT NULL DEFAULT '',
                        [SessionKey] nvarchar(100) NOT NULL DEFAULT '',
                        [StartedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [LastActiveAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [EndedAtUtc] datetime2 NULL,
                        [ActiveSeconds] int NOT NULL DEFAULT 0,
                        [HeartbeatCount] int NOT NULL DEFAULT 0,
                        [DeviceType] nvarchar(30) NOT NULL DEFAULT 'Desktop',
                        [LastPath] nvarchar(500) NOT NULL DEFAULT '/',
                        [PrimaryModule] nvarchar(100) NOT NULL DEFAULT 'General',
                        CONSTRAINT [PK_UserActivitySessions] PRIMARY KEY ([Id])
                    );
                    CREATE INDEX [IX_UserActivitySessions_Email_Key] ON [UserActivitySessions] ([UserEmail], [SessionKey]);
                    CREATE INDEX [IX_UserActivitySessions_StartedAtUtc] ON [UserActivitySessions] ([StartedAtUtc]);
                END",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'UserActivityMinuteBuckets')
                BEGIN
                    CREATE TABLE [UserActivityMinuteBuckets] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [UserId] int NULL,
                        [UserEmail] nvarchar(255) NOT NULL DEFAULT '',
                        [UserName] nvarchar(255) NOT NULL DEFAULT '',
                        [UserRole] nvarchar(100) NOT NULL DEFAULT '',
                        [MinuteBucketUtc] datetime2 NOT NULL,
                        [PragueDate] nvarchar(10) NOT NULL DEFAULT '',
                        [ModuleName] nvarchar(100) NOT NULL DEFAULT 'General',
                        [RoutePath] nvarchar(500) NOT NULL DEFAULT '/',
                        [DeviceType] nvarchar(30) NOT NULL DEFAULT 'Desktop',
                        [SessionKey] nvarchar(100) NOT NULL DEFAULT '',
                        CONSTRAINT [PK_UserActivityMinuteBuckets] PRIMARY KEY ([Id])
                    );
                    CREATE UNIQUE INDEX [IX_UserActivityMinuteBuckets_Email_Minute] ON [UserActivityMinuteBuckets] ([UserEmail], [MinuteBucketUtc]);
                    CREATE INDEX [IX_UserActivityMinuteBuckets_PragueDate] ON [UserActivityMinuteBuckets] ([PragueDate]);
                END",
              // =========================================================================
              // MODERNIZATION ADDITIVE IDEMPOTENT SQL PATCHES (Issues #109, #113-#116, #126)
              // =========================================================================
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Uno_DistributedCache')
                BEGIN
                    CREATE TABLE [dbo].[Uno_DistributedCache] (
                        [Id] nvarchar(449) COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL,
                        [Value] varbinary(max) NOT NULL,
                        [ExpiresAtTime] datetimeoffset NOT NULL,
                        [SlidingExpirationInSeconds] bigint NULL,
                        [AbsoluteExpiration] datetimeoffset NULL,
                        CONSTRAINT [PK_Uno_DistributedCache] PRIMARY KEY ([Id])
                    );
                    CREATE NONCLUSTERED INDEX [Index_ExpiresAtTime] ON [dbo].[Uno_DistributedCache] ([ExpiresAtTime]);
                END",
              @"IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'Category') IS NULL
                    ALTER TABLE [dbo].[FeatureFlags] ADD [Category] nvarchar(50) NOT NULL CONSTRAINT [DF_FeatureFlags_Category] DEFAULT 'Release29112026';",
              @"IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'AllowedRoles') IS NULL
                    ALTER TABLE [dbo].[FeatureFlags] ADD [AllowedRoles] nvarchar(255) NULL;",
              @"IF COL_LENGTH(N'[dbo].[FeatureFlags]', N'AllowedTenants') IS NULL
                    ALTER TABLE [dbo].[FeatureFlags] ADD [AllowedTenants] nvarchar(max) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Tours]', N'OriginItineraryId') IS NULL
                    ALTER TABLE [dbo].[Tours] ADD [OriginItineraryId] int NULL;",
              @"IF COL_LENGTH(N'[dbo].[Tours]', N'SelectedExcursionIdsJson') IS NULL
                    ALTER TABLE [dbo].[Tours] ADD [SelectedExcursionIdsJson] nvarchar(max) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Tours]', N'SelectedPackageIdsJson') IS NULL
                    ALTER TABLE [dbo].[Tours] ADD [SelectedPackageIdsJson] nvarchar(max) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Invoices]', N'Type') IS NULL
                    ALTER TABLE [dbo].[Invoices] ADD [Type] int NOT NULL CONSTRAINT [DF_Invoices_Type] DEFAULT 1;",
              @"IF COL_LENGTH(N'[dbo].[Invoices]', N'ExchangeRateToCzk') IS NULL
                    ALTER TABLE [dbo].[Invoices] ADD [ExchangeRateToCzk] decimal(18,4) NOT NULL CONSTRAINT [DF_Invoices_ExchangeRateToCzk] DEFAULT 25.0000;",
              @"IF COL_LENGTH(N'[dbo].[Invoices]', N'ReconciliationStatus') IS NULL
                    ALTER TABLE [dbo].[Invoices] ADD [ReconciliationStatus] int NOT NULL CONSTRAINT [DF_Invoices_ReconciliationStatus] DEFAULT 0;",
              @"IF COL_LENGTH(N'[dbo].[Invoices]', N'VarianceNotes') IS NULL
                    ALTER TABLE [dbo].[Invoices] ADD [VarianceNotes] nvarchar(max) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Invoices]', N'NeedsRecalculation') IS NULL
                    ALTER TABLE [dbo].[Invoices] ADD [NeedsRecalculation] bit NOT NULL CONSTRAINT [DF_Invoices_NeedsRecalculation] DEFAULT 0;",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TourFinancialLedgers')
                BEGIN
                    CREATE TABLE [dbo].[TourFinancialLedgers] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [TourId] int NOT NULL,
                        [ContractedPackageRevenue] decimal(18,2) NOT NULL DEFAULT 0,
                        [OptionalExcursionRevenue] decimal(18,2) NOT NULL DEFAULT 0,
                        [CashExcursionRevenue] decimal(18,2) NOT NULL DEFAULT 0,
                        [CreditCardExcursionRevenue] decimal(18,2) NOT NULL DEFAULT 0,
                        [AgencyOfficeExcursionRevenue] decimal(18,2) NOT NULL DEFAULT 0,
                        [NetCashHandover] decimal(18,2) NOT NULL DEFAULT 0,
                        [ContractedHotelCost] decimal(18,2) NOT NULL DEFAULT 0,
                        [ContractedTransportCost] decimal(18,2) NOT NULL DEFAULT 0,
                        [ContractedGuideCost] decimal(18,2) NOT NULL DEFAULT 0,
                        [ContractedEntranceCost] decimal(18,2) NOT NULL DEFAULT 0,
                        [GuideCommissionsPayable] decimal(18,2) NOT NULL DEFAULT 0,
                        [TotalInvoicedClientAmount] decimal(18,2) NOT NULL DEFAULT 0,
                        [TotalBilledSupplierAmount] decimal(18,2) NOT NULL DEFAULT 0,
                        [IsAccountingSealed] bit NOT NULL DEFAULT 0,
                        [LastCalculatedUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [LastTriggerReason] nvarchar(120) NULL,
                        CONSTRAINT [PK_TourFinancialLedgers] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_TourFinancialLedgers_Tours_TourId] FOREIGN KEY ([TourId]) REFERENCES [dbo].[Tours]([Id]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_TourFinancialLedgers_TourId] ON [dbo].[TourFinancialLedgers] ([TourId]);
                END",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'InvoiceLines')
                BEGIN
                    CREATE TABLE [dbo].[InvoiceLines] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [InvoiceId] int NOT NULL,
                        [TourServiceId] int NULL,
                        [Description] nvarchar(500) NOT NULL DEFAULT '',
                        [Quantity] decimal(18,2) NOT NULL DEFAULT 1,
                        [UnitPrice] decimal(18,2) NOT NULL DEFAULT 0,
                        [LineTotal] decimal(18,2) NOT NULL DEFAULT 0,
                        CONSTRAINT [PK_InvoiceLines] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_InvoiceLines_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [dbo].[Invoices]([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_InvoiceLines_TourServices_TourServiceId] FOREIGN KEY ([TourServiceId]) REFERENCES [dbo].[TourServices]([Id]) ON DELETE SET NULL
                    );
                    CREATE INDEX [IX_InvoiceLines_InvoiceId] ON [dbo].[InvoiceLines] ([InvoiceId]);
                    CREATE INDEX [IX_InvoiceLines_TourServiceId] ON [dbo].[InvoiceLines] ([TourServiceId]);
                END",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'CashflowMilestones')
                BEGIN
                    CREATE TABLE [dbo].[CashflowMilestones] (
                        [Id] int IDENTITY(1,1) NOT NULL,
                        [TourId] int NOT NULL,
                        [Direction] int NOT NULL DEFAULT 1,
                        [Title] nvarchar(200) NOT NULL,
                        [Counterparty] nvarchar(200) NULL,
                        [Amount] decimal(18,2) NOT NULL DEFAULT 0,
                        [Currency] nvarchar(10) NOT NULL DEFAULT 'EUR',
                        [DueDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [IsSettled] bit NOT NULL DEFAULT 0,
                        [SettledAtUtc] datetime2 NULL,
                        [Notes] nvarchar(500) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        CONSTRAINT [PK_CashflowMilestones] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_CashflowMilestones_Tours_TourId] FOREIGN KEY ([TourId]) REFERENCES [dbo].[Tours]([Id]) ON DELETE CASCADE
                    );
                    CREATE INDEX [IX_CashflowMilestones_TourId] ON [dbo].[CashflowMilestones] ([TourId]);
                    CREATE INDEX [IX_CashflowMilestones_DueDate] ON [dbo].[CashflowMilestones] ([DueDate]);
                END",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'DomainEventOutboxMessages')
                BEGIN
                    CREATE TABLE [dbo].[DomainEventOutboxMessages] (
                        [Id] bigint IDENTITY(1,1) NOT NULL,
                        [MessageId] uniqueidentifier NOT NULL,
                        [EventType] nvarchar(150) NOT NULL,
                        [AggregateTourId] int NULL,
                        [CorrelationId] nvarchar(100) NULL,
                        [PayloadJson] nvarchar(max) NOT NULL DEFAULT '{}',
                        [OccurredOnUtc] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                        [ProcessedOnUtc] datetime2 NULL,
                        [Status] nvarchar(30) NOT NULL DEFAULT 'Processed',
                        [Error] nvarchar(500) NULL,
                        CONSTRAINT [PK_DomainEventOutboxMessages] PRIMARY KEY ([Id])
                    );
                    CREATE UNIQUE INDEX [IX_DomainEventOutboxMessages_MessageId] ON [dbo].[DomainEventOutboxMessages] ([MessageId]);
                    CREATE INDEX [IX_DomainEventOutboxMessages_AggregateTourId] ON [dbo].[DomainEventOutboxMessages] ([AggregateTourId]);
                    CREATE INDEX [IX_DomainEventOutboxMessages_Status] ON [dbo].[DomainEventOutboxMessages] ([Status]);
                END",
              // Sprint 09 Cash Flow P1: Counterparty AR/AP terms, Payment Plan Engine & Allocations (#138, #139)
              @"IF COL_LENGTH(N'[dbo].[Clients]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Clients] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
                IF COL_LENGTH(N'[dbo].[Clients]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Clients] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[Clients]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Clients] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
                IF COL_LENGTH(N'[dbo].[Clients]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Clients] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
                IF COL_LENGTH(N'[dbo].[Clients]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Clients] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
                IF COL_LENGTH(N'[dbo].[Clients]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Clients] ADD [DefaultPaymentPlanTemplateId] int NULL;
                IF COL_LENGTH(N'[dbo].[Clients]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Clients] ADD [BankAccountIban] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[Clients]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Clients] ADD [BankSwiftBic] nvarchar(24) NULL;
                IF COL_LENGTH(N'[dbo].[Clients]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Clients] ADD [VatNumber] nvarchar(32) NULL;
                IF COL_LENGTH(N'[dbo].[Clients]', N'CreditLimitEur') IS NULL ALTER TABLE [dbo].[Clients] ADD [CreditLimitEur] decimal(18,2) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Hotels]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
                IF COL_LENGTH(N'[dbo].[Hotels]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Hotels] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 45;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Hotels] ADD [DefaultPaymentPlanTemplateId] int NULL;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BankAccountIban] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Hotels] ADD [BankSwiftBic] nvarchar(24) NULL;
                IF COL_LENGTH(N'[dbo].[Hotels]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Hotels] ADD [VatNumber] nvarchar(32) NULL;",
              @"IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DepositPct') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [DefaultPaymentPlanTemplateId] int NULL;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BankAccountIban] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [BankSwiftBic] nvarchar(24) NULL;
                IF COL_LENGTH(N'[dbo].[TransportCompanies]', N'VatNumber') IS NULL ALTER TABLE [dbo].[TransportCompanies] ADD [VatNumber] nvarchar(32) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Guides]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Guides] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
                IF COL_LENGTH(N'[dbo].[Guides]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Guides] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[Guides]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Guides] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 0.00;
                IF COL_LENGTH(N'[dbo].[Guides]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Guides] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 0;
                IF COL_LENGTH(N'[dbo].[Guides]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Guides] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT -7;
                IF COL_LENGTH(N'[dbo].[Guides]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Guides] ADD [DefaultPaymentPlanTemplateId] int NULL;
                IF COL_LENGTH(N'[dbo].[Guides]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Guides] ADD [BankAccountIban] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[Guides]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Guides] ADD [BankSwiftBic] nvarchar(24) NULL;
                IF COL_LENGTH(N'[dbo].[Guides]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Guides] ADD [VatNumber] nvarchar(32) NULL;",
              @"IF COL_LENGTH(N'[dbo].[Vendors]', N'DefaultCurrency') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR';
                IF COL_LENGTH(N'[dbo].[Vendors]', N'PaymentTermsDays') IS NULL ALTER TABLE [dbo].[Vendors] ADD [PaymentTermsDays] int NOT NULL DEFAULT 14;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'DepositPct') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DepositPct] decimal(5,2) NOT NULL DEFAULT 30.00;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'DepositDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'BalanceDueDaysBeforeArrival') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'DefaultPaymentPlanTemplateId') IS NULL ALTER TABLE [dbo].[Vendors] ADD [DefaultPaymentPlanTemplateId] int NULL;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'BankAccountIban') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BankAccountIban] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'BankSwiftBic') IS NULL ALTER TABLE [dbo].[Vendors] ADD [BankSwiftBic] nvarchar(24) NULL;
                IF COL_LENGTH(N'[dbo].[Vendors]', N'VatNumber') IS NULL ALTER TABLE [dbo].[Vendors] ADD [VatNumber] nvarchar(32) NULL;",
              @"IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Invoices]') AND name = N'TourId' AND is_nullable = 0)
                    ALTER TABLE [dbo].[Invoices] ALTER COLUMN [TourId] int NULL;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'ProjectId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [ProjectId] int NULL;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'PaidAmount') IS NULL ALTER TABLE [dbo].[Invoices] ADD [PaidAmount] decimal(18,2) NOT NULL DEFAULT 0;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'PaymentStatus') IS NULL ALTER TABLE [dbo].[Invoices] ADD [PaymentStatus] int NOT NULL DEFAULT 0;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'UnifiedCounterpartyKey') IS NULL ALTER TABLE [dbo].[Invoices] ADD [UnifiedCounterpartyKey] nvarchar(64) NULL;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'CounterpartyType') IS NULL ALTER TABLE [dbo].[Invoices] ADD [CounterpartyType] nvarchar(40) NULL;
                IF COL_LENGTH(N'[dbo].[Invoices]', N'CounterpartyId') IS NULL ALTER TABLE [dbo].[Invoices] ADD [CounterpartyId] int NULL;",
              @"IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[CashflowMilestones]') AND name = N'TourId' AND is_nullable = 0)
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
                IF COL_LENGTH(N'[dbo].[CashflowMilestones]', N'ExchangeRateToCzk') IS NULL ALTER TABLE [dbo].[CashflowMilestones] ADD [ExchangeRateToCzk] decimal(18,4) NOT NULL DEFAULT 25.0000;",
              @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PaymentPlanTemplates')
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
                END",
                // Sprint 10: Treasury Accounts, Bank Import, Guide Cash Handovers & Corporate OPEX (#143, #144)
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TreasuryAccounts')
                  CREATE TABLE [TreasuryAccounts] (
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
                  IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_TreasuryAccounts_Code' AND object_id = OBJECT_ID('TreasuryAccounts'))
                      CREATE UNIQUE INDEX [IX_TreasuryAccounts_Code] ON [TreasuryAccounts] ([Code]);",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'BankImportBatches')
                  CREATE TABLE [BankImportBatches] (
                      [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_BankImportBatches] PRIMARY KEY,
                      [TreasuryAccountId] int NOT NULL,
                      [FileName] nvarchar(200) NOT NULL,
                      [Format] nvarchar(20) NOT NULL DEFAULT 'CSV',
                      [TotalRows] int NOT NULL DEFAULT 0,
                      [ImportedRows] int NOT NULL DEFAULT 0,
                      [SkippedDuplicates] int NOT NULL DEFAULT 0,
                      [ImportedBy] nvarchar(255) NOT NULL DEFAULT 'Accountant',
                      [ImportedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
                  );",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'TreasuryTransactions')
                  CREATE TABLE [TreasuryTransactions] (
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
                      CONSTRAINT [FK_TreasuryTransactions_TreasuryAccounts] FOREIGN KEY ([TreasuryAccountId]) REFERENCES [TreasuryAccounts]([Id]) ON DELETE NO ACTION
                  );
                  IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_TreasuryTransactions_ExternalTransactionHash' AND object_id = OBJECT_ID('TreasuryTransactions'))
                      CREATE UNIQUE INDEX [IX_TreasuryTransactions_ExternalTransactionHash] ON [TreasuryTransactions] ([ExternalTransactionHash]) WHERE [ExternalTransactionHash] IS NOT NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'GuideCashHandovers')
                  CREATE TABLE [GuideCashHandovers] (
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
                  );",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexCategories')
                  CREATE TABLE [OpexCategories] (
                      [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OpexCategories] PRIMARY KEY,
                      [Code] nvarchar(40) NOT NULL,
                      [Name] nvarchar(120) NOT NULL,
                      [IsPayrollConfidential] bit NOT NULL DEFAULT 0,
                      [DefaultCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
                      [IsActive] bit NOT NULL DEFAULT 1
                  );
                  IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_OpexCategories_Code' AND object_id = OBJECT_ID('OpexCategories'))
                      CREATE UNIQUE INDEX [IX_OpexCategories_Code] ON [OpexCategories] ([Code]);",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexRecurringTemplates')
                  CREATE TABLE [OpexRecurringTemplates] (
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
                  );",
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'OpexExpenseItems')
                  CREATE TABLE [OpexExpenseItems] (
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
                      CONSTRAINT [FK_OpexExpenseItems_OpexCategories] FOREIGN KEY ([CategoryId]) REFERENCES [OpexCategories]([Id]) ON DELETE NO ACTION
                  );
                  IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_OpexExpenseItems_RecurringTemplateId_PeriodMonth' AND object_id = OBJECT_ID('OpexExpenseItems'))
                      CREATE UNIQUE INDEX [IX_OpexExpenseItems_RecurringTemplateId_PeriodMonth] ON [OpexExpenseItems] ([RecurringTemplateId], [PeriodMonth]) WHERE [RecurringTemplateId] IS NOT NULL;",
                // Sprint 12: CNB/ECB FX Rate Snapshots (#147)
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'FxRateSnapshots')
                  CREATE TABLE [FxRateSnapshots] (
                      [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_FxRateSnapshots] PRIMARY KEY,
                      [BaseCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
                      [QuoteCurrency] nvarchar(10) NOT NULL,
                      [Rate] decimal(18,6) NOT NULL,
                      [RateDate] datetime2 NOT NULL DEFAULT GETUTCDATE(),
                      [Source] nvarchar(40) NOT NULL DEFAULT 'CNB_ECB_Seed',
                      [UpdatedBy] nvarchar(255) NOT NULL DEFAULT 'System',
                      [UpdatedAtUtc] datetime2 NOT NULL DEFAULT GETUTCDATE()
                  );
                  IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_FxRateSnapshots_Pair_Date' AND object_id = OBJECT_ID('FxRateSnapshots'))
                      CREATE UNIQUE INDEX [IX_FxRateSnapshots_Pair_Date] ON [FxRateSnapshots] ([BaseCurrency], [QuoteCurrency], [RateDate]);",
                // Sprint 13: Non-Destructive What-If Cash-Flow Scenarios (#150)
                @"IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'CashFlowScenarios')
                  CREATE TABLE [CashFlowScenarios] (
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
                  );",
                // Sprint 15: RateHawk Hard-Booking Telemetry on TourServices (#63, #158)
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'ExternalBookingReference' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [ExternalBookingReference] nvarchar(120) NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'PartnerOrderId' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [PartnerOrderId] nvarchar(120) NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'RateHawkStatus' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [RateHawkStatus] nvarchar(40) NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'FreeCancellationDeadlineUtc' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [FreeCancellationDeadlineUtc] datetime2 NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'VoucherUrl' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [VoucherUrl] nvarchar(500) NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'LinkedApMilestoneId' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [LinkedApMilestoneId] int NULL;",
                @"IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'IsHardBooked' AND Object_ID = Object_ID(N'TourServices'))
                  ALTER TABLE [TourServices] ADD [IsHardBooked] bit NOT NULL DEFAULT 0;"
        };

        if (app.Environment.IsDevelopment())
        {
            patches.AddRange(new string[]
            {
                @"UPDATE [Tours] SET [Pax] = 44, [Adults] = 44 WHERE [Id] = 6128 AND ([Pax] IS NULL OR [Pax] = 0);",
                @"UPDATE [AuditLogs] SET [EntityId] = '6114', [Summary] = 'Updated Tour TestTour1 status to Confirmed', [UserId] = 3 WHERE [Id] = 1 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6115', [Summary] = 'Updated Tour TestTour2 status to Confirmed', [UserId] = 3 WHERE [Id] = 2 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6116', [Summary] = 'Updated Tour TestTour3 status to Confirmed', [UserId] = 3 WHERE [Id] = 3 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6117', [Summary] = 'Updated Tour TestTour4 status to Confirmed', [UserId] = 3 WHERE [Id] = 4 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6118', [Summary] = 'Updated Tour TestTour5 status to Confirmed', [UserId] = 3 WHERE [Id] = 5 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6119', [Summary] = 'Updated Tour TestTour6 status to Confirmed', [UserId] = 3 WHERE [Id] = 6 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6120', [Summary] = 'Updated Tour TestTour7 status to Confirmed', [UserId] = 3 WHERE [Id] = 7 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6121', [Summary] = 'Updated Tour TestTour8 status to Confirmed', [UserId] = 3 WHERE [Id] = 8 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6122', [Summary] = 'Updated Tour TestTour9 status to Confirmed', [UserId] = 9 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6123', [Summary] = 'Updated Tour TestTour10 status to Confirmed', [UserId] = 3 WHERE [Id] = 10 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6124', [Summary] = 'Updated Tour TestTour11 status to Confirmed', [UserId] = 3 WHERE [Id] = 11 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6125', [Summary] = 'Updated Tour TestTour12 status to Confirmed', [UserId] = 3 WHERE [Id] = 12 AND [EntityId] = '1';",
                @"UPDATE [AuditLogs] SET [EntityId] = '6128', [Summary] = 'Updated Tour ABCDTEST status to Confirmed', [UserId] = 3 WHERE [Id] = 13 AND [EntityId] = '1';",
                @"IF EXISTS (SELECT 1 FROM [Projects] WHERE [Id] = 6101 AND [ProjectCode] = 'TEST-20260829') AND NOT EXISTS (SELECT 1 FROM [AuditLogs] WHERE [EntityName] = 'Project' AND [EntityId] = '6101' AND [Action] = 'UPDATE')
                    INSERT INTO [AuditLogs] ([UserId], [UserName], [UserEmail], [UserRole], [Action], [EntityName], [EntityId], [Summary], [OldValuesJson], [NewValuesJson], [Timestamp])
                    VALUES (2, 'G. Ersen Çelebi', 'gersencelebi@gmail.com', 'Administrator', 'UPDATE', 'Project', '6101', 'Updated project TEST-20260829 status to Planning', '{\""ProjectStatusId\"":1}', '{\""ProjectStatusId\"":2,\""ApproxBudget\"":45000}', '2026-08-20 14:10:00');",
                @"IF NOT EXISTS (SELECT * FROM Guides WHERE Name LIKE '%Mehmet Y%')
                      INSERT INTO Guides (Name, Language, PhoneNumber, DailyRate) VALUES ('Mehmet Yılmaz', 'Turkish, English', '+905320000001', 120.00);
                  IF EXISTS (SELECT * FROM Tours WHERE Id = 6128) AND NOT EXISTS (SELECT * FROM TourServices WHERE TourId = 6128 AND ServiceCategoryId = 4)
                  BEGIN
                      DECLARE @GuideId INT = (SELECT TOP 1 Id FROM Guides WHERE Name LIKE '%Mehmet Y%' ORDER BY Id);
                      INSERT INTO TourServices (TourId, ServiceCategoryId, GuideId, Description, Quantity, UnitPrice, TotalAmount, IsRevenue)
                      VALUES (6128, 4, @GuideId, 'Guide: Mehmet Yılmaz', 7, 120.00, 840.00, 0);
                  END;
                  IF EXISTS (SELECT * FROM Tours WHERE Id = 6128) AND NOT EXISTS (SELECT * FROM Passengers WHERE TourId = 6128)
                  BEGIN
                      INSERT INTO Passengers (TourId, FirstName, LastName, RoomType, RoomNumber, PaxType, Gender, Pax, NationalId, PassportNo, PassportType, VisaNo, Phone, Address) VALUES
                      (6128, 'Ahmet', 'Yıldız', 'Double', 201, 'Adult', 'Male', 1, '11111111101', 'U12345678', 'Regular', '', '+905321110001', 'Istanbul'),
                      (6128, 'Fatma', 'Yıldız', 'Double', 201, 'Adult', 'Female', 1, '11111111102', 'U12345679', 'Regular', '', '+905321110002', 'Istanbul'),
                      (6128, 'Can', 'Demir', 'Single', 104, 'Adult', 'Male', 1, '11111111103', 'U12345680', 'Regular', '', '+905321110003', 'Ankara'),
                      (6128, 'Elif', 'Demir', 'Triple', 302, 'Children', 'Female', 1, '11111111104', 'U12345681', 'Regular', '', '+905321110004', 'Ankara'),
                      (6128, 'Burak', 'Kaya', 'Double', 205, 'Adult', 'Male', 1, '11111111105', 'U12345682', 'Regular', '', '+905321110005', 'Izmir'),
                      (6128, 'Selin', 'Kaya', 'Double', 205, 'Adult', 'Female', 1, '11111111106', 'U12345683', 'Regular', '', '+905321110006', 'Izmir'),
                      (6128, 'Hasan', 'Arslan', 'Double', 112, 'Adult', 'Male', 1, '11111111107', 'U12345684', 'Regular', '', '+905321110007', 'Bursa'),
                      (6128, 'Merve', 'Çelik', 'Single', 115, 'Adult', 'Female', 1, '11111111108', 'U12345685', 'Regular', '', '+905321110008', 'Antalya'),
                      (6128, 'Oğuz', 'Şen', 'Double', 310, 'Adult', 'Male', 1, '11111111109', 'U12345686', 'Regular', '', '+905321110009', 'Adana'),
                      (6128, 'Zeynep', 'Şen', 'Double', 310, 'Adult', 'Female', 1, '11111111110', 'U12345687', 'Regular', '', '+905321110010', 'Adana');
                      UPDATE Tours SET Pax = 10, Adults = 9, Children = 1, GuideCommission = 10.00 WHERE Id = 6128;
                  END;"
            });
        }

        // Sprint 16 (#161/#162/#164/#165): Additive schema for Encrypted Vault & Route Guide Daily Plans (all environments)
        patches.Add(@"
                IF OBJECT_ID('dbo.IntegrationProviderSettings', 'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[IntegrationProviderSettings] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [ProviderKey] NVARCHAR(64) NOT NULL,
                        [ActiveProvider] NVARCHAR(64) NOT NULL DEFAULT 'DATAFORSEO_GOOGLE_HOTELS',
                        [BaseUrl] NVARCHAR(300) NOT NULL DEFAULT 'https://api.dataforseo.com',
                        [ApiLogin] NVARCHAR(200) NULL,
                        [EncryptedApiSecret] NVARCHAR(2000) NULL,
                        [SecretMask] NVARCHAR(64) NULL,
                        [DefaultCurrency] NVARCHAR(10) NOT NULL DEFAULT 'EUR',
                        [DefaultLanguage] NVARCHAR(10) NOT NULL DEFAULT 'en',
                        [CacheTtlHours] INT NOT NULL DEFAULT 24,
                        [LastAccountBalanceUsd] DECIMAL(18,4) NULL,
                        [LastTestedAtUtc] DATETIME2 NULL,
                        [LastTestStatus] NVARCHAR(500) NULL,
                        [UpdatedAtUtc] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        [UpdatedBy] NVARCHAR(200) NOT NULL DEFAULT 'System'
                    );
                    CREATE UNIQUE INDEX [IX_IntegrationProviderSettings_ProviderKey] ON [dbo].[IntegrationProviderSettings]([ProviderKey]);
                END;
                IF OBJECT_ID('dbo.RoutePlanTemplates', 'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[RoutePlanTemplates] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [RouteCode] NVARCHAR(50) NOT NULL,
                        [OriginIata] NVARCHAR(10) NOT NULL,
                        [DestinationIata] NVARCHAR(10) NOT NULL,
                        [Title] NVARCHAR(250) NOT NULL,
                        [SeasonYear] INT NOT NULL DEFAULT 2027,
                        [Nights] INT NOT NULL DEFAULT 0,
                        [Days] INT NOT NULL DEFAULT 1,
                        [MainCorridor] NVARCHAR(400) NOT NULL DEFAULT '',
                        [VariantKey] NVARCHAR(80) NOT NULL DEFAULT '',
                        [SourceDocumentName] NVARCHAR(250) NOT NULL DEFAULT '',
                        [DaysJson] NVARCHAR(MAX) NOT NULL DEFAULT '[]',
                        [CreatedAtUtc] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        [UpdatedAtUtc] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                    );
                END;
                IF OBJECT_ID('dbo.TourDailyPlans', 'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[TourDailyPlans] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [TourId] INT NOT NULL,
                        [DayNumber] INT NOT NULL,
                        [PlanDate] DATETIME2 NOT NULL,
                        [RouteSegment] NVARCHAR(250) NOT NULL,
                        [FromCity] NVARCHAR(120) NOT NULL DEFAULT '',
                        [ToCity] NVARCHAR(120) NOT NULL DEFAULT '',
                        [OvernightCity] NVARCHAR(120) NOT NULL DEFAULT '',
                        [ProgramContent] NVARCHAR(MAX) NOT NULL DEFAULT '',
                        [ActivityType] NVARCHAR(60) NOT NULL DEFAULT 'Transfer & Sightseeing',
                        [SourceTemplateId] INT NULL,
                        [MatchMode] NVARCHAR(40) NOT NULL DEFAULT 'Exact',
                        [IsManuallyEdited] BIT NOT NULL DEFAULT 0,
                        [UpdatedAtUtc] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        [UpdatedBy] NVARCHAR(200) NOT NULL DEFAULT 'System',
                        CONSTRAINT [FK_TourDailyPlans_Tours_TourId] FOREIGN KEY ([TourId]) REFERENCES [dbo].[Tours]([Id]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_TourDailyPlans_TourId_DayNumber] ON [dbo].[TourDailyPlans]([TourId], [DayNumber]);
                END;
            ");

        foreach (var sql in patches)
        {
            try
            {
                // Escape literal curly braces (e.g. DEFAULT '{}') so EF Core ExecuteSqlRaw never treats them as string.Format placeholders
                db.Database.ExecuteSqlRaw(sql.Replace("{", "{{").Replace("}", "}}"));
            }
            catch (Exception ex)
            {
                Console.WriteLine("Patch statement exception ignored: " + ex.Message);
            }
        }

        // Sprint M1: Backfill TenantId=1 & seed Tenant #001 (Uno DMC Czechia) + UnoClassicCompatibilityPreset v1
        // MUST run AFTER legacy SQL patches and BEFORE the first EF Core Global-Query-Filtered DbSet query.
        try
        {
            var startupTenantCtx = dbScope.ServiceProvider.GetRequiredService<ITenantContext>();
            var cutoverLogger = dbScope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("TenantCutover");
            MyDmc.Api.Data.Bootstrap.UnoTenant001CutoverSeeder
                .BackfillAndSeedAsync(db, startupTenantCtx, app.Environment.ContentRootPath, cutoverLogger, CancellationToken.None, app.Configuration)
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Tenant #001 cutover seeder warning: " + ex.Message);
        }

        // Sprint M10 (#65): Idempotent canonical Demo DMC tenant seeder in its own DI scope (enabled in Development, disabled in Production)
        var seedDemoOnStartup = app.Configuration.GetValue<bool?>("FeatureFlags:SeedDemoTenantOnStartup") ?? app.Environment.IsDevelopment();
        if (seedDemoOnStartup)
        {
            try
            {
                using var demoScope = app.Services.CreateScope();
                var demoDb = demoScope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
                var demoTenantCtx = demoScope.ServiceProvider.GetRequiredService<ITenantContext>();
                var demoOnboarding = demoScope.ServiceProvider.GetRequiredService<MyDmc.Api.Services.Platform.ITenantOnboardingOrchestrator>();
                var demoVectors = demoScope.ServiceProvider.GetRequiredService<MyDmc.Api.Services.Ai.ITenantVectorIndexService>();
                var demoLogger = demoScope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DemoTenantSeeder");
                MyDmc.Api.Data.Bootstrap.DemoTenantSeeder
                    .SeedCanonicalDemoTenantAsync(demoDb, demoTenantCtx, demoOnboarding, demoVectors, app.Environment.ContentRootPath, app.Configuration, demoLogger)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Demo DMC startup seeder warning: " + ex.Message);
            }
        }

        // Seed Unified 18-Flag Catalog idempotently (12 Release29112026 flags default true + 6 Modernization flags)
        try
        {
            var existingFlags = db.FeatureFlags.ToList();
            var existingFlagKeys = existingFlags
                .Select(f => f.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            bool anyChanged = false;
            foreach (var existing in existingFlags)
            {
                var def = FeatureFlagKeys.FindDefinition(existing.Key);
                if (def != null && !string.Equals(existing.Category, def.Category, StringComparison.OrdinalIgnoreCase))
                {
                    existing.Category = def.Category;
                    anyChanged = true;
                }
            }

            foreach (var def in FeatureFlagKeys.FullCatalogDefinitions)
            {
                if (!existingFlagKeys.Contains(def.Key))
                {
                    bool defaultEnabled = builder.Configuration.GetValue<bool?>($"FeatureFlags:{def.Key}")
                        ?? def.DefaultEnabled;

                    db.FeatureFlags.Add(new MyDmc.Api.Models.FeatureFlag
                    {
                        Key = def.Key,
                        DisplayName = def.DisplayName,
                        Description = def.Description,
                        IssueNumber = def.IssueNumber,
                        Layer = def.Layer,
                        Category = def.Category,
                        IsEnabled = defaultEnabled,
                        UpdatedAt = DateTime.UtcNow,
                        UpdatedBy = "System Seed"
                    });
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                db.SaveChanges();
            }

            FeatureFlagService.InvalidateCache();
        }
        catch (Exception ex)
        {
            Console.WriteLine("FeatureFlags startup seed warning: " + ex.Message);
        }

        // Synchronize AI Bot Knowledge Base (AiKnowledgeItems) with the 495-item local baseline snapshot
        try
        {
            var kbSeedCandidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "KB", "ai_knowledge_local_sync_495.json"),
                Path.Combine(AppContext.BaseDirectory, "wwwroot", "KB", "ai_knowledge_local_sync_495.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "KB", "ai_knowledge_local_sync_495.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "Publish", "261026", "ai_knowledge_local_sync_495.json")
            };

            var kbSeedPath = kbSeedCandidates.FirstOrDefault(File.Exists);
            if (!string.IsNullOrEmpty(kbSeedPath))
            {
                var currentKbCount = db.AiKnowledgeItems.Count();
                var forceResetKb = builder.Configuration.GetValue<bool>("ForceResetAiKnowledgeOnStartup", false);
                if (currentKbCount < 515 || forceResetKb)
                {
                    var jsonContent = File.ReadAllText(kbSeedPath, System.Text.Encoding.UTF8);
                    var seedItems = System.Text.Json.JsonSerializer.Deserialize<List<MyDmc.Api.Models.AiKnowledgeItem>>(
                        jsonContent,
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                    if (seedItems != null && seedItems.Count >= 495)
                    {
                        var strategy = db.Database.CreateExecutionStrategy();
                        strategy.Execute(() =>
                        {
                            using var tx = db.Database.BeginTransaction();
                            db.Database.ExecuteSqlRaw("DELETE FROM [AiKnowledgeItems];");
                            foreach (var item in seedItems)
                            {
                                item.Id = 0; // Let SQL Server assign clean identity or insert all 495 records
                                db.AiKnowledgeItems.Add(item);
                            }
                            db.SaveChanges();
                            tx.Commit();
                        });
                        Console.WriteLine($"Synchronized AiKnowledgeItems table with local baseline ({seedItems.Count} items).");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("AiKnowledgeItems baseline sync warning: " + ex.Message);
        }

        // Seed 60-Item Cash Flow & Treasury RAG KB (#155 - @01-AI_team)
        try
        {
            int addedCfKb = MyDmc.Api.Services.CashFlowCopilot.CashFlowCopilotService.EnsureCashFlowKnowledgeItemsAsync(db).GetAwaiter().GetResult();
            if (addedCfKb > 0)
            {
                Console.WriteLine($"Seeded {addedCfKb} CashFlowTreasury RAG knowledge items.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("CashFlowTreasury KB seed warning: " + ex.Message);
        }

        // Provision Guide Accounts: GuideErsen and all guides as "Guide" & first name, password Guide123
        try
        {
            var guides = db.Guides.ToList();
            var existingUsers = db.Users.ToList();

            // 1. Ensure testGuide GuideErsen account exists
            var ersenGuide = guides.FirstOrDefault(g => g.Name.IndexOf("Ersen", StringComparison.OrdinalIgnoreCase) >= 0);
            var ersenUser = existingUsers.FirstOrDefault(u => 
                u.Email.Equals("guideersen@uno-dmc.cz", StringComparison.OrdinalIgnoreCase) || 
                u.Email.Equals("guideersen", StringComparison.OrdinalIgnoreCase));
            
            if (ersenUser == null)
            {
                var newErsen = new MyDmc.Api.Models.User
                {
                    Email = "guideersen@uno-dmc.cz",
                    Password = "Guide123",
                    Name = "Guide Ersen",
                    Role = "Guide",
                    GuideId = ersenGuide?.Id,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
                db.Users.Add(newErsen);
                existingUsers.Add(newErsen);
            }
            else
            {
                if (ersenGuide != null && !ersenUser.GuideId.HasValue)
                {
                    ersenUser.GuideId = ersenGuide.Id;
                }
            }

            // 2. Loop through all guides in database
            foreach (var guide in guides)
            {
                string raw = guide.Name?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(raw)) continue;

                string firstName = raw;
                if (raw.StartsWith("Guide ", StringComparison.OrdinalIgnoreCase))
                {
                    firstName = raw.Substring(6).Trim();
                }
                else
                {
                    var tokens = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length > 0) firstName = tokens[0];
                }

                var cleanFirst = new string(firstName.Where(char.IsLetterOrDigit).ToArray());
                if (string.IsNullOrEmpty(cleanFirst)) continue;

                string username = "Guide" + cleanFirst;
                string email = username.ToLower() + "@uno-dmc.cz";

                var userMatch = existingUsers.FirstOrDefault(u => 
                    u.Email.Equals(email, StringComparison.OrdinalIgnoreCase) ||
                    u.Email.Equals(username, StringComparison.OrdinalIgnoreCase) ||
                    (u.GuideId.HasValue && u.GuideId.Value == guide.Id));

                if (userMatch == null)
                {
                    var newGuideUser = new MyDmc.Api.Models.User
                    {
                        Email = email,
                        Password = "Guide123",
                        Name = $"Guide {cleanFirst}",
                        Role = "Guide",
                        GuideId = guide.Id,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    };
                    db.Users.Add(newGuideUser);
                    existingUsers.Add(newGuideUser);
                }
                else
                {
                    if (!userMatch.GuideId.HasValue)
                    {
                        userMatch.GuideId = guide.Id;
                    }
                }
            }

            db.SaveChanges();
            Console.WriteLine($"Successfully provisioned Guide accounts for {guides.Count} guides with role 'Guide' and password 'Guide123'.");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Guide user provisioning error: " + ex.Message);
        }

        // Seed Multi-Role RBAC Permissions (Accountant, Manager, TourAdmin, Guide) & dev Accountant account (Sprints 09-10 — Issues #48, #138, #144)
        try
        {
            var defaultRoleScreens = new (string Role, string Screen, bool View, bool Entry, bool Update, bool Delete)[]
            {
                ("Accountant", "Dashboard", true, false, false, false),
                ("Accountant", "Projects", true, true, true, false),
                ("Accountant", "Tours", true, true, true, false),
                ("Accountant", "Finance & Treasury", true, true, true, false),
                ("Accountant", "Invoices", true, true, true, false),
                ("Accountant", "Reports", true, true, true, false),
                ("Accountant", "OPEX & Overhead", true, true, true, false),
                ("Accountant", "Payroll Detail", true, true, true, false),
                ("Accountant", "Master Data", true, false, true, false),
                ("Manager", "Dashboard", true, false, false, false),
                ("Manager", "Projects", true, true, true, false),
                ("Manager", "Tours", true, true, true, false),
                ("Manager", "Finance & Treasury", true, false, false, false),
                ("Manager", "Invoices", true, true, true, false),
                ("Manager", "Reports", true, false, false, false),
                ("Manager", "OPEX & Overhead", true, true, true, false),
                ("Manager", "Payroll Detail", false, false, false, false),
                ("Manager", "Master Data", true, true, true, false),
                ("TourAdmin", "Dashboard", true, false, false, false),
                ("TourAdmin", "Projects", true, true, true, false),
                ("TourAdmin", "Tours", true, true, true, false),
                ("TourAdmin", "Finance & Treasury", false, false, false, false),
                ("TourAdmin", "Invoices", true, false, false, false),
                ("TourAdmin", "Reports", false, false, false, false),
                ("TourAdmin", "OPEX & Overhead", false, false, false, false),
                ("TourAdmin", "Payroll Detail", false, false, false, false),
                ("Guide", "Dashboard", false, false, false, false),
                ("Guide", "Tours", true, true, true, false),
                ("Guide", "Finance & Treasury", false, false, false, false),
                ("Guide", "OPEX & Overhead", false, false, false, false),
                ("Guide", "Payroll Detail", false, false, false, false)
            };
            bool rpChanged = false;
            foreach (var (rName, scr, v, e, u, d) in defaultRoleScreens)
            {
                if (!db.RolePermissions.Any(rp => rp.RoleName == rName && rp.ScreenKey == scr))
                {
                    db.RolePermissions.Add(new MyDmc.Api.Models.RolePermission
                    {
                        RoleName = rName,
                        ScreenKey = scr,
                        CanView = v,
                        CanEntry = e,
                        CanUpdate = u,
                        CanDelete = d
                    });
                    rpChanged = true;
                }
            }
            if (app.Environment.IsDevelopment() && !db.Users.Any(u => u.Email.ToLower() == "accountant@uno-dmc.cz"))
            {
                db.Users.Add(new MyDmc.Api.Models.User
                {
                    Email = "accountant@uno-dmc.cz",
                    Password = "FenerliAccountant@1907",
                    Name = "Petra Nováková (Accountant)",
                    Role = "Accountant",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
                rpChanged = true;
            }
            if (rpChanged) db.SaveChanges();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Accountant RBAC seed warning: " + ex.Message);
        }

        // Seed dynamic Excel schema taxonomy (TR, EN, DE, CZ tags and canonical field definitions)
        try
        {
            var schemaResolver = app.Services.GetRequiredService<IExcelSchemaResolverService>();
            schemaResolver.EnsureTaxonomySeededAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Excel field taxonomy startup seed warning: " + ex.Message);
        }
    }
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    try
    {
        var context = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
        var tenantCtx = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var cutoverLogger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("TenantCutover");
        using var _bypass = tenantCtx.BeginSuperAdminBypassScope("startup-rls");
        MyDmc.Api.Data.Tenancy.OpportunisticRlsBootstrapper
            .ApplyAsync(context, app.Configuration, cutoverLogger)
            .GetAwaiter()
            .GetResult();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Opportunistic RLS bootstrap failed during startup.");
    }
}

// Configure the HTTP request pipeline.
app.UseCors("AllowAll");

var options = new RewriteOptions()
    // Next.js 16 App Router RSC segment payloads (.txt)
    .AddRewrite(@"^guide/tours/([^/]+)/__next\.guide/tours/\$d\$tourId/__PAGE__\.txt$", "guide/tours/1/__next.guide/tours/$d$tourId/__PAGE__.txt", skipRemainingRules: true)
    .AddRewrite(@"^guide/tours/([^/]+)/__next\.guide/tours/\$d\$tourId\.txt$", "guide/tours/1/__next.guide/tours/$d$tourId.txt", skipRemainingRules: true)
    .AddRewrite(@"^guide/tours/([^/]+)/(__next\..*\.txt)$", "guide/tours/1/$2", skipRemainingRules: true)
    .AddRewrite(@"^guide/tours/([^/]+)\.txt$", "guide/tours/1.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours/\$d\$tourId/__PAGE__\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours/$d$tourId/__PAGE__.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours/\$d\$tourId\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours/$d$tourId.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id\.txt$", "projects/1/tours/1/__next.projects/$d$id.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/(__next\..*\.txt)$", "projects/1/tours/1/$3", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)\.txt$", "projects/1/tours/1.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/__next\.projects/\$d\$id/__PAGE__\.txt$", "projects/1/__next.projects/$d$id/__PAGE__.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/__next\.projects/\$d\$id\.txt$", "projects/1/__next.projects/$d$id.txt", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/(__next\..*\.txt)$", "projects/1/$2", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)\.txt$", "projects/1.txt", skipRemainingRules: true)
    // Legacy Next.js RSC Data requests
    .AddRewrite(@"^_next/data/(.*)/guide/tours/([^/]+)\.txt$", "_next/data/$1/guide/tours/1.txt", skipRemainingRules: true)
    .AddRewrite(@"^_next/data/(.*)/projects/([^/]+)/tours/([^/]+)\.txt$", "_next/data/$1/projects/1/tours/1.txt", skipRemainingRules: true)
    .AddRewrite(@"^_next/data/(.*)/projects/([^/]+)\.txt$", "_next/data/$1/projects/1.txt", skipRemainingRules: true)
    // Initial HTML page loads
    .AddRewrite(@"^platform/login\.txt$", "login.txt", skipRemainingRules: true)
    .AddRewrite(@"^platform/login/?$", "login.html", skipRemainingRules: true)
    .AddRewrite(@"^(?!api(?:/|$)|_next(?:/|$)|platform(?:/|$)|login(?:/|$)|dashboard(?:/|$)|projects(?:/|$)|tours(?:/|$)|tour-calendar(?:/|$)|master-data(?:/|$)|finance(?:/|$)|bookings(?:/|$)|settings(?:/|$)|my-dashboard(?:/|$)|reports(?:/|$)|audit-logs(?:/|$)|guide(?:/|$)|favicon\.ico$|mydmc-logo\.svg$|logo\.png$)([a-zA-Z0-9\-_]+)/login\.txt$", "login.txt", skipRemainingRules: true)
    .AddRewrite(@"^(?!api(?:/|$)|_next(?:/|$)|platform(?:/|$)|login(?:/|$)|dashboard(?:/|$)|projects(?:/|$)|tours(?:/|$)|tour-calendar(?:/|$)|master-data(?:/|$)|finance(?:/|$)|bookings(?:/|$)|settings(?:/|$)|my-dashboard(?:/|$)|reports(?:/|$)|audit-logs(?:/|$)|guide(?:/|$)|favicon\.ico$|mydmc-logo\.svg$|logo\.png$)([a-zA-Z0-9\-_]+)/login/?$", "login.html", skipRemainingRules: true)
    .AddRewrite(@"^(?!api(?:/|$)|_next(?:/|$)|platform(?:/|$)|login(?:/|$)|dashboard(?:/|$)|projects(?:/|$)|tours(?:/|$)|tour-calendar(?:/|$)|master-data(?:/|$)|finance(?:/|$)|bookings(?:/|$)|settings(?:/|$)|my-dashboard(?:/|$)|reports(?:/|$)|audit-logs(?:/|$)|guide(?:/|$)|favicon\.ico$|mydmc-logo\.svg$|logo\.png$)([a-zA-Z0-9\-_]+)/(welcome|landing)\.txt$", "index.txt", skipRemainingRules: true)
    .AddRewrite(@"^(?!api(?:/|$)|_next(?:/|$)|platform(?:/|$)|login(?:/|$)|dashboard(?:/|$)|projects(?:/|$)|tours(?:/|$)|tour-calendar(?:/|$)|master-data(?:/|$)|finance(?:/|$)|bookings(?:/|$)|settings(?:/|$)|my-dashboard(?:/|$)|reports(?:/|$)|audit-logs(?:/|$)|guide(?:/|$)|favicon\.ico$|mydmc-logo\.svg$|logo\.png$)([a-zA-Z0-9\-_]+)/(welcome|landing)/?$", "index.html", skipRemainingRules: true)
    .AddRewrite(@"^login/?$", "login.html", skipRemainingRules: true)
    .AddRewrite(@"^dashboard/?$", "dashboard.html", skipRemainingRules: true)
    .AddRewrite(@"^dashboard/executive/?$", "dashboard/executive.html", skipRemainingRules: true)
    .AddRewrite(@"^guide/tours/([^/]+)/?$", "guide/tours/1.html", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/?$", "projects/1/tours/1.html", skipRemainingRules: true)
    .AddRewrite(@"^projects/([^/]+)/?$", "projects/1.html", skipRemainingRules: true)
    .AddRewrite(@"^master-data/?$", "master-data.html", skipRemainingRules: true)
    .AddRewrite(@"^tour-calendar/?$", "tour-calendar.html", skipRemainingRules: true)
    .AddRewrite(@"^tours/?$", "tours.html", skipRemainingRules: true)
    .AddRewrite(@"^projects/?$", "projects.html", skipRemainingRules: true)
    .AddRewrite(@"^finance/?$", "finance.html", skipRemainingRules: true)
    .AddRewrite(@"^bookings/?$", "bookings.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/?$", "settings.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/organization/?$", "settings/organization.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/plan-and-permissions/?$", "settings/plan-and-permissions.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/service-maps/?$", "settings/service-maps.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/metadata/?$", "settings/metadata.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/workflows/?$", "settings/workflows.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/dashboards/?$", "settings/dashboards.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/ai-workspace/?$", "settings/ai-workspace.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/ai-overlays/?$", "settings/ai-overlays.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/tour-tasks/?$", "settings/tour-tasks.html", skipRemainingRules: true)
    .AddRewrite(@"^settings/billing/?$", "settings/billing.html", skipRemainingRules: true)
    .AddRewrite(@"^my-dashboard/?$", "my-dashboard.html", skipRemainingRules: true)
    .AddRewrite(@"^platform/tenants/?$", "platform/tenants.html", skipRemainingRules: true)
    .AddRewrite(@"^platform/feature-matrix/?$", "platform/feature-matrix.html", skipRemainingRules: true)
    .AddRewrite(@"^reports/?$", "reports.html", skipRemainingRules: true)
    .AddRewrite(@"^audit-logs/?$", "audit-logs.html", skipRemainingRules: true);
app.UseRewriter(options);

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseMiddleware<MyDmc.Api.Middleware.TenantResolutionMiddleware>();
app.UseMiddleware<MyDmcApiAuthMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapOpenApi();
app.MapFallbackToFile("index.html");
app.MapGet("/api/health", async (MyDmcDbContext db, ITenantContext tenantCtx, MyDmc.Api.Services.Integrations.ItineraryHotelProviderSettingsService vault, IFeatureFlagService flags, CancellationToken ct) =>
{
    try
    {
        bool dbOk = await db.Database.CanConnectAsync(ct);
        if (!dbOk)
        {
            return Results.Json(new { status = "Unhealthy", database = "Disconnected", timestampUtc = DateTime.UtcNow }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        var activeCfg = await vault.GetMaskedAsync(ct);
        int flagCount = await db.FeatureFlags.CountAsync(ct);
        var rls = MyDmc.Api.Data.Tenancy.OpportunisticRlsBootstrapper.LastResult;
        return Results.Ok(new
        {
            status = "Healthy",
            database = "Connected",
            tenantId = tenantCtx.TenantId,
            tenantSlug = tenantCtx.TenantSlug,
            rlsMode = rls.Mode,
            isolationRingsActive = rls.Active ? "Rings1To4" : "Rings1To3",
            featureFlagsCount = flagCount,
            activeHotelProvider = activeCfg.ActiveProvider,
            timestampUtc = DateTime.UtcNow
        });
    }
    catch (Exception ex)
    {
        return Results.Json(new { status = "Unhealthy", database = "Error", error = ex.Message, timestampUtc = DateTime.UtcNow }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});
app.MapGet("/api/debug-env", (HttpContext httpContext, IWebHostEnvironment env) =>
{
    var role = httpContext.Request.Headers[MyDmcGatewayHeaders.UserRole].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(role))
    {
        return Results.Json(new { error = "Unauthorized: Authentication required." }, statusCode: StatusCodes.Status401Unauthorized);
    }
    if (!string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
    {
        return Results.Json(new { error = "Forbidden: Administrator role required for diagnostics endpoint." }, statusCode: StatusCodes.Status403Forbidden);
    }

    return Results.Ok(new
    {
        ContentRoot = env.ContentRootPath,
        WebRoot = env.WebRootPath,
        WebRootExists = System.IO.Directory.Exists(env.WebRootPath ?? ""),
        WebRootFiles = System.IO.Directory.Exists(env.WebRootPath ?? "") ? System.IO.Directory.GetFiles(env.WebRootPath) : new string[0],
        WebRootDirectories = System.IO.Directory.Exists(env.WebRootPath ?? "") ? System.IO.Directory.GetDirectories(env.WebRootPath) : new string[0],
        CurrentDirectory = System.IO.Directory.GetCurrentDirectory(),
        BaseDirectory = AppContext.BaseDirectory
    });
});

app.Run();
