"use client";

import React, { useEffect, useState, useCallback } from 'react';
import {
  Clock,
  Users,
  Activity,
  FileSpreadsheet,
  Search,
  ChevronDown,
  ChevronRight,
  Maximize2,
  Minimize2,
  RefreshCw,
  Monitor,
  Smartphone,
  Tablet,
  Layers,
  CalendarDays,
  ShieldCheck,
  Info,
  AlertTriangle,
  History,
} from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';

const API = getApiUrl();

export interface UserRouteUsage {
  routePath: string;
  moduleName: string;
  activeMinutes: number;
  activeHours: number;
}

export interface UserModuleUsage {
  moduleName: string;
  activeMinutes: number;
  activeHours: number;
  sharePct: number;
  routes?: UserRouteUsage[];
}

export interface UserSessionSlice {
  sessionKey: string;
  startedAtUtc: string;
  lastActiveAtUtc: string;
  endedAtUtc?: string | null;
  durationMinutes: number;
  activeMinutes: number;
  deviceType: string;
  primaryModule: string;
  lastPath: string;
}

export interface UserDailyUsage {
  date: string;
  activeMinutes: number;
  activeHours: number;
  sessionSpanMinutes: number;
  sessionSpanHours: number;
  firstSeenUtc?: string | null;
  lastSeenUtc?: string | null;
  sessionCount: number;
  auditActionCount: number;
  primaryModule: string;
  modules: UserModuleUsage[];
  routes: UserRouteUsage[];
  sessions: UserSessionSlice[];
}

export interface UserHoursRow {
  userId?: number | null;
  userEmail: string;
  userName: string;
  userRole: string;
  activeMinutes: number;
  activeHours: number;
  sessionSpanMinutes: number;
  sessionSpanHours: number;
  activeDays: number;
  sessionCount: number;
  auditActionCount: number;
  primaryModule: string;
  lastSeenUtc?: string | null;
  devicesUsed: string[];
  modules: UserModuleUsage[];
  days: UserDailyUsage[];
}

export interface UserHoursReport {
  fromDate: string;
  toDate: string;
  timezone: string;
  idleTimeoutMinutes: number;
  generatedAtUtc: string;
  summary: {
    totalActiveMinutes: number;
    totalActiveHours: number;
    totalSessionSpanMinutes: number;
    totalSessionSpanHours: number;
    totalSessions: number;
    totalAuditActions: number;
    activeUsersCount: number;
    totalUsersCount: number;
    averageDailyActiveHours: number;
    topModule: string;
    moduleTotals: UserModuleUsage[];
  };
  users: UserHoursRow[];
}

const MODULE_COLORS = [
  'bg-blue-500',
  'bg-emerald-500',
  'bg-violet-500',
  'bg-amber-500',
  'bg-rose-500',
  'bg-cyan-500',
  'bg-indigo-500',
  'bg-teal-500',
];

