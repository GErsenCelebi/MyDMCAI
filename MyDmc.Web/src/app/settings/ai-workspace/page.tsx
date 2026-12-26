"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { Brain, KeyRound, Save, Upload, AlertTriangle, CheckCircle2, Loader2, Database } from 'lucide-react';

export default function AiWorkspaceSettingsPage() {
  const [config, setConfig] = useState<any>({ routingTier: 'Tier1_PlatformManaged', byokProvider: 'None', byokApiKeyPlaintext: '', personaCurrency: 'EUR', defaultTargetMarginPct: 18, defaultLanguage: 'en', allowedCorridorsJson: '["EU-CENTRAL"]', hotelSourcingMode: 'MasterDataOnly' });
  const [usage, setUsage] = useState<any>(null);
  const [skills, setSkills] = useState<any[]>([]);
  const [docs, setDocs] = useState<any[]>([]);
  const [newDoc, setNewDoc] = useState({ namespace: 'SOP', sourceKey: '', title: '', content: '' });
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const [cRes, uRes, sRes, dRes] = await Promise.all([
        fetch(`${getApiUrl()}/ai/workspace/config`),
        fetch(`${getApiUrl()}/ai/workspace/usage`),
        fetch(`${getApiUrl()}/ai/skills`),
        fetch(`${getApiUrl()}/ai/kb/tenant-documents`),
      ]);
      if (cRes.ok) { const d = await cRes.json(); setConfig({ ...d, byokApiKeyPlaintext: '' }); }
      if (uRes.ok) setUsage(await uRes.json());
      if (sRes.ok) setSkills(await sRes.json());
      if (dRes.ok) setDocs(await dRes.json());
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const saveConfig = async () => {
    setNotice(null);
    const res = await fetch(`${getApiUrl()}/ai/workspace/config`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(config)
    });
    setNotice(res.ok ? 'Saved AI Workspace configuration & encrypted BYOK key.' : 'Failed to save configuration.');
    await load();
  };

  const uploadDoc = async () => {
    if (!newDoc.sourceKey || !newDoc.title || !newDoc.content) return;
    const res = await fetch(`${getApiUrl()}/ai/kb/tenant-documents`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(newDoc)
    });
    if (res.ok) {
      setNotice(`Indexed private document '${newDoc.title}' (1536-byte fp16 vector).`);
      setNewDoc({ namespace: 'SOP', sourceKey: '', title: '', content: '' });
      await load();
    }
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading AI Workspace...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><Brain className="w-6 h-6 text-violet-600" /> Tenant AI Workspace &amp; FinOps Vault</h1>
          <p className="text-sm text-slate-500">7 shared stateless AI skills over 6 strictly isolated tenant data planes with BYOK encryption &amp; quota guardrails.</p>
        </div>
        <button onClick={saveConfig} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-violet-600 text-white text-sm font-semibold cursor-pointer"><Save className="w-4 h-4" /> Save Settings</button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      {/* FinOps Quota Burn Gauge */}
      {usage && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="text-sm font-bold">Monthly Token FinOps Burn Gauge ({usage.yearMonth})</div>
            <div className="text-xs font-mono">
              {usage.tier0FallbackActive ? (
                <span className="px-2 py-0.5 rounded-full bg-rose-500/15 text-rose-600 font-bold"><AlertTriangle className="w-3.5 h-3.5 inline mr-1" />Tier-0 Deterministic Fallback Active</span>
              ) : usage.softWarningActive ? (
                <span className="px-2 py-0.5 rounded-full bg-amber-500/15 text-amber-600 font-bold"><AlertTriangle className="w-3.5 h-3.5 inline mr-1" />80% Quota Warning</span>
              ) : (
                <span className="px-2 py-0.5 rounded-full bg-emerald-500/15 text-emerald-600 font-bold"><CheckCircle2 className="w-3.5 h-3.5 inline mr-1" />Healthy · {usage.routingTier}</span>
              )}
            </div>
          </div>
          <div className="w-full h-3 rounded-full bg-slate-100 dark:bg-slate-800 overflow-hidden">
            <div className={`h-full transition-all ${usage.tier0FallbackActive ? 'bg-rose-500' : usage.softWarningActive ? 'bg-amber-500' : 'bg-violet-600'}`} style={{ width: `${Math.min(100, usage.usagePct || 0)}%` }} />
          </div>
          <div className="text-xs text-slate-500 flex justify-between">
            <span>{usage.usedTokens.toLocaleString()} / {usage.monthlyTokenLimit.toLocaleString()} tokens ({usage.usagePct}%)</span>
            <span>Vision pages: {usage.usedVisionPages} / {usage.monthlyVisionPageLimit} · Est. ${usage.totalEstimatedCostUsd}</span>
          </div>
        </div>
      )}

      {/* 7-Skill Matrix */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
        {skills.map((s: any) => (
          <div key={s.skillKey} className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-1">
            <div className="flex items-center justify-between">
              <span className="font-bold text-sm">{s.displayName}</span>
              <span className="text-[10px] px-2 py-0.5 rounded-full bg-violet-500/10 text-violet-600 font-semibold">{s.category}</span>
            </div>
            <div className="text-xs text-slate-500">{s.description}</div>
            <div className="text-[10px] font-mono text-slate-400 pt-1">{s.skillKey} {s.activeOverlayVersion ? `· Overlay v${s.activeOverlayVersion}` : '· Platform Default'}</div>
          </div>
        ))}
      </div>

      {/* Routing Tier & Masked BYOK Vault */}
      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3 text-xs">
          <h2 className="text-sm font-bold flex items-center gap-2"><KeyRound className="w-4 h-4 text-amber-500" /> LLM Routing &amp; Encrypted BYOK Vault</h2>
          <label className="block space-y-1"><span>Routing Tier</span>
            <select value={config.routingTier} onChange={e => setConfig({ ...config, routingTier: e.target.value })} className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
              <option value="Tier0_Deterministic">Tier-0 Deterministic C# Core (0 tokens)</option>
              <option value="Tier1_PlatformManaged">Tier-1 Platform Managed Pool</option>
              <option value="Tier2_Byok">Tier-2 Enterprise Tenant BYOK (AES-256-GCM)</option>
            </select>
          </label>
          <div className="grid grid-cols-2 gap-2">
            <label className="block space-y-1"><span>BYOK Provider</span>
              <select value={config.byokProvider} onChange={e => setConfig({ ...config, byokProvider: e.target.value })} className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
                <option value="None">None</option><option value="Gemini">Google Gemini</option><option value="OpenAI">Azure / OpenAI</option><option value="Anthropic">Anthropic</option>
              </select>
            </label>
            <label className="block space-y-1"><span>Hotel Sourcing Mode</span>
              <select value={config.hotelSourcingMode} onChange={e => setConfig({ ...config, hotelSourcingMode: e.target.value })} className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent">
                <option value="MasterDataOnly">MasterData Only</option><option value="DataForSeo">DataForSEO Soft-Book</option><option value="RateHawk">RateHawk ETG v3</option>
              </select>
            </label>
          </div>
          <label className="block space-y-1"><span>BYOK API Key {config.byokKeyMask ? `(Saved: ${config.byokKeyMask})` : ''}</span>
            <input type="password" placeholder="Enter new key to encrypt & rotate..." value={config.byokApiKeyPlaintext} onChange={e => setConfig({ ...config, byokApiKeyPlaintext: e.target.value })} className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent font-mono" />
          </label>
        </div>

        {/* Private Tenant KB / SOP Uploader */}
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2 text-xs">
          <h2 className="text-sm font-bold flex items-center gap-2"><Database className="w-4 h-4 text-blue-600" /> Tenant Private SOP &amp; Vector Store ({docs.length})</h2>
          <div className="grid grid-cols-2 gap-2">
            <input placeholder="Source key (e.g. sop-vip-1)" value={newDoc.sourceKey} onChange={e => setNewDoc({ ...newDoc, sourceKey: e.target.value })} className="px-2 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
            <input placeholder="Title" value={newDoc.title} onChange={e => setNewDoc({ ...newDoc, title: e.target.value })} className="px-2 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
          </div>
          <textarea rows={2} placeholder="Private SOP text indexed strictly for this tenant (fp16 VARBINARY(1536))..." value={newDoc.content} onChange={e => setNewDoc({ ...newDoc, content: e.target.value })} className="w-full px-2 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
          <button onClick={uploadDoc} className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-blue-600 text-white font-semibold cursor-pointer"><Upload className="w-3.5 h-3.5" /> Index Private Document</button>
          <div className="max-h-24 overflow-y-auto space-y-1 pt-1">
            {docs.map((d: any) => (
              <div key={d.id} className="px-2 py-1 rounded bg-slate-50 dark:bg-slate-800 flex justify-between">
                <span className="font-semibold truncate">{d.title}</span>
                <span className="font-mono text-slate-400">{d.namespace}</span>
              </div>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
}
