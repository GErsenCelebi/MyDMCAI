using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Rewrite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MyDmc.Common.Security;
using MyDmc.Gateway.Extensions;
using MyDmc.Gateway.Middleware;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.DomainEvents;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.ItineraryCopilot;
using Xunit;

namespace MyDmc.Api.Tests
{
    public class ModernizationTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"UnoModTest_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(options);
        }

        private static IConfiguration CreateTestConfiguration(Dictionary<string, string?>? overrides = null)
        {
            var dict = new Dictionary<string, string?>
            {
                ["Auth:SecretKey"] = MyDmcGatewayHeaders.DefaultSigningSecret,
                ["Gateway:ClusterSecret"] = MyDmcGatewayHeaders.DefaultClusterSecret,
                ["FeatureFlags:Fix72_CanonicalBaseFeeSync"] = "true",
                ["FeatureFlags:Fix75_StructuredServicePaxAndGuards"] = "true",
                ["FeatureFlags:Fix78_HotelStaffDatesAndCalendarDedup"] = "true",
                ["FeatureFlags:AiCopilotV2Engine"] = "true",
                ["FeatureFlags:RateHawkLiveHardBooking"] = "false",
                ["FeatureFlags:PohodaMServerDirectSync"] = "false"
            };
            if (overrides != null)
            {
                foreach (var kv in overrides) dict[kv.Key] = kv.Value;
            }
            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        private static async Task SeedAll18FeatureFlagsAsync(MyDmcDbContext db)
        {
            foreach (var def in FeatureFlagKeys.AllDefinitions)
            {
                db.FeatureFlags.Add(new FeatureFlag
                {
                    Key = def.Key,
                    DisplayName = def.DisplayName,
                    Description = def.Description,
                    IssueNumber = def.IssueNumber,
                    Layer = def.Layer,
                    Category = def.Category,
                    IsEnabled = def.DefaultEnabled,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = "UnitTestSeed"
                });
            }
            await db.SaveChangesAsync();
            FeatureFlagService.InvalidateCache();
        }

        // =====================================================================
        // 1. MyDmcHmacTokenValidator, Anti-Spoof GatewayAuthMiddleware & MyDmcApiAuthMiddleware (#107, #108, #110)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public void TokenValidator_GeneratesAndValidatesWireCompatibleHmacTokenWithUtf8Name()
        {
            var config = CreateTestConfiguration();
            var validator = new MyDmcHmacTokenValidator(config);
            var legacyService = new TokenService(config, validator);

            var token = legacyService.GenerateToken(2, "gersencelebi@gmail.com", "G. Ersen Çelebi", "Administrator", null);
            Assert.Equal(2, token.Split('.').Length);

            var claims = validator.ValidateToken(token);
            Assert.NotNull(claims);
            Assert.Equal(2, claims!.UserId);
            Assert.Equal("gersencelebi@gmail.com", claims.Email);
            Assert.Equal("G. Ersen Çelebi", claims.Name);
            Assert.Equal("Administrator", claims.Role);
            Assert.Equal(MyDmcGatewayHeaders.DefaultTenantId, claims.TenantId);

            // Tampered signature must fail constant-time check
            Assert.Null(validator.ValidateToken(token + "x"));

            // Expired token must fail
            var expired = validator.GenerateToken(2, "a@b.cz", "Expired", "Guide", 5, lifetime: TimeSpan.FromSeconds(-10));
            Assert.Null(validator.ValidateToken(expired));

            // Cluster secret constant-time check
            Assert.True(validator.ValidateClusterSecret(MyDmcGatewayHeaders.DefaultClusterSecret));
            Assert.False(validator.ValidateClusterSecret("WrongClusterSecret!"));
        }

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task GatewayAuthMiddleware_StripsSpoofedHeaders_InjectsVerifiedIdentityAndClusterSecret()
        {
            var config = CreateTestConfiguration();
            var validator = new MyDmcHmacTokenValidator(config);
            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.EnvironmentName).Returns("Production");

            // Valid Guide token
            var guideToken = validator.GenerateToken(9, "guideersen@uno-dmc.cz", "G. Ersen Şöför", "Guide", guideId: 7);

            bool nextCalled = false;
            var middleware = new GatewayAuthMiddleware(_ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            }, NullLogger<GatewayAuthMiddleware>.Instance);

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Path = "/api/tours";
            httpContext.Request.Method = "GET";
            httpContext.Request.Headers["Authorization"] = $"Bearer {guideToken}";
            // Attempted client privilege escalation spoofing!
            httpContext.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";
            httpContext.Request.Headers[MyDmcGatewayHeaders.UserEmail] = "spoof@evil.com";
            httpContext.Request.Headers[MyDmcGatewayHeaders.GatewayKey] = "fake-key";

            var currentUser = new CurrentUserContext();
            await middleware.InvokeAsync(httpContext, validator, currentUser, envMock.Object);

            Assert.True(nextCalled);
            Assert.Equal("Guide", httpContext.Request.Headers[MyDmcGatewayHeaders.UserRole].ToString());
            Assert.Equal("guideersen@uno-dmc.cz", httpContext.Request.Headers[MyDmcGatewayHeaders.UserEmail].ToString());
            Assert.Equal("G. Ersen Şöför", Uri.UnescapeDataString(httpContext.Request.Headers[MyDmcGatewayHeaders.UserName].ToString()));
            Assert.Equal("7", httpContext.Request.Headers[MyDmcGatewayHeaders.UserGuideId].ToString());
            Assert.Equal(MyDmcGatewayHeaders.DefaultTenantId, httpContext.Request.Headers[MyDmcGatewayHeaders.TenantId].ToString());
            Assert.Equal(MyDmcGatewayHeaders.DefaultClusterSecret, httpContext.Request.Headers[MyDmcGatewayHeaders.GatewayKey].ToString());
            Assert.False(string.IsNullOrWhiteSpace(httpContext.Request.Headers[MyDmcGatewayHeaders.CorrelationId].ToString()));

            Assert.True(currentUser.IsGuide);
            Assert.False(currentUser.IsAdmin);
            Assert.Equal(7, currentUser.GuideId);
            Assert.Equal("G. Ersen Şöför", currentUser.UserName);
        }

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task GatewayAuthMiddleware_Enforces401Anonymous_403NonAdminDebugEnv_And404WeatherForecast()
        {
            var config = CreateTestConfiguration();
            var validator = new MyDmcHmacTokenValidator(config);
            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.EnvironmentName).Returns("Production");

            var middleware = new GatewayAuthMiddleware(_ => Task.CompletedTask, NullLogger<GatewayAuthMiddleware>.Instance);

            // 1. Anonymous request with spoofed X-User-Role -> 401
            var anonCtx = new DefaultHttpContext();
            anonCtx.Request.Path = "/api/debug-env";
            anonCtx.Request.Method = "GET";
            anonCtx.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";
            await middleware.InvokeAsync(anonCtx, validator, new CurrentUserContext(), envMock.Object);
            Assert.Equal(StatusCodes.Status401Unauthorized, anonCtx.Response.StatusCode);

            // 2. Manager token on /api/debug-env -> 403
            var mgrToken = validator.GenerateToken(4, "deniz.evren@uno-dmc.cz", "Deniz Evren", "Manager", null);
            var mgrCtx = new DefaultHttpContext();
            mgrCtx.Request.Path = "/api/debug-env";
            mgrCtx.Request.Method = "GET";
            mgrCtx.Request.Headers["X-Auth-Token"] = mgrToken;
            await middleware.InvokeAsync(mgrCtx, validator, new CurrentUserContext(), envMock.Object);
            Assert.Equal(StatusCodes.Status403Forbidden, mgrCtx.Response.StatusCode);

            // 3. Admin token on /api/debug-env -> passes through (200)
            var adminToken = validator.GenerateToken(2, "gersencelebi@gmail.com", "G. Ersen Çelebi", "Administrator", null);
            bool reachedNext = false;
            var passMiddleware = new GatewayAuthMiddleware(_ => { reachedNext = true; return Task.CompletedTask; }, NullLogger<GatewayAuthMiddleware>.Instance);
            var adminCtx = new DefaultHttpContext();
            adminCtx.Request.Path = "/api/debug-env";
            adminCtx.Request.Method = "GET";
            adminCtx.Request.Headers["Authorization"] = $"Bearer {adminToken}";
            await passMiddleware.InvokeAsync(adminCtx, validator, new CurrentUserContext(), envMock.Object);
            Assert.True(reachedNext);

            // 4. Deprecated /weatherforecast excluded (404)
            var wfCtx = new DefaultHttpContext();
            wfCtx.Request.Path = "/weatherforecast";
            wfCtx.Request.Method = "GET";
            await middleware.InvokeAsync(wfCtx, validator, new CurrentUserContext(), envMock.Object);
            Assert.Equal(StatusCodes.Status404NotFound, wfCtx.Response.StatusCode);

            // 5. Next.js 16 static rewrite rules registered cleanly (>= 30 rules covering all 14+ RSC/HTML routes)
            var rewriteOpts = new RewriteOptions().AddNextJs16StaticRewrites();
            Assert.True(rewriteOpts.Rules.Count >= 30);
        }

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task MyDmcApiAuthMiddleware_AcceptsTrustedGatewayClusterKeyAndBlocksSpoofedClusterKey()
        {
            var config = CreateTestConfiguration();
            var validator = new MyDmcHmacTokenValidator(config);
            var tokenService = new TokenService(config, validator);
            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.EnvironmentName).Returns("Production");

            bool reachedNext = false;
            var middleware = new MyDmcApiAuthMiddleware(_ =>
            {
                reachedNext = true;
                return Task.CompletedTask;
            }, NullLogger<MyDmcApiAuthMiddleware>.Instance);

            // 1. Valid trusted Gateway cluster key pass-through
            var gwCtx = new DefaultHttpContext();
            gwCtx.Request.Path = "/api/projects";
            gwCtx.Request.Method = "GET";
            gwCtx.Request.Headers[MyDmcGatewayHeaders.GatewayKey] = MyDmcGatewayHeaders.DefaultClusterSecret;
            gwCtx.Request.Headers[MyDmcGatewayHeaders.UserId] = "2";
            gwCtx.Request.Headers[MyDmcGatewayHeaders.UserEmail] = "gersencelebi@gmail.com";
            gwCtx.Request.Headers[MyDmcGatewayHeaders.UserName] = Uri.EscapeDataString("G. Ersen Çelebi");
            gwCtx.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";
            gwCtx.Request.Headers[MyDmcGatewayHeaders.TenantId] = "UNO-CENTRAL-01";

            var currentUser = new CurrentUserContext();
            await middleware.InvokeAsync(gwCtx, tokenService, envMock.Object, validator, currentUser);

            Assert.True(reachedNext);
            Assert.True(currentUser.IsAdmin);
            Assert.Equal("G. Ersen Çelebi", currentUser.UserName);
            Assert.Equal("gersencelebi@gmail.com", currentUser.Email);

            // 2. Spoofed wrong Gateway cluster key without token -> 401
            reachedNext = false;
            var badCtx = new DefaultHttpContext();
            badCtx.Request.Path = "/api/projects";
            badCtx.Request.Method = "GET";
            badCtx.Request.Headers[MyDmcGatewayHeaders.GatewayKey] = "INVALID_KEY";
            badCtx.Request.Headers[MyDmcGatewayHeaders.UserEmail] = "gersencelebi@gmail.com";
            badCtx.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";

            await middleware.InvokeAsync(badCtx, tokenService, envMock.Object, validator, new CurrentUserContext());
            Assert.False(reachedNext);
            Assert.Equal(StatusCodes.Status401Unauthorized, badCtx.Response.StatusCode);
        }

        // =====================================================================
        // 2. Unified 18-Flag SQL Feature Flag Engine (#109)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task FeatureFlags_Preserves12ProdFlagsDefaultContract_AndSupports18UnifiedFlagsWithRoleTenantScoping()
        {
            using var db = CreateInMemoryDb();
            await SeedAll18FeatureFlagsAsync(db);
            var config = CreateTestConfiguration();
            var flagService = new FeatureFlagService(db, config);

            var adminHttp = new DefaultHttpContext();
            adminHttp.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";
            adminHttp.Request.Headers[MyDmcGatewayHeaders.UserEmail] = "gersencelebi@gmail.com";
            adminHttp.Request.Headers[MyDmcGatewayHeaders.UserName] = Uri.EscapeDataString("G. Ersen Çelebi");
            adminHttp.Request.Headers[MyDmcGatewayHeaders.UserId] = "2";

            var controller = new FeatureFlagsController(flagService, db)
            {
                ControllerContext = new ControllerContext { HttpContext = adminHttp }
            };

            // 1. Default GET /api/featureflags preserves exact 12 Prod flags in items & flags (TC-API-16 parity!)
            var defaultRes = await controller.GetFeatureFlags(includeModernization: false) as OkObjectResult;
            Assert.NotNull(defaultRes);
            using (var doc = JsonDocument.Parse(JsonSerializer.Serialize(defaultRes!.Value)))
            {
                var root = doc.RootElement;
                Assert.Equal(12, root.GetProperty("items").GetArrayLength());
                Assert.Equal(12, root.GetProperty("flags").EnumerateObject().Count());
                Assert.True(root.GetProperty("items").EnumerateArray().All(e => e.GetProperty("IsEnabled").GetBoolean()));

                Assert.Equal(6, root.GetProperty("modernizationItems").GetArrayLength());
                Assert.Equal(6, root.GetProperty("modernizationFlags").EnumerateObject().Count());
                Assert.Equal(18, root.GetProperty("allItems").GetArrayLength());
                Assert.Equal(18, root.GetProperty("allFlags").EnumerateObject().Count());
            }

            // 2. GET /api/featureflags?includeModernization=true returns all 18 in items & flags
            var allRes = await controller.GetFeatureFlags(includeModernization: true) as OkObjectResult;
            Assert.NotNull(allRes);
            using (var doc = JsonDocument.Parse(JsonSerializer.Serialize(allRes!.Value)))
            {
                Assert.Equal(18, doc.RootElement.GetProperty("items").GetArrayLength());
                Assert.Equal(18, doc.RootElement.GetProperty("flags").EnumerateObject().Count());
            }

            // 3. PUT /api/featureflags/ModularFrontendCrud toggles flag + sets Role/Tenant scoping + writes AuditLog
            var putRes = await controller.UpdateFeatureFlag(
                FeatureFlagKeys.ModularFrontendCrud,
                new FeatureFlagsController.UpdateFeatureFlagRequest
                {
                    IsEnabled = true,
                    AllowedRoles = "Administrator,Manager",
                    AllowedTenants = "UNO-CENTRAL-01"
                }) as OkObjectResult;
            Assert.NotNull(putRes);

            Assert.True(await flagService.IsEnabledForContextAsync(FeatureFlagKeys.ModularFrontendCrud, "Administrator", "UNO-CENTRAL-01"));
            Assert.True(await flagService.IsEnabledForContextAsync(FeatureFlagKeys.ModularFrontendCrud, "Manager", "UNO-CENTRAL-01"));
            Assert.False(await flagService.IsEnabledForContextAsync(FeatureFlagKeys.ModularFrontendCrud, "Guide", "UNO-CENTRAL-01"));
            Assert.False(await flagService.IsEnabledForContextAsync(FeatureFlagKeys.ModularFrontendCrud, "Administrator", "OTHER-TENANT"));

            var auditLog = await db.AuditLogs.FirstOrDefaultAsync(a => a.EntityName == "FeatureFlag" && a.EntityId == FeatureFlagKeys.ModularFrontendCrud);
            Assert.NotNull(auditLog);
            Assert.Equal("G. Ersen Çelebi", auditLog!.UserName);
        }

        // =====================================================================
        // 3. TourFinancialLedger Aggregate & All 5 MediatR Events (#113, #114, #116)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task TourFinancialLedger_AndAll5MediatREvents_ReconcileCanonicalRevenuePaymentModesCostsAndOutbox()
        {
            var services = new ServiceCollection();
            var dbName = $"UnoLedgerTest_{Guid.NewGuid():N}";
            services.AddDbContext<MyDmcDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MyDmcDbContext).Assembly));
            services.AddScoped<ITourFinancialLedgerService, TourFinancialLedgerService>();
            services.AddSingleton<IConfiguration>(CreateTestConfiguration());
            services.AddScoped<IFeatureFlagService, FeatureFlagService>();

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var ledgerService = scope.ServiceProvider.GetRequiredService<ITourFinancialLedgerService>();

            // Seed Tour + Services (including secondary City Tax row that MUST NOT overwrite Base Fee per Fix #72!)
            var proj = new Project { Id = 1, ClientId = 1, ProjectCode = "PRJ-MOD" };
            db.Projects.Add(proj);
            var tour = new Tour
            {
                Id = 100,
                ProjectId = 1,
                TourCode = "BVP20260701",
                Destination = "Budapest-Vienna-Prague",
                ArrivalDate = new DateTime(2026, 7, 1),
                EndDate = new DateTime(2026, 7, 8),
                Adults = 20,
                Children = 0,
                Pax = 20,
                BaseFee = 500m,
                TotalFee = 10000m,
                GuideCommission = 10.00m,
                TourStatusId = 3
            };
            db.Tours.Add(tour);
            db.TourServices.AddRange(
                new TourService { Id = 1, TourId = 100, ServiceCategoryId = 8, Description = "Base Tour Fee (20 Adults, 0 Children)", Quantity = 20, UnitPrice = 500m, TotalAmount = 10000m, IsRevenue = true },
                new TourService { Id = 2, TourId = 100, ServiceCategoryId = 8, Description = "City Tax Collected By Guide", Quantity = 20, UnitPrice = 15m, TotalAmount = 300m, IsRevenue = true },
                new TourService { Id = 3, TourId = 100, ServiceCategoryId = 1, HotelId = 1, Description = "Grand Hotel Prague", Quantity = 7, UnitPrice = 400m, TotalAmount = 2800m, IsRevenue = false },
                new TourService { Id = 4, TourId = 100, ServiceCategoryId = 3, TransportCompanyId = 1, Description = "Executive Coach 7D", Quantity = 7, UnitPrice = 200m, TotalAmount = 1400m, IsRevenue = false },
                new TourService { Id = 5, TourId = 100, ServiceCategoryId = 4, GuideId = 1, Description = "Guide Daily Fee", Quantity = 7, UnitPrice = 150m, TotalAmount = 1050m, IsRevenue = false },
                new TourService { Id = 6, TourId = 100, ServiceCategoryId = 6, VendorId = 1, Description = "Danube Cruise Supplier AP", Quantity = 10, UnitPrice = 25m, TotalAmount = 250m, IsRevenue = false }
            );

            // Seed Excursion Sales across all 3 Payment Modes (Cash €300, Credit Card €200, Agency Office €100)
            db.TourExcursionSales.AddRange(
                new TourExcursionSale { TourId = 100, PassengerId = 1, ExcursionId = 1, UnitPrice = 300m, PaymentMethod = "Cash EUR", IsSettled = true },
                new TourExcursionSale { TourId = 100, PassengerId = 2, ExcursionId = 1, UnitPrice = 200m, PaymentMethod = "Credit Card", IsSettled = true },
                new TourExcursionSale { TourId = 100, PassengerId = 3, ExcursionId = 1, UnitPrice = 100m, PaymentMethod = "Agency Office", IsSettled = true }
            );

            // Seed AR + Draft AP Invoices
            var apInvoice = new Invoice
            {
                Id = 50,
                TourId = 100,
                Name = "Grand Hotel Supplier Bill",
                InvoiceNo = "AP-2026-001",
                Type = InvoiceType.SupplierExpenseAP,
                TotalAmount = 2800m,
                ReconciliationStatus = ReconciliationStatus.Pending,
                Lines = new List<InvoiceLine>
                {
                    new InvoiceLine { TourServiceId = 3, Description = "Grand Hotel Prague", Quantity = 7, UnitPrice = 400m, LineTotal = 2800m }
                }
            };
            var arInvoice = new Invoice
            {
                Id = 51,
                TourId = 100,
                Name = "Client Package Invoice",
                InvoiceNo = "AR-2026-001",
                Type = InvoiceType.ClientSalesAR,
                TotalAmount = 10000m
            };
            db.Invoices.AddRange(apInvoice, arInvoice);
            await db.SaveChangesAsync();

            // Event 1: TourServiceModifiedEvent -> recalculates ledger, flags AP invoice NeedsRecalculation=true, writes Outbox
            await mediator.Publish(new TourServiceModifiedEvent(100, 3, "Updated", AffectsSupplierCost: true, CorrelationId: "corr-001"));

            var refreshedAp = await db.Invoices.FindAsync(50);
            Assert.True(refreshedAp!.NeedsRecalculation);

            var ledger = await ledgerService.GetLedgerAsync(100, autoRecalculateIfMissing: false);
            Assert.NotNull(ledger);
            Assert.Equal(10000m, ledger!.ContractedPackageRevenue); // City Tax (€300) did NOT overwrite Base Fee (€10,000)!
            Assert.Equal(300m, ledger.CashExcursionRevenue);
            Assert.Equal(200m, ledger.CreditCardExcursionRevenue);
            Assert.Equal(100m, ledger.AgencyOfficeExcursionRevenue);
            Assert.Equal(600m, ledger.OptionalExcursionRevenue);
            Assert.Equal(60m, ledger.GuideCommissionsPayable); // 10% of €600
            Assert.Equal(240m, ledger.NetCashHandover);        // Max(0, Cash €300 - Comm €60)
            Assert.Equal(2800m, ledger.ContractedHotelCost);
            Assert.Equal(1400m, ledger.ContractedTransportCost);
            Assert.Equal(1050m, ledger.ContractedGuideCost);
            Assert.Equal(250m, ledger.ContractedEntranceCost);
            Assert.Equal(10600m, ledger.TotalGrossRevenue);    // 10000 + 600
            Assert.Equal(5560m, ledger.TotalDirectCosts);      // 2800 + 1400 + 1050 + 250 + 60
            Assert.Equal(5040m, ledger.GrossProfit);           // 10600 - 5560
            Assert.Equal(10000m, ledger.TotalInvoicedClientAmount);
            Assert.Equal(2800m, ledger.TotalBilledSupplierAmount);
            Assert.False(ledger.IsAccountingSealed);

            // Event 2, 3, 4: Publish remaining domain events
            await mediator.Publish(new PassengerManifestChangedEvent(100, "Added", 1, "corr-002"));
            await mediator.Publish(new ExcursionSaleRecordedEvent(100, 3, 600m, 300m, 200m, 100m, "corr-003"));
            await mediator.Publish(new SupplierBillMatchedEvent(100, 50, ReconciliationStatus.MatchedClean, 0m, "corr-004"));

            // Event 5: TourAccountingClosedEvent seals the ledger
            tour.AccountingClosed = true;
            await db.SaveChangesAsync();
            await mediator.Publish(new TourAccountingClosedEvent(100, true, "G. Ersen Çelebi", "corr-005"));

            var sealedLedger = await db.TourFinancialLedgers.AsNoTracking().FirstAsync(l => l.TourId == 100);
            Assert.True(sealedLedger.IsAccountingSealed);

            var outboxTypes = await db.DomainEventOutboxMessages
                .Where(o => o.AggregateTourId == 100)
                .Select(o => o.EventType)
                .ToListAsync();

            Assert.Contains(nameof(TourServiceModifiedEvent), outboxTypes);
            Assert.Contains(nameof(PassengerManifestChangedEvent), outboxTypes);
            Assert.Contains(nameof(ExcursionSaleRecordedEvent), outboxTypes);
            Assert.Contains(nameof(SupplierBillMatchedEvent), outboxTypes);
            Assert.Contains(nameof(TourAccountingClosedEvent), outboxTypes);
        }

        // =====================================================================
        // 4. InvoiceLine 1% Variance Reconciliation, Legacy Backfill & POHODA PPD Cash Isolation (#115)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task InvoiceReconciliation_1PercentVarianceRules_LegacyLinesJsonBackfill_AndPohodaPpdCashOnly()
        {
            using var db = CreateInMemoryDb();
            var config = CreateTestConfiguration();
            var flagService = new FeatureFlagService(db, config);
            var ledgerService = new TourFinancialLedgerService(db, null, null, flagService);

            db.Projects.Add(new Project { Id = 2, ClientId = 1, ProjectCode = "PRJ-REC" });
            db.Tours.Add(new Tour { Id = 200, ProjectId = 2, TourCode = "PRG20260801", Destination = "Prague", GuideCommission = 10m, TourStatusId = 3 });
            db.TourServices.Add(new TourService
            {
                Id = 201,
                TourId = 200,
                ServiceCategoryId = 1,
                Description = "Hotel Olympik Prague",
                Quantity = 2,
                UnitPrice = 500m,
                TotalAmount = 1000m,
                IsRevenue = false
            });

            // 1. Exact Match Invoice (auto-backfilled from legacy LinesJson!)
            db.Invoices.Add(new Invoice
            {
                Id = 301,
                TourId = 200,
                Name = "Exact Hotel Bill",
                InvoiceNo = "AP-EXACT",
                Type = InvoiceType.SupplierExpenseAP,
                TotalAmount = 1000m,
                LinesJson = "[{\"tourServiceId\":201,\"description\":\"Hotel Olympik\",\"quantity\":2,\"unitPrice\":500,\"lineTotal\":1000}]"
            });

            // 2. Under 1% Grace Invoice (€1,008 vs €1,000 = 0.80% <= 1%)
            db.Invoices.Add(new Invoice
            {
                Id = 302,
                TourId = 200,
                Name = "Grace Hotel Bill",
                InvoiceNo = "AP-GRACE",
                Type = InvoiceType.SupplierExpenseAP,
                TotalAmount = 1008m,
                Lines = new List<InvoiceLine>
                {
                    new InvoiceLine { TourServiceId = 201, Description = "Hotel Olympik FX diff", Quantity = 1, UnitPrice = 1008m, LineTotal = 1008m }
                }
            });

            // 3. Over 1% Discrepancy Flagged Invoice (€1,060 vs €1,000 = 6.00% > 1%)
            db.Invoices.Add(new Invoice
            {
                Id = 303,
                TourId = 200,
                Name = "Overbilled Hotel Bill",
                InvoiceNo = "AP-FLAGGED",
                Type = InvoiceType.SupplierExpenseAP,
                TotalAmount = 1060m,
                Lines = new List<InvoiceLine>
                {
                    new InvoiceLine { TourServiceId = 201, Description = "Hotel Olympik Overcharge", Quantity = 1, UnitPrice = 1060m, LineTotal = 1060m }
                }
            });

            // Excursion sales across all 3 payment modes for POHODA PPD Cash-only test
            db.TourExcursionSales.AddRange(
                new TourExcursionSale { TourId = 200, PassengerId = 1, UnitPrice = 150m, PaymentMethod = "Cash EUR", IsSettled = true },
                new TourExcursionSale { TourId = 200, PassengerId = 2, UnitPrice = 150m, PaymentMethod = "Cash EUR", IsSettled = true },
                new TourExcursionSale { TourId = 200, PassengerId = 3, UnitPrice = 220m, PaymentMethod = "Credit Card", IsSettled = true },
                new TourExcursionSale { TourId = 200, PassengerId = 4, UnitPrice = 180m, PaymentMethod = "Agency Office", IsSettled = true }
            );
            await db.SaveChangesAsync();

            var exactRes = await ledgerService.ReconcileInvoiceAsync(301);
            Assert.NotNull(exactRes);
            Assert.True(exactRes!.BackfilledFromLinesJson);
            Assert.Equal(ReconciliationStatus.MatchedClean, exactRes.ReconciliationStatus);
            Assert.Equal(0m, exactRes.VarianceAmount);
            Assert.Single(await db.InvoiceLines.Where(l => l.InvoiceId == 301).ToListAsync());

            var graceRes = await ledgerService.ReconcileInvoiceAsync(302);
            Assert.Equal(ReconciliationStatus.DiscrepancyUnderGrace, graceRes!.ReconciliationStatus);
            Assert.Equal(8m, graceRes.VarianceAmount);

            var flaggedRes = await ledgerService.ReconcileInvoiceAsync(303);
            Assert.Equal(ReconciliationStatus.DiscrepancyFlagged, flaggedRes!.ReconciliationStatus);
            Assert.Equal(60m, flaggedRes.VarianceAmount);
            Assert.Contains("DISCREPANCY FLAGGED", flaggedRes.VarianceNotes);

            // POHODA PPD Preview strictly isolates Physical Cash EUR (€300) and excludes Credit Card (€220) & Agency Office (€180)
            var ppd = await ledgerService.BuildPohodaPpdPreviewAsync(200);
            Assert.NotNull(ppd);
            Assert.Equal(300m, ppd!.CashGrossAmount);
            Assert.Equal(220m, ppd.ExcludedCreditCardAmount);
            Assert.Equal(180m, ppd.ExcludedAgencyOfficeAmount);
            Assert.Equal(2, ppd.CashTicketCount);
            Assert.Equal(2, ppd.ExcludedNonCashTicketCount);
            Assert.Equal("Windows1250XmlExport", ppd.SyncTransportMode);
            Assert.Contains("<typ:priceSum>300.00</typ:priceSum>", ppd.PohodaXmlPreview);
            Assert.DoesNotContain("220.00", ppd.PohodaXmlPreview);
            Assert.DoesNotContain("180.00", ppd.PohodaXmlPreview);
        }

        // =====================================================================
        // 5. CashflowMilestones CRUD, OriginItineraryId Traceability & Executive KPIs Alignment (#115, #116)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task ProjectItineraryInstantiation_CashflowMilestoneCrud_AndExecutiveKpiLedgerEnrichment()
        {
            using var db = CreateInMemoryDb();
            var mockStorage = new Mock<IStorageService>();

            db.Clients.Add(new Client { Id = 1, Name = "Agency Alpha" });
            db.Projects.Add(new Project { Id = 50, ClientId = 1, ProjectCode = "PRJ-ITN-50" });
            var itinerary = new ProjectItinerary
            {
                Id = 77,
                ProjectId = 50,
                Title = "Classic BVP 8D/7N",
                ItineraryCode = "ITN-BVP-77",
                Destination = "Budapest-Vienna-Prague",
                DurationDays = 8,
                DurationNights = 7,
                TargetPax = 30,
                EstimatedCostPerPax = 450m,
                EstimatedSellPricePerPax = 600m,
                TargetMarginPct = 25m,
                IsPrimary = true
            };
            db.ProjectItineraries.Add(itinerary);
            await db.SaveChangesAsync();

            // 1. Instantiate Tour from ProjectItinerary -> sets OriginItineraryId == 77
            var itnCtrl = new ProjectItinerariesController(db, mockStorage.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            var instAction = await itnCtrl.InstantiateTour(77, new InstantiateTourFromItineraryRequest
            {
                TourCode = "BVP-FROM-77",
                ArrivalDate = new DateTime(2026, 7, 15),
                Pax = 30
            });
            var created = Assert.IsType<CreatedResult>(instAction.Result);
            var createdTour = Assert.IsType<Tour>(created.Value);
            Assert.Equal(77, createdTour.OriginItineraryId);
            Assert.Equal(18000m, createdTour.TotalFee);

            // 2. CashflowMilestone full CRUD on ToursController
            var toursCtrl = new ToursController(db, mockStorage.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            var createMs = await toursCtrl.CreateCashflowMilestone(createdTour.Id, new CashflowMilestone
            {
                Direction = CashflowDirection.Inflow,
                Title = "30% Agency Deposit",
                Counterparty = "Agency Alpha",
                Amount = 5400m,
                DueDate = new DateTime(2026, 6, 1)
            });
            var msCreated = Assert.IsType<CreatedAtActionResult>(createMs.Result);
            var milestone = Assert.IsType<CashflowMilestone>(msCreated.Value);
            Assert.Equal(5400m, milestone.Amount);

            var updateMs = await toursCtrl.UpdateCashflowMilestone(createdTour.Id, milestone.Id, new CashflowMilestone
            {
                Direction = CashflowDirection.Inflow,
                Title = "30% Agency Deposit (Paid)",
                Amount = 5400m,
                DueDate = new DateTime(2026, 6, 1),
                IsSettled = true
            }) as OkObjectResult;
            Assert.NotNull(updateMs);
            var settledMs = Assert.IsType<CashflowMilestone>(updateMs!.Value);
            Assert.True(settledMs.IsSettled);
            Assert.NotNull(settledMs.SettledAtUtc);

            var listMs = await toursCtrl.GetCashflowMilestones(createdTour.Id);
            var listOk = Assert.IsType<OkObjectResult>(listMs.Result);
            Assert.Single((IEnumerable<CashflowMilestone>)listOk.Value!);

            var delMs = await toursCtrl.DeleteCashflowMilestone(createdTour.Id, milestone.Id);
            Assert.IsType<NoContentResult>(delMs);
            Assert.Empty(await db.CashflowMilestones.Where(m => m.TourId == createdTour.Id).ToListAsync());

            // 3. Executive KPIs preserves ProjectId AND enriches LedgerGrossProfit / LedgerProfitMarginPct
            var ledgerOk = await toursCtrl.RecalculateTourLedger(createdTour.Id) as OkObjectResult;
            Assert.NotNull(ledgerOk);

            var dashHttp = new DefaultHttpContext();
            dashHttp.Request.Headers[MyDmcGatewayHeaders.UserRole] = "Administrator";
            var dashCtrl = new DashboardController(db)
            {
                ControllerContext = new ControllerContext { HttpContext = dashHttp }
            };
            var kpiOk = await dashCtrl.GetExecutiveKpis(period: "Q3 2026", projectId: 50) as OkObjectResult;
            Assert.NotNull(kpiOk);
            var dto = Assert.IsType<ExecutiveKpiDashboardDto>(kpiOk!.Value);
            var leagueItem = Assert.Single(dto.TourLeague);
            Assert.Equal(50, leagueItem.ProjectId);
            Assert.Equal(createdTour.Id, leagueItem.TourId);
            Assert.Equal(18000m, leagueItem.LedgerGrossProfit);
            Assert.Equal(100m, leagueItem.LedgerProfitMarginPct);
        }

        // =====================================================================
        // 6. RateHawk Staging Safety Gate (#123)
        // =====================================================================

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task RateHawkHotelService_HonorsRateHawkLiveHardBookingSafetyFlag()
        {
            using var db = CreateInMemoryDb();

            // Flag disabled (default) -> staging tokens only!
            var stagingFlagMock = new Mock<IFeatureFlagService>();
            stagingFlagMock.Setup(f => f.IsEnabled(FeatureFlagKeys.RateHawkLiveHardBooking)).Returns(false);

            var stagingSvc = new RateHawkHotelService(db, null, stagingFlagMock.Object);
            var stagingResults = await stagingSvc.SearchHotelsAsync("Prague", new DateTime(2026, 8, 1), new DateTime(2026, 8, 4), 10, 4);
            Assert.NotEmpty(stagingResults);
            Assert.All(stagingResults, h =>
            {
                Assert.Contains("_staging_", h.RateHawkBookingToken);
                Assert.Contains("Staging", h.Provenance);
            });

            // Flag enabled -> live tokens
            var liveFlagMock = new Mock<IFeatureFlagService>();
            liveFlagMock.Setup(f => f.IsEnabled(FeatureFlagKeys.RateHawkLiveHardBooking)).Returns(true);

            var liveSvc = new RateHawkHotelService(db, null, liveFlagMock.Object);
            var liveResults = await liveSvc.SearchHotelsAsync("Prague", new DateTime(2026, 8, 1), new DateTime(2026, 8, 4), 10, 4);
            Assert.NotEmpty(liveResults);
            Assert.All(liveResults, h =>
            {
                Assert.Contains("_live_", h.RateHawkBookingToken);
                Assert.Contains("Live", h.Provenance);
            });
        }

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task InvoicesController_BlocksMutationsWhenTourAccountingClosed_AndBackfillsLegacyLinesJson()
        {
            using var db = CreateInMemoryDb();
            db.Projects.Add(new Project { Id = 8, ClientId = 1, ProjectCode = "PRJ-INV-LOCK" });
            db.Tours.AddRange(
                new Tour { Id = 801, ProjectId = 8, TourCode = "LOCKED-TOUR", Destination = "Prague", AccountingClosed = true, TourStatusId = 5 },
                new Tour { Id = 802, ProjectId = 8, TourCode = "OPEN-TOUR", Destination = "Vienna", AccountingClosed = false, TourStatusId = 3 }
            );
            db.Invoices.Add(new Invoice
            {
                Id = 901,
                TourId = 802,
                Name = "Legacy JSON Invoice",
                InvoiceNo = "INV-LEG-01",
                TotalAmount = 500m,
                LinesJson = "[{\"description\":\"Coach Transfer\",\"quantity\":1,\"unitPrice\":300,\"total\":300},{\"description\":\"City Guide\",\"quantity\":1,\"unitPrice\":200,\"total\":200}]"
            });
            await db.SaveChangesAsync();

            var controller = new InvoicesController(db)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };

            // 1. AccountingClosed=true blocks creating a new invoice (HTTP 409)
            var blockedPost = await controller.PostInvoice(new Invoice { TourId = 801, Name = "Blocked", TotalAmount = 100m });
            Assert.IsType<ConflictObjectResult>(blockedPost.Result);

            // 2. Backfill legacy LinesJson -> creates 2 strongly-typed InvoiceLines while preserving LinesJson
            var backfillOk = await controller.BackfillInvoiceLines(802) as OkObjectResult;
            Assert.NotNull(backfillOk);
            var backfillResult = Assert.IsType<InvoiceBackfillResultDto>(backfillOk!.Value);
            Assert.Equal(1, backfillResult.InvoicesBackfilled);
            Assert.Equal(2, backfillResult.LinesCreated);

            var reloaded = await db.Invoices.Include(i => i.Lines).FirstAsync(i => i.Id == 901);
            Assert.Equal(2, reloaded.Lines.Count);
            Assert.Contains("Coach Transfer", reloaded.LinesJson);
        }

        [Fact]
        [Trait("Suite", "Modernization")]
        public async Task ItineraryCopilotAgentService_HonorsAiCopilotV2EngineFeatureFlag()
        {
            using var db = CreateInMemoryDb();
            var dispatcherMock = new Mock<IItineraryToolDispatcher>();
            var fallbackBuilder = new DeterministicPackageBuilder();

            var disabledFlagMock = new Mock<IFeatureFlagService>();
            disabledFlagMock.Setup(f => f.IsEnabled(FeatureFlagKeys.AiCopilotV2Engine)).Returns(false);

            var svc = new ItineraryCopilotAgentService(dispatcherMock.Object, fallbackBuilder, db, disabledFlagMock.Object);
            var resp = await svc.ExecuteAsync(new AIChatRequest
            {
                Query = "Create 7 days Budapest-Vienna-Prague itinerary for 36 pax",
                Role = "Administrator"
            });

            Assert.NotNull(resp);
            Assert.Equal("Legacy-Copilot-V1-Fallback", resp.Mode);
            Assert.NotNull(resp.ItineraryProposal);
            dispatcherMock.Verify(d => d.CreateItineraryAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<decimal>(), It.IsAny<List<string>>()), Times.Never);
        }
    }
}
