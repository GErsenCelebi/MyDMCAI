"use client";

import React, { useEffect, useState } from 'react';
import { useAuth } from '@/context/AuthContext';
import { getApiUrl } from '@/lib/apiConfig';
import { Grid3X3, Power, ShieldAlert, Loader2 } from 'lucide-react';

export default function PlatformFeatureMatrixPage() {
  const { user } = useAuth();
  const [data, setData] = useState<any>({ plans: [], globals: [], tenants: [] });
  const [loading, setLoading] = useState(true);
  const [savingCell, setSavingCell] = useState<string | null>(null);

  const isSuperAdmin = user?.role?.toLowerCase() === 'superadmin';

  const load = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/platform/feature-matrix`);
      if (res.ok) setData(await res.json());
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isSuperAdmin) void load();
    else setLoading(false);
  }, [isSuperAdmin]);

  if (!isSuperAdmin) {
    return (
      <div className="p-8 max-w-2xl mx-auto">
        <div className="bg-rose-500/10 border border-rose-500/30 rounded-2xl p-6 text-rose-700 dark:text-rose-300 flex items-center gap-3">
          <ShieldAlert className="w-6 h-6" />
          <span className="font-bold">403 — SuperAdmin Access Required</span>
        </div>
      </div>
    );
  }

  const toggleKillSwitch = async (capabilityKey: string, next: boolean) => {
    setSavingCell(`ks:${capabilityKey}`);
    try {
      await fetch(`${getApiUrl()}/platform/feature-matrix/global-kill-switch`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ capabilityKey, enabled: next })
      });
      await load();
    } finally {
      setSavingCell(null);
    }
  };

  const cycleTenantCell = async (tenantId: number, capabilityKey: string, current: string) => {
    const order = ['InheritPlan', 'ForceOn', 'ForceOff'];
    const next = order[(order.indexOf(current) + 1) % order.length];
    setSavingCell(`${tenantId}:${capabilityKey}`);
    try {
      await fetch(`${getApiUrl()}/platform/feature-matrix/tenant/${tenantId}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ capabilityKey, overrideState: next })
      });
      await load();
    } finally {
      setSavingCell(null);
    }
  };

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div>
        <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
          <Grid3X3 className="w-6 h-6 text-indigo-600" /> 2D Tenant × Capability Matrix
        </h1>
        <p className="text-sm text-slate-500">Click any tenant cell to cycle <strong>InheritPlan → ForceOn → ForceOff</strong>. Global Kill-Switch overrides all tiers instantly.</p>
      </div>

      {loading ? (
        <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading capability matrix...</div>
      ) : (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl overflow-x-auto shadow-xs">
          <table className="w-full text-xs text-left">
            <thead className="bg-slate-50 dark:bg-slate-800/70 uppercase text-slate-500 font-semibold">
              <tr>
                <th className="px-4 py-3 min-w-[260px]">Capability</th>
                <th className="px-3 py-3 text-center">Global Kill-Switch</th>
                {data.tenants.map((t: any) => (
                  <th key={t.tenantId} className="px-3 py-3 text-center min-w-[140px]">
                    <div className="text-slate-900 dark:text-white font-bold normal-case">{t.displayName}</div>
                    <div className="text-[10px] text-indigo-500">{t.planTier}</div>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {data.globals.map((g: any) => (
                <tr key={g.capabilityKey} className="hover:bg-slate-50/50 dark:hover:bg-slate-800/30">
                  <td className="px-4 py-3">
                    <div className="font-semibold text-slate-800 dark:text-slate-100">{g.displayName}</div>
                    <div className="font-mono text-[10px] text-slate-400">{g.capabilityKey}</div>
                  </td>
                  <td className="px-3 py-3 text-center">
                    <button
                      disabled={savingCell === `ks:${g.capabilityKey}`}
                      onClick={() => toggleKillSwitch(g.capabilityKey, !g.globalKillSwitchEnabled)}
                      className={`inline-flex items-center gap-1 px-2.5 py-1 rounded-full font-bold cursor-pointer ${g.globalKillSwitchEnabled ? 'bg-emerald-500/15 text-emerald-600' : 'bg-rose-500/15 text-rose-600'}`}
                    >
                      <Power className="w-3 h-3" /> {g.globalKillSwitchEnabled ? 'LIVE' : 'KILLED'}
                    </button>
                  </td>
                  {data.tenants.map((t: any) => {
                    const cell = t.cells?.[g.capabilityKey] || { overrideState: 'InheritPlan', effective: false, isCustomOverride: false };
                    return (
                      <td key={t.tenantId} className="px-3 py-3 text-center">
                        <button
                          disabled={savingCell === `${t.tenantId}:${g.capabilityKey}`}
                          onClick={() => cycleTenantCell(t.tenantId, g.capabilityKey, cell.overrideState)}
                          className={`px-2.5 py-1 rounded-lg font-semibold border cursor-pointer transition-colors ${
                            cell.effective
                              ? 'bg-emerald-500/10 border-emerald-500/30 text-emerald-700 dark:text-emerald-300'
                              : 'bg-slate-100 dark:bg-slate-800 border-slate-200 dark:border-slate-700 text-slate-400'
                          }`}
                        >
                          <div>{cell.effective ? 'ON' : 'OFF'}</div>
                          <div className="text-[9px] opacity-80">{cell.isCustomOverride ? cell.overrideState : 'Inherited'}</div>
                        </button>
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
