"use client";

import React, { useEffect, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Database,
  Globe,
  KeyRound,
  Loader2,
  PlugZap,
  Save,
  ShieldCheck,
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";

const API = getApiUrl();

export interface ItineraryHotelProviderSettings {
  providerKey: string;
  activeProvider: "DATAFORSEO_GOOGLE_HOTELS" | "MASTER_DATA_ONLY" | "SERPAPI_GOOGLE_HOTELS" | string;
  baseUrl: string;
  apiLogin?: string | null;
  secretMask?: string | null;
  hasSecret: boolean;
  defaultCurrency: string;
  defaultLanguage: string;
  cacheTtlHours: number;
  lastAccountBalanceUsd?: number | null;
  lastTestedAtUtc?: string | null;
  lastTestStatus?: string | null;
  updatedAtUtc: string;
  updatedBy: string;
}

export interface ProviderTestResult {
  success: boolean;
  activeProvider: string;
  latencyMs: number;
  dataForSeoStatusCode?: number | null;
  accountBalanceUsd?: number | null;
  accountVerificationPending: boolean;
  statusMessage: string;
}

export default function ItineraryHotelProviderSettingsPanel() {
  const [settings, setSettings] = useState<ItineraryHotelProviderSettings | null>(null);
  const [activeProvider, setActiveProvider] = useState<string>("DATAFORSEO_GOOGLE_HOTELS");
  const [baseUrl, setBaseUrl] = useState<string>("https://api.dataforseo.com");
  const [apiLogin, setApiLogin] = useState<string>("");
  const [apiSecret, setApiSecret] = useState<string>("");
  const [defaultCurrency, setDefaultCurrency] = useState<string>("EUR");
  const [defaultLanguage, setDefaultLanguage] = useState<string>("en");
  const [cacheTtlHours, setCacheTtlHours] = useState<number>(24);

  const [loading, setLoading] = useState<boolean>(true);
  const [saving, setSaving] = useState<boolean>(false);
  const [testing, setTesting] = useState<boolean>(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [saveBanner, setSaveBanner] = useState<string | null>(null);
  const [testResult, setTestResult] = useState<ProviderTestResult | null>(null);

  const fetchSettings = async () => {
    setLoading(true);
    setErrorMsg(null);
    try {
      const res = await fetch(`${API}/settings/integrations/itinerary-hotel-provider`, {
        headers: { ...getAuthHeaders() },
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data: ItineraryHotelProviderSettings = await res.json();
      setSettings(data);
      setActiveProvider(data.activeProvider || "DATAFORSEO_GOOGLE_HOTELS");
      setBaseUrl(data.baseUrl || "https://api.dataforseo.com");
      setApiLogin(data.apiLogin || "");
      setDefaultCurrency(data.defaultCurrency || "EUR");
      setDefaultLanguage(data.defaultLanguage || "en");
      setCacheTtlHours(data.cacheTtlHours || 24);
      setApiSecret("");
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to load integration vault settings.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchSettings();
  }, []);

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setErrorMsg(null);
    setSaveBanner(null);
    try {
      const res = await fetch(`${API}/settings/integrations/itinerary-hotel-provider`, {
        method: "PUT",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          activeProvider,
          baseUrl: baseUrl.trim(),
          apiLogin: apiLogin.trim(),
          apiSecret: apiSecret.trim() || undefined,
          defaultCurrency: defaultCurrency.trim() || "EUR",
          defaultLanguage: defaultLanguage.trim() || "en",
          cacheTtlHours: Math.max(1, Math.min(168, Number(cacheTtlHours) || 24)),
        }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const updated: ItineraryHotelProviderSettings = await res.json();
      setSettings(updated);
      setApiSecret("");
      setSaveBanner("Encrypted credentials & provider routing saved cleanly.");
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to save integration settings.");
    } finally {
      setSaving(false);
    }
  };

  const handleTestConnection = async () => {
    setTesting(true);
    setErrorMsg(null);
    setTestResult(null);
    try {
      const res = await fetch(`${API}/settings/integrations/itinerary-hotel-provider/test-connection`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data: ProviderTestResult = await res.json();
      setTestResult(data);
      await fetchSettings();
    } catch (err: any) {
      setErrorMsg(err?.message || "Connection test failed.");
    } finally {
      setTesting(false);
    }
  };

  if (loading) {
    return (
      <div className="bg-white rounded-2xl border border-slate-200 p-12 flex items-center justify-center text-slate-400 gap-2">
        <Loader2 className="w-5 h-5 animate-spin text-purple-600" />
        <span className="text-sm font-semibold">Loading Encrypted Hotel Provider Vault...</span>
      </div>
    );
  }

  return (
    <div className="space-y-6" data-testid="external-integrations-panel">
      <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-hidden">
        <div className="px-6 py-4 bg-gradient-to-r from-slate-900 via-indigo-950 to-slate-900 text-white flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-emerald-500/20 border border-emerald-400/30 flex items-center justify-center">
              <KeyRound className="w-5 h-5 text-emerald-300" />
            </div>
            <div>
              <h2 className="text-base font-extrabold tracking-tight">
                Soft-Booking Hotel Pricing Provider &amp; Encrypted Vault
              </h2>
              <p className="text-xs text-slate-300">
                Zero-deploy runtime switching between DataForSEO Google Hotels Live, Master Data Hotels Only, and SerpApi.
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2 text-xs">
            <span className="px-2.5 py-1 rounded-full bg-white/10 border border-white/15 font-bold flex items-center gap-1.5">
              <ShieldCheck className="w-3.5 h-3.5 text-emerald-300" />
              DPAPI Encrypted at Rest
            </span>
          </div>
        </div>

        <form onSubmit={handleSave} className="p-6 space-y-5">
          {errorMsg && (
            <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}

          {saveBanner && (
            <div
              data-testid="vault-save-success"
              className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs flex items-center gap-2 font-semibold"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{saveBanner}</span>
            </div>
          )}

          <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
            <div className="md:col-span-1">
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">
                Active Soft-Booking Provider
              </label>
              <select
                value={activeProvider}
                onChange={(e) => setActiveProvider(e.target.value)}
                data-testid="provider-select"
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm font-semibold text-slate-900 dark:text-slate-100 bg-white dark:bg-slate-950 focus:ring-2 focus:ring-purple-500"
              >
                <option value="DATAFORSEO_GOOGLE_HOTELS">DataForSEO Google Hotels Live</option>
                <option value="MASTER_DATA_ONLY">Master Data Hotels Only (Offline / Zero HTTP)</option>
                <option value="SERPAPI_GOOGLE_HOTELS">SerpApi Google Hotels (Secondary)</option>
              </select>
            </div>

            <div className="md:col-span-2">
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">
                Provider Base URL
              </label>
              <input
                type="url"
                value={baseUrl}
                onChange={(e) => setBaseUrl(e.target.value)}
                placeholder="https://api.dataforseo.com"
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100 font-mono"
              />
            </div>
          </div>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">
                API Login / Username (Email)
              </label>
              <input
                type="text"
                value={apiLogin}
                onChange={(e) => setApiLogin(e.target.value)}
                data-testid="vault-api-login"
                placeholder="api-user@uno-dmc.cz"
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100"
              />
            </div>

            <div>
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">
                API Password / Secret Key (Write-Only)
              </label>
              <input
                type="password"
                value={apiSecret}
                onChange={(e) => setApiSecret(e.target.value)}
                data-testid="vault-api-secret"
                placeholder={settings?.secretMask ? `Stored: ${settings.secretMask} (leave blank to keep)` : "Enter API password or key"}
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100"
              />
              {settings?.secretMask && (
                <div className="mt-1 text-[11px] text-slate-500 dark:text-slate-400 flex items-center gap-1.5" data-testid="vault-secret-mask">
                  <ShieldCheck className="w-3.5 h-3.5 text-emerald-600" />
                  <span>Current stored mask: </span>
                  <code className="font-mono font-bold text-slate-800 dark:text-slate-200 bg-slate-100 dark:bg-slate-800 px-1.5 py-0.5 rounded">
                    {settings.secretMask}
                  </code>
                </div>
              )}
            </div>
          </div>

          <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
            <div>
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">Default Currency</label>
              <select
                value={defaultCurrency}
                onChange={(e) => setDefaultCurrency(e.target.value)}
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100"
              >
                <option value="EUR">EUR (€)</option>
                <option value="CZK">CZK (Kč)</option>
                <option value="USD">USD ($)</option>
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">Default Language</label>
              <select
                value={defaultLanguage}
                onChange={(e) => setDefaultLanguage(e.target.value)}
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100"
              >
                <option value="en">English (en)</option>
                <option value="tr">Türkçe (tr)</option>
                <option value="de">Deutsch (de)</option>
                <option value="it">Italiano (it)</option>
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold text-slate-700 dark:text-slate-300 uppercase mb-1.5">Cache TTL (Hours)</label>
              <input
                type="number"
                min={1}
                max={168}
                value={cacheTtlHours}
                onChange={(e) => setCacheTtlHours(Number(e.target.value) || 24)}
                className="w-full px-3.5 py-2.5 border border-slate-200 dark:border-slate-700 rounded-xl text-sm bg-white dark:bg-slate-950 text-slate-900 dark:text-slate-100"
              />
            </div>
          </div>

          {testResult && (
            <div
              data-testid="vault-test-result"
              className={`p-3.5 rounded-xl border text-xs flex flex-wrap items-center justify-between gap-2 ${
                testResult.accountVerificationPending
                  ? "bg-amber-50 border-amber-200 text-amber-900"
                  : testResult.success
                  ? "bg-emerald-50 border-emerald-200 text-emerald-900"
                  : "bg-rose-50 border-rose-200 text-rose-900"
              }`}
            >
              <div className="flex items-center gap-2 font-semibold">
                {testResult.activeProvider === "MASTER_DATA_ONLY" ? (
                  <Database className="w-4 h-4 text-emerald-600" />
                ) : (
                  <Globe className="w-4 h-4" />
                )}
                <span>{testResult.statusMessage}</span>
              </div>
              <div className="flex items-center gap-2 font-mono text-[11px]">
                <span>{testResult.latencyMs}ms</span>
                {testResult.accountBalanceUsd != null && (
                  <span className="px-2 py-0.5 rounded bg-white border border-slate-200 font-bold">
                    Balance: ${Number(testResult.accountBalanceUsd).toFixed(2)}
                  </span>
                )}
              </div>
            </div>
          )}

          <div className="flex flex-wrap items-center justify-between gap-3 pt-4 border-t border-slate-100">
            <div className="text-[11px] text-slate-500">
              {settings?.lastTestStatus ? (
                <span>
                  Last check: <strong>{settings.lastTestStatus}</strong>
                </span>
              ) : (
                <span>Probes zero-cost /v3/appendix/user_data without spending hotel query credits.</span>
              )}
            </div>

            <div className="flex items-center gap-2.5">
              <button
                type="button"
                onClick={handleTestConnection}
                disabled={testing}
                data-testid="vault-test-btn"
                className="px-4 py-2.5 border border-indigo-200 bg-indigo-50 hover:bg-indigo-100 text-indigo-800 rounded-xl text-xs font-bold flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {testing ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <PlugZap className="w-3.5 h-3.5" />}
                <span>Test Connection (Zero-Cost)</span>
              </button>

              <button
                type="submit"
                disabled={saving}
                data-testid="vault-save-btn"
                className="px-5 py-2.5 bg-purple-600 hover:bg-purple-700 text-white rounded-xl text-xs font-bold shadow-md flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {saving ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Save className="w-3.5 h-3.5" />}
                <span>Save Vault Configuration</span>
              </button>
            </div>
          </div>
        </form>
      </div>
    </div>
  );
}
