"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { CheckCircle2, Lock, Hand, Clock } from 'lucide-react';

export function TourPhaseTasksPanel({ tourId }: { tourId: number }) {
  const [tasks, setTasks] = useState<any[]>([]);
  const [loading, setLoading] = useState(true);

  const load = async () => {
    setLoading(true);
    const res = await fetch(`${getApiUrl()}/tours/${tourId}/tasks`);
    if (res.ok) setTasks(await res.json());
    setLoading(false);
  };

  useEffect(() => { void load(); }, [tourId]);

  const claim = async (taskId: number) => {
    await fetch(`${getApiUrl()}/tour-tasks/${taskId}/assignee`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ action: 'Claim' })
    });
    await load();
  };

  const complete = async (taskId: number) => {
    await fetch(`${getApiUrl()}/tour-tasks/${taskId}/status`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ status: 'Completed' })
    });
    await load();
  };

  if (loading) return <div className="text-xs text-slate-400 p-3">Loading phase tasks...</div>;
  if (tasks.length === 0) return <div className="text-xs text-slate-400 p-3">No tasks spawned for this tour yet.</div>;

  return (
    <div className="space-y-2">
      {tasks.map(t => (
        <div key={t.id} className="p-3 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 flex flex-wrap items-center justify-between gap-2 text-xs">
          <div className="space-y-0.5">
            <div className="font-bold flex items-center gap-2">
              <span>{t.title}</span>
              <span className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800 font-mono text-[10px]">{t.tourStatusCode}</span>
              <span className="px-2 py-0.5 rounded-full bg-teal-500/10 text-teal-600 text-[10px]">{t.assignedRoleKey}</span>
              {!t.isDeadlineEditable && <Lock className="w-3 h-3 text-amber-500" />}
            </div>
            <div className={`text-[11px] flex items-center gap-1 ${t.isOverdue ? 'text-rose-500 font-semibold' : 'text-slate-500'}`}>
              <Clock className="w-3 h-3" /> Due: {new Date(t.dueAtUtc).toLocaleDateString()} · Status: {t.status}
            </div>
          </div>
          <div className="flex gap-1.5">
            {!t.assignedUserId && t.status !== 'Completed' && (
              <button onClick={() => claim(t.id)} className="px-2.5 py-1 rounded-lg bg-blue-600 text-white font-semibold inline-flex items-center gap-1 cursor-pointer"><Hand className="w-3 h-3" /> Claim</button>
            )}
            {t.status !== 'Completed' && (
              <button onClick={() => complete(t.id)} className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white font-semibold inline-flex items-center gap-1 cursor-pointer"><CheckCircle2 className="w-3 h-3" /> Complete</button>
            )}
          </div>
        </div>
      ))}
    </div>
  );
}
export default TourPhaseTasksPanel;
