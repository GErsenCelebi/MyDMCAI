"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { LayoutDashboard, Save, Loader2, BarChart3, AlertTriangle, Calendar } from 'lucide-react';

export default function DashboardsComposerPage() {
  const [config, setConfig] = useState<any>({ widgets: [] });
  const [live, setLive] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const [cfgRes, dynRes] = await Promise.all([
        fetch(`${getApiUrl()}/tenant/configurations/Dashboard`),
        fetch(`${getApiUrl()}/dashboard/dynamic`),
      ]);
      if (cfgRes.ok) {
        const d = await cfgRes.json();
        setConfig(d.effective || { widgets: [] });
      }
      if (dynRes.ok) {
        setLive(await dynRes.json());
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const saveAndPublish = async () => {
    setNotice(null);
    const draftRes = await fetch(`${getApiUrl()}/tenant/configurations/Dashboard/draft`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ patchJson: JSON.stringify(config) })
    });
    if (!draftRes.ok) { setNotice('Failed to validate Dashboard config.'); return; }
    const draft = await draftRes.json();
    await fetch(`${getApiUrl()}/tenant/configurations/Dashboard/publish/${draft.version}`, { method: 'POST' });
    setNotice(`Published Dashboard layout v${draft.version} live.`);
    await load();
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Dynamic Dashboard Composer...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <LayoutDashboard className="w-6 h-6 text-emerald-600" /> Dynamic Dashboard Layout Composer
          </h1>
          <p className="text-sm text-slate-500">Role-scoped KPI widgets dynamically hydrated from your tenant JSON workflow statuses.</p>
        </div>
        <button onClick={saveAndPublish} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-600 text-white text-sm font-semibold cursor-pointer">
          <Save className="w-4 h-4" /> Save &amp; Publish Layout
        </button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* Widget Toggle Matrix */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2">
        <h2 className="text-sm font-bold mb-2">Configured Widgets</h2>
        {(config.widgets || []).map((w: any, idx: number) => (
          <div key={w.key} className="flex flex-wrap items-center justify-between gap-3 p-3 rounded-xl border border-slate-200 dark:border-slate-800 text-xs">
            <div className="flex items-center gap-3">
              <input type="checkbox" checked={w.enabled !== false} onChange={e => { const copy = [...config.widgets]; copy[idx] = { ...w, enabled: e.target.checked }; setConfig({ ...config, widgets: copy }); }} />
              <input value={w.title} onChange={e => { const copy = [...config.widgets]; copy[idx] = { ...w, title: e.target.value }; setConfig({ ...config, widgets: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent font-semibold w-64" />
              <span className="font-mono text-slate-400">{w.key}</span>
            </div>
            <div className="flex flex-wrap gap-1">
              {(w.roles || []).map((r: string) => (
                <span key={r} className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800">{r}</span>
              ))}
            </div>
          </div>
        ))}
      </div>

      {/* Live Preview from /api/dashboard/dynamic */}
      {live && (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
            <h3 className="text-sm font-bold flex items-center gap-2"><BarChart3 className="w-4 h-4 text-blue-600" /> Live Tour Status Funnel</h3>
            <div className="space-y-2">
              {(live.statusFunnel?.tours || []).map((s: any) => (
                <div key={s.code} className="flex items-center justify-between text-xs p-2 rounded-lg bg-slate-50 dark:bg-slate-800/50">
                  <div className="flex items-center gap-2">
                    <span className="w-2.5 h-2.5 rounded-full" style={{ backgroundColor: s.color }} />
                    <span className="font-semibold">{s.label}</span>
                    <span className="text-[10px] font-mono text-slate-400">{s.semanticStage}</span>
                  </div>
                  <span className="font-mono font-bold">{s.count} tours · {s.totalRevenue}</span>
                </div>
              ))}
            </div>
          </div>

          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
            <h3 className="text-sm font-bold flex items-center gap-2"><AlertTriangle className="w-4 h-4 text-amber-500" /> SLA Warning Radar &amp; Cashflow 30/60/90</h3>
            <div className="grid grid-cols-3 gap-2">
              {(live.cashflow306090 || []).map((b: any) => (
                <div key={b.bucket} className="p-2 rounded-xl bg-slate-50 dark:bg-slate-800/50 text-center">
                  <div className="text-[10px] uppercase text-slate-500">{b.bucket}</div>
                  <div className="text-sm font-bold">{b.net}</div>
                  <div className="text-[10px] text-slate-400">{b.tourCount} tours</div>
                </div>
              ))}
            </div>
            <div className="text-xs text-slate-500 pt-1">
              <Calendar className="w-3.5 h-3.5 inline mr-1" /> {live.upcomingSlaDeadlines?.length || 0} SLA alerts · {live.blockedTransitionsQueue?.length || 0} blocked transitions
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
