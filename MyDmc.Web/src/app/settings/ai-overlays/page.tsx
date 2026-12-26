"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { Sparkles, Play, RotateCcw, Save, Loader2 } from 'lucide-react';

export default function AiOverlaysStudioPage() {
  const [skills, setSkills] = useState<any[]>([]);
  const [selectedSkill, setSelectedSkill] = useState('WorkflowStatusAdvisor');
  const [hydrated, setHydrated] = useState<any>(null);
  const [versions, setVersions] = useState<any[]>([]);
  const [form, setForm] = useState({ systemPromptAppend: '', blockedPatternsRegex: '' });
  const [sandboxPrompt, setSandboxPrompt] = useState('Explain my active workflow statuses.');
  const [sandboxResult, setSandboxResult] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const loadSkill = async (skillKey: string) => {
    const [ovRes, hyRes] = await Promise.all([
      fetch(`${getApiUrl()}/ai/overlays/${skillKey}`),
      fetch(`${getApiUrl()}/ai/workspace/hydrated-context`),
    ]);
    if (ovRes.ok) setVersions(await ovRes.json());
    if (hyRes.ok) setHydrated(await hyRes.json());
  };

  useEffect(() => {
    (async () => {
      const sRes = await fetch(`${getApiUrl()}/ai/skills`);
      if (sRes.ok) setSkills(await sRes.json());
      await loadSkill(selectedSkill);
      setLoading(false);
    })();
  }, []);

  const changeSkill = async (k: string) => {
    setSelectedSkill(k);
    setSandboxResult(null);
    await loadSkill(k);
  };

  const publishOverlay = async () => {
    setNotice(null);
    const res = await fetch(`${getApiUrl()}/ai/overlays/${selectedSkill}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(form)
    });
    if (res.ok) {
      const ov = await res.json();
      setNotice(`Published ${selectedSkill} overlay v${ov.version} (<30s single-tenant hotfix).`);
      await loadSkill(selectedSkill);
    }
  };

  const rollback = async (version: number) => {
    await fetch(`${getApiUrl()}/ai/overlays/${selectedSkill}/rollback/${version}`, { method: 'POST' });
    setNotice(`Rolled back ${selectedSkill} overlay to v${version}.`);
    await loadSkill(selectedSkill);
  };

  const runDrySandbox = async () => {
    const res = await fetch(`${getApiUrl()}/ai/skills/${selectedSkill}/execute`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ skillKey: selectedSkill, prompt: sandboxPrompt, dryRun: true })
    });
    if (res.ok) setSandboxResult(await res.json());
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading AI Overlay Studio...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><Sparkles className="w-6 h-6 text-fuchsia-600" /> AI Skill Overlay Studio &amp; Prompt Sandbox</h1>
          <p className="text-sm text-slate-500">Zero-redeploy per-tenant AI hotfixes with &lt;260-token hydrated YAML preview, dry-run sandbox &amp; 1-click rollback.</p>
        </div>
        <button onClick={publishOverlay} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-fuchsia-600 text-white text-sm font-semibold cursor-pointer"><Save className="w-4 h-4" /> Publish Overlay</button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-3 text-xs">
          <label className="block space-y-1">
            <span className="font-bold">Target Platform Skill</span>
            <select value={selectedSkill} onChange={e => changeSkill(e.target.value)} className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent font-semibold">
              {skills.map(s => <option key={s.skillKey} value={s.skillKey}>{s.displayName} ({s.skillKey})</option>)}
            </select>
          </label>
          <label className="block space-y-1">
            <span className="font-bold">System Prompt Append (Tenant Hotfix)</span>
            <textarea rows={3} value={form.systemPromptAppend} onChange={e => setForm({ ...form, systemPromptAppend: e.target.value })} placeholder="e.g. Always cite GBP pricing and require 24h hotel confirmation." className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
          </label>
          <label className="block space-y-1">
            <span className="font-bold">Blocked Patterns Regex (Optional)</span>
            <input value={form.blockedPatternsRegex} onChange={e => setForm({ ...form, blockedPatternsRegex: e.target.value })} placeholder="e.g. competitor-secret|discount-99" className="w-full px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent font-mono" />
          </label>

          <div className="pt-2 border-t border-slate-200 dark:border-slate-800 space-y-2">
            <div className="font-bold">Dry-Run Prompt Sandbox</div>
            <div className="flex gap-2">
              <input value={sandboxPrompt} onChange={e => setSandboxPrompt(e.target.value)} className="flex-1 px-3 py-2 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent" />
              <button onClick={runDrySandbox} className="inline-flex items-center gap-1 px-3 py-2 rounded-lg bg-slate-900 dark:bg-fuchsia-600 text-white font-semibold cursor-pointer"><Play className="w-3.5 h-3.5" /> Run</button>
            </div>
            {sandboxResult && (
              <div className="p-3 rounded-xl bg-slate-50 dark:bg-slate-800/60 space-y-1">
                <div className="font-mono text-[10px] text-slate-400">Tier: {sandboxResult.effectiveTier} · Overlay: {sandboxResult.overlayVersionApplied ?? 'none'} · Blocked: {String(sandboxResult.blockedByGuardrail)}</div>
                <div className="font-medium">{sandboxResult.answer}</div>
              </div>
            )}
          </div>
        </div>

        <div className="space-y-4">
          {hydrated && (
            <div className="bg-slate-950 text-emerald-300 rounded-2xl p-4 text-xs font-mono space-y-2">
              <div className="flex justify-between text-slate-400">
                <span>Hydrated Tenant YAML Context</span>
                <span>{hydrated.estimatedTokenCount} / 260 tokens</span>
              </div>
              <pre className="whitespace-pre-wrap">{hydrated.yamlBlock}</pre>
            </div>
          )}

          <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-2 text-xs">
            <div className="font-bold flex items-center gap-1"><RotateCcw className="w-3.5 h-3.5" /> Overlay Version History ({versions.length})</div>
            {versions.length === 0 ? <div className="text-slate-500">No tenant overlays yet — using platform defaults.</div> :
              versions.map(v => (
                <div key={v.id} className="flex items-center justify-between p-2 rounded-xl border border-slate-200 dark:border-slate-800">
                  <div><span className="font-mono font-bold">v{v.version}</span> · {v.status} · <span className="text-slate-500">{v.systemPromptAppend || '(empty)'}</span></div>
                  <button onClick={() => rollback(v.version)} className="px-2 py-1 rounded bg-slate-100 dark:bg-slate-800 font-semibold cursor-pointer">Rollback</button>
                </div>
              ))}
          </div>
        </div>
      </div>
    </div>
  );
}
