"use client";

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { getApiUrl } from '@/lib/apiConfig';
import { CheckCircle2, Clock, Hand, Loader2, ExternalLink, AlertTriangle, Users } from 'lucide-react';

export default function MyDashboardPage() {
  const [data, setData] = useState<any>(null);
  const [tab, setTab] = useState<'assigned' | 'queue' | 'team'>('assigned');
  const [urgency, setUrgency] = useState<string>('all');
  const [loading, setLoading] = useState(true);

  const load = async (u = urgency) => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/dashboard/my-tasks?urgency=${u}`);
      if (res.ok) setData(await res.json());
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const claimTask = async (taskId: number) => {
    await fetch(`${getApiUrl()}/tour-tasks/${taskId}/assignee`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ action: 'Claim' })
    });
    await load();
  };

  const completeTask = async (taskId: number) => {
    await fetch(`${getApiUrl()}/tour-tasks/${taskId}/status`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ status: 'Completed' })
    });
    await load();
  };

  if (loading && !data) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading My Dashboard...</div>;

  const isManagerOrAdmin = data?.role === 'Administrator' || data?.role === 'SuperAdmin' || data?.role === 'OperationsManager' || data?.role === 'Manager';
  const list = tab === 'assigned' ? (data?.myAssignedTasks || []) : tab === 'queue' ? (data?.myRoleQueueTasks || []) : (data?.teamOversightTasks || []);
  const kpis = data?.summaryKpis || {};

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5 overflow-x-hidden">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white">My Role Dashboard</h1>
          <p className="text-sm text-slate-500">Personalized tour phase tasks &amp; SLA urgency radar · Role: <span className="font-semibold text-teal-600">{data?.role}</span></p>
        </div>
      </div>

      {/* Clickable KPI Strip */}
      <div className="grid grid-cols-2 sm:grid-cols-5 gap-3">
        {[
          { label: 'Overdue', val: kpis.overdueCount ?? 0, key: 'overdue', cls: 'text-rose-600' },
          { label: 'Due Today', val: kpis.dueTodayCount ?? 0, key: 'today', cls: 'text-amber-600' },
          { label: 'Next 7 Days', val: kpis.dueNext7DaysCount ?? 0, key: 'week', cls: 'text-blue-600' },
          { label: 'Role Queue', val: kpis.unclaimedRoleQueueCount ?? 0, key: 'all', cls: 'text-teal-600' },
          { label: 'Completed 7d', val: kpis.completedLast7DaysCount ?? 0, key: 'all', cls: 'text-emerald-600' },
        ].map(k => (
          <button key={k.label} onClick={() => { setUrgency(k.key); void load(k.key); }} className="p-3 rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 text-left cursor-pointer hover:border-blue-400">
            <div className="text-[11px] uppercase text-slate-500 font-semibold">{k.label}</div>
            <div className={`text-2xl font-black ${k.cls}`}>{k.val}</div>
          </button>
        ))}
      </div>

      {/* Tabs */}
      <div className="flex flex-wrap gap-2 border-b border-slate-200 dark:border-slate-800 pb-2">
        <button onClick={() => setTab('assigned')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'assigned' ? 'bg-blue-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}>Assigned to Me ({data?.myAssignedTasks?.length || 0})</button>
        <button onClick={() => setTab('queue')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'queue' ? 'bg-teal-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}>My Role Queue ({data?.myRoleQueueTasks?.length || 0})</button>
        {isManagerOrAdmin && (
          <button onClick={() => setTab('team')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'team' ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><Users className="w-3.5 h-3.5 inline mr-1" /> Team Oversight ({data?.teamOversightTasks?.length || 0})</button>
        )}
      </div>

      {/* Mobile-Responsive Task Cards */}
      <div className="space-y-3">
        {list.length === 0 ? (
          <div className="p-8 text-center rounded-2xl border border-dashed border-slate-300 dark:border-slate-700 text-sm text-slate-500">All clear — zero matching tasks in this view.</div>
        ) : list.map((t: any) => (
          <div key={t.id} className="p-4 rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 flex flex-col sm:flex-row sm:items-center justify-between gap-3">
            <div className="space-y-1 min-w-0">
              <div className="flex flex-wrap items-center gap-2">
                <span className="font-bold text-sm">{t.title}</span>
                <span className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800 text-[10px] font-mono">{t.tourCode}</span>
                <span className="px-2 py-0.5 rounded-full bg-teal-500/10 text-teal-600 text-[10px] font-semibold">{t.assignedRoleKey}</span>
                {t.isOverdue && <span className="px-2 py-0.5 rounded-full bg-rose-500/15 text-rose-600 text-[10px] font-bold"><AlertTriangle className="w-3 h-3 inline mr-0.5" />Overdue</span>}
              </div>
              <div className="text-xs text-slate-500 flex flex-wrap gap-3">
                <span><Clock className="w-3 h-3 inline mr-1" />Due {new Date(t.dueAtUtc).toLocaleDateString()}</span>
                <span>Phase: {t.tourStatusCode}</span>
                <span>Status: {t.status}</span>
              </div>
            </div>
            <div className="flex flex-wrap gap-2 shrink-0">
              {tab === 'queue' && (
                <button onClick={() => claimTask(t.id)} className="px-3 py-1.5 rounded-lg bg-teal-600 text-white text-xs font-semibold inline-flex items-center gap-1 cursor-pointer"><Hand className="w-3.5 h-3.5" /> Claim &amp; Start</button>
              )}
              {t.status !== 'Completed' && (
                <button onClick={() => completeTask(t.id)} className="px-3 py-1.5 rounded-lg bg-emerald-600 text-white text-xs font-semibold inline-flex items-center gap-1 cursor-pointer"><CheckCircle2 className="w-3.5 h-3.5" /> Complete</button>
              )}
              <Link href={t.deepLinkUrl || '/tours'} className="px-3 py-1.5 rounded-lg bg-slate-100 dark:bg-slate-800 text-xs font-semibold inline-flex items-center gap-1"><ExternalLink className="w-3.5 h-3.5" /> Tour</Link>
            </div>
          </div>
        ))}
      </div>
    </div>
  );
}