function toDateInputString(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

function formatHoursAndMins(totalMinutes: number): string {
  const hrs = Math.floor(totalMinutes / 60);
  const mins = totalMinutes % 60;
  if (hrs === 0) return `${mins}m`;
  return `${hrs}h ${String(mins).padStart(2, '0')}m`;
}

function formatUtcTimePrague(iso?: string | null): string {
  if (!iso) return '—';
  try {
    return new Intl.DateTimeFormat('en-GB', {
      timeZone: 'Europe/Prague',
      hour: '2-digit',
      minute: '2-digit',
    }).format(new Date(iso));
  } catch {
    return iso.slice(11, 16);
  }
}

function formatUtcDateTimePrague(iso?: string | null): string {
  if (!iso) return 'Never';
  try {
    return new Intl.DateTimeFormat('en-GB', {
      timeZone: 'Europe/Prague',
      day: '2-digit',
      month: 'short',
      hour: '2-digit',
      minute: '2-digit',
    }).format(new Date(iso));
  } catch {
    return iso;
  }
}

function DeviceIcon({ type }: { type: string }) {
  const t = (type || '').toLowerCase();
  if (t === 'mobile') return <Smartphone className="w-3 h-3 text-cyan-500" />;
  if (t === 'tablet') return <Tablet className="w-3 h-3 text-indigo-500" />;
  return <Monitor className="w-3 h-3 text-slate-400" />;
}

function RoleBadge({ role }: { role: string }) {
  const r = (role || '').toLowerCase();
  const cls =
    r === 'administrator'
      ? 'bg-purple-100 text-purple-800 dark:bg-purple-950/60 dark:text-purple-300 border-purple-200 dark:border-purple-800'
      : r === 'manager'
        ? 'bg-cyan-100 text-cyan-800 dark:bg-cyan-950/60 dark:text-cyan-300 border-cyan-200 dark:border-cyan-800'
        : r === 'touradmin'
          ? 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950/60 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800'
          : 'bg-amber-100 text-amber-800 dark:bg-amber-950/60 dark:text-amber-300 border-amber-200 dark:border-amber-800';
  return (
    <span className={`inline-flex items-center px-1.5 py-0.5 rounded text-[10px] font-bold uppercase tracking-wide border ${cls}`}>
      {role}
    </span>
  );
}

export default function UserHoursReportPanel() {
  const today = new Date();
  const defaultFrom = new Date(today.getTime() - 29 * 24 * 60 * 60 * 1000);

  const [fromDate, setFromDate] = useState<string>(toDateInputString(defaultFrom));
  const [toDate, setToDate] = useState<string>(toDateInputString(today));
  const [activePreset, setActivePreset] = useState<string>('30d');
  const [roleFilter, setRoleFilter] = useState<string>('All');
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [includeInactive, setIncludeInactive] = useState<boolean>(true);

  const [report, setReport] = useState<UserHoursReport | null>(null);
  const [loading, setLoading] = useState<boolean>(true);
  const [exporting, setExporting] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  // 3-Level Expansion State: Level 1 (User Email) & Level 2 (User Email + Date)
  const [expandedUsers, setExpandedUsers] = useState<Record<string, boolean>>({});
  const [expandedDays, setExpandedDays] = useState<Record<string, boolean>>({});

  const fetchReport = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const qs = new URLSearchParams({
        from: fromDate,
        to: toDate,
        role: roleFilter,
        includeInactive: String(includeInactive),
      });
      if (searchQuery.trim()) qs.set('search', searchQuery.trim());

      const res = await fetch(`${API}/reports/user-hours?${qs.toString()}`, {
        cache: 'no-store',
        headers: getAuthHeaders(),
      });
      if (res.status === 403) {
        setError('Access denied: Reports module is restricted to Administrators and Managers.');
        setReport(null);
        return;
      }
      if (!res.ok) {
        throw new Error(`HTTP ${res.status}`);
      }
      const data: UserHoursReport = await res.json();
      setReport(data);
    } catch (err: any) {
      setError(`Failed to load User Application Hours report: ${err?.message || 'Unknown error'}`);
    } finally {
      setLoading(false);
    }
  }, [fromDate, toDate, roleFilter, searchQuery, includeInactive]);

  useEffect(() => {
    fetchReport();
  }, [fetchReport]);

  const applyPreset = (preset: 'today' | '7d' | '30d' | 'month') => {
    const now = new Date();
    setActivePreset(preset);
    if (preset === 'today') {
      const s = toDateInputString(now);
      setFromDate(s);
      setToDate(s);
    } else if (preset === '7d') {
      setFromDate(toDateInputString(new Date(now.getTime() - 6 * 86400000)));
      setToDate(toDateInputString(now));
    } else if (preset === '30d') {
      setFromDate(toDateInputString(new Date(now.getTime() - 29 * 86400000)));
      setToDate(toDateInputString(now));
    } else if (preset === 'month') {
      const firstOfMonth = new Date(now.getFullYear(), now.getMonth(), 1);
      setFromDate(toDateInputString(firstOfMonth));
      setToDate(toDateInputString(now));
    }
  };

  const toggleUser = (email: string) => {
    setExpandedUsers(prev => ({ ...prev, [email]: !prev[email] }));
  };

  const toggleDay = (email: string, date: string) => {
    const key = `${email}::${date}`;
    setExpandedDays(prev => ({ ...prev, [key]: !prev[key] }));
  };

  const handleExpandAll = () => {
    if (!report) return;
    const nextUsers: Record<string, boolean> = {};
    const nextDays: Record<string, boolean> = {};
    report.users.forEach(u => {
      nextUsers[u.userEmail] = true;
      u.days.forEach(d => {
        nextDays[`${u.userEmail}::${d.date}`] = true;
      });
    });
    setExpandedUsers(nextUsers);
    setExpandedDays(nextDays);
  };

  const handleCollapseAll = () => {
    setExpandedUsers({});
    setExpandedDays({});
  };

  const handleExportExcel = async () => {
    setExporting(true);
    try {
      const qs = new URLSearchParams({
        from: fromDate,
        to: toDate,
        role: roleFilter,
        includeInactive: String(includeInactive),
      });
      if (searchQuery.trim()) qs.set('search', searchQuery.trim());

      const res = await fetch(`${API}/reports/user-hours/export?${qs.toString()}`, {
        headers: getAuthHeaders(),
      });
      if (!res.ok) throw new Error(`Export failed (HTTP ${res.status})`);
      const blob = await res.blob();
      const url = window.URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `UNO_ERP_User_Hours_Report_${fromDate}_to_${toDate}.xlsx`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.URL.revokeObjectURL(url);
    } catch (err: any) {
      alert(err?.message || 'Excel export failed.');
    } finally {
      setExporting(false);
    }
  };

  const anyExpanded = Object.values(expandedUsers).some(Boolean);

  return (
    <div className="space-y-4">
      {/* ──── 1. FILTERS & ACTION CONTROLS ──── */}
      <div className="bg-white dark:bg-[#111827] rounded-2xl border border-slate-200 dark:border-slate-800 p-3.5 sm:p-4 shadow-xs space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2.5">
          {/* Quick Date Range Presets */}
          <div className="flex items-center gap-1.5 flex-wrap">
            <span className="text-[11px] font-bold uppercase tracking-wider text-slate-400 mr-1 flex items-center gap-1">
              <CalendarDays className="w-3.5 h-3.5" /> Period:
            </span>
            {[
              { id: 'today', label: 'Today' },
              { id: '7d', label: 'Last 7 Days' },
              { id: '30d', label: 'Last 30 Days' },
              { id: 'month', label: 'This Month' },
            ].map(p => (
              <button
                key={p.id}
                type="button"
                onClick={() => applyPreset(p.id as any)}
                className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-colors cursor-pointer ${
                  activePreset === p.id
                    ? 'bg-blue-600 text-white shadow-2xs'
                    : 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 hover:bg-slate-200 dark:hover:bg-slate-700'
                }`}
              >
                {p.label}
              </button>
            ))}

            <div className="flex items-center gap-1.5 ml-1">
              <input
                type="date"
                aria-label="From date"
                value={fromDate}
                onChange={e => {
                  setActivePreset('custom');
                  setFromDate(e.target.value);
                }}
                className="px-2 py-1 text-xs rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-slate-800 dark:text-slate-100"
              />
              <span className="text-slate-400 text-xs">→</span>
              <input
                type="date"
                aria-label="To date"
                value={toDate}
                onChange={e => {
                  setActivePreset('custom');
                  setToDate(e.target.value);
                }}
                className="px-2 py-1 text-xs rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-slate-800 dark:text-slate-100"
              />
            </div>
          </div>

          {/* Expand All / Collapse All / Refresh / Excel Export */}
          <div className="flex items-center gap-2 flex-wrap">
            <button
              type="button"
              data-testid="reports-expand-all-btn"
              onClick={handleExpandAll}
              className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 hover:bg-slate-100 dark:hover:bg-slate-700 text-xs font-semibold text-slate-700 dark:text-slate-200 flex items-center gap-1.5 cursor-pointer"
            >
              <Maximize2 className="w-3.5 h-3.5 text-blue-500" />
              Expand All
            </button>
            {anyExpanded && (
              <button
                type="button"
                data-testid="reports-collapse-all-btn"
                onClick={handleCollapseAll}
                className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 hover:bg-slate-100 dark:hover:bg-slate-700 text-xs font-semibold text-slate-700 dark:text-slate-200 flex items-center gap-1.5 cursor-pointer"
              >
                <Minimize2 className="w-3.5 h-3.5 text-slate-500" />
                Collapse All
              </button>
            )}
            <button
              type="button"
              onClick={fetchReport}
              disabled={loading}
              className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 hover:bg-slate-50 dark:hover:bg-slate-800 text-xs font-semibold text-slate-700 dark:text-slate-200 flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin text-blue-500' : ''}`} />
              Refresh
            </button>
            <button
              type="button"
              data-testid="reports-export-excel-btn"
              onClick={handleExportExcel}
              disabled={exporting || !report}
              className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-xs cursor-pointer disabled:opacity-50"
            >
              <FileSpreadsheet className="w-3.5 h-3.5" />
              {exporting ? 'Exporting...' : 'Export Excel (.xlsx)'}
            </button>
          </div>
        </div>

        {/* Second Row: Role Filter + Search + Inactive Toggle */}
        <div className="flex flex-wrap items-center justify-between gap-2.5 pt-2.5 border-t border-slate-100 dark:border-slate-800">
          <div className="flex items-center gap-2.5 flex-wrap">
            <select
              aria-label="Filter by role"
              value={roleFilter}
              onChange={e => setRoleFilter(e.target.value)}
              className="px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-xs font-semibold text-slate-700 dark:text-slate-200 cursor-pointer"
            >
              <option value="All">All Roles</option>
              <option value="Administrator">Administrator</option>
              <option value="Manager">Manager</option>
              <option value="TourAdmin">TourAdmin</option>
              <option value="Guide">Guide</option>
            </select>

            <div className="relative">
              <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={searchQuery}
                onChange={e => setSearchQuery(e.target.value)}
                placeholder="Search user name or email..."
                className="pl-8 pr-3 py-1.5 w-60 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-xs text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-blue-500"
              />
            </div>

            <label className="inline-flex items-center gap-1.5 text-xs text-slate-600 dark:text-slate-300 cursor-pointer select-none">
              <input
                type="checkbox"
                checked={includeInactive}
                onChange={e => setIncludeInactive(e.target.checked)}
                className="rounded border-slate-300 text-blue-600 focus:ring-blue-500"
              />
              <span>Include 0h registered users</span>
            </label>
          </div>

          <div className="inline-flex items-center gap-1.5 text-[11px] text-slate-500 dark:text-slate-400">
            <ShieldCheck className="w-3.5 h-3.5 text-emerald-500" />
            <span>10m idle timeout • 1m multi-tab dedup • Europe/Prague days</span>
          </div>
        </div>
      </div>

      {/* Error State */}
      {error && (
        <div className="p-4 rounded-xl bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 text-rose-800 dark:text-rose-200 text-xs flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span className="font-semibold">{error}</span>
        </div>
      )}

      {/* Loading State */}
      {loading && !report && (
        <div className="bg-white dark:bg-[#111827] rounded-2xl border border-slate-200 dark:border-slate-800 p-12 flex flex-col items-center justify-center gap-2">
          <RefreshCw className="w-7 h-7 text-blue-500 animate-spin" />
          <span className="text-xs text-slate-500">Aggregating user activity buckets &amp; session SUMs...</span>
        </div>
      )}

      {report && (
        <>
          {/* ──── 2. EXECUTIVE GRAND SUM KPI CARDS ──── */}
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-2.5">
            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Total Active Hours</span>
                <Clock className="w-3.5 h-3.5 text-emerald-500" />
              </div>
              <div data-testid="summary-total-active-hours" className="text-xl font-black text-emerald-600 dark:text-emerald-400 mt-1">
                {report.summary.totalActiveHours.toFixed(2)}h
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">
                {report.summary.totalActiveMinutes >= 60
                  ? `${formatHoursAndMins(report.summary.totalActiveMinutes)} (${report.summary.totalActiveMinutes}m)`
                  : `${report.summary.totalActiveMinutes}m active`}
              </div>
            </div>

            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Total Session Span</span>
                <History className="w-3.5 h-3.5 text-blue-500" />
              </div>
              <div data-testid="summary-total-span-hours" className="text-xl font-black text-blue-600 dark:text-blue-400 mt-1">
                {report.summary.totalSessionSpanHours.toFixed(2)}h
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">
                {formatHoursAndMins(report.summary.totalSessionSpanMinutes)} window
              </div>
            </div>

            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Active Users</span>
                <Users className="w-3.5 h-3.5 text-purple-500" />
              </div>
              <div className="text-xl font-black text-purple-600 dark:text-purple-400 mt-1">
                {report.summary.activeUsersCount} <span className="text-xs font-semibold text-slate-400">/ {report.summary.totalUsersCount}</span>
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">
                Avg {report.summary.averageDailyActiveHours.toFixed(2)}h / active day
              </div>
            </div>

            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Total Sessions</span>
                <Activity className="w-3.5 h-3.5 text-cyan-500" />
              </div>
              <div className="text-xl font-black text-cyan-600 dark:text-cyan-400 mt-1">
                {report.summary.totalSessions}
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">Across selected range</div>
            </div>

            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Audit Actions</span>
                <ShieldCheck className="w-3.5 h-3.5 text-amber-500" />
              </div>
              <div className="text-xl font-black text-amber-600 dark:text-amber-400 mt-1">
                {report.summary.totalAuditActions}
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">Logged CRUD mutations</div>
            </div>

            <div className="bg-white dark:bg-[#111827] p-3 rounded-xl border border-slate-200 dark:border-slate-800 shadow-2xs">
              <div className="text-[10px] uppercase font-bold text-slate-400 tracking-wider flex items-center justify-between">
                <span>Top Module</span>
                <Layers className="w-3.5 h-3.5 text-indigo-500" />
              </div>
              <div className="text-sm font-black text-slate-800 dark:text-slate-100 mt-1.5 truncate" title={report.summary.topModule}>
                {report.summary.topModule}
              </div>
              <div className="text-[10px] text-slate-400 mt-0.5">
                {report.summary.moduleTotals[0]
                  ? `${report.summary.moduleTotals[0].activeHours.toFixed(2)}h (${report.summary.moduleTotals[0].sharePct}%)`
                  : 'No active modules'}
              </div>
            </div>
          </div>

          {/* ──── 3. GLOBAL MODULE DISTRIBUTION BAR (SUM ACROSS ALL USERS) ──── */}
          {report.summary.moduleTotals.length > 0 && (
            <div className="bg-white dark:bg-[#111827] rounded-2xl border border-slate-200 dark:border-slate-800 p-3.5 shadow-2xs space-y-2">
              <div className="flex items-center justify-between text-xs">
                <span className="font-bold text-slate-700 dark:text-slate-200 flex items-center gap-1.5">
                  <Layers className="w-3.5 h-3.5 text-blue-500" />
                  Application Time Distribution by Module (Team SUM)
                </span>
                <span className="text-[11px] text-slate-400">
                  Total: <strong className="text-slate-700 dark:text-slate-200">{report.summary.totalActiveHours.toFixed(2)} hrs</strong>
                </span>
              </div>
              <div className="w-full h-3 rounded-full bg-slate-100 dark:bg-slate-800 overflow-hidden flex">
                {report.summary.moduleTotals.map((m, idx) => (
                  <div
                    key={m.moduleName}
                    style={{ width: `${Math.max(m.sharePct, 1)}%` }}
                    title={`${m.moduleName}: ${m.activeHours.toFixed(2)}h (${m.sharePct}%)`}
                    className={`${MODULE_COLORS[idx % MODULE_COLORS.length]} h-full transition-all`}
                  />
                ))}
              </div>
              <div className="flex items-center gap-2.5 flex-wrap text-[11px]">
                {report.summary.moduleTotals.map((m, idx) => (
                  <span key={m.moduleName} className="inline-flex items-center gap-1.5 text-slate-600 dark:text-slate-300">
                    <span className={`w-2.5 h-2.5 rounded-sm ${MODULE_COLORS[idx % MODULE_COLORS.length]}`} />
                    <strong className="font-semibold">{m.moduleName}</strong>
                    <span className="text-slate-400">
                      {m.activeHours.toFixed(2)}h ({m.sharePct}%)
                    </span>
                  </span>
                ))}
              </div>
            </div>
          )}

          {/* ──── 4. 3-LEVEL EXPANDABLE MAX-GRANULARITY TABLE WITH GRAND TOTAL SUM FOOTER ──── */}
          <div className="bg-white dark:bg-[#111827] rounded-2xl border border-slate-200 dark:border-slate-800 shadow-xs overflow-hidden">
            <div className="px-4 py-3 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between flex-wrap gap-2 bg-slate-50/70 dark:bg-slate-900/60">
              <div>
                <h3 className="text-sm font-bold text-slate-800 dark:text-white">
                  User Application Hours — Hierarchical Breakdown
                </h3>
                <p className="text-[11px] text-slate-500 dark:text-slate-400">
                  Click any user row to expand Module SUMs &amp; Daily Breakdown &rarr; click any Day to drill into individual Sessions &amp; Screen Routes
                </p>
              </div>
              <span className="text-[11px] font-mono text-slate-400">
                {report.fromDate} → {report.toDate}
              </span>
            </div>

            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs border-collapse">
                <thead className="bg-slate-50 dark:bg-slate-900/80 border-b border-slate-200 dark:border-slate-800 text-[10px] uppercase tracking-wider text-slate-500 dark:text-slate-400">
                  <tr>
                    <th className="py-2.5 px-3 font-bold">User &amp; Role</th>
                    <th className="py-2.5 px-3 text-right font-bold">Active Hours (SUM)</th>
                    <th className="py-2.5 px-3 text-right font-bold">Session Span (SUM)</th>
                    <th className="py-2.5 px-3 text-center font-bold">Active Days</th>
                    <th className="py-2.5 px-3 text-center font-bold">Sessions</th>
                    <th className="py-2.5 px-3 text-center font-bold">Audit Actions</th>
                    <th className="py-2.5 px-3 font-bold">Primary Module</th>
                    <th className="py-2.5 px-3 text-right font-bold">Last Seen (Prague)</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                  {report.users.length === 0 ? (
                    <tr>
                      <td colSpan={8} className="py-10 text-center text-slate-400">
                        No user activity records matched the current filters.
                      </td>
                    </tr>
                  ) : (
                    report.users.map(u => {
                      const isUserOpen = !!expandedUsers[u.userEmail];
                      const hasDrilldown = u.days.length > 0 || u.modules.length > 0;

                      return (
                        <React.Fragment key={u.userEmail}>
                          {/* LEVEL 1: USER SUMMARY ROW */}
                          <tr
                            data-testid={`report-user-row-${u.userEmail}`}
                            onClick={() => hasDrilldown && toggleUser(u.userEmail)}
                            className={`transition-colors ${
                              hasDrilldown ? 'cursor-pointer hover:bg-slate-50 dark:hover:bg-slate-800/50' : ''
                            } ${isUserOpen ? 'bg-blue-50/30 dark:bg-blue-950/20' : ''}`}
                          >
                            <td className="py-2.5 px-3">
                              <div className="flex items-center gap-2">
                                <button
                                  type="button"
                                  data-testid={`report-user-toggle-${u.userEmail}`}
                                  disabled={!hasDrilldown}
                                  onClick={e => {
                                    e.stopPropagation();
                                    if (hasDrilldown) toggleUser(u.userEmail);
                                  }}
                                  className="p-1 rounded-md hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-400 disabled:opacity-30 cursor-pointer"
                                >
                                  {isUserOpen ? <ChevronDown className="w-4 h-4 text-blue-500" /> : <ChevronRight className="w-4 h-4" />}
                                </button>
                                <div className="min-w-0">
                                  <div className="flex items-center gap-2 flex-wrap">
                                    <span className="font-bold text-slate-900 dark:text-slate-100">{u.userName}</span>
                                    <RoleBadge role={u.userRole} />
                                    {u.devicesUsed.length > 0 && (
                                      <span className="inline-flex items-center gap-1">
                                        {u.devicesUsed.map(d => (
                                          <span key={d} title={d}>
                                            <DeviceIcon type={d} />
                                          </span>
                                        ))}
                                      </span>
                                    )}
                                  </div>
                                  <div className="text-[10px] text-slate-400 font-mono">{u.userEmail}</div>
                                </div>
                              </div>
                            </td>

                            <td className="py-2.5 px-3 text-right">
                              <div className="font-black text-emerald-600 dark:text-emerald-400 text-sm">
                                {u.activeHours.toFixed(2)}h
                              </div>
                              <div className="text-[10px] text-slate-400">{formatHoursAndMins(u.activeMinutes)}</div>
                            </td>

                            <td className="py-2.5 px-3 text-right">
                              <div className="font-bold text-slate-700 dark:text-slate-200">
                                {u.sessionSpanHours.toFixed(2)}h
                              </div>
                              <div className="text-[10px] text-slate-400">{formatHoursAndMins(u.sessionSpanMinutes)}</div>
                            </td>

                            <td className="py-2.5 px-3 text-center font-bold text-slate-700 dark:text-slate-300">
                              {u.activeDays}
                            </td>

                            <td className="py-2.5 px-3 text-center font-bold text-slate-700 dark:text-slate-300">
                              {u.sessionCount}
                            </td>

                            <td className="py-2.5 px-3 text-center font-bold text-amber-600 dark:text-amber-400">
                              {u.auditActionCount}
                            </td>

                            <td className="py-2.5 px-3">
                              <span className="inline-flex items-center px-2 py-0.5 rounded-md bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 font-semibold text-[11px]">
                                {u.primaryModule}
                              </span>
                            </td>

                            <td className="py-2.5 px-3 text-right text-[11px] text-slate-500 dark:text-slate-400 font-mono">
                              {formatUtcDateTimePrague(u.lastSeenUtc)}
                            </td>
                          </tr>

                          {/* LEVEL 2: EXPANDED USER — MODULE SUMs + DAILY BREAKDOWN */}
                          {isUserOpen && (
                            <tr data-testid={`report-user-detail-${u.userEmail}`} className="bg-slate-50/70 dark:bg-slate-900/50">
                              <td colSpan={8} className="p-3 sm:p-4 space-y-3">
                                {/* 2A. User Module & Route SUM Breakdown */}
                                {u.modules.length > 0 && (
                                  <div className="bg-white dark:bg-slate-950 rounded-xl border border-slate-200 dark:border-slate-800 p-3 space-y-2">
                                    <div className="text-[10px] uppercase font-bold tracking-wider text-slate-500 dark:text-slate-400 flex items-center justify-between">
                                      <span>Level 2A • Module &amp; Screen Time SUMs for {u.userName}</span>
                                      <span className="font-mono text-emerald-600 dark:text-emerald-400">
                                        SUM: {u.activeHours.toFixed(2)}h ({u.activeMinutes}m)
                                      </span>
                                    </div>
                                    <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-2">
                                      {u.modules.map((mod, mIdx) => (
                                        <div
                                          key={mod.moduleName}
                                          className="p-2.5 rounded-lg border border-slate-200 dark:border-slate-800 bg-slate-50/60 dark:bg-slate-900/60 space-y-1.5"
                                        >
                                          <div className="flex items-center justify-between">
                                            <span className="font-bold text-slate-800 dark:text-slate-100 text-xs flex items-center gap-1.5">
                                              <span className={`w-2 h-2 rounded-full ${MODULE_COLORS[mIdx % MODULE_COLORS.length]}`} />
                                              {mod.moduleName}
                                            </span>
                                            <span className="font-extrabold text-emerald-600 dark:text-emerald-400 text-xs">
                                              {mod.activeHours.toFixed(2)}h ({mod.sharePct}%)
                                            </span>
                                          </div>
                                          <div className="w-full h-1.5 rounded-full bg-slate-200 dark:bg-slate-800 overflow-hidden">
                                            <div
                                              style={{ width: `${Math.max(mod.sharePct, 2)}%` }}
                                              className={`h-full ${MODULE_COLORS[mIdx % MODULE_COLORS.length]}`}
                                            />
                                          </div>
                                          {mod.routes && mod.routes.length > 0 && (
                                            <div className="pt-1 space-y-0.5">
                                              {mod.routes.map(rt => (
                                                <div key={rt.routePath} className="flex items-center justify-between text-[10px] text-slate-500 dark:text-slate-400">
                                                  <span className="font-mono truncate max-w-[190px]" title={rt.routePath}>
                                                    {rt.routePath}
                                                  </span>
                                                  <span className="font-semibold text-slate-700 dark:text-slate-300 shrink-0 ml-2">
                                                    {formatHoursAndMins(rt.activeMinutes)}
                                                  </span>
                                                </div>
                                              ))}
                                            </div>
                                          )}
                                        </div>
                                      ))}
                                    </div>
                                  </div>
                                )}

                                {/* 2B. User Daily Breakdown Table (Expandable into Level 3 Sessions & Routes) */}
                                <div className="bg-white dark:bg-slate-950 rounded-xl border border-slate-200 dark:border-slate-800 overflow-hidden">
                                  <div className="px-3 py-2 border-b border-slate-100 dark:border-slate-800 flex items-center justify-between bg-slate-50/70 dark:bg-slate-900/60">
                                    <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500 dark:text-slate-400">
                                      Level 2B • Daily Breakdown (Europe/Prague) — Click a day for Level 3 Sessions &amp; Routes
                                    </span>
                                    <span className="text-[10px] font-bold text-slate-500">
                                      {u.days.length} day{u.days.length !== 1 ? 's' : ''}
                                    </span>
                                  </div>
                                  <div className="overflow-x-auto">
                                    <table className="w-full text-left text-[11px] border-collapse">
                                      <thead className="bg-slate-50/60 dark:bg-slate-900/40 text-[10px] uppercase text-slate-400 border-b border-slate-100 dark:border-slate-800">
                                        <tr>
                                          <th className="py-1.5 px-3">Date (Prague)</th>
                                          <th className="py-1.5 px-3">First → Last Seen</th>
                                          <th className="py-1.5 px-3 text-right">Active Hours</th>
                                          <th className="py-1.5 px-3 text-right">Session Span</th>
                                          <th className="py-1.5 px-3 text-center">Sessions</th>
                                          <th className="py-1.5 px-3 text-center">Audit Actions</th>
                                          <th className="py-1.5 px-3">Top Module</th>
                                        </tr>
                                      </thead>
                                      <tbody className="divide-y divide-slate-100 dark:divide-slate-900">
                                        {u.days.map(d => {
                                          const dayKey = `${u.userEmail}::${d.date}`;
                                          const isDayOpen = !!expandedDays[dayKey];
                                          return (
                                            <React.Fragment key={dayKey}>
                                              <tr
                                                data-testid={`report-day-row-${u.userEmail}-${d.date}`}
                                                onClick={() => toggleDay(u.userEmail, d.date)}
                                                className={`cursor-pointer hover:bg-blue-50/40 dark:hover:bg-blue-950/20 transition-colors ${
                                                  isDayOpen ? 'bg-blue-50/30 dark:bg-blue-950/30' : ''
                                                }`}
                                              >
                                                <td className="py-2 px-3 font-mono font-bold text-slate-800 dark:text-slate-100 flex items-center gap-1.5">
                                                  <button
                                                    type="button"
                                                    data-testid={`report-day-toggle-${u.userEmail}-${d.date}`}
                                                    onClick={e => {
                                                      e.stopPropagation();
                                                      toggleDay(u.userEmail, d.date);
                                                    }}
                                                    className="p-0.5 rounded hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-400"
                                                  >
                                                    {isDayOpen ? <ChevronDown className="w-3.5 h-3.5 text-blue-500" /> : <ChevronRight className="w-3.5 h-3.5" />}
                                                  </button>
                                                  <span>{d.date}</span>
                                                </td>
                                                <td className="py-2 px-3 font-mono text-slate-500 dark:text-slate-400">
                                                  {formatUtcTimePrague(d.firstSeenUtc)} → {formatUtcTimePrague(d.lastSeenUtc)}
                                                </td>
                                                <td className="py-2 px-3 text-right font-extrabold text-emerald-600 dark:text-emerald-400">
                                                  {d.activeHours.toFixed(2)}h <span className="text-[10px] font-normal text-slate-400">({formatHoursAndMins(d.activeMinutes)})</span>
                                                </td>
                                                <td className="py-2 px-3 text-right font-semibold text-slate-600 dark:text-slate-300">
                                                  {d.sessionSpanHours.toFixed(2)}h
                                                </td>
                                                <td className="py-2 px-3 text-center font-semibold text-slate-700 dark:text-slate-300">
                                                  {d.sessionCount}
                                                </td>
                                                <td className="py-2 px-3 text-center font-semibold text-amber-600 dark:text-amber-400">
                                                  {d.auditActionCount}
                                                </td>
                                                <td className="py-2 px-3">
                                                  <span className="px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 font-semibold text-[10px]">
                                                    {d.primaryModule}
                                                  </span>
                                                </td>
                                              </tr>

                                              {/* LEVEL 3: INDIVIDUAL SESSIONS + EXACT ROUTES FOR THIS DAY */}
                                              {isDayOpen && (
                                                <tr data-testid={`report-day-detail-${u.userEmail}-${d.date}`} className="bg-slate-50/80 dark:bg-slate-900/70">
                                                  <td colSpan={7} className="p-3">
                                                    <div className="grid grid-cols-1 lg:grid-cols-2 gap-3">
                                                      {/* Sessions List */}
                                                      <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-950 p-2.5 space-y-1.5">
                                                        <div className="text-[10px] uppercase font-bold text-blue-600 dark:text-blue-400">
                                                          Level 3 • Sessions on {d.date} ({d.sessions.length})
                                                        </div>
                                                        {d.sessions.length === 0 ? (
                                                          <div className="text-[11px] text-slate-400">Aggregated from active minute buckets.</div>
                                                        ) : (
                                                          <div className="space-y-1">
                                                            {d.sessions.map((s, idx) => (
                                                              <div
                                                                key={`${s.sessionKey}-${idx}`}
                                                                className="flex items-center justify-between gap-2 text-[11px] py-1 px-2 rounded bg-slate-50 dark:bg-slate-900 border border-slate-100 dark:border-slate-800"
                                                              >
                                                                <div className="flex items-center gap-1.5 min-w-0">
                                                                  <DeviceIcon type={s.deviceType} />
                                                                  <span className="font-mono font-semibold text-slate-700 dark:text-slate-200">
                                                                    {formatUtcTimePrague(s.startedAtUtc)} → {formatUtcTimePrague(s.lastActiveAtUtc)}
                                                                  </span>
                                                                  <span className="text-[10px] text-slate-400 truncate">({s.primaryModule})</span>
                                                                </div>
                                                                <div className="shrink-0 font-bold text-emerald-600 dark:text-emerald-400">
                                                                  {formatHoursAndMins(s.activeMinutes)} active
                                                                </div>
                                                              </div>
                                                            ))}
                                                          </div>
                                                        )}
                                                      </div>

                                                      {/* Exact Routes / Screens Visited */}
                                                      <div className="rounded-lg border border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-950 p-2.5 space-y-1.5">
                                                        <div className="text-[10px] uppercase font-bold text-indigo-600 dark:text-indigo-400">
                                                          Level 3 • Screens / Routes Visited on {d.date} ({d.routes.length})
                                                        </div>
                                                        {d.routes.length === 0 ? (
                                                          <div className="text-[11px] text-slate-400">No route slices recorded.</div>
                                                        ) : (
                                                          <div className="space-y-1">
                                                            {d.routes.map(rt => (
                                                              <div
                                                                key={`${rt.moduleName}-${rt.routePath}`}
                                                                className="flex items-center justify-between gap-2 text-[11px] py-1 px-2 rounded bg-slate-50 dark:bg-slate-900 border border-slate-100 dark:border-slate-800"
                                                              >
                                                                <div className="min-w-0 flex items-center gap-1.5">
                                                                  <span className="px-1.5 py-0.2 rounded bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300 font-bold text-[9px] shrink-0">
                                                                    {rt.moduleName}
                                                                  </span>
                                                                  <span className="font-mono text-[10px] text-slate-600 dark:text-slate-300 truncate" title={rt.routePath}>
                                                                    {rt.routePath}
                                                                  </span>
                                                                </div>
                                                                <span className="font-bold text-slate-800 dark:text-slate-100 shrink-0">
                                                                  {formatHoursAndMins(rt.activeMinutes)}
                                                                </span>
                                                              </div>
                                                            ))}
                                                          </div>
                                                        )}
                                                      </div>
                                                    </div>
                                                  </td>
                                                </tr>
                                              )}
                                            </React.Fragment>
                                          );
                                        })}
                                      </tbody>
                                    </table>
                                  </div>
                                </div>
                              </td>
                            </tr>
                          )}
                        </React.Fragment>
                      );
                    })
                  )}
                </tbody>

                {/* GRAND TOTAL SUM FOOTER ROW */}
                {report.users.length > 0 && (
                  <tfoot
                    data-testid="report-grand-total-row"
                    className="bg-slate-100 dark:bg-slate-800/90 border-t-2 border-slate-300 dark:border-slate-700 font-extrabold text-xs"
                  >
                    <tr>
                      <td className="py-3 px-3 text-slate-900 dark:text-white">
                        GRAND TOTAL (SUM) — {report.summary.activeUsersCount} Active / {report.summary.totalUsersCount} Users
                      </td>
                      <td className="py-3 px-3 text-right text-emerald-700 dark:text-emerald-300">
                        {report.summary.totalActiveHours.toFixed(2)}h
                        <span className="block text-[10px] font-semibold text-slate-500 dark:text-slate-400">
                          {formatHoursAndMins(report.summary.totalActiveMinutes)}
                        </span>
                      </td>
                      <td className="py-3 px-3 text-right text-blue-700 dark:text-blue-300">
                        {report.summary.totalSessionSpanHours.toFixed(2)}h
                      </td>
                      <td className="py-3 px-3 text-center text-slate-600 dark:text-slate-300">—</td>
                      <td className="py-3 px-3 text-center text-slate-800 dark:text-slate-100">
                        {report.summary.totalSessions}
                      </td>
                      <td className="py-3 px-3 text-center text-amber-700 dark:text-amber-300">
                        {report.summary.totalAuditActions}
                      </td>
                      <td className="py-3 px-3 text-slate-700 dark:text-slate-200">{report.summary.topModule}</td>
                      <td className="py-3 px-3 text-right text-[10px] text-slate-400 font-mono">Prague TZ</td>
                    </tr>
                  </tfoot>
                )}
              </table>
            </div>
          </div>

          {/* Methodology Footnote */}
          <div className="px-3.5 py-2.5 rounded-xl bg-slate-50 dark:bg-slate-900/60 border border-slate-200 dark:border-slate-800 flex items-start gap-2 text-[11px] text-slate-500 dark:text-slate-400">
            <Info className="w-4 h-4 text-blue-500 shrink-0 mt-0.5" />
            <div>
              <strong className="text-slate-700 dark:text-slate-200">Measurement Integrity:</strong> Active Hours are calculated via 1-minute server-side deduplicated UTC buckets while the tab is visible and user activity occurred within the last <strong>{report.idleTimeoutMinutes} minutes</strong>. Multiple simultaneous tabs/devices never double-count; idle overnight tabs and phone sleep gaps are automatically excluded.
            </div>
          </div>
        </>
      )}
    </div>
  );
}
