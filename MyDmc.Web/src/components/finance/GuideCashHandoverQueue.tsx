"use client";

import React, { useEffect, useState } from "react";
import { HandCoins, CheckCircle2, AlertTriangle, RefreshCw, ShieldCheck } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";

const API = getApiUrl();

interface GuideQueueItem {
  tourId: number;
  tourCode: string;
  tourName: string;
  guideName: string;
  grossCashEur: number;
  excludedCreditCardEur: number;
  excludedAgencyOfficeEur: number;
  guideCommissionRatePct: number;
  guideCommissionEur: number;
  expectedNetHandoverEur: number;
  actualReceivedEur?: number;
  varianceEur?: number;
  status: string;
  voucherNo?: string;
  cashTicketCount: number;
  excludedNonCashCount: number;
}

export default function GuideCashHandoverQueue() {
  const { role, isAdmin, isAccountant } = useIdentity();
  const [items, setItems] = useState<GuideQueueItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [settlingTourId, setSettlingTourId] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const loadQueue = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${API}/treasury/guide-cash-queue`, { cache: "no-store" });
      if (!res.ok) {
        const d = await res.json().catch(() => ({}));
        throw new Error(d.error || "Failed to load guide cash custody queue.");
      }
      setItems(await res.json());
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadQueue();
  }, []);

  const handleSettle = async (item: GuideQueueItem) => {
    setSettlingTourId(item.tourId);
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/treasury/guide-cash-handover/${item.tourId}`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          actualReceivedEur: item.expectedNetHandoverEur
        })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || `Handover failed (${res.status})`);
      setSuccessMsg(`Settled Guide Cash Handover for ${item.tourCode}: €${item.expectedNetHandoverEur.toFixed(2)} credited into Physical Safe.`);
      await loadQueue();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setSettlingTourId(null);
    }
  };

  const canWrite = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  return (
    <div className="space-y-4" data-testid="guide-cash-handover-queue">
      <div className="flex items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <HandCoins className="w-4 h-4 text-amber-500" />
            Guide Physical Cash Handover Queue (Cash EUR Only)
          </h2>
          <p className="text-xs text-slate-500 dark:text-slate-400">
            Excludes Credit Card &amp; Agency Office tickets; automatically deducts Tour Guide Commission before Safe deposit.
          </p>
        </div>
        <button
          type="button"
          onClick={loadQueue}
          className="px-3 py-2 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-xs font-semibold flex items-center gap-1.5 cursor-pointer"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Refresh
        </button>
      </div>

      {error && (
        <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {successMsg && (
        <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs font-semibold flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{successMsg}</span>
        </div>
      )}

      <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 dark:text-slate-400 uppercase font-bold">
              <tr>
                <th className="px-4 py-2.5">Tour</th>
                <th className="px-4 py-2.5">Guide</th>
                <th className="px-4 py-2.5 text-right">Gross Cash EUR</th>
                <th className="px-4 py-2.5 text-right">Excluded Card/Office</th>
                <th className="px-4 py-2.5 text-right">Commission</th>
                <th className="px-4 py-2.5 text-right">Expected Net Safe</th>
                <th className="px-4 py-2.5">Status</th>
                <th className="px-4 py-2.5 text-right">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {items.length === 0 ? (
                <tr>
                  <td colSpan={8} className="px-4 py-8 text-center text-slate-400">
                    No tours with Cash EUR excursion sales in custody queue.
                  </td>
                </tr>
              ) : (
                items.map(item => (
                  <tr key={item.tourId} data-testid={`guide-handover-row-${item.tourCode}`}>
                    <td className="px-4 py-2.5">
                      <span className="font-bold text-slate-800 dark:text-slate-100">{item.tourCode}</span>
                      <p className="text-[11px] text-slate-400">{item.tourName}</p>
                    </td>
                    <td className="px-4 py-2.5 text-slate-700 dark:text-slate-300">{item.guideName}</td>
                    <td className="px-4 py-2.5 text-right font-bold text-slate-800 dark:text-slate-100">
                      €{item.grossCashEur.toFixed(2)}
                    </td>
                    <td className="px-4 py-2.5 text-right text-slate-500">
                      €{(item.excludedCreditCardEur + item.excludedAgencyOfficeEur).toFixed(2)}
                    </td>
                    <td className="px-4 py-2.5 text-right text-amber-600 font-semibold">
                      -€{item.guideCommissionEur.toFixed(2)} ({item.guideCommissionRatePct}%)
                    </td>
                    <td className="px-4 py-2.5 text-right font-extrabold text-emerald-600">
                      €{item.expectedNetHandoverEur.toFixed(2)}
                    </td>
                    <td className="px-4 py-2.5">
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                          item.status === "Settled"
                            ? "bg-emerald-100 text-emerald-700"
                            : "bg-amber-100 text-amber-700"
                        }`}
                      >
                        {item.status === "Settled" ? "Settled to Safe" : "In Guide Custody"}
                      </span>
                    </td>
                    <td className="px-4 py-2.5 text-right">
                      {item.status !== "Settled" && canWrite ? (
                        <button
                          type="button"
                          disabled={settlingTourId === item.tourId}
                          data-testid={`btn-settle-handover-${item.tourCode}`}
                          onClick={() => handleSettle(item)}
                          className="px-3 py-1.5 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-[11px] font-bold inline-flex items-center gap-1 cursor-pointer"
                        >
                          <ShieldCheck className="w-3.5 h-3.5" />
                          {settlingTourId === item.tourId ? "Settling..." : "Confirm Safe Handover"}
                        </button>
                      ) : (
                        <span className="text-[11px] text-slate-400 font-mono">{item.voucherNo || "Verified"}</span>
                      )}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
