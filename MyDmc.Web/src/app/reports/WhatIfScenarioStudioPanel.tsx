"use client";

import React, { useEffect, useState } from "react";
import {
  SlidersHorizontal,
  Download,
  RefreshCw,
  Save,
  Sparkles,
  ShieldCheck,
  Trash2,
  AlertTriangle,
  CheckCircle2
} from "lucide-react";
import {
  ResponsiveContainer,
  AreaChart,
  Area,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  Legend
} from "recharts";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";

const API = getApiUrl();

export default function WhatIfScenarioStudioPanel() {
  const { isAdmin, isAccountant, role } = useIdentity();
  const [scenarioName, setScenarioName] = useState("Q1 Liquidity Stress Test");
  const [horizonDays, setHorizonDays] = useState(90);
  const [arDelayDays, setArDelayDays] = useState(14);
  const [fxShockCzk, setFxShockCzk] = useState(-10);
  const [fxShockUsd, setFxShockUsd] = useState(0);
  const [proposalDeltaPct, setProposalDeltaPct] = useState(-20);
  const [apDeferralDays, setApDeferralDays] = useState(0);
  const [opexDeltaPct, setOpexDeltaPct] = useState(0);

  const [simResult, setSimResult] = useState<any>(null);
  const [savedScenarios, setSavedScenarios] = useState<any[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);

  const runSimulation = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${API}/cashflow/what-if/simulate`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          scenarioName,
          horizonDays,
          arCollectionDelayDays: arDelayDays,
          fxShockPctCzk: fxShockCzk,
          fxShockPctUsd: fxShockUsd,
          proposalConversionDeltaPct: proposalDeltaPct,
          apDeferralDays,
          opexDeltaPct
        })
      });
      if (!res.ok) throw new Error("Failed to run What-If simulation.");
      setSimResult(await res.json());
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  const loadScenarios = async () => {
    try {
      const res = await fetch(`${API}/cashflow/what-if/scenarios`, { cache: "no-store" });
      if (res.ok) setSavedScenarios(await res.json());
    } catch {
      // ignore non-critical
    }
  };

  useEffect(() => {
    loadScenarios();
    runSimulation();
  }, []);

  const handleSaveScenario = async () => {
    setSaving(true);
    setError(null);
    setStatusMsg(null);
    try {
      const res = await fetch(`${API}/cashflow/what-if/scenarios`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          name: scenarioName,
          horizonDays,
          arCollectionDelayDays: arDelayDays,
          fxShockPctCzk: fxShockCzk,
          fxShockPctUsd: fxShockUsd,
          proposalConversionDeltaPct: proposalDeltaPct,
          apDeferralDays,
          opexDeltaPct
        })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "Failed to save scenario.");
      setStatusMsg(`Saved non-destructive scenario '${d.name}'.`);
      await loadScenarios();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setSaving(false);
    }
  };

  const handleApplySaved = (s: any) => {
    setScenarioName(s.name);
    setHorizonDays(s.horizonDays);
    setArDelayDays(s.arCollectionDelayDays);
    setFxShockCzk(s.fxShockPctCzk);
    setFxShockUsd(s.fxShockPctUsd);
    setProposalDeltaPct(s.proposalConversionDeltaPct);
    setApDeferralDays(s.apDeferralDays);
    setOpexDeltaPct(s.opexDeltaPct);
  };

  const handleDeleteSaved = async (id: number) => {
    const res = await fetch(`${API}/cashflow/what-if/scenarios/${id}`, { method: "DELETE" });
    if (res.ok) await loadScenarios();
  };

  const handleExport = async () => {
    const q = new URLSearchParams({
      horizonDays: String(horizonDays),
      arDelayDays: String(arDelayDays),
      fxShockPctCzk: String(fxShockCzk),
      fxShockPctUsd: String(fxShockUsd),
      proposalDeltaPct: String(proposalDeltaPct),
      apDeferralDays: String(apDeferralDays),
      opexDeltaPct: String(opexDeltaPct)
    });
    const res = await fetch(`${API}/reports/what-if/export?${q.toString()}`);
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = "UNO_ERP_R8_WhatIf_Scenario.xlsx";
    a.click();
    URL.revokeObjectURL(url);
  };

  const canSave = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  return (
    <div className="space-y-4" data-testid="report-panel-r8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <SlidersHorizontal className="w-4 h-4 text-fuchsia-500" />
            R8: Non-Destructive What-If Cash-Flow Scenario Studio (@01-AI_team)
          </h2>
          <p className="text-xs text-slate-500 flex items-center gap-1.5">
            <ShieldCheck className="w-3.5 h-3.5 text-emerald-500" /> Zero-Mutation Sandbox — Stress tests never alter live Bank, Safe, AR/AP, or OPEX tables
          </p>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <button
            type="button"
            data-testid="btn-run-whatif"
            onClick={runSimulation}
            className="px-3.5 py-2 rounded-xl bg-fuchsia-600 hover:bg-fuchsia-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Simulate Curve
          </button>
          {canSave && (
            <button
              type="button"
              disabled={saving}
              data-testid="btn-save-whatif"
              onClick={handleSaveScenario}
              className="px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
            >
              <Save className="w-3.5 h-3.5" /> Save Scenario
            </button>
          )}
          <button
            type="button"
            data-testid="btn-export-r8-xlsx"
            onClick={handleExport}
            className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export R8 (.xlsx)
          </button>
        </div>
      </div>

      {error && (
        <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {statusMsg && (
        <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs font-semibold flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{statusMsg}</span>
        </div>
      )}

      {/* Interactive Stress Parameters */}
      <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4 text-xs">
        <div>
          <label className="font-bold text-slate-600 dark:text-slate-300 block mb-1">Scenario Name</label>
          <input
            value={scenarioName}
            onChange={e => setScenarioName(e.target.value)}
            className="w-full px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
          />
        </div>
        <div>
          <label className="font-bold text-slate-600 dark:text-slate-300 block mb-1">
            AR Collection Delay: <span className="text-fuchsia-600 font-mono">+{arDelayDays} days</span>
          </label>
          <input
            type="range"
            min={0}
            max={60}
            step={1}
            value={arDelayDays}
            onChange={e => setArDelayDays(Number(e.target.value))}
            data-testid="slider-ar-delay"
            className="w-full"
          />
        </div>
        <div>
          <label className="font-bold text-slate-600 dark:text-slate-300 block mb-1">
            CZK FX Shock vs EUR: <span className="text-fuchsia-600 font-mono">{fxShockCzk >= 0 ? `+${fxShockCzk}` : fxShockCzk}%</span>
          </label>
          <input
            type="range"
            min={-25}
            max={25}
            step={1}
            value={fxShockCzk}
            onChange={e => setFxShockCzk(Number(e.target.value))}
            data-testid="slider-fx-czk"
            className="w-full"
          />
        </div>
        <div>
          <label className="font-bold text-slate-600 dark:text-slate-300 block mb-1">
            OPEX Spend Variance: <span className="text-fuchsia-600 font-mono">{opexDeltaPct >= 0 ? `+${opexDeltaPct}` : opexDeltaPct}%</span>
          </label>
          <input
            type="range"
            min={-20}
            max={50}
            step={5}
            value={opexDeltaPct}
            onChange={e => setOpexDeltaPct(Number(e.target.value))}
            className="w-full"
          />
        </div>
      </div>

      {simResult && (
        <>
          {/* KPI Comparison Cards */}
          <div className="grid grid-cols-1 sm:grid-cols-4 gap-3">
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Baseline Ending ({simResult.horizonDays}d)</p>
              <p className="text-xl font-extrabold mt-1">€{simResult.baselineEndingEur.toLocaleString()}</p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Simulated Ending ({simResult.horizonDays}d)</p>
              <p className="text-xl font-extrabold text-fuchsia-600 mt-1" data-testid="whatif-sim-ending">
                €{simResult.simulatedEndingEur.toLocaleString()}
              </p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Stress Variance</p>
              <p className={`text-xl font-extrabold mt-1 ${simResult.deltaEndingEur >= 0 ? "text-emerald-600" : "text-rose-600"}`}>
                {simResult.deltaEndingEur >= 0 ? "+" : ""}€{simResult.deltaEndingEur.toLocaleString()}
              </p>
            </div>
            <div className="p-4 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
              <p className="text-xs text-slate-500">Simulated Min Trough</p>
              <p className={`text-xl font-extrabold mt-1 ${simResult.simulatedMinBalanceEur < 0 ? "text-rose-600" : "text-amber-600"}`}>
                €{simResult.simulatedMinBalanceEur.toLocaleString()}
              </p>
            </div>
          </div>

          {/* Recharts Dual-Curve Baseline vs Simulated */}
          <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800" data-testid="whatif-dual-curve-chart">
            <h3 className="text-sm font-bold text-slate-800 dark:text-slate-100 mb-3">
              Baseline vs. Stress-Simulated Liquidity Trajectory (EUR)
            </h3>
            <div className="h-64 w-full">
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart data={simResult.curve}>
                  <CartesianGrid strokeDasharray="3 3" strokeOpacity={0.2} />
                  <XAxis dataKey="periodLabel" tick={{ fontSize: 11 }} />
                  <YAxis tick={{ fontSize: 11 }} />
                  <Tooltip />
                  <Legend />
                  <Area type="monotone" dataKey="baselineClosingEur" name="Baseline Closing EUR" stroke="#06b6d4" fill="#06b6d4" fillOpacity={0.18} strokeWidth={2.5} />
                  <Area type="monotone" dataKey="simulatedClosingEur" name="Simulated Stress EUR" stroke="#d946ef" fill="#d946ef" fillOpacity={0.15} strokeWidth={2.5} />
                </AreaChart>
              </ResponsiveContainer>
            </div>
          </div>

          {/* @01-AI_team Liquidity Insights */}
          <div className="p-4 rounded-2xl bg-indigo-50/70 dark:bg-indigo-950/30 border border-indigo-200 dark:border-indigo-800 space-y-1.5">
            <p className="text-xs font-extrabold text-indigo-800 dark:text-indigo-200 flex items-center gap-1.5">
              <Sparkles className="w-4 h-4 text-indigo-500" /> @01-AI_team Liquidity Prescriptions
            </p>
            {simResult.aiLiquidityInsights.map((ins: string, idx: number) => (
              <p key={idx} className="text-xs text-slate-700 dark:text-slate-200">• {ins}</p>
            ))}
          </div>
        </>
      )}

      {/* Saved Scenarios Bar */}
      {savedScenarios.length > 0 && (
        <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 space-y-2">
          <h4 className="text-xs font-bold uppercase text-slate-500">Saved Stress Scenarios</h4>
          <div className="flex flex-wrap gap-2">
            {savedScenarios.map(s => (
              <div key={s.id} className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-slate-100 dark:bg-slate-800 text-xs font-semibold">
                <button type="button" onClick={() => handleApplySaved(s)} className="hover:text-fuchsia-600 cursor-pointer">
                  {s.name} ({s.horizonDays}d)
                </button>
                {canSave && (
                  <button type="button" onClick={() => handleDeleteSaved(s.id)} className="text-slate-400 hover:text-rose-600 cursor-pointer">
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                )}
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
