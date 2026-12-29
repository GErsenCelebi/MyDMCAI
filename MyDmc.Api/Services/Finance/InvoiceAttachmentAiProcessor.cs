using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public sealed record ProcessInvoiceAttachmentOptions(
        bool MarkAsPaid = true,
        bool LearnAlias = true,
        int? TargetTourServiceId = null,
        decimal? OverrideAmount = null,
        string? OverrideSupplierName = null,
        string? OverrideCurrency = null,
        string? OverrideInvoiceNo = null);

    public sealed record AiInvoiceResolutionDto(
        int AttachmentId,
        string ResolutionAction, // MATCHED_EXISTING | AUTO_CREATED_SERVICE | SKIPPED
        int InvoiceId,
        string InvoiceNo,
        int TourServiceId,
        string ServiceDescription,
        int ServiceCategoryId,
        string ServiceCategoryName,
        string ExtractedSupplierName,
        string? ExtractedVatId,
        decimal ExtractedAmount,
        string Currency,
        decimal VarianceAmount,
        bool IsPaid,
        bool IsFinanciallyDone,
        string MatchMethod,
        decimal ConfidenceScore,
        bool AliasLearned,
        int SettledMilestonesCount,
        string Summary);

    public interface IInvoiceAttachmentAiProcessor
    {
        Task<AiInvoiceResolutionDto?> ProcessAttachmentAsync(
            int tenantId,
            int tourId,
            TourAttachment attachment,
            string physicalPath,
            ProcessInvoiceAttachmentOptions opts,
            FinanceActorInfo actor,
            CancellationToken ct = default);

        Task<(bool Success, string? Error)> UndoResolutionAsync(
            int tenantId,
            int tourId,
            int attachmentId,
            FinanceActorInfo actor,
            CancellationToken ct = default);

        Task<(bool Success, string? Error)> RecategorizeServiceAsync(
            int tenantId,
            int tourServiceId,
            int newCategoryId,
            CancellationToken ct = default);
    }

    /// <summary>
    /// Sprint M12 (#88): AI Invoice Attachment Reviewer (zero new NuGet packages).
    /// Extracts text from PDF / XLSX / DOCX / TXT / CSV / Image metadata, classifies ServiceCategory,
    /// matches existing TourService (Branch A) OR auto-adds missing Expense TourService (Branch B),
    /// creates/links Invoice, and marks both Paid &amp; Done (or Unpaid AP if markAsPaid=false).
    /// </summary>
    public class InvoiceAttachmentAiProcessor : IInvoiceAttachmentAiProcessor
    {
        private readonly MyDmcDbContext _db;
        private readonly IInvoiceExpenseMatcherService _matcher;

        private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".xlsx", ".xls", ".xlsm", ".docx", ".csv", ".txt", ".jpg", ".jpeg", ".png", ".webp"
        };

        private static readonly Regex AmountRegex = new(
            @"(?:total|amount\s*due|grand\s*total|celkem|toplam|sum|eur|€|\$)\s*[:\-]?\s*(?:eur|€|usd|czk)?\s*(\d{1,3}(?:[.,\s]\d{3})*(?:[.,]\d{2})|\d+(?:[.,]\d{2})?)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex FallbackEurRegex = new(
            @"(?:€|eur)\s*(\d+(?:[.,]\d{2})?)|(\d+(?:[.,]\d{2})?)\s*(?:€|eur)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InvoiceNoRegex = new(
            @"(?:invoice\s*(?:no|#|number)?|inv|faktura)\s*[:\-#]?\s*([A-Z0-9][A-Z0-9\-\/]{2,30})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex VatRegex = new(
            @"(?:vat|dic|dič|ico|ičo|tax\s*id)\s*[:\-]?\s*([A-Z]{2}\d{6,12}|\d{8,12})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SupplierRegex = new(
            @"(?:supplier|vendor|from|dodavatel|company)\s*[:\-]\s*([^\r\n;|]{2,80})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public InvoiceAttachmentAiProcessor(MyDmcDbContext db, IInvoiceExpenseMatcherService matcher)
        {
            _db = db;
            _matcher = matcher;
        }

        public async Task<AiInvoiceResolutionDto?> ProcessAttachmentAsync(
            int tenantId,
            int tourId,
            TourAttachment attachment,
            string physicalPath,
            ProcessInvoiceAttachmentOptions opts,
            FinanceActorInfo actor,
            CancellationToken ct = default)
        {
            var ext = Path.GetExtension(attachment.FileName);
            if (!SupportedExtensions.Contains(ext)) return null;

            var tour = await _db.Tours.FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == tourId, ct);
            if (tour == null) return null;

            var rawText = ExtractTextFromFile(physicalPath, ext);
            var combinedText = $"{attachment.FileName}\n{attachment.Description}\n{rawText}";

            var supplier = !string.IsNullOrWhiteSpace(opts.OverrideSupplierName)
                ? opts.OverrideSupplierName.Trim()
                : ExtractSupplier(combinedText, attachment.FileName);

            var invoiceNo = !string.IsNullOrWhiteSpace(opts.OverrideInvoiceNo)
                ? opts.OverrideInvoiceNo.Trim()
                : ExtractInvoiceNo(combinedText, attachment.Id);

            var vatId = ExtractVatId(combinedText);
            var amount = opts.OverrideAmount.HasValue && opts.OverrideAmount.Value > 0m
                ? Math.Round(opts.OverrideAmount.Value, 2)
                : ExtractAmount(combinedText);
            var currency = !string.IsNullOrWhiteSpace(opts.OverrideCurrency)
                ? opts.OverrideCurrency.Trim().ToUpperInvariant()
                : (combinedText.Contains("CZK", StringComparison.OrdinalIgnoreCase) ? "CZK" :
                   combinedText.Contains("USD", StringComparison.OrdinalIgnoreCase) ? "USD" : "EUR");

            var categories = await _db.ServiceCategories.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.IsActive)
                .OrderBy(c => c.Id)
                .ToListAsync(ct);

            var matchedCategory = ClassifyCategory(combinedText, categories);
            var categoryId = matchedCategory?.Id ?? categories.FirstOrDefault()?.Id ?? 1;
            var categoryName = matchedCategory?.Name ?? "Other Expense";

            // Try matching against existing TourServices via 4-Tier matcher
            TourService? targetService = null;
            string matchMethod = "AiSemantic";
            decimal confidence = 0.85m;
            bool aliasLearned = false;
            string resolutionAction;

            if (opts.TargetTourServiceId.HasValue)
            {
                targetService = await _db.TourServices
                    .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.TourId == tourId && s.Id == opts.TargetTourServiceId.Value, ct);
                matchMethod = "Manual";
                confidence = 1.0m;
            }
            else
            {
                var candidates = await _matcher.SuggestMatchesAsync(tenantId, tourId, new MatchCandidatesRequest(
                    SupplierName: supplier,
                    SupplierVatId: vatId,
                    InvoiceDescription: combinedText.Length > 400 ? combinedText[..400] : combinedText,
                    Amount: amount > 0 ? amount : null,
                    ServiceCategoryId: matchedCategory?.Id), ct);

                var best = candidates.FirstOrDefault();
                if (best != null && best.ConfidenceScore >= 0.65m)
                {
                    targetService = await _db.TourServices
                        .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.TourId == tourId && s.Id == best.TourServiceId, ct);
                    matchMethod = best.MatchMethod;
                    confidence = best.ConfidenceScore;
                }
            }

            var now = DateTime.UtcNow;
            if (targetService != null)
            {
                // Branch A: Matched existing TourService — zero duplicate rows!
                resolutionAction = "MATCHED_EXISTING";
                if (amount <= 0m) amount = targetService.TotalAmount;
            }
            else
            {
                // Branch B: No existing TourService — auto-add categorized Expense TourService
                resolutionAction = "AUTO_CREATED_SERVICE";
                var cleanTitle = string.IsNullOrWhiteSpace(attachment.Description)
                    ? Path.GetFileNameWithoutExtension(attachment.FileName).Replace('_', ' ').Replace('-', ' ').Trim()
                    : attachment.Description.Trim();
                if (cleanTitle.Length > 100) cleanTitle = cleanTitle[..100];

                targetService = new TourService
                {
                    TenantId = tenantId,
                    TourId = tourId,
                    ServiceCategoryId = categoryId,
                    Description = string.IsNullOrWhiteSpace(supplier) ? cleanTitle : $"{supplier} — {cleanTitle}",
                    Quantity = 1,
                    UnitPrice = amount,
                    TotalAmount = amount,
                    ServiceDate = tour.ArrivalDate.Date,
                    StartDate = tour.ArrivalDate.Date,
                    EndDate = tour.ArrivalDate.Date,
                    ServiceEndDate = tour.ArrivalDate.Date,
                    IsRevenue = false,
                    IncludeGuideRoom = false,
                    IncludeDriverRoom = false,
                    DblEbCount = 0,
                    DblEbRate = 0m,
                    SourceType = "AiInvoiceAttachment",
                    FinancialCloseStatus = "Done",
                    DoneMethod = "InvoiceAutoLinked",
                    IsPaid = opts.MarkAsPaid,
                    MarkedDoneByUserId = actor.UserId,
                    MarkedDoneByName = actor.Name,
                    MarkedDoneByRole = actor.Role,
                    MarkedDoneAtUtc = now,
                    DoneNotes = $"Auto-added from attachment '{attachment.FileName}'."
                };
                _db.TourServices.Add(targetService);
                await _db.SaveChangesAsync(ct);
                matchMethod = "AiAutoCreated";
                confidence = 0.88m;
            }

            // Upsert Invoice linked to attachment
            var invoice = await _db.Invoices
                .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.TourId == tourId && i.SourceAttachmentId == attachment.Id, ct);

            if (invoice == null)
            {
                invoice = new Invoice
                {
                    TenantId = tenantId,
                    TourId = tourId,
                    ProjectId = tour.ProjectId,
                    Name = $"{supplier} — {invoiceNo}",
                    InvoiceNo = invoiceNo,
                    FromCompany = supplier,
                    FromVAT = vatId ?? string.Empty,
                    ToCompany = "Workspace DMC",
                    Date = now,
                    DueDate = opts.MarkAsPaid ? now : now.AddDays(30),
                    TotalAmount = amount,
                    PaidAmount = opts.MarkAsPaid ? amount : 0m,
                    Currency = currency,
                    Type = InvoiceType.SupplierExpenseAP,
                    PaymentStatus = opts.MarkAsPaid ? InvoicePaymentStatus.Paid : InvoicePaymentStatus.Unpaid,
                    IsFinanciallyDone = true,
                    UploadedByUserId = actor.UserId,
                    UploadedByName = actor.Name,
                    UploadedByRole = actor.Role,
                    UploadedAtUtc = now,
                    SourceAttachmentId = attachment.Id,
                    LinesJson = "[]"
                };
                _db.Invoices.Add(invoice);
                await _db.SaveChangesAsync(ct);
            }

            // Link Invoice <-> TourService via 4-Tier matcher (marks Done + learns alias + records variance)
            var linkRes = await _matcher.CreateLinkAsync(tenantId, tourId, new CreateInvoiceServiceLinkRequest(
                InvoiceId: invoice.Id,
                TourServiceId: targetService.Id,
                AllocatedAmount: amount,
                MatchMethod: matchMethod,
                ConfidenceScore: confidence,
                LearnAlias: opts.LearnAlias,
                MarkPaid: opts.MarkAsPaid,
                SupplierName: supplier,
                SupplierVatId: vatId), actor, ct);

            aliasLearned = linkRes.LearnedAlias != null;

            // If marked Paid, settle any open linked AP CashflowMilestones
            int settledMilestones = 0;
            if (opts.MarkAsPaid)
            {
                var openMilestones = await _db.CashflowMilestones
                    .Where(m => m.TenantId == tenantId && m.TourId == tourId &&
                                m.LinkedTourServiceId == targetService.Id && !m.IsSettled)
                    .ToListAsync(ct);
                foreach (var ms in openMilestones)
                {
                    ms.SettledAmount = ms.Amount;
                    ms.IsSettled = true;
                    ms.Status = MilestoneStatus.Settled;
                    ms.SettledAtUtc = now;
                    ms.LinkedInvoiceId ??= invoice.Id;
                    settledMilestones++;
                }
                if (settledMilestones > 0) await _db.SaveChangesAsync(ct);
            }

            var variance = Math.Round(amount - targetService.TotalAmount, 2);
            var resolvedCatName = categories.FirstOrDefault(c => c.Id == targetService.ServiceCategoryId)?.Name ?? categoryName;
            var paidLabel = opts.MarkAsPaid ? "PAID & DONE" : "UNPAID AP (DONE)";
            var summary = resolutionAction == "MATCHED_EXISTING"
                ? $"Matched existing [{resolvedCatName}: {targetService.Description}] → Marked {paidLabel}"
                : $"Added new [{resolvedCatName}] Expense '{targetService.Description}' (€{amount:F2}) → Marked {paidLabel}";

            return new AiInvoiceResolutionDto(
                AttachmentId: attachment.Id,
                ResolutionAction: resolutionAction,
                InvoiceId: invoice.Id,
                InvoiceNo: invoice.InvoiceNo,
                TourServiceId: targetService.Id,
                ServiceDescription: targetService.Description,
                ServiceCategoryId: targetService.ServiceCategoryId,
                ServiceCategoryName: resolvedCatName,
                ExtractedSupplierName: supplier,
                ExtractedVatId: vatId,
                ExtractedAmount: amount,
                Currency: currency,
                VarianceAmount: variance,
                IsPaid: opts.MarkAsPaid,
                IsFinanciallyDone: true,
                MatchMethod: matchMethod,
                ConfidenceScore: confidence,
                AliasLearned: aliasLearned,
                SettledMilestonesCount: settledMilestones,
                Summary: summary);
        }

        public async Task<(bool Success, string? Error)> UndoResolutionAsync(
            int tenantId,
            int tourId,
            int attachmentId,
            FinanceActorInfo actor,
            CancellationToken ct = default)
        {
            var invoice = await _db.Invoices
                .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.TourId == tourId && i.SourceAttachmentId == attachmentId, ct);
            if (invoice == null) return (false, "No AI-created invoice found for this attachment.");

            var links = await _db.TourServiceInvoiceLinks
                .Where(l => l.TenantId == tenantId && l.TourId == tourId && l.InvoiceId == invoice.Id)
                .ToListAsync(ct);

            foreach (var link in links)
            {
                var svc = await _db.TourServices.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == link.TourServiceId, ct);
                _db.TourServiceInvoiceLinks.Remove(link);
                if (svc != null)
                {
                    if (string.Equals(svc.SourceType, "AiInvoiceAttachment", StringComparison.OrdinalIgnoreCase))
                    {
                        _db.TourServices.Remove(svc);
                    }
                    else if (string.Equals(svc.DoneMethod, "InvoiceAutoLinked", StringComparison.OrdinalIgnoreCase))
                    {
                        svc.FinancialCloseStatus = "Open";
                        svc.DoneMethod = null;
                        svc.IsPaid = false;
                        svc.LinkedInvoiceId = null;
                        svc.MarkedDoneByName = actor.Name;
                        svc.MarkedDoneByRole = actor.Role;
                        svc.MarkedDoneAtUtc = DateTime.UtcNow;
                        svc.DoneNotes = "AI invoice resolution undone.";
                    }
                }
            }

            _db.Invoices.Remove(invoice);
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        public async Task<(bool Success, string? Error)> RecategorizeServiceAsync(
            int tenantId,
            int tourServiceId,
            int newCategoryId,
            CancellationToken ct = default)
        {
            var svc = await _db.TourServices.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == tourServiceId, ct);
            if (svc == null) return (false, "TourService not found.");
            var catExists = await _db.ServiceCategories.AnyAsync(c => c.TenantId == tenantId && c.Id == newCategoryId, ct);
            if (!catExists) return (false, "Target ServiceCategory not found.");

            svc.ServiceCategoryId = newCategoryId;
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        private static string ExtractTextFromFile(string path, string ext)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return string.Empty;
            try
            {
                if (ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) || ext.Equals(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    return File.ReadAllText(path);
                }
                if (ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".xlsm", StringComparison.OrdinalIgnoreCase))
                {
                    using var wb = new XLWorkbook(path);
                    var sb = new StringBuilder();
                    foreach (var ws in wb.Worksheets.Take(3))
                    {
                        foreach (var row in ws.RowsUsed().Take(60))
                        {
                            sb.AppendLine(string.Join(" | ", row.CellsUsed().Select(c => c.GetString())));
                        }
                    }
                    return sb.ToString();
                }
                if (ext.Equals(".docx", StringComparison.OrdinalIgnoreCase))
                {
                    using var archive = ZipFile.OpenRead(path);
                    var entry = archive.GetEntry("word/document.xml");
                    if (entry == null) return string.Empty;
                    using var s = entry.Open();
                    var doc = XDocument.Load(s);
                    return string.Join(" ", doc.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
                }
                if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = File.ReadAllBytes(path);
                    var ascii = Encoding.Latin1.GetString(bytes);
                    var sb = new StringBuilder();
                    // Extract plain literal strings inside parentheses from uncompressed PDF text operators
                    foreach (Match m in Regex.Matches(ascii, @"\(([^\(\)\\]{2,200})\)"))
                    {
                        var val = m.Groups[1].Value;
                        if (val.Any(char.IsLetterOrDigit)) sb.Append(val).Append(' ');
                    }
                    return sb.ToString();
                }
            }
            catch { }
            return string.Empty;
        }

        private static string ExtractSupplier(string text, string fileName)
        {
            var m = SupplierRegex.Match(text);
            if (m.Success) return m.Groups[1].Value.Trim();

            var stem = Path.GetFileNameWithoutExtension(fileName)
                .Replace("invoice", "", StringComparison.OrdinalIgnoreCase)
                .Replace("inv", "", StringComparison.OrdinalIgnoreCase)
                .Replace('_', ' ').Replace('-', ' ');
            stem = Regex.Replace(stem, @"\d+", " ");
            stem = Regex.Replace(stem, @"\s+", " ").Trim();
            return string.IsNullOrWhiteSpace(stem) ? "External Supplier" : stem;
        }

        private static string ExtractInvoiceNo(string text, int attachmentId)
        {
            var m = InvoiceNoRegex.Match(text);
            if (m.Success) return m.Groups[1].Value.Trim();
            return $"INV-ATT-{attachmentId}-{DateTime.UtcNow:yyMM}";
        }

        private static string? ExtractVatId(string text)
        {
            var m = VatRegex.Match(text);
            return m.Success ? m.Groups[1].Value.Trim().ToUpperInvariant() : null;
        }

        private static decimal ExtractAmount(string text)
        {
            foreach (Match m in AmountRegex.Matches(text))
            {
                if (TryParseAmount(m.Groups[1].Value, out var val) && val > 0m) return val;
            }
            foreach (Match m in FallbackEurRegex.Matches(text))
            {
                var raw = !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value;
                if (TryParseAmount(raw, out var val) && val > 0m) return val;
            }
            return 0m;
        }

        private static bool TryParseAmount(string raw, out decimal val)
        {
            val = 0m;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            var cleaned = raw.Replace(" ", "");
            if (cleaned.Contains(',') && cleaned.Contains('.'))
            {
                cleaned = cleaned.LastIndexOf(',') > cleaned.LastIndexOf('.')
                    ? cleaned.Replace(".", "").Replace(',', '.')
                    : cleaned.Replace(",", "");
            }
            else if (cleaned.Contains(','))
            {
                var parts = cleaned.Split(',');
                cleaned = parts[^1].Length == 2 ? cleaned.Replace(',', '.') : cleaned.Replace(",", "");
            }
            return decimal.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out val);
        }

        private static ServiceCategory? ClassifyCategory(string text, List<ServiceCategory> categories)
        {
            var lower = (text ?? string.Empty).ToLowerInvariant();
            string? targetKeyword = null;
            if (Regex.IsMatch(lower, @"\b(hotel|inn|resort|accommodation|room|nights|stay|otel)\b")) targetKeyword = "hotel";
            else if (Regex.IsMatch(lower, @"\b(bus|coach|transfer|transport|shuttle|mileage|driver|doprava)\b")) targetKeyword = "transport";
            else if (Regex.IsMatch(lower, @"\b(guide|guiding|escort|rehber)\b")) targetKeyword = "guide";
            else if (Regex.IsMatch(lower, @"\b(folklore|dinner|czech night|excursion|castle|museum|ticket|entrance|cruise|tour|restaurant|meal|lunch)\b")) targetKeyword = "excursion";
            else if (Regex.IsMatch(lower, @"\b(flight|airline|air\s*ticket|airport)\b")) targetKeyword = "flight";

            if (targetKeyword != null)
            {
                var hit = categories.FirstOrDefault(c => c.Name.ToLowerInvariant().Contains(targetKeyword) && !c.IsRevenue);
                if (hit != null) return hit;
                hit = categories.FirstOrDefault(c => c.Name.ToLowerInvariant().Contains(targetKeyword));
                if (hit != null) return hit;
            }
            return categories.FirstOrDefault(c => c.IsCost && !c.IsRevenue) ?? categories.FirstOrDefault();
        }
    }
}
