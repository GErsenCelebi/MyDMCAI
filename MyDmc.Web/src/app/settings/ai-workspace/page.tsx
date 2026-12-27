"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import {
  Brain, KeyRound, Save, Upload, AlertTriangle, CheckCircle2, Loader2, Database,
  ShieldCheck, GitCompare, History, RotateCcw, Copy, Trash2, Play, Plus, XCircle
} from 'lucide-react';

type StudioTab = 'proposals' | 'versions' | 'evaluations' | 'keys';

export default function AiWorkspaceSettingsPage() {
  const [config, setConfig] = useState<any>({
    routingTier: 'Tier1_PlatformManaged', byokProvider: 'None', byokApiKeyPlaintext: '',
    personaCurrency: 'EUR', defaultTargetMarginPct: 18, defaultLanguage: 'en',
    allowedCorridorsJson: '["EU-CENTRAL"]', hotelSourcingMode: 'MasterDataOnly'
  });
  const [usage, setUsage] = useState<any>(null);
  const [skills, setSkills] = useState<any[]>([]);
  const [docs, setDocs] = useState<any[]>([]);
  const [newDoc, setNewDoc] = useState({ namespace: 'SOP', sourceKey: '', title: '', content: '' });
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  // Sprint M11 (#74): ChatGPT Bridge & AI Governance Studio state
  const [bridgeAvailable, setBridgeAvailable] = useState(false);
  const [studioTab, setStudioTab] = useState<StudioTab>('proposals');
  const [proposals, setProposals] = useState<any[]>([]);
  const [selectedProposal, setSelectedProposal] = useState<any | null>(null);
  const [reviewNote, setReviewNote] = useState('');
  const [editedJson, setEditedJson] = useState('');
  const [versionsKbId, setVersionsKbId] = useState('');
  const [versions, setVersions] = useState<any[]>([]);
  const [evaluations, setEvaluations] = useState<any[]>([]);
  const [runningBenchmark, setRunningBenchmark] = useState(false);
  const [apiKeys, setApiKeys] = useState<any[]>([]);
  const [newKeyName, setNewKeyName] = useState('ChatGPT Custom GPT Bridge');
  const [newKeyRate, setNewKeyRate] = useState(60);
  const [mintedKey, setMintedKey] = useState<string | null>(null);

  const loadBridge = async () => {
    const headers = getAuthHeaders();
    const [pRes, eRes, kRes] = await Promise.all([
      fetch(`${getApiUrl()}/ai-bridge/proposals`, { headers }),
      fetch(`${getApiUrl()}/ai-bridge/evaluations`, { headers }),
      fetch(`${getApiUrl()}/ai-bridge/keys`, { headers }),
    ]);
    if (pRes.status === 403 && eRes.status === 403) {
      setBridgeAvailable(false);
      return;
    }
    setBridgeAvailable(true);
    if (pRes.ok) {
      const list = await pRes.json();
      setProposals(Array.isArray(list) ? list : []);
    }
    if (eRes.ok) {
      const list = await eRes.json();
      setEvaluations(Array.isArray(list) ? list : []);
    }
    if (kRes.ok) {
      const list = await kRes.json();
      setApiKeys(Array.isArray(list) ? list : []);
    }
  };

  const load = async () => {
    setLoading(true);
    try {
      const headers = getAuthHeaders();
      const [cRes, uRes, sRes, dRes] = await Promise.all([
        fetch(`${getApiUrl()}/ai/workspace/config`, { headers }),
        fetch(`${getApiUrl()}/ai/workspace/usage`, { headers }),
        fetch(`${getApiUrl()}/ai/skills`, { headers }),
        fetch(`${getApiUrl()}/ai/kb/tenant-documents`, { headers }),
      ]);
      if (cRes.ok) { const d = await cRes.json(); setConfig({ ...d, byokApiKeyPlaintext: '' }); }
      if (uRes.ok) setUsage(await uRes.json());
      if (sRes.ok) setSkills(await sRes.json());
      if (dRes.ok) setDocs(await dRes.json());
      await loadBridge();
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const saveConfig = async () => {
    setNotice(null);
    const res = await fetch(`${getApiUrl()}/ai/workspace/config`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
      body: JSON.stringify(config)
    });
    setNotice(res.ok ? 'Saved AI Workspace configuration & encrypted BYOK key.' : 'Failed to save configuration.');
    await load();
  };

  const uploadDoc = async () => {
    if (!newDoc.sourceKey || !newDoc.title || !newDoc.content) return;
    const res = await fetch(`${getApiUrl()}/ai/kb/tenant-documents`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
      body: JSON.stringify(newDoc)
    });
    if (res.ok) {
      setNotice(`Indexed private document '${newDoc.title}' (1536-byte fp16 vector).`);
      setNewDoc({ namespace: 'SOP', sourceKey: '', title: '', content: '' });
      await load();
    }
  };

  const handleApproveProposal = async (id: number) => {
    const res = await fetch(`${getApiUrl()}/ai-bridge/proposals/${id}/approve`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
      body: JSON.stringify({
        reviewNote: reviewNote || 'Approved from AI Governance Studio',
        editedProposedContentJson: editedJson || undefined
      })
    });
    const body = await res.json().catch(() => ({}));
    if (res.ok) {
      setNotice(`Approved proposal #${id} (created immutable version v${body.versionNumber}).`);
      setSelectedProposal(null);
      setReviewNote('');
      setEditedJson('');
      if (body.proposal?.targetKnowledgeItemId) {
        setVersionsKbId(String(body.proposal.targetKnowledgeItemId));
        void fetchVersions(body.proposal.targetKnowledgeItemId);
      }
      await loadBridge();
    } else {
      setNotice(body.error || 'Failed to approve proposal.');
    }
  };

  const handleRejectProposal = async (id: number) => {
    const res = await fetch(`${getApiUrl()}/ai-bridge/proposals/${id}/reject`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
      body: JSON.stringify({ reviewNote: reviewNote || 'Rejected in AI Governance Studio' })
    });
    if (res.ok) {
      setNotice(`Rejected proposal #${id}. Feedback recorded for external AI.`);
      setSelectedProposal(null);
      setReviewNote('');
      await loadBridge();
    }
  };

  const fetchVersions = async (kbId: number | string) => {
    if (!kbId) return;
    const res = await fetch(`${getApiUrl()}/ai-bridge/kb/${kbId}/versions`, { headers: getAuthHeaders() });
    if (res.ok) setVersions(await res.json());
  };

  const handleRollback = async (kbId: number, version: number) => {
    const res = await fetch(`${getApiUrl()}/ai-bridge/kb/${kbId}/rollback/${version}`, {
      method: 'POST',
      headers: getAuthHeaders()
    });
    const body = await res.json().catch(() => ({}));
    if (res.ok) {
      setNotice(`Rolled back KB #${kbId} to snapshot v${version} (recorded as v${body.newVersionNumber}).`);
      await fetchVersions(kbId);
    } else {
      setNotice(body.error || 'Rollback failed.');
    }
  };

  const handleRunBenchmark = async () => {
    setRunningBenchmark(true);
    try {
      const res = await fetch(`${getApiUrl()}/ai-bridge/evaluations/run-benchmark`, {
        method: 'POST',
        headers: getAuthHeaders()
      });
      if (res.ok) {
        const body = await res.json();
        setNotice(`Executed ${body.executed}-domain dry-run benchmark suite.`);
        await loadBridge();
      }
    } finally {
      setRunningBenchmark(false);
    }
  };

  const handleMintKey = async () => {
    const res = await fetch(`${getApiUrl()}/ai-bridge/keys`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
      body: JSON.stringify({ name: newKeyName || 'ChatGPT Bridge Key', rateLimitPerMinute: newKeyRate })
    });
    const body = await res.json().catch(() => ({}));
    if (res.ok) {
      setMintedKey(body.plaintextKey);
      setNotice('Bridge API key minted! Copy it now — it will never be shown again.');
      await loadBridge();
    }
  };

  const handleRevokeKey = async (id: number) => {
    const res = await fetch(`${getApiUrl()}/ai-bridge/keys/${id}`, { method: 'DELETE', headers: getAuthHeaders() });
    if (res.ok) {
      setNotice(`Revoked bridge API key #${id}.`);
      await loadBridge();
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

      {notice && <div data-testid="ai-workspace-notice" className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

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

      {/* Sprint M11 (#74): ChatGPT Bi-Directional Bridge & AI Governance Studio */}
      {bridgeAvailable && (
        <section
          data-testid="ai-governance-studio"
          className="bg-white dark:bg-slate-900 border border-indigo-200 dark:border-indigo-900/60 rounded-2xl p-5 space-y-4"
        >
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h2 className="text-base font-extrabold flex items-center gap-2 text-indigo-700 dark:text-indigo-300">
                <ShieldCheck className="w-5 h-5" /> ChatGPT Bridge &amp; AI Governance Studio
              </h2>
              <p className="text-xs text-slate-500">
                Human-in-the-loop approval inbox, immutable KB snapshots &amp; rollback, dry-run evaluation scorecards, and tenant-bound API keys.
              </p>
            </div>
            <div className="flex flex-wrap gap-1.5 text-xs">
              {([
                ['proposals', `Approval Inbox (${proposals.filter(p => p.status === 'Pending').length})`, GitCompare],
                ['versions', 'KB Versions & Rollback', History],
                ['evaluations', `Evaluations (${evaluations.length})`, Play],
                ['keys', `API Key Vault (${apiKeys.filter(k => !k.isRevoked).length})`, KeyRound],
              ] as const).map(([key, label, Icon]) => (
                <button
                  key={key}
                  type="button"
                  data-testid={`studio-tab-${key}`}
                  onClick={() => setStudioTab(key)}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg font-semibold cursor-pointer ${
                    studioTab === key
                      ? 'bg-indigo-600 text-white'
                      : 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 hover:bg-slate-200'
                  }`}
                >
                  <Icon className="w-3.5 h-3.5" /> {label}
                </button>
              ))}
            </div>
          </div>

          {studioTab === 'proposals' && (
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4 text-xs">
              <div className="space-y-2 max-h-80 overflow-y-auto">
                {proposals.length === 0 ? (
                  <div className="p-4 rounded-xl border border-dashed border-slate-300 dark:border-slate-700 text-slate-400">
                    No staged proposals yet. External ChatGPT Custom GPTs submit Pending proposals here for human review.
                  </div>
                ) : proposals.map((p: any) => (
                  <button
                    key={p.id}
                    type="button"
                    data-testid={`proposal-row-${p.id}`}
                    onClick={() => { setSelectedProposal(p); setEditedJson(p.proposedContentJson || '{}'); setReviewNote(''); }}
                    className={`w-full text-left p-3 rounded-xl border transition-colors cursor-pointer ${
                      selectedProposal?.id === p.id
                        ? 'border-indigo-500 bg-indigo-50/50 dark:bg-indigo-950/30'
                        : 'border-slate-200 dark:border-slate-800 hover:bg-slate-50 dark:hover:bg-slate-800/50'
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-bold truncate">{p.title}</span>
                      <span className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                        p.status === 'Approved' ? 'bg-emerald-500/15 text-emerald-600' :
                        p.status === 'Rejected' ? 'bg-rose-500/15 text-rose-600' :
                        'bg-amber-500/15 text-amber-600'
                      }`}>{p.status}</span>
                    </div>
                    <div className="text-[11px] text-slate-500 mt-1 flex flex-wrap gap-2">
                      <span className="font-mono">{p.proposalType}</span>
                      <span>· {p.classification}</span>
                      {p.resultingVersionNumber && <span className="text-emerald-600 font-semibold">· v{p.resultingVersionNumber}</span>}
                    </div>
                  </button>
                ))}
              </div>
              <div className="border border-slate-200 dark:border-slate-800 rounded-xl p-3 space-y-3">
                {selectedProposal ? (
                  <>
                    <div className="font-bold text-sm">Diff Review: {selectedProposal.title}</div>
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                      <div>
                        <div className="text-[10px] font-bold uppercase text-slate-400 mb-1">Current ERP Snapshot</div>
                        <pre className="p-2 rounded-lg bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-800 text-[10px] max-h-32 overflow-auto">{selectedProposal.currentErpSnapshotJson || '{}'}</pre>
                      </div>
                      <div>
                        <div className="text-[10px] font-bold uppercase text-indigo-500 mb-1">Proposed Content (Editable)</div>
                        <textarea
                          rows={6}
                          value={editedJson}
                          onChange={e => setEditedJson(e.target.value)}
                          className="w-full p-2 rounded-lg bg-slate-50 dark:bg-slate-950 border border-indigo-200 dark:border-indigo-800 font-mono text-[10px]"
                        />
                      </div>
                    </div>
                    <input
                      placeholder="Review note / rejection rationale..."
                      value={reviewNote}
                      onChange={e => setReviewNote(e.target.value)}
                      className="w-full px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent"
                    />
                    {selectedProposal.status === 'Pending' && (
                      <div className="flex gap-2">
                        <button
                          type="button"
                          data-testid="approve-proposal-btn"
                          onClick={() => handleApproveProposal(selectedProposal.id)}
                          className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-emerald-600 text-white font-bold cursor-pointer"
                        >
                          <CheckCircle2 className="w-3.5 h-3.5" /> Approve &amp; Publish Version
                        </button>
                        <button
                          type="button"
                          data-testid="reject-proposal-btn"
                          onClick={() => handleRejectProposal(selectedProposal.id)}
                          className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-rose-600 text-white font-bold cursor-pointer"
                        >
                          <XCircle className="w-3.5 h-3.5" /> Reject
                        </button>
                      </div>
                    )}
                  </>
                ) : (
                  <div className="py-10 text-center text-slate-400">Select a proposal from the left to inspect its diff and approve or reject.</div>
                )}
              </div>
            </div>
          )}

          {studioTab === 'versions' && (
            <div className="space-y-3 text-xs">
              <div className="flex gap-2">
                <input
                  type="number"
                  placeholder="Knowledge Item ID (e.g. 1)"
                  value={versionsKbId}
                  onChange={e => setVersionsKbId(e.target.value)}
                  className="px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent w-56"
                />
                <button
                  type="button"
                  onClick={() => fetchVersions(versionsKbId)}
                  className="px-3 py-1.5 rounded-lg bg-indigo-600 text-white font-semibold cursor-pointer"
                >
                  Load History
                </button>
              </div>
              <div className="space-y-2 max-h-64 overflow-y-auto">
                {versions.length === 0 ? (
                  <div className="text-slate-400 italic">No version snapshots loaded.</div>
                ) : versions.map((v: any) => (
                  <div key={v.id} className="p-3 rounded-xl border border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <span className="font-mono font-bold text-indigo-600 mr-2">v{v.versionNumber}</span>
                      <span className="font-semibold">{v.questionPattern}</span>
                      <div className="text-[11px] text-slate-500">{v.changeSource} · {v.changeSummary} · {v.createdByEmail}</div>
                    </div>
                    <button
                      type="button"
                      data-testid={`rollback-v${v.versionNumber}-btn`}
                      onClick={() => handleRollback(v.knowledgeItemId, v.versionNumber)}
                      className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-amber-500/15 text-amber-700 dark:text-amber-300 font-bold cursor-pointer"
                    >
                      <RotateCcw className="w-3 h-3" /> Rollback to v{v.versionNumber}
                    </button>
                  </div>
                ))}
              </div>
            </div>
          )}

          {studioTab === 'evaluations' && (
            <div className="space-y-3 text-xs">
              <div className="flex justify-between items-center">
                <span className="text-slate-500">Read-only dry-run probes across Finance, TourBudgeting &amp; Quotation.</span>
                <button
                  type="button"
                  data-testid="run-benchmark-suite-btn"
                  disabled={runningBenchmark}
                  onClick={handleRunBenchmark}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-indigo-600 text-white font-bold cursor-pointer"
                >
                  {runningBenchmark ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Play className="w-3.5 h-3.5" />}
                  Run Benchmark Suite
                </button>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="border-b border-slate-200 dark:border-slate-800 text-[10px] uppercase text-slate-400">
                      <th className="py-2 pr-3">Domain</th>
                      <th className="py-2 pr-3">Prompt</th>
                      <th className="py-2 pr-3">Alignment</th>
                      <th className="py-2 pr-3">Conflicts</th>
                      <th className="py-2 pr-3">Latency</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                    {evaluations.map((ev: any) => (
                      <tr key={ev.id}>
                        <td className="py-2 pr-3 font-bold">{ev.domain}</td>
                        <td className="py-2 pr-3 max-w-md truncate">{ev.prompt}</td>
                        <td className="py-2 pr-3 font-mono text-emerald-600 font-bold">{ev.alignmentScorePct}%</td>
                        <td className="py-2 pr-3 font-mono">{ev.conflictsDetected}</td>
                        <td className="py-2 pr-3 font-mono text-slate-400">{ev.latencyMs}ms</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {studioTab === 'keys' && (
            <div className="space-y-3 text-xs">
              <div className="flex flex-wrap items-center gap-2">
                <input
                  value={newKeyName}
                  onChange={e => setNewKeyName(e.target.value)}
                  placeholder="Key label (e.g. ChatGPT Custom GPT)"
                  className="px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent flex-1 min-w-[200px]"
                />
                <input
                  type="number"
                  value={newKeyRate}
                  onChange={e => setNewKeyRate(Number(e.target.value) || 60)}
                  className="px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-transparent w-24"
                  title="Rate limit / min"
                />
                <button
                  type="button"
                  data-testid="mint-bridge-key-btn"
                  onClick={handleMintKey}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-indigo-600 text-white font-bold cursor-pointer"
                >
                  <Plus className="w-3.5 h-3.5" /> Mint API Key
                </button>
                <button
                  type="button"
                  onClick={() => navigator.clipboard?.writeText(`${window.location.origin}${getApiUrl()}/ai-bridge/openapi.json`)}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-slate-100 dark:bg-slate-800 font-semibold cursor-pointer"
                >
                  <Copy className="w-3.5 h-3.5" /> Copy OpenAPI 3.1 URL
                </button>
              </div>
              {mintedKey && (
                <div data-testid="minted-bridge-key-banner" className="p-3 rounded-xl bg-amber-500/10 border border-amber-500/40 space-y-1">
                  <div className="font-bold text-amber-700 dark:text-amber-300">Copy this Bridge API Key now (shown once only):</div>
                  <div className="font-mono text-[11px] break-all select-all">{mintedKey}</div>
                </div>
              )}
              <div className="divide-y divide-slate-100 dark:divide-slate-800">
                {apiKeys.map((k: any) => (
                  <div key={k.id} className="py-2 flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <span className="font-bold mr-2">{k.name}</span>
                      <span className="font-mono text-slate-400">{k.keyPrefix}…</span>
                      <span className="ml-2 text-[10px] text-slate-500">{k.rateLimitPerMinute}/min · {k.isRevoked ? 'REVOKED' : 'ACTIVE'}</span>
                    </div>
                    {!k.isRevoked && (
                      <button
                        type="button"
                        onClick={() => handleRevokeKey(k.id)}
                        className="inline-flex items-center gap-1 px-2 py-1 rounded bg-rose-500/10 text-rose-600 font-semibold cursor-pointer"
                      >
                        <Trash2 className="w-3 h-3" /> Revoke
                      </button>
                    )}
                  </div>
                ))}
              </div>
            </div>
          )}
        </section>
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
