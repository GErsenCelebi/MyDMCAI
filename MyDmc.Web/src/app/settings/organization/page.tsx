"use client";

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { Palette, Globe, Save, CheckCircle2, Loader2, ShieldCheck, Upload, Trash2, Plus, Copy, ExternalLink, Sparkles } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { useAuth } from '@/context/AuthContext';
import { useTenantBootstrap, deriveSmartAgentName } from '@/context/TenantBootstrapContext';

export default function OrganizationBrandingPage() {
  const { user } = useAuth();
  const { refreshTenantBootstrap } = useTenantBootstrap();
  const isSuperAdmin = user?.role?.toLowerCase() === 'superadmin';
  const origin = typeof window !== 'undefined' ? window.location.origin : '';

  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [uploadingLogo, setUploadingLogo] = useState(false);
  const [savedMsg, setSavedMsg] = useState<string | null>(null);
  const [slug, setSlug] = useState('');
  const [loginUrl, setLoginUrl] = useState('');
  const [domains, setDomains] = useState<any[]>([]);
  const [form, setForm] = useState({
    displayName: '', legalName: '', defaultCurrency: 'EUR', defaultTimezone: 'Europe/Prague',
    defaultLocale: 'en', customDomain: '',
    brandName: '', appTitle: '', smartAgentName: '', subtitle: '', logoUrl: '/mydmc-logo.svg',
    primaryColor: '#2563eb', accentColor: '#0ea5e9', sidebarBg: '#0f172a',
    pdfHeaderText: '', pdfFooterText: ''
  });

  const load = async () => {
    setLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/organization`);
      if (!res.ok) return;
      const data = await res.json();
      const b = data.branding || {};
      setSlug(data.slug || '');
      setLoginUrl(data.loginUrl || (data.slug ? `/${data.slug}/login` : ''));
      setForm({
        displayName: data.displayName || '',
        legalName: data.legalName || '',
        defaultCurrency: data.defaultCurrency || 'EUR',
        defaultTimezone: data.defaultTimezone || 'Europe/Prague',
        defaultLocale: data.defaultLocale || 'en',
        customDomain: '',
        brandName: b.brandName || data.displayName || '',
        appTitle: b.appTitle || data.displayName || '',
        smartAgentName: data.smartAgentName || b.smartAgentName || deriveSmartAgentName(data.displayName),
        subtitle: b.subtitle || '',
        logoUrl: b.logoUrl || '/mydmc-logo.svg',
        primaryColor: b.primaryColor || '#2563eb',
        accentColor: b.accentColor || '#0ea5e9',
        sidebarBg: b.sidebarBg || '#0f172a',
        pdfHeaderText: b.pdfHeaderText || data.legalName || '',
        pdfFooterText: b.pdfFooterText || data.displayName || ''
      });
      setDomains(data.domains || []);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const handleSave = async () => {
    setSaving(true);
    setSavedMsg(null);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/organization`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(form)
      });
      if (!res.ok) throw new Error('Failed to save organization branding.');
      const body = await res.json();
      setSavedMsg(`Published Branding v${body.publishedVersion} live.`);
      await refreshTenantBootstrap(slug || undefined);
      await load();
    } catch (e: any) {
      setSavedMsg(e.message);
    } finally {
      setSaving(false);
    }
  };

  const handleLogoUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setUploadingLogo(true);
    setSavedMsg(null);
    try {
      const fd = new FormData();
      fd.append('file', file);
      const res = await fetch(`${getApiUrl()}/tenant/organization/logo`, {
        method: 'POST',
        body: fd
      });
      if (!res.ok) {
        const err = await res.json().catch(() => ({ error: 'Logo upload failed.' }));
        throw new Error(err.error || 'Logo upload failed.');
      }
      const data = await res.json();
      setForm(prev => ({ ...prev, logoUrl: data.logoUrl }));
      setSavedMsg(`Uploaded new workspace logo (Branding v${data.publishedVersion}).`);
      await refreshTenantBootstrap(slug || undefined);
    } catch (err: any) {
      setSavedMsg(err.message || 'Logo upload failed.');
    } finally {
      setUploadingLogo(false);
      e.target.value = '';
    }
  };

  const handleRemoveLogo = async () => {
    setUploadingLogo(true);
    setSavedMsg(null);
    try {
      const res = await fetch(`${getApiUrl()}/tenant/organization/logo`, { method: 'DELETE' });
      if (!res.ok) {
        const err = await res.json().catch(() => ({ error: 'Logo removal failed.' }));
        throw new Error(err.error || 'Logo removal failed.');
      }
      const data = await res.json();
      setForm(prev => ({ ...prev, logoUrl: data.logoUrl }));
      setSavedMsg(`Logo reset to default fallback (Branding v${data.publishedVersion}).`);
      await refreshTenantBootstrap(slug || undefined);
    } catch (err: any) {
      setSavedMsg(err.message || 'Logo removal failed.');
    } finally {
      setUploadingLogo(false);
    }
  };

  const verifyDomain = async (hostname: string) => {
    await fetch(`${getApiUrl()}/tenant/organization/verify-domain`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ hostname })
    });
    await load();
  };

  const copyLoginUrl = () => {
    const full = `${origin}${loginUrl}`;
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      void navigator.clipboard.writeText(full);
    }
    setSavedMsg(`Copied unique login URL: ${full}`);
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading organization settings...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-6xl mx-auto w-full space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <Palette className="w-6 h-6 text-blue-600" /> Organization &amp; White-Label Branding
          </h1>
          <p className="text-sm text-slate-500">Customize your logo, Smart Agent persona, colors, PDF headers, currency, and custom domains.</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {isSuperAdmin && (
            <Link
              href="/platform/tenants?create=1"
              data-testid="org-add-new-cta"
              className="inline-flex items-center gap-2 px-3.5 py-2.5 rounded-xl bg-slate-900 dark:bg-slate-800 hover:bg-slate-700 text-white text-sm font-semibold"
            >
              <Plus className="w-4 h-4" /> Add New Organization
            </Link>
          )}
          <button
            data-testid="org-save-btn"
            onClick={handleSave}
            disabled={saving}
            className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-sm font-semibold cursor-pointer"
          >
            {saving ? <Loader2 className="w-4 h-4 animate-spin" /> : <Save className="w-4 h-4" />} Save &amp; Publish Live
          </button>
        </div>
      </div>

      {savedMsg && <div className="px-4 py-2.5 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{savedMsg}</div>}

      {/* Unique Login URL Bar */}
      {loginUrl && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 flex flex-wrap items-center justify-between gap-3">
          <div className="min-w-0">
            <div className="text-xs font-bold uppercase text-slate-500">Unique Organization Login URL</div>
            <div data-testid="org-login-url" className="text-sm font-mono text-blue-600 dark:text-blue-400 truncate mt-0.5">
              {`${origin}${loginUrl}`}
            </div>
          </div>
          <div className="flex items-center gap-2">
            <button onClick={copyLoginUrl} className="px-3 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 text-xs font-semibold inline-flex items-center gap-1.5 cursor-pointer">
              <Copy className="w-3.5 h-3.5" /> Copy URL
            </button>
            <a href={loginUrl} target="_blank" rel="noreferrer" className="px-3 py-1.5 rounded-lg bg-blue-600 text-white text-xs font-semibold inline-flex items-center gap-1.5">
              <ExternalLink className="w-3.5 h-3.5" /> Preview Login
            </a>
          </div>
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        <div className="lg:col-span-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-4">
          <h2 className="font-bold text-sm uppercase text-slate-500">Identity &amp; Regional Settings</h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <input value={form.displayName} onChange={e => setForm({ ...form, displayName: e.target.value })} placeholder="Display Name" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.legalName} onChange={e => setForm({ ...form, legalName: e.target.value })} placeholder="Legal Entity Name" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.brandName} onChange={e => setForm({ ...form, brandName: e.target.value })} placeholder="Brand Label" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.appTitle} onChange={e => setForm({ ...form, appTitle: e.target.value })} placeholder="Browser Tab Title" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <div className="sm:col-span-2">
              <label className="text-xs font-semibold text-slate-500 flex items-center gap-1 mb-1">
                <Sparkles className="w-3.5 h-3.5 text-purple-500" /> Smart Agent Name
              </label>
              <input
                data-testid="smart-agent-name-input"
                value={form.smartAgentName}
                onChange={e => setForm({ ...form, smartAgentName: e.target.value })}
                placeholder="e.g. Alpine Smart Agent"
                className="w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm"
              />
            </div>
            <div className="sm:col-span-2 flex flex-wrap items-center gap-2.5">
              <input value={form.logoUrl} onChange={e => setForm({ ...form, logoUrl: e.target.value })} placeholder="Logo URL (/mydmc-logo.svg)" className="flex-1 min-w-[200px] px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
              <label className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-slate-900 dark:bg-slate-800 hover:bg-slate-700 text-white text-xs font-semibold cursor-pointer">
                {uploadingLogo ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Upload className="w-3.5 h-3.5" />}
                <span>Upload Logo</span>
                <input type="file" accept=".png,.jpg,.jpeg,.svg,.webp" onChange={handleLogoUpload} className="hidden" data-testid="upload-logo-input" />
              </label>
              <button
                type="button"
                data-testid="remove-logo-btn"
                onClick={handleRemoveLogo}
                disabled={uploadingLogo}
                className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl bg-rose-500/10 hover:bg-rose-500/20 text-rose-600 text-xs font-semibold cursor-pointer"
              >
                <Trash2 className="w-3.5 h-3.5" /> Remove Logo
              </button>
            </div>
            <select value={form.defaultCurrency} onChange={e => setForm({ ...form, defaultCurrency: e.target.value })} className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-sm">
              <option value="EUR">EUR (€)</option>
              <option value="GBP">GBP (£)</option>
              <option value="USD">USD ($)</option>
              <option value="CZK">CZK (Kč)</option>
            </select>
          </div>
          <div className="grid grid-cols-3 gap-3">
            <label className="text-xs font-semibold">Primary Color <input type="color" value={form.primaryColor} onChange={e => setForm({ ...form, primaryColor: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
            <label className="text-xs font-semibold">Accent Color <input type="color" value={form.accentColor} onChange={e => setForm({ ...form, accentColor: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
            <label className="text-xs font-semibold">Sidebar BG <input type="color" value={form.sidebarBg} onChange={e => setForm({ ...form, sidebarBg: e.target.value })} className="block w-full h-9 mt-1 rounded cursor-pointer" /></label>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <input value={form.pdfHeaderText} onChange={e => setForm({ ...form, pdfHeaderText: e.target.value })} placeholder="PDF Header Text" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.pdfFooterText} onChange={e => setForm({ ...form, pdfFooterText: e.target.value })} placeholder="PDF Footer Text" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
          </div>
        </div>

        {/* Live Logo-Only Top-Right Preview Card */}
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-4">
          <h2 className="font-bold text-sm uppercase text-slate-500">Top-Right Header Preview</h2>
          <div className="rounded-xl overflow-hidden border border-slate-200 dark:border-slate-700">
            <div style={{ backgroundColor: form.sidebarBg }} className="h-12 px-4 flex items-center justify-end">
              <img
                src={form.logoUrl || '/mydmc-logo.svg'}
                alt="Preview"
                onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/mydmc-logo.svg'; }}
                className="h-7 max-w-[140px] object-contain rounded"
              />
            </div>
            <div className="p-4 space-y-2">
              <div style={{ color: form.primaryColor }} className="font-bold text-xs uppercase tracking-wide">{form.pdfHeaderText || form.legalName || 'Itinerary Quote Header'}</div>
              <div className="text-xs text-slate-500">Smart Agent: <strong>{form.smartAgentName || deriveSmartAgentName(form.displayName)}</strong></div>
              <div className="text-xs text-slate-500">Currency: {form.defaultCurrency}</div>
              <div style={{ backgroundColor: form.accentColor }} className="h-1.5 w-24 rounded-full" />
              <div className="text-[10px] text-slate-400 pt-2 border-t border-slate-100 dark:border-slate-800">{form.pdfFooterText || form.displayName}</div>
            </div>
          </div>
        </div>
      </div>

      {/* Custom Domains Panel */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-3">
        <h2 className="font-bold text-sm uppercase text-slate-500 flex items-center gap-2"><Globe className="w-4 h-4" /> Custom Domains &amp; DNS Verification</h2>
        <div className="flex gap-2">
          <input value={form.customDomain} onChange={e => setForm({ ...form, customDomain: e.target.value })} placeholder="Add custom domain (e.g. erp.your-dmc.com)" className="flex-1 px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
          <button onClick={handleSave} className="px-4 py-2 rounded-xl bg-slate-900 dark:bg-blue-600 text-white text-sm font-semibold cursor-pointer">Add Domain</button>
        </div>
        <div className="divide-y divide-slate-100 dark:divide-slate-800">
          {domains.map(d => (
            <div key={d.id} className="py-2.5 flex flex-wrap items-center justify-between gap-2 text-sm">
              <div>
                <span className="font-mono font-semibold">{d.hostname}</span>
                <span className="ml-2 text-xs text-slate-400">CNAME → {d.cnameTarget}</span>
              </div>
              {d.isVerified ? (
                <span className="inline-flex items-center gap-1 text-xs font-semibold text-emerald-600"><CheckCircle2 className="w-3.5 h-3.5" /> Verified</span>
              ) : (
                <button onClick={() => verifyDomain(d.hostname)} className="inline-flex items-center gap-1 text-xs font-semibold text-blue-600 hover:underline cursor-pointer"><ShieldCheck className="w-3.5 h-3.5" /> Verify Domain</button>
              )}
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
