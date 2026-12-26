"use client";

import React, { useEffect, useState } from 'react';
import { X, PiggyBank, ArrowRightLeft, Loader2, CheckCircle2 } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import NumericInput from '@/components/ui/NumericInput';

export interface MasterDepositPoolModalProps {
  isOpen: boolean;
  onClose: () => void;
  projectId: number;
  initialMode: 'record' | 'drawdown';
  umbrellaDeposits: Array<{
    milestoneId: number;
    title: string;
    receivedAmount: number;
    allocatedToToursAmount: number;
    unallocatedBalance: number;
  }>;
  childOpenArMilestones: Array<{
    id: number;
    tourId?: number | null;
    title: string;
    amount: number;
    settledAmount?: number;
    dueDate: string;
  }>;
  onCompleted: () => void;
}

export default function MasterDepositPoolModal({
  isOpen,
  onClose,
  projectId,
  initialMode,
  umbrellaDeposits,
  childOpenArMilestones,
  onCompleted,
}: MasterDepositPoolModalProps) {
  const [mode, setMode] = useState<'record' | 'drawdown'>(initialMode);

  // Record Deposit state
  const [title, setTitle] = useState('Umbrella Project Retainer');
  const [amount, setAmount] = useState<number>(10000);
  const [paymentMethod, setPaymentMethod] = useState('Bank Transfer');
  const [referenceNo, setReferenceNo] = useState('');

  // Drawdown state
  const availablePools = umbrellaDeposits.filter((u) => Number(u.unallocatedBalance || 0) > 0);
  const [sourcePoolId, setSourcePoolId] = useState<number | ''>('');
  const [targetMilestoneId, setTargetMilestoneId] = useState<number | ''>('');
  const [drawdownAmount, setDrawdownAmount] = useState<number>(0);

  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!isOpen) return;
    setMode(initialMode);
    setError(null);
    const firstPool = availablePools[0];
    setSourcePoolId(firstPool ? firstPool.milestoneId : '');
    const firstTarget = childOpenArMilestones[0];
    setTargetMilestoneId(firstTarget ? firstTarget.id : '');
    if (firstTarget) {
      const rem = Math.max(0, Number(firstTarget.amount || 0) - Number(firstTarget.settledAmount || 0));
      const poolAvail = firstPool ? Number(firstPool.unallocatedBalance || 0) : rem;
      setDrawdownAmount(Math.round(Math.min(rem, poolAvail) * 100) / 100);
    } else {
      setDrawdownAmount(0);
    }
  }, [isOpen, initialMode]);

  if (!isOpen) return null;

  const selectedPool = availablePools.find((p) => p.milestoneId === sourcePoolId) || null;
  const selectedTarget = childOpenArMilestones.find((m) => m.id === targetMilestoneId) || null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      if (mode === 'record') {
        if (amount <= 0) throw new Error('Deposit amount must be greater than €0.00.');
        const res = await fetch(`${getApiUrl()}/projects/${projectId}/deposit-pool`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
          body: JSON.stringify({
            title,
            amount,
            currency: 'EUR',
            paymentMethod,
            referenceNo: referenceNo || null,
          }),
        });
        if (!res.ok) {
          const err = await res.json().catch(() => null);
          throw new Error(err?.error || `Failed (${res.status})`);
        }
      } else {
        if (!sourcePoolId || !targetMilestoneId) {
          throw new Error('Select both a Master Deposit Pool and a target Tour AR installment.');
        }
        if (drawdownAmount <= 0) {
          throw new Error('Allocation amount must be positive.');
        }
        const res = await fetch(`${getApiUrl()}/finance/allocations/drawdown-project-deposit`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
          body: JSON.stringify({
            projectId,
            sourceUmbrellaMilestoneId: Number(sourcePoolId),
            targetMilestoneId: Number(targetMilestoneId),
            amount: drawdownAmount,
            referenceNo: referenceNo || null,
          }),
        });
        if (!res.ok) {
          const err = await res.json().catch(() => null);
          throw new Error(err?.error || `Failed (${res.status})`);
        }
      }
      onCompleted();
      onClose();
    } catch (err: any) {
      setError(err?.message || 'Operation failed.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/60 backdrop-blur-xs flex items-center justify-center p-4">
      <form
        onSubmit={handleSubmit}
        data-testid="master-deposit-pool-modal"
        className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl shadow-2xl w-full max-w-lg overflow-hidden"
      >
        <div className="px-5 py-3.5 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between bg-slate-50 dark:bg-slate-800/50">
          <div className="flex items-center gap-2">
            <PiggyBank className="w-4 h-4 text-blue-600" />
            <h3 className="text-sm font-extrabold text-slate-800 dark:text-white">
              Project Master Agency Deposit Pool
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
              data-testid="pool-mode-record-tab"
              onClick={() => setMode('record')}
              className={`flex-1 py-2 rounded-xl font-bold border ${
                mode === 'record'
                  ? 'bg-emerald-600 text-white border-emerald-600'
                  : 'bg-slate-50 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700'
              }`}
            >
              + Record Bulk Agency Deposit
            </button>
            <button
              type="button"
              data-testid="pool-mode-drawdown-tab"
              onClick={() => setMode('drawdown')}
              className={`flex-1 py-2 rounded-xl font-bold border flex items-center justify-center gap-1 ${
                mode === 'drawdown'
                  ? 'bg-blue-600 text-white border-blue-600'
                  : 'bg-slate-50 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700'
              }`}
            >
              <ArrowRightLeft className="w-3.5 h-3.5" /> Allocate Slice to Tour
            </button>
          </div>

          {error && (
            <div className="p-2.5 rounded-lg bg-rose-50 border border-rose-200 text-rose-700 font-semibold">
              {error}
            </div>
          )}

          {mode === 'record' ? (
            <div className="space-y-3">
              <div>
                <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Deposit Title</label>
                <input
                  type="text"
                  required
                  data-testid="umbrella-deposit-title-input"
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
                />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Amount Received (€)</label>
                  <NumericInput
                    allowDecimal
                    required
                    min={0.01}
                    data-testid="umbrella-deposit-amount-input"
                    value={amount}
                    onValueChange={(v) => setAmount(v)}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800 font-bold"
                  />
                </div>
                <div>
                  <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Method</label>
                  <select
                    value={paymentMethod}
                    onChange={(e) => setPaymentMethod(e.target.value)}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
                  >
                    <option value="Bank Transfer">Bank Transfer</option>
                    <option value="Cash EUR">Cash EUR</option>
                    <option value="Credit Card">Credit Card</option>
                  </select>
                </div>
              </div>
              <div>
                <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Bank Reference #</label>
                <input
                  type="text"
                  data-testid="umbrella-deposit-ref-input"
                  value={referenceNo}
                  onChange={(e) => setReferenceNo(e.target.value)}
                  placeholder="e.g. UMB-2026-50K"
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
                />
              </div>
            </div>
          ) : (
            <div className="space-y-3">
              <div>
                <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Source Master Pool</label>
                <select
                  data-testid="drawdown-source-pool-select"
                  value={sourcePoolId}
                  onChange={(e) => setSourcePoolId(e.target.value ? Number(e.target.value) : '')}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
                >
                  {availablePools.length === 0 ? (
                    <option value="">No unallocated pools available</option>
                  ) : (
                    availablePools.map((p) => (
                      <option key={p.milestoneId} value={p.milestoneId}>
                        {p.title} — Available: €{p.unallocatedBalance.toFixed(2)}
                      </option>
                    ))
                  )}
                </select>
              </div>
              <div>
                <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Target Open Tour AR Installment</label>
                <select
                  data-testid="drawdown-target-milestone-select"
                  value={targetMilestoneId}
                  onChange={(e) => {
                    const id = e.target.value ? Number(e.target.value) : '';
                    setTargetMilestoneId(id);
                    const tgt = childOpenArMilestones.find((m) => m.id === id);
                    if (tgt) {
                      const rem = Math.max(0, Number(tgt.amount || 0) - Number(tgt.settledAmount || 0));
                      setDrawdownAmount(
                        Math.round(Math.min(rem, selectedPool?.unallocatedBalance ?? rem) * 100) / 100
                      );
                    }
                  }}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
                >
                  {childOpenArMilestones.length === 0 ? (
                    <option value="">No open tour AR installments yet</option>
                  ) : (
                    childOpenArMilestones.map((m) => {
                      const rem = Math.max(0, Number(m.amount || 0) - Number(m.settledAmount || 0));
                      return (
                        <option key={m.id} value={m.id}>
                          Tour #{m.tourId} · {m.title} (Open: €{rem.toFixed(2)})
                        </option>
                      );
                    })
                  )}
                </select>
              </div>
              <div>
                <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">
                  Drawdown Amount (€){' '}
                  {selectedPool && selectedTarget
                    ? `(Pool Avail €${selectedPool.unallocatedBalance.toFixed(2)})`
                    : ''}
                </label>
                <NumericInput
                  allowDecimal
                  min={0.01}
                  data-testid="drawdown-amount-input"
                  value={drawdownAmount}
                  onValueChange={(v) => setDrawdownAmount(v)}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800 font-bold"
                />
              </div>
            </div>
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
            type="submit"
            disabled={saving}
            data-testid="submit-pool-modal-btn"
            className="px-4 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 disabled:opacity-50 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            {saving ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <CheckCircle2 className="w-3.5 h-3.5" />}
            {mode === 'record' ? 'Save Master Deposit' : 'Execute Drawdown'}
          </button>
        </div>
      </form>
    </div>
  );
}
