using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests
{
    public class UserManagementRbacTests
    {
        private class StubTokenService : ITokenService
        {
            public string GenerateToken(
                int userId, string email, string name, string role, int? guideId,
                TimeSpan? lifetime = null, int tenantNumericId = 1, string? tenantSlug = null, string? impersonationSessionId = null) =>
                $"tok-{userId}-{role}-t{tenantNumericId}";

            public UserTokenClaims? ValidateToken(string token) => null;
        }

        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"Sprint10_RBAC_{Guid.NewGuid()}")
                .Options;
            return new MyDmcDbContext(options);
        }

        private static AuthController BuildController(MyDmcDbContext db, string role, string email = "admin@uno-dmc.cz")
        {
            var controller = new AuthController(db, new StubTokenService())
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext()
                }
            };
            controller.HttpContext.Request.Headers["X-User-Role"] = role;
            controller.HttpContext.Request.Headers["X-User-Email"] = email;
            return controller;
        }

        [Fact]
        [Trait("Suite", "Sprint10RBAC")]
        public async Task UserManagement_EnforcesAdminOnlyRbac_InactiveBlock_And_LastAdminGuard()
        {
            using var db = CreateInMemoryDb();
            db.Users.AddRange(
                new User { Id = 1, Email = "admin@uno-dmc.cz", Password = "p1", Name = "Admin", Role = "Administrator", IsActive = true },
                new User { Id = 2, Email = "acct@uno-dmc.cz", Password = "p2", Name = "Acct", Role = "Accountant", IsActive = true },
                new User { Id = 3, Email = "disabled@uno-dmc.cz", Password = "p3", Name = "Disabled", Role = "Manager", IsActive = false }
            );
            await db.SaveChangesAsync();

            // Non-admin blocked 403
            var mgrCtrl = BuildController(db, "Manager", "mgr@uno-dmc.cz");
            var getForbidden = await mgrCtrl.GetUsers();
            var objRes = Assert.IsType<ObjectResult>(getForbidden.Result);
            Assert.Equal(403, objRes.StatusCode);

            // Inactive user login blocked 401
            var loginRes = await mgrCtrl.Login(new LoginRequest { Email = "disabled@uno-dmc.cz", Password = "p3" });
            var unauth = Assert.IsType<UnauthorizedObjectResult>(loginRes.Result);
            var payload = Assert.IsType<LoginResponse>(unauth.Value);
            Assert.False(payload.Success);
            Assert.Contains("deactivated", payload.Error, StringComparison.OrdinalIgnoreCase);

            // Admin cannot delete last active Administrator
            var adminCtrl = BuildController(db, "Administrator", "admin@uno-dmc.cz");
            var delLast = await adminCtrl.DeleteUser(1);
            Assert.IsType<BadRequestObjectResult>(delLast);

            // Admin updating user writes AuditLog and strips passwords in GetUsers
            var okGet = await adminCtrl.GetUsers();
            Assert.All(okGet.Value!, u => Assert.Equal(string.Empty, u.Password));

            var updateRes = await adminCtrl.UpdateUser(2, new User
            {
                Id = 2,
                Email = "acct@uno-dmc.cz",
                Name = "Acct Updated",
                Role = "Accountant",
                IsActive = false
            });
            Assert.IsType<NoContentResult>(updateRes);
            Assert.Contains(db.AuditLogs, a => a.EntityName == "User" && a.Action == "UPDATE");
        }
    }
}
