using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    [Route("api/tours/{tourId}/attachments")]
    [ApiController]
    public class TourAttachmentsController : ControllerBase
    {
        private readonly MyDmcDbContext _context;
        private readonly IWebHostEnvironment _env;
        private readonly IStorageService _storageService;
        private readonly IGoogleDriveStorageService _driveStorage;
        private readonly ILogger<TourAttachmentsController> _logger;

        private static readonly FileExtensionContentTypeProvider _contentTypeProvider = CreateContentTypeProvider();

        private static FileExtensionContentTypeProvider CreateContentTypeProvider()
        {
            var provider = new FileExtensionContentTypeProvider();
            provider.Mappings[".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            provider.Mappings[".xls"] = "application/vnd.ms-excel";
            provider.Mappings[".xlsm"] = "application/vnd.ms-excel.sheet.macroEnabled.12";
            provider.Mappings[".ods"] = "application/vnd.oasis.opendocument.spreadsheet";
            provider.Mappings[".csv"] = "text/csv";
            provider.Mappings[".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
            provider.Mappings[".doc"] = "application/msword";
            provider.Mappings[".webp"] = "image/webp";
            provider.Mappings[".heic"] = "image/heic";
            provider.Mappings[".heif"] = "image/heif";
            provider.Mappings[".eml"] = "message/rfc822";
            provider.Mappings[".msg"] = "application/vnd.ms-outlook";
            provider.Mappings[".md"] = "text/markdown";
            provider.Mappings[".log"] = "text/plain";
            return provider;
        }

        private static string ResolveContentType(string? storedType, string fileName)
        {
            if (!string.IsNullOrWhiteSpace(storedType) &&
                !storedType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
                !storedType.Equals("binary/octet-stream", StringComparison.OrdinalIgnoreCase))
            {
                return storedType.Trim();
            }

            if (!string.IsNullOrWhiteSpace(fileName) && _contentTypeProvider.TryGetContentType(fileName, out var inferred))
            {
                return inferred;
            }

            return "application/octet-stream";
        }

        private readonly MyDmc.Api.Services.Storage.ITenantStorageAdapter? _tenantStorage;
        private readonly IInvoiceAttachmentAiProcessor? _aiProcessor;
        private readonly ITenantContext? _tenantContext;

        public TourAttachmentsController(
            MyDmcDbContext context,
            IWebHostEnvironment env,
            IStorageService storageService,
            IGoogleDriveStorageService driveStorage,
            ILogger<TourAttachmentsController> logger,
            MyDmc.Api.Services.Storage.ITenantStorageAdapter? tenantStorage = null,
            IInvoiceAttachmentAiProcessor? aiProcessor = null,
            ITenantContext? tenantContext = null)
        {
            _context = context;
            _env = env;
            _storageService = storageService;
            _driveStorage = driveStorage;
            _logger = logger;
            _tenantStorage = tenantStorage;
            _aiProcessor = aiProcessor;
            _tenantContext = tenantContext;
        }

        private FinanceActorInfo ResolveActor()
        {
            int? uid = null;
            if (int.TryParse(Request?.Headers["X-User-Id"].FirstOrDefault(), out var p)) uid = p;
            var rawName = Request?.Headers["X-User-Name"].FirstOrDefault();
            var name = !string.IsNullOrWhiteSpace(rawName) ? Uri.UnescapeDataString(rawName) : (User?.Identity?.Name ?? "User");
            var email = Request?.Headers["X-User-Email"].FirstOrDefault() ?? string.Empty;
            var role = Request?.Headers["X-User-Role"].FirstOrDefault() ?? "User";
            return new FinanceActorInfo(uid, name, email, role);
        }

        // GET: api/tours/5/attachments
        [HttpGet]
        public async Task<ActionResult<IEnumerable<TourAttachment>>> GetAttachments(int tourId)
        {
            return await _context.TourAttachments
                .Where(a => a.TourId == tourId)
                .OrderByDescending(a => a.UploadedAt)
                .ToListAsync();
        }

        // POST: api/tours/5/attachments
        [HttpPost]
        public async Task<IActionResult> UploadAttachment(
            int tourId,
            [FromForm] IFormFile file,
            [FromForm] string? description,
            [FromForm] bool autoProcessInvoice = true,
            [FromForm] bool markAsPaid = true,
            [FromForm] bool learnAlias = true,
            [FromForm] int? targetTourServiceId = null,
            [FromForm] decimal? overrideAmount = null,
            [FromForm] string? overrideSupplierName = null)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest("No file was uploaded.");
            }

            var resolvedContentType = ResolveContentType(file.ContentType, file.FileName);
            var tour = await _context.Tours.Include(t => t.Project).FirstOrDefaultAsync(t => t.Id == tourId);
            string targetPath;

            if (tour != null)
            {
                var projectCode = tour.Project?.ProjectCode ?? $"Project_{tour.ProjectId}";
                var tourCode = tour.TourCode ?? $"Tour_{tour.Id}";
                var (_, _, invoiceDir) = _storageService.EnsureTourFolders(projectCode, tourCode);

                var safeFileName = Path.GetFileName(file.FileName);
                targetPath = Path.Combine(invoiceDir, safeFileName);

                using (var stream = new FileStream(targetPath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }

                // Also keep a copy in wwwroot/uploads/tours/{tourId} for local web fallback
                try
                {
                    var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
                    var uploadsDir = Path.Combine(webRoot, "uploads", "tours", tourId.ToString());
                    if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);
                    var fallbackPath = Path.Combine(uploadsDir, safeFileName);
                    System.IO.File.Copy(targetPath, fallbackPath, true);
                }
                catch { }

                // Stream directly to Google Drive per original plan
                try
                {
                    if (_driveStorage.IsConfigured)
                    {
                        var (_, _, _, invoiceFolderId) = await _driveStorage.EnsureTourFoldersAsync(projectCode, tourCode);
                        if (!string.IsNullOrEmpty(invoiceFolderId))
                        {
                            using var uploadStream = new FileStream(targetPath, FileMode.Open, FileAccess.Read);
                            await _driveStorage.UploadFileAsync(invoiceFolderId, safeFileName, resolvedContentType, uploadStream);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to stream uploaded file to Google Drive: {Message}", ex.Message);
                }
            }
            else
            {
                var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
                var uploadsDir = Path.Combine(webRoot, "uploads", "tours", tourId.ToString());

                if (!Directory.Exists(uploadsDir))
                {
                    Directory.CreateDirectory(uploadsDir);
                }

                var uniqueFileName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
                targetPath = Path.Combine(uploadsDir, uniqueFileName);

                using (var stream = new FileStream(targetPath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }
            }

            var attachment = new TourAttachment
            {
                TourId = tourId,
                FileName = file.FileName,
                FilePath = targetPath,
                FileType = resolvedContentType,
                FileSize = file.Length,
                Description = description,
                UploadedAt = DateTime.UtcNow
            };

            _context.TourAttachments.Add(attachment);
            await _context.SaveChangesAsync();

            // Sprint M12 (#88): AI Invoice Attachment Reviewer (auto-categorize, match or auto-add TourService, mark Paid/Done)
            AiInvoiceResolutionDto? aiResolution = null;
            if (autoProcessInvoice && _aiProcessor != null)
            {
                try
                {
                    var tid = _tenantContext?.TenantId > 0 ? _tenantContext.TenantId : 1;
                    aiResolution = await _aiProcessor.ProcessAttachmentAsync(
                        tid,
                        tourId,
                        attachment,
                        targetPath,
                        new ProcessInvoiceAttachmentOptions(
                            MarkAsPaid: markAsPaid,
                            LearnAlias: learnAlias,
                            TargetTourServiceId: targetTourServiceId,
                            OverrideAmount: overrideAmount,
                            OverrideSupplierName: overrideSupplierName),
                        ResolveActor());
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Non-fatal AI invoice attachment review skipped for attachment {Id}", attachment.Id);
                }
            }

            if (aiResolution != null)
            {
                return Ok(new
                {
                    attachment.Id,
                    attachment.TourId,
                    attachment.FileName,
                    attachment.FilePath,
                    attachment.FileType,
                    attachment.FileSize,
                    attachment.Description,
                    attachment.UploadedAt,
                    aiResolution
                });
            }

            return Ok(attachment);
        }

        // POST: api/tours/{tourId}/attachments/{attachmentId}/undo-ai-resolution
        [HttpPost("{attachmentId:int}/undo-ai-resolution")]
        public async Task<IActionResult> UndoAiResolution(int tourId, int attachmentId, CancellationToken ct)
        {
            if (_aiProcessor == null) return BadRequest(new { error = "AI invoice processor unavailable." });
            var tid = _tenantContext?.TenantId > 0 ? _tenantContext.TenantId : 1;
            var res = await _aiProcessor.UndoResolutionAsync(tid, tourId, attachmentId, ResolveActor(), ct);
            if (!res.Success) return NotFound(new { error = res.Error });
            return Ok(new { undone = true, attachmentId });
        }

        // PATCH: api/tours/{tourId}/attachments/{attachmentId}/recategorize
        [HttpPatch("{attachmentId:int}/recategorize")]
        public async Task<IActionResult> RecategorizeResolvedService(int tourId, int attachmentId, [FromBody] RecategorizeServiceRequest req, CancellationToken ct)
        {
            if (_aiProcessor == null) return BadRequest(new { error = "AI invoice processor unavailable." });
            var tid = _tenantContext?.TenantId > 0 ? _tenantContext.TenantId : 1;
            var res = await _aiProcessor.RecategorizeServiceAsync(tid, req.TourServiceId, req.NewServiceCategoryId, ct);
            if (!res.Success) return NotFound(new { error = res.Error });
            return Ok(new { updated = true, req.TourServiceId, req.NewServiceCategoryId });
        }

        public sealed record RecategorizeServiceRequest(int TourServiceId, int NewServiceCategoryId);

        // Helper to resolve full path from either UNO_storage, wwwroot, or Google Drive on-demand
        private async Task<(TourAttachment attachment, string fullPath)?> ResolveAttachmentPath(int tourId, int id)
        {
            var attachment = await _context.TourAttachments.FirstOrDefaultAsync(a => a.Id == id && a.TourId == tourId);
            if (attachment == null) return null;

            string fullPath = attachment.FilePath;

            // 0. Check jailed tenant storage + transparent legacy wwwroot/Storage fallback (Tenant #001)
            if (_tenantStorage != null)
            {
                try
                {
                    var tourMeta = await _context.Tours.Include(t => t.Project).FirstOrDefaultAsync(t => t.Id == tourId);
                    var pCode = _tenantStorage.SanitizeSegment(tourMeta?.Project?.ProjectCode ?? $"Project_{tourMeta?.ProjectId ?? 0}");
                    var tCode = _tenantStorage.SanitizeSegment(tourMeta?.TourCode ?? $"Tour_{tourId}");
                    var safeName = Path.GetFileName(attachment.FileName);
                    var jailedOrLegacy = _tenantStorage.ResolveExistingFilePath(
                        fullPath,
                        pCode, tCode, "Invoice", safeName);
                    if (!string.IsNullOrEmpty(jailedOrLegacy) && new FileInfo(jailedOrLegacy).Length > 0)
                    {
                        return (attachment, jailedOrLegacy);
                    }
                }
                catch (MyDmc.Common.Security.TenantSecurityException)
                {
                    return null;
                }
            }

            // 1. Direct path check
            if (System.IO.File.Exists(fullPath) && new FileInfo(fullPath).Length > 0)
            {
                return (attachment, fullPath);
            }

            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var contentRoot = _env.ContentRootPath;
            var fileName = attachment.FileName;
            var cleanPath = attachment.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var justName = Path.GetFileName(attachment.FilePath);

            // 2. Candidate paths in webRoot and contentRoot
            var candidatePaths = new List<string>
            {
                Path.Combine(webRoot, cleanPath),
                Path.Combine(contentRoot, cleanPath),
                Path.Combine(webRoot, "uploads", "tours", tourId.ToString(), fileName),
                Path.Combine(contentRoot, "uploads", "tours", tourId.ToString(), fileName),
                Path.Combine(webRoot, "uploads", "tours", tourId.ToString(), justName),
                Path.Combine(contentRoot, "uploads", "tours", tourId.ToString(), justName)
            };

            var tour = await _context.Tours.Include(t => t.Project).FirstOrDefaultAsync(t => t.Id == tourId);
            string projectCode = tour?.Project?.ProjectCode ?? $"Project_{tour?.ProjectId ?? 0}";
            string tourCode = tour?.TourCode ?? $"Tour_{tourId}";
            string invoiceDir = "";

            if (tour != null)
            {
                var (_, impDir, invDir) = _storageService.EnsureTourFolders(projectCode, tourCode);
                invoiceDir = invDir;
                candidatePaths.Add(Path.Combine(invoiceDir, fileName));
                candidatePaths.Add(Path.Combine(invoiceDir, justName));
                candidatePaths.Add(Path.Combine(impDir, fileName));
                candidatePaths.Add(Path.Combine(impDir, justName));

                var altStorage = Path.Combine(contentRoot, "Storage", _storageService.SanitizeFolderName(projectCode), _storageService.SanitizeFolderName(tourCode), "Invoice");
                candidatePaths.Add(Path.Combine(altStorage, fileName));
                candidatePaths.Add(Path.Combine(altStorage, justName));
                var altImport = Path.Combine(contentRoot, "Storage", _storageService.SanitizeFolderName(projectCode), _storageService.SanitizeFolderName(tourCode), "Import");
                candidatePaths.Add(Path.Combine(altImport, fileName));
                candidatePaths.Add(Path.Combine(altImport, justName));
            }

            foreach (var cand in candidatePaths)
            {
                if (System.IO.File.Exists(cand) && new FileInfo(cand).Length > 0)
                {
                    return (attachment, cand);
                }
            }

            // 3. Scan directories
            var dirsToScan = new List<string>
            {
                Path.Combine(webRoot, "uploads", "tours", tourId.ToString()),
                Path.Combine(contentRoot, "uploads", "tours", tourId.ToString())
            };
            if (!string.IsNullOrEmpty(invoiceDir)) dirsToScan.Add(invoiceDir);

            foreach (var dir in dirsToScan)
            {
                if (Directory.Exists(dir))
                {
                    var found = Directory.GetFiles(dir, $"*{fileName}*").FirstOrDefault();
                    if (found != null && System.IO.File.Exists(found) && new FileInfo(found).Length > 0)
                    {
                        return (attachment, found);
                    }
                }
            }

            // 4. Fallback to Google Drive: download on-demand!
            if (_driveStorage.IsConfigured && tour != null)
            {
                try
                {
                    var (_, _, _, invoiceFolderId) = await _driveStorage.EnsureTourFoldersAsync(projectCode, tourCode);
                    if (!string.IsNullOrEmpty(invoiceFolderId))
                    {
                        if (string.IsNullOrEmpty(invoiceDir))
                        {
                            var (_, _, invDir) = _storageService.EnsureTourFolders(projectCode, tourCode);
                            invoiceDir = invDir;
                        }

                        var destPath = Path.Combine(invoiceDir, fileName);
                        using var memStream = new MemoryStream();
                        bool downloaded = await _driveStorage.DownloadFileByNameAsync(invoiceFolderId, fileName, memStream);
                        if (downloaded)
                        {
                            memStream.Position = 0;
                            using (var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                            {
                                await memStream.CopyToAsync(fileStream);
                            }

                            try
                            {
                                var uploadsDir = Path.Combine(webRoot, "uploads", "tours", tourId.ToString());
                                if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);
                                System.IO.File.Copy(destPath, Path.Combine(uploadsDir, fileName), true);
                            }
                            catch { }

                            return (attachment, destPath);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to download attachment {FileName} on demand from Google Drive: {Message}", fileName, ex.Message);
                }
            }

            return (attachment, fullPath);
        }

        // GET: api/tours/5/attachments/10/view
        [HttpGet("{id}/view")]
        public async Task<IActionResult> ViewAttachment(int tourId, int id)
        {
            var resolved = await ResolveAttachmentPath(tourId, id);
            if (resolved == null) return NotFound();

            var (attachment, fullPath) = resolved.Value;
            if (!System.IO.File.Exists(fullPath)) return NotFound("File not found on server.");

            var contentType = ResolveContentType(attachment.FileType, attachment.FileName);
            var bytes = await System.IO.File.ReadAllBytesAsync(fullPath);
            var contentDisposition = new ContentDispositionHeaderValue("inline");
            contentDisposition.SetHttpFileName(attachment.FileName);
            Response.Headers[HeaderNames.ContentDisposition] = contentDisposition.ToString();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (contentType.Contains("svg", StringComparison.OrdinalIgnoreCase) ||
                contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                Response.Headers["Content-Security-Policy"] = "sandbox";
            }
            return File(bytes, contentType);
        }

        // GET: api/tours/5/attachments/10/download
        [HttpGet("{id}/download")]
        public async Task<IActionResult> DownloadAttachment(int tourId, int id)
        {
            var resolved = await ResolveAttachmentPath(tourId, id);
            if (resolved == null) return NotFound();

            var (attachment, fullPath) = resolved.Value;
            if (!System.IO.File.Exists(fullPath)) return NotFound("File not found on server.");

            var contentType = ResolveContentType(attachment.FileType, attachment.FileName);
            var bytes = await System.IO.File.ReadAllBytesAsync(fullPath);
            return File(bytes, contentType, attachment.FileName);
        }

        // POST: api/tours/5/attachments/sync-drive
        [HttpPost("sync-drive")]
        [HttpGet("sync-drive")]
        public async Task<ActionResult<TourSyncResult>> SyncTourWithGoogleDrive(int tourId)
        {
            var tour = await _context.Tours.Include(t => t.Project).FirstOrDefaultAsync(t => t.Id == tourId);
            if (tour == null) return NotFound($"Tour with ID {tourId} not found.");

            var projectCode = tour.Project?.ProjectCode ?? $"Project_{tour.ProjectId}";
            var tourCode = tour.TourCode ?? $"Tour_{tour.Id}";
            var (_, _, invoiceDir) = _storageService.EnsureTourFolders(projectCode, tourCode);

            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var uploadsDir = Path.Combine(webRoot, "uploads", "tours", tourId.ToString());

            var result = await _driveStorage.SyncTourInvoicesAsync(tourId, projectCode, tourCode, invoiceDir, uploadsDir);

            // Update database attachment records with valid paths and sizes
            var attachments = await _context.TourAttachments.Where(a => a.TourId == tourId).ToListAsync();
            foreach (var att in attachments)
            {
                var localFile = Path.Combine(invoiceDir, att.FileName);
                if (System.IO.File.Exists(localFile))
                {
                    att.FilePath = localFile;
                    var len = new FileInfo(localFile).Length;
                    if (att.FileSize == 0 && len > 0) att.FileSize = len;
                }
            }
            await _context.SaveChangesAsync();

            return Ok(result);
        }

        // DELETE: api/tours/5/attachments/10
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteAttachment(int tourId, int id)
        {
            var resolved = await ResolveAttachmentPath(tourId, id);
            if (resolved == null)
            {
                return NotFound();
            }

            var (attachment, fullPath) = resolved.Value;

            if (System.IO.File.Exists(fullPath))
            {
                try
                {
                    System.IO.File.Delete(fullPath);
                }
                catch { }
            }

            // Also cleanup from webRoot if a copy exists
            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var candidate = Path.Combine(webRoot, attachment.FilePath.TrimStart('/'));
            if (System.IO.File.Exists(candidate))
            {
                try { System.IO.File.Delete(candidate); } catch { }
            }

            _context.TourAttachments.Remove(attachment);
            await _context.SaveChangesAsync();

            return NoContent();
        }
    }
}
