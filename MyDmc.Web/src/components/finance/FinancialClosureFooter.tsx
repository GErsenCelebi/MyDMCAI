"use client";

import React, { useEffect, useState, useCallback } from 'react';
import {
  ChevronUp, ChevronDown, CheckCircle2, AlertTriangle, RotateCcw,
  FileText, ShieldCheck, ShieldAlert, Receipt, DollarSign, Loader2
} from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';

const API = getApiUrl();

interface FinancialClosureFooterProps {
  tourId: string | number;
  refreshKey?: number;
  forceExpanded?: boolean;
  onForceExpandedHandled?: () => void;
  onChanged?: () => void;
}

export default function FinancialClosureFooter({
  tourId,
  refreshKey = 0,
  forceExpanded = false,
  onForceExpandedHandled,
  onChanged,
}: FinancialClosureFooterProps) {
  const [expanded, setExpanded] = useState(false);
  const [tab, setTab] = useState<'expenses' | 'revenues' | 'invoices'>('expenses');
  const [summary, setSummary] = useState<any | null>(null);
  const [busyId, setBusyId] = useState<number | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const loadSummary = useCallback(async () => {
    if (!tourId) return;
    try {
      const res = await fetch(`${API}/tours/${tourId}/financial-closure-summary`, {
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) {
        setSummary(await res.json());
      }
    } catch {}
  }, [tourId]);

  useEffect(() => {
    void loadSummary();
  }, [loadSummary, refreshKey]);

  useEffect(() => {
    if (forceExpanded) {
      setExpanded(true);
      setTab('expenses');
      onForceExpandedHandled?.();
    }
  }, [forceExpanded, onForceExpandedHandled]);

  const handleSetStatus = async (serviceId: number, status: 'Done' | 'Open' | 'Waived') => {
    setBusyId(serviceId);
    setErrorMsg(null);
    try {
      let notes: string | undefined;
      if (status === 'Waived') {
        const entered = window.prompt('Enter mandatory reason for waiving this financial item:');
        if (!entered || !entered.trim()) {
          setBusyId(null);
          return;
        }
        notes = entered.trim();
      }
      const res = await fetch(`${API}/tour-services/${serviceId}/financial-done`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({ status, notes }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        setErrorMsg(body.error || `HTTP ${res.status}`);
      } else {
        await loadSummary();
        onChanged?.();
      }
    } finally {
      setBusyId(null);
    }
  };

  if (!summary) return null;

  const gateBlocked = summary.strictGateEnabled && summary.openCount > 0;
  const activeLines = tab === 'expenses' ? (summary.expenses || []) : (summary.revenues || []);

  return (
    <div
      data-testid="financial-closure-footer"
      className={`sticky bottom-0 left-0 right-0 z-40 border-t shadow-2xl transition-all ${
        gateBlocked
          ? 'bg-rose-950/95 border-rose-500/60 text-white'
          : 'bg-slate-900/95 border-slate-700 text-slate-100'
      } backdrop-blur-md`}
    >
      {/* Collapsed Summary Bar */}
      <div className="px-4 sm:px-6 py-2.5 flex flex-wrap items-center justify-between gap-2 text-xs">
        <div className="flex flex-wrap items-center gap-3">
          <span className="font-extrabold inline-flex items-center gap-1.5">
            {gateBlocked ? (
              <ShieldAlert className="w-4 h-4 text-rose-400" />
            ) : (
              <ShieldCheck className="w-4 h-4 text-emerald-400" />
            )}
            Finances: {summary.doneCount}/{summary.totalLines} Done
          </span>
          <span className="px-2 py-0.5 rounded-full bg-white/10 font-mono">
            €{Number(summary.openAmountEur || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} Open
          </span>
          <span className="px-2 py-0.5 rounded-full bg-white/10 inline-flex items-center gap-1">
            <Receipt className="w-3 h-3 text-cyan-300" />
            {summary.totalInvoicesCount} Invoices ({summary.doneInvoicesCount} Done)
          </span>
          <span
            data-testid="financial-closure-gate-badge"
            className={`px-2 py-0.5 rounded-full font-bold ${
              !summary.strictGateEnabled
                ? 'bg-slate-700 text-slate-300'
                : gateBlocked
                ? 'bg-rose-500 text-white'
                : 'bg-emerald-600 text-white'
            }`}
          >
            {!summary.strictGateEnabled
              ? 'Informational (Gate OFF)'
              : gateBlocked
              ? `Gate: Blocked (${summary.openCount} Open)`
              : 'Gate: Ready ✓'}
          </span>
        </div>

        <button
          type="button"
          data-testid="financial-closure-expand-btn"
          onClick={() => setExpanded(prev => !prev)}
          className="inline-flex items-center gap-1.5 px-3 py-1 rounded-lg bg-white/10 hover:bg-white/20 font-bold cursor-pointer"
        >
          {expanded ? 'Hide Audit Trail' : 'Expand Audit Trail'}
          {expanded ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronUp className="w-3.5 h-3.5" />}
        </button>
      </div>

      {/* Expanded Attribution Drawer */}
      {expanded && (
        <div
          data-testid="financial-closure-drawer"
          className="border-t border-white/15 bg-slate-950/95 px-4 sm:px-6 py-3 max-h-72 overflow-y-auto space-y-2.5 text-xs"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex gap-1.5">
              {([
                ['expenses', `Expenses (${(summary.expenses || []).length})`, DollarSign],
                ['revenues', `Revenues (${(summary.revenues || []).length})`, CheckCircle2],
                ['invoices', `Invoices (${(summary.invoices || []).length})`, FileText],
              ] as const).map(([key, label, Icon]) => (
                <button
                  key={key}
                  type="button"
                  data-testid={`footer-tab-${key}`}
                  onClick={() => setTab(key)}
                  className={`inline-flex items-center gap-1 px-2.5 py-1 rounded-lg font-semibold cursor-pointer ${
                    tab === key ? 'bg-indigo-600 text-white' : 'bg-white/10 text-slate-300 hover:bg-white/20'
                  }`}
                >
                  <Icon className="w-3.5 h-3.5" /> {label}
                </button>
              ))}
            </div>
            {errorMsg && <span className="text-rose-400 font-semibold">{errorMsg}</span>}
          </div>

          {tab !== 'invoices' ? (
            <div className="overflow-x-auto">
              <table className="w-full text-left border-collapse">
                <thead>
                  <tr className="border-b border-slate-800 text-[10px] uppercase text-slate-400">
                    <th className="py-1.5 pr-3">Line Item</th>
                    <th className="py-1.5 pr-3">Category</th>
                    <th className="py-1.5 pr-3">Amount</th>
                    <th className="py-1.5 pr-3">Status</th>
                    <th className="py-1.5 pr-3">Method</th>
                    <th className="py-1.5 pr-3">By Whom (Role)</th>
                    <th className="py-1.5 pr-3">When</th>
                    <th className="py-1.5 text-right">Action</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/70">
                  {activeLines.length === 0 ? (
                    <tr><td colSpan={8} className="py-4 text-center text-slate-500">No items in this section.</td></tr>
                  ) : activeLines.map((line: any) => {
                    const isDone = line.financialCloseStatus === 'Done';
                    const isWaived = line.financialCloseStatus === 'Waived';
                    return (
                      <tr key={line.id} className={!isDone && !isWaived && summary.strictGateEnabled ? 'bg-rose-950/30' : ''}>
                        <td className="py-1.5 pr-3 font-semibold max-w-[220px] truncate">{line.description}</td>
                        <td className="py-1.5 pr-3 text-slate-400">{line.categoryName}</td>
                        <td className="py-1.5 pr-3 font-mono">€{Number(line.plannedAmount || 0).toFixed(2)}</td>
                        <td className="py-1.5 pr-3">
                          <span className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                            isDone ? 'bg-emerald-500/20 text-emerald-300' :
                            isWaived ? 'bg-amber-500/20 text-amber-300' :
                            'bg-rose-500/20 text-rose-300'
                          }`}>
                            {isDone ? 'Done ✓' : isWaived ? 'Waived' : 'Open'}
                          </span>
                          {line.isPaid && (
                            <span className="ml-1 px-1.5 py-0.5 rounded bg-emerald-600 text-white text-[9px] font-black">PAID</span>
                          )}
                        </td>
                        <td className="py-1.5 pr-3 text-slate-300">{line.doneMethod || '—'}</td>
                        <td className="py-1.5 pr-3 text-slate-300">
                          {line.markedDoneByName ? `${line.markedDoneByName} (${line.markedDoneByRole || 'User'})` : '—'}
                        </td>
                        <td className="py-1.5 pr-3 font-mono text-[10px] text-slate-400">
                          {line.markedDoneAtUtc ? String(line.markedDoneAtUtc).replace('T', ' ').slice(0, 16) : '—'}
                        </td>
                        <td className="py-1.5 text-right whitespace-nowrap space-x-1">
                          {busyId === line.id ? (
                            <Loader2 className="w-3.5 h-3.5 animate-spin inline" />
                          ) : isDone || isWaived ? (
                            <button
                              type="button"
                              data-testid={`footer-undo-${line.id}`}
                              onClick={() => handleSetStatus(line.id, 'Open')}
                              className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-slate-700 hover:bg-slate-600 text-[10px] font-bold cursor-pointer"
                            >
                              <RotateCcw className="w-3 h-3" /> Undo
                            </button>
                          ) : (
                            <>
                              <button
                                type="button"
                                data-testid={`footer-mark-done-${line.id}`}
                                onClick={() => handleSetStatus(line.id, 'Done')}
                                className="px-2 py-0.5 rounded bg-emerald-600 hover:bg-emerald-500 text-white text-[10px] font-bold cursor-pointer"
                              >
                                Mark Done
                              </button>
                              <button
                                type="button"
                                onClick={() => handleSetStatus(line.id, 'Waived')}
                                className="px-2 py-0.5 rounded bg-amber-600/80 hover:bg-amber-600 text-white text-[10px] font-bold cursor-pointer"
                              >
                                Waive
                              </button>
                            </>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left border-collapse">
                <thead>
                  <tr className="border-b border-slate-800 text-[10px] uppercase text-slate-400">
                    <th className="py-1.5 pr-3">Invoice</th>
                    <th className="py-1.5 pr-3">Supplier</th>
                    <th className="py-1.5 pr-3">Amount</th>
                    <th className="py-1.5 pr-3">Status</th>
                    <th className="py-1.5 pr-3">Uploaded By (Role)</th>
                    <th className="py-1.5 pr-3">When</th>
                    <th className="py-1.5">Linked Service(s)</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/70">
                  {(summary.invoices || []).length === 0 ? (
                    <tr><td colSpan={7} className="py-4 text-center text-slate-500">No invoices uploaded yet.</td></tr>
                  ) : (summary.invoices || []).map((inv: any) => (
                    <tr key={inv.id}>
                      <td className="py-1.5 pr-3 font-mono font-bold text-cyan-300">{inv.invoiceNo || inv.name}</td>
                      <td className="py-1.5 pr-3">{inv.fromCompany || '—'}</td>
                      <td className="py-1.5 pr-3 font-mono">{inv.currency} {Number(inv.totalAmount || 0).toFixed(2)}</td>
                      <td className="py-1.5 pr-3">
                        <span className="px-2 py-0.5 rounded-full bg-emerald-500/20 text-emerald-300 text-[10px] font-bold">
                          {inv.isFinanciallyDone ? 'Done ✓' : 'Open'}
                        </span>
                        {inv.paymentStatus === 'Paid' && (
                          <span className="ml-1 px-1.5 py-0.5 rounded bg-emerald-600 text-white text-[9px] font-black">PAID</span>
                        )}
                      </td>
                      <td className="py-1.5 pr-3">{inv.uploadedByName} ({inv.uploadedByRole})</td>
                      <td className="py-1.5 pr-3 font-mono text-[10px] text-slate-400">
                        {inv.uploadedAtUtc ? String(inv.uploadedAtUtc).replace('T', ' ').slice(0, 16) : '—'}
                      </td>
                      <td className="py-1.5 text-[11px] text-slate-300">
                        {(inv.linkedServices || []).length > 0
                          ? inv.linkedServices.map((l: any) => `${l.serviceDescription} (${l.matchMethod})`).join(', ')
                          : <span className="text-slate-500">Unlinked</span>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
