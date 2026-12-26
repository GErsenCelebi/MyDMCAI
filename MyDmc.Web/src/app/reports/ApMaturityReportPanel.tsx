"use client";

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import { Download, Loader2, RefreshCw, AlertTriangle } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { DataTable, ColumnDef } from '@/components/common/DataTable';

const fmtEur = (n: number) => `€${Number(n || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

export default function ApMaturityReportPanel() {
  const [data, setData] = useState<any | null>(null);
  const [loading, setLoading] = useState(true);
  const [supplierType, setSupplierType] = useState('');
  const [onlyRisk, setOnlyRisk] = useState(false);

  const fetchReport = useCallback(async () => {
    setLoading(true);
    try {
      const qs = supplierType ? `?supplierType=${encodeURIComponent(supplierType)}` : '';
      const res = await fetch(`${getApiUrl()}/reports/ap-maturity${qs}`, {
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) setData(await res.json());
    } finally {
      setLoading(false);
    }
  }, [supplierType]);

  useEffect(() => {
    void fetchReport();
  }, [fetchReport]);

  const handleExport = async () => {
    const qs = supplierType ? `?supplierType=${encodeURIComponent(supplierType)}` : '';
    const res = await fetch(`${getApiUrl()}/reports/ap-maturity/export${qs}`, {
      headers: getAuthHeaders(),
    });
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'UNO_ERP_R2_AP_Maturity.xlsx';
    a.click();
    URL.revokeObjectURL(url);
  };

  const rows = (data?.rows || []).filter((r: any) => (onlyRisk ? r.prepaymentDepartureRisk : true));

  const columns: ColumnDef<any>[] = [
    { key: 'supplierName', header: 'Supplier', sortable: true, format: 'text' },
    { key: 'supplierType', header: 'Type', sortable: true, format: 'text' },
    {
      key: 'tourCode',
      header: 'Tour',
      sortable: true,
      render: (r) =>
        r.tourId ? (
          <Link href={`/tours/${r.tourId}`} className="font-bold text-blue-600 hover:underline">
            {r.tourCode || `Tour #${r.tourId}`}
          </Link>
        ) : (
          <span>—</span>
        ),
    },
    { key: 'title', header: 'Obligation', sortable: true, format: 'text' },
    { key: 'dueDate', header: 'Due Date', sortable: true, format: 'date' },
    { key: 'maturityBucket', header: 'Bucket', sortable: true, format: 'text' },
    { key: 'openPayableEur', header: 'Open AP', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'prepaymentDepartureRisk',
      header: 'Departure Risk',
      sortable: true,
      render: (r) =>
        r.prepaymentDepartureRisk ? (
          <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-rose-100 text-rose-700 text-[11px] font-bold">
            <AlertTriangle className="w-3 h-3" /> &lt;14d Departure
          </span>
        ) : (
          <span className="px-2 py-0.5 rounded-full bg-slate-100 text-slate-600 text-[11px] font-bold">{r.ragStatus}</span>
        ),
    },
  ];

  return (
    <div data-testid="report-panel-ap-maturity" className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3 bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 text-xs">
        <div className="flex flex-wrap items-center gap-3">
          <select
            value={supplierType}
            onChange={(e) => setSupplierType(e.target.value)}
            className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
          >
            <option value="">All Supplier Types</option>
            <option value="Hotel">Hotel</option>
            <option value="Transport">Transport</option>
            <option value="Guide">Guide</option>
            <option value="Vendor">Vendor</option>
          </select>
          <label className="flex items-center gap-1.5 font-semibold cursor-pointer">
            <input type="checkbox" checked={onlyRisk} onChange={(e) => setOnlyRisk(e.target.checked)} />
            Only Prepayment &lt;14d Departure Risks
          </label>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void fetchReport()} className="px-3 py-1.5 rounded-lg border border-slate-200 font-semibold flex items-center gap-1">
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} /> Refresh
          </button>
          <button
            type="button"
            data-testid="export-ap-maturity-xlsx-btn"
            onClick={handleExport}
            className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white font-bold flex items-center gap-1 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>
        </div>
      </div>

      {data && (
        <div className="grid grid-cols-2 md:grid-cols-6 gap-2.5 text-xs">
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Total Open AP</span>
            <p className="text-base font-extrabold text-slate-900 dark:text-white mt-0.5">{fmtEur(data.totalOpenApEur)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-rose-200 dark:border-rose-800">
            <span className="text-[10px] font-bold uppercase text-rose-500">Overdue AP</span>
            <p className="text-base font-extrabold text-rose-700 mt-0.5">{fmtEur(data.overdue)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Due 0–7d</span>
            <p className="text-base font-extrabold text-amber-600 mt-0.5">{fmtEur(data.dueNext7d)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Due 8–14d</span>
            <p className="text-base font-extrabold text-blue-600 mt-0.5">{fmtEur(data.due8To14d)}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-slate-200 dark:border-slate-800">
            <span className="text-[10px] font-bold uppercase text-slate-400">Due 15–30d / 31d+</span>
            <p className="text-base font-extrabold text-slate-700 dark:text-slate-200 mt-0.5">{fmtEur((data.due15To30d || 0) + (data.due31Plus || 0))}</p>
          </div>
          <div className="bg-white dark:bg-slate-900 p-3 rounded-xl border border-rose-200 dark:border-rose-800">
            <span className="text-[10px] font-bold uppercase text-rose-500">&lt;14d Risks</span>
            <p className="text-base font-extrabold text-rose-700 mt-0.5">{data.departureRiskCount} obligations</p>
          </div>
        </div>
      )}

      {loading && !data ? (
        <div className="py-10 flex justify-center">
          <Loader2 className="w-6 h-6 animate-spin text-blue-600" />
        </div>
      ) : (
        <DataTable<any>
          testId="r2-ap-maturity-table"
          data={rows}
          columns={columns}
          compact
          searchPlaceholder="Search supplier, tour code, obligation..."
          exportFileName="r2_ap_maturity"
          emptyTitle="No open supplier payables"
          emptyDescription="All scheduled supplier AP milestones are settled."
        />
      )}
    </div>
  );
}
