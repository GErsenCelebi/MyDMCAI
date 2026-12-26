"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { Shield, Gauge, CheckCircle2, Lock, Loader2, Save } from 'lucide-react';

export default function PlanAndPermissionsPage() {
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [quotas, setQuotas] = useState<any>(null);
  const [caps, setCaps] = useState<Record<string, boolean>>({});
  const [roles, setRoles] = useState<any[]>([]);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/plan-and-permissions`);
      if (res.ok) {
        const d = await res.json();
        setQuotas(d.quotas);
        setCaps(d.effectiveCapabilities || {});
        setRoles(d.rolePermissions || []);
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const togglePerm = (idx: number, field: 'canView' | 'canEntry' | 'canUpdate' | 'canDelete') => {
    setRoles(prev => prev.map((r, i) => i === idx ? { ...r, [field]: !r[field] } : r));
  };

  const saveRoles = async () => {
    setSaving(true);
    setNotice(null);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/plan-and-permissions/roles`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(roles)
      });
      if (res.ok) setNotice('Tenant RBAC matrix saved (Manager payroll masking enforced).');
    } finally {
      setSaving(false);
    }
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading plan &amp; permissions...</div>;

  const pct = (cur: number, lim: number) => lim > 0 ? Math.min(100, Math.round((cur / lim) * 100)) : 0;

  return (
    <div className="p-4 sm:p-6 max-w-6xl mx-auto w-full space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <Shield className="w-6 h-6 text-blue-600" /> Plan Usage &amp; Tenant Role Permissions
          </h1>
          <p className="text-sm text-slate-500">Current tier: <strong>{quotas?.planTier}</strong> · Manage workspace RBAC &amp; monitor subscription quotas.</p>
        </div>
        <button onClick={saveRoles} disabled={saving} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-sm font-semibold cursor-pointer">
          {saving ? <Loader2 className="w-4 h-4 animate-spin" /> : <Save className="w-4 h-4" />} Save RBAC Matrix
        </button>
      </div>

      {notice && <div className="px-4 py-2.5 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* Quota Gauges */}
      {quotas && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
          {[
            { label: 'Active Users', cur: quotas.usersCurrent, lim: quotas.usersLimit },
            { label: 'Active Tours / Yr', cur: quotas.activeToursCurrent, lim: quotas.activeToursLimit },
            { label: 'Storage Quota (GB)', cur: 1, lim: quotas.storageGbLimit },
            { label: 'Monthly AI Tokens', cur: 0, lim: quotas.monthlyAiTokensLimit }
          ].map(g => (
            <div key={g.label} className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2">
              <div className="text-xs font-semibold text-slate-500 flex items-center gap-1"><Gauge className="w-3.5 h-3.5" /> {g.label}</div>
              <div className="text-lg font-extrabold text-slate-900 dark:text-white">{g.cur.toLocaleString()} / {g.lim.toLocaleString()}</div>
              <div className="h-2 bg-slate-100 dark:bg-slate-800 rounded-full overflow-hidden">
                <div style={{ width: `${pct(g.cur, g.lim)}%` }} className="h-full bg-blue-600 rounded-full" />
              </div>
            </div>
          ))}
        </div>
      )}

      {/* Effective Capabilities */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5">
        <h2 className="font-bold text-sm uppercase text-slate-500 mb-3">Entitled Capabilities</h2>
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2">
          {Object.entries(caps).map(([key, enabled]) => (
            <div key={key} className={`flex items-center gap-2 px-3 py-2 rounded-xl text-xs font-mono border ${enabled ? 'border-emerald-500/30 bg-emerald-500/5 text-emerald-700 dark:text-emerald-300' : 'border-slate-200 dark:border-slate-800 text-slate-400'}`}>
              {enabled ? <CheckCircle2 className="w-3.5 h-3.5 shrink-0" /> : <Lock className="w-3.5 h-3.5 shrink-0" />}
              <span className="truncate">{key}</span>
            </div>
          ))}
        </div>
      </div>

      {/* Role Permissions Table */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl overflow-x-auto">
        <table className="w-full text-xs text-left">
          <thead className="bg-slate-50 dark:bg-slate-800/70 uppercase text-slate-500 font-semibold">
            <tr>
              <th className="px-4 py-3">Role</th>
              <th className="px-4 py-3">Screen</th>
              <th className="px-3 py-3 text-center">View</th>
              <th className="px-3 py-3 text-center">Entry</th>
              <th className="px-3 py-3 text-center">Update</th>
              <th className="px-3 py-3 text-center">Delete</th>
              <th className="px-3 py-3 text-center">Payroll Mask</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
            {roles.map((r, idx) => (
              <tr key={`${r.roleName}-${r.screenKey}`}>
                <td className="px-4 py-2.5 font-bold">{r.roleName}</td>
                <td className="px-4 py-2.5">{r.screenKey}</td>
                {(['canView', 'canEntry', 'canUpdate', 'canDelete'] as const).map(f => (
                  <td key={f} className="px-3 py-2.5 text-center">
                    <input type="checkbox" checked={!!r[f]} onChange={() => togglePerm(idx, f)} className="cursor-pointer" />
                  </td>
                ))}
                <td className="px-3 py-2.5 text-center">
                  {r.maskPayrollDetail ? <span className="px-2 py-0.5 rounded bg-amber-500/15 text-amber-600 font-bold">MASKED</span> : <span className="text-slate-400">Open</span>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
