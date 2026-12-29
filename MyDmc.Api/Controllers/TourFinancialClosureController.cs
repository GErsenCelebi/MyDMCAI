using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record UpdateFinancialDoneRequest(string Status, string? Notes = null);
    public sealed record ToggleStrictFinancialCloseGateRequest(bool Enabled);

    /// <summary>
    /// Sprint M12 (#80): Strict Financial Close Gate, Line-Level Done/Undo/Waived Attribution,
    /// and Expandable Bottom Financial Closure Audit Footer API.
    /// </summary>
    [ApiController]
    [Route("api")]
    public class TourFinancialClosureController : ControllerBase
    {
        public const string CapabilityKey = "Finance.StrictFinancialCloseGate";

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantCapabilityService? _capabilities;
        private readonly IFeatureFlagService? _featureFlags;
        private readonly ITourFinancialLedgerService? _ledger;

        public TourFinancialClosureController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantCapabilityService? capabilities = null,
            IFeatureFlagService? featureFlags = null,
            ITourFinancialLedgerService? ledger = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
            _featureFlags = featureFlags;
            _ledger = ledger;
        }

        private int ActiveTenantId => _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;

        private FinanceActorInfo ResolveActor()
        {
            int? uid = null;
            if (int.TryParse(Request?.Headers["X-User-Id"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed))
                uid = parsed;
            var rawName = Request?.Headers["X-User-Name"].FirstOrDefault();
            var name = !string.IsNullOrWhiteSpace(rawName) ? Uri.UnescapeDataString(rawName) : (User?.Identity?.Name ?? "User");
            var email = Request?.Headers["X-User-Email"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            var role = Request?.Headers["X-User-Role"].FirstOrDefault() ?? User?.FindFirstValue(ClaimTypes.Role) ?? "User";
            return new FinanceActorInfo(uid, name, email, role);
        }

        private async Task<bool> IsStrictGateEnabledAsync(CancellationToken ct)
        {
            var tenantId = ActiveTenantId;
            if (_capabilities != null)
            {
                try
                {
                    if (await _capabilities.IsEnabledAsync(tenantId, CapabilityKey, null, ct))
                        return true;
                }
                catch { }
            }
            if (_featureFlags != null)
            {
                try
                {
                    if (await _featureFlags.IsEnabledAsync(FeatureFlagKeys.CashFlow_StrictFinancialCloseGate))
                        return true;
                }
                catch { }
            }
            return false;
        }

        [HttpGet("tours/{tourId:int}/financial-closure-summary")]
        public async Task<IActionResult> GetFinancialClosureSummary(int tourId, CancellationToken ct)
        {
            var tenantId = ActiveTenantId;
            var tour = await _db.Tours.AsNoTracking()
                .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == tourId, ct);
            if (tour == null) return NotFound(new { error = "Tour not found." });

            var strictEnabled = await IsStrictGateEnabledAsync(ct);

            var services = await _db.TourServices.AsNoTracking()
                .Include(s => s.ServiceCategory)
                .Where(s => s.TenantId == tenantId && s.TourId == tourId)
                .OrderBy(s => s.Id)
                .ToListAsync(ct);

            var invoices = await _db.Invoices.AsNoTracking()
                .Where(i => i.TenantId == tenantId && i.TourId == tourId)
                .OrderByDescending(i => i.UploadedAtUtc ?? i.Date)
                .ToListAsync(ct);

            var links = await _db.TourServiceInvoiceLinks.AsNoTracking()
                .Where(l => l.TenantId == tenantId && l.TourId == tourId)
                .ToListAsync(ct);

            var linksByService = links.GroupBy(l => l.TourServiceId).ToDictionary(g => g.Key, g => g.ToList());
            var linksByInvoice = links.GroupBy(l => l.InvoiceId).ToDictionary(g => g.Key, g => g.ToList());
            var invLookup = invoices.ToDictionary(i => i.Id, i => i.InvoiceNo);
            var svcLookup = services.ToDictionary(s => s.Id, s => s.Description);

            object MapLine(TourService s) => new
            {
                s.Id,
                s.Description,
                s.ServiceCategoryId,
                categoryName = s.ServiceCategory?.Name ?? "General",
                isRevenue = s.IsRevenue == true,
                plannedAmount = s.TotalAmount,
                financialCloseStatus = string.IsNullOrWhiteSpace(s.FinancialCloseStatus) ? "Open" : s.FinancialCloseStatus,
                doneMethod = s.DoneMethod,
                isPaid = s.IsPaid,
                s.MarkedDoneByUserId,
                s.MarkedDoneByName,
                s.MarkedDoneByRole,
                s.MarkedDoneAtUtc,
                s.DoneNotes,
                s.LinkedInvoiceId,
                linkedInvoiceNo = s.LinkedInvoiceId.HasValue && invLookup.TryGetValue(s.LinkedInvoiceId.Value, out var no) ? no : null,
                links = linksByService.TryGetValue(s.Id, out var ls)
                    ? ls.Select(l => new { l.Id, l.InvoiceId, invoiceNo = invLookup.GetValueOrDefault(l.InvoiceId), l.AllocatedAmount, l.MatchMethod, l.ConfidenceScore, l.LinkedByName, l.LinkedAtUtc }).ToList<object>()
                    : new List<object>()
            };

            var expenses = services.Where(s => s.IsRevenue != true).Select(MapLine).ToList();
            var revenues = services.Where(s => s.IsRevenue == true).Select(MapLine).ToList();

            var doneCount = services.Count(s => string.Equals(s.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase));
            var waivedCount = services.Count(s => string.Equals(s.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase));
            var openServices = services.Where(s => !string.Equals(s.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase) &&
                                                   !string.Equals(s.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase)).ToList();
            var openAmountEur = Math.Round(openServices.Sum(s => s.TotalAmount), 2);
            var doneInvoicesCount = invoices.Count(i => i.IsFinanciallyDone);

            return Ok(new
            {
                tourId,
                tourCode = tour.TourCode,
                strictGateEnabled = strictEnabled,
                canCompleteTour = !strictEnabled || openServices.Count == 0,
                totalLines = services.Count,
                doneCount,
                waivedCount,
                openCount = openServices.Count,
                openAmountEur,
                totalInvoicesCount = invoices.Count,
                doneInvoicesCount,
                expenses,
                revenues,
                invoices = invoices.Select(i => new
                {
                    i.Id,
                    i.Name,
                    i.InvoiceNo,
                    i.FromCompany,
                    i.TotalAmount,
                    i.PaidAmount,
                    i.Currency,
                    paymentStatus = i.PaymentStatus.ToString(),
                    i.IsFinanciallyDone,
                    i.UploadedByUserId,
                    uploadedByName = i.UploadedByName ?? "Unknown",
                    uploadedByRole = i.UploadedByRole ?? "User",
                    uploadedAtUtc = i.UploadedAtUtc ?? i.Date,
                    i.VarianceNotes,
                    linkedServices = linksByInvoice.TryGetValue(i.Id, out var li)
                        ? li.Select(l => new { l.Id, l.TourServiceId, serviceDescription = svcLookup.GetValueOrDefault(l.TourServiceId), l.AllocatedAmount, l.MatchMethod }).ToList<object>()
                        : new List<object>()
                })
            });
        }

        [HttpPatch("tour-services/{id:int}/financial-done")]
        public async Task<IActionResult> UpdateFinancialDone(int id, [FromBody] UpdateFinancialDoneRequest req, CancellationToken ct)
        {
            var tenantId = ActiveTenantId;
            var status = (req?.Status ?? string.Empty).Trim();
            if (!status.Equals("Done", StringComparison.OrdinalIgnoreCase) &&
                !status.Equals("Open", StringComparison.OrdinalIgnoreCase) &&
                !status.Equals("Waived", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { error = "Status must be 'Done', 'Open', or 'Waived'." });
            }

            if (status.Equals("Waived", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(req?.Notes))
            {
                return BadRequest(new { error = "A reason note is mandatory when marking a financial line as Waived." });
            }

            var svc = await _db.TourServices.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == id, ct);
            if (svc == null) return NotFound(new { error = "TourService not found." });

            var actor = ResolveActor();
            var prevStatus = svc.FinancialCloseStatus;
            var now = DateTime.UtcNow;

            if (status.Equals("Done", StringComparison.OrdinalIgnoreCase))
            {
                svc.FinancialCloseStatus = "Done";
                svc.DoneMethod = "Manual";
                svc.MarkedDoneByUserId = actor.UserId;
                svc.MarkedDoneByName = actor.Name;
                svc.MarkedDoneByRole = actor.Role;
                svc.MarkedDoneAtUtc = now;
                svc.DoneNotes = req?.Notes?.Trim();
            }
            else if (status.Equals("Waived", StringComparison.OrdinalIgnoreCase))
            {
                svc.FinancialCloseStatus = "Waived";
                svc.DoneMethod = "Waived";
                svc.MarkedDoneByUserId = actor.UserId;
                svc.MarkedDoneByName = actor.Name;
                svc.MarkedDoneByRole = actor.Role;
                svc.MarkedDoneAtUtc = now;
                svc.DoneNotes = req?.Notes?.Trim();
            }
            else
            {
                svc.FinancialCloseStatus = "Open";
                svc.DoneMethod = null;
                svc.MarkedDoneByUserId = actor.UserId;
                svc.MarkedDoneByName = actor.Name;
                svc.MarkedDoneByRole = actor.Role;
                svc.MarkedDoneAtUtc = now;
                svc.DoneNotes = string.IsNullOrWhiteSpace(req?.Notes) ? "Re-opened manually." : req.Notes.Trim();
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = actor.UserId,
                UserName = actor.Name,
                UserEmail = actor.Email,
                UserRole = actor.Role,
                Action = "UPDATE",
                EntityName = "TourServiceFinancialClose",
                EntityId = svc.Id.ToString(),
                Summary = $"Financial status of '{svc.Description}' changed {prevStatus} → {svc.FinancialCloseStatus} by {actor.Name} ({actor.Role})",
                OldValuesJson = JsonSerializer.Serialize(new { financialCloseStatus = prevStatus }),
                NewValuesJson = JsonSerializer.Serialize(new { financialCloseStatus = svc.FinancialCloseStatus, doneMethod = svc.DoneMethod, notes = svc.DoneNotes }),
                Timestamp = now
            });

            await _db.SaveChangesAsync(ct);

            if (_ledger != null)
            {
                try { await _ledger.RecalculateLedgerAsync(svc.TourId, "FinancialDoneToggled", Request?.Headers["X-Correlation-Id"].FirstOrDefault(), writeOutbox: false); }
                catch { }
            }

            return Ok(new
            {
                svc.Id,
                svc.TourId,
                svc.FinancialCloseStatus,
                svc.DoneMethod,
                svc.IsPaid,
                svc.MarkedDoneByUserId,
                svc.MarkedDoneByName,
                svc.MarkedDoneByRole,
                svc.MarkedDoneAtUtc,
                svc.DoneNotes
            });
        }

        [HttpPut("tenant/strict-financial-close-gate")]
        public async Task<IActionResult> SetStrictFinancialCloseGate([FromBody] ToggleStrictFinancialCloseGateRequest req, CancellationToken ct)
        {
            var actor = ResolveActor();
            var isAdmin = actor.Role.Equals("Administrator", StringComparison.OrdinalIgnoreCase) ||
                          actor.Role.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                          actor.Role.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase);
            if (!isAdmin)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Administrator or SuperAdmin role required." });
            }

            var tenantId = ActiveTenantId;
            var overrideState = req.Enabled ? "ForceOn" : "ForceOff";
            using (_tenantContext.BeginSuperAdminBypassScope("strict-fin-close-toggle"))
            {
                var ov = await _db.PlatformTenantFeatureOverrides
                    .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.CapabilityKey == CapabilityKey, ct);
                if (ov == null)
                {
                    _db.PlatformTenantFeatureOverrides.Add(new PlatformTenantFeatureOverride
                    {
                        TenantId = tenantId,
                        CapabilityKey = CapabilityKey,
                        OverrideState = overrideState,
                        UpdatedBy = actor.Email,
                        UpdatedAtUtc = DateTime.UtcNow
                    });
                }
                else
                {
                    ov.OverrideState = overrideState;
                    ov.UpdatedBy = actor.Email;
                    ov.UpdatedAtUtc = DateTime.UtcNow;
                }
                await _db.SaveChangesAsync(ct);
            }

            _capabilities?.InvalidateTenantCache(tenantId);
            return Ok(new { tenantId, strictGateEnabled = req.Enabled, overrideState });
        }
    }
}
