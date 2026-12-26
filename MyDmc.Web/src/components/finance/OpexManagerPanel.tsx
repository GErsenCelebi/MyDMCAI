"use client";

import React, { useEffect, useState } from "react";
import { Building2, Lock, Plus, CalendarClock, AlertTriangle, CheckCircle2, CreditCard } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";
import { NumericInput } from "@/components/ui/NumericInput";

const API = getApiUrl();

export default function OpexManagerPanel() {
  const { role, isAdmin, isAccountant } = useIdentity();
  const [workspace, setWorkspace] = useState<any>(null);
  const [accounts, setAccounts] = useState<any[]>([]);
  const [selectedAccountId, setSelectedAccountId] = useState<number>(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const [isAddOpen, setIsAddOpen] = useState(false);
  const [catId, setCatId] = useState<number>(0);
  const [title, setTitle] = useState("");
  const [payee, setPayee] = useState("");
  const [amount, setAmount] = useState<number>(0);
  const [dueDate, setDueDate] = useState(new Date().toISOString().slice(0, 10));

  const loadWorkspace = async () => {
    setLoading(true);
    setError(null);
    try {
      const [opexRes, accRes] = await Promise.all([
        fetch(`${API}/opex/summary`, { cache: "no-store" }),
        fetch(`${API}/treasury/accounts`, { cache: "no-store" })
      ]);
      if (!opexRes.ok) {
        const d = await opexRes.json().catch(() => ({}));
        throw new Error(d.error || "Failed to load OPEX workspace.");
      }
      const ws = await opexRes.json();
      setWorkspace(ws);
      const nonPayroll = ws.categories?.find((c: any) => !c.isPayrollConfidential);
      if (nonPayroll && catId === 0) setCatId(nonPayroll.categoryId);

      if (accRes.ok) {
        const accts = await accRes.json();
        setAccounts(accts);
        if (accts.length > 0 && selectedAccountId === 0) setSelectedAccountId(accts[0].id);
      }
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadWorkspace();
  }, []);

  const handleMaterialize = async () => {
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/opex/materialize`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ horizonDays: 180 })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "Materialization failed.");
      setSuccessMsg(`Materialized 180-day OPEX schedule (${d.createdCount} new items created, ${d.existingCount} already scheduled).`);
      await loadWorkspace();
    } catch (e: any) {
      setError(e.message);
    }
  };

  const handleCreateItem = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/opex/items`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          categoryId: catId,
          title,
          payeeName: payee,
          amount,
          currency: "EUR",
          dueDate
        })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "Failed to create OPEX item.");
      setIsAddOpen(false);
      setTitle("");
      setPayee("");
      setAmount(0);
      setSuccessMsg(`Added OPEX obligation '${d.title}'.`);
      await loadWorkspace();
    } catch (e: any) {
      setError(e.message);
    }
  };

  const handlePayItem = async (itemId: number) => {
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/opex/items/${itemId}/pay`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ treasuryAccountId: selectedAccountId })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "OPEX payment failed.");
      setSuccessMsg(`Disbursed OPEX item #${itemId} from selected treasury account.`);
      await loadWorkspace();
    } catch (e: any) {
      setError(e.message);
    }
  };

  const canPay = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  if (loading && !workspace) {
    return <div className="py-12 text-center text-sm text-slate-400">Loading OPEX workspace...</div>;
  }

  return (
    <div className="space-y-5" data-testid="opex-manager-panel">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <Building2 className="w-4 h-4 text-indigo-500" />
            Corporate Overhead (OPEX) &amp; Payroll Privacy Fence
          </h2>
          <p className="text-xs text-slate-500 dark:text-slate-400">
            Track rent, SaaS, marketing &amp; recurring overhead independently of Tour P&amp;L.
          </p>
        </div>
        <div className="flex items-center gap-2 flex-wrap">
          <button
            type="button"
            data-testid="btn-materialize-opex"
            onClick={handleMaterialize}
            className="px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <CalendarClock className="w-3.5 h-3.5" /> Materialize 180d Recurring
          </button>
          <button
            type="button"
            data-testid="btn-add-opex-item"
            onClick={() => setIsAddOpen(true)}
            className="px-3.5 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <Plus className="w-3.5 h-3.5" /> Add OPEX Item
          </button>
        </div>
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

      {workspace && (
        <>
          {!workspace.canViewPayrollDetail && (
            <div
              data-testid="payroll-masked-banner"
              className="p-3.5 rounded-xl bg-amber-50 dark:bg-amber-950/40 border border-amber-200 dark:border-amber-800 text-amber-800 dark:text-amber-200 text-xs font-semibold flex items-center gap-2"
            >
              <Lock className="w-4 h-4 shrink-0" />
              <span>
                Confidentiality Policy Active: Individual employee salaries and payroll notes are masked for your role ({role}). Only the aggregated Payroll category total (€{workspace.payrollAggregatedTotalEur.toLocaleString()}) is displayed.
              </span>
            </div>
          )}

          {/* KPI Cards */}
          <div className="grid grid-cols-1 sm:grid-cols-4 gap-4">
            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800">
              <p className="text-xs font-semibold text-slate-500">Monthly Burn Rate</p>
              <p className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">
                €{workspace.monthlyBurnRateEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
            </div>
            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800">
              <p className="text-xs font-semibold text-slate-500">Scheduled OPEX Total</p>
              <p className="text-2xl font-extrabold text-indigo-600 dark:text-indigo-400 mt-1">
                €{workspace.totalOpexYearToDateEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
            </div>
            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800">
              <p className="text-xs font-semibold text-slate-500">Unpaid Upcoming OPEX</p>
              <p className="text-2xl font-extrabold text-amber-600 mt-1">
                €{workspace.totalUnpaidUpcomingEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
            </div>
            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800">
              <p className="text-xs font-semibold text-slate-500 flex items-center gap-1">
                <Lock className="w-3 h-3" /> Payroll Aggregate
              </p>
              <p className="text-2xl font-extrabold text-slate-800 dark:text-white mt-1" data-testid="opex-payroll-aggregate">
                €{workspace.payrollAggregatedTotalEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
            </div>
          </div>

          {/* Category Breakdown */}
          <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-7 gap-2.5">
            {workspace.categories.map((cat: any) => (
              <div
                key={cat.categoryId}
                data-testid={`opex-category-${cat.code}`}
                className="p-3 rounded-xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800"
              >
                <div className="flex items-center justify-between gap-1">
                  <span className="text-[10px] font-extrabold text-slate-500 uppercase">{cat.code}</span>
                  {cat.isMaskedForRole && <Lock className="w-3 h-3 text-amber-500" />}
                </div>
                <p className="text-xs font-bold text-slate-800 dark:text-slate-100 mt-0.5 truncate">{cat.name}</p>
                <p className="text-sm font-extrabold text-indigo-600 dark:text-cyan-400 mt-1">
                  €{cat.totalPlannedEur.toLocaleString()}
                </p>
                <p className="text-[10px] text-slate-400">
                  {cat.isMaskedForRole ? "Confidential Aggregate Only" : `${cat.itemCount} items`}
                </p>
              </div>
            ))}
          </div>

          {/* Disbursement Account Selector + Items Table */}
          <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-hidden">
            <div className="px-5 py-3 border-b border-slate-100 dark:border-slate-800 flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-bold text-slate-800 dark:text-slate-100">Scheduled OPEX Items</h3>
              {canPay && accounts.length > 0 && (
                <div className="flex items-center gap-2">
                  <span className="text-xs text-slate-500">Pay from Account:</span>
                  <select
                    value={selectedAccountId}
                    onChange={e => setSelectedAccountId(Number(e.target.value))}
                    className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs font-semibold"
                  >
                    {accounts.map(a => (
                      <option key={a.id} value={a.id}>{a.code} ({a.currentBalance.toLocaleString()} {a.currency})</option>
                    ))}
                  </select>
                </div>
              )}
            </div>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 dark:text-slate-400 uppercase font-bold">
                  <tr>
                    <th className="px-4 py-2.5">Month</th>
                    <th className="px-4 py-2.5">Category</th>
                    <th className="px-4 py-2.5">Title</th>
                    <th className="px-4 py-2.5">Payee</th>
                    <th className="px-4 py-2.5 text-right">Amount EUR</th>
                    <th className="px-4 py-2.5">Status</th>
                    <th className="px-4 py-2.5 text-right">Action</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                  {workspace.items.map((item: any) => (
                    <tr key={item.id} data-testid={`opex-item-row-${item.id}`}>
                      <td className="px-4 py-2.5 font-mono text-slate-500">{item.periodMonth}</td>
                      <td className="px-4 py-2.5">
                        <span className="px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800 font-bold text-[10px]">
                          {item.categoryCode}
                        </span>
                      </td>
                      <td className="px-4 py-2.5 font-semibold text-slate-800 dark:text-slate-100">{item.title}</td>
                      <td className="px-4 py-2.5 text-slate-600 dark:text-slate-300">{item.payeeName || "-"}</td>
                      <td className="px-4 py-2.5 text-right font-bold">€{item.amountEur.toFixed(2)}</td>
                      <td className="px-4 py-2.5">
                        <span className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${item.isPaid ? "bg-emerald-100 text-emerald-700" : "bg-amber-100 text-amber-700"}`}>
                          {item.isPaid ? "Paid" : "Scheduled"}
                        </span>
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        {!item.isPaid && canPay && (
                          <button
                            type="button"
                            onClick={() => handlePayItem(item.id)}
                            className="px-2.5 py-1 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-[11px] font-bold inline-flex items-center gap-1 cursor-pointer"
                          >
                            <CreditCard className="w-3 h-3" /> Pay
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {/* Add OPEX Modal */}
      {isAddOpen && workspace && (
        <div className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-700 max-w-md w-full p-5 space-y-4 shadow-xl">
            <h3 className="font-bold text-slate-800 dark:text-white">Add Corporate OPEX Item</h3>
            <form onSubmit={handleCreateItem} className="space-y-3">
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Category</label>
                <select
                  value={catId}
                  onChange={e => setCatId(Number(e.target.value))}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                >
                  {workspace.categories
                    .filter((c: any) => workspace.canViewPayrollDetail || !c.isPayrollConfidential)
                    .map((c: any) => (
                      <option key={c.categoryId} value={c.categoryId}>
                        {c.code} — {c.name}
                      </option>
                    ))}
                </select>
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Title</label>
                <input
                  required
                  value={title}
                  onChange={e => setTitle(e.target.value)}
                  placeholder="e.g. ITB Berlin Booth Fee"
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                />
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Payee</label>
                <input
                  value={payee}
                  onChange={e => setPayee(e.target.value)}
                  placeholder="Vendor / Landlord"
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Amount (EUR)</label>
                  <NumericInput
                    allowDecimal
                    min={0.01}
                    value={amount}
                    onValueChange={(v: number) => setAmount(v)}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Due Date</label>
                  <input
                    type="date"
                    value={dueDate}
                    onChange={e => setDueDate(e.target.value)}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  />
                </div>
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <button type="button" onClick={() => setIsAddOpen(false)} className="px-3.5 py-2 rounded-xl border text-xs font-semibold">
                  Cancel
                </button>
                <button type="submit" className="px-4 py-2 rounded-xl bg-blue-600 text-white text-xs font-bold cursor-pointer">
                  Save OPEX Item
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
