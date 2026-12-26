"use client";

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import {
  DollarSign,
  Wallet,
  Building2,
  PiggyBank,
  TrendingUp,
  Scale,
  AlertTriangle,
  Plus,
  ArrowRightLeft,
  Loader2,
  RefreshCw,
} from 'lucide-react';
import {
  ResponsiveContainer,
  ComposedChart,
  Bar,
  Line,
  XAxis,
  YAxis,
  Tooltip,
  CartesianGrid,
  Legend,
} from 'recharts';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { DataTable, ColumnDef } from '@/components/common/DataTable';
import MasterDepositPoolModal from '@/components/projects/MasterDepositPoolModal';

export interface ProjectFinanceCockpitTabProps {
  projectId: number;
}

const fmtEur = (n: number) =>
  `${n < 0 ? '-' : ''}€${Math.abs(Number(n || 0)).toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;

export default function ProjectFinanceCockpitTab({ projectId }: ProjectFinanceCockpitTabProps) {
  const [summary, setSummary] = useState<any | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [poolModalMode, setPoolModalMode] = useState<'record' | 'drawdown' | null>(null);

  const loadSummary = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/projects/${projectId}/finance-summary`, {
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      setSummary(await res.json());
    } catch (e: any) {
      setError(e?.message || 'Unable to load project finance summary.');
    } finally {
      setLoading(false);
    }
  }, [projectId]);

  useEffect(() => {
    void loadSummary();
  }, [loadSummary]);

  const tourColumns: ColumnDef<any>[] = [
    {
      key: 'tourCode',
      header: 'Tour',
      sortable: true,
      render: (row) => (
        <Link
          href={`/projects/${projectId}/tours/${row.tourId}?tab=finance`}
          className="font-bold text-blue-600 dark:text-cyan-400 hover:underline"
        >
          {row.tourCode}
        </Link>
      ),
    },
    { key: 'destination', header: 'Destination', sortable: true, format: 'text' },
    { key: 'arrivalDate', header: 'Arrival', sortable: true, format: 'date' },
    { key: 'contractedRevenue', header: 'Contracted Rev', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'arCollected',
      header: 'AR Cash Collected',
      sortable: true,
      align: 'right',
      render: (row) => (
        <div className="text-right tabular-nums">
          <span className="font-bold text-emerald-600 dark:text-emerald-400">{fmtEur(row.arCollected)}</span>
          <span className="block text-[10px] text-slate-400">{row.arCollectedPct}%</span>
        </div>
      ),
    },
    { key: 'directCosts', header: 'Direct Cost', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'apPaid',
      header: 'AP Cash Paid',
      sortable: true,
      align: 'right',
      render: (row) => (
        <div className="text-right tabular-nums">
          <span className="font-bold text-indigo-600 dark:text-indigo-400">{fmtEur(row.apPaid)}</span>
          <span className="block text-[10px] text-slate-400">{row.apPaidPct}%</span>
        </div>
      ),
    },
    { key: 'grossProfit', header: 'Accrual GP', sortable: true, format: 'currency', align: 'right' },
    {
      key: 'netCashFlowToday',
      header: 'Net Cash',
      sortable: true,
      align: 'right',
      render: (row) => (
        <span
          className={`font-extrabold tabular-nums ${
            row.netCashFlowToday >= 0 ? 'text-emerald-600 dark:text-emerald-400' : 'text-rose-600 dark:text-rose-400'
          }`}
        >
          {row.netCashFlowToday >= 0 ? '+' : ''}
          {fmtEur(row.netCashFlowToday)}
        </span>
      ),
    },
  ];

  if (loading && !summary) {
    return (
      <div className="p-8 flex items-center justify-center gap-2 text-xs text-slate-500">
        <Loader2 className="w-5 h-5 animate-spin text-blue-600" />
        <span>Loading Project Accrual &amp; Cash Cockpit...</span>
      </div>
    );
  }

  if (error && !summary) {
    return (
      <div className="p-6 max-w-4xl mx-auto">
        <div className="p-4 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold">
          {error}
        </div>
      </div>
    );
  }

  if (!summary) return null;

  const cards = [
    { label: 'Contract Target Budget', value: fmtEur(summary.approxBudget), sub: 'Project target', icon: DollarSign, tone: 'blue' },
    { label: 'Contracted Tour Revenue', value: fmtEur(summary.contractedGrossRevenue), sub: `${summary.tours?.length || 0} active tours`, icon: TrendingUp, tone: 'sky' },
    { label: 'Client Cash Collected (AR)', value: fmtEur(summary.totalArCollected), sub: 'Collected incl. pool', icon: Wallet, tone: 'emerald' },
    { label: 'Master Agency Deposit Pool', value: fmtEur(summary.unallocatedMasterDepositPool), sub: `Allocated: ${fmtEur(summary.allocatedMasterDepositPool)}`, icon: PiggyBank, tone: 'violet' },
    { label: 'Contracted Supplier Cost (AP)', value: fmtEur(summary.contractedDirectCosts), sub: 'Booked supplier costs', icon: Building2, tone: 'amber' },
    { label: 'Supplier Cash Paid (AP)', value: fmtEur(summary.totalApPaid), sub: 'Actual outflows settled', icon: Building2, tone: 'indigo' },
    { label: 'Projected Accrual Profit', value: fmtEur(summary.projectedGrossProfit), sub: `Margin ${summary.projectedMarginPct}%`, icon: Scale, tone: 'teal' },
    {
      label: 'Realized Net Cash Balance',
      value: fmtEur(summary.netCashPosition),
      sub: summary.peakWorkingCapitalDeficitEur < 0 ? `Peak Dip: ${fmtEur(summary.peakWorkingCapitalDeficitEur)}` : 'Peak Working Capital >= €0',
      icon: TrendingUp,
      tone: summary.netCashPosition >= 0 ? 'emerald' : 'rose',
    },
  ];

  return (
    <div data-testid="project-finance-cockpit" className="p-4 space-y-4 max-w-7xl mx-auto">
      {/* Action Header */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-sm font-extrabold text-slate-800 dark:text-white">
            Project Accrual + Cash Finance Cockpit ({summary.projectCode})
          </h2>
          <p className="text-[11px] text-slate-500">
            Client: {summary.clientName} · Single-fetch real-time tour ledger &amp; umbrella deposit reconciliation
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            data-testid="record-master-deposit-btn"
            onClick={() => setPoolModalMode('record')}
            className="px-3 py-1.5 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1 cursor-pointer shadow-2xs"
          >
            <Plus className="w-3.5 h-3.5" /> Record Master Deposit
          </button>
          <button
            type="button"
            data-testid="allocate-pool-to-tour-btn"
            onClick={() => setPoolModalMode('drawdown')}
            className="px-3 py-1.5 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-xs font-bold flex items-center gap-1 cursor-pointer shadow-2xs"
          >
            <ArrowRightLeft className="w-3.5 h-3.5" /> Allocate Pool to Tour
          </button>
          <button
            type="button"
            onClick={() => void loadSummary()}
            className="p-1.5 rounded-xl border border-slate-200 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800"
            title="Refresh"
          >
            <RefreshCw className={`w-4 h-4 text-slate-500 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* 8-Card Accrual + Cash Grid */}
      <div data-testid="project-finance-8cards" className="grid grid-cols-2 md:grid-cols-4 gap-3">
        {cards.map((c) => {
          const Icon = c.icon;
          return (
            <div
              key={c.label}
              className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-3 shadow-2xs"
            >
              <div className="flex items-center justify-between text-[10px] font-bold uppercase tracking-wider text-slate-500">
                <span className="truncate">{c.label}</span>
                <Icon className="w-3.5 h-3.5 text-blue-600 dark:text-cyan-400 shrink-0" />
              </div>
              <div className="mt-1 text-base sm:text-lg font-extrabold text-slate-900 dark:text-white tabular-nums">
                {c.value}
              </div>
              <p className="mt-0.5 text-[10px] text-slate-500 truncate">{c.sub}</p>
            </div>
          );
        })}
      </div>

      {summary.peakWorkingCapitalDeficitEur < 0 && (
        <div className="px-3.5 py-2 rounded-xl bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 flex items-center gap-2 text-xs font-bold text-rose-700 dark:text-rose-300">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          Peak Projected Working-Capital Deficit: {fmtEur(summary.peakWorkingCapitalDeficitEur)}
          {summary.peakDeficitDate ? ` around ${String(summary.peakDeficitDate).slice(0, 10)}` : ''}
        </div>
      )}

      {/* Expected vs Actual Cash Curve */}
      {Array.isArray(summary.cashCurve) && summary.cashCurve.length > 0 && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-4">
          <h3 className="text-xs font-bold uppercase tracking-wider text-slate-700 dark:text-slate-200 mb-3">
            Project Cumulative Cash Curve (Expected Inflow / Outflow &amp; Net Cash)
          </h3>
          <div className="h-60 w-full">
            <ResponsiveContainer width="100%" height="100%">
              <ComposedChart data={summary.cashCurve}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
                <XAxis dataKey="periodKey" tick={{ fontSize: 11 }} />
                <YAxis tick={{ fontSize: 11 }} />
                <Tooltip />
                <Legend wrapperStyle={{ fontSize: 11 }} />
                <Bar dataKey="expectedInflow" name="Expected AR Inflow" fill="#10b981" radius={[4, 4, 0, 0]} />
                <Bar dataKey="expectedOutflow" name="Expected AP Outflow" fill="#f43f5e" radius={[4, 4, 0, 0]} />
                <Line type="monotone" dataKey="cumulativeNetCash" name="Cumulative Net Cash" stroke="#2563eb" strokeWidth={2.5} dot={{ r: 3 }} />
              </ComposedChart>
            </ResponsiveContainer>
          </div>
        </div>
      )}

      {/* Tour Breakdown Table */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl p-4">
        <h3 className="text-xs font-bold uppercase tracking-wider text-slate-700 dark:text-slate-200 mb-2">
          Per-Tour Accrual &amp; Cash Performance ({summary.tours?.length || 0})
        </h3>
        <DataTable<any>
          testId="project-finance-tours-table"
          data={summary.tours || []}
          columns={tourColumns}
          compact
          searchPlaceholder="Filter tours..."
          exportFileName={`project_${summary.projectCode}_finance_summary`}
          emptyTitle="No active tours in this project yet"
          emptyDescription="Create or instantiate a tour from Itinerary to track AR/AP cash schedules."
        />
      </div>

      <MasterDepositPoolModal
        isOpen={poolModalMode !== null}
        onClose={() => setPoolModalMode(null)}
        projectId={projectId}
        initialMode={poolModalMode || 'record'}
        umbrellaDeposits={summary.umbrellaDeposits || []}
        childOpenArMilestones={summary.childOpenArMilestones || []}
        onCompleted={() => void loadSummary()}
      />
    </div>
  );
}
