using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly ITokenService _tokenService;
        private readonly ITenantContext _tenantContext;
        private readonly ILogger<AuthController>? _logger;

        public AuthController(
            MyDmcDbContext context,
            ITokenService tokenService,
            ITenantContext? tenantContext = null,
            ILogger<AuthController>? logger = null)
        {
            _context = context;
            _tokenService = tokenService;
            _tenantContext = tenantContext ?? new TenantContext();
            _logger = logger;
        }

        private static string SanitizeInput(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            return raw
                .Replace("\u200B", string.Empty)
                .Replace("\u200C", string.Empty)
                .Replace("\u200D", string.Empty)
                .Replace("\uFEFF", string.Empty)
                .Trim();
        }

        private async Task EnsureSqlSessionBypassIfOpenAsync()
        {
            try
            {
                if (_context.Database.IsSqlServer())
                {
                    var conn = _context.Database.GetDbConnection();
                    if (conn.State == System.Data.ConnectionState.Open)
                    {
                        await using var cmd = conn.CreateCommand();
                        cmd.CommandText = "EXEC sys.sp_set_session_context @key = N'IsSuperAdminBypass', @value = 1, @read_only = 0;";
                        await cmd.ExecuteNonQueryAsync();
                    }
                }
            }
            catch
            {
                // Non-fatal: continue with EF Core bypass scope.
            }
        }

        private (string Email, string Role) GetActor()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? "system@uno-dmc.cz").Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return (email, role);
        }

        private bool IsAdministrator()
        {
            var (_, role) = GetActor();
            return role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Admin", StringComparison.OrdinalIgnoreCase);
        }

        // POST: api/Auth/login
        [HttpPost("login")]
        public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new LoginResponse
                {
                    Success = false,
                    Error = "Email and password are required."
                });
            }

            var cleanEmail = SanitizeInput(request.Email).ToLowerInvariant();
            var cleanPass = SanitizeInput(request.Password);

            User? matched;
            int activeTenantId;
            string activeTenantSlug;
            string smartAgentName;
            bool isPlatformLogin = request.IsPlatformLogin;

            if (isPlatformLogin)
            {
                using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-login");
                await EnsureSqlSessionBypassIfOpenAsync();
                var allUsers = await _context.Users.IgnoreQueryFilters().AsNoTracking().ToListAsync();
                matched = allUsers.FirstOrDefault(u =>
                    (u.Email.ToLowerInvariant() == cleanEmail || u.Email.Split('@', StringSplitOptions.None)[0].ToLowerInvariant() == cleanEmail) &&
                    u.Password == cleanPass &&
                    string.Equals(u.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase));

                if (matched == null)
                {
                    _logger?.LogWarning("Failed login attempt on platform scope for '{Email}': invalid SuperAdmin credentials.", cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Invalid platform SuperAdmin credentials."
                    });
                }
                if (!matched.IsActive)
                {
                    _logger?.LogWarning("Failed login attempt on platform scope for '{Email}': account deactivated.", cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Your account has been deactivated. Contact an administrator."
                    });
                }

                var homeTenant = await _context.PlatformTenants.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == matched.TenantId)
                    ?? await _context.PlatformTenants.AsNoTracking().OrderByDescending(t => t.IsPrimaryDefault).ThenBy(t => t.Id).FirstOrDefaultAsync();

                activeTenantId = homeTenant?.Id ?? matched.TenantId;
                activeTenantSlug = homeTenant?.Slug ?? "platform";
                smartAgentName = "DMSAgent.AI Smart Agent";
            }
            else if (!string.IsNullOrWhiteSpace(request.TenantSlug))
            {
                var requestedSlug = request.TenantSlug.Trim().ToLowerInvariant();
                using var bypass = _tenantContext.BeginSuperAdminBypassScope("tenant-locked-login");
                await EnsureSqlSessionBypassIfOpenAsync();
                var targetTenant = await _context.PlatformTenants.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Slug.ToLower() == requestedSlug && t.Status != "Archived");

                if (targetTenant == null)
                {
                    _logger?.LogWarning("Failed login attempt for slug '{Slug}' and '{Email}': organization workspace not found.", requestedSlug, cleanEmail);
                    return NotFound(new LoginResponse
                    {
                        Success = false,
                        Error = "Organization workspace not found."
                    });
                }

                var tenantUsers = await _context.Users.IgnoreQueryFilters().AsNoTracking()
                    .Where(u => u.TenantId == targetTenant.Id)
                    .ToListAsync();
                matched = tenantUsers.FirstOrDefault(u =>
                    (u.Email.ToLowerInvariant() == cleanEmail || u.Email.Split('@', StringSplitOptions.None)[0].ToLowerInvariant() == cleanEmail) &&
                    u.Password == cleanPass);

                if (matched != null && !matched.IsActive)
                {
                    _logger?.LogWarning("Failed login attempt for slug '{Slug}' and '{Email}': account deactivated.", requestedSlug, cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Your account has been deactivated. Contact an administrator."
                    });
                }

                if (matched == null)
                {
                    _logger?.LogWarning("Failed login attempt for slug '{Slug}' and '{Email}': invalid credentials for workspace.", requestedSlug, cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Invalid credentials for this organization workspace."
                    });
                }

                activeTenantId = targetTenant.Id;
                activeTenantSlug = targetTenant.Slug;
                smartAgentName = TenantLogoService.ExtractSmartAgentName(targetTenant.BrandingJson, targetTenant.DisplayName);
            }
            else
            {
                var candidates = await _context.Users.ToListAsync();
                matched = candidates.FirstOrDefault(u =>
                    (u.Email.ToLowerInvariant() == cleanEmail || u.Email.Split('@', StringSplitOptions.None)[0].ToLowerInvariant() == cleanEmail) &&
                    u.Password == cleanPass);

                if (matched != null && !matched.IsActive)
                {
                    _logger?.LogWarning("Failed login attempt on default tenant '{Slug}' for '{Email}': account deactivated.", _tenantContext.TenantSlug, cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Your account has been deactivated. Contact an administrator."
                    });
                }

                if (matched == null)
                {
                    _logger?.LogWarning("Failed login attempt on default tenant '{Slug}' for '{Email}': invalid credentials.", _tenantContext.TenantSlug, cleanEmail);
                    return Unauthorized(new LoginResponse
                    {
                        Success = false,
                        Error = "Invalid username or password. Please check your credentials."
                    });
                }

                activeTenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
                activeTenantSlug = string.IsNullOrWhiteSpace(_tenantContext.TenantSlug) ? "uno-dmc" : _tenantContext.TenantSlug;
                var tenantRow = await _context.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == activeTenantId);
                smartAgentName = TenantLogoService.ExtractSmartAgentName(tenantRow?.BrandingJson, tenantRow?.DisplayName ?? _tenantContext.DisplayName);
            }

            var token = _tokenService.GenerateToken(
                matched.Id,
                matched.Email,
                matched.Name,
                matched.Role,
                matched.GuideId,
                tenantNumericId: activeTenantId,
                tenantSlug: activeTenantSlug);

            return Ok(new LoginResponse
            {
                Success = true,
                Token = token,
                User = new UserSessionDto
                {
                    Email = matched.Email,
                    Name = matched.Name,
                    Role = matched.Role,
                    GuideId = matched.GuideId,
                    TenantId = activeTenantId,
                    TenantSlug = activeTenantSlug,
                    SmartAgentName = smartAgentName,
                    IsPlatformLogin = isPlatformLogin,
                    Token = token,
                    LoginTime = DateTime.UtcNow.ToString("o")
                }
            });
        }

        // GET: api/Auth/users
        [HttpGet("users")]
        public async Task<ActionResult<IEnumerable<User>>> GetUsers()
        {
            if (!IsAdministrator())
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators can view user accounts." });
            }

            var users = await _context.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync();
            foreach (var u in users)
            {
                u.Password = string.Empty;
            }
            return users;
        }

        // POST: api/Auth/users
        [HttpPost("users")]
        public async Task<ActionResult<User>> CreateUser([FromBody] User newUser)
        {
            if (!IsAdministrator())
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators can create user accounts." });
            }

            if (string.IsNullOrWhiteSpace(newUser.Email) || string.IsNullOrWhiteSpace(newUser.Password))
            {
                return BadRequest(new { error = "Email and Password are required." });
            }

            // Sprint M3 Quota Guard (MaxUsers)
            var capSvc = HttpContext?.RequestServices?.GetService<MyDmc.Api.Services.Platform.ITenantCapabilityService>();
            if (capSvc != null)
            {
                var q = await capSvc.CheckQuotaAsync(_tenantContext.TenantId, "MaxUsers");
                if (!q.Allowed)
                {
                    return StatusCode(402, new
                    {
                        code = "QuotaExceeded",
                        resource = q.Resource,
                        current = q.Current,
                        limit = q.Limit,
                        upgradePlan = q.UpgradePlan,
                        error = $"User quota exceeded ({q.Current}/{q.Limit}). Upgrade to {q.UpgradePlan} to add more users."
                    });
                }
            }

            var cleanEmail = newUser.Email.Trim().ToLower();
            var existing = await _context.Users.AnyAsync(u => u.Email.ToLower() == cleanEmail);
            if (existing)
            {
                return Conflict(new { error = "A user account with this email address already exists." });
            }

            newUser.Email = cleanEmail;
            newUser.Name = string.IsNullOrWhiteSpace(newUser.Name) ? cleanEmail.Split('@')[0] : newUser.Name.Trim();
            newUser.Role = string.IsNullOrWhiteSpace(newUser.Role) ? "Manager" : newUser.Role.Trim();
            newUser.IsActive = true;
            newUser.CreatedAt = DateTime.UtcNow;

            _context.Users.Add(newUser);
            await _context.SaveChangesAsync();

            var (actorEmail, actorRole) = GetActor();
            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "CREATE",
                EntityName = "User",
                EntityId = newUser.Id.ToString(),
                Summary = $"Created user {newUser.Email} with role {newUser.Role}",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            newUser.Password = string.Empty;
            return CreatedAtAction(nameof(GetUsers), new { id = newUser.Id }, newUser);
        }

        // PUT: api/Auth/users/{id}
        [HttpPut("users/{id}")]
        public async Task<IActionResult> UpdateUser(int id, [FromBody] User updatedUser)
        {
            if (!IsAdministrator())
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators can update user accounts." });
            }

            if (id != updatedUser.Id)
            {
                return BadRequest(new { error = "User ID mismatch." });
            }

            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new { error = "User account not found." });
            }

            var cleanEmail = updatedUser.Email.Trim().ToLower();
            var emailConflict = await _context.Users.AnyAsync(u => u.Email.ToLower() == cleanEmail && u.Id != id);
            if (emailConflict)
            {
                return Conflict(new { error = "Another user account is already using this email address." });
            }

            if (user.Role.Equals("Administrator", StringComparison.OrdinalIgnoreCase) &&
                (!updatedUser.IsActive || !updatedUser.Role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)))
            {
                int otherActiveAdmins = await _context.Users.CountAsync(u =>
                    u.Id != id && u.IsActive && u.Role.ToLower() == "administrator");
                if (otherActiveAdmins == 0)
                {
                    return BadRequest(new { error = "Cannot deactivate or demote the last active Administrator account." });
                }
            }

            string oldState = $"Role={user.Role}, IsActive={user.IsActive}";
            user.Name = updatedUser.Name;
            user.Email = cleanEmail;
            if (!string.IsNullOrWhiteSpace(updatedUser.Password))
            {
                user.Password = updatedUser.Password;
            }
            user.Role = updatedUser.Role;
            user.GuideId = updatedUser.GuideId;
            user.IsActive = updatedUser.IsActive;

            await _context.SaveChangesAsync();

            var (actorEmail, actorRole) = GetActor();
            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "UPDATE",
                EntityName = "User",
                EntityId = user.Id.ToString(),
                Summary = $"Updated user {user.Email} ({oldState} -> Role={user.Role}, IsActive={user.IsActive})",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // DELETE: api/Auth/users/{id}
        [HttpDelete("users/{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            if (!IsAdministrator())
            {
                return StatusCode(403, new { error = "Access Denied: Only Administrators can delete user accounts." });
            }

            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new { error = "User account not found." });
            }

            if (user.Role.Equals("Administrator", StringComparison.OrdinalIgnoreCase))
            {
                int otherActiveAdmins = await _context.Users.CountAsync(u =>
                    u.Id != id && u.IsActive && u.Role.ToLower() == "administrator");
                if (otherActiveAdmins == 0)
                {
                    return BadRequest(new { error = "Cannot delete the last active Administrator account." });
                }
            }

            string deletedEmail = user.Email;
            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            var (actorEmail, actorRole) = GetActor();
            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "DELETE",
                EntityName = "User",
                EntityId = id.ToString(),
                Summary = $"Deleted user {deletedEmail}",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // GET: api/Auth/profile
        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile()
        {
            var (actorEmail, actorRole) = GetActor();
            var user = await _context.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Email.ToLower() == actorEmail.ToLower());

            if (user == null)
            {
                return Ok(new { Email = actorEmail, Name = actorEmail, Role = actorRole, IsActive = true });
            }

            return Ok(new
            {
                user.Id,
                user.Email,
                user.Name,
                user.Role,
                user.GuideId,
                user.IsActive,
                user.CreatedAt
            });
        }

        // PUT: api/Auth/profile
        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest req)
        {
            var (actorEmail, _) = GetActor();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == actorEmail.ToLower());
            if (user == null)
            {
                return NotFound(new { error = "Authenticated user profile not found." });
            }

            if (!string.IsNullOrWhiteSpace(req.Name))
            {
                user.Name = req.Name.Trim();
            }
            if (!string.IsNullOrWhiteSpace(req.NewPassword))
            {
                user.Password = req.NewPassword.Trim();
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, user.Id, user.Email, user.Name, user.Role });
        }
    }

    public class UpdateProfileRequest
    {
        public string? Name { get; set; }
        public string? NewPassword { get; set; }
    }
}
