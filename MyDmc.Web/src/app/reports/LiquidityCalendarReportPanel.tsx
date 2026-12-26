"use client";

import React, { useEffect, useState } from "react";
import { CalendarDays, Download, RefreshCw, AlertTriangle, CheckCircle2, ArrowRight } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";

const API = getApiUrl();

export default function LiquidityCalendarReportPanel() {
  const { isAdmin, isAccountant, role } = useIdentity();
  const [granularity, setGranularity] = useState<"daily" | "weekly" | "monthly">("weekly");
  const [includeProposals, setIncludeProposals] = useState(true);
  const [proposalPct, setProposalPct] = useState(50);
  const [data, setData] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);

  const loadCalendar = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(
        `${API}/reports/liquidity-calendar?granularity=${granularity}&includeProposals=${includeProposals}&proposalProbabilityPct=${proposalPct}`,
        { cache: "no-store" }
      );
      if (!res.ok) throw new Error("Failed to load R6 Liquidity Calendar.");
      setData(await res.json());
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadCalendar();
  }, [granularity, includeProposals, proposalPct]);

  const handleReschedule = async (milestoneId: number, currentDateIso: string, deltaDays: number) => {
    setError(null);
    setStatusMsg(null);
    try {
      const dt = new Date(currentDateIso);
      dt.setDate(dt.getDate() + deltaDays);
      const res = await fetch(`${API}/cashflow/calendar/reschedule-milestone`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ milestoneId, newDueDate: dt.toISOString().slice(0, 10) })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "Reschedule failed.");
      setStatusMsg(`Rescheduled Milestone #${milestoneId} to ${dt.toISOString().slice(0, 10)}.`);
      await loadCalendar();
    } catch (e: any) {
      setError(e.message);
    }
  };

  const handleExport = async () => {
    const res = await fetch(
      `${API}/reports/liquidity-calendar/export?granularity=${granularity}&includeProposals=${includeProposals}&proposalProbabilityPct=${proposalPct}`
    );
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = "UNO_ERP_R6_Liquidity_Calendar.xlsx";
    a.click();
    URL.revokeObjectURL(url);
  };

  const canWrite = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  return (
    <div className="space-y-4" data-testid="report-panel-r6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <CalendarDays className="w-4 h-4 text-cyan-500" />
            R6: Daily / Weekly / Monthly Liquidity Calendar
          </h2>
          <p className="text-xs text-slate-500">
            Live Treasury opening balance + scheduled AR/AP, OPEX, Guide Custody &amp; weighted Proposal pipeline
          </p>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <div className="inline-flex rounded-xl border border-slate-200 dark:border-slate-700 overflow-hidden bg-white dark:bg-slate-900">
            {(["daily", "weekly", "monthly"] as const).map(g => (
              <button
                key={g}
                type="button"
                data-testid={`calendar-granularity-${g}`}
                onClick={() => setGranularity(g)}
                className={`px-3 py-1.5 text-xs font-bold capitalize cursor-pointer ${
                  granularity === g ? "bg-cyan-500 text-slate-950" : "text-slate-500 hover:bg-slate-50"
                }`}
              >
                {g}
              </button>
            ))}
          </div>

          <label className="inline-flex items-center gap-1.5 text-xs font-semibold px-2.5 py-1.5 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700">
            <input
              type="checkbox"
              checked={includeProposals}
              onChange={e => setIncludeProposals(e.target.checked)}
            />
            <span>Proposals ({proposalPct}%)</span>
          </label>

          <button
            type="button"
            data-testid="btn-export-r6-xlsx"
            onClick={handleExport}
            className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>

          <button
            type="button"
            onClick={loadCalendar}
            className="px-3 py-2 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-xs font-semibold flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Refresh
          </button>
        </div>
      </div>

      {error && (
        <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {statusMsg && (
        <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs font-semibold flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{statusMsg}</span>
        </div>
      )}

      {data && (
        <>
          <div className="grid grid-cols-1 sm:grid-cols-4 gap-3">
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Starting Treasury Liquidity</p>
              <p className="text-xl font-extrabold mt-1">€{data.startingTreasuryLiquidityEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Projected Ending Balance</p>
              <p className="text-xl font-extrabold text-blue-600 mt-1">€{data.projectedEndingLiquidityEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Lowest Cash Trough</p>
              <p className={`text-xl font-extrabold mt-1 ${data.minimumProjectedBalanceEur < 0 ? "text-rose-600" : "text-emerald-600"}`}>
                €{data.minimumProjectedBalanceEur.toLocaleString()}
              </p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Deficit Periods</p>
              <p className={`text-xl font-extrabold mt-1 ${data.deficitBucketsCount > 0 ? "text-rose-600" : "text-emerald-600"}`}>
                {data.deficitBucketsCount}
              </p>
            </div>
          </div>

          <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 uppercase font-bold">
                <tr>
                  <th className="px-4 py-2.5">Period</th>
                  <th className="px-4 py-2.5 text-right">Opening EUR</th>
                  <th className="px-4 py-2.5 text-right">Confirmed In</th>
                  <th className="px-4 py-2.5 text-right">Proposal In</th>
                  <th className="px-4 py-2.5 text-right">Outflows</th>
                  <th className="px-4 py-2.5 text-right">Closing EUR</th>
                  <th className="px-4 py-2.5">Items &amp; Quick Reschedule (+7d)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {data.buckets.map((b: any) => (
                  <tr key={b.bucketKey} className={b.isDeficit ? "bg-rose-50/40 dark:bg-rose-950/20" : ""}>
                    <td className="px-4 py-2 font-bold whitespace-nowrap">{b.label}</td>
                    <td className="px-4 py-2 text-right">€{b.openingBalanceEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-emerald-600">+€{b.scheduledInflowsEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-indigo-500">+€{b.proposalWeightedInflowsEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-rose-600">-€{b.scheduledOutflowsEur.toLocaleString()}</td>
                    <td className={`px-4 py-2 text-right font-extrabold ${b.isDeficit ? "text-rose-600" : "text-slate-900 dark:text-white"}`}>
                      €{b.closingBalanceEur.toLocaleString()}
                    </td>
                    <td className="px-4 py-2">
                      {b.events.length === 0 ? (
                        <span className="text-slate-400">—</span>
                      ) : (
                        <div className="flex flex-wrap gap-1.5">
                          {b.events.slice(0, 4).map((ev: any) => (
                            <span
                              key={ev.eventKey}
                              className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-slate-100 dark:bg-slate-800 text-[10px] font-semibold"
                            >
                              {ev.title} (€{ev.amountEur.toLocaleString()})
                              {canWrite && ev.canReschedule && ev.milestoneId && (
                                <button
                                  type="button"
                                  title="Shift due date +7 days"
                                  onClick={() => handleReschedule(ev.milestoneId, ev.dueDate, 7)}
                                  className="text-blue-600 hover:text-blue-800 ml-0.5 inline-flex items-center cursor-pointer"
                                >
                                  <ArrowRight className="w-2.5 h-2.5" />+7d
                                </button>
                              )}
                            </span>
                          ))}
                        </div>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </div>
  );
}
