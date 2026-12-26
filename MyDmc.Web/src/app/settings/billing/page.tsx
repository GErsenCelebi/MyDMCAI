"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { CreditCard, Download, CheckCircle2, Loader2, FileText } from 'lucide-react';

export default function BillingSettingsPage() {
  const [summary, setSummary] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);

  const load = async () => {
    setLoading(true);
    const res = await fetch(`${getApiUrl()}/billing/summary`);
    if (res.ok) setSummary(await res.json());
    setLoading(false);
  };

  useEffect(() => { void load(); }, []);

  const changePlan = async (planKey: string) => {
    setNotice(null);
    const res = await fetch(`${getApiUrl()}/billing/change-plan`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ planKey, billingProvider: 'B2BInvoice' })
    });
    if (res.ok) {
      setNotice(`Subscription plan updated to ${planKey}.`);
      await load();
    }
  };

  const downloadExportZip = async () => {
    setExporting(true);
    setNotice(null);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/portability/export`, { method: 'POST' });
      if (!res.ok) { setNotice('Export failed.'); return; }
      const blob = await res.blob();
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `mydmc-tenant-${summary?.tenantId || 1}-export.zip`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      URL.revokeObjectURL(url);
      setNotice('GDPR portability .zip archive generated and downloaded.');
    } finally {
      setExporting(false);
    }
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Billing &amp; Portability...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><CreditCard className="w-6 h-6 text-blue-600" /> Billing, Plans &amp; GDPR Data Portability</h1>
          <p className="text-sm text-slate-500">Current plan: <span className="font-bold text-blue-600">{summary?.currentPlanKey}</span> · Status: {summary?.subscriptionStatus}</p>
        </div>
        <button onClick={downloadExportZip} disabled={exporting} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-slate-900 dark:bg-blue-600 text-white text-sm font-semibold cursor-pointer disabled:opacity-60">
          {exporting ? <Loader2 className="w-4 h-4 animate-spin" /> : <Download className="w-4 h-4" />} Export Tenant .zip
        </button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* 3-Tier Plan Comparison */}
      <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
        {(summary?.plans || []).map((p: any) => {
          const isCurrent = p.planKey === summary?.currentPlanKey;
          return (
            <div key={p.planKey} className={`p-5 rounded-2xl border space-y-3 bg-white dark:bg-slate-900 ${isCurrent ? 'border-blue-600 ring-2 ring-blue-600/20' : 'border-slate-200 dark:border-slate-800'}`}>
              <div className="flex items-center justify-between">
                <h2 className="text-lg font-extrabold">{p.displayName}</h2>
                {isCurrent && <span className="px-2 py-0.5 rounded-full bg-blue-600/10 text-blue-600 text-[10px] font-bold flex items-center gap-1"><CheckCircle2 className="w-3 h-3" /> Active</span>}
              </div>
              <div className="text-3xl font-black">€{p.monthlyPriceEur}<span className="text-xs font-normal text-slate-500"> / mo</span></div>
              <ul className="text-xs text-slate-600 dark:text-slate-300 space-y-1">
                <li>Up to {p.maxUsers} users</li>
                <li>{p.maxActiveToursPerYear} active tours / year</li>
                <li>{p.maxStorageGb} GB jailed storage</li>
                <li>{(p.monthlyAiTokens || 0).toLocaleString()} monthly AI tokens</li>
              </ul>
              <button disabled={isCurrent} onClick={() => changePlan(p.planKey)} className="w-full py-2 rounded-xl text-xs font-bold bg-blue-600 text-white disabled:bg-slate-200 dark:disabled:bg-slate-800 disabled:text-slate-500 cursor-pointer">
                {isCurrent ? 'Current Plan' : `Switch to ${p.planKey}`}
              </button>
            </div>
          );
        })}
      </div>

      {/* Invoice History */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
        <h3 className="text-sm font-bold flex items-center gap-2"><FileText className="w-4 h-4 text-slate-500" /> Invoice History</h3>
        {(summary?.invoices || []).length === 0 ? (
          <div className="text-xs text-slate-500">No subscription invoices issued yet.</div>
        ) : (
          <table className="w-full text-xs">
            <thead className="text-slate-500 uppercase border-b border-slate-100 dark:border-slate-800">
              <tr><th className="text-left py-2">Invoice #</th><th className="text-left py-2">Plan</th><th className="text-left py-2">Amount</th><th className="text-left py-2">Status</th><th className="text-right py-2">Issued</th></tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {summary.invoices.map((i: any) => (
                <tr key={i.id}>
                  <td className="py-2 font-mono font-semibold">{i.invoiceNumber}</td>
                  <td className="py-2">{i.planKey}</td>
                  <td className="py-2">€{i.amountEur}</td>
                  <td className="py-2"><span className="px-2 py-0.5 rounded-full bg-emerald-500/10 text-emerald-600 font-semibold">{i.status}</span></td>
                  <td className="py-2 text-right">{new Date(i.issuedAtUtc).toLocaleDateString()}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}
