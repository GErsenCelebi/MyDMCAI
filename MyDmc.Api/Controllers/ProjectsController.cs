using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Controllers
{
    public sealed class UpdateProjectStatusRequest
    {
        public int ProjectStatusId { get; set; }
    }

    [Route("api/[controller]")]
    [ApiController]
    public class ProjectsController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IStorageService _storageService;

        public ProjectsController(MyDmcDbContext context, IStorageService storageService)
        {
            _context = context;
            _storageService = storageService;
        }

        [HttpGet("debug-env")]
        public ActionResult GetDebugEnv([FromServices] IWebHostEnvironment env)
        {
            var role = Request?.Headers["X-User-Role"].FirstOrDefault();
            if (!string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Forbidden: Only Administrators can access diagnostic environment details." });
            }

            return Ok(new {
                ContentRoot = env.ContentRootPath,
                WebRoot = env.WebRootPath,
                WebRootExists = System.IO.Directory.Exists(env.WebRootPath ?? ""),
                WebRootFiles = System.IO.Directory.Exists(env.WebRootPath ?? "") ? System.IO.Directory.GetFiles(env.WebRootPath) : new string[0],
                WebRootDirectories = System.IO.Directory.Exists(env.WebRootPath ?? "") ? System.IO.Directory.GetDirectories(env.WebRootPath) : new string[0],
                CurrentDirectory = System.IO.Directory.GetCurrentDirectory(),
                BaseDirectory = AppContext.BaseDirectory
            });
        }

        [HttpGet("storage-audit")]
        public ActionResult AuditLocalStorage([FromServices] IWebHostEnvironment env)
        {
            if (!string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Administrator", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Only Administrators can audit server storage." });
            }
            var root = _storageService != null ? _storageService.GetRootPath() : Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "Storage");
            if (!Directory.Exists(root)) return Ok(new { exists = false, root });
            var projects = Directory.GetDirectories(root).Select(p => new {
                projectName = Path.GetFileName(p),
                tours = Directory.GetDirectories(p).Select(t => Path.GetFileName(t)).ToList()
            }).ToList();
            return Ok(new { exists = true, root, projects });
        }

        [HttpPost("storage-resync-all")]
        public async Task<ActionResult> ResyncAllLocalStorage()
        {
            var tours = await _context.Tours.Include(t => t.Project).ToListAsync();
            int ensured = 0;
            foreach (var t in tours)
            {
                var pCode = t.Project?.ProjectCode ?? $"Project_{t.ProjectId}";
                var tCode = t.TourCode ?? $"Tour_{t.Id}";
                _storageService.EnsureTourFolders(pCode, tCode);
                ensured++;
            }
            return Ok(new { ensuredTours = ensured });
        }

        [HttpPost("storage-cleanup")]
        public async Task<ActionResult> CleanupLocalStorage([FromServices] IWebHostEnvironment env)
        {
            var root = _storageService != null ? _storageService.GetRootPath() : Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "Storage");
            if (!Directory.Exists(root)) return Ok(new { message = "Storage root does not exist." });

            var validProjects = await _context.Projects.Select(p => p.ProjectCode.Trim().ToLower()).ToListAsync();
            var validTours = await _context.Tours.Select(t => t.TourCode.Trim().ToLower()).ToListAsync();

            var deletedDirs = new List<string>();
            foreach (var projDir in Directory.GetDirectories(root))
            {
                var pName = Path.GetFileName(projDir);
                var normP = pName.Replace("-", " ").Trim().ToLower();
                var normPStrict = pName.Trim().ToLower();
                if (!validProjects.Contains(normP) && !validProjects.Contains(normPStrict))
                {
                    Directory.Delete(projDir, true);
                    deletedDirs.Add($"Project: {pName}");
                    continue;
                }
                foreach (var tourDir in Directory.GetDirectories(projDir))
                {
                    var tName = Path.GetFileName(tourDir);
                    var normT = tName.Replace("-", " ").Trim().ToLower();
                    var normTStrict = tName.Trim().ToLower();
                    if (!validTours.Contains(normT) && !validTours.Contains(normTStrict))
                    {
                        Directory.Delete(tourDir, true);
                        deletedDirs.Add($"Tour: {pName}/{tName}");
                    }
                }
            }
            return Ok(new { deletedCount = deletedDirs.Count, deletedDirs });
        }

        [HttpGet("diagnose-uploads")]
        public ActionResult DiagnoseUploads([FromServices] IWebHostEnvironment env)
        {
            if (!string.Equals(Request.Headers["X-User-Role"].FirstOrDefault(), "Administrator", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Only Administrators can access storage diagnostics." });
            }
            var contentRoot = env.ContentRootPath;
            var webRoot = env.WebRootPath ?? Path.Combine(contentRoot, "wwwroot");

            var pathsToCheck = new[]
            {
                Path.Combine(contentRoot, "uploads"),
                Path.Combine(webRoot, "uploads"),
                Path.Combine(contentRoot, "wwwroot", "uploads"),
                Path.Combine(contentRoot, "Storage"),
                Path.Combine(webRoot, "Storage")
            };

            var dirStatus = new List<object>();
            foreach (var p in pathsToCheck)
            {
                if (Directory.Exists(p))
                {
                    var allFiles = Directory.GetFiles(p, "*", SearchOption.AllDirectories).Select(f => new
                    {
                        path = f,
                        name = Path.GetFileName(f),
                        length = new FileInfo(f).Length,
                        created = new FileInfo(f).CreationTimeUtc
                    }).ToList();
                    dirStatus.Add(new { path = p, exists = true, fileCount = allFiles.Count, files = allFiles });
                }
                else
                {
                    dirStatus.Add(new { path = p, exists = false });
                }
            }

            var parent = Directory.GetParent(contentRoot)?.FullName;
            var parentDirs = parent != null && Directory.Exists(parent) ? Directory.GetDirectories(parent).ToList() : new List<string>();
            var parentFiles = parent != null && Directory.Exists(parent) ? Directory.GetFiles(parent).ToList() : new List<string>();

            // Also search all drives or parent for any files with extension .jpeg, .pdf, .xlsx
            var sampleMatches = new List<string>();
            if (parent != null && Directory.Exists(parent))
            {
                try
                {
                    sampleMatches = Directory.GetFiles(parent, "*doklad*", SearchOption.AllDirectories).ToList();
                }
                catch { }
            }

            return Ok(new { 
                directories = dirStatus, 
                parent = parent, 
                parentDirs = parentDirs,
                privateFiles = Directory.Exists(@"D:\Sites\site84253\private") ? Directory.GetFiles(@"D:\Sites\site84253\private", "*", SearchOption.AllDirectories).ToList() : new List<string>(), 
                parentFiles = parentFiles,
                dokladMatches = sampleMatches,
                apiToursChecks = new {
                    apiUnderContentRoot = Directory.Exists(Path.Combine(contentRoot, "api")) ? Directory.GetFiles(Path.Combine(contentRoot, "api"), "*.*", SearchOption.AllDirectories).ToList() : new List<string>(),
                    apiUnderWebRoot = Directory.Exists(Path.Combine(webRoot, "api")) ? Directory.GetFiles(Path.Combine(webRoot, "api"), "*.*", SearchOption.AllDirectories).ToList() : new List<string>(),
                    allDirsMatchingToursOrApi = Directory.GetDirectories(contentRoot, "*", SearchOption.AllDirectories)
                        .Where(d => Path.GetFileName(d).Equals("api", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(d).Equals("tours", StringComparison.OrdinalIgnoreCase))
                        .Select(d => new { dir = d, files = Directory.GetFiles(d, "*.*", SearchOption.AllDirectories).ToList() })
                        .ToList()
                },
                allServerMediaFiles = Directory.GetFiles(contentRoot, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                    .Select(f => new { path = f, name = Path.GetFileName(f), length = new FileInfo(f).Length, created = new FileInfo(f).CreationTimeUtc })
                    .ToList() 
            });
        }

        // GET: api/Projects
        [HttpGet]
        public async Task<IActionResult> GetProjects()
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not authorized to view the projects directory." });
            }
            try
            {
                var projects = await _context.Projects
                    .Include(p => p.Client)
                    .Include(p => p.Tours)
                    .Include(p => p.ProjectStatus)
                    .OrderByDescending(p => p.Id)
                    .Select(p => new
                    {
                        p.Id,
                        p.ProjectCode,
                        p.ClientId,
                        ClientName = p.Client != null ? p.Client.Name : "",
                        p.ProjectStatusId,
                        p.StartDate,
                        p.EndDate,
                        p.Description,
                        p.ApproxBudget,
                        ProjectStatus = p.ProjectStatus != null ? p.ProjectStatus.Name : "",
                        StatusColor = p.ProjectStatus != null ? p.ProjectStatus.Name : "",
                        ToursCount = p.Tours.Count(),
                        TourCount = p.Tours.Count()
                    }).ToListAsync();

                return Ok(projects);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { 
                    error = ex.Message, 
                    innerError = ex.InnerException?.Message,
                    stackTrace = ex.StackTrace 
                });
            }
        }

        // GET: api/Projects/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Project>> GetProject(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                int? guideId = null;
                if (int.TryParse(Request?.Headers["X-User-Guide-Id"].FirstOrDefault(), out var parsedGId)) guideId = parsedGId;
                else
                {
                    var userEmail = Request?.Headers["X-User-Email"].FirstOrDefault()?.Trim().ToLower();
                    if (!string.IsNullOrEmpty(userEmail))
                    {
                        var dbUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == userEmail || u.Email.Split('@')[0].ToLower() == userEmail);
                        if (dbUser != null) guideId = dbUser.GuideId;
                    }
                }

                bool hasAssignedTour = guideId.HasValue && await _context.Tours.AnyAsync(t => t.ProjectId == id && t.TourServices.Any(ts => ts.GuideId == guideId.Value));
                if (!hasAssignedTour)
                {
                    return StatusCode(403, new { error = "Guides are only permitted to view projects containing their assigned tours." });
                }
            }
            var project = await _context.Projects
                .Include(p => p.Client)
                .Include(p => p.ProjectStatus)
                .Include(p => p.Tours!)
                    .ThenInclude(t => t.TourStatus)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (project == null)
            {
                return NotFound();
            }

            return project;
        }

        // POST: api/Projects
        [HttpPost]
        public async Task<ActionResult<Project>> PostProject(Project project)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify projects." });
            }
            // Ensure client exists
            if (!await _context.Clients.AnyAsync(c => c.Id == project.ClientId))
            {
                var client = await _context.Clients.FirstOrDefaultAsync();
                if (client == null)
                {
                    client = new Client { Name = "Default Client", Location = "Global" };
                    _context.Clients.Add(client);
                    await _context.SaveChangesAsync();
                }
                project.ClientId = client.Id;
            }

            // Clear detached navigation property and ensure ProjectStatusId belongs to this tenant
            project.ProjectStatus = null;
            if (!await _context.ProjectStatuses.AnyAsync(s => s.Id == project.ProjectStatusId))
            {
                var defaultStatus = await _context.ProjectStatuses.OrderBy(s => s.OrderIndex).FirstOrDefaultAsync();
                if (defaultStatus == null)
                {
                    var defaults = new List<ProjectStatus>
                    {
                        new ProjectStatus { Name = "Draft", OrderIndex = 1 },
                        new ProjectStatus { Name = "Planning", OrderIndex = 2 },
                        new ProjectStatus { Name = "Active", OrderIndex = 3 },
                        new ProjectStatus { Name = "On Hold", OrderIndex = 4 },
                        new ProjectStatus { Name = "Completed", OrderIndex = 5 },
                        new ProjectStatus { Name = "Cancelled", OrderIndex = 6 }
                    };
                    _context.ProjectStatuses.AddRange(defaults);
                    await _context.SaveChangesAsync();
                    defaultStatus = defaults[0];
                }
                project.ProjectStatusId = defaultStatus.Id;
            }

            _context.Projects.Add(project);
            await _context.SaveChangesAsync();

            // Ensure project storage folder is created automatically on local server and Google Drive
            if (!string.IsNullOrWhiteSpace(project.ProjectCode) && _storageService != null)
            {
                await _storageService.EnsureProjectFolderAsync(project.ProjectCode);
            }

            return CreatedAtAction(nameof(GetProject), new { id = project.Id }, project);
        }

        // PATCH: api/Projects/5/status
        [HttpPatch("{id:int}/status")]
        public async Task<IActionResult> UpdateProjectStatus(int id, [FromBody] UpdateProjectStatusRequest request)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify projects." });
            }

            var existing = await _context.Projects.FirstOrDefaultAsync(p => p.Id == id);
            if (existing == null)
            {
                return NotFound(new { error = "Project not found." });
            }

            var targetStatus = await _context.ProjectStatuses.FirstOrDefaultAsync(s => s.Id == request.ProjectStatusId);
            if (targetStatus == null)
            {
                return BadRequest(new { error = "Invalid project status for this organization." });
            }

            existing.ProjectStatusId = targetStatus.Id;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                id = existing.Id,
                projectStatusId = existing.ProjectStatusId,
                projectStatus = targetStatus.Name
            });
        }

        // PUT: api/Projects/5
        [HttpPut("{id}")]
        public async Task<IActionResult> PutProject(int id, Project project)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to modify projects." });
            }
            if (id != project.Id)
            {
                return BadRequest();
            }

            var existing = await _context.Projects.FirstOrDefaultAsync(p => p.Id == id);
            if (existing == null)
            {
                return NotFound();
            }

            if (project.ProjectStatusId > 0 && project.ProjectStatusId != existing.ProjectStatusId)
            {
                var statusExists = await _context.ProjectStatuses.AnyAsync(s => s.Id == project.ProjectStatusId);
                if (!statusExists)
                {
                    return BadRequest(new { error = "Invalid project status for this organization." });
                }
            }

            // Copy mutable scalar fields while preserving existing.TenantId (Ring 1 / Ring 4 RLS safety)
            existing.ProjectCode = project.ProjectCode;
            if (project.ClientId > 0) existing.ClientId = project.ClientId;
            if (project.StartDate != default) existing.StartDate = project.StartDate;
            if (project.EndDate != default) existing.EndDate = project.EndDate;
            existing.Description = project.Description ?? string.Empty;
            existing.ApproxBudget = project.ApproxBudget;
            if (!string.IsNullOrWhiteSpace(project.BaseCurrency)) existing.BaseCurrency = project.BaseCurrency;
            if (project.ProjectStatusId > 0) existing.ProjectStatusId = project.ProjectStatusId;
            if (project.CustomFieldsJson != null) existing.CustomFieldsJson = project.CustomFieldsJson;

            try
            {
                await _context.SaveChangesAsync();
                if (!string.IsNullOrWhiteSpace(existing.ProjectCode) && _storageService != null)
                {
                    await _storageService.EnsureProjectFolderAsync(existing.ProjectCode);
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!ProjectExists(id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }

            return NoContent();
        }

        // DELETE: api/Projects/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteProject(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to delete projects." });
            }
            var userRole = Request?.Headers["X-User-Role"].FirstOrDefault() ?? "";
            if (!string.IsNullOrEmpty(userRole) && !string.Equals(userRole, "Administrator", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Only Administrators are authorized to delete projects." });
            }

            var project = await _context.Projects
                .Include(p => p.Tours)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (project == null)
            {
                return NotFound();
            }

            if (project.Tours != null && project.Tours.Any())
            {
                var tourIds = project.Tours.Select(t => t.Id).ToList();

                var services = await _context.TourServices.Where(s => tourIds.Contains(s.TourId)).ToListAsync();
                if (services.Any()) _context.TourServices.RemoveRange(services);

                var bookings = await _context.Bookings.Where(b => tourIds.Contains(b.TourId)).ToListAsync();
                if (bookings.Any()) _context.Bookings.RemoveRange(bookings);

                var passengers = await _context.Passengers.Where(p => tourIds.Contains(p.TourId)).ToListAsync();
                if (passengers.Any()) _context.Passengers.RemoveRange(passengers);

                var invoices = await _context.Invoices.Where(i => i.ProjectId == id || (i.TourId.HasValue && tourIds.Contains(i.TourId.Value))).ToListAsync();
                if (invoices.Any()) _context.Invoices.RemoveRange(invoices);

                var allocs = await _context.PaymentAllocations.Where(a => a.ProjectId == id || (a.TourId.HasValue && tourIds.Contains(a.TourId.Value))).ToListAsync();
                if (allocs.Any()) _context.PaymentAllocations.RemoveRange(allocs);

                var projMiles = await _context.CashflowMilestones.Where(m => m.ProjectId == id || (m.TourId.HasValue && tourIds.Contains(m.TourId.Value))).ToListAsync();
                if (projMiles.Any()) _context.CashflowMilestones.RemoveRange(projMiles);

                var attachments = await _context.TourAttachments.Where(a => tourIds.Contains(a.TourId)).ToListAsync();
                if (attachments.Any()) _context.TourAttachments.RemoveRange(attachments);

                var excursionSales = await _context.TourExcursionSales.Where(s => tourIds.Contains(s.TourId)).ToListAsync();
                if (excursionSales.Any()) _context.TourExcursionSales.RemoveRange(excursionSales);

                _context.Tours.RemoveRange(project.Tours);
            }

            var itineraries = await _context.ProjectItineraries.Where(i => i.ProjectId == id).ToListAsync();
            if (itineraries.Any()) _context.ProjectItineraries.RemoveRange(itineraries);

            _context.Projects.Remove(project);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // GET: api/Projects/5063/finance-summary
        [HttpGet("{id}/finance-summary")]
        public async Task<IActionResult> GetProjectFinanceSummary(int id)
        {
            if (string.Equals(Request?.Headers["X-User-Role"].FirstOrDefault(), "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to access project finance summaries." });
            }

            var svc = new ProjectFinanceAggregationService(_context);
            var summary = await svc.BuildProjectFinanceSummaryAsync(id);
            if (summary == null) return NotFound(new { error = $"Project #{id} not found." });
            return Ok(summary);
        }

        // POST: api/Projects/5063/deposit-pool
        [HttpPost("{id}/deposit-pool")]
        public async Task<IActionResult> RecordProjectUmbrellaDeposit(int id, [FromBody] RecordUmbrellaDepositRequest request)
        {
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            if (string.Equals(role, "Guide", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new { error = "Guides are not permitted to record umbrella deposits." });
            }

            try
            {
                var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "accountant@uno-dmc.cz";
                var allocSvc = new PaymentAllocationService(_context);
                var umbrella = await allocSvc.RecordUmbrellaDepositAsync(id, request, actorEmail);
                return StatusCode(201, umbrella);
            }
            catch (AllocationValidationException ex)
            {
                return StatusCode(ex.StatusCode, new { code = ex.Code, error = ex.Message });
            }
        }

        private bool ProjectExists(int id)
        {
            return _context.Projects.Any(e => e.Id == id);
        }
    }
}
