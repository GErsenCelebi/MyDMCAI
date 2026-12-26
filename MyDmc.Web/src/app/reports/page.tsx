"use client";

import React, { useState } from 'react';
import { BarChart3, Clock, ShieldCheck, Wallet, Building2, Scale, Landmark, Layers, CalendarDays, TrendingUp, SlidersHorizontal } from 'lucide-react';
import { withAuth } from '@/context/AuthContext';
import UserHoursReportPanel from './UserHoursReportPanel';
import ArAgingReportPanel from './ArAgingReportPanel';
import ApMaturityReportPanel from './ApMaturityReportPanel';
import CashVarianceReportPanel from './CashVarianceReportPanel';
import TreasuryLedgerReportPanel from './TreasuryLedgerReportPanel';
import CorporateCashFlowReportPanel from './CorporateCashFlowReportPanel';
import LiquidityCalendarReportPanel from './LiquidityCalendarReportPanel';
import RollingForecastRadarPanel from './RollingForecastRadarPanel';
import WhatIfScenarioStudioPanel from './WhatIfScenarioStudioPanel';

type ReportTabKey = 'user-hours' | 'ar-aging' | 'ap-maturity' | 'cash-variance' | 'treasury-ledger' | 'corporate-cashflow' | 'liquidity-calendar' | 'rolling-forecast' | 'what-if';

function ReportsHubPage() {
  const [activeReport, setActiveReport] = useState<ReportTabKey>('user-hours');

  return (
    <div className="p-3 sm:p-6 max-w-[1600px] w-full mx-auto space-y-4">
      {/* Reports Hub Header */}
      <div className="bg-gradient-to-r from-slate-900 via-indigo-950 to-slate-900 text-white rounded-2xl p-4 sm:p-5 border border-slate-800 shadow-sm flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div>
          <div className="flex items-center gap-2.5">
            <div className="p-2 rounded-xl bg-blue-500/20 border border-blue-400/30">
              <BarChart3 className="w-5 h-5 text-cyan-400" />
            </div>
            <div>
              <h1 className="text-base sm:text-lg font-extrabold tracking-tight flex items-center gap-2">
                Reports &amp; Analytics Hub
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold uppercase tracking-wider bg-purple-500/25 border border-purple-400/40 text-purple-200 inline-flex items-center gap-1">
                  <ShieldCheck className="w-3 h-3" /> Admin, Manager &amp; Accountant
                </span>
              </h1>
              <p className="text-xs text-slate-300 mt-0.5">
                Operational intelligence, AR/AP sub-ledger cash schedules &amp; variance reporting
              </p>
            </div>
          </div>
        </div>

        {/* Modular Report Selector Pills */}
        <div className="flex items-center gap-2 flex-wrap">
          <button
            type="button"
            data-testid="report-tab-user-hours"
            onClick={() => setActiveReport('user-hours')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'user-hours'
                ? 'bg-cyan-500 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Clock className="w-3.5 h-3.5" />
            <span>User Application Hours</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-ar-aging"
            onClick={() => setActiveReport('ar-aging')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'ar-aging'
                ? 'bg-emerald-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Wallet className="w-3.5 h-3.5" />
            <span>Customer AR &amp; Aging (R1)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-ap-maturity"
            onClick={() => setActiveReport('ap-maturity')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'ap-maturity'
                ? 'bg-indigo-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Building2 className="w-3.5 h-3.5" />
            <span>Supplier AP Maturity (R2)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-cash-variance"
            onClick={() => setActiveReport('cash-variance')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'cash-variance'
                ? 'bg-amber-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Scale className="w-3.5 h-3.5" />
            <span>Cash Variance (R3)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-treasury-ledger"
            onClick={() => setActiveReport('treasury-ledger')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'treasury-ledger'
                ? 'bg-teal-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Landmark className="w-3.5 h-3.5" />
            <span>Treasury Position (R4)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-corporate-cashflow"
            onClick={() => setActiveReport('corporate-cashflow')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'corporate-cashflow'
                ? 'bg-purple-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <Layers className="w-3.5 h-3.5" />
            <span>Corporate OPEX (R5)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-liquidity-calendar"
            onClick={() => setActiveReport('liquidity-calendar')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'liquidity-calendar'
                ? 'bg-sky-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <CalendarDays className="w-3.5 h-3.5" />
            <span>Liquidity Calendar (R6)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-rolling-forecast"
            onClick={() => setActiveReport('rolling-forecast')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'rolling-forecast'
                ? 'bg-rose-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <TrendingUp className="w-3.5 h-3.5" />
            <span>Forecast &amp; Radar (R7)</span>
          </button>

          <button
            type="button"
            data-testid="report-tab-what-if"
            onClick={() => setActiveReport('what-if')}
            className={`px-3 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer ${
              activeReport === 'what-if'
                ? 'bg-fuchsia-400 text-slate-950 shadow-md'
                : 'bg-white/10 text-slate-200 hover:bg-white/20'
            }`}
          >
            <SlidersHorizontal className="w-3.5 h-3.5" />
            <span>What-If Simulator (R8)</span>
          </button>
        </div>
      </div>

      {/* Active Report Panel */}
      {activeReport === 'user-hours' && <UserHoursReportPanel />}
      {activeReport === 'ar-aging' && <ArAgingReportPanel />}
      {activeReport === 'ap-maturity' && <ApMaturityReportPanel />}
      {activeReport === 'cash-variance' && <CashVarianceReportPanel />}
      {activeReport === 'treasury-ledger' && <TreasuryLedgerReportPanel />}
      {activeReport === 'corporate-cashflow' && <CorporateCashFlowReportPanel />}
      {activeReport === 'liquidity-calendar' && <LiquidityCalendarReportPanel />}
      {activeReport === 'rolling-forecast' && <RollingForecastRadarPanel />}
      {activeReport === 'what-if' && <WhatIfScenarioStudioPanel />}
    </div>
  );
}

export default withAuth(ReportsHubPage, { roles: ['Administrator', 'Manager', 'Accountant'] });
