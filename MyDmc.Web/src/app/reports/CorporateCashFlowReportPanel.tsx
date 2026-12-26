"use client";

import React, { useEffect, useState } from "react";
import { Download, RefreshCw, Lock, Building2 } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";

const API = getApiUrl();

export default function CorporateCashFlowReportPanel() {
  const [data, setData] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadReport = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${API}/reports/corporate-cashflow`, { cache: "no-store" });
      if (!res.ok) throw new Error("Failed to load Corporate OPEX & CashFlow report.");
      setData(await res.json());
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadReport();
  }, []);

  const handleExport = async () => {
    const res = await fetch(`${API}/reports/corporate-cashflow/export`);
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = "UNO_ERP_R5_Corporate_CashFlow_OPEX.xlsx";
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div className="space-y-4" data-testid="report-panel-r5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <Building2 className="w-4 h-4 text-indigo-500" />
            R5: Corporate Operating Cash Flow &amp; OPEX Burn
          </h2>
          <p className="text-xs text-slate-500">
            Reconciles Tour Gross Profit against Corporate Overhead (Payroll masked for non-Admin/Accountant roles)
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            data-testid="btn-export-r5-xlsx"
            onClick={handleExport}
            className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>
          <button
            type="button"
            onClick={loadReport}
            className="px-3 py-2 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-xs font-semibold flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Refresh
          </button>
        </div>
      </div>

      {error && <div className="p-3 rounded-xl bg-rose-50 text-rose-700 text-xs">{error}</div>}

      {data && (
        <>
          {!data.canViewPayrollDetail && (
            <div className="p-3 rounded-xl bg-amber-50 border border-amber-200 text-amber-800 text-xs font-semibold flex items-center gap-2">
              <Lock className="w-4 h-4 shrink-0" />
              <span>Payroll Privacy Protection: Only aggregated category totals appear below and in the .xlsx export.</span>
            </div>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-4 gap-3">
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Tour Gross Profit</p>
              <p className="text-xl font-extrabold text-emerald-600 mt-1">€{data.tourGrossProfitEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Total Corporate OPEX</p>
              <p className="text-xl font-extrabold text-rose-600 mt-1">€{data.totalOpexEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Net Operating Profit</p>
              <p className={`text-xl font-extrabold mt-1 ${data.companyNetOperatingProfitEur >= 0 ? "text-blue-600" : "text-rose-600"}`}>
                €{data.companyNetOperatingProfitEur.toLocaleString()}
              </p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Avg. Monthly Burn Rate</p>
              <p className="text-xl font-extrabold mt-1">€{data.monthlyBurnRateEur.toLocaleString()}</p>
            </div>
          </div>

          <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 uppercase font-bold">
                <tr>
                  <th className="px-4 py-2.5">Code</th>
                  <th className="px-4 py-2.5">Category</th>
                  <th className="px-4 py-2.5 text-right">Planned (EUR)</th>
                  <th className="px-4 py-2.5 text-right">Paid (EUR)</th>
                  <th className="px-4 py-2.5 text-right">Unpaid (EUR)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {data.categories.map((c: any) => (
                  <tr key={c.categoryCode}>
                    <td className="px-4 py-2 font-mono font-bold">{c.categoryCode}</td>
                    <td className="px-4 py-2 flex items-center gap-1.5">
                      {c.categoryName}
                      {c.isMasked && <Lock className="w-3 h-3 text-amber-500" />}
                    </td>
                    <td className="px-4 py-2 text-right font-bold">€{c.plannedEur.toFixed(2)}</td>
                    <td className="px-4 py-2 text-right text-emerald-600">€{c.paidEur.toFixed(2)}</td>
                    <td className="px-4 py-2 text-right text-amber-600">€{c.unpaidEur.toFixed(2)}</td>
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
