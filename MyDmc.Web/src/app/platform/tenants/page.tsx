"use client";

import React, { useEffect, useState } from 'react';
import { useAuth } from '@/context/AuthContext';
import { deriveSmartAgentName } from '@/context/TenantBootstrapContext';
import { getApiUrl } from '@/lib/apiConfig';
import {
  Building2, Plus, ShieldCheck, PauseCircle, PlayCircle, UserCog,
  Globe, Users, FolderKanban, Map, X, CheckCircle2, ExternalLink, Loader2,
  AlertTriangle, Upload, Trash2, Copy, Pencil, Sparkles, Database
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
  loginUrl?: string;
  logoUrl?: string;
  smartAgentName?: string;
  primaryColor?: string;
  accentColor?: string;
  sidebarBg?: string;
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
  const [notice, setNotice] = useState<string | null>(null);
  const [seedingDemo, setSeedingDemo] = useState(false);

  const [wizardOpen, setWizardOpen] = useState(false);
  const [wizardStep, setWizardStep] = useState(1);
  const [provisioning, setProvisioning] = useState(false);
  const [provisionResult, setProvisionResult] = useState<any>(null);
  const [slugTouched, setSlugTouched] = useState(false);
  const [agentTouched, setAgentTouched] = useState(false);
  const [wizardLogoFile, setWizardLogoFile] = useState<File | null>(null);
  const [wizardLogoPreview, setWizardLogoPreview] = useState<string | null>(null);
  const [form, setForm] = useState({
    displayName: '', slug: '', legalName: '', customDomain: '', smartAgentName: '',
    planTier: 'Growth', defaultCurrency: 'EUR', defaultTimezone: 'Europe/Prague',
    accountingAdapter: 'GenericCsv', primaryColor: '#2563eb', accentColor: '#0ea5e9', sidebarBg: '#0f172a',
    adminName: 'Tenant Admin', adminEmail: '', adminPassword: 'Welcome@MyDmc2027!',
    seedDemoData: false
  });

  // Row edit drawer state
  const [editTarget, setEditTarget] = useState<TenantRow | null>(null);
  const [editForm, setEditForm] = useState({ displayName: '', smartAgentName: '', primaryColor: '#2563eb', accentColor: '#0ea5e9', sidebarBg: '#0f172a' });
  const [editSaving, setEditSaving] = useState(false);
  const [editLogoBusy, setEditLogoBusy] = useState(false);

  const [impTarget, setImpTarget] = useState<TenantRow | null>(null);
  const [impReason, setImpReason] = useState('');
  const [impLoading, setImpLoading] = useState(false);

  const isSuperAdmin = user?.role?.toLowerCase() === 'superadmin';
  const origin = typeof window !== 'undefined' ? window.location.origin : '';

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
    if (isSuperAdmin) {
      void loadTenants();
      if (typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('create') === '1') {
        setWizardOpen(true);
      }
    } else {
      setLoading(false);
    }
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

  const copyText = (text: string, label = 'Copied to clipboard') => {
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      void navigator.clipboard.writeText(text);
    }
    setNotice(`${label}: ${text}`);
    setTimeout(() => setNotice(null), 3000);
  };

  const resetWizard = () => {
    setProvisionResult(null);
    setWizardStep(1);
    setSlugTouched(false);
    setAgentTouched(false);
    setWizardLogoFile(null);
    setWizardLogoPreview(null);
    setForm({
      displayName: '', slug: '', legalName: '', customDomain: '', smartAgentName: '',
      planTier: 'Growth', defaultCurrency: 'EUR', defaultTimezone: 'Europe/Prague',
      accountingAdapter: 'GenericCsv', primaryColor: '#2563eb', accentColor: '#0ea5e9', sidebarBg: '#0f172a',
      adminName: 'Tenant Admin', adminEmail: '', adminPassword: 'Welcome@MyDmc2027!',
      seedDemoData: false
    });
  };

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

      if (wizardLogoFile && body.tenantId) {
        const fd = new FormData();
        fd.append('file', wizardLogoFile);
        const logoRes = await fetch(`${getApiUrl()}/platform/tenants/${body.tenantId}/logo`, {
          method: 'POST',
          body: fd
        });
        if (!logoRes.ok) {
          const logoErr = await logoRes.json().catch(() => null);
          setError(logoErr?.error || 'Organization created, but logo upload failed.');
        }
      }

      setProvisionResult(body);
      await loadTenants();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setProvisioning(false);
    }
  };

  const handleSeedDemo = async () => {
    setSeedingDemo(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants/seed-demo`, { method: 'POST' });
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || 'Demo seeding failed');
      setNotice(`Demo DMC ready (${data.projectsCount} projects, ${data.toursCount} tours, ${data.kbDocsCount} KB docs) — ${origin}${data.loginUrl}`);
      await loadTenants();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setSeedingDemo(false);
    }
  };

  const openEditDrawer = (t: TenantRow) => {
    setEditTarget(t);
    setEditForm({
      displayName: t.displayName || '',
      smartAgentName: t.smartAgentName || deriveSmartAgentName(t.displayName),
      primaryColor: t.primaryColor || '#2563eb',
      accentColor: t.accentColor || '#0ea5e9',
      sidebarBg: t.sidebarBg || '#0f172a'
    });
  };

  const saveEditBranding = async () => {
    if (!editTarget) return;
    setEditSaving(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants/${editTarget.id}/branding`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(editForm)
      });
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || 'Failed to update branding');
      setNotice(`Updated branding for ${editTarget.displayName} (v${data.publishedVersion}).`);
      await loadTenants();
      setEditTarget(null);
    } catch (e: any) {
      setError(e.message);
    } finally {
      setEditSaving(false);
    }
  };

  const handleEditLogoUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !editTarget) return;
    setEditLogoBusy(true);
    setError(null);
    try {
      const fd = new FormData();
      fd.append('file', file);
      const res = await fetch(`${getApiUrl()}/platform/tenants/${editTarget.id}/logo`, { method: 'POST', body: fd });
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || 'Logo upload failed');
      setEditTarget({ ...editTarget, logoUrl: data.logoUrl });
      setNotice(`Uploaded new logo for ${editTarget.displayName}.`);
      await loadTenants();
    } catch (err: any) {
      setError(err.message);
    } finally {
      setEditLogoBusy(false);
      e.target.value = '';
    }
  };

  const handleEditLogoRemove = async () => {
    if (!editTarget) return;
    setEditLogoBusy(true);
    setError(null);
    try {
      const res = await fetch(`${getApiUrl()}/platform/tenants/${editTarget.id}/logo`, { method: 'DELETE' });
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || 'Logo removal failed');
      setEditTarget({ ...editTarget, logoUrl: data.logoUrl });
      setNotice(`Reset logo for ${editTarget.displayName} to fallback.`);
      await loadTenants();
    } catch (err: any) {
      setError(err.message);
    } finally {
      setEditLogoBusy(false);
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

      const originalSessionJson = sessionStorage.getItem('mydmc_user_session') || undefined;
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
            <Building2 className="w-6 h-6 text-blue-600" /> Platform Organizations Control Plane
          </h1>
          <p className="text-sm text-slate-500 dark:text-slate-400">
            Provision white-label organizations with unique login URLs, custom logos, dynamic Smart Agents, and demo workspaces.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <button
            data-testid="seed-demo-btn"
            onClick={handleSeedDemo}
            disabled={seedingDemo}
            className="inline-flex items-center gap-2 bg-emerald-600 hover:bg-emerald-700 text-white px-3.5 py-2.5 rounded-xl text-sm font-semibold shadow-sm cursor-pointer disabled:opacity-50"
          >
            {seedingDemo ? <Loader2 className="w-4 h-4 animate-spin" /> : <Database className="w-4 h-4" />} Seed / Refresh Demo DMC
          </button>
          <button
            data-testid="open-provision-wizard"
            onClick={() => { resetWizard(); setWizardOpen(true); }}
            className="inline-flex items-center gap-2 bg-blue-600 hover:bg-blue-700 text-white px-4 py-2.5 rounded-xl text-sm font-semibold shadow-sm cursor-pointer"
          >
            <Plus className="w-4 h-4" /> Add New Organization
          </button>
        </div>
      </div>

      {notice && (
        <div className="bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 px-4 py-3 rounded-xl text-sm">
          {notice}
        </div>
      )}
      {error && (
        <div className="bg-rose-500/10 border border-rose-500/30 text-rose-700 dark:text-rose-300 px-4 py-3 rounded-xl text-sm">
          {error}
        </div>
      )}

      {/* KPI Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4">
          <div className="text-xs text-slate-500 font-medium">Active Organizations</div>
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
                <th className="px-4 py-3">Organization</th>
                <th className="px-4 py-3">Unique Login URL</th>
                <th className="px-4 py-3">Smart Agent</th>
                <th className="px-4 py-3">Plan / Status</th>
                <th className="px-4 py-3">Usage</th>
                <th className="px-4 py-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {loading ? (
                <tr><td colSpan={6} className="px-4 py-8 text-center text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading organizations...</td></tr>
              ) : tenants.map((t) => {
                const loginPath = t.loginUrl || `/${t.slug}/login`;
                return (
                  <tr key={t.id} className="hover:bg-slate-50/70 dark:hover:bg-slate-800/40">
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-2.5">
                        <img
                          src={t.logoUrl || '/dmsagent-ai-icon-badge.png'}
                          alt={t.displayName}
                          onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                          className="w-8 h-8 object-contain rounded-lg bg-slate-100 dark:bg-slate-800 p-1 shrink-0"
                        />
                        <div>
                          <div className="font-bold text-slate-900 dark:text-white flex items-center gap-2">
                            {t.displayName}
                            {t.isPrimaryDefault && <span className="text-[10px] px-1.5 py-0.5 rounded bg-blue-100 text-blue-700 font-bold">PRIMARY</span>}
                          </div>
                          <div className="text-xs text-slate-500 font-mono">#{t.id} · {t.slug} · {t.defaultCurrency}</div>
                        </div>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-xs">
                      <div className="inline-flex items-center gap-1.5 font-mono text-blue-600 dark:text-blue-400">
                        <a href={loginPath} target="_blank" rel="noreferrer" className="hover:underline inline-flex items-center gap-1">
                          {loginPath} <ExternalLink className="w-3 h-3" />
                        </a>
                        <button onClick={() => copyText(`${origin}${loginPath}`, 'Copied login URL')} className="text-slate-400 hover:text-slate-600 cursor-pointer" title="Copy URL">
                          <Copy className="w-3 h-3" />
                        </button>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-700 dark:text-slate-300">
                      <span className="inline-flex items-center gap-1"><Sparkles className="w-3 h-3 text-purple-500" /> {t.smartAgentName || deriveSmartAgentName(t.displayName)}</span>
                    </td>
                    <td className="px-4 py-3 space-x-1.5 whitespace-nowrap">
                      <span className="px-2 py-0.5 rounded-full text-xs font-semibold bg-indigo-500/10 text-indigo-600 dark:text-indigo-300">{t.planTier}</span>
                      <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${t.status === 'Active' ? 'bg-emerald-500/10 text-emerald-600' : 'bg-amber-500/10 text-amber-600'}`}>
                        {t.status}
                      </span>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600 dark:text-slate-300 whitespace-nowrap">{t.usersCount}u · {t.projectsCount}p · {t.toursCount}t</td>
                    <td className="px-4 py-3 text-right space-x-1.5 whitespace-nowrap">
                      <button
                        onClick={() => openEditDrawer(t)}
                        data-testid={`edit-branding-${t.slug}`}
                        className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-xs font-semibold bg-slate-100 dark:bg-slate-800 hover:bg-blue-500/10 hover:text-blue-600 cursor-pointer"
                      >
                        <Pencil className="w-3.5 h-3.5" /> Edit Branding
                      </button>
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
                );
              })}
            </tbody>
          </table>
        </div>
      </div>

      {/* 4-Step Provision Wizard Modal */}
      {wizardOpen && (
        <div className="fixed inset-0 z-[80] bg-slate-950/70 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl w-full max-w-xl p-6 space-y-5 shadow-2xl max-h-[92vh] overflow-y-auto">
            <div className="flex items-center justify-between">
              <h2 className="text-lg font-bold text-slate-900 dark:text-white">Add New Organization (Step {wizardStep}/4)</h2>
              <button onClick={() => setWizardOpen(false)} className="p-1 rounded-lg hover:bg-slate-100 dark:hover:bg-slate-800 cursor-pointer"><X className="w-5 h-5" /></button>
            </div>

            {provisionResult ? (
              <div className="space-y-4 text-center py-4">
                <CheckCircle2 className="w-12 h-12 text-emerald-500 mx-auto" />
                <h3 className="text-lg font-bold text-slate-900 dark:text-white">{provisionResult.displayName} Provisioned!</h3>
                <p className="text-sm text-slate-500">
                  Tenant #{provisionResult.tenantId} (<span className="font-mono">{provisionResult.slug}</span>) ready in <strong>{provisionResult.elapsedMs}ms</strong>.
                </p>
                <div className="bg-slate-100 dark:bg-slate-800 rounded-xl p-3 flex items-center justify-between gap-2 text-xs font-mono">
                  <span data-testid="provisioned-login-url" className="truncate">{`${origin}${provisionResult.loginUrl || `/${provisionResult.slug}/login`}`}</span>
                  <button
                    onClick={() => copyText(`${origin}${provisionResult.loginUrl || `/${provisionResult.slug}/login`}`, 'Copied login URL')}
                    className="px-2.5 py-1 rounded-lg bg-slate-900 dark:bg-blue-600 text-white font-sans font-semibold inline-flex items-center gap-1 shrink-0 cursor-pointer"
                  >
                    <Copy className="w-3 h-3" /> Copy
                  </button>
                </div>
                <div className="flex justify-center gap-3 pt-2">
                  <a
                    href={provisionResult.loginUrl || `/${provisionResult.slug}/login`}
                    target="_blank"
                    rel="noreferrer"
                    className="px-4 py-2 rounded-xl bg-emerald-600 text-white text-sm font-semibold inline-flex items-center gap-1.5"
                  >
                    <ExternalLink className="w-4 h-4" /> Open Login Page
                  </a>
                  <button onClick={() => setWizardOpen(false)} className="px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold cursor-pointer">
                    Done
                  </button>
                </div>
              </div>
            ) : (
              <>
                {wizardStep === 1 && (
                  <div className="space-y-3">
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Organization Display Name</label>
                      <input
                        data-testid="wizard-display-name"
                        value={form.displayName}
                        onChange={e => {
                          const val = e.target.value;
                          const nextSlug = slugTouched ? form.slug : val.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
                          const nextAgent = agentTouched ? form.smartAgentName : deriveSmartAgentName(val);
                          setForm({ ...form, displayName: val, slug: nextSlug, smartAgentName: nextAgent });
                        }}
                        placeholder="ABC Travel DMC"
                        className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm"
                      />
                    </div>
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                      <div>
                        <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Workspace Slug</label>
                        <input
                          data-testid="wizard-slug"
                          value={form.slug}
                          onChange={e => { setSlugTouched(true); setForm({ ...form, slug: e.target.value }); }}
                          placeholder="abc"
                          className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm font-mono"
                        />
                        <div className="text-[11px] text-blue-600 dark:text-blue-400 font-mono mt-1">
                          Login URL: /{form.slug || 'slug'}/login
                        </div>
                      </div>
                      <div>
                        <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Smart Agent Name</label>
                        <input
                          data-testid="wizard-smart-agent"
                          value={form.smartAgentName}
                          onChange={e => { setAgentTouched(true); setForm({ ...form, smartAgentName: e.target.value }); }}
                          placeholder="ABC Smart Agent"
                          className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm"
                        />
                      </div>
                    </div>
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Organization Logo (PNG, JPG, SVG, WEBP — max 2 MB)</label>
                      <div className="mt-1 flex items-center gap-3 p-3 rounded-xl border border-dashed border-slate-300 dark:border-slate-700">
                        {wizardLogoPreview ? (
                          <img src={wizardLogoPreview} alt="Logo Preview" className="h-10 max-w-[120px] object-contain rounded bg-slate-100 dark:bg-slate-800 p-1" />
                        ) : (
                          <div className="w-10 h-10 rounded-lg bg-slate-100 dark:bg-slate-800 flex items-center justify-center text-slate-400"><Upload className="w-4 h-4" /></div>
                        )}
                        <label className="px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-slate-700 text-white text-xs font-semibold cursor-pointer inline-flex items-center gap-1.5">
                          <Upload className="w-3.5 h-3.5" /> Choose Logo
                          <input
                            type="file"
                            data-testid="wizard-logo-input"
                            accept=".png,.jpg,.jpeg,.svg,.webp"
                            className="hidden"
                            onChange={e => {
                              const f = e.target.files?.[0] || null;
                              setWizardLogoFile(f);
                              if (f) {
                                const reader = new FileReader();
                                reader.onload = () => setWizardLogoPreview(String(reader.result || ''));
                                reader.readAsDataURL(f);
                              } else {
                                setWizardLogoPreview(null);
                              }
                            }}
                          />
                        </label>
                        {wizardLogoFile && <span className="text-xs text-slate-500 truncate">{wizardLogoFile.name}</span>}
                      </div>
                    </div>
                    <div>
                      <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">Optional Custom Domain</label>
                      <input value={form.customDomain} onChange={e => setForm({ ...form, customDomain: e.target.value })} placeholder="erp.abc-travel.com" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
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
                      <input data-testid="wizard-admin-email" type="email" value={form.adminEmail} onChange={e => setForm({ ...form, adminEmail: e.target.value })} placeholder="admin@abc-travel.com" className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                    <div>
                      <label className="text-xs font-semibold">Initial Password</label>
                      <input data-testid="wizard-admin-password" type="password" value={form.adminPassword} onChange={e => setForm({ ...form, adminPassword: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
                    </div>
                    <label className="flex items-center gap-2.5 p-3 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-xs cursor-pointer">
                      <input
                        type="checkbox"
                        data-testid="wizard-seed-demo"
                        checked={form.seedDemoData}
                        onChange={e => setForm({ ...form, seedDemoData: e.target.checked })}
                        className="rounded"
                      />
                      <span><strong>Seed Demo Workspace</strong> (4 projects, 22 tours, 5 role accounts &amp; 8 private AI KB docs)</span>
                    </label>
                  </div>
                )}

                <div className="flex justify-between pt-3 border-t border-slate-200 dark:border-slate-800">
                  <button disabled={wizardStep === 1} onClick={() => setWizardStep(s => s - 1)} className="px-4 py-2 rounded-xl border border-slate-300 dark:border-slate-700 text-sm disabled:opacity-40 cursor-pointer">Back</button>
                  {wizardStep < 4 ? (
                    <button onClick={() => setWizardStep(s => s + 1)} className="px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold cursor-pointer">Next Step</button>
                  ) : (
                    <button data-testid="wizard-submit-btn" disabled={provisioning} onClick={handleProvision} className="px-5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-sm font-semibold inline-flex items-center gap-2 cursor-pointer">
                      {provisioning && <Loader2 className="w-4 h-4 animate-spin" />} Provision Organization
                    </button>
                  )}
                </div>
              </>
            )}
          </div>
        </div>
      )}

      {/* Row Branding Edit Drawer */}
      {editTarget && (
        <div className="fixed inset-0 z-[80] bg-slate-950/70 flex justify-end">
          <div className="bg-white dark:bg-slate-900 border-l border-slate-200 dark:border-slate-800 w-full max-w-md p-6 space-y-5 h-full overflow-y-auto shadow-2xl">
            <div className="flex items-center justify-between">
              <h2 className="text-lg font-bold text-slate-900 dark:text-white">Edit Branding — {editTarget.slug}</h2>
              <button onClick={() => setEditTarget(null)} className="p-1 rounded-lg hover:bg-slate-100 dark:hover:bg-slate-800 cursor-pointer"><X className="w-5 h-5" /></button>
            </div>

            <div className="p-4 rounded-xl border border-slate-200 dark:border-slate-700 space-y-3">
              <div className="text-xs font-semibold text-slate-500 uppercase">Organization Logo</div>
              <div className="flex items-center gap-3">
                <img
                  src={editTarget.logoUrl || '/dmsagent-ai-icon-badge.png'}
                  alt={editTarget.displayName}
                  onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                  className="h-12 max-w-[140px] object-contain rounded bg-slate-100 dark:bg-slate-800 p-1.5"
                />
                <div className="flex flex-col gap-2">
                  <label className="px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-blue-600 text-white text-xs font-semibold inline-flex items-center gap-1.5 cursor-pointer">
                    {editLogoBusy ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Upload className="w-3.5 h-3.5" />} Upload Logo
                    <input type="file" accept=".png,.jpg,.jpeg,.svg,.webp" onChange={handleEditLogoUpload} className="hidden" />
                  </label>
                  <button
                    onClick={handleEditLogoRemove}
                    disabled={editLogoBusy}
                    className="px-3 py-1.5 rounded-lg bg-rose-500/10 text-rose-600 text-xs font-semibold inline-flex items-center gap-1.5 cursor-pointer"
                  >
                    <Trash2 className="w-3.5 h-3.5" /> Remove Logo
                  </button>
                </div>
              </div>
            </div>

            <div className="space-y-3">
              <div>
                <label className="text-xs font-semibold text-slate-500">Display Name</label>
                <input value={editForm.displayName} onChange={e => setEditForm({ ...editForm, displayName: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
              </div>
              <div>
                <label className="text-xs font-semibold text-slate-500">Smart Agent Name</label>
                <input value={editForm.smartAgentName} onChange={e => setEditForm({ ...editForm, smartAgentName: e.target.value })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
              </div>
              <div className="grid grid-cols-3 gap-2">
                <label className="text-xs font-semibold">Primary <input type="color" value={editForm.primaryColor} onChange={e => setEditForm({ ...editForm, primaryColor: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
                <label className="text-xs font-semibold">Accent <input type="color" value={editForm.accentColor} onChange={e => setEditForm({ ...editForm, accentColor: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
                <label className="text-xs font-semibold">Sidebar <input type="color" value={editForm.sidebarBg} onChange={e => setEditForm({ ...editForm, sidebarBg: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
              </div>
            </div>

            <div className="flex justify-end gap-2 pt-3 border-t border-slate-200 dark:border-slate-800">
              <button onClick={() => setEditTarget(null)} className="px-4 py-2 rounded-xl border border-slate-300 dark:border-slate-700 text-sm cursor-pointer">Cancel</button>
              <button disabled={editSaving} onClick={saveEditBranding} className="px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold inline-flex items-center gap-1.5 cursor-pointer">
                {editSaving && <Loader2 className="w-4 h-4 animate-spin" />} Save Branding
              </button>
            </div>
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
