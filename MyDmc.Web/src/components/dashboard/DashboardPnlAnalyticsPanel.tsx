"use client";

import React, { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import {
  BarChart,
  Bar,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  ResponsiveContainer,
  PieChart,
  Pie,
  Cell,
  Legend,
} from "recharts";
import { ArrowUpDown, ExternalLink, Search, TrendingUp } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";

const API = getApiUrl();

export interface TourPnlRow {
  tourId: number;
  projectId: number;
  projectCode: string;
  tourCode: string;
  destination: string;
  status: string;
  arrivalDate: string;
  pax: number;
  revenueEur: number;
  costEur: number;
  grossProfitEur: number;
  marginPct: number;
  projectBudgetEur: number;
  netCashFlowPositionEur: number;
}

interface KpiPnlSummaryResponse {
  generatedAtUtc: string;
  kpis: {
    tourCount: number;
    totalPax: number;
    totalRevenueEur: number;
    totalCostEur: number;
    totalGrossProfitEur: number;
    averageMarginPct: number;
    netCashFlowPositionEur: number;
  };
  pnlRows: TourPnlRow[];
}

export default function DashboardPnlAnalyticsPanel() {
  const [summary, setSummary] = useState<KpiPnlSummaryResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");
  const [sortField, setSortField] = useState<"revenueEur" | "costEur" | "grossProfitEur" | "marginPct" | "pax">("revenueEur");
  const [sortAsc, setSortAsc] = useState(false);

  useEffect(() => {
    fetch(`${API}/dashboard/kpi-pnl-summary`, { headers: getAuthHeaders() })
      .then((r) => (r.ok ? r.json() : null))
      .then((data) => {
        if (data && Array.isArray(data.pnlRows)) {
          setSummary(data);
        }
      })
      .catch(() => {})
      .finally(() => setLoading(false));
  }, []);

  const rows = summary?.pnlRows ?? [];

  const statuses = useMemo(
    () => ["All", ...Array.from(new Set(rows.map((r) => r.status).filter(Boolean)))],
    [rows]
  );

  const filteredAndSorted = useMemo(() => {
    const q = search.trim().toLowerCase();
    return [...rows]
      .filter((r) => {
        const matchesStatus = statusFilter === "All" || r.status === statusFilter;
        const matchesQuery =
          !q ||
          r.tourCode.toLowerCase().includes(q) ||
          r.destination.toLowerCase().includes(q) ||
          r.projectCode.toLowerCase().includes(q);
        return matchesStatus && matchesQuery;
      })
      .sort((a, b) => {
        const diff = (a[sortField] || 0) - (b[sortField] || 0);
        return sortAsc ? diff : -diff;
      });
  }, [rows, search, statusFilter, sortField, sortAsc]);

  const barData = useMemo(
    () =>
      filteredAndSorted.slice(0, 8).map((r) => ({
        name: r.tourCode,
        Revenue: r.revenueEur,
        Cost: r.costEur,
        Profit: r.grossProfitEur,
      })),
    [filteredAndSorted]
  );

  const pieData = useMemo(() => {
    if (!summary) return [];
    return [
      { name: "Direct Costs", value: Math.max(0, summary.kpis.totalCostEur), color: "#f43f5e" },
      { name: "Gross Profit", value: Math.max(0, summary.kpis.totalGrossProfitEur), color: "#10b981" },
    ];
  }, [summary]);

  const toggleSort = (field: typeof sortField) => {
    if (sortField === field) setSortAsc((prev) => !prev);
    else {
      setSortField(field);
      setSortAsc(false);
    }
  };

  if (loading || !summary) {
    return null;
  }

  return (
    <section
      className="bg-white dark:bg-[#0F172A]/95 rounded-2xl border border-slate-200 dark:border-slate-800/80 p-4 shadow-xl space-y-4 shrink-0"
      data-testid="dashboard-pnl-analytics-panel"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <div className="p-1.5 rounded-lg bg-indigo-500/10 text-indigo-600 dark:text-indigo-400">
            <TrendingUp className="w-4 h-4" />
          </div>
          <div>
            <h2 className="text-sm font-extrabold text-slate-900 dark:text-white">
              Tour Financial P&amp;L Telemetry &amp; Budget vs Actual Breakdown
            </h2>
            <p className="text-[11px] text-slate-500 dark:text-slate-400">
              {summary.kpis.tourCount} Tours • €{summary.kpis.totalRevenueEur.toLocaleString()} Revenue • €
              {summary.kpis.totalCostEur.toLocaleString()} Cost • {summary.kpis.averageMarginPct}% Avg Margin
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="relative">
            <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-2" />
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              data-testid="pnl-table-search"
              placeholder="Filter tour code, route, project..."
              className="pl-8 pr-3 py-1.5 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-xs text-slate-800 dark:text-slate-200 w-56"
            />
          </div>
          <select
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
            className="px-2.5 py-1.5 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-xs text-slate-700 dark:text-slate-200"
          >
            {statuses.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </select>
        </div>
      </div>

      {/* Recharts Visualizations (#21) */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        <div className="lg:col-span-2 bg-slate-50 dark:bg-slate-900/60 border border-slate-200 dark:border-slate-800 rounded-xl p-3">
          <div className="text-xs font-bold text-slate-700 dark:text-slate-300 mb-2">
            Revenue vs Direct Cost vs Gross Profit (Top Active Tours, EUR)
          </div>
          <div className="h-56 w-full">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={barData} margin={{ top: 8, right: 12, left: 0, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#334155" opacity={0.2} />
                <XAxis dataKey="name" tick={{ fontSize: 10 }} />
                <YAxis tick={{ fontSize: 10 }} />
                <Tooltip formatter={(v: any) => `€${Number(v).toLocaleString()}`} />
                <Legend wrapperStyle={{ fontSize: 11 }} />
                <Bar dataKey="Revenue" fill="#3b82f6" radius={[4, 4, 0, 0]} />
                <Bar dataKey="Cost" fill="#f43f5e" radius={[4, 4, 0, 0]} />
                <Bar dataKey="Profit" fill="#10b981" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>

        <div className="bg-slate-50 dark:bg-slate-900/60 border border-slate-200 dark:border-slate-800 rounded-xl p-3">
          <div className="text-xs font-bold text-slate-700 dark:text-slate-300 mb-2">
            Portfolio Cost vs Margin Split
          </div>
          <div className="h-56 w-full">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie data={pieData} dataKey="value" nameKey="name" innerRadius={48} outerRadius={78} paddingAngle={3}>
                  {pieData.map((entry, idx) => (
                    <Cell key={idx} fill={entry.color} />
                  ))}
                </Pie>
                <Tooltip formatter={(v: any) => `€${Number(v).toLocaleString()}`} />
                <Legend wrapperStyle={{ fontSize: 11 }} />
              </PieChart>
            </ResponsiveContainer>
          </div>
        </div>
      </div>

      {/* Sortable Tour P&L Detail Table (#22) */}
      <div className="overflow-x-auto border border-slate-200 dark:border-slate-800 rounded-xl" data-testid="dashboard-pnl-table">
        <table className="w-full text-left text-xs">
          <thead className="bg-slate-100 dark:bg-slate-900 text-slate-600 dark:text-slate-400 uppercase text-[10px]">
            <tr>
              <th className="px-3 py-2.5">Tour Code</th>
              <th className="px-3 py-2.5">Project</th>
              <th className="px-3 py-2.5">Destination</th>
              <th className="px-3 py-2.5">Status</th>
              <th className="px-3 py-2.5 text-right cursor-pointer" onClick={() => toggleSort("pax")}>
                <span className="inline-flex items-center gap-1">Pax <ArrowUpDown className="w-3 h-3" /></span>
              </th>
              <th className="px-3 py-2.5 text-right cursor-pointer" onClick={() => toggleSort("revenueEur")}>
                <span className="inline-flex items-center gap-1">Revenue <ArrowUpDown className="w-3 h-3" /></span>
              </th>
              <th className="px-3 py-2.5 text-right cursor-pointer" onClick={() => toggleSort("costEur")}>
                <span className="inline-flex items-center gap-1">Cost <ArrowUpDown className="w-3 h-3" /></span>
              </th>
              <th className="px-3 py-2.5 text-right cursor-pointer" onClick={() => toggleSort("grossProfitEur")}>
                <span className="inline-flex items-center gap-1">Gross Profit <ArrowUpDown className="w-3 h-3" /></span>
              </th>
              <th className="px-3 py-2.5 text-right cursor-pointer" onClick={() => toggleSort("marginPct")}>
                <span className="inline-flex items-center gap-1">Margin % <ArrowUpDown className="w-3 h-3" /></span>
              </th>
              <th className="px-3 py-2.5 text-right">Ledger</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
            {filteredAndSorted.slice(0, 12).map((row) => (
              <tr key={row.tourId} className="hover:bg-slate-50 dark:hover:bg-slate-800/40">
                <td className="px-3 py-2 font-bold text-indigo-700 dark:text-indigo-300">{row.tourCode}</td>
                <td className="px-3 py-2 text-slate-600 dark:text-slate-400">{row.projectCode || `#${row.projectId}`}</td>
                <td className="px-3 py-2 text-slate-800 dark:text-slate-200 max-w-[200px] truncate">{row.destination}</td>
                <td className="px-3 py-2">
                  <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-300">
                    {row.status}
                  </span>
                </td>
                <td className="px-3 py-2 text-right font-semibold">{row.pax}</td>
                <td className="px-3 py-2 text-right font-semibold text-blue-700 dark:text-blue-300">
                  €{row.revenueEur.toLocaleString()}
                </td>
                <td className="px-3 py-2 text-right text-rose-600 dark:text-rose-400">
                  €{row.costEur.toLocaleString()}
                </td>
                <td className={`px-3 py-2 text-right font-bold ${row.grossProfitEur >= 0 ? "text-emerald-700 dark:text-emerald-400" : "text-rose-600"}`}>
                  €{row.grossProfitEur.toLocaleString()}
                </td>
                <td className="px-3 py-2 text-right font-bold">{row.marginPct.toFixed(1)}%</td>
                <td className="px-3 py-2 text-right">
                  <Link
                    href={`/projects/${row.projectId}/tours/${row.tourId}?tab=finance`}
                    className="inline-flex items-center gap-1 px-2 py-1 rounded-lg bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300 font-semibold hover:bg-indigo-100"
                  >
                    <span>Open</span>
                    <ExternalLink className="w-3 h-3" />
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
