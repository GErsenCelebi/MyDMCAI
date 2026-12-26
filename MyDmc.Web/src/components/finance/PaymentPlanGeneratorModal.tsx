"use client";

import React, { useEffect, useState, useMemo } from 'react';
import { X, Layers, Sparkles, Loader2, Plus, Trash2 } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import NumericInput from '@/components/ui/NumericInput';

interface TemplateRule {
  sequenceNo: number;
  label: string;
  milestoneStage: string;
  percentage: number;
  anchorType: number;
  offsetDays: number;
}

interface PlanTemplate {
  id: number;
  name: string;
  direction: number;
  isDefault: boolean;
  rules: TemplateRule[];
}

export interface PaymentPlanGeneratorModalProps {
  isOpen: boolean;
  onClose: () => void;
  tourId: number;
  defaultDirection: 'AR' | 'AP';
  contractedRevenue: number;
  onGenerated: () => void;
}

export default function PaymentPlanGeneratorModal({
  isOpen,
  onClose,
  tourId,
  defaultDirection,
  contractedRevenue,
  onGenerated,
}: PaymentPlanGeneratorModalProps) {
  const [direction, setDirection] = useState<'AR' | 'AP'>(defaultDirection);
  const [templates, setTemplates] = useState<PlanTemplate[]>([]);
  const [selectedTemplateId, setSelectedTemplateId] = useState<number | ''>('');
  const [useCustom, setUseCustom] = useState(false);
  const [customSplits, setCustomSplits] = useState([
    { label: 'Booking Deposit', milestoneStage: 'Deposit', percentage: 30, anchorType: 2, offsetDays: -30 },
    { label: 'Final Balance', milestoneStage: 'FinalBalance', percentage: 70, anchorType: 2, offsetDays: -7 },
  ]);
  const [replacePending, setReplacePending] = useState(true);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setDirection(defaultDirection);
    setUseCustom(false);
    setError(null);
  }, [defaultDirection, isOpen]);

  useEffect(() => {
    if (!isOpen) return;
    const dirNum = direction === 'AR' ? 1 : 2;
    setLoading(true);
    fetch(`${getApiUrl()}/payment-plans/templates?direction=${dirNum}`, {
      headers: getAuthHeaders(),
    })
      .then((r) => (r.ok ? r.json() : []))
      .then((data: PlanTemplate[]) => {
        const list = Array.isArray(data) ? data : [];
        setTemplates(list);
        const def = list.find((t) => t.isDefault) || list[0];
        setSelectedTemplateId(def ? def.id : '');
      })
      .catch(() => setTemplates([]))
      .finally(() => setLoading(false));
  }, [isOpen, direction]);

  const activeTemplate = useMemo(
    () => templates.find((t) => t.id === selectedTemplateId) || null,
    [templates, selectedTemplateId]
  );

  const customTotalPct = useMemo(
    () => customSplits.reduce((s, r) => s + Number(r.percentage || 0), 0),
    [customSplits]
  );

  const handleGenerate = async () => {
    setError(null);
    if (direction === 'AR' && useCustom && Math.abs(customTotalPct - 100) > 0.05) {
      setError(`Custom split percentages must sum to 100% (currently ${customTotalPct.toFixed(2)}%).`);
      return;
    }

    setSaving(true);
    try {
      const endpoint =
        direction === 'AR'
          ? `${getApiUrl()}/tours/${tourId}/payment-plans/generate-ar`
          : `${getApiUrl()}/tours/${tourId}/payment-plans/generate-ap`;

      const body =
        direction === 'AR'
          ? {
              templateId: !useCustom && selectedTemplateId ? Number(selectedTemplateId) : null,
              customSplits: useCustom ? customSplits : null,
              replacePending,
            }
          : {
              templateId: selectedTemplateId ? Number(selectedTemplateId) : null,
              replacePending,
            };

      const res = await fetch(endpoint, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify(body),
      });

      if (!res.ok) {
        const errData = await res.json().catch(() => null);
        throw new Error(errData?.error || errData?.message || `Request failed (${res.status})`);
      }

      onGenerated();
      onClose();
    } catch (e: any) {
      setError(e?.message || 'Failed to generate payment schedule.');
    } finally {
      setSaving(false);
    }
  };

  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/60 backdrop-blur-xs flex items-center justify-center p-4">
      <div
        data-testid="payment-plan-generator-modal"
        className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl shadow-2xl w-full max-w-xl overflow-hidden"
      >
        <div className="px-5 py-3.5 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between bg-slate-50 dark:bg-slate-800/50">
          <div className="flex items-center gap-2">
            <Layers className="w-4 h-4 text-blue-600" />
            <h3 className="text-sm font-extrabold text-slate-800 dark:text-white">
              {direction === 'AR'
                ? 'Generate Client AR Payment Plan'
                : 'Auto-Schedule Supplier AP from Services'}
            </h3>
          </div>
          <button type="button" onClick={onClose} className="text-slate-400 hover:text-slate-700">
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="p-5 space-y-4 text-xs">
          <div className="flex gap-2">
            <button
              type="button"
              onClick={() => setDirection('AR')}
              className={`flex-1 py-2 rounded-xl font-bold border ${
                direction === 'AR'
                  ? 'bg-emerald-600 text-white border-emerald-600'
                  : 'bg-slate-50 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700'
              }`}
            >
              Client AR Receivables (€{contractedRevenue.toLocaleString()})
            </button>
            <button
              type="button"
              onClick={() => setDirection('AP')}
              className={`flex-1 py-2 rounded-xl font-bold border ${
                direction === 'AP'
                  ? 'bg-indigo-600 text-white border-indigo-600'
                  : 'bg-slate-50 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700'
              }`}
            >
              Supplier AP Payables (from Services)
            </button>
          </div>

          {error && (
            <div className="p-2.5 rounded-lg bg-rose-50 border border-rose-200 text-rose-700 font-semibold">
              {error}
            </div>
          )}

          {loading ? (
            <div className="py-6 flex justify-center">
              <Loader2 className="w-5 h-5 animate-spin text-blue-600" />
            </div>
          ) : (
            <>
              {direction === 'AR' && (
                <div className="flex items-center gap-4">
                  <label className="flex items-center gap-1.5 font-semibold cursor-pointer">
                    <input
                      type="radio"
                      checked={!useCustom}
                      onChange={() => setUseCustom(false)}
                    />
                    Standard Template
                  </label>
                  <label className="flex items-center gap-1.5 font-semibold cursor-pointer">
                    <input
                      type="radio"
                      checked={useCustom}
                      onChange={() => setUseCustom(true)}
                    />
                    Custom % Split
                  </label>
                </div>
              )}

              {!useCustom ? (
                <div className="space-y-2">
                  <label className="block font-bold text-slate-700 dark:text-slate-200">
                    {direction === 'AR' ? 'Select AR Template' : 'Supplier Schedule Template'}
                  </label>
                  <select
                    data-testid="payment-plan-template-select"
                    value={selectedTemplateId}
                    onChange={(e) => setSelectedTemplateId(e.target.value ? Number(e.target.value) : '')}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-slate-800 dark:text-slate-100"
                  >
                    {direction === 'AP' && (
                      <option value="">Use Each Supplier&apos;s Master Data Default Terms</option>
                    )}
                    {templates.map((t) => (
                      <option key={t.id} value={t.id}>
                        {t.name}
                      </option>
                    ))}
                  </select>

                  {activeTemplate && direction === 'AR' && (
                    <div className="rounded-xl border border-slate-200 dark:border-slate-700 p-3 bg-slate-50/70 dark:bg-slate-800/40 space-y-1.5">
                      {activeTemplate.rules.map((r, idx) => {
                        const previewAmt = Math.round(((contractedRevenue * r.percentage) / 100) * 100) / 100;
                        return (
                          <div key={idx} className="flex items-center justify-between">
                            <span className="font-semibold text-slate-700 dark:text-slate-200">
                              {r.label} ({r.percentage}%)
                            </span>
                            <span className="font-bold text-emerald-600 dark:text-emerald-400">
                              €{previewAmt.toLocaleString(undefined, { minimumFractionDigits: 2 })}
                            </span>
                          </div>
                        );
                      })}
                    </div>
                  )}
                </div>
              ) : (
                <div className="space-y-2">
                  {customSplits.map((sp, idx) => (
                    <div key={idx} className="grid grid-cols-12 gap-2 items-center">
                      <input
                        type="text"
                        value={sp.label}
                        onChange={(e) =>
                          setCustomSplits((prev) =>
                            prev.map((x, i) => (i === idx ? { ...x, label: e.target.value } : x))
                          )
                        }
                        className="col-span-5 px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
                      />
                      <NumericInput
                        allowDecimal
                        min={1}
                        max={100}
                        value={sp.percentage}
                        onValueChange={(v) =>
                          setCustomSplits((prev) =>
                            prev.map((x, i) => (i === idx ? { ...x, percentage: v } : x))
                          )
                        }
                        className="col-span-3 px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
                      />
                      <NumericInput
                        value={sp.offsetDays}
                        onValueChange={(v) =>
                          setCustomSplits((prev) =>
                            prev.map((x, i) => (i === idx ? { ...x, offsetDays: v } : x))
                          )
                        }
                        className="col-span-3 px-2.5 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800"
                      />
                      <button
                        type="button"
                        onClick={() => setCustomSplits((prev) => prev.filter((_, i) => i !== idx))}
                        className="col-span-1 text-rose-500 hover:text-rose-700"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                      </button>
                    </div>
                  ))}
                  <button
                    type="button"
                    onClick={() =>
                      setCustomSplits((prev) => [
                        ...prev,
                        { label: 'Installment', milestoneStage: 'Interim', percentage: 0, anchorType: 2, offsetDays: -14 },
                      ])
                    }
                    className="inline-flex items-center gap-1 text-blue-600 font-bold"
                  >
                    <Plus className="w-3.5 h-3.5" /> Add Split ({customTotalPct.toFixed(0)}%)
                  </button>
                </div>
              )}

              <label className="flex items-center gap-2 text-slate-600 dark:text-slate-300 cursor-pointer">
                <input
                  type="checkbox"
                  checked={replacePending}
                  onChange={(e) => setReplacePending(e.target.checked)}
                />
                Replace existing unsettled auto-generated milestones
              </label>
            </>
          )}
        </div>

        <div className="px-5 py-3 border-t border-slate-200 dark:border-slate-800 flex justify-end gap-2 bg-slate-50 dark:bg-slate-800/50">
          <button
            type="button"
            onClick={onClose}
            className="px-3.5 py-2 rounded-xl border border-slate-300 dark:border-slate-700 text-xs font-semibold"
          >
            Cancel
          </button>
          <button
            type="button"
            disabled={saving || loading}
            data-testid="confirm-generate-payment-plan-btn"
            onClick={handleGenerate}
            className="px-4 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 disabled:opacity-50 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            {saving ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
            Generate Schedule
          </button>
        </div>
      </div>
    </div>
  );
}
