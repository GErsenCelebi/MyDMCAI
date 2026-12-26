"use client";

import React, { useEffect, useState } from "react";
import {
  DollarSign,
  ArrowDownRight,
  PieChart,
  Loader2,
  Landmark,
  HandCoins,
  Building2,
  ShieldCheck,
  TrendingUp,
  SlidersHorizontal
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { withAuth } from "@/context/AuthContext";
import TreasuryAccountsCockpit from "@/components/finance/TreasuryAccountsCockpit";
import GuideCashHandoverQueue from "@/components/finance/GuideCashHandoverQueue";
import OpexManagerPanel from "@/components/finance/OpexManagerPanel";
import RollingForecastRadarPanel from "@/app/reports/RollingForecastRadarPanel";
import WhatIfScenarioStudioPanel from "@/app/reports/WhatIfScenarioStudioPanel";

const API = getApiUrl();

interface ServiceSummary {
  category: string;
  count: number;
  totalCost: number;
}

type FinanceTab = "treasury" | "guide-cash" | "opex" | "forecast" | "what-if" | "budgets";

function FinancePage() {
  const [activeTab, setActiveTab] = useState<FinanceTab>("treasury");
  const [loading, setLoading] = useState(true);
  const [projects, setProjects] = useState<any[]>([]);
  const [tourServices, setTourServices] = useState<any[]>([]);
  const [totalBudget, setTotalBudget] = useState(0);
  const [totalSpend, setTotalSpend] = useState(0);

  useEffect(() => {
    if (activeTab === "budgets") {
      fetchBudgetData();
    }
  }, [activeTab]);

  const fetchBudgetData = async () => {
    setLoading(true);
    try {
      const projRes = await fetch(`${API}/projects`, { cache: "no-store" });
      if (projRes.ok) {
        const projs = await projRes.json();
        setProjects(projs);
        setTotalBudget(projs.reduce((s: number, p: any) => s + (p.approxBudget || 0), 0));

        const allServices: any[] = [];
        for (const proj of projs) {
          const tourRes = await fetch(`${API}/tours?projectId=${proj.id}`).catch(() => null);
          if (tourRes?.ok) {
            const tours = await tourRes.json();
            for (const tour of tours) {
              const svcRes = await fetch(`${API}/tourservices?tourId=${tour.id}`).catch(() => null);
              if (svcRes?.ok) {
                const svcs = await svcRes.json();
                allServices.push(
                  ...svcs.map((s: any) => ({
                    ...s,
                    tourCode: tour.tourCode,
                    destination: tour.destination,
                    projectCode: proj.projectCode
                  }))
                );
              }
            }
          }
        }
        setTourServices(allServices);
        setTotalSpend(
          allServices.reduce(
            (s: number, svc: any) => s + (svc.totalCost || svc.unitPrice * (svc.quantity || 1) || 0),
            0
          )
        );
      }
    } catch (err) {
      console.error(err);
    } finally {
      setLoading(false);
    }
  };

  const categorySummary: ServiceSummary[] = [];
  const catMap = new Map<string, ServiceSummary>();
  tourServices.forEach(svc => {
    const cat = svc.serviceCategory?.name || svc.categoryName || "Other";
    if (!catMap.has(cat)) catMap.set(cat, { category: cat, count: 0, totalCost: 0 });
    const entry = catMap.get(cat)!;
    entry.count++;
    entry.totalCost += svc.totalCost || svc.unitPrice * (svc.quantity || 1) || 0;
  });
  catMap.forEach(v => categorySummary.push(v));
  categorySummary.sort((a, b) => b.totalCost - a.totalCost);

  const remaining = totalBudget - totalSpend;
  const spendPct = totalBudget > 0 ? Math.round((totalSpend / totalBudget) * 100) : 0;

  return (
    <div className="p-3 sm:p-6 max-w-[1600px] w-full mx-auto space-y-5">
      {/* Finance & Treasury Workspace Banner */}
      <div className="bg-gradient-to-r from-slate-900 via-blue-950 to-slate-900 text-white rounded-2xl p-4 sm:p-5 border border-slate-800 shadow-sm flex flex-col lg:flex-row lg:items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <div className="p-2.5 rounded-xl bg-cyan-500/20 border border-cyan-400/30">
            <Landmark className="w-5 h-5 text-cyan-400" />
          </div>
          <div>
            <h1 className="text-base sm:text-lg font-extrabold tracking-tight flex items-center gap-2">
              Finance, Treasury &amp; Corporate OPEX Hub
              <span className="px-2 py-0.5 rounded-full text-[10px] font-bold uppercase tracking-wider bg-emerald-500/25 border border-emerald-400/40 text-emerald-200 inline-flex items-center gap-1">
                <ShieldCheck className="w-3 h-3" /> Admin, Accountant &amp; Manager
              </span>
            </h1>
            <p className="text-xs text-slate-300 mt-0.5">
              Multi-currency CSOB Bank &amp; HQ Safes, Guide Cash Handovers, Corporate OPEX &amp; Project Budget Aggregation
            </p>
          </div>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <button
            type="button"
            data-testid="finance-tab-treasury"
            onClick={() => setActiveTab("treasury")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "treasury" ? "bg-cyan-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <Landmark className="w-3.5 h-3.5" /> Treasury &amp; Bank Import
          </button>
          <button
            type="button"
            data-testid="finance-tab-guide-cash"
            onClick={() => setActiveTab("guide-cash")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "guide-cash" ? "bg-amber-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <HandCoins className="w-3.5 h-3.5" /> Guide Cash Handover
          </button>
          <button
            type="button"
            data-testid="finance-tab-opex"
            onClick={() => setActiveTab("opex")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "opex" ? "bg-indigo-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <Building2 className="w-3.5 h-3.5" /> Corporate OPEX
          </button>
          <button
            type="button"
            data-testid="finance-tab-forecast"
            onClick={() => setActiveTab("forecast")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "forecast" ? "bg-rose-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <TrendingUp className="w-3.5 h-3.5" /> Forecast &amp; Radar
          </button>
          <button
            type="button"
            data-testid="finance-tab-what-if"
            onClick={() => setActiveTab("what-if")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "what-if" ? "bg-fuchsia-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <SlidersHorizontal className="w-3.5 h-3.5" /> What-If Simulator
          </button>
          <button
            type="button"
            data-testid="finance-tab-budgets"
            onClick={() => setActiveTab("budgets")}
            className={`px-3.5 py-1.5 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer ${
              activeTab === "budgets" ? "bg-emerald-400 text-slate-950 shadow" : "bg-white/10 text-slate-200 hover:bg-white/20"
            }`}
          >
            <PieChart className="w-3.5 h-3.5" /> Project Budgets
          </button>
        </div>
      </div>

      {activeTab === "treasury" && <TreasuryAccountsCockpit />}
      {activeTab === "guide-cash" && <GuideCashHandoverQueue />}
      {activeTab === "opex" && <OpexManagerPanel />}
      {activeTab === "forecast" && <RollingForecastRadarPanel />}
      {activeTab === "what-if" && <WhatIfScenarioStudioPanel />}

      {activeTab === "budgets" && (
        <div className="space-y-6">
          {loading ? (
            <div className="flex justify-center items-center py-24">
              <Loader2 className="w-10 h-10 animate-spin text-blue-600 dark:text-blue-400" />
            </div>
          ) : (
            <>
              <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
                <div className="bg-white dark:bg-[#1E293B] p-6 rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800">
                  <div className="flex justify-between items-start mb-4">
                    <div>
                      <p className="text-sm text-slate-500 dark:text-slate-400 font-medium mb-1">Total Budget</p>
                      <h3 className="text-3xl font-bold text-slate-800 dark:text-white">€{totalBudget.toLocaleString()}</h3>
                    </div>
                    <div className="p-2.5 bg-blue-50 dark:bg-blue-950/50 text-blue-600 dark:text-blue-400 rounded-xl">
                      <PieChart className="w-5 h-5" />
                    </div>
                  </div>
                  <p className="text-sm text-slate-500 dark:text-slate-400">Across {projects.length} projects</p>
                </div>

                <div className="bg-white dark:bg-[#1E293B] p-6 rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800">
                  <div className="flex justify-between items-start mb-4">
                    <div>
                      <p className="text-sm text-slate-500 dark:text-slate-400 font-medium mb-1">Total Service Spend</p>
                      <h3 className="text-3xl font-bold text-slate-800 dark:text-white">€{totalSpend.toLocaleString()}</h3>
                    </div>
                    <div className="p-2.5 bg-red-50 dark:bg-red-950/50 text-red-600 dark:text-red-400 rounded-xl">
                      <ArrowDownRight className="w-5 h-5" />
                    </div>
                  </div>
                  <div className="w-full bg-slate-100 dark:bg-slate-700/60 rounded-full h-2 mb-2">
                    <div
                      className={`h-2 rounded-full ${spendPct > 90 ? "bg-red-500" : spendPct > 70 ? "bg-amber-500" : "bg-emerald-500"}`}
                      style={{ width: `${Math.min(100, spendPct)}%` }}
                    />
                  </div>
                  <p className="text-xs text-slate-500 dark:text-slate-400">{spendPct}% of budget consumed</p>
                </div>

                <div className="bg-white dark:bg-[#1E293B] p-6 rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800">
                  <div className="flex justify-between items-start mb-4">
                    <div>
                      <p className="text-sm text-slate-500 dark:text-slate-400 font-medium mb-1">Remaining Budget</p>
                      <h3 className={`text-3xl font-bold ${remaining >= 0 ? "text-emerald-600 dark:text-emerald-400" : "text-red-600 dark:text-red-400"}`}>
                        €{remaining.toLocaleString()}
                      </h3>
                    </div>
                    <div className="p-2.5 bg-emerald-50 dark:bg-emerald-950/50 text-emerald-600 dark:text-emerald-400 rounded-xl">
                      <DollarSign className="w-5 h-5" />
                    </div>
                  </div>
                  <p className="text-sm text-slate-500 dark:text-slate-400">{tourServices.length} total services</p>
                </div>
              </div>

              <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
                <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 p-6">
                  <h3 className="font-semibold text-slate-800 dark:text-slate-100 mb-5">Spend by Category</h3>
                  <div className="space-y-4">
                    {categorySummary.length === 0 ? (
                      <p className="text-slate-400 text-sm text-center py-8">No service data available yet</p>
                    ) : (
                      categorySummary.map(cat => {
                        const pct = totalSpend > 0 ? Math.round((cat.totalCost / totalSpend) * 100) : 0;
                        return (
                          <div key={cat.category}>
                            <div className="flex justify-between text-sm mb-1">
                              <span className="font-medium text-slate-700 dark:text-slate-200">{cat.category}</span>
                              <span className="text-slate-500 dark:text-slate-400">
                                €{cat.totalCost.toLocaleString()} ({pct}%)
                              </span>
                            </div>
                            <div className="w-full bg-slate-100 dark:bg-slate-700/60 rounded-full h-2.5">
                              <div className="bg-blue-500 dark:bg-blue-400 h-2.5 rounded-full transition-all" style={{ width: `${pct}%` }} />
                            </div>
                          </div>
                        );
                      })
                    )}
                  </div>
                </div>

                <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 overflow-hidden">
                  <div className="px-5 py-2.5 border-b border-slate-100 dark:border-slate-800">
                    <h3 className="font-semibold text-slate-800 dark:text-slate-100 text-sm">Project Budget Overview</h3>
                  </div>
                  <div className="divide-y divide-slate-50 dark:divide-slate-800">
                    {projects.map(proj => {
                      const projServices = tourServices.filter(s => s.projectCode === proj.projectCode);
                      const projSpend = projServices.reduce((s: number, svc: any) => s + (svc.totalCost || svc.unitPrice * (svc.quantity || 1) || 0), 0);
                      const budget = proj.approxBudget || 0;
                      return (
                        <div key={proj.id} className="flex items-center justify-between p-4 hover:bg-slate-50 dark:hover:bg-slate-800/50 transition-colors">
                          <div>
                            <p className="font-medium text-slate-800 dark:text-slate-200">{proj.projectCode}</p>
                            <p className="text-xs text-slate-500 dark:text-slate-400">{proj.client?.name || "Client"}</p>
                          </div>
                          <div className="text-right">
                            <p className="font-semibold text-slate-800 dark:text-slate-100">
                              €{projSpend.toLocaleString()} / €{budget.toLocaleString()}
                            </p>
                            <p className={`text-xs font-medium ${budget - projSpend >= 0 ? "text-emerald-600 dark:text-emerald-400" : "text-red-600 dark:text-red-400"}`}>
                              {budget > 0 ? `${Math.round((projSpend / budget) * 100)}% used` : "No budget set"}
                            </p>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                </div>
              </div>
            </>
          )}
        </div>
      )}
    </div>
  );
}

export default withAuth(FinancePage, { roles: ["Administrator", "Accountant", "Manager"] });
