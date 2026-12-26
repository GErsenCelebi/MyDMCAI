using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MyDmc.Api.Data;
using MyDmc.Api.Data.Interceptors;
using MyDmc.Api.Data.Tenancy;
using MyDmc.Api.Models;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class FourRingTenantIsolationTests
    {
        private static MyDmcDbContext CreateInMemoryContext(string dbName, ITenantContext tenantContext)
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(dbName)
                .AddInterceptors(new TenantSaveChangesInterceptor(tenantContext))
                .Options;
            return new MyDmcDbContext(options, null, tenantContext);
        }

        [Fact]
        public async Task Ring1_GlobalQueryFilter_Isolates_All_Core_Entities_Between_Tenants()
        {
            var dbName = "Ring1_" + Guid.NewGuid().ToString("N");
            var t1 = new TenantContext();
            t1.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, true);
            var t2 = new TenantContext();
            t2.SetTenant(2, "nordic-dmc", "Nordic DMC", "Test", false, false);

            using (var db1 = CreateInMemoryContext(dbName, t1))
            {
                db1.Clients.Add(new Client { Id = 1, Name = "Uno Client", Email = "c@uno.cz" });
                db1.Projects.Add(new Project { ProjectCode = "UNO-PRJ-1", Description = "Prague Classic", ClientId = 1 });
                db1.Hotels.Add(new Hotel { Name = "Hotel Praha Uno", Location = "Prague" });
                db1.Users.Add(new User { Email = "admin@uno-dmc.cz", Password = "pw", Name = "Uno Admin", Role = "Administrator" });
                await db1.SaveChangesAsync();
            }

            using (var db2 = CreateInMemoryContext(dbName, t2))
            {
                db2.Clients.Add(new Client { Id = 2, Name = "Nordic Client", Email = "c@nordic.co.uk" });
                db2.Projects.Add(new Project { ProjectCode = "NORD-PRJ-1", Description = "Stockholm Fjord", ClientId = 2 });
                db2.Hotels.Add(new Hotel { Name = "Grand Hotel Oslo", Location = "Oslo" });
                db2.Users.Add(new User { Email = "admin@nordic.co.uk", Password = "pw", Name = "Nordic Admin", Role = "Administrator" });
                await db2.SaveChangesAsync();

                var t2Projects = await db2.Projects.ToListAsync();
                var t2Hotels = await db2.Hotels.ToListAsync();
                var t2Users = await db2.Users.ToListAsync();

                Assert.Single(t2Projects);
                Assert.Equal("NORD-PRJ-1", t2Projects[0].ProjectCode);
                Assert.Single(t2Hotels);
                Assert.Equal("Grand Hotel Oslo", t2Hotels[0].Name);
                Assert.All(t2Users, u => Assert.Equal(2, u.TenantId));
            }

            using (var verifyDb1 = CreateInMemoryContext(dbName, t1))
            {
                var t1Projects = await verifyDb1.Projects.ToListAsync();
                Assert.Single(t1Projects);
                Assert.Equal("UNO-PRJ-1", t1Projects[0].ProjectCode);
            }
        }

        [Fact]
        public async Task Ring2_SaveChangesInterceptor_Blocks_CrossTenant_Insert_Update_Delete()
        {
            var dbName = "Ring2_" + Guid.NewGuid().ToString("N");
            var t1 = new TenantContext();
            t1.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, true);
            var t2 = new TenantContext();
            t2.SetTenant(2, "nordic-dmc", "Nordic DMC", "Test", false, false);

            int t2ProjectId;
            using (var db2 = CreateInMemoryContext(dbName, t2))
            {
                // Auto-stamp when TenantId is 0
                var p = new Project { TenantId = 0, ProjectCode = "AUTO-STAMP-T2", Description = "Auto Stamp" };
                db2.Projects.Add(p);
                await db2.SaveChangesAsync();
                Assert.Equal(2, p.TenantId);
                t2ProjectId = p.Id;

                // Cross-tenant INSERT blocked
                db2.Projects.Add(new Project { TenantId = 1, ProjectCode = "SPOOF-T1", Description = "Spoofed" });
                await Assert.ThrowsAsync<TenantSecurityException>(() => db2.SaveChangesAsync());
            }

            // Cross-tenant UPDATE blocked even if entity was fetched via IgnoreQueryFilters
            using (var db1 = CreateInMemoryContext(dbName, t1))
            {
                var foreign = await db1.Projects.IgnoreQueryFilters().FirstAsync(p => p.Id == t2ProjectId);
                foreign.Description = "Hacked by T1";
                await Assert.ThrowsAsync<TenantSecurityException>(() => db1.SaveChangesAsync());
            }

            // Cross-tenant DELETE blocked
            using (var db1 = CreateInMemoryContext(dbName, t1))
            {
                var foreign = await db1.Projects.IgnoreQueryFilters().FirstAsync(p => p.Id == t2ProjectId);
                db1.Projects.Remove(foreign);
                await Assert.ThrowsAsync<TenantSecurityException>(() => db1.SaveChangesAsync());
            }
        }

        [Fact]
        public void Ring3_TenantDapperGuard_Rejects_Sql_Without_TenantId_Parameter()
        {
            Assert.Throws<TenantSecurityException>(() =>
                TenantDapperGuard.ValidateSqlOrThrow("SELECT * FROM [Projects]"));

            Assert.Throws<TenantSecurityException>(() =>
                TenantDapperGuard.ValidateSqlOrThrow("UPDATE [Tours] SET [TourStatusId] = 5 WHERE [Id] = 1"));

            // Valid query containing @TenantId passes validation
            TenantDapperGuard.ValidateSqlOrThrow("SELECT [Id] FROM [Tours] WHERE [Id] = @Id AND [TenantId] = @TenantId");
        }

        [Fact]
        public async Task Ring3_And_Ring4_SqlServer_NativeRls_And_SimulatedRestrictedMode_Isolate_ZeroLeakage()
        {
            var tempDbName = "MyDmcRlsTest_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var masterConnStr = @"Server=(localdb)\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
            var testConnStr = $@"Server=(localdb)\MSSQLLocalDB;Database={tempDbName};Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;Encrypt=False";

            await using (var masterConn = new SqlConnection(masterConnStr))
            {
                await masterConn.OpenAsync();
                await using var createCmd = masterConn.CreateCommand();
                createCmd.CommandText = $"CREATE DATABASE [{tempDbName}];";
                await createCmd.ExecuteNonQueryAsync();
            }

            try
            {
                var t1 = new TenantContext();
                t1.SetTenant(1, "uno-dmc", "Uno DMC", "Test", true, true);
                var t2 = new TenantContext();
                t2.SetTenant(2, "nordic-dmc", "Nordic DMC", "Test", false, false);

                var opts1 = new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseSqlServer(testConnStr)
                    .AddInterceptors(new TenantSaveChangesInterceptor(t1), new TenantSessionContextConnectionInterceptor(t1))
                    .Options;
                var opts2 = new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseSqlServer(testConnStr)
                    .AddInterceptors(new TenantSaveChangesInterceptor(t2), new TenantSessionContextConnectionInterceptor(t2))
                    .Options;

                // Create minimal SQL Server tables matching real MyDmcDb schema (avoids legacy EnsureCreated cascade-path bug)
                using (var db1 = new MyDmcDbContext(opts1, null, t1))
                {
                    await db1.Database.ExecuteSqlRawAsync(@"
CREATE TABLE [dbo].[Clients] (
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [TenantId] int NOT NULL DEFAULT (1),
    [Name] nvarchar(max) NOT NULL DEFAULT '',
    [Location] nvarchar(max) NOT NULL DEFAULT '',
    [AvatarUrl] nvarchar(max) NOT NULL DEFAULT '',
    [ContactName] nvarchar(max) NOT NULL DEFAULT '',
    [ContactRole] nvarchar(max) NOT NULL DEFAULT '',
    [Email] nvarchar(max) NOT NULL DEFAULT '',
    [Phone] nvarchar(max) NOT NULL DEFAULT '',
    [DefaultCurrency] nvarchar(max) NOT NULL DEFAULT 'EUR',
    [PaymentTermsDays] int NOT NULL DEFAULT 14,
    [DepositPct] decimal(5,2) NOT NULL DEFAULT 30,
    [DepositDueDaysBeforeArrival] int NOT NULL DEFAULT 30,
    [BalanceDueDaysBeforeArrival] int NOT NULL DEFAULT 7,
    [DefaultPaymentPlanTemplateId] int NULL,
    [BankAccountIban] nvarchar(max) NULL,
    [BankSwiftBic] nvarchar(max) NULL,
    [VatNumber] nvarchar(max) NULL,
    [CreditLimitEur] decimal(18,2) NULL
);
CREATE TABLE [dbo].[ProjectStatuses] (
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [TenantId] int NOT NULL DEFAULT (1),
    [Name] nvarchar(max) NOT NULL DEFAULT '',
    [OrderIndex] int NOT NULL DEFAULT 1
);
INSERT INTO [dbo].[ProjectStatuses] ([TenantId],[Name],[OrderIndex]) VALUES (1,'Draft',1),(2,'Draft',1);
CREATE TABLE [dbo].[Projects] (
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [TenantId] int NOT NULL DEFAULT (1),
    [ProjectCode] nvarchar(max) NOT NULL DEFAULT '',
    [ClientId] int NOT NULL,
    [StartDate] datetime2 NOT NULL,
    [EndDate] datetime2 NOT NULL,
    [Description] nvarchar(max) NOT NULL DEFAULT '',
    [ApproxBudget] decimal(18,2) NOT NULL DEFAULT 0,
    [BaseCurrency] nvarchar(10) NOT NULL DEFAULT 'EUR',
    [ProjectStatusId] int NOT NULL DEFAULT 1,
    [CustomFieldsJson] nvarchar(max) NULL
);
CREATE TABLE [dbo].[AuditLogs] (
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [TenantId] int NOT NULL DEFAULT (1),
    [UserId] int NULL,
    [UserName] nvarchar(255) NOT NULL DEFAULT '',
    [UserEmail] nvarchar(255) NOT NULL DEFAULT '',
    [UserRole] nvarchar(100) NOT NULL DEFAULT '',
    [Action] nvarchar(50) NOT NULL DEFAULT '',
    [EntityName] nvarchar(100) NOT NULL DEFAULT '',
    [EntityId] nvarchar(100) NOT NULL DEFAULT '',
    [Summary] nvarchar(max) NOT NULL DEFAULT '',
    [OldValuesJson] nvarchar(max) NULL,
    [NewValuesJson] nvarchar(max) NULL,
    [Timestamp] datetime2 NOT NULL DEFAULT GETUTCDATE()
);");

                    // Simulate restricted shared MSSQL mode -> Rings 1-3 active, zero failure
                    var restrictedCfg = new ConfigurationBuilder()
                        .AddInMemoryCollection(new Dictionary<string, string?> { ["MultiTenancy:SimulateRestrictedSharedMssql"] = "true" })
                        .Build();
                    var restrictedRes = await OpportunisticRlsBootstrapper.ApplyAsync(db1, restrictedCfg, NullLogger.Instance);
                    Assert.False(restrictedRes.Active);
                    Assert.Equal("Rings1To3_SimulatedRestricted", restrictedRes.Mode);

                    var c1 = new Client { Name = "T1 Client", Email = "t1@uno.cz" };
                    db1.Clients.Add(c1);
                    await db1.SaveChangesAsync();
                    db1.Projects.Add(new Project { ProjectCode = "T1-SQL", Description = "Tenant 1 SQL Project", ClientId = c1.Id, StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(5) });
                    await db1.SaveChangesAsync();
                }

                using (var db2 = new MyDmcDbContext(opts2, null, t2))
                {
                    var c2 = new Client { Name = "T2 Client", Email = "t2@nordic.co.uk" };
                    db2.Clients.Add(c2);
                    await db2.SaveChangesAsync();
                    db2.Projects.Add(new Project { ProjectCode = "T2-SQL", Description = "Tenant 2 SQL Project", ClientId = c2.Id, StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(5) });
                    await db2.SaveChangesAsync();

                    // Ring 3: spoofed @TenantId = 1 passed by caller MUST be overridden to active TenantId = 2!
                    var guard2 = new TenantDapperGuard(db2, t2);
                    var rows = await guard2.QueryAsync(
                        "SELECT [ProjectCode], [TenantId] FROM [Projects] WHERE [TenantId] = @TenantId",
                        new { TenantId = 1 });
                    Assert.Single(rows);
                    Assert.Equal("T2-SQL", rows[0]["ProjectCode"]);
                    Assert.Equal(2, Convert.ToInt32(rows[0]["TenantId"]));
                }

                // Activate Ring 4 Native MSSQL RLS
                using (var dbAdmin = new MyDmcDbContext(opts1, null, t1))
                {
                    var normalCfg = new ConfigurationBuilder().Build();
                    var rlsRes = await OpportunisticRlsBootstrapper.ApplyAsync(dbAdmin, normalCfg, NullLogger.Instance);
                    Assert.True(rlsRes.Active, $"Expected native RLS active on LocalDB, got: {rlsRes.Mode} ({rlsRes.Message})");
                    Assert.True(rlsRes.ProtectedTablesCount >= 2);
                }

                // Raw SqlConnection WITHOUT EF filter MUST still be isolated by SQL Server kernel RLS!
                await using (var rawConn = new SqlConnection(testConnStr))
                {
                    await rawConn.OpenAsync();
                    await using var setCmd = rawConn.CreateCommand();
                    setCmd.CommandText = "EXEC sys.sp_set_session_context @key = N'TenantId', @value = 1; EXEC sys.sp_set_session_context @key = N'IsSuperAdminBypass', @value = 0;";
                    await setCmd.ExecuteNonQueryAsync();

                    await using var qCmd = rawConn.CreateCommand();
                    qCmd.CommandText = "SELECT COUNT(*) FROM [Projects];";
                    var cnt = Convert.ToInt32(await qCmd.ExecuteScalarAsync());
                    Assert.Equal(1, cnt);

                    // Cross-tenant raw INSERT blocked by BLOCK PREDICATE
                    await using var badInsert = rawConn.CreateCommand();
                    badInsert.CommandText = "INSERT INTO [Projects] ([TenantId],[ProjectCode],[ClientId],[Description],[BaseCurrency],[StartDate],[EndDate],[ApproxBudget],[ProjectStatusId]) VALUES (2, 'RLS-BLOCK', 1, 'Blocked', 'EUR', GETUTCDATE(), GETUTCDATE(), 0, 1);";
                    await Assert.ThrowsAsync<SqlException>(() => badInsert.ExecuteNonQueryAsync());
                }
            }
            finally
            {
                SqlConnection.ClearAllPools();
                await using var masterConn = new SqlConnection(masterConnStr);
                await masterConn.OpenAsync();
                await using var dropCmd = masterConn.CreateCommand();
                dropCmd.CommandText = $"IF DB_ID(N'{tempDbName}') IS NOT NULL BEGIN ALTER DATABASE [{tempDbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{tempDbName}]; END";
                await dropCmd.ExecuteNonQueryAsync();
            }
        }
    }
}
