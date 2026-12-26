"use client";

import React, { useEffect, useState } from 'react';
import { useAuth } from '@/context/AuthContext';
import { getApiUrl } from '@/lib/apiConfig';
import {
  Building2, Plus, ShieldCheck, PauseCircle, PlayCircle, UserCog,
  Globe, Users, FolderKanban, Map, X, CheckCircle2, ExternalLink, Loader2, AlertTriangle
} from 'lucide-react';

interface TenantRow {
  id: number;
  slug: string;
  displayName: string;
  legalName: string;
  planTier: string;
  status: string;
  isPrimaryDefault: boolean;
  defaultCurrency: string;
  defaultTimezone: string;
  usersCount: number;
  projectsCount: number;
  toursCount: number;
  domains: { id: number; hostname: string; domainType: string; isPrimary: boolean; isVerified: boolean }[];
}

export default function PlatformTenantsPage() {
  const { user } = useAuth();
  const [tenants, setTenants] = useState<TenantRow[]>([]);
  const [summary, setSummary] = useState({ totalTenants: 0, activeTenants: 0, suspendedTenants: 0, totalUsers: 0, totalProjects: 0, totalTours: 0 });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [wizardOpen, setWizardOpen] = useState(false);
  const [wizardStep, setWizardStep] = useState(1);
  const [provisioning, setProvisioning] = useState(false);
  const [provisionResult, setProvisionResult] = useState<any>(null);
  const [form, setForm] = useState({
    displayName: '', slug: '', legalName: '', customDomain: '',
    planTier: 'Growth', defaultCurrency: 'EUR', defaultTimezone: 'Europe/Prague',
    accountingAdapter: 'GenericCsv', primaryColor: '#2563eb',
    adminName: 'Tenant Admin', adminEmail: '', adminPassword: 'Welcome@MyDmc2027!'
  });

  const [impTarget, setImpTarget] = useState<TenantRow | null>(null);
  const [impReason, setImpReason] = useState('');
  const [impLoading, setImpLoading] = useState(false);

  const isSuperAdmin = user?.role?.toLowerCase() === 'superadmin';

  const loadTenants = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants`);
      if (!res.ok) {
        const body = await res.json().catch(() => null);
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data = await res.json();
      setTenants(data.tenants || []);
      if (data.summary) setSummary(data.summary);
    } catch (e: any) {
      setError(e.message || 'Failed to load platform tenants.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isSuperAdmin) void loadTenants();
    else setLoading(false);
  }, [isSuperAdmin]);

  if (!isSuperAdmin) {
    return (
      <div className="p-8 max-w-2xl mx-auto">
        <div className="bg-rose-500/10 border border-rose-500/30 rounded-2xl p-6 text-rose-700 dark:text-rose-300 flex items-start gap-3">
          <AlertTriangle className="w-6 h-6 shrink-0 mt-0.5" />
          <div>
            <h1 className="text-lg font-bold">403 — SuperAdmin Access Required</h1>
            <p className="text-sm mt-1">Only Platform SuperAdmin operators can access the Multi-Tenant Control Plane.</p>
          </div>
        </div>
      </div>
    );
  }

  const handleProvision = async () => {
    setProvisioning(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants/provision`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(form)
      });
      const body = await res.json();
      if (!res.ok) throw new Error(body?.error || 'Provisioning failed');
      setProvisionResult(body);
      await loadTenants();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setProvisioning(false);
    }
  };

  const toggleStatus = async (t: TenantRow) => {
    const next = t.status === 'Suspended' ? 'Active' : 'Suspended';
    await fetch(`${getApiUrl()}/platform/tenants/${t.id}/status`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ status: next, reason: `Toggled via Platform Portal (${t.status} -> ${next})` })
    });
    await loadTenants();
  };

  const handleImpersonate = async () => {
    if (!impTarget || impReason.trim().length < 4) return;
    setImpLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants/${impTarget.id}/impersonate`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ reason: impReason.trim(), durationMinutes: 30 })
      });
      const body = await res.json();
      if (!res.ok) throw new Error(body?.error || 'Impersonation failed');

      const originalSessionJson = localStorage.getItem('uno_erp_user_session') || undefined;
      sessionStorage.setItem('mydmc_impersonation', JSON.stringify({
        impersonationSessionId: body.impersonationSessionId,
        tenantId: body.tenantId,
        tenantSlug: body.tenantSlug,
        tenantDisplayName: body.tenantDisplayName,
        reason: body.reason,
        expiresAtUtc: body.expiresAtUtc,
        originalSessionJson
      }));
      window.dispatchEvent(new CustomEvent('mydmc-impersonation-changed'));
      setImpTarget(null);
      setImpReason('');
    } catch (e: any) {
      setError(e.message);
    } finally {
      setImpLoading(false);
    }
  };

  return (
    <div className="p-4 sm:p-6 space-y-6 max-w-7xl mx-auto w-full">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <Building2 className="w-6 h-6 text-blue-600" /> Platform Tenants Control Plane
          </h1>
          <p className="text-sm text-slate-500 dark:text-slate-400">
            Provision new DMC workspaces in &lt;60s, manage lifecycle statuses, and launch audited impersonation sessions.
          </p>
        </div>
        <button
          data-testid="open-provision-wizard"
          onClick={() => { setProvisionResult(null); setWizardStep(1); setWizardOpen(true); }}
          className="inline-flex items-center gap-2 bg-blue-600 hover:bg-blue-700 text-white px-4 py-2.5 rounded-xl text-sm font-semibold shadow-sm cursor-pointer"
        >
          <Plus className="w-4 h-4" /> Add New DMC Company
        </button>
      </div>

      {error && (
        <div className="bg-rose-500/10 border border-rose-500/30 text-rose-700 dark:text-rose-300 px-4 py-3 rounded-xl text-sm">
          {error}
        </div>
      )}

      {/* KPI Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4">
          <div className="text-xs text-slate-500 font-medium">Active DMCs</div>
          <div className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">{summary.activeTenants} / {summary.totalTenants}</div>
        </div>
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4">
          <div className="text-xs text-slate-500 font-medium flex items-center gap-1"><Users className="w-3.5 h-3.5" /> Total Users</div>
          <div className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">{summary.totalUsers}</div>
        </div>
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4">
          <div className="text-xs text-slate-500 font-medium flex items-center gap-1"><FolderKanban className="w-3.5 h-3.5" /> Projects</div>
          <div className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">{summary.totalProjects}</div>
        </div>
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4">
          <div className="text-xs text-slate-500 font-medium flex items-center gap-1"><Map className="w-3.5 h-3.5" /> Tours</div>
          <div className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">{summary.totalTours}</div>
        </div>
      </div>

      {/* Tenant Table */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl overflow-hidden shadow-xs">
        <div className="overflow-x-auto">
          <table className="w-full text-sm text-left">
            <thead className="bg-slate-50 dark:bg-slate-800/70 text-xs uppercase text-slate-500 font-semibold">
              <tr>
                <th className="px-4 py-3">Tenant</th>
                <th className="px-4 py-3">Plan</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Domains</th>
                <th className="px-4 py-3">Usage</th>
                <th className="px-4 py-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {loading ? (
                <tr><td colSpan={6} className="px-4 py-8 text-center text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading workspaces...</td></tr>
              ) : tenants.map((t) => (
                <tr key={t.id} className="hover:bg-slate-50/70 dark:hover:bg-slate-800/40">
                  <td className="px-4 py-3">
                    <div className="font-bold text-slate-900 dark:text-white flex items-center gap-2">
                      {t.displayName}
                      {t.isPrimaryDefault && <span className="text-[10px] px-1.5 py-0.5 rounded bg-blue-100 text-blue-700 font-bold">PRIMARY</span>}
                    </div>
                    <div className="text-xs text-slate-500 font-mono">#{t.id} · {t.slug} · {t.defaultCurrency}</div>
                  </td>
                  <td className="px-4 py-3"><span className="px-2 py-0.5 rounded-full text-xs font-semibold bg-indigo-500/10 text-indigo-600 dark:text-indigo-300">{t.planTier}</span></td>
                  <td className="px-4 py-3">
                    <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${t.status === 'Active' ? 'bg-emerald-500/10 text-emerald-600' : 'bg-amber-500/10 text-amber-600'}`}>
                      {t.status}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-xs text-slate-500">
                    <span className="inline-flex items-center gap-1"><Globe className="w-3 h-3" /> {t.domains?.[0]?.hostname || `${t.slug}.mydmc.ai`}</span>
                  </td>
                  <td className="px-4 py-3 text-xs text-slate-600 dark:text-slate-300">{t.usersCount}u · {t.projectsCount}p · {t.toursCount}t</td>
                  <td className="px-4 py-3 text-right space-x-2 whitespace-nowrap">
                    <button
                      onClick={() => setImpTarget(t)}
                      className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-xs font-semibold bg-slate-100 dark:bg-slate-800 hover:bg-rose-500/10 hover:text-rose-600 cursor-pointer"
                    >
                      <UserCog className="w-3.5 h-3.5" /> Impersonate
                    </button>
                    {!t.isPrimaryDefault && (
                      <button
                        onClick={() => toggleStatus(t)}
                        className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-xs font-semibold bg-slate-100 dark:bg-slate-800 hover:bg-amber-500/10 hover:text-amber-600 cursor-pointer"
                      >
                        {t.status === 'Suspended' ? <><PlayCircle className="w-3.5 h-3.5" /> Activate</> : <><PauseCircle className="w-3.5 h-3.5" /> Suspend</>}
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {/* 4-Step Provision Wizard Modal */}
      {wizardOpen && (
        <div className="fixed inset-0 z-[80] bg-slate-950/70 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl w-full max-w-xl p-6 space-y-5 shadow-2xl">
            <div className="flex items-center justify-between">
              <h2 className="text-lg font-bold text-slate-900 dark:text-white">Add New DMC Company (Step {wizardStep}/4)</h2>
              <button onClick={() => setWizardOpen(false)} className="p-1 rounded-lg hover:bg-slate-100 dark:hover:bg-slate-800 cursor-pointer"><X className="w-5 h-5" /></button>
            </div>

            {provisionResult ? (
              <div className="space-y-4 text-center py-4">
                <CheckCircle2 className="w-12 h-12 text-emerald-500 mx-auto" />
                <h3 className="text-lg font-bold text-slate-900 dark:text-white">{provisionResult.displayName} Provisioned!</h3>
                <p className="text-sm text-slate-500">
                  Tenant #{provisionResult.tenantId} (`{provisionResult.slug}`) ready in <strong>{provisionResult.elapsedMs}ms</strong>.
                </p>
                <div className="flex justify-center gap-3 pt-2">
                  <button onClick={() => setWizardOpen(false)} className="px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold inline-flex items-center gap-1.5 cursor-pointer">
                    <ExternalLink className="w-4 h-4" /> Open Control Plane
                  </button>
                </div>
              </div>
            ) : (
              <>
                {wizardStep === 1 && (
                  <div className="space-y-3">
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Company Display Name</label>
                      <input value={form.displayName} onChange={e => setForm({ ...form, displayName: e.target.value, slug: form.slug || e.target.value.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') })} placeholder="Iberia Sun DMC" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Workspace Slug (`{'{slug}'}.mydmc.ai`)</label>
                      <input value={form.slug} onChange={e => setForm({ ...form, slug: e.target.value })} placeholder="iberia-sun" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm font-mono" />
                    </div>
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Optional Custom Domain</label>
                      <input value={form.customDomain} onChange={e => setForm({ ...form, customDomain: e.target.value })} placeholder="erp.iberia-sun.es" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                  </div>
                )}

                {wizardStep === 2 && (
                  <div className="grid grid-cols-3 gap-3">
                    {['Starter', 'Growth', 'Enterprise'].map(tier => (
                      <button
                        type="button" key={tier}
                        onClick={() => setForm({ ...form, planTier: tier })}
                        className={`p-4 rounded-xl border text-left cursor-pointer ${form.planTier === tier ? 'border-blue-600 bg-blue-500/10' : 'border-slate-200 dark:border-slate-700'}`}
                      >
                        <div className="font-bold text-sm">{tier}</div>
                        <div className="text-xs text-slate-500 mt-1">{tier === 'Starter' ? '5 users · 50 tours' : tier === 'Growth' ? '25 users · 300 tours' : '250 users · Unlimited AI'}</div>
                      </button>
                    ))}
                  </div>
                )}

                {wizardStep === 3 && (
                  <div className="grid grid-cols-2 gap-3">
                    <div>
                      <label className="text-xs font-semibold">Base Currency</label>
                      <select value={form.defaultCurrency} onChange={e => setForm({ ...form, defaultCurrency: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-sm">
                        <option value="EUR">EUR (€)</option>
                        <option value="GBP">GBP (£)</option>
                        <option value="USD">USD ($)</option>
                        <option value="CZK">CZK (Kč)</option>
                      </select>
                    </div>
                    <div>
                      <label className="text-xs font-semibold">Accounting Adapter</label>
                      <select value={form.accountingAdapter} onChange={e => setForm({ ...form, accountingAdapter: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-sm">
                        <option value="GenericCsv">Generic CSV</option>
                        <option value="PohodaCz">POHODA XML (CZ)</option>
                        <option value="XeroUk">Xero (UK)</option>
                        <option value="DatevDe">DATEV (DE)</option>
                      </select>
                    </div>
                  </div>
                )}

                {wizardStep === 4 && (
                  <div className="space-y-3">
                    <div>
                      <label className="text-xs font-semibold">Initial Admin Name</label>
                      <input value={form.adminName} onChange={e => setForm({ ...form, adminName: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                    <div>
                      <label className="text-xs font-semibold">Initial Admin Email</label>
                      <input type="email" value={form.adminEmail} onChange={e => setForm({ ...form, adminEmail: e.target.value })} placeholder="admin@iberia-sun.es" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                    <div>
                      <label className="text-xs font-semibold">Initial Password</label>
                      <input type="password" value={form.adminPassword} onChange={e => setForm({ ...form, adminPassword: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                  </div>
                )}

                <div className="flex justify-between pt-3 border-t border-slate-200 dark:border-slate-800">
                  <button disabled={wizardStep === 1} onClick={() => setWizardStep(s => s - 1)} className="px-4 py-2 rounded-xl border border-slate-300 dark:border-slate-700 text-sm disabled:opacity-40 cursor-pointer">Back</button>
                  {wizardStep < 4 ? (
                    <button onClick={() => setWizardStep(s => s + 1)} className="px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold cursor-pointer">Next Step</button>
                  ) : (
                    <button disabled={provisioning} onClick={handleProvision} className="px-5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-sm font-semibold inline-flex items-center gap-2 cursor-pointer">
                      {provisioning && <Loader2 className="w-4 h-4 animate-spin" />} Provision Workspace
                    </button>
                  )}
                </div>
              </>
            )}
          </div>
        </div>
      )}

      {/* Impersonation Modal */}
      {impTarget && (
        <div className="fixed inset-0 z-[80] bg-slate-950/70 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl w-full max-w-md p-6 space-y-4 shadow-2xl">
            <h2 className="text-lg font-bold text-slate-900 dark:text-white flex items-center gap-2"><ShieldCheck className="w-5 h-5 text-rose-500" /> Audited 30m Impersonation</h2>
            <p className="text-xs text-slate-500">Impersonating <strong>{impTarget.displayName}</strong> is logged to `[dbo].[Platform_AuditLogs]`.</p>
            <input
              value={impReason}
              onChange={e => setImpReason(e.target.value)}
              placeholder="Ticket ID or mandatory reason (e.g. SUP-1042)"
              className="w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm"
            />
            <div className="flex justify-end gap-2">
              <button onClick={() => setImpTarget(null)} className="px-3 py-2 rounded-xl text-sm border border-slate-300 dark:border-slate-700 cursor-pointer">Cancel</button>
              <button disabled={impLoading || impReason.trim().length < 4} onClick={handleImpersonate} className="px-4 py-2 rounded-xl text-sm font-semibold bg-rose-600 text-white disabled:opacity-40 cursor-pointer">
                Start Impersonation
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
