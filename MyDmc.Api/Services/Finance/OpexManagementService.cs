using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class OpexDomainException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public OpexDomainException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    public class OpexSummaryCategoryDto
    {
        public int CategoryId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsPayrollConfidential { get; set; }
        public bool IsMaskedForRole { get; set; }
        public decimal TotalPlannedEur { get; set; }
        public decimal TotalPaidEur { get; set; }
        public decimal TotalUnpaidEur { get; set; }
        public int ItemCount { get; set; }
    }

    public class OpexItemViewDto
    {
        public int Id { get; set; }
        public int CategoryId { get; set; }
        public string CategoryCode { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public int? RecurringTemplateId { get; set; }
        public string PeriodMonth { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string PayeeName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public decimal ExchangeRateToEur { get; set; }
        public decimal AmountEur { get; set; }
        public DateTime DueDate { get; set; }
        public bool IsPaid { get; set; }
        public DateTime? PaidAtUtc { get; set; }
        public int? TreasuryTransactionId { get; set; }
        public bool IsPayrollConfidential { get; set; }
        public string? Notes { get; set; }
    }

    public class OpexWorkspaceDto
    {
        public bool CanViewPayrollDetail { get; set; }
        public decimal MonthlyBurnRateEur { get; set; }
        public decimal TotalOpexYearToDateEur { get; set; }
        public decimal TotalUnpaidUpcomingEur { get; set; }
        public decimal PayrollAggregatedTotalEur { get; set; }
        public decimal PayrollAggregatedPaidEur { get; set; }
        public decimal PayrollAggregatedUnpaidEur { get; set; }
        public List<OpexSummaryCategoryDto> Categories { get; set; } = new();
        public List<OpexRecurringTemplate> Templates { get; set; } = new();
        public List<OpexItemViewDto> Items { get; set; } = new();
    }

    public class CreateOpexItemRequest
    {
        public int CategoryId { get; set; }
        public string? PeriodMonth { get; set; }
        public string Title { get; set; } = string.Empty;
        public string PayeeName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public decimal? ExchangeRateToEur { get; set; }
        public DateTime? DueDate { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateOpexTemplateRequest
    {
        public int CategoryId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string PayeeName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public string Frequency { get; set; } = "Monthly";
        public int DueDayOfMonth { get; set; } = 5;
        public int? PreferredTreasuryAccountId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }

    public class OpexMaterializeResultDto
    {
        public int HorizonDays { get; set; }
        public int TemplatesEvaluated { get; set; }
        public int CreatedCount { get; set; }
        public int ExistingCount { get; set; }
    }

    public class OpexManagementService
    {
        private readonly MyDmcDbContext _context;

        public OpexManagementService(MyDmcDbContext context)
        {
            _context = context;
        }

        public static bool IsOpexAuthorized(string? role)
        {
            var r = (role ?? string.Empty).Trim();
            return r.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || r.Equals("Accountant", StringComparison.OrdinalIgnoreCase)
                || r.Equals("Manager", StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanAccessPayrollDetail(string? role)
        {
            var r = (role ?? string.Empty).Trim();
            return r.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || r.Equals("Accountant", StringComparison.OrdinalIgnoreCase);
        }

        public async Task EnsureSeedOpexAsync(CancellationToken ct = default)
        {
            if (!await _context.OpexCategories.AnyAsync(ct))
            {
                _context.OpexCategories.AddRange(
                    new OpexCategory { Code = "RENT", Name = "Office Rent & Utilities", IsPayrollConfidential = false, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "PAYROLL", Name = "Payroll & Social Insurance", IsPayrollConfidential = true, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "TECH", Name = "Software & SaaS Subscriptions", IsPayrollConfidential = false, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "MKTG", Name = "Marketing & Trade Fairs", IsPayrollConfidential = false, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "LEGAL", Name = "Accounting, Legal & Audit", IsPayrollConfidential = false, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "BANK_FEE", Name = "Bank & FX Charges", IsPayrollConfidential = false, DefaultCurrency = "EUR" },
                    new OpexCategory { Code = "GENERAL", Name = "General Office Admin", IsPayrollConfidential = false, DefaultCurrency = "EUR" }
                );
                await _context.SaveChangesAsync(ct);
            }

            if (!await _context.OpexRecurringTemplates.AnyAsync(ct))
            {
                var cats = await _context.OpexCategories.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.Id, ct);
                _context.OpexRecurringTemplates.AddRange(
                    new OpexRecurringTemplate
                    {
                        CategoryId = cats["RENT"],
                        Title = "Prague HQ Office Lease",
                        PayeeName = "Karlin Offices s.r.o.",
                        Amount = 2400.00m,
                        Currency = "EUR",
                        Frequency = "Monthly",
                        DueDayOfMonth = 5,
                        IsPayrollConfidential = false,
                        StartDate = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1)
                    },
                    new OpexRecurringTemplate
                    {
                        CategoryId = cats["TECH"],
                        Title = "Cloud Infrastructure & Microsoft 365",
                        PayeeName = "Microsoft Ireland Operations",
                        Amount = 480.00m,
                        Currency = "EUR",
                        Frequency = "Monthly",
                        DueDayOfMonth = 10,
                        IsPayrollConfidential = false,
                        StartDate = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1)
                    },
                    new OpexRecurringTemplate
                    {
                        CategoryId = cats["PAYROLL"],
                        Title = "Operations Lead Salary",
                        PayeeName = "Jan Novak - Operations Lead",
                        Amount = 4500.00m,
                        Currency = "EUR",
                        Frequency = "Monthly",
                        DueDayOfMonth = 15,
                        IsPayrollConfidential = true,
                        StartDate = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1)
                    }
                );
                await _context.SaveChangesAsync(ct);
                await MaterializeHorizonAsync(90, "System Seed", "Administrator", ct);
            }
        }

        public async Task<OpexWorkspaceDto> GetWorkspaceAsync(string userRole, string? month = null, CancellationToken ct = default)
        {
            if (!IsOpexAuthorized(userRole))
            {
                throw new OpexDomainException(403, "OPEX_FORBIDDEN", "Access Denied: Only Administrators, Accountants, and Managers can access OPEX.");
            }

            await EnsureSeedOpexAsync(ct);
            bool canViewPayroll = CanAccessPayrollDetail(userRole);

            var categories = await _context.OpexCategories.AsNoTracking().OrderBy(c => c.Id).ToListAsync(ct);
            var templatesQuery = _context.OpexRecurringTemplates.AsNoTracking().AsQueryable();
            if (!canViewPayroll)
            {
                templatesQuery = templatesQuery.Where(t => !t.IsPayrollConfidential);
            }
            var templates = await templatesQuery.OrderBy(t => t.Id).ToListAsync(ct);

            var itemsQuery = _context.OpexExpenseItems
                .Include(i => i.Category)
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(month))
            {
                string m = month.Trim();
                itemsQuery = itemsQuery.Where(i => i.PeriodMonth == m);
            }

            var allItems = await itemsQuery
                .OrderByDescending(i => i.DueDate)
                .ThenBy(i => i.Id)
                .ToListAsync(ct);

            decimal ItemEur(OpexExpenseItem i) => Math.Round(i.Amount * i.ExchangeRateToEur, 2);

            var payrollItems = allItems.Where(i => i.IsPayrollConfidential || (i.Category?.IsPayrollConfidential ?? false)).ToList();
            decimal payrollTotalEur = Math.Round(payrollItems.Sum(ItemEur), 2);
            decimal payrollPaidEur = Math.Round(payrollItems.Where(i => i.IsPaid).Sum(ItemEur), 2);
            decimal payrollUnpaidEur = Math.Round(payrollItems.Where(i => !i.IsPaid).Sum(ItemEur), 2);

            var catSummaries = categories.Select(cat =>
            {
                var catItems = allItems.Where(i => i.CategoryId == cat.Id).ToList();
                bool maskThis = cat.IsPayrollConfidential && !canViewPayroll;
                return new OpexSummaryCategoryDto
                {
                    CategoryId = cat.Id,
                    Code = cat.Code,
                    Name = cat.Name,
                    IsPayrollConfidential = cat.IsPayrollConfidential,
                    IsMaskedForRole = maskThis,
                    TotalPlannedEur = Math.Round(catItems.Sum(ItemEur), 2),
                    TotalPaidEur = Math.Round(catItems.Where(i => i.IsPaid).Sum(ItemEur), 2),
                    TotalUnpaidEur = Math.Round(catItems.Where(i => !i.IsPaid).Sum(ItemEur), 2),
                    ItemCount = maskThis ? 0 : catItems.Count
                };
            }).ToList();

            var visibleItems = allItems
                .Where(i => canViewPayroll || !(i.IsPayrollConfidential || (i.Category?.IsPayrollConfidential ?? false)))
                .Select(i => new OpexItemViewDto
                {
                    Id = i.Id,
                    CategoryId = i.CategoryId,
                    CategoryCode = i.Category?.Code ?? "GENERAL",
                    CategoryName = i.Category?.Name ?? "General",
                    RecurringTemplateId = i.RecurringTemplateId,
                    PeriodMonth = i.PeriodMonth,
                    Title = i.Title,
                    PayeeName = i.PayeeName,
                    Amount = i.Amount,
                    Currency = i.Currency,
                    ExchangeRateToEur = i.ExchangeRateToEur,
                    AmountEur = ItemEur(i),
                    DueDate = i.DueDate,
                    IsPaid = i.IsPaid,
                    PaidAtUtc = i.PaidAtUtc,
                    TreasuryTransactionId = i.TreasuryTransactionId,
                    IsPayrollConfidential = i.IsPayrollConfidential,
                    Notes = i.Notes
                })
                .ToList();

            string currentMonth = DateTime.UtcNow.ToString("yyyy-MM");
            var currentMonthItems = allItems.Where(i => i.PeriodMonth == currentMonth).ToList();
            decimal currentMonthBurn = currentMonthItems.Count > 0
                ? Math.Round(currentMonthItems.Sum(ItemEur), 2)
                : Math.Round(allItems.GroupBy(i => i.PeriodMonth).Select(g => g.Sum(ItemEur)).DefaultIfEmpty(0m).Average(), 2);

            return new OpexWorkspaceDto
            {
                CanViewPayrollDetail = canViewPayroll,
                MonthlyBurnRateEur = currentMonthBurn,
                TotalOpexYearToDateEur = Math.Round(allItems.Sum(ItemEur), 2),
                TotalUnpaidUpcomingEur = Math.Round(allItems.Where(i => !i.IsPaid).Sum(ItemEur), 2),
                PayrollAggregatedTotalEur = payrollTotalEur,
                PayrollAggregatedPaidEur = payrollPaidEur,
                PayrollAggregatedUnpaidEur = payrollUnpaidEur,
                Categories = catSummaries,
                Templates = templates,
                Items = visibleItems
            };
        }

        public async Task<List<OpexItemViewDto>> GetPayrollItemsStrictAsync(string userRole, CancellationToken ct = default)
        {
            if (!CanAccessPayrollDetail(userRole))
            {
                throw new OpexDomainException(403, "PAYROLL_CONFIDENTIAL", "Confidential: Only Administrators and Accountants can access individual Payroll rows.");
            }

            await EnsureSeedOpexAsync(ct);
            var rows = await _context.OpexExpenseItems
                .Include(i => i.Category)
                .AsNoTracking()
                .Where(i => i.IsPayrollConfidential || (i.Category != null && i.Category.IsPayrollConfidential))
                .OrderByDescending(i => i.DueDate)
                .ToListAsync(ct);

            return rows.Select(i => new OpexItemViewDto
            {
                Id = i.Id,
                CategoryId = i.CategoryId,
                CategoryCode = i.Category?.Code ?? "PAYROLL",
                CategoryName = i.Category?.Name ?? "Payroll & Social Insurance",
                RecurringTemplateId = i.RecurringTemplateId,
                PeriodMonth = i.PeriodMonth,
                Title = i.Title,
                PayeeName = i.PayeeName,
                Amount = i.Amount,
                Currency = i.Currency,
                ExchangeRateToEur = i.ExchangeRateToEur,
                AmountEur = Math.Round(i.Amount * i.ExchangeRateToEur, 2),
                DueDate = i.DueDate,
                IsPaid = i.IsPaid,
                PaidAtUtc = i.PaidAtUtc,
                TreasuryTransactionId = i.TreasuryTransactionId,
                IsPayrollConfidential = true,
                Notes = i.Notes
            }).ToList();
        }

        public async Task<OpexExpenseItem> CreateItemAsync(
            CreateOpexItemRequest req,
            string actorEmail,
            string userRole,
            CancellationToken ct = default)
        {
            if (!IsOpexAuthorized(userRole))
            {
                throw new OpexDomainException(403, "OPEX_FORBIDDEN", "Access Denied.");
            }
            await EnsureSeedOpexAsync(ct);

            var category = await _context.OpexCategories.FirstOrDefaultAsync(c => c.Id == req.CategoryId, ct);
            if (category == null)
            {
                throw new OpexDomainException(404, "CATEGORY_NOT_FOUND", $"OPEX Category #{req.CategoryId} not found.");
            }
            if (category.IsPayrollConfidential && !CanAccessPayrollDetail(userRole))
            {
                throw new OpexDomainException(403, "PAYROLL_CONFIDENTIAL", "Confidential: Managers cannot create or edit individual Payroll expenses.");
            }
            if (req.Amount <= 0m || string.IsNullOrWhiteSpace(req.Title))
            {
                throw new OpexDomainException(400, "INVALID_OPEX_ITEM", "Title and positive Amount are required.");
            }

            DateTime due = req.DueDate ?? DateTime.UtcNow.Date;
            string ccy = string.IsNullOrWhiteSpace(req.Currency) ? category.DefaultCurrency : req.Currency.Trim().ToUpperInvariant();
            string periodMonth = !string.IsNullOrWhiteSpace(req.PeriodMonth) ? req.PeriodMonth.Trim() : due.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            var item = new OpexExpenseItem
            {
                CategoryId = category.Id,
                PeriodMonth = periodMonth,
                Title = req.Title.Trim(),
                PayeeName = req.PayeeName?.Trim() ?? string.Empty,
                Amount = Math.Round(req.Amount, 2),
                Currency = ccy,
                ExchangeRateToEur = req.ExchangeRateToEur ?? TreasuryAccountService.GetDefaultRateToEur(ccy),
                DueDate = due,
                IsPaid = false,
                IsPayrollConfidential = category.IsPayrollConfidential,
                Notes = req.Notes?.Trim(),
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.OpexExpenseItems.Add(item);
            await _context.SaveChangesAsync(ct);

            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = userRole,
                Action = "CREATE",
                EntityName = "OpexExpenseItem",
                EntityId = item.Id.ToString(),
                Summary = category.IsPayrollConfidential
                    ? $"Created confidential Payroll OPEX item #{item.Id} ({periodMonth})"
                    : $"Created OPEX item '{item.Title}' ({item.Amount:N2} {item.Currency})",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(ct);

            return item;
        }

        public async Task<OpexRecurringTemplate> CreateTemplateAsync(
            CreateOpexTemplateRequest req,
            string actorEmail,
            string userRole,
            CancellationToken ct = default)
        {
            if (!IsOpexAuthorized(userRole))
            {
                throw new OpexDomainException(403, "OPEX_FORBIDDEN", "Access Denied.");
            }
            await EnsureSeedOpexAsync(ct);

            var category = await _context.OpexCategories.FirstOrDefaultAsync(c => c.Id == req.CategoryId, ct);
            if (category == null)
            {
                throw new OpexDomainException(404, "CATEGORY_NOT_FOUND", $"OPEX Category #{req.CategoryId} not found.");
            }
            if (category.IsPayrollConfidential && !CanAccessPayrollDetail(userRole))
            {
                throw new OpexDomainException(403, "PAYROLL_CONFIDENTIAL", "Confidential: Managers cannot create Payroll recurring templates.");
            }

            var template = new OpexRecurringTemplate
            {
                CategoryId = category.Id,
                Title = req.Title.Trim(),
                PayeeName = req.PayeeName?.Trim() ?? string.Empty,
                Amount = Math.Round(req.Amount, 2),
                Currency = string.IsNullOrWhiteSpace(req.Currency) ? category.DefaultCurrency : req.Currency.Trim().ToUpperInvariant(),
                Frequency = string.IsNullOrWhiteSpace(req.Frequency) ? "Monthly" : req.Frequency.Trim(),
                DueDayOfMonth = Math.Clamp(req.DueDayOfMonth, 1, 28),
                PreferredTreasuryAccountId = req.PreferredTreasuryAccountId,
                IsPayrollConfidential = category.IsPayrollConfidential,
                IsActive = true,
                StartDate = (req.StartDate ?? DateTime.UtcNow.Date).Date,
                EndDate = req.EndDate?.Date
            };

            _context.OpexRecurringTemplates.Add(template);
            await _context.SaveChangesAsync(ct);
            return template;
        }

        public async Task<OpexMaterializeResultDto> MaterializeHorizonAsync(
            int horizonDays,
            string actorEmail,
            string userRole,
            CancellationToken ct = default)
        {
            if (!IsOpexAuthorized(userRole))
            {
                throw new OpexDomainException(403, "OPEX_FORBIDDEN", "Access Denied.");
            }
            await EnsureSeedOpexAsync(ct);

            int clampedDays = Math.Clamp(horizonDays, 30, 365);
            DateTime today = DateTime.UtcNow.Date;
            DateTime horizonEnd = today.AddDays(clampedDays);

            var templates = await _context.OpexRecurringTemplates
                .Where(t => t.IsActive)
                .ToListAsync(ct);

            var categories = await _context.OpexCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
            var existingPairs = await _context.OpexExpenseItems
                .AsNoTracking()
                .Where(i => i.RecurringTemplateId.HasValue)
                .Select(i => new { i.RecurringTemplateId, i.PeriodMonth })
                .ToListAsync(ct);

            var pairSet = existingPairs
                .Select(x => $"{x.RecurringTemplateId!.Value}|{x.PeriodMonth}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            int created = 0;
            int existing = 0;
            var currentMonthStart = new DateTime(today.Year, today.Month, 1);

            foreach (var tmpl in templates)
            {
                int monthStep = tmpl.Frequency.Equals("Annual", StringComparison.OrdinalIgnoreCase)
                    ? 12
                    : (tmpl.Frequency.Equals("Quarterly", StringComparison.OrdinalIgnoreCase) ? 3 : 1);

                var tmplMonthStart = new DateTime(tmpl.StartDate.Year, tmpl.StartDate.Month, 1);
                var cursor = tmplMonthStart > currentMonthStart ? tmplMonthStart : currentMonthStart;

                while (cursor <= horizonEnd)
                {
                    if (tmpl.EndDate.HasValue && cursor > tmpl.EndDate.Value)
                    {
                        break;
                    }

                    string periodMonth = cursor.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                    string key = $"{tmpl.Id}|{periodMonth}";
                    if (pairSet.Contains(key))
                    {
                        existing++;
                    }
                    else
                    {
                        int day = Math.Min(tmpl.DueDayOfMonth, DateTime.DaysInMonth(cursor.Year, cursor.Month));
                        DateTime dueDate = new DateTime(cursor.Year, cursor.Month, day);
                        bool isPayroll = tmpl.IsPayrollConfidential || (categories.TryGetValue(tmpl.CategoryId, out var cat) && cat.IsPayrollConfidential);

                        _context.OpexExpenseItems.Add(new OpexExpenseItem
                        {
                            CategoryId = tmpl.CategoryId,
                            RecurringTemplateId = tmpl.Id,
                            PeriodMonth = periodMonth,
                            Title = tmpl.Title,
                            PayeeName = tmpl.PayeeName,
                            Amount = tmpl.Amount,
                            Currency = tmpl.Currency,
                            ExchangeRateToEur = TreasuryAccountService.GetDefaultRateToEur(tmpl.Currency),
                            DueDate = dueDate,
                            IsPaid = false,
                            IsPayrollConfidential = isPayroll,
                            Notes = "Materialized from recurring template",
                            CreatedAtUtc = DateTime.UtcNow
                        });
                        pairSet.Add(key);
                        created++;
                    }

                    cursor = cursor.AddMonths(monthStep);
                }
            }

            if (created > 0)
            {
                await _context.SaveChangesAsync(ct);
            }

            return new OpexMaterializeResultDto
            {
                HorizonDays = clampedDays,
                TemplatesEvaluated = templates.Count,
                CreatedCount = created,
                ExistingCount = existing
            };
        }

        public async Task<OpexExpenseItem> PayItemAsync(
            int itemId,
            int treasuryAccountId,
            string actorEmail,
            string userRole,
            CancellationToken ct = default)
        {
            if (!IsOpexAuthorized(userRole))
            {
                throw new OpexDomainException(403, "OPEX_FORBIDDEN", "Access Denied.");
            }

            var item = await _context.OpexExpenseItems
                .Include(i => i.Category)
                .FirstOrDefaultAsync(i => i.Id == itemId, ct);

            if (item == null)
            {
                throw new OpexDomainException(404, "OPEX_NOT_FOUND", $"OPEX item #{itemId} not found.");
            }
            if ((item.IsPayrollConfidential || (item.Category?.IsPayrollConfidential ?? false)) && !CanAccessPayrollDetail(userRole))
            {
                throw new OpexDomainException(403, "PAYROLL_CONFIDENTIAL", "Confidential: Managers cannot inspect or execute individual Payroll disbursements.");
            }
            if (item.IsPaid)
            {
                throw new OpexDomainException(409, "ALREADY_PAID", $"OPEX item #{itemId} has already been paid.");
            }

            var treasurySvc = new TreasuryAccountService(_context);
            await treasurySvc.EnsureSeedAccountsAsync(ct);

            var account = await _context.TreasuryAccounts.FirstOrDefaultAsync(a => a.Id == treasuryAccountId, ct);
            if (account == null)
            {
                throw new OpexDomainException(404, "ACCOUNT_NOT_FOUND", $"Treasury account #{treasuryAccountId} not found.");
            }

            decimal itemEur = Math.Round(item.Amount * item.ExchangeRateToEur, 2);
            decimal accountRateToEur = TreasuryAccountService.GetDefaultRateToEur(account.Currency);
            decimal txAmountInAccountCurrency = string.Equals(account.Currency, item.Currency, StringComparison.OrdinalIgnoreCase)
                ? item.Amount
                : Math.Round(itemEur / accountRateToEur, 2);

            var tx = await treasurySvc.RecordTransactionAsync(new CreateTreasuryTransactionRequest
            {
                TreasuryAccountId = account.Id,
                TransactionDate = DateTime.UtcNow,
                Direction = TreasuryTransactionDirection.Outflow,
                Amount = txAmountInAccountCurrency,
                Currency = account.Currency,
                CounterpartyName = item.IsPayrollConfidential ? "Confidential Payroll Disbursement" : (string.IsNullOrWhiteSpace(item.PayeeName) ? item.Title : item.PayeeName),
                Notes = item.IsPayrollConfidential ? $"OPEX Payroll ({item.PeriodMonth})" : $"OPEX: {item.Title} ({item.PeriodMonth})"
            }, actorEmail, userRole, ct);

            tx.LinkedOpexId = item.Id;
            tx.ReconciliationState = TreasuryReconciliationState.ManuallyAllocated;

            item.IsPaid = true;
            item.PaidAtUtc = DateTime.UtcNow;
            item.TreasuryTransactionId = tx.Id;
            await _context.SaveChangesAsync(ct);

            return item;
        }
    }
}
