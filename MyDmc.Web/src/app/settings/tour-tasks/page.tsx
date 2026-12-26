"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { ListChecks, Plus, Trash2, Lock, Unlock, Loader2, Sparkles } from 'lucide-react';

const ROLES = ['BackOffice', 'OperationsManager', 'Manager', 'Guide', 'TourAdmin', 'Accountant', 'Administrator'];
const RULE_TYPES = ['HoursAfterStatusChange', 'DaysAfterStatusChange', 'DaysBeforeArrival', 'DaysAfterReturn'];

export default function TourTasksStudioPage() {
  const [statuses, setStatuses] = useState<any[]>([]);
  const [templates, setTemplates] = useState<any[]>([]);
  const [form, setForm] = useState({ tourStatusCode: 'CONFIRMED', title: '', assignedRoleKey: 'BackOffice', assignmentStrategy: 'RoleQueue', deadlineRuleType: 'HoursAfterStatusChange', deadlineOffsetValue: 48, isDeadlineEditable: true, isMandatoryForNextTransition: false, priority: 'Medium' });
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const [wfRes, tplRes] = await Promise.all([
        fetch(`${getApiUrl()}/workflows/state-machine`),
        fetch(`${getApiUrl()}/settings/tour-task-templates`),
      ]);
      if (wfRes.ok) {
        const sm = await wfRes.json();
        setStatuses(sm.tourStatuses || []);
        if (sm.tourStatuses?.length && !sm.tourStatuses.some((s: any) => s.code === form.tourStatusCode)) {
          setForm(prev => ({ ...prev, tourStatusCode: sm.tourStatuses[0].code }));
        }
      }
      if (tplRes.ok) setTemplates(await tplRes.json());
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const createTemplate = async () => {
    if (!form.title.trim()) return;
    setNotice(null);
    const res = await fetch(`${getApiUrl()}/settings/tour-task-templates`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(form)
    });
    if (res.ok) {
      setNotice(`Added task template '${form.title}' to ${form.tourStatusCode} lane.`);
      setForm(prev => ({ ...prev, title: '' }));
      await load();
    } else {
      const err = await res.json().catch(() => ({ error: 'Validation error' }));
      setNotice(err.error || 'Failed to create template.');
    }
  };

  const archiveTemplate = async (id: number) => {
    await fetch(`${getApiUrl()}/settings/tour-task-templates/${id}`, { method: 'DELETE' });
    await load();
  };

  const seedPreset = async () => {
    const res = await fetch(`${getApiUrl()}/settings/tour-task-templates/seed-preset`, { method: 'POST' });
    if (res.ok) {
      const d = await res.json();
      setNotice(`Seeded ${d.seeded} default phase task templates.`);
      await load();
    }
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Tour Phase Task Studio...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><ListChecks className="w-6 h-6 text-teal-600" /> Tour Phase Task Template Studio</h1>
          <p className="text-sm text-slate-500">Define role-assigned checklists auto-spawned whenever a Tour enters a JSON workflow phase lane.</p>
        </div>
        <button onClick={seedPreset} className="inline-flex items-center gap-2 px-3 py-2 rounded-xl bg-slate-900 dark:bg-teal-600 text-white text-xs font-semibold cursor-pointer"><Sparkles className="w-4 h-4" /> Seed Preset Tasks</button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* Create Form */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 grid grid-cols-1 md:grid-cols-6 gap-2 text-xs items-end">
        <label className="space-y-1"><span className="font-semibold">Phase Lane</span>
          <select value={form.tourStatusCode} onChange={e => setForm({ ...form, tourStatusCode: e.target.value })} className="w-full px-2 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
            {statuses.map(s => <option key={s.code} value={s.code}>{s.label}</option>)}
          </select>
        </label>
        <label className="space-y-1 md:col-span-2"><span className="font-semibold">Task Title</span>
          <input placeholder="e.g. Confirmation of Hotel Allotment" value={form.title} onChange={e => setForm({ ...form, title: e.target.value })} className="w-full px-2 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
        </label>
        <label className="space-y-1"><span className="font-semibold">Role</span>
          <select value={form.assignedRoleKey} onChange={e => setForm({ ...form, assignedRoleKey: e.target.value })} className="w-full px-2 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
            {ROLES.map(r => <option key={r} value={r}>{r}</option>)}
          </select>
        </label>
        <label className="space-y-1"><span className="font-semibold">Deadline Rule</span>
          <select value={form.deadlineRuleType} onChange={e => setForm({ ...form, deadlineRuleType: e.target.value })} className="w-full px-2 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
            {RULE_TYPES.map(rt => <option key={rt} value={rt}>{rt}</option>)}
          </select>
        </label>
        <div className="flex gap-2 items-center">
          <input type="number" value={form.deadlineOffsetValue} onChange={e => setForm({ ...form, deadlineOffsetValue: Number(e.target.value) })} className="w-16 px-2 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
          <button onClick={createTemplate} className="flex-1 inline-flex items-center justify-center gap-1 px-3 py-2 rounded-lg bg-teal-600 text-white font-semibold cursor-pointer"><Plus className="w-3.5 h-3.5" /> Add</button>
        </div>
        <div className="md:col-span-6 flex flex-wrap gap-4 pt-1">
          <label className="flex items-center gap-1.5"><input type="checkbox" checked={form.isDeadlineEditable} onChange={e => setForm({ ...form, isDeadlineEditable: e.target.checked })} /> Editable Deadline</label>
          <label className="flex items-center gap-1.5"><input type="checkbox" checked={form.isMandatoryForNextTransition} onChange={e => setForm({ ...form, isMandatoryForNextTransition: e.target.checked })} /> Mandatory Gate for Next Transition</label>
        </div>
      </div>

      {/* Dynamic Phase Lanes */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
        {statuses.map(st => {
          const laneTasks = templates.filter(t => t.tourStatusCode === st.code);
          return (
            <div key={st.code} className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3">
              <div className="flex items-center justify-between border-b border-slate-100 dark:border-slate-800 pb-2">
                <div className="flex items-center gap-2 font-bold text-sm">
                  <span className="w-2.5 h-2.5 rounded-full" style={{ backgroundColor: st.color }} />
                  <span>{st.label}</span>
                </div>
                <span className="text-[11px] font-mono text-slate-400">{laneTasks.length} tasks</span>
              </div>
              {laneTasks.length === 0 ? <div className="text-xs text-slate-400 italic">No auto-assigned tasks in this phase.</div> :
                laneTasks.map(t => (
                  <div key={t.id} className="p-3 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700 space-y-1.5 text-xs">
                    <div className="flex items-start justify-between gap-2">
                      <span className="font-bold">{t.title}</span>
                      <button onClick={() => archiveTemplate(t.id)} className="text-rose-500 cursor-pointer"><Trash2 className="w-3.5 h-3.5" /></button>
                    </div>
                    <div className="flex flex-wrap gap-1">
                      <span className="px-2 py-0.5 rounded-full bg-teal-500/10 text-teal-700 dark:text-teal-300 font-semibold">{t.assignedRoleKey}</span>
                      <span className="px-2 py-0.5 rounded-full bg-slate-200 dark:bg-slate-700 font-mono">{t.deadlineRuleType} ({t.deadlineOffsetValue})</span>
                      {t.isDeadlineEditable ? <Unlock className="w-3.5 h-3.5 text-emerald-500" /> : <Lock className="w-3.5 h-3.5 text-amber-500" />}
                      {t.isMandatoryForNextTransition && <span className="px-2 py-0.5 rounded-full bg-rose-500/10 text-rose-600 font-bold">GATE</span>}
                    </div>
                  </div>
                ))}
            </div>
          );
        })}
      </div>
    </div>
  );
}
