"use client";

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import { Download, Loader2, RefreshCw, AlertTriangle } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { DataTable, ColumnDef } from '@/components/common/DataTable';

const fmtEur = (n: number) => `€${Number(n || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function ArAgingReportPanel() {
  const [data, setData] = useState<any | null>(null);
  const [loading, setLoading] = useState(true);
  const [asOf, setAsOf] = useState(() => new Date().toISOString().slice(0, 10));
  const [bucketFilter, setBucketFilter] = useState<string>('ALL');

  const fetchReport = useCallback(async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/reports/ar-aging?asOf=${asOf}`, {
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) setData(await res.json());
    } finally {
      setLoading(false);
    }
  }, [asOf]);

  useEffect(() => {
    void fetchReport();
  }, [fetchReport]);

  const handleExport = async () => {
    const res = await fetch(`${getApiUrl()}/reports/ar-aging/export?asOf=${asOf}`, {
      headers: getAuthHeaders(),
    });
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `UNO_ERP_R1_AR_Aging_${asOf}.xlsx`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const rows = (data?.rows || []).filter((r: any) =>
    bucketFilter === 'ALL' ? true : r.agingBucket === bucketFilter
  );

  const columns: ColumnDef<any>[] = [
    { key: 'clientName', header: 'Agency / Client', sortable: true, format: 'text' },
    {
      key: 'tourCode',
      header: 'Tour / Project',
      sortable: true,
      render: (r) =>
        r.tourId && r.projectId ? (
          <Link href={`/projects/${r.projectId}/tours/${r.tourId}?tab=finance`} className="font-bold text-blue-600 hover:underline">
            {r.tourCode || `Tour #${r.tourId}`}
          </Link>
        ) : (
          <span>{r.projectCode || 'Umbrella'}</span>
        ),
    },
    { key: 'title', header: 'Installment', sortable: true, format: 'text' },
    { key: 'dueDate', header: 'Due Date', sortable: true, format: 'date' },
    { key: 'daysOverdue', header: 'Days Overdue', sortable: true, align: 'right' },
    { key: 'agingBucket', header: 'Bucket', sortable: true, format: 'text' },
    { key: 'openBalanceEur', header: 'Open Balance', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'ragStatus',
      header: 'Status',
      sortable: true,
      render: (r) => (
        <span
          className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-bold ${
            r.ragStatus === 'Red'
              ? 'bg-rose-100 text-rose-700'
              : r.ragStatus === 'Amber'
              ? 'bg-amber-100 text-amber-700'
              : 'bg-emerald-100 text-emerald-700'
          }`}
        >
          {r.creditLimitExceeded && <AlertTriangle className="w-3 h-3" />}
          {r.ragStatus}
          {r.creditLimitExceeded ? ' · Limit' : ''}
        </span>
      ),
    },
  ];

  return (
    <div data-testid="report-panel-ar-aging" className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3 bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800">
        <div className="flex flex-wrap items-center gap-3 text-xs">
          <label className="font-bold text-slate-600 dark:text-slate-300">
            As-Of Date:{' '}
            <input
              type="date"
              value={asOf}
              onChange={(e) => setAsOf(e.target.value)}
              className="ml-1 px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
            />
          </label>
          <select
            value={bucketFilter}
            onChange={(e) => setBucketFilter(e.target.value)}
            className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
          >
            <option value="ALL">All Aging Buckets</option>
            <option value="Current (Not Due)">Current (Not Due)</option>
            <option value="1–15d">1–15d</option>
            <option value="16–30d">16–30d</option>
            <option value="31–60d">31–60d</option>
            <option value="61–90d">61–90d</option>
            <option value="90d+ Overdue">90d+ Overdue</option>
          </select>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void fetchReport()} className="px-3 py-1.5 rounded-lg border border-slate-200 text-xs font-semibold flex items-center gap-1">
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} /> Refresh
          </button>
          <button
            type="button"
            data-testid="export-ar-aging-xlsx-btn"
            onClick={handleExport}
            className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>
        </div>
      </div>

      {data && (
        <div className="grid grid-cols-2 md:grid-cols-6 gap-2.5 text-xs">
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Total Open AR</span>
            <p className="text-base font-extrabold text-slate-900 dark:text-white mt-0.5">{fmtEur(data.totalOpenArEur)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Current</span>
            <p className="text-base font-extrabold text-emerald-600 mt-0.5">{fmtEur(data.currentNotDue)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">1–15d</span>
            <p className="text-base font-extrabold text-amber-600 mt-0.5">{fmtEur(data.bucket1To15d)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">16–30d</span>
            <p className="text-base font-extrabold text-orange-600 mt-0.5">{fmtEur(data.bucket16To30d)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">31–90d</span>
            <p className="text-base font-extrabold text-rose-600 mt-0.5">{fmtEur((data.bucket31To60d || 0) + (data.bucket61To90d || 0))}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-rose-200 dark:border-rose-800">
            <span className="text-[10px] font-bold uppercase text-rose-500">90d+ / Limits Breached</span>
            <p className="text-base font-extrabold text-rose-700 mt-0.5">
              {fmtEur(data.bucket90Plus)} · {data.exceededCreditLimitClientsCount}
            </p>
          </div>
        </div>
      )}

      {loading && !data ? (
        <div className="py-10 flex justify-center">
          <Loader2 className="w-6 h-6 animate-spin text-blue-600" />
        </div>
      ) : (
        <DataTable<any>
          testId="r1-ar-aging-table"
          data={rows}
          columns={columns}
          compact
          searchPlaceholder="Search agency, tour code, milestone..."
          exportFileName={`r1_ar_aging_${asOf}`}
          emptyTitle="No open customer AR receivables"
          emptyDescription="All scheduled AR installments are settled."
        />
      )}
    </div>
  );
}
