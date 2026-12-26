"use client";

import React from 'react';
import {
  Wallet,
  TrendingUp,
  AlertTriangle,
  Banknote,
  Building2,
  Scale,
  Plus,
  RefreshCw,
} from 'lucide-react';

export interface TourCashflowSummaryDto {
  tourId: number;
  contractedGrossRevenue: number;
  scheduledArTotal: number;
  unscheduledArDelta: number;
  collectedArTotal: number;
  overdueArTotal: number;
  contractedSupplierCost: number;
  scheduledApTotal: number;
  paidApTotal: number;
  netTourCashPosition: number;
  milestones: any[];
}

export interface TourCashLiquidityStripProps {
  summary: TourCashflowSummaryDto | null;
  guideCashCollected?: number;
  accountingClosed?: boolean;
  rebalancing?: boolean;
  onRebalance?: () => void;
  onOpenPlanModal?: (dir: 'AR' | 'AP') => void;
}

const fmtEur = (n: number) => {
  const sign = n < 0 ? '-' : '';
  return `${sign}€${Math.abs(n || 0).toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;
};

export default function TourCashLiquidityStrip({
  summary,
  guideCashCollected = 0,
  accountingClosed = false,
  rebalancing = false,
  onRebalance,
  onOpenPlanModal,
}: TourCashLiquidityStripProps) {
  if (!summary) return null;

  const arPct =
    summary.contractedGrossRevenue > 0
      ? Math.min(100, Math.round((summary.collectedArTotal / summary.contractedGrossRevenue) * 100))
      : 0;
  const apPct =
    summary.contractedSupplierCost > 0
      ? Math.min(100, Math.round((summary.paidApTotal / summary.contractedSupplierCost) * 100))
      : 0;
  const isSelfFunded = summary.netTourCashPosition >= 0;
  const hasDelta = Math.abs(summary.unscheduledArDelta) > 0.01;

  return (
    <div data-testid="tour-cash-liquidity-strip" className="space-y-2.5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Scale className="w-4 h-4 text-blue-600 dark:text-cyan-400" />
          <h4 className="text-xs font-extrabold uppercase tracking-wider text-slate-700 dark:text-slate-200">
            Live Cash Liquidity Strip (AR / AP Realized Cash)
          </h4>
        </div>
        {onOpenPlanModal && (
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={accountingClosed}
              data-testid="open-ar-plan-modal-btn"
              onClick={() => onOpenPlanModal('AR')}
              title={accountingClosed ? 'Accounting Sealed' : 'Apply AR Payment Plan Template'}
              className="px-2.5 py-1 rounded-lg bg-emerald-600 hover:bg-emerald-700 disabled:opacity-45 text-white text-[11px] font-bold flex items-center gap-1 cursor-pointer shadow-2xs"
            >
              <Plus className="w-3.5 h-3.5" /> Apply Payment Plan Template
            </button>
            <button
              type="button"
              disabled={accountingClosed}
              data-testid="open-ap-plan-modal-btn"
              onClick={() => onOpenPlanModal('AP')}
              title={accountingClosed ? 'Accounting Sealed' : 'Schedule Supplier Payments from Services'}
              className="px-2.5 py-1 rounded-lg bg-indigo-600 hover:bg-indigo-700 disabled:opacity-45 text-white text-[11px] font-bold flex items-center gap-1 cursor-pointer shadow-2xs"
            >
              <Building2 className="w-3.5 h-3.5" /> Schedule Supplier Payments from Services
            </button>
          </div>
        )}
      </div>

      {/* Unscheduled AR Delta Drift Warning Banner */}
      {hasDelta && (
        <div
          data-testid="unscheduled-ar-delta-banner"
          className="px-3.5 py-2.5 rounded-xl bg-amber-50 dark:bg-amber-950/40 border border-amber-300 dark:border-amber-700 flex flex-wrap items-center justify-between gap-2"
        >
          <div className="flex items-center gap-2 text-xs font-semibold text-amber-900 dark:text-amber-200">
            <AlertTriangle className="w-4 h-4 text-amber-600 shrink-0" />
            <span>
              Unscheduled AR Delta:{' '}
              <strong>
                {summary.unscheduledArDelta >= 0 ? '+' : ''}
                {fmtEur(summary.unscheduledArDelta)}
              </strong>{' '}
              (Scheduled AR {fmtEur(summary.scheduledArTotal)} vs. Contracted{' '}
              {fmtEur(summary.contractedGrossRevenue)})
            </span>
          </div>
          {onRebalance && (
            <button
              type="button"
              disabled={accountingClosed || rebalancing}
              data-testid="rebalance-ar-delta-btn"
              onClick={onRebalance}
              className="px-3 py-1 rounded-lg bg-amber-600 hover:bg-amber-700 disabled:opacity-50 text-white text-[11px] font-bold flex items-center gap-1 cursor-pointer"
            >
              <RefreshCw className={`w-3 h-3 ${rebalancing ? 'animate-spin' : ''}`} />
              Rebalance Final Installment
            </button>
          )}
        </div>
      )}

      {/* 4 Live Cash KPI Cards */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
        {/* 1. Client Cash Collected */}
        <div className="bg-white dark:bg-slate-900 border border-emerald-200 dark:border-emerald-900/50 rounded-xl p-3 shadow-2xs">
          <div className="flex items-center justify-between text-[10px] font-bold uppercase tracking-wider text-slate-500">
            <span>Client Cash Collected (AR)</span>
            <Wallet className="w-3.5 h-3.5 text-emerald-600" />
          </div>
          <div className="mt-1 flex items-baseline justify-between gap-2">
            <span className="text-base font-extrabold text-emerald-700 dark:text-emerald-400">
              {fmtEur(summary.collectedArTotal)}
            </span>
            <span className="text-[11px] font-semibold text-slate-500">
              / {fmtEur(summary.contractedGrossRevenue)} ({arPct}%)
            </span>
          </div>
          <div className="mt-1.5 w-full h-1.5 bg-slate-100 dark:bg-slate-800 rounded-full overflow-hidden">
            <div className="h-full bg-emerald-500 rounded-full" style={{ width: `${arPct}%` }} />
          </div>
          {summary.overdueArTotal > 0 && (
            <p className="mt-1 text-[10px] font-bold text-rose-600 dark:text-rose-400">
              Overdue: {fmtEur(summary.overdueArTotal)}
            </p>
          )}
        </div>

        {/* 2. Supplier Cash Paid */}
        <div className="bg-white dark:bg-slate-900 border border-indigo-200 dark:border-indigo-900/50 rounded-xl p-3 shadow-2xs">
          <div className="flex items-center justify-between text-[10px] font-bold uppercase tracking-wider text-slate-500">
            <span>Supplier Cash Paid (AP)</span>
            <Building2 className="w-3.5 h-3.5 text-indigo-600" />
          </div>
          <div className="mt-1 flex items-baseline justify-between gap-2">
            <span className="text-base font-extrabold text-indigo-700 dark:text-indigo-400">
              {fmtEur(summary.paidApTotal)}
            </span>
            <span className="text-[11px] font-semibold text-slate-500">
              / {fmtEur(summary.contractedSupplierCost)} ({apPct}%)
            </span>
          </div>
          <div className="mt-1.5 w-full h-1.5 bg-slate-100 dark:bg-slate-800 rounded-full overflow-hidden">
            <div className="h-full bg-indigo-500 rounded-full" style={{ width: `${apPct}%` }} />
          </div>
          <p className="mt-1 text-[10px] text-slate-500">
            Scheduled AP: {fmtEur(summary.scheduledApTotal)}
          </p>
        </div>

        {/* 3. Tour Net Cash Position */}
        <div
          className={`border rounded-xl p-3 shadow-2xs ${
            isSelfFunded
              ? 'bg-emerald-50/70 dark:bg-emerald-950/30 border-emerald-200 dark:border-emerald-800'
              : 'bg-rose-50/70 dark:bg-rose-950/30 border-rose-200 dark:border-rose-800'
          }`}
        >
          <div className="flex items-center justify-between text-[10px] font-bold uppercase tracking-wider text-slate-500">
            <span>Tour Net Cash Position Today</span>
            <TrendingUp className={`w-3.5 h-3.5 ${isSelfFunded ? 'text-emerald-600' : 'text-rose-600'}`} />
          </div>
          <div className="mt-1 flex items-center justify-between gap-2">
            <span
              data-testid="tour-net-cash-position"
              className={`text-base font-extrabold ${
                isSelfFunded ? 'text-emerald-700 dark:text-emerald-300' : 'text-rose-700 dark:text-rose-300'
              }`}
            >
              {summary.netTourCashPosition >= 0 ? '+' : ''}
              {fmtEur(summary.netTourCashPosition)}
            </span>
            <span
              className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                isSelfFunded
                  ? 'bg-emerald-100 text-emerald-800 dark:bg-emerald-900 dark:text-emerald-200'
                  : 'bg-rose-100 text-rose-800 dark:bg-rose-900 dark:text-rose-200'
              }`}
            >
              {isSelfFunded ? 'Self-Funded' : 'Out-of-Pocket'}
            </span>
          </div>
          <p className="mt-1.5 text-[10px] text-slate-500">
            Collected AR minus Paid AP to date
          </p>
        </div>

        {/* 4. Guide Physical Cash Custody */}
        <div className="bg-white dark:bg-slate-900 border border-amber-200 dark:border-amber-900/50 rounded-xl p-3 shadow-2xs">
          <div className="flex items-center justify-between text-[10px] font-bold uppercase tracking-wider text-slate-500">
            <span>Guide Physical Cash Custody</span>
            <Banknote className="w-3.5 h-3.5 text-amber-600" />
          </div>
          <div className="mt-1 text-base font-extrabold text-amber-700 dark:text-amber-400">
            {fmtEur(guideCashCollected)}
          </div>
          <p className="mt-1.5 text-[10px] text-slate-500">
            Excursion Cash EUR collected on tour
          </p>
        </div>
      </div>
    </div>
  );
}
