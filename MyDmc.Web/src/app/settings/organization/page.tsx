"use client";

import React, { useEffect, useState } from 'react';
import { Palette, Globe, Save, CheckCircle2, Loader2, ShieldCheck, Upload } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';

export default function OrganizationBrandingPage() {
  const { refreshTenantBootstrap } = useTenantBootstrap();
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [uploadingLogo, setUploadingLogo] = useState(false);
  const [savedMsg, setSavedMsg] = useState<string | null>(null);
  const [domains, setDomains] = useState<any[]>([]);
  const [form, setForm] = useState({
    displayName: '', legalName: '', defaultCurrency: 'EUR', defaultTimezone: 'Europe/Prague',
    defaultLocale: 'en', customDomain: '',
    brandName: '', appTitle: '', subtitle: '', logoUrl: '/mydmc-logo.svg',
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
      setForm({
        displayName: data.displayName || '',
        legalName: data.legalName || '',
        defaultCurrency: data.defaultCurrency || 'EUR',
        defaultTimezone: data.defaultTimezone || 'Europe/Prague',
        defaultLocale: data.defaultLocale || 'en',
        customDomain: '',
        brandName: b.brandName || data.displayName || '',
        appTitle: b.appTitle || '',
        subtitle: b.subtitle || '',
        logoUrl: b.logoUrl || '/mydmc-logo.svg',
        primaryColor: b.primaryColor || '#2563eb',
        accentColor: b.accentColor || '#0ea5e9',
        sidebarBg: b.sidebarBg || '#0f172a',
        pdfHeaderText: b.pdfHeaderText || data.legalName || '',
        pdfFooterText: b.pdfFooterText || ''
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
      await refreshTenantBootstrap();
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
      await refreshTenantBootstrap();
    } catch (err: any) {
      setSavedMsg(err.message || 'Logo upload failed.');
    } finally {
      setUploadingLogo(false);
      e.target.value = '';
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

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading organization settings...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-6xl mx-auto w-full space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2">
            <Palette className="w-6 h-6 text-blue-600" /> Organization &amp; White-Label Branding
          </h1>
          <p className="text-sm text-slate-500">Customize your DMC identity, colors, PDF headers, currency, and custom domains.</p>
        </div>
        <button onClick={handleSave} disabled={saving} className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-sm font-semibold cursor-pointer">
          {saving ? <Loader2 className="w-4 h-4 animate-spin" /> : <Save className="w-4 h-4" />} Save &amp; Publish Live
        </button>
      </div>

      {savedMsg && <div className="px-4 py-2.5 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{savedMsg}</div>}

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        <div className="lg:col-span-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-4">
          <h2 className="font-bold text-sm uppercase text-slate-500">Identity &amp; Regional Settings</h2>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <input value={form.displayName} onChange={e => setForm({ ...form, displayName: e.target.value })} placeholder="Display Name" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.legalName} onChange={e => setForm({ ...form, legalName: e.target.value })} placeholder="Legal Entity Name" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.brandName} onChange={e => setForm({ ...form, brandName: e.target.value })} placeholder="Sidebar Brand Label" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <input value={form.appTitle} onChange={e => setForm({ ...form, appTitle: e.target.value })} placeholder="Browser Tab Title" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
            <div className="sm:col-span-2 flex flex-wrap items-center gap-3">
              <input value={form.logoUrl} onChange={e => setForm({ ...form, logoUrl: e.target.value })} placeholder="Logo URL (/mydmc-logo.svg)" className="flex-1 min-w-[200px] px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-sm" />
              <label className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-slate-900 dark:bg-slate-800 hover:bg-slate-700 text-white text-xs font-semibold cursor-pointer">
                {uploadingLogo ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Upload className="w-3.5 h-3.5" />}
                <span>Upload Logo</span>
                <input type="file" accept=".png,.jpg,.jpeg,.svg,.webp" onChange={handleLogoUpload} className="hidden" data-testid="upload-logo-input" />
              </label>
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

        {/* Live Preview Card */}
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-4">
          <h2 className="font-bold text-sm uppercase text-slate-500">Live White-Label Preview</h2>
          <div className="rounded-xl overflow-hidden border border-slate-200 dark:border-slate-700">
            <div style={{ backgroundColor: form.sidebarBg }} className="p-3 text-white flex items-center gap-2">
              <img src={form.logoUrl || '/mydmc-logo.svg'} alt="Preview" onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/mydmc-logo.svg'; }} className="w-6 h-6 object-contain rounded" />
              <div className="flex flex-col leading-tight">
                <span className="font-extrabold text-xs">MyDMC.ai</span>
                <span className="text-[10px] opacity-80">{form.brandName || form.displayName || 'Workspace'}</span>
              </div>
            </div>
            <div className="p-4 space-y-2">
              <div style={{ color: form.primaryColor }} className="font-bold text-xs uppercase tracking-wide">{form.pdfHeaderText || form.legalName || 'Itinerary Quote Header'}</div>
              <div className="text-xs text-slate-500">Sample Proposal &amp; Invoice PDF preview ({form.defaultCurrency})</div>
              <div style={{ backgroundColor: form.accentColor }} className="h-1.5 w-24 rounded-full" />
              <div className="text-[10px] text-slate-400 pt-2 border-t border-slate-100 dark:border-slate-800">{form.pdfFooterText || 'Powered by MyDMC.ai'}</div>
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
