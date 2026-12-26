"use client";

import React, { useMemo } from 'react';
import { CalendarClock, AlertTriangle, ArrowUpRight, ArrowDownRight, CheckCircle2 } from 'lucide-react';

export interface TimelineMilestoneItem {
  id: number;
  direction: number | string;
  title: string;
  counterparty?: string | null;
  amount: number;
  settledAmount?: number;
  dueDate: string;
  isSettled?: boolean;
  milestoneStage?: string;
}

export interface TourCashMiniTimelineProps {
  milestones: TimelineMilestoneItem[];
  arrivalDate?: string;
}

const fmtEur = (n: number) =>
  `${n < 0 ? '-' : ''}€${Math.abs(n || 0).toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;

export default function TourCashMiniTimeline({ milestones, arrivalDate }: TourCashMiniTimelineProps) {
  const timeline = useMemo(() => {
    const sorted = [...(milestones || [])].sort(
      (a, b) => new Date(a.dueDate).getTime() - new Date(b.dueDate).getTime()
    );
    let running = 0;
    let worstGap = 0;
    let gapRangeStart: string | null = null;
    let gapRangeEnd: string | null = null;

    const points = sorted.map((m) => {
      const isOut = m.direction === 2 || String(m.direction).toLowerCase() === 'outflow';
      const amt = Number(m.amount || 0);
      running = Math.round((running + (isOut ? -amt : amt)) * 100) / 100;
      const dt = String(m.dueDate || '').slice(0, 10);
      if (running < worstGap) {
        worstGap = running;
        gapRangeStart = dt;
        gapRangeEnd = null;
      } else if (gapRangeStart && !gapRangeEnd && running >= 0) {
        gapRangeEnd = dt;
      }
      const relDays =
        arrivalDate && dt
          ? Math.round(
              (new Date(dt).getTime() - new Date(arrivalDate.slice(0, 10)).getTime()) / 86400000
            )
          : null;
      return {
        ...m,
        isOut,
        dt,
        relLabel:
          relDays === null
            ? dt
            : relDays === 0
            ? 'T-0'
            : relDays > 0
            ? `T+${relDays}`
            : `T${relDays}`,
        running,
      };
    });

    return { points, worstGap, gapRangeStart, gapRangeEnd };
  }, [milestones, arrivalDate]);

  if (!timeline.points.length) {
    return null;
  }

  return (
    <div
      data-testid="tour-cash-mini-timeline"
      className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-3.5 space-y-3"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <CalendarClock className="w-4 h-4 text-blue-600 dark:text-cyan-400" />
          <h4 className="text-xs font-bold uppercase tracking-wider text-slate-700 dark:text-slate-200">
            Tour Cash-Flow Mini-Timeline (T-60 → T+30)
          </h4>
        </div>

        {timeline.worstGap < 0 && (
          <span
            data-testid="working-capital-gap-alert"
            className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full bg-rose-50 dark:bg-rose-950/50 border border-rose-200 dark:border-rose-800 text-[11px] font-bold text-rose-700 dark:text-rose-300"
          >
            <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
            Working-Capital Gap ({fmtEur(timeline.worstGap)})
            {timeline.gapRangeStart ? ` from ${timeline.gapRangeStart}` : ''}
            {timeline.gapRangeEnd ? ` to ${timeline.gapRangeEnd}` : ''}
          </span>
        )}
      </div>

      <div className="flex items-stretch gap-2 overflow-x-auto pb-1">
        {timeline.points.map((pt) => (
          <div
            key={pt.id}
            className={`min-w-[165px] shrink-0 rounded-lg border p-2.5 text-xs ${
              pt.running < 0
                ? 'border-rose-300 dark:border-rose-800 bg-rose-50/40 dark:bg-rose-950/20'
                : 'border-slate-200 dark:border-slate-800 bg-slate-50/60 dark:bg-slate-800/40'
            }`}
          >
            <div className="flex items-center justify-between text-[10px] font-bold text-slate-500">
              <span>{pt.dt}</span>
              <span className="px-1.5 py-0.5 rounded bg-slate-200/70 dark:bg-slate-700 text-slate-700 dark:text-slate-200">
                {pt.relLabel}
              </span>
            </div>
            <p className="mt-1 font-bold text-slate-800 dark:text-slate-100 truncate" title={pt.title}>
              {pt.title}
            </p>
            <div className="mt-1 flex items-center justify-between">
              <span
                className={`inline-flex items-center gap-0.5 font-extrabold ${
                  pt.isOut ? 'text-rose-600 dark:text-rose-400' : 'text-emerald-600 dark:text-emerald-400'
                }`}
              >
                {pt.isOut ? <ArrowDownRight className="w-3.5 h-3.5" /> : <ArrowUpRight className="w-3.5 h-3.5" />}
                {pt.isOut ? '-' : '+'}
                {fmtEur(pt.amount)}
              </span>
              {pt.isSettled && <CheckCircle2 className="w-3.5 h-3.5 text-emerald-500" />}
            </div>
            <p className="mt-1 text-[10px] text-slate-500">
              Cum. Net:{' '}
              <strong className={pt.running < 0 ? 'text-rose-600' : 'text-slate-700 dark:text-slate-200'}>
                {fmtEur(pt.running)}
              </strong>
            </p>
          </div>
        ))}
      </div>
    </div>
  );
}
