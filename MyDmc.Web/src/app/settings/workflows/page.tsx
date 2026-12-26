"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { GitBranch, Plus, RotateCcw, Save, ShieldCheck, Clock, Trash2, Loader2, ArrowRight } from 'lucide-react';

const SEMANTIC_STAGES = ['PRE_SALES', 'QUOTED', 'COMMITTED', 'OPERATING', 'CLOSED', 'CANCELLED'];

export default function WorkflowsStudioPage() {
  const [tab, setTab] = useState<'statuses' | 'transitions' | 'sla' | 'versions'>('statuses');
  const [workflow, setWorkflow] = useState<any>({ projectStatuses: [], tourStatuses: [], transitions: [], slaWarningRules: [] });
  const [versions, setVersions] = useState<any[]>([]);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/configurations/Workflow`);
      if (res.ok) {
        const d = await res.json();
        setWorkflow(d.effective || { projectStatuses: [], tourStatuses: [], transitions: [], slaWarningRules: [] });
        setVersions(d.versions || []);
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const publishWorkflow = async () => {
    setNotice(null);
    const draftRes = await fetch(`${getApiUrl()}/tenant/configurations/Workflow/draft`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ patchJson: JSON.stringify(workflow) })
    });
    if (!draftRes.ok) { setNotice('Workflow JSON validation failed.'); return; }
    const draft = await draftRes.json();
    const pubRes = await fetch(`${getApiUrl()}/tenant/configurations/Workflow/publish/${draft.version}`, { method: 'POST' });
    setNotice(pubRes.ok ? `Published Workflow v${draft.version} live.` : 'Failed to publish workflow.');
    await load();
  };

  const rollback = async (version: number) => {
    await fetch(`${getApiUrl()}/tenant/configurations/Workflow/rollback/${version}`, { method: 'POST' });
    setNotice(`Rolled back Workflow to v${version}.`);
    await load();
  };

  const addTourStatus = () => {
    const nextIdx = (workflow.tourStatuses?.length || 0) + 1;
    setWorkflow((prev: any) => ({
      ...prev,
      tourStatuses: [
        ...(prev.tourStatuses || []),
        { id: nextIdx, code: `STAGE_${nextIdx}`, label: `Custom Stage ${nextIdx}`, orderIndex: nextIdx, semanticStage: 'QUOTED', color: '#0ea5e9', editable: true, locksFinancials: false, includeInArAp: false, includeInCalendar: true }
      ]
    }));
  };

  const addSlaRule = () => {
    setWorkflow((prev: any) => ({
      ...prev,
      slaWarningRules: [
        ...(prev.slaWarningRules || []),
        { key: `SLA_${Date.now()}`, label: 'Custom Departure Check', daysBeforeArrival: 10, severity: 'AMBER' }
      ]
    }));
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Workflow Studio...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <GitBranch className="w-6 h-6 text-indigo-600" /> Workflow &amp; Status Transition Studio
          </h1>
          <p className="text-sm text-slate-500">JSON state machine for Project &amp; Tour statuses, pre-condition guards, SLA warnings, and outbox hooks.</p>
        </div>
        <button onClick={publishWorkflow} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-indigo-600 text-white text-sm font-semibold cursor-pointer">
          <Save className="w-4 h-4" /> Save &amp; Publish Live
        </button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* Visual State Graph Preview */}
      <div className="bg-slate-50 dark:bg-slate-900/60 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 overflow-x-auto">
        <div className="text-xs font-semibold uppercase tracking-wider text-slate-500 mb-3">Tour Lifecycle Graph Preview</div>
        <div className="flex items-center gap-2 min-w-max">
          {(workflow.tourStatuses || []).map((st: any, idx: number) => (
            <React.Fragment key={st.code + idx}>
              <div className="px-3 py-2 rounded-xl border text-xs font-bold shadow-sm flex items-center gap-2 bg-white dark:bg-slate-950" style={{ borderColor: st.color }}>
                <span className="w-2.5 h-2.5 rounded-full" style={{ backgroundColor: st.color }} />
                <span>{st.label}</span>
                <span className="text-[10px] font-mono text-slate-400">{st.semanticStage}</span>
              </div>
              {idx < (workflow.tourStatuses?.length || 0) - 1 && <ArrowRight className="w-4 h-4 text-slate-400 shrink-0" />}
            </React.Fragment>
          ))}
        </div>
      </div>

      <div className="flex gap-2 border-b border-slate-200 dark:border-slate-800 pb-2">
        <button onClick={() => setTab('statuses')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'statuses' ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}>Statuses</button>
        <button onClick={() => setTab('transitions')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'transitions' ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><ShieldCheck className="w-3.5 h-3.5 inline mr-1" /> Transitions &amp; Guards</button>
        <button onClick={() => setTab('sla')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'sla' ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><Clock className="w-3.5 h-3.5 inline mr-1" /> SLA Rules</button>
        <button onClick={() => setTab('versions')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'versions' ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><RotateCcw className="w-3.5 h-3.5 inline mr-1" /> Versions ({versions.length})</button>
      </div>

      {tab === 'statuses' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl overflow-x-auto">
          <div className="p-3 border-b border-slate-100 dark:border-slate-800 flex items-center justify-between">
            <span className="text-sm font-semibold">Tour Status Nodes</span>
            <button onClick={addTourStatus} className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-indigo-600 text-white text-xs font-semibold cursor-pointer"><Plus className="w-3.5 h-3.5" /> Add Tour Status</button>
          </div>
          <table className="w-full text-sm">
            <thead className="bg-slate-50 dark:bg-slate-800/50 text-xs uppercase text-slate-500">
              <tr>
                <th className="text-left px-3 py-2">Code</th>
                <th className="text-left px-3 py-2">Label</th>
                <th className="text-left px-3 py-2">Semantic Stage</th>
                <th className="text-left px-3 py-2">Color</th>
                <th className="text-center px-3 py-2">Locks Financials</th>
                <th className="text-right px-3 py-2">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {(workflow.tourStatuses || []).map((st: any, idx: number) => (
                <tr key={idx}>
                  <td className="px-3 py-2"><input value={st.code} onChange={e => { const copy = [...workflow.tourStatuses]; copy[idx] = { ...st, code: e.target.value.toUpperCase() }; setWorkflow({ ...workflow, tourStatuses: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent font-mono text-xs w-36" /></td>
                  <td className="px-3 py-2"><input value={st.label} onChange={e => { const copy = [...workflow.tourStatuses]; copy[idx] = { ...st, label: e.target.value }; setWorkflow({ ...workflow, tourStatuses: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent text-xs w-40" /></td>
                  <td className="px-3 py-2">
                    <select value={st.semanticStage} onChange={e => { const copy = [...workflow.tourStatuses]; copy[idx] = { ...st, semanticStage: e.target.value }; setWorkflow({ ...workflow, tourStatuses: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent text-xs">
                      {SEMANTIC_STAGES.map(s => <option key={s} value={s}>{s}</option>)}
                    </select>
                  </td>
                  <td className="px-3 py-2"><input type="color" value={st.color || '#64748b'} onChange={e => { const copy = [...workflow.tourStatuses]; copy[idx] = { ...st, color: e.target.value }; setWorkflow({ ...workflow, tourStatuses: copy }); }} className="w-8 h-7 rounded cursor-pointer" /></td>
                  <td className="px-3 py-2 text-center"><input type="checkbox" checked={!!st.locksFinancials} onChange={e => { const copy = [...workflow.tourStatuses]; copy[idx] = { ...st, locksFinancials: e.target.checked }; setWorkflow({ ...workflow, tourStatuses: copy }); }} /></td>
                  <td className="px-3 py-2 text-right">
                    <button onClick={() => setWorkflow({ ...workflow, tourStatuses: workflow.tourStatuses.filter((_: any, i: number) => i !== idx) })} className="text-rose-500 hover:text-rose-700 cursor-pointer"><Trash2 className="w-4 h-4 inline" /></button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'transitions' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
          {(workflow.transitions || []).map((tr: any, idx: number) => (
            <div key={idx} className="p-3 rounded-xl border border-slate-200 dark:border-slate-700 flex flex-wrap items-center justify-between gap-2 text-xs">
              <div className="flex items-center gap-2 font-semibold">
                <span className="px-2 py-0.5 rounded bg-indigo-500/10 text-indigo-600">{tr.entity}</span>
                <span className="font-mono">{tr.from}</span>
                <ArrowRight className="w-3.5 h-3.5 text-slate-400" />
                <span className="font-mono">{tr.to}</span>
              </div>
              <div className="flex flex-wrap gap-1">
                {(tr.preConditionGuards || []).map((g: any, gi: number) => (
                  <span key={gi} className="px-2 py-0.5 rounded-full bg-amber-500/10 text-amber-700 dark:text-amber-300 font-mono">{g.type}</span>
                ))}
                {(tr.allowedRoles || []).map((r: string) => (
                  <span key={r} className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300">{r}</span>
                ))}
              </div>
            </div>
          ))}
        </div>
      )}

      {tab === 'sla' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
          <div className="flex justify-end">
            <button onClick={addSlaRule} className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-indigo-600 text-white text-xs font-semibold cursor-pointer"><Plus className="w-3.5 h-3.5" /> Add SLA Rule</button>
          </div>
          {(workflow.slaWarningRules || []).map((rule: any, idx: number) => (
            <div key={idx} className="grid grid-cols-1 sm:grid-cols-4 gap-2 items-center p-2 border border-slate-200 dark:border-slate-800 rounded-xl text-xs">
              <input value={rule.key} onChange={e => { const copy = [...workflow.slaWarningRules]; copy[idx] = { ...rule, key: e.target.value }; setWorkflow({ ...workflow, slaWarningRules: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent font-mono" />
              <input value={rule.label} onChange={e => { const copy = [...workflow.slaWarningRules]; copy[idx] = { ...rule, label: e.target.value }; setWorkflow({ ...workflow, slaWarningRules: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent" />
              <input type="number" value={rule.daysBeforeArrival ?? rule.daysAfterReturn ?? 0} onChange={e => { const copy = [...workflow.slaWarningRules]; copy[idx] = rule.daysAfterReturn !== undefined ? { ...rule, daysAfterReturn: Number(e.target.value) } : { ...rule, daysBeforeArrival: Number(e.target.value) }; setWorkflow({ ...workflow, slaWarningRules: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent w-24" />
              <select value={rule.severity || 'AMBER'} onChange={e => { const copy = [...workflow.slaWarningRules]; copy[idx] = { ...rule, severity: e.target.value }; setWorkflow({ ...workflow, slaWarningRules: copy }); }} className="px-2 py-1 rounded border border-slate-200 dark:border-slate-700 bg-transparent">
                <option value="AMBER">AMBER</option>
                <option value="ROSE">ROSE</option>
              </select>
            </div>
          ))}
        </div>
      )}

      {tab === 'versions' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2">
          {versions.length === 0 ? <div className="text-sm text-slate-500">Using immutable PlatformDefaults/Workflow.default.json (v0).</div> :
            versions.map((v: any) => (
              <div key={v.id} className="flex items-center justify-between p-3 rounded-xl border border-slate-200 dark:border-slate-800 text-xs">
                <div><span className="font-mono font-bold">v{v.version}</span> · {v.status} · {v.updatedByEmail}</div>
                <button onClick={() => rollback(v.version)} className="px-2.5 py-1 rounded-lg bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 font-semibold cursor-pointer">Rollback</button>
              </div>
            ))}
        </div>
      )}
    </div>
  );
}
