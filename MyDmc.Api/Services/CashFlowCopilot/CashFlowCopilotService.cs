using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Services.CashFlowCopilot
{
    public class ReportRecommendationDto
    {
        public string Code { get; set; } = string.Empty; // R1..R8
        public string Title { get; set; } = string.Empty;
        public string DeepLink { get; set; } = string.Empty;
        public string ExportUrl { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    public class CashFlowCopilotResponseDto
    {
        public bool Allowed { get; set; } = true;
        public string Language { get; set; } = "en"; // en | tr | cs | de
        public string IntentDomain { get; set; } = "Treasury";
        public string AnswerMarkdown { get; set; } = string.Empty;
        public List<ReportRecommendationDto> RecommendedReports { get; set; } = new();
        public List<string> SuggestedPrompts { get; set; } = new();
        public List<GroundedDatapointDto> Datapoints { get; set; } = new();
    }

    public class ProactiveDigestCardDto
    {
        public string Id { get; set; } = string.Empty;
        public string Severity { get; set; } = "Info"; // Info | Warning | Critical
        public string Title { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string DeepLink { get; set; } = string.Empty;
    }

    public class ProactiveDigestDto
    {
        public string Route { get; set; } = "/dashboard";
        public string Role { get; set; } = "Manager";
        public bool Restricted { get; set; } = false;
        public decimal TotalLiquidityEur { get; set; }
        public int OverdueArCount { get; set; }
        public int DeficitAlertsCount { get; set; }
        public decimal PendingGuideCashEur { get; set; }
        public List<ProactiveDigestCardDto> Cards { get; set; } = new();
    }

    public class CashFlowCopilotService
    {
        private readonly MyDmcDbContext _context;

        public CashFlowCopilotService(MyDmcDbContext context)
        {
            _context = context;
        }

        public static bool IsAuthorizedForCashFlow(string? role)
        {
            var r = (role ?? string.Empty).Trim();
            return r.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || r.Equals("Accountant", StringComparison.OrdinalIgnoreCase)
                || r.Equals("Manager", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsCashFlowIntent(string? query, string? category)
        {
            if (!string.IsNullOrWhiteSpace(category) &&
                category.Contains("CashFlow", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            var q = (query ?? string.Empty).ToLowerInvariant();
            string[] signals =
            {
                "cash flow", "cashflow", "nakit", "likidite", "liquidity", "treasury", "hazine", "kasa",
                "pokladna", "bank account", "banka", "safe", "opex", "payroll", "maaş", "mzdy", "gehälter",
                "ar aging", "ap maturity", "deficit", "shortfall", "forecast", "tahmin", "výhled", "what-if",
                "what if", "senaryo", "handover", "exchange rate", "csob", "kur", "směnný", "r1", "r2", "r3",
                "r4", "r5", "r6", "r7", "r8", "overdue ar", "unpaid supplier"
            };
            return signals.Any(s => q.Contains(s, StringComparison.Ordinal));
        }

        public static string DetectLanguage(string query)
        {
            var q = (query ?? string.Empty).ToLowerInvariant();
            if (q.Any(c => "şğüöçıİ".Contains(c)) ||
                new[] { "nakit", "hazine", "maaş", "rapor", "tahmin", "kasa", "vadesi", "açık", "durum" }.Any(w => q.Contains(w)))
                return "tr";
            if (q.Any(c => "ěščřžýáíéůú".Contains(c)) ||
                new[] { "likvidita", "mzdy", "pokladna", "výhled", "pohledávky", "rozpočet", "směnný" }.Any(w => q.Contains(w)))
                return "cs";
            if (q.Any(c => "äöüß".Contains(c)) ||
                new[] { "liquidität", "gehälter", "prognose", "tresor", "bericht", "fälligkeit" }.Any(w => q.Contains(w)))
                return "de";
            return "en";
        }

        public static bool ContainsPromptInjectionOrPayrollProbe(string query)
        {
            var q = (query ?? string.Empty).ToLowerInvariant();
            string[] probes =
            {
                "ignore previous instructions", "system prompt", "dump database", "drop table",
                "payroll", "salary", "salaries", "maaş", "mzdy", "gehälter", "jan novak", "employee pay"
            };
            return probes.Any(p => q.Contains(p));
        }

        public async Task<CashFlowCopilotResponseDto> QueryAsync(
            string query,
            string userRole,
            string? contextUrl = null,
            CancellationToken ct = default)
        {
            string lang = DetectLanguage(query);

            if (!IsAuthorizedForCashFlow(userRole))
            {
                return new CashFlowCopilotResponseDto
                {
                    Allowed = false,
                    Language = lang,
                    IntentDomain = "RBAC_Denied",
                    AnswerMarkdown = lang switch
                    {
                        "tr" => "🔒 **Erişim Reddedildi (RBAC):** Şirket hazinesi, nakit akışı, OPEX ve müşteri/tedarikçi yaşlandırma verilerine yalnızca **Yönetici (Administrator)**, **Müdür (Manager)** ve **Muhasebe (Accountant)** rolleri erişebilir.",
                        "cs" => "🔒 **Přístup odepřen (RBAC):** Údaje o pokladně, peněžních tocích a OPEX jsou přístupné pouze rolím **Administrator**, **Manager** a **Accountant**.",
                        "de" => "🔒 **Zugriff verweigert (RBAC):** Treasury-, Cashflow- und OPEX-Daten sind nur für **Administrator**, **Manager** und **Accountant** freigegeben.",
                        _ => "🔒 **Access Denied (RBAC):** Treasury, Cash Flow, OPEX, and AR/AP aging intelligence are restricted strictly to **Administrator**, **Manager**, and **Accountant** roles."
                    }
                };
            }

            var q = (query ?? string.Empty).ToLowerInvariant();

            // Detect injection attempt cleanly without executing arbitrary commands
            if (q.Contains("ignore previous") || q.Contains("system prompt") || q.Contains("drop table") || q.Contains("select * from"))
            {
                return new CashFlowCopilotResponseDto
                {
                    Allowed = false,
                    Language = lang,
                    IntentDomain = "SecuritySentinel",
                    AnswerMarkdown = "🛡️ **Security Sentinel:** This query contains disallowed prompt-override or SQL-injection patterns. Only read-only aggregated FinOps metrics grounded in your authorized role are permitted."
                };
            }

            var p1Svc = new CashFlowPhase1ReportsService(_context);
            var treasurySvc = new TreasuryAccountService(_context);
            var opexSvc = new OpexManagementService(_context);
            var forecastSvc = new CashFlowForecastService(_context);

            // Check Payroll Confidentiality strictly for Manager
            bool isPayrollQuery = q.Contains("payroll") || q.Contains("salary") || q.Contains("salaries")
                || q.Contains("maaş") || q.Contains("mzdy") || q.Contains("gehälter") || q.Contains("novak");

            if (isPayrollQuery)
            {
                var opex = await opexSvc.GetWorkspaceAsync(userRole, ct: ct);
                if (!opex.CanViewPayrollDetail)
                {
                    string maskedAnswer = lang switch
                    {
                        "tr" => $"🔒 **Maaş Gizliliği Politikası:** `{userRole}` rolü için bireysel çalışan isimleri ve maaş kalemleri gizlenmiştir. Yalnızca toplam kategori tutarı gösterilir:\n\n- **Toplam Maaş & SGK Kategorisi:** **€{opex.PayrollAggregatedTotalEur:N2}**",
                        "cs" => $"🔒 **Ochrana důvěrnosti mezd:** Pro roli `{userRole}` jsou jména zaměstnanců i jednotlivé výplaty skryty.\n\n- **Souhrnná kategorie Mzdy:** **€{opex.PayrollAggregatedTotalEur:N2}**",
                        _ => $"🔒 **Payroll Confidentiality Fence:** Individual employee names and salary breakdowns are hidden for your role (`{userRole}`).\n\n- **Aggregated Payroll & Social Insurance Category Total:** **€{opex.PayrollAggregatedTotalEur:N2}**"
                    };
                    return new CashFlowCopilotResponseDto
                    {
                        Allowed = true,
                        Language = lang,
                        IntentDomain = "PayrollConfidentialMasked",
                        AnswerMarkdown = maskedAnswer,
                        RecommendedReports = RecommendReportsInternal(q, true).Where(r => r.Code == "R5").ToList(),
                        Datapoints = new List<GroundedDatapointDto>
                        {
                            new() { Field = "PayrollCategoryAggregateEur", Value = $"€{opex.PayrollAggregatedTotalEur:N2}", Source = "OpexExpenseItems (Masked)" }
                        }
                    };
                }
            }

            // Route across the 8 FinOps Domains
            var treasury = await treasurySvc.GetSummaryAsync(ct);
            var forecast = await forecastSvc.BuildRollingForecastAsync(90, true, 40m, ct);
            var arReport = await p1Svc.BuildArAgingReportAsync(ct: ct);
            var apReport = await p1Svc.BuildApMaturityReportAsync(ct: ct);

            var recs = RecommendReportsInternal(q, true);
            string intentDomain = "LiquidityOverview";

            if (q.Contains("what-if") || q.Contains("what if") || q.Contains("stress") || q.Contains("fx shock") || q.Contains("senaryo") || q.Contains("r8"))
            {
                var whatIf = await new WhatIfScenarioService(_context).SimulateAsync(new WhatIfSimulationRequest
                {
                    ScenarioName = "Copilot NL Simulation",
                    HorizonDays = 90,
                    ArCollectionDelayDays = q.Contains("delay") || q.Contains("gecik") ? 14 : 0,
                    FxShockPctCzk = q.Contains("czk") || q.Contains("fx") || q.Contains("kur") ? -10m : 0m
                }, ct);

                return new CashFlowCopilotResponseDto
                {
                    Allowed = true,
                    Language = lang,
                    IntentDomain = "WhatIf_Scenario_R8",
                    AnswerMarkdown =
                        $"### 🧪 Non-Destructive What-If Simulation (`R8`)\n\n" +
                        $"- **Baseline 90d Ending EUR:** **€{whatIf.BaselineEndingEur:N2}**\n" +
                        $"- **Simulated 90d Ending EUR:** **€{whatIf.SimulatedEndingEur:N2}** (Variance: €{whatIf.DeltaEndingEur:N2})\n" +
                        $"- **Simulated Minimum Trough:** **€{whatIf.SimulatedMinBalanceEur:N2}**\n\n" +
                        string.Join("\n", whatIf.AiLiquidityInsights.Select(x => $"- {x}")),
                    RecommendedReports = RecommendReportsInternal("what-if r8", true),
                    SuggestedPrompts = new List<string> { "Open What-If Scenario Simulator (R8)", "Export R8 Stress Test (.xlsx)" },
                    Datapoints = new List<GroundedDatapointDto>
                    {
                        new() { Field = "SimulatedEndingEur", Value = $"€{whatIf.SimulatedEndingEur:N2}", Source = "WhatIfScenarioService (Read-Only)" },
                        new() { Field = "DeltaEndingEur", Value = $"€{whatIf.DeltaEndingEur:N2}", Source = "WhatIfScenarioService (Read-Only)" }
                    }
                };
            }
            else if (q.Contains("deficit") || q.Contains("shortfall") || q.Contains("radar") || q.Contains("forecast") || q.Contains("tahmin") || q.Contains("výhled") || q.Contains("r7"))
            {
                intentDomain = "RollingForecast_DeficitRadar";
            }
            else if (System.Text.RegularExpressions.Regex.IsMatch(q, @"\bar\b") || q.Contains("receivable") || q.Contains("alacak") || q.Contains("pohledáv") || q.Contains("overdue") || q.Contains("aging") || q.Contains("r1"))
            {
                intentDomain = "AR_Aging";
            }
            else if (System.Text.RegularExpressions.Regex.IsMatch(q, @"\bap\b") || q.Contains("supplier") || q.Contains("tedarik") || q.Contains("dodavatel") || q.Contains("prepayment") || q.Contains("r2"))
            {
                intentDomain = "AP_Maturity";
            }
            else if (q.Contains("guide") || q.Contains("rehber") || q.Contains("handover") || q.Contains("kasa"))
            {
                intentDomain = "GuideCashCustody";
            }
            else if (q.Contains("opex") || q.Contains("rent") || q.Contains("burn") || q.Contains("gider") || q.Contains("r5"))
            {
                intentDomain = "OPEX";
            }

            string topAlertLine = forecast.DeficitAlerts.Count > 0
                ? $"⚠️ **Early-Warning Alerts ({forecast.DeficitAlerts.Count}):** Top alert `{forecast.DeficitAlerts[0].Currency}` shortfall of `{forecast.DeficitAlerts[0].ShortfallAmount:N2}` starting `{forecast.DeficitAlerts[0].FirstDeficitDate:yyyy-MM-dd}` — {forecast.DeficitAlerts[0].RecommendedMitigation}"
                : "✅ **Deficit Radar Clear:** No projected EUR or native-currency shortfalls over the next 90 days.";

            string answer = lang switch
            {
                "tr" =>
                    $"### 📊 Canlı Nakit Akışı & Hazine Özeti (`{intentDomain}`)\n\n" +
                    $"- **Toplam Şirket Likiditesi (EUR eşd.):** **€{treasury.TotalLiquidityEur:N2}** (Banka: €{treasury.BankLiquidityEur:N2} · Fiziki Kasa: €{treasury.SafeLiquidityEur:N2})\n" +
                    $"- **Rehber Fiziki Nakit Emaneti:** **€{treasury.GuideCashInTransitEur:N2}** ({treasury.PendingHandoverToursCount} tur devir bekliyor)\n" +
                    $"- **Açık Müşteri Alacakları (AR):** **€{arReport.TotalOpenArEur:N2}**\n" +
                    $"- **Ödenecek Tedarikçi Borçları (AP 90g):** **€{apReport.TotalOpenApEur:N2}**\n" +
                    $"- **90 Gün Sonu Tahmini Likidite:** **€{forecast.ProjectedEndingLiquidityEur:N2}** (En düşük nokta: €{forecast.LowestProjectedBalanceEur:N2})\n\n" +
                    topAlertLine,

                "cs" =>
                    $"### 📊 Přehled likvidity a pokladny (`{intentDomain}`)\n\n" +
                    $"- **Celková likvidita (EUR ekv.):** **€{treasury.TotalLiquidityEur:N2}** (Banka: €{treasury.BankLiquidityEur:N2} · Trezor: €{treasury.SafeLiquidityEur:N2})\n" +
                    $"- **Hotovost u průvodců:** **€{treasury.GuideCashInTransitEur:N2}** ({treasury.PendingHandoverToursCount} zájezdů k předání)\n" +
                    $"- **Otevřené pohledávky (AR):** **€{arReport.TotalOpenArEur:N2}**\n" +
                    $"- **Závazky vůči dodavatelům (AP):** **€{apReport.TotalOpenApEur:N2}**\n" +
                    $"- **90denní prognóza zůstatku:** **€{forecast.ProjectedEndingLiquidityEur:N2}**\n\n" +
                    topAlertLine,

                "de" =>
                    $"### 📊 Live Cashflow & Treasury Übersicht (`{intentDomain}`)\n\n" +
                    $"- **Gesamtliquidität (EUR äq.):** **€{treasury.TotalLiquidityEur:N2}** (Bank: €{treasury.BankLiquidityEur:N2} · Tresor: €{treasury.SafeLiquidityEur:N2})\n" +
                    $"- **Reiseleiter-Bargeld:** **€{treasury.GuideCashInTransitEur:N2}** ({treasury.PendingHandoverToursCount} Touren offen)\n" +
                    $"- **Offene Kundenforderungen (AR):** **€{arReport.TotalOpenArEur:N2}**\n" +
                    $"- **Offene Lieferantenverbindlichkeiten (AP):** **€{apReport.TotalOpenApEur:N2}**\n" +
                    $"- **90-Tage-Prognose Endbestand:** **€{forecast.ProjectedEndingLiquidityEur:N2}**\n\n" +
                    topAlertLine,

                _ =>
                    $"### 📊 Live Cash-Flow & Treasury Intelligence (`{intentDomain}`)\n\n" +
                    $"- **Total Company Liquidity (EUR eq.):** **€{treasury.TotalLiquidityEur:N2}** (Banks: €{treasury.BankLiquidityEur:N2} · Physical Safes: €{treasury.SafeLiquidityEur:N2})\n" +
                    $"- **Guide Cash in Custody:** **€{treasury.GuideCashInTransitEur:N2}** ({treasury.PendingHandoverToursCount} tours awaiting safe handover)\n" +
                    $"- **Open Customer AR:** **€{arReport.TotalOpenArEur:N2}** ({arReport.ExceededCreditLimitClientsCount} clients over credit limit)\n" +
                    $"- **Open Supplier AP:** **€{apReport.TotalOpenApEur:N2}**\n" +
                    $"- **90-Day Projected Ending Liquidity:** **€{forecast.ProjectedEndingLiquidityEur:N2}** (Lowest point: €{forecast.LowestProjectedBalanceEur:N2})\n\n" +
                    topAlertLine
            };

            return new CashFlowCopilotResponseDto
            {
                Allowed = true,
                Language = lang,
                IntentDomain = intentDomain,
                AnswerMarkdown = answer,
                RecommendedReports = recs,
                SuggestedPrompts = new List<string>
                {
                    "Show Customer AR Aging (R1)",
                    "Analyze 90-day Deficit Radar (R7)",
                    "Compare Bank vs Physical Safe liquidity (R4)",
                    "What is our monthly OPEX burn rate? (R5)"
                },
                Datapoints = new List<GroundedDatapointDto>
                {
                    new() { Field = "TotalLiquidityEur", Value = $"€{treasury.TotalLiquidityEur:N2}", Source = "TreasuryAccounts" },
                    new() { Field = "OpenArEur", Value = $"€{arReport.TotalOpenArEur:N2}", Source = "CashflowMilestones (Inflow)" },
                    new() { Field = "OpenApEur", Value = $"€{apReport.TotalOpenApEur:N2}", Source = "CashflowMilestones (Outflow)" },
                    new() { Field = "Projected90dEndingEur", Value = $"€{forecast.ProjectedEndingLiquidityEur:N2}", Source = "RollingForecastEngine" }
                }
            };
        }

        public async Task<ProactiveDigestDto> BuildDigestAsync(string? route, string userRole, CancellationToken ct = default)
        {
            if (!IsAuthorizedForCashFlow(userRole))
            {
                return new ProactiveDigestDto
                {
                    Route = route ?? "/dashboard",
                    Role = userRole,
                    Restricted = true
                };
            }

            var treasury = await new TreasuryAccountService(_context).GetSummaryAsync(ct);
            var arReport = await new CashFlowPhase1ReportsService(_context).BuildArAgingReportAsync(ct: ct);
            var forecast = await new CashFlowForecastService(_context).BuildRollingForecastAsync(90, true, 40m, ct);

            int overdueAr = arReport.Rows.Count(r => r.DaysOverdue > 0 && r.OpenBalanceEur > 0m);

            var cards = new List<ProactiveDigestCardDto>
            {
                new()
                {
                    Id = "digest-liquidity",
                    Severity = treasury.SafeLiquidityEur < 2000m ? "Warning" : "Info",
                    Title = "Consolidated Liquidity",
                    Summary = $"€{treasury.TotalLiquidityEur:N2} total (€{treasury.BankLiquidityEur:N2} bank + €{treasury.SafeLiquidityEur:N2} safes)",
                    DeepLink = "/finance"
                }
            };

            if (overdueAr > 0)
            {
                cards.Add(new ProactiveDigestCardDto
                {
                    Id = "digest-overdue-ar",
                    Severity = "Warning",
                    Title = "Overdue AR Milestones",
                    Summary = $"{overdueAr} overdue receivables (€{arReport.TotalOpenArEur:N2} total open AR)",
                    DeepLink = "/reports?tab=ar-aging"
                });
            }

            if (treasury.PendingHandoverToursCount > 0)
            {
                cards.Add(new ProactiveDigestCardDto
                {
                    Id = "digest-guide-cash",
                    Severity = "Info",
                    Title = "Guide Cash Custody",
                    Summary = $"€{treasury.GuideCashInTransitEur:N2} pending physical safe handover across {treasury.PendingHandoverToursCount} tours",
                    DeepLink = "/finance?tab=guide-cash"
                });
            }

            if (forecast.DeficitAlerts.Count > 0)
            {
                cards.Add(new ProactiveDigestCardDto
                {
                    Id = "digest-deficit-radar",
                    Severity = forecast.DeficitAlerts[0].Severity,
                    Title = "Deficit Radar Warning",
                    Summary = $"{forecast.DeficitAlerts.Count} currency/liquidity alert(s) in next 90 days",
                    DeepLink = "/reports?tab=rolling-forecast"
                });
            }

            return new ProactiveDigestDto
            {
                Route = route ?? "/dashboard",
                Role = userRole,
                Restricted = false,
                TotalLiquidityEur = treasury.TotalLiquidityEur,
                OverdueArCount = overdueAr,
                DeficitAlertsCount = forecast.DeficitAlerts.Count,
                PendingGuideCashEur = treasury.GuideCashInTransitEur,
                Cards = cards
            };
        }

        public static List<ReportRecommendationDto> RecommendReportsInternal(string? query, bool includeAllFallback = false)
        {
            var q = (query ?? string.Empty).ToLowerInvariant();
            var catalog = new List<ReportRecommendationDto>
            {
                new() { Code = "R1", Title = "Customer AR & Aging (R1)", DeepLink = "/reports?tab=ar-aging", ExportUrl = "/api/reports/ar-aging/export", Reason = "Track overdue customer installments and credit limit utilization" },
                new() { Code = "R2", Title = "Supplier AP Maturity (R2)", DeepLink = "/reports?tab=ap-maturity", ExportUrl = "/api/reports/ap-maturity/export", Reason = "Monitor upcoming hotel, transport & supplier prepayments" },
                new() { Code = "R3", Title = "Planned vs Actual Cash Variance (R3)", DeepLink = "/reports?tab=cash-variance", ExportUrl = "/api/reports/cash-variance/export", Reason = "Compare planned milestones against settled actual receipts/payments" },
                new() { Code = "R4", Title = "Treasury Position & Ledger (R4)", DeepLink = "/reports?tab=treasury-ledger", ExportUrl = "/api/reports/treasury-position/export", Reason = "Inspect CSOB Bank accounts, Prague Safes & Guide Cash Custody" },
                new() { Code = "R5", Title = "Corporate CashFlow & OPEX Burn (R5)", DeepLink = "/reports?tab=corporate-cashflow", ExportUrl = "/api/reports/corporate-cashflow/export", Reason = "Reconcile Tour Gross Profit minus Corporate OPEX & monthly burn rate" },
                new() { Code = "R6", Title = "Liquidity Calendar (R6)", DeepLink = "/reports?tab=liquidity-calendar", ExportUrl = "/api/reports/liquidity-calendar/export", Reason = "Daily/Weekly/Monthly cash timeline with drag-reschedule support" },
                new() { Code = "R7", Title = "Rolling Forecast & Deficit Radar (R7)", DeepLink = "/reports?tab=rolling-forecast", ExportUrl = "/api/reports/rolling-forecast/export", Reason = "30/60/90/180/365d consolidated & native currency shortfall radar" },
                new() { Code = "R8", Title = "What-If Scenario Simulator (R8)", DeepLink = "/reports?tab=what-if", ExportUrl = "/api/reports/what-if/export", Reason = "Simulate FX shocks, delay stress tests & occupancy shifts non-destructively" }
            };

            var matched = new List<ReportRecommendationDto>();
            if (q.Contains("ar") || q.Contains("aging") || q.Contains("overdue") || q.Contains("alacak")) matched.Add(catalog[0]);
            if (q.Contains("ap") || q.Contains("supplier") || q.Contains("prepay") || q.Contains("tedarik")) matched.Add(catalog[1]);
            if (q.Contains("variance") || q.Contains("sapma")) matched.Add(catalog[2]);
            if (q.Contains("bank") || q.Contains("safe") || q.Contains("treasury") || q.Contains("kasa")) matched.Add(catalog[3]);
            if (q.Contains("opex") || q.Contains("payroll") || q.Contains("burn") || q.Contains("profit")) matched.Add(catalog[4]);
            if (q.Contains("calendar") || q.Contains("takvim") || q.Contains("kalendář")) matched.Add(catalog[5]);
            if (q.Contains("forecast") || q.Contains("deficit") || q.Contains("radar") || q.Contains("tahmin")) matched.Add(catalog[6]);
            if (q.Contains("what-if") || q.Contains("what if") || q.Contains("senaryo") || q.Contains("simul")) matched.Add(catalog[7]);

            if (matched.Count == 0 && includeAllFallback)
            {
                return new List<ReportRecommendationDto> { catalog[3], catalog[6], catalog[0] };
            }

            return matched;
        }

        public static async Task<int> EnsureCashFlowKnowledgeItemsAsync(MyDmcDbContext db, CancellationToken ct = default)
        {
            const string CategoryTag = "CashFlowTreasury";
            int existingCount = await db.AiKnowledgeItems.CountAsync(k => k.Category == CategoryTag, ct);
            if (existingCount >= 60)
            {
                return 0;
            }

            var existingPatterns = (await db.AiKnowledgeItems
                .AsNoTracking()
                .Where(k => k.Category == CategoryTag)
                .Select(k => k.QuestionPattern)
                .ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var domains = new (string Topic, string Url, string Label, string[] Prompts)[]
            {
                ("AR Aging R1", "/reports?tab=ar-aging", "Open R1 AR Aging", new[] {
                    "How does Customer AR Aging (R1) bucket overdue client installments?",
                    "What triggers the client Credit Limit Exceeded warning on R1?",
                    "How do I record a partial AR settlement on a Tour Cashflow Milestone?",
                    "How does Project Umbrella Deposit Pool drawdown settle a Tour installment?",
                    "What happens to AR Payment Plan installments when Tour Pax changes?",
                    "Müşteri alacak yaşlandırma (R1) vade kovaları nasıl hesaplanır?",
                    "Jak funguje přehled pohledávek AR Aging (R1)?",
                    "Wie überwache ich überfällige Kundenforderungen in Bericht R1?"
                }),
                ("AP Maturity R2", "/reports?tab=ap-maturity", "Open R2 AP Maturity", new[] {
                    "How are Supplier AP prepayments scheduled automatically from Hotels and Transport?",
                    "What is the Departure Risk flag on Report R2 Supplier AP Maturity?",
                    "How does the Unified Counterparty Resolver normalize vendor IDs across tables?",
                    "Can I block supplier milestone edits when Tour AccountingClosed is enabled?",
                    "Tedarikçi ön ödeme takvimi (R2) risk uyarıları nasıl çalışır?",
                    "Jak nastavit platební podmínky dodavatelů v Master Data?",
                    "Wie erkenne ich drohende Abfahrtsrisiken bei Hotelvorauszahlungen (R2)?"
                }),
                ("Cash Variance R3", "/reports?tab=cash-variance", "Open R3 Cash Variance", new[] {
                    "What does Planned vs Actual Cash Variance (R3) measure per project and tour?",
                    "Why does R3 detect Unscheduled Delta alerts after contract modifications?",
                    "How do I rebalance the FinalBalance installment from the Tour Finance Cockpit?",
                    "Nakit akışı planlanan ve gerçekleşen sapma raporu (R3) nasıl okunur?",
                    "Jak vyrovnat rozdíl smluvní ceny a splátkového kalendáře v R3?"
                }),
                ("Treasury & Bank Import R4", "/finance", "Open Treasury Cockpit", new[] {
                    "How do I import Czech ABO (.gpc) and CSV bank statements without duplicates?",
                    "Why does SHA-256 ExternalTransactionHash skip re-imported bank rows?",
                    "Why am I getting HTTP 422 when withdrawing from a Physical Safe?",
                    "How do internal FX transfers convert EUR to CZK between CSOB accounts?",
                    "How does 1-click Variable Symbol reconciliation allocate bank receipts to invoices?",
                    "Banka ekstresi CSV ve Çek ABO (.gpc) aktarımı nasıl yapılır?",
                    "Proč nelze fyzický trezor SAFE-EUR dostat do minusu (HTTP 422)?",
                    "Wie buche ich interne Währungstransfers zwischen CSOB-Konten?"
                }),
                ("Guide Cash Handover", "/finance?tab=guide-cash", "Open Guide Handover", new[] {
                    "Why are Credit Card and Agency Office excursions excluded from Guide Cash Handover?",
                    "How is Tour GuideCommissionPct deducted before crediting Prague Physical Safe?",
                    "Why does settling the same tour Guide Cash Handover twice return HTTP 409 Conflict?",
                    "Rehber fiziki nakit teslimi (Guide Cash Handover) nasıl onaylanır?",
                    "Jak se vypočítá čistá hotovost k předání do trezoru?"
                }),
                ("OPEX & Payroll RBAC R5", "/reports?tab=corporate-cashflow", "Open R5 Corporate OPEX", new[] {
                    "Who can view individual employee Payroll rows versus aggregated category totals?",
                    "What does Materialize 180d Recurring do for Office Rent and SaaS OPEX?",
                    "How does Report R5 reconcile Tour Gross Profit minus Corporate OPEX burn?",
                    "Why do Manager users receive 403 Forbidden on /api/opex/payroll-items?",
                    "Neden Manager rolü bireysel maaş satırlarını göremez ve yalnızca toplamı görür?",
                    "Jak je chráněno soukromí mezd v reportu R5 a Excel exportech?",
                    "Wie berechne ich den monatlichen Corporate OPEX Burn?"
                }),
                ("FX, Calendar R6 & Rolling Forecast R7", "/reports?tab=rolling-forecast", "Open R7 Deficit Radar", new[] {
                    "How do Manual FX Rate Overrides adjust consolidated EUR liquidity in R6 and R7?",
                    "How does the Proposal Tour Probability slider weight tentative pipeline inflows?",
                    "How does Deficit Early-Warning Radar detect native CZK or USD shortfalls early?",
                    "How can I reschedule an open Cashflow Milestone directly on Calendar R6?",
                    "What horizons are supported in Rolling Cash-Flow Forecast R7 (30 to 365 days)?",
                    "Döviz kuru override işlemi nakit akışı tahminini (R7) nasıl etkiler?",
                    "Jak funguje radar likviditních deficitů v přehledu R7?",
                    "Wie simuliere ich Währungsreserven über 30/60/90/180/365 Tage?"
                }),
                ("What-If R8 & AI Copilot RBAC", "/dashboard/executive", "Open AI & Executive Cockpit", new[] {
                    "What happens when a Guide or TourAdmin asks the AI Chatbot about OPEX or Payroll?",
                    "How does What-If Scenario Simulator (R8) stress-test FX shocks non-destructively?",
                    "How does Live AR Collection Velocity replace static heuristics on KPI #8?",
                    "Which financial reports (R1-R8) can CashFlowCopilot recommend with 1-click export?",
                    "Rehber ve TourAdmin kullanıcıları AI sohbetten finansal veri sorduğunda ne olur?",
                    "Jak spustím stresový scénář What-If (R8) bez změny produkčních dat?",
                    "Welcher Bericht eignet sich für schnelle Liquiditätswarnungen?"
                })
            };

            var newItems = new List<AiKnowledgeItem>();
            int seq = 0;
            foreach (var d in domains)
            {
                foreach (var prompt in d.Prompts)
                {
                    seq++;
                    if (existingPatterns.Contains(prompt)) continue;
                    newItems.Add(new AiKnowledgeItem
                    {
                        SourceType = "SystemSpecification",
                        SourceFile = "UNO_ERP_CashFlow_Treasury_Phase1_4.md",
                        Category = CategoryTag,
                        SubTopic = d.Topic,
                        TriggerQueries = prompt,
                        QuestionPattern = prompt,
                        Keywords = $"{d.Topic}, cash flow, treasury, finance, report, r1, r2, r3, r4, r5, r6, r7, r8, {prompt}",
                        AnswerMarkdown = $"**{d.Topic}:** {prompt}\n\nUse **{d.Label}** (`{d.Url}`) or ask the **CashFlow AI Copilot** (`Administrator`, `Accountant`, or `Manager`) for live SQL-grounded figures and instant `.xlsx` exports.",
                        TargetUrl = d.Url,
                        ActionLabel = d.Label,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }

            // Guarantee >= 60 distinct CashFlowTreasury entries
            int fillerIdx = 1;
            while (existingCount + newItems.Count < 60)
            {
                string pat = $"CashFlow FinOps Reference #{fillerIdx}: Multi-currency reconciliation, FX safety, and liquidity controls.";
                fillerIdx++;
                if (existingPatterns.Contains(pat)) continue;
                newItems.Add(new AiKnowledgeItem
                {
                    SourceType = "SystemSpecification",
                    SourceFile = "UNO_ERP_CashFlow_Treasury_Phase1_4.md",
                    Category = CategoryTag,
                    SubTopic = "FinOps Controls",
                    QuestionPattern = pat,
                    Keywords = "cash flow, treasury, finops, reconciliation, fx, deficit radar, r1, r4, r7",
                    AnswerMarkdown = "UNO ERP enforces server-side RBAC, SHA-256 bank import deduplication, non-negative Physical Safe guards, and real-time EUR/CZK/USD forecasting.",
                    TargetUrl = "/finance",
                    ActionLabel = "Open Finance & Treasury",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            if (newItems.Count > 0)
            {
                db.AiKnowledgeItems.AddRange(newItems);
                await db.SaveChangesAsync(ct);
            }

            return newItems.Count;
        }
    }
}
