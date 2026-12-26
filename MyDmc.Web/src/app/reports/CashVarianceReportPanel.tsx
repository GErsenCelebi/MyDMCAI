"use client";

import React, { useCallback, useEffect, useState } from 'react';
import { Download, Loader2, RefreshCw } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { DataTable, ColumnDef } from '@/components/common/DataTable';

const fmtEur = (n: number) => `${n < 0 ? '-' : ''}€${Math.abs(Number(n || 0)).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function CashVarianceReportPanel() {
  const [data, setData] = useState<any | null>(null);
  const [loading, setLoading] = useState(true);

  const fetchReport = useCallback(async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/reports/cash-variance`, {
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) setData(await res.json());
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void fetchReport();
  }, [fetchReport]);

  const handleExport = async () => {
    const res = await fetch(`${getApiUrl()}/reports/cash-variance/export`, {
      headers: getAuthHeaders(),
    });
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'UNO_ERP_R3_Cash_Variance.xlsx';
    a.click();
    URL.revokeObjectURL(url);
  };

  const columns: ColumnDef<any>[] = [
    { key: 'direction', header: 'Flow', sortable: true, format: 'text' },
    { key: 'tourCode', header: 'Tour', sortable: true, format: 'text' },
    { key: 'counterparty', header: 'Counterparty', sortable: true, format: 'text' },
    { key: 'title', header: 'Milestone', sortable: true, format: 'text' },
    { key: 'plannedDate', header: 'Planned Date', sortable: true, format: 'date' },
    {
      key: 'timingVarianceDays',
      header: 'Timing Drift',
      sortable: true,
      align: 'right',
      render: (r) => (
        <span className={`font-bold ${r.timingVarianceDays > 7 ? 'text-rose-600' : 'text-slate-700 dark:text-slate-200'}`}>
          {r.timingVarianceDays > 0 ? `+${r.timingVarianceDays}d` : `${r.timingVarianceDays}d`}
        </span>
      ),
    },
    { key: 'plannedAmountEur', header: 'Planned', sortable: true, format: 'currency', align: 'right' },
    { key: 'actualSettledEur', header: 'Actual', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'amountVarianceEur',
      header: 'Variance',
      sortable: true,
      align: 'right',
      render: (r) => (
        <span className={`font-bold tabular-nums ${r.amountVarianceEur < 0 ? 'text-rose-600' : 'text-emerald-600'}`}>
          {r.amountVarianceEur >= 0 ? '+' : ''}
          {fmtEur(r.amountVarianceEur)} ({r.amountVariancePct}%)
        </span>
      ),
    },
    {
      key: 'ragStatus',
      header: 'RAG',
      sortable: true,
      render: (r) => (
        <span
          className={`px-2 py-0.5 rounded-full text-[11px] font-bold ${
            r.ragStatus === 'Red'
              ? 'bg-rose-100 text-rose-700'
              : r.ragStatus === 'Amber'
              ? 'bg-amber-100 text-amber-700'
              : 'bg-emerald-100 text-emerald-700'
          }`}
        >
          {r.ragStatus}
        </span>
      ),
    },
  ];

  return (
    <div data-testid="report-panel-cash-variance" className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3 bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 text-xs">
        <span className="font-bold text-slate-700 dark:text-slate-200">
          R3: Planned vs. Actual Cash Timing &amp; Amount Variance
        </span>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void fetchReport()} className="px-3 py-1.5 rounded-lg border border-slate-200 font-semibold flex items-center gap-1">
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} /> Refresh
          </button>
          <button
            type="button"
            data-testid="export-cash-variance-xlsx-btn"
            onClick={handleExport}
            className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white font-bold flex items-center gap-1 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>
        </div>
      </div>

      {data && (
        <div className="grid grid-cols-2 md:grid-cols-4 gap-3 text-xs">
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Planned Total</span>
            <p className="text-base font-extrabold text-slate-900 dark:text-white mt-0.5">{fmtEur(data.totalPlannedEur)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Actual Settled</span>
            <p className="text-base font-extrabold text-emerald-600 mt-0.5">{fmtEur(data.totalActualSettledEur)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Net Amount Variance</span>
            <p className="text-base font-extrabold text-blue-600 mt-0.5">{fmtEur(data.totalAmountVarianceEur)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Avg Timing Drift</span>
            <p className="text-base font-extrabold text-amber-600 mt-0.5">{data.avgTimingVarianceDays} days</p>
          </div>
        </div>
      )}

      {loading && !data ? (
        <div className="py-10 flex justify-center">
          <Loader2 className="w-6 h-6 animate-spin text-blue-600" />
        </div>
      ) : (
        <DataTable<any>
          testId="r3-cash-variance-table"
          data={data?.rows || []}
          columns={columns}
          compact
          searchPlaceholder="Search milestone, tour, counterparty..."
          exportFileName="r3_cash_variance"
          emptyTitle="No settled or scheduled milestones to compare"
          emptyDescription="Generate AR/AP payment plans and record settlements to track cash variance."
        />
      )}
    </div>
  );
}
