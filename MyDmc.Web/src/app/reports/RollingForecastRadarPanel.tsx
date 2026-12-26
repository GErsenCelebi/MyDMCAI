"use client";

import React, { useEffect, useState } from "react";
import { TrendingUp, Download, RefreshCw, AlertTriangle, ShieldAlert, CheckCircle2, Globe } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";
import { NumericInput } from "@/components/ui/NumericInput";

const API = getApiUrl();

export default function RollingForecastRadarPanel() {
  const { isAdmin, isAccountant, role } = useIdentity();
  const [horizonDays, setHorizonDays] = useState<number>(90);
  const [includeProposals, setIncludeProposals] = useState(true);
  const [proposalPct, setProposalPct] = useState(50);
  const [data, setData] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [czkRate, setCzkRate] = useState<number>(25.0);
  const [savingFx, setSavingFx] = useState(false);

  const loadForecast = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(
        `${API}/reports/rolling-forecast?horizonDays=${horizonDays}&includeProposals=${includeProposals}&proposalProbabilityPct=${proposalPct}`,
        { cache: "no-store" }
      );
      if (!res.ok) throw new Error("Failed to load R7 Rolling Forecast & Deficit Radar.");
      const json = await res.json();
      setData(json);
      const czk = json.fxRates?.find((r: any) => r.quoteCurrency === "CZK");
      if (czk) setCzkRate(czk.rate);
    } catch (e: any) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadForecast();
  }, [horizonDays, includeProposals, proposalPct]);

  const handleSaveFxOverride = async (e: React.FormEvent) => {
    e.preventDefault();
    setSavingFx(true);
    setError(null);
    try {
      const res = await fetch(`${API}/cashflow/fx-rates`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ baseCurrency: "EUR", quoteCurrency: "CZK", rate: czkRate, source: "ManualOverride" })
      });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.error || "FX update failed.");
      await loadForecast();
    } catch (err: any) {
      setError(err.message);
    } finally {
      setSavingFx(false);
    }
  };

  const handleExport = async () => {
    const res = await fetch(
      `${API}/reports/rolling-forecast/export?horizonDays=${horizonDays}&includeProposals=${includeProposals}&proposalProbabilityPct=${proposalPct}`
    );
    if (!res.ok) return;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = `UNO_ERP_R7_Rolling_Forecast_${horizonDays}d.xlsx`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const canWrite = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  return (
    <div className="space-y-4" data-testid="report-panel-r7">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100 flex items-center gap-2">
            <TrendingUp className="w-4 h-4 text-rose-500" />
            R7: 30/60/90/180/365-Day Rolling Forecast &amp; Deficit Early-Warning Radar
          </h2>
          <p className="text-xs text-slate-500">
            Detects consolidated EUR &amp; native CZK/USD/TRY bottlenecks before supplier maturities hit
          </p>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <div className="inline-flex rounded-xl border border-slate-200 dark:border-slate-700 overflow-hidden bg-white dark:bg-slate-900">
            {[30, 60, 90, 180, 365].map(h => (
              <button
                key={h}
                type="button"
                data-testid={`forecast-horizon-${h}`}
                onClick={() => setHorizonDays(h)}
                className={`px-3 py-1.5 text-xs font-bold cursor-pointer ${
                  horizonDays === h ? "bg-indigo-600 text-white" : "text-slate-500 hover:bg-slate-50"
                }`}
              >
                {h}d
              </button>
            ))}
          </div>

          <button
            type="button"
            data-testid="btn-export-r7-xlsx"
            onClick={handleExport}
            className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            <Download className="w-3.5 h-3.5" /> Export Excel (.xlsx)
          </button>

          <button
            type="button"
            onClick={loadForecast}
            className="px-3 py-2 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-xs font-semibold flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Refresh
          </button>
        </div>
      </div>

      {/* Proposal Probability & FX Snapshot Override Bar */}
      <div className="bg-white dark:bg-[#1E293B] p-3.5 rounded-2xl border border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-3">
          <label className="inline-flex items-center gap-1.5 text-xs font-bold text-slate-700 dark:text-slate-200">
            <input
              type="checkbox"
              checked={includeProposals}
              onChange={e => setIncludeProposals(e.target.checked)}
            />
            <span>Weight Proposal Tours</span>
          </label>
          <input
            type="range"
            min={0}
            max={100}
            step={5}
            value={proposalPct}
            onChange={e => setProposalPct(Number(e.target.value))}
            disabled={!includeProposals}
            data-testid="proposal-probability-slider"
            className="w-28"
          />
          <span className="text-xs font-mono font-bold text-indigo-600">{proposalPct}%</span>
        </div>

        {canWrite && (
          <form onSubmit={handleSaveFxOverride} className="flex items-center gap-2">
            <Globe className="w-3.5 h-3.5 text-slate-400" />
            <span className="text-xs font-semibold text-slate-500">1 EUR =</span>
            <NumericInput
              allowDecimal
              min={1}
              value={czkRate}
              onValueChange={(v: number) => setCzkRate(v)}
              data-testid="fx-czk-rate-input"
              className="w-24 px-2.5 py-1 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs font-mono font-bold"
            />
            <span className="text-xs font-semibold text-slate-500">CZK</span>
            <button
              type="submit"
              disabled={savingFx}
              data-testid="btn-save-fx-override"
              className="px-3 py-1.5 rounded-lg bg-blue-600 text-white text-xs font-bold cursor-pointer"
            >
              {savingFx ? "Saving..." : "Apply FX"}
            </button>
          </form>
        )}
      </div>

      {error && (
        <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {data && (
        <>
          {/* Deficit Early-Warning Radar */}
          <div className="space-y-2" data-testid="deficit-early-warning-radar">
            {data.deficitAlerts.length === 0 ? (
              <div className="p-3.5 rounded-xl bg-emerald-50 dark:bg-emerald-950/30 border border-emerald-200 dark:border-emerald-800 text-emerald-700 dark:text-emerald-300 text-xs font-bold flex items-center gap-2">
                <CheckCircle2 className="w-4 h-4 shrink-0" />
                <span>Deficit Radar Clear: All consolidated &amp; native currency accounts stay above buffer thresholds over the next {data.horizonDays} days.</span>
              </div>
            ) : (
              data.deficitAlerts.map((a: any) => (
                <div
                  key={a.alertCode}
                  data-testid={`deficit-alert-${a.currency}`}
                  className={`p-3.5 rounded-xl border text-xs flex flex-wrap items-center justify-between gap-2 ${
                    a.severity === "Critical"
                      ? "bg-rose-50 dark:bg-rose-950/40 border-rose-300 text-rose-800 dark:text-rose-200"
                      : "bg-amber-50 dark:bg-amber-950/40 border-amber-300 text-amber-800 dark:text-amber-200"
                  }`}
                >
                  <div className="flex items-start gap-2">
                    <ShieldAlert className="w-4 h-4 shrink-0 mt-0.5" />
                    <div>
                      <p className="font-extrabold">
                        [{a.severity.toUpperCase()}] {a.currency} Shortfall ({a.shortfallAmount.toLocaleString()} {a.currency}) starting {new Date(a.firstDeficitDate).toLocaleDateString("en-GB")}
                      </p>
                      <p className="text-[11px] opacity-90">Driver: {a.primaryDriver}</p>
                    </div>
                  </div>
                  <span className="px-2.5 py-1 rounded-lg bg-white/80 dark:bg-slate-900/70 font-bold text-[11px]">
                    {a.recommendedMitigation}
                  </span>
                </div>
              ))
            )}
          </div>

          {/* Native Currency Projections */}
          <div className="grid grid-cols-1 sm:grid-cols-4 gap-3">
            {data.byCurrency.map((c: any) => (
              <div key={c.currency} className="p-3.5 rounded-2xl bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800">
                <p className="text-[11px] font-bold text-slate-500 uppercase">{c.currency} Native Reserve</p>
                <p className="text-lg font-extrabold mt-0.5">
                  {c.closingBalance.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {c.currency}
                </p>
                <p className={`text-[11px] mt-0.5 ${c.minimumBalance < c.bufferThreshold ? "text-rose-600 font-bold" : "text-slate-400"}`}>
                  Min: {c.minimumBalance.toLocaleString()} · Buffer: {c.bufferThreshold.toLocaleString()}
                </p>
              </div>
            ))}
          </div>

          {/* Horizon Series Table */}
          <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 uppercase font-bold">
                <tr>
                  <th className="px-4 py-2.5">Period</th>
                  <th className="px-4 py-2.5 text-right">Opening EUR</th>
                  <th className="px-4 py-2.5 text-right">Confirmed In</th>
                  <th className="px-4 py-2.5 text-right">Proposal In</th>
                  <th className="px-4 py-2.5 text-right">AP + OPEX Out</th>
                  <th className="px-4 py-2.5 text-right">Projected Closing EUR</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {data.series.map((s: any, idx: number) => (
                  <tr key={idx} className={s.belowZero ? "bg-rose-50/40 dark:bg-rose-950/20" : ""}>
                    <td className="px-4 py-2 font-bold">{s.periodLabel}</td>
                    <td className="px-4 py-2 text-right">€{s.openingBalanceEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-emerald-600">+€{s.confirmedInflowsEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-indigo-500">+€{s.proposalWeightedInflowsEur.toLocaleString()}</td>
                    <td className="px-4 py-2 text-right text-rose-600">-€{s.apAndOpexOutflowsEur.toLocaleString()}</td>
                    <td className={`px-4 py-2 text-right font-extrabold ${s.belowZero ? "text-rose-600" : "text-slate-900 dark:text-white"}`}>
                      €{s.closingBalanceEur.toLocaleString()}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </div>
  );
}
