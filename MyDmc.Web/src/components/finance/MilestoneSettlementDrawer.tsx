"use client";

import React, { useEffect, useState } from 'react';
import { X, CheckCircle2, Loader2, Wallet } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import NumericInput from '@/components/ui/NumericInput';

export interface MilestoneSettlementDrawerProps {
  isOpen: boolean;
  onClose: () => void;
  milestone: {
    id: number;
    title: string;
    counterparty?: string | null;
    amount: number;
    settledAmount?: number;
    currency?: string;
    direction?: number | string;
    linkedInvoiceId?: number | null;
  } | null;
  projectId?: number | null;
  tourId: number;
  umbrellaDeposits?: Array<{
    milestoneId: number;
    title: string;
    unallocatedBalance: number;
  }>;
  onSettled: () => void;
}

export default function MilestoneSettlementDrawer({
  isOpen,
  onClose,
  milestone,
  projectId,
  umbrellaDeposits = [],
  onSettled,
}: MilestoneSettlementDrawerProps) {
  const openBalance = milestone
    ? Math.max(0, Math.round((Number(milestone.amount || 0) - Number(milestone.settledAmount || 0)) * 100) / 100)
    : 0;

  const [amount, setAmount] = useState<number>(openBalance);
  const [paymentMethod, setPaymentMethod] = useState('Bank Transfer');
  const [sourceUmbrellaId, setSourceUmbrellaId] = useState<number | ''>('');
  const [referenceNo, setReferenceNo] = useState('');
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen && milestone) {
      const rem = Math.max(
        0,
        Math.round((Number(milestone.amount || 0) - Number(milestone.settledAmount || 0)) * 100) / 100
      );
      setAmount(rem);
      setPaymentMethod('Bank Transfer');
      setSourceUmbrellaId('');
      setReferenceNo('');
      setNotes('');
      setError(null);
    }
  }, [isOpen, milestone]);

  if (!isOpen || !milestone) return null;

  const isInflow = milestone.direction === 1 || String(milestone.direction).toLowerCase() === 'inflow';
  const availablePools = umbrellaDeposits.filter((u) => Number(u.unallocatedBalance || 0) > 0);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (amount <= 0) {
      setError('Payment amount must be greater than €0.00.');
      return;
    }

    setSaving(true);
    try {
      let res: Response;
      if (paymentMethod === 'Deposit Pool Drawdown' && sourceUmbrellaId && projectId) {
        res = await fetch(`${getApiUrl()}/finance/allocations/drawdown-project-deposit`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
          body: JSON.stringify({
            projectId,
            sourceUmbrellaMilestoneId: Number(sourceUmbrellaId),
            targetMilestoneId: milestone.id,
            targetInvoiceId: milestone.linkedInvoiceId ?? null,
            amount,
            referenceNo: referenceNo || null,
            notes: notes || null,
          }),
        });
      } else {
        res = await fetch(`${getApiUrl()}/finance/allocations`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
          body: JSON.stringify({
            cashflowMilestoneId: milestone.id,
            invoiceId: milestone.linkedInvoiceId ?? null,
            amount,
            currency: milestone.currency || 'EUR',
            exchangeRateToEur: 1,
            paymentMethod,
            referenceNo: referenceNo || null,
            notes: notes || null,
            allowOverpayment: false,
          }),
        });
      }

      if (!res.ok) {
        const err = await res.json().catch(() => null);
        throw new Error(err?.error || err?.message || `Allocation failed (${res.status})`);
      }

      onSettled();
      onClose();
    } catch (err: any) {
      setError(err?.message || 'Failed to allocate payment.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/60 backdrop-blur-xs flex items-center justify-center p-4">
      <form
        onSubmit={handleSubmit}
        data-testid="milestone-settlement-drawer"
        className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl shadow-2xl w-full max-w-md overflow-hidden"
      >
        <div className="px-5 py-3.5 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between bg-slate-50 dark:bg-slate-800/50">
          <div className="flex items-center gap-2">
            <Wallet className="w-4 h-4 text-emerald-600" />
            <h3 className="text-sm font-extrabold text-slate-800 dark:text-white">
              Record Payment / Partial Settlement
            </h3>
          </div>
          <button type="button" onClick={onClose} className="text-slate-400 hover:text-slate-700">
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="p-5 space-y-3.5 text-xs">
          <div className="rounded-xl bg-slate-50 dark:bg-slate-800/60 p-3 border border-slate-200 dark:border-slate-700">
            <p className="font-bold text-slate-800 dark:text-white">{milestone.title}</p>
            <p className="text-slate-500 mt-0.5">
              Counterparty: {milestone.counterparty || '—'} · Planned: €{Number(milestone.amount).toFixed(2)} · Open: €
              {openBalance.toFixed(2)}
            </p>
          </div>

          {error && (
            <div className="p-2.5 rounded-lg bg-rose-50 border border-rose-200 text-rose-700 font-semibold">
              {error}
            </div>
          )}

          <div>
            <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">
              Payment Amount (€)
            </label>
            <NumericInput
              allowDecimal
              required
              min={0.01}
              data-testid="settlement-amount-input"
              value={amount}
              onValueChange={(v) => setAmount(v)}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800 font-bold"
            />
          </div>

          <div>
            <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">
              Payment Method
            </label>
            <select
              data-testid="settlement-method-select"
              value={paymentMethod}
              onChange={(e) => setPaymentMethod(e.target.value)}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
            >
              <option value="Bank Transfer">Bank Transfer</option>
              <option value="Cash EUR">Cash EUR</option>
              <option value="Credit Card">Credit Card</option>
              {isInflow && availablePools.length > 0 && (
                <option value="Deposit Pool Drawdown">Apply from Project Master Deposit Pool</option>
              )}
            </select>
          </div>

          {paymentMethod === 'Deposit Pool Drawdown' && availablePools.length > 0 && (
            <div>
              <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">
                Source Master Deposit Pool
              </label>
              <select
                value={sourceUmbrellaId}
                onChange={(e) => setSourceUmbrellaId(e.target.value ? Number(e.target.value) : '')}
                required
                className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
              >
                <option value="">Select Umbrella Pool...</option>
                {availablePools.map((u) => (
                  <option key={u.milestoneId} value={u.milestoneId}>
                    {u.title} (€{u.unallocatedBalance.toFixed(2)} available)
                  </option>
                ))}
              </select>
            </div>
          )}

          <div>
            <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">
              Bank / Wire Reference #
            </label>
            <input
              type="text"
              data-testid="settlement-reference-input"
              value={referenceNo}
              onChange={(e) => setReferenceNo(e.target.value)}
              placeholder="e.g. WIRE-2026-091"
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
            />
          </div>

          <div>
            <label className="block font-bold text-slate-700 dark:text-slate-200 mb-1">Notes</label>
            <input
              type="text"
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder="Optional settlement note"
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800"
            />
          </div>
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
            data-testid="submit-settlement-btn"
            className="px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 disabled:opacity-50 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer"
          >
            {saving ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <CheckCircle2 className="w-3.5 h-3.5" />}
            Confirm Settlement
          </button>
        </div>
      </form>
    </div>
  );
}
