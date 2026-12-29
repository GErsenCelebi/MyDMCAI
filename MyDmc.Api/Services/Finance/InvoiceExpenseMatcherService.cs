using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Finance;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Finance
{
    public sealed record FinanceActorInfo(
        int? UserId,
        string Name,
        string Email,
        string Role);

    public sealed record MatchCandidatesRequest(
        string? SupplierName = null,
        string? SupplierVatId = null,
        string? InvoiceDescription = null,
        decimal? Amount = null,
        DateTime? InvoiceDate = null,
        int? ServiceCategoryId = null,
        int? VendorId = null);

    public sealed record InvoiceMatchCandidateDto(
        int TourServiceId,
        string Description,
        int ServiceCategoryId,
        string CategoryName,
        decimal PlannedAmount,
        decimal VarianceAmount,
        int Tier, // 2 = AliasMemory, 3 = VendorHeuristic, 4 = AiSemantic
        string MatchMethod, // AliasMemory | VendorHeuristic | AiSemantic
        decimal ConfidenceScore,
        int AiTokensUsed,
        string Reason,
        int? AliasId);

    public sealed record CreateInvoiceServiceLinkRequest(
        int InvoiceId,
        int TourServiceId,
        decimal? AllocatedAmount = null,
        string MatchMethod = "Manual",
        decimal ConfidenceScore = 1.0m,
        bool LearnAlias = true,
        bool MarkPaid = false,
        string? SupplierName = null,
        string? SupplierVatId = null);

    public interface IInvoiceExpenseMatcherService
    {
        Task<List<InvoiceMatchCandidateDto>> SuggestMatchesAsync(int tenantId, int tourId, MatchCandidatesRequest req, CancellationToken ct = default);
        Task<(bool Success, string? Error, int StatusCode, TourServiceInvoiceLink? Link, FinanceInvoiceServiceAlias? LearnedAlias)> CreateLinkAsync(int tenantId, int tourId, CreateInvoiceServiceLinkRequest req, FinanceActorInfo actor, CancellationToken ct = default);
        Task<(bool Success, string? Error)> DeleteLinkAsync(int tenantId, int tourId, int linkId, FinanceActorInfo actor, CancellationToken ct = default);
        Task<List<FinanceInvoiceServiceAlias>> ListAliasesAsync(int tenantId, CancellationToken ct = default);
        Task<bool> DeleteAliasAsync(int tenantId, int aliasId, CancellationToken ct = default);
        string NormalizeName(string? raw);
    }

    /// <summary>
    /// Sprint M12 (#81): 4-Tier Self-Learning Invoice-to-Expense Matching Engine.
    /// Tier 1: Manual 1-click link (learns Tier-2 alias)
    /// Tier 2: Deterministic Alias Memory (0 AI tokens, e.g. "Folklore Garden" -> "Czech Night")
    /// Tier 3: Master Data Vendor + Amount (±3% or ±€15) + Date + Category Heuristics (0 AI tokens)
    /// Tier 4: @Enterprise-DAI Semantic Fallback (concept synonyms + char-trigram similarity)
    /// Strictly isolated per TenantId via EF global query filters &amp; explicit TenantId checks.
    /// </summary>
    public class InvoiceExpenseMatcherService : IInvoiceExpenseMatcherService
    {
        private readonly MyDmcDbContext _db;

        private static readonly Regex LegalSuffixRegex = new(
            @"\b(s\.?r\.?o\.?|a\.?s\.?|gmbh|ltd|limited|llc|inc|corp|co|sp\.?\s*z\s*o\.?o\.?|bv|nv|ag|oy|ab|sas|sarl)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Dictionary<string, string[]> SemanticSynonymGroups = new(StringComparer.OrdinalIgnoreCase)
        {
            ["dinner_show"] = new[] { "folklore", "garden", "czech", "night", "dinner", "show", "gala", "cabaret", "tavern", "restaurant", "meal", "lunch", "buffet", "medieval", "ortacag", "gece", "aksam", "yemek" },
            ["hotel"] = new[] { "hotel", "inn", "resort", "suites", "accommodation", "accomm", "room", "rooms", "stay", "nights", "lodging", "konaklama", "ubytovani", "otel" },
            ["transport"] = new[] { "bus", "coach", "transfer", "transport", "charter", "shuttle", "driver", "mileage", "otobus", "arac", "doprava", "taxi" },
            ["guide"] = new[] { "guide", "tourguide", "guiding", "escort", "leader", "rehber", "pruvodce" },
            ["excursion"] = new[] { "excursion", "ticket", "tickets", "entrance", "museum", "castle", "palace", "cruise", "boat", "river", "tour", "optional", "giris", "bilet", "tur", "tekne" },
            ["flight"] = new[] { "flight", "air", "airline", "aviation", "ticket", "airport", "ucus", "havayolu" }
        };

        public InvoiceExpenseMatcherService(MyDmcDbContext db)
        {
            _db = db;
        }

        public string NormalizeName(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var norm = raw.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(norm.Length);
            foreach (var ch in norm)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            }
            var ascii = sb.ToString().Normalize(NormalizationForm.FormC);
            ascii = LegalSuffixRegex.Replace(ascii, " ");
            ascii = Regex.Replace(ascii, @"[^a-z0-9]+", " ").Trim();
            return ascii;
        }

        public async Task<List<InvoiceMatchCandidateDto>> SuggestMatchesAsync(
            int tenantId,
            int tourId,
            MatchCandidatesRequest req,
            CancellationToken ct = default)
        {
            var services = await _db.TourServices.AsNoTracking()
                .Include(s => s.ServiceCategory)
                .Where(s => s.TenantId == tenantId && s.TourId == tourId && s.IsRevenue != true)
                .OrderBy(s => s.Id)
                .ToListAsync(ct);

            if (services.Count == 0) return new List<InvoiceMatchCandidateDto>();

            // Prioritize Open items first, still allowing matching against Done lines with slight penalty if needed
            var openServices = services.Where(s => !string.Equals(s.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase)).ToList();
            var pool = openServices.Count > 0 ? openServices : services;

            var normSupplier = NormalizeName(req.SupplierName);
            var normVat = (req.SupplierVatId ?? string.Empty).Trim().ToUpperInvariant();
            var normDesc = NormalizeName(req.InvoiceDescription);
            var combinedText = $"{normSupplier} {normDesc}".Trim();

            var aliases = await _db.FinanceInvoiceServiceAliases.AsNoTracking()
                .Where(a => a.TenantId == tenantId)
                .ToListAsync(ct);

            var candidates = new List<InvoiceMatchCandidateDto>();
            var matchedServiceIds = new HashSet<int>();

            // ── TIER 2: Deterministic Alias Memory (0 AI tokens) ──
            var matchingAliases = aliases.Where(a =>
                (!string.IsNullOrEmpty(normVat) && !string.IsNullOrEmpty(a.SupplierVatId) &&
                 string.Equals(a.SupplierVatId.Trim(), normVat, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(normSupplier) && !string.IsNullOrEmpty(a.NormalizedSupplierName) &&
                 (string.Equals(a.NormalizedSupplierName, normSupplier, StringComparison.OrdinalIgnoreCase) ||
                  normSupplier.Contains(a.NormalizedSupplierName, StringComparison.OrdinalIgnoreCase) ||
                  a.NormalizedSupplierName.Contains(normSupplier, StringComparison.OrdinalIgnoreCase))))
                .OrderByDescending(a => a.HitCount)
                .ThenByDescending(a => a.ConfidenceWeight)
                .ToList();

            foreach (var alias in matchingAliases)
            {
                var targetKw = NormalizeName(alias.TargetServiceKeyword);
                if (string.IsNullOrEmpty(targetKw)) continue;

                foreach (var svc in pool)
                {
                    if (matchedServiceIds.Contains(svc.Id)) continue;
                    var svcNorm = NormalizeName($"{svc.Description} {svc.ServiceCategory?.Name}");
                    if (svcNorm.Contains(targetKw, StringComparison.OrdinalIgnoreCase) ||
                        targetKw.Contains(NormalizeName(svc.Description), StringComparison.OrdinalIgnoreCase) ||
                        (alias.TargetServiceCategoryId.HasValue && svc.ServiceCategoryId == alias.TargetServiceCategoryId.Value && TokenOverlap(svcNorm, targetKw) > 0))
                    {
                        var invAmt = req.Amount ?? svc.TotalAmount;
                        var variance = Math.Round(invAmt - svc.TotalAmount, 2);
                        var conf = Math.Min(0.99m, Math.Max(0.92m, alias.ConfidenceWeight + Math.Min(0.06m, alias.HitCount * 0.01m)));
                        candidates.Add(new InvoiceMatchCandidateDto(
                            svc.Id,
                            svc.Description,
                            svc.ServiceCategoryId,
                            svc.ServiceCategory?.Name ?? "Expense",
                            svc.TotalAmount,
                            variance,
                            Tier: 2,
                            MatchMethod: "AliasMemory",
                            ConfidenceScore: Math.Round(conf, 4),
                            AiTokensUsed: 0,
                            Reason: $"Alias memory ({alias.HitCount}× confirmed): '{alias.NormalizedSupplierName}' → '{alias.TargetServiceKeyword}'",
                            AliasId: alias.Id));
                        matchedServiceIds.Add(svc.Id);
                    }
                }
            }

            // ── TIER 3: Master Data Vendor + Amount (±3% or ±€15) + Date + Category Heuristics (0 AI tokens) ──
            foreach (var svc in pool)
            {
                if (matchedServiceIds.Contains(svc.Id)) continue;
                decimal score = 0m;
                var reasons = new List<string>();

                if (req.VendorId.HasValue && svc.VendorId == req.VendorId.Value)
                {
                    score += 0.45m;
                    reasons.Add("Exact vendor link");
                }
                if (req.Amount.HasValue && req.Amount.Value > 0m && svc.TotalAmount > 0m)
                {
                    var diff = Math.Abs(req.Amount.Value - svc.TotalAmount);
                    var pct = diff / svc.TotalAmount;
                    if (diff <= 15m || pct <= 0.03m)
                    {
                        score += 0.35m;
                        reasons.Add($"Amount match (±€{diff:F2})");
                    }
                    else if (pct <= 0.12m)
                    {
                        score += 0.15m;
                        reasons.Add($"Close amount ({pct * 100:F1}% var)");
                    }
                }
                if (req.ServiceCategoryId.HasValue && svc.ServiceCategoryId == req.ServiceCategoryId.Value)
                {
                    score += 0.15m;
                    reasons.Add($"Category: {svc.ServiceCategory?.Name}");
                }
                if (req.InvoiceDate.HasValue && svc.ServiceDate.HasValue)
                {
                    var dayDiff = Math.Abs((req.InvoiceDate.Value.Date - svc.ServiceDate.Value.Date).TotalDays);
                    if (dayDiff <= 3)
                    {
                        score += 0.05m;
                        reasons.Add("Date window match");
                    }
                }
                var normSvcDesc = NormalizeName(svc.Description);
                if (!string.IsNullOrEmpty(normSvcDesc) && !string.IsNullOrEmpty(combinedText))
                {
                    var tokOverlap = TokenOverlap(combinedText, normSvcDesc);
                    if (combinedText.Contains(normSvcDesc, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(normSupplier) && normSupplier.Contains(normSvcDesc, StringComparison.OrdinalIgnoreCase)))
                    {
                        score += 0.40m;
                        reasons.Add($"Name match: '{svc.Description}'");
                    }
                    else if (tokOverlap >= 2)
                    {
                        score += 0.25m;
                        reasons.Add($"Keyword overlap ({tokOverlap} terms)");
                    }
                }

                if (score >= 0.45m)
                {
                    var invAmt = req.Amount ?? svc.TotalAmount;
                    candidates.Add(new InvoiceMatchCandidateDto(
                        svc.Id,
                        svc.Description,
                        svc.ServiceCategoryId,
                        svc.ServiceCategory?.Name ?? "Expense",
                        svc.TotalAmount,
                        Math.Round(invAmt - svc.TotalAmount, 2),
                        Tier: 3,
                        MatchMethod: "VendorHeuristic",
                        ConfidenceScore: Math.Round(Math.Min(0.91m, score), 4),
                        AiTokensUsed: 0,
                        Reason: string.Join(" · ", reasons),
                        AliasId: null));
                    matchedServiceIds.Add(svc.Id);
                }
            }

            // ── TIER 4: @Enterprise-DAI Semantic Fallback (Concept Synonyms + Trigram Similarity) ──
            if (!string.IsNullOrEmpty(combinedText))
            {
                var invGroups = DetectSemanticGroups(combinedText);
                foreach (var svc in pool)
                {
                    if (matchedServiceIds.Contains(svc.Id)) continue;
                    var svcNorm = NormalizeName($"{svc.Description} {svc.ServiceCategory?.Name}");
                    var svcGroups = DetectSemanticGroups(svcNorm);

                    var sharedGroups = invGroups.Intersect(svcGroups).ToList();
                    var tokenSim = JaccardTokenSimilarity(combinedText, svcNorm);
                    var trigramSim = TrigramSimilarity(combinedText, svcNorm);
                    var semScore = (decimal)Math.Min(0.82, (sharedGroups.Count > 0 ? 0.35 : 0.0) + tokenSim * 0.40 + trigramSim * 0.25);

                    if (semScore >= 0.30m)
                    {
                        var invAmt = req.Amount ?? svc.TotalAmount;
                        var groupLabel = sharedGroups.Count > 0 ? $"concept '{sharedGroups[0]}'" : "text similarity";
                        candidates.Add(new InvoiceMatchCandidateDto(
                            svc.Id,
                            svc.Description,
                            svc.ServiceCategoryId,
                            svc.ServiceCategory?.Name ?? "Expense",
                            svc.TotalAmount,
                            Math.Round(invAmt - svc.TotalAmount, 2),
                            Tier: 4,
                            MatchMethod: "AiSemantic",
                            ConfidenceScore: Math.Round(semScore, 4),
                            AiTokensUsed: 1,
                            Reason: $"Semantic match via {groupLabel} ({Math.Round(semScore * 100)}%)",
                            AliasId: null));
                    }
                }
            }

            return candidates
                .OrderBy(c => c.Tier)
                .ThenByDescending(c => c.ConfidenceScore)
                .Take(10)
                .ToList();
        }

        public async Task<(bool Success, string? Error, int StatusCode, TourServiceInvoiceLink? Link, FinanceInvoiceServiceAlias? LearnedAlias)> CreateLinkAsync(
            int tenantId,
            int tourId,
            CreateInvoiceServiceLinkRequest req,
            FinanceActorInfo actor,
            CancellationToken ct = default)
        {
            var svc = await _db.TourServices.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == req.TourServiceId && s.TourId == tourId, ct);
            if (svc == null) return (false, "TourService not found for this tour/tenant.", 404, null, null);

            var invoice = await _db.Invoices.FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Id == req.InvoiceId, ct);
            if (invoice == null) return (false, "Invoice not found for this tenant.", 404, null, null);

            var allocated = req.AllocatedAmount.HasValue && req.AllocatedAmount.Value > 0m
                ? Math.Round(req.AllocatedAmount.Value, 2)
                : Math.Round(invoice.TotalAmount > 0m ? invoice.TotalAmount : svc.TotalAmount, 2);

            var now = DateTime.UtcNow;
            var link = new TourServiceInvoiceLink
            {
                TenantId = tenantId,
                TourId = tourId,
                TourServiceId = svc.Id,
                InvoiceId = invoice.Id,
                AllocatedAmount = allocated,
                MatchMethod = string.IsNullOrWhiteSpace(req.MatchMethod) ? "Manual" : req.MatchMethod.Trim(),
                ConfidenceScore = Math.Clamp(req.ConfidenceScore, 0m, 1m),
                LinkedByUserId = actor.UserId,
                LinkedByName = actor.Name,
                LinkedAtUtc = now
            };
            _db.TourServiceInvoiceLinks.Add(link);

            // Auto-mark TourService as Done (InvoiceAutoLinked)
            svc.FinancialCloseStatus = "Done";
            svc.DoneMethod = "InvoiceAutoLinked";
            svc.LinkedInvoiceId = invoice.Id;
            svc.MarkedDoneByUserId = actor.UserId;
            svc.MarkedDoneByName = actor.Name;
            svc.MarkedDoneByRole = actor.Role;
            svc.MarkedDoneAtUtc = now;
            if (req.MarkPaid || invoice.PaymentStatus == InvoicePaymentStatus.Paid)
            {
                svc.IsPaid = true;
            }

            // Record variance on Invoice
            var variance = Math.Round(allocated - svc.TotalAmount, 2);
            if (Math.Abs(variance) > 0.01m)
            {
                var note = $"Variance vs '{svc.Description}' (Budget €{svc.TotalAmount:F2}, Invoice €{allocated:F2}): {(variance > 0 ? "+" : "")}€{variance:F2}";
                invoice.VarianceNotes = string.IsNullOrWhiteSpace(invoice.VarianceNotes)
                    ? note
                    : $"{invoice.VarianceNotes} | {note}";
            }
            invoice.IsFinanciallyDone = true;
            invoice.ReconciliationStatus = Math.Abs(variance) <= 0.01m ? ReconciliationStatus.MatchedClean : ReconciliationStatus.DiscrepancyFlagged;

            // Self-learning: promote to Tier-2 Alias Memory
            FinanceInvoiceServiceAlias? learned = null;
            var supplierRaw = !string.IsNullOrWhiteSpace(req.SupplierName) ? req.SupplierName : invoice.FromCompany;
            var normSupplier = NormalizeName(supplierRaw);
            var targetKeyword = NormalizeName(svc.Description);
            if (req.LearnAlias && !string.IsNullOrEmpty(normSupplier) && !string.IsNullOrEmpty(targetKeyword))
            {
                var vatClean = string.IsNullOrWhiteSpace(req.SupplierVatId) ? invoice.FromVAT?.Trim() : req.SupplierVatId.Trim();
                learned = await _db.FinanceInvoiceServiceAliases.FirstOrDefaultAsync(a =>
                    a.TenantId == tenantId &&
                    a.NormalizedSupplierName == normSupplier &&
                    a.TargetServiceKeyword == targetKeyword, ct);
                if (learned == null)
                {
                    learned = new FinanceInvoiceServiceAlias
                    {
                        TenantId = tenantId,
                        NormalizedSupplierName = normSupplier,
                        SupplierVatId = string.IsNullOrWhiteSpace(vatClean) ? null : vatClean,
                        NormalizedInvoiceKeyword = NormalizeName(invoice.Name),
                        TargetServiceKeyword = targetKeyword,
                        TargetServiceCategoryId = svc.ServiceCategoryId,
                        DefaultVendorId = svc.VendorId,
                        HitCount = 1,
                        ConfidenceWeight = 0.9400m,
                        LearnedFromUserId = actor.UserId,
                        LastUsedUtc = now,
                        CreatedAtUtc = now
                    };
                    _db.FinanceInvoiceServiceAliases.Add(learned);
                }
                else
                {
                    learned.HitCount += 1;
                    learned.ConfidenceWeight = Math.Min(0.9900m, learned.ConfidenceWeight + 0.0150m);
                    if (!string.IsNullOrWhiteSpace(vatClean)) learned.SupplierVatId = vatClean;
                    learned.LastUsedUtc = now;
                }
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = actor.UserId,
                UserName = actor.Name,
                UserEmail = actor.Email,
                UserRole = actor.Role,
                Action = "LINK",
                EntityName = "TourServiceInvoiceLink",
                EntityId = svc.Id.ToString(),
                Summary = $"Linked Invoice '{invoice.InvoiceNo}' (€{allocated:F2}) to '{svc.Description}' via {link.MatchMethod} (Auto-Done{(req.LearnAlias ? " + Alias Learned" : "")})",
                Timestamp = now
            });

            await _db.SaveChangesAsync(ct);
            return (true, null, 200, link, learned);
        }

        public async Task<(bool Success, string? Error)> DeleteLinkAsync(
            int tenantId,
            int tourId,
            int linkId,
            FinanceActorInfo actor,
            CancellationToken ct = default)
        {
            var link = await _db.TourServiceInvoiceLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId && l.TourId == tourId && l.Id == linkId, ct);
            if (link == null) return (false, "Invoice-service link not found.");

            var svcId = link.TourServiceId;
            _db.TourServiceInvoiceLinks.Remove(link);
            await _db.SaveChangesAsync(ct);

            var remainingLinks = await _db.TourServiceInvoiceLinks.CountAsync(l => l.TenantId == tenantId && l.TourServiceId == svcId, ct);
            if (remainingLinks == 0)
            {
                var svc = await _db.TourServices.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == svcId, ct);
                if (svc != null && string.Equals(svc.DoneMethod, "InvoiceAutoLinked", StringComparison.OrdinalIgnoreCase))
                {
                    svc.FinancialCloseStatus = "Open";
                    svc.DoneMethod = null;
                    svc.LinkedInvoiceId = null;
                    svc.IsPaid = false;
                    svc.MarkedDoneByUserId = actor.UserId;
                    svc.MarkedDoneByName = actor.Name;
                    svc.MarkedDoneByRole = actor.Role;
                    svc.MarkedDoneAtUtc = DateTime.UtcNow;
                    svc.DoneNotes = "Re-opened after removing invoice link.";
                    await _db.SaveChangesAsync(ct);
                }
            }

            return (true, null);
        }

        public Task<List<FinanceInvoiceServiceAlias>> ListAliasesAsync(int tenantId, CancellationToken ct = default) =>
            _db.FinanceInvoiceServiceAliases.AsNoTracking()
                .Where(a => a.TenantId == tenantId)
                .OrderByDescending(a => a.HitCount)
                .ThenByDescending(a => a.LastUsedUtc)
                .ToListAsync(ct);

        public async Task<bool> DeleteAliasAsync(int tenantId, int aliasId, CancellationToken ct = default)
        {
            var alias = await _db.FinanceInvoiceServiceAliases.FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == aliasId, ct);
            if (alias == null) return false;
            _db.FinanceInvoiceServiceAliases.Remove(alias);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        private static HashSet<string> DetectSemanticGroups(string text)
        {
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (group, words) in SemanticSynonymGroups)
            {
                if (tokens.Any(t => words.Contains(t, StringComparer.OrdinalIgnoreCase)))
                {
                    matched.Add(group);
                }
            }
            return matched;
        }

        private static int TokenOverlap(string a, string b)
        {
            var setA = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var setB = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return setA.Intersect(setB).Count();
        }

        private static double JaccardTokenSimilarity(string a, string b)
        {
            var setA = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var setB = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (setA.Count == 0 || setB.Count == 0) return 0.0;
            var union = setA.Union(setB).Count();
            return union == 0 ? 0.0 : (double)setA.Intersect(setB).Count() / union;
        }

        private static double TrigramSimilarity(string a, string b)
        {
            var triA = GetTrigrams(a);
            var triB = GetTrigrams(b);
            if (triA.Count == 0 || triB.Count == 0) return 0.0;
            var inter = triA.Intersect(triB).Count();
            var union = triA.Union(triB).Count();
            return union == 0 ? 0.0 : (double)inter / union;
        }

        private static HashSet<string> GetTrigrams(string s)
        {
            var clean = Regex.Replace(s ?? string.Empty, @"\s+", " ").Trim();
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (clean.Length < 3) return set;
            for (int i = 0; i <= clean.Length - 3; i++)
                set.Add(clean.Substring(i, 3));
            return set;
        }
    }
}
