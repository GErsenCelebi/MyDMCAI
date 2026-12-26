"use client";

import React, { useEffect, useState } from "react";
import { Download, RefreshCw, Landmark, Vault } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";

const API = getApiUrl();

export default function TreasuryLedgerReportPanel() {
  const [data, setData] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadReport = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${API}/reports/treasury-position`, { cache: "no-store" });
      if (!res.ok) throw new Error("Failed to load Treasury Position report.");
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
    const res = await fetch(`${API}/reports/treasury-position/export`);
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = "UNO_ERP_R4_Treasury_Position.xlsx";
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div className="space-y-4" data-testid="report-panel-r4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100">
            R4: Treasury Position &amp; Multi-Account Bank/Safe Ledger
          </h2>
          <p className="text-xs text-slate-500">Live balances across bank accounts, physical safes &amp; guide cash custody</p>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            data-testid="btn-export-r4-xlsx"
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
          <div className="grid grid-cols-1 sm:grid-cols-4 gap-3">
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Total Liquidity (EUR)</p>
              <p className="text-xl font-extrabold mt-1">€{data.totalLiquidityEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500 flex items-center gap-1"><Landmark className="w-3.5 h-3.5" /> Bank Accounts (EUR)</p>
              <p className="text-xl font-extrabold text-blue-600 mt-1">€{data.bankLiquidityEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500 flex items-center gap-1"><Vault className="w-3.5 h-3.5" /> Physical Safes (EUR)</p>
              <p className="text-xl font-extrabold text-emerald-600 mt-1">€{data.physicalSafeLiquidityEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Guide Cash Custody</p>
              <p className="text-xl font-extrabold text-amber-600 mt-1">€{data.guideCashInTransitEur.toLocaleString()}</p>
            </div>
          </div>

          <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 uppercase font-bold">
                <tr>
                  <th className="px-4 py-2.5">Date</th>
                  <th className="px-4 py-2.5">Account</th>
                  <th className="px-4 py-2.5">Direction</th>
                  <th className="px-4 py-2.5">Counterparty</th>
                  <th className="px-4 py-2.5 text-right">Amount</th>
                  <th className="px-4 py-2.5 text-right">EUR Eq.</th>
                  <th className="px-4 py-2.5">State</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {data.transactions.map((t: any) => (
                  <tr key={t.transactionId}>
                    <td className="px-4 py-2">{new Date(t.transactionDate).toLocaleDateString("en-GB")}</td>
                    <td className="px-4 py-2 font-bold">{t.accountCode}</td>
                    <td className="px-4 py-2">{t.direction}</td>
                    <td className="px-4 py-2">{t.counterpartyName}</td>
                    <td className="px-4 py-2 text-right font-semibold">{t.amount.toFixed(2)} {t.currency}</td>
                    <td className="px-4 py-2 text-right font-bold">€{t.amountEur.toFixed(2)}</td>
                    <td className="px-4 py-2">{t.reconciliationState}</td>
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
