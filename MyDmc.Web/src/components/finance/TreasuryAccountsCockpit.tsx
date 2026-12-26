"use client";

import React, { useEffect, useState } from "react";
import {
  Landmark,
  Vault,
  ArrowLeftRight,
  PlusCircle,
  UploadCloud,
  RefreshCw,
  AlertTriangle,
  CheckCircle2,
  Link2,
  X
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { useIdentity } from "@/lib/hooks/useIdentity";
import { NumericInput } from "@/components/ui/NumericInput";
import BankCsvImportWizardModal from "./BankCsvImportWizardModal";

const API = getApiUrl();

export interface TreasuryAccountDto {
  id: number;
  code: string;
  name: string;
  accountType: number;
  accountTypeLabel: string;
  currency: string;
  bankName?: string;
  iban?: string;
  swiftBic?: string;
  openingBalance: number;
  currentBalance: number;
  balanceEur: number;
  minimumBufferThreshold: number;
  belowBufferThreshold: boolean;
  allowOverdraft: boolean;
  isActive: boolean;
}

export interface TreasurySummaryDto {
  totalLiquidityEur: number;
  bankLiquidityEur: number;
  safeLiquidityEur: number;
  posClearingEur: number;
  guideCashInTransitEur: number;
  unreconciledBankLinesCount: number;
  pendingHandoverToursCount: number;
  accounts: TreasuryAccountDto[];
}

export interface TreasuryTransactionDto {
  id: number;
  treasuryAccountId: number;
  transactionDate: string;
  direction: number;
  amount: number;
  currency: string;
  exchangeRateToEur: number;
  counterpartyName: string;
  variableSymbol?: string;
  reconciliationState: number;
  linkedTourId?: number;
  linkedProjectId?: number;
  suggestedInvoiceId?: number;
  suggestedMilestoneId?: number;
  internalVoucherNo?: string;
  notes?: string;
  treasuryAccount?: { code: string; name: string; currency: string };
}

export default function TreasuryAccountsCockpit() {
  const { role, isAdmin, isAccountant } = useIdentity();
  const [summary, setSummary] = useState<TreasurySummaryDto | null>(null);
  const [transactions, setTransactions] = useState<TreasuryTransactionDto[]>([]);
  const [selectedAccountId, setSelectedAccountId] = useState<number | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const [isTxModalOpen, setIsTxModalOpen] = useState(false);
  const [isTransferOpen, setIsTransferOpen] = useState(false);
  const [isImportOpen, setIsImportOpen] = useState(false);

  const [txAccountId, setTxAccountId] = useState<number>(0);
  const [txDirection, setTxDirection] = useState<number>(1);
  const [txAmount, setTxAmount] = useState<number>(0);
  const [txCounterparty, setTxCounterparty] = useState("");
  const [txVs, setTxVs] = useState("");
  const [txNotes, setTxNotes] = useState("");
  const [submitting, setSubmitting] = useState(false);

  const [fromAccId, setFromAccId] = useState<number>(0);
  const [toAccId, setToAccId] = useState<number>(0);
  const [transferAmount, setTransferAmount] = useState<number>(0);
  const [transferNotes, setTransferNotes] = useState("");

  const loadData = async (acctId: number | null = selectedAccountId) => {
    setLoading(true);
    setError(null);
    try {
      const [sumRes, txRes] = await Promise.all([
        fetch(`${API}/treasury/summary`, { cache: "no-store" }),
        fetch(`${API}/treasury/transactions${acctId ? `?accountId=${acctId}` : ""}`, { cache: "no-store" })
      ]);
      if (!sumRes.ok) {
        const err = await sumRes.json().catch(() => ({}));
        throw new Error(err.error || "Failed to load Treasury summary.");
      }
      const sumData: TreasurySummaryDto = await sumRes.json();
      setSummary(sumData);
      if (sumData.accounts.length > 0 && txAccountId === 0) {
        setTxAccountId(sumData.accounts[0].id);
        setFromAccId(sumData.accounts[0].id);
        setToAccId(sumData.accounts[Math.min(1, sumData.accounts.length - 1)].id);
      }
      if (txRes.ok) {
        setTransactions(await txRes.json());
      }
    } catch (e: any) {
      setError(e.message || "Treasury error.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData(selectedAccountId);
  }, [selectedAccountId]);

  const handleRecordTx = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/treasury/transactions`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          treasuryAccountId: txAccountId,
          direction: txDirection,
          amount: txAmount,
          counterpartyName: txCounterparty || "Treasury Counterparty",
          variableSymbol: txVs || null,
          notes: txNotes || null
        })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        throw new Error(data.error || `Transaction rejected (${res.status})`);
      }
      setIsTxModalOpen(false);
      setTxAmount(0);
      setTxCounterparty("");
      setTxVs("");
      setTxNotes("");
      setSuccessMsg(`Recorded transaction (${data.internalVoucherNo || `#${data.id}`}).`);
      await loadData();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setSubmitting(false);
    }
  };

  const handleTransfer = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/treasury/transfer`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          fromAccountId: fromAccId,
          toAccountId: toAccId,
          amount: transferAmount,
          notes: transferNotes || null
        })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        throw new Error(data.error || `Transfer rejected (${res.status})`);
      }
      setIsTransferOpen(false);
      setTransferAmount(0);
      setTransferNotes("");
      setSuccessMsg("FX internal transfer completed cleanly.");
      await loadData();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setSubmitting(false);
    }
  };

  const handleConfirmMatch = async (tx: TreasuryTransactionDto) => {
    setError(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/treasury/transactions/${tx.id}/reconcile`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          milestoneId: tx.suggestedMilestoneId || null,
          invoiceId: tx.suggestedInvoiceId || null,
          notes: "1-Click Treasury Reconciliation"
        })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || "Failed to reconcile bank movement.");
      setSuccessMsg(`Transaction #${tx.id} reconciled & settled against sub-ledger.`);
      await loadData();
    } catch (e: any) {
      setError(e.message);
    }
  };

  const canWrite = isAdmin || isAccountant || role === "Administrator" || role === "Accountant";

  return (
    <div className="space-y-5" data-testid="treasury-cockpit">
      {/* Header Action Bar */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-800 dark:text-slate-100">
            Multi-Currency Bank &amp; Physical Safe Liquidity
          </h2>
          <p className="text-xs text-slate-500 dark:text-slate-400">
            Real-time company cash position across CSOB Bank Accounts and Prague HQ Safes
          </p>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          {canWrite && (
            <>
              <button
                type="button"
                data-testid="btn-record-treasury-tx"
                onClick={() => setIsTxModalOpen(true)}
                className="px-3.5 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-sm cursor-pointer"
              >
                <PlusCircle className="w-3.5 h-3.5" /> Record Inflow / Outflow
              </button>
              <button
                type="button"
                data-testid="btn-treasury-transfer"
                onClick={() => setIsTransferOpen(true)}
                className="px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-sm cursor-pointer"
              >
                <ArrowLeftRight className="w-3.5 h-3.5" /> FX Transfer
              </button>
              <button
                type="button"
                data-testid="btn-open-bank-import"
                onClick={() => setIsImportOpen(true)}
                className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-sm cursor-pointer"
              >
                <UploadCloud className="w-3.5 h-3.5" /> Import CSV / ABO .gpc
              </button>
            </>
          )}
          <button
            type="button"
            onClick={() => loadData()}
            className="px-3 py-2 rounded-xl bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-xs font-semibold text-slate-700 dark:text-slate-200 hover:bg-slate-50 flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} /> Refresh
          </button>
        </div>
      </div>

      {error && (
        <div
          data-testid="treasury-error-banner"
          className="p-3.5 rounded-xl bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 text-rose-700 dark:text-rose-300 text-xs font-semibold flex items-center gap-2"
        >
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {successMsg && (
        <div
          data-testid="treasury-success-banner"
          className="p-3.5 rounded-xl bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-200 dark:border-emerald-800 text-emerald-700 dark:text-emerald-300 text-xs font-semibold flex items-center gap-2"
        >
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{successMsg}</span>
        </div>
      )}

      {/* Top Liquidity Summary KPI Strip */}
      {summary && (
        <>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm">
              <p className="text-xs font-semibold text-slate-500 dark:text-slate-400">Total Company Liquidity (EUR eq.)</p>
              <p className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1" data-testid="kpi-total-liquidity">
                €{summary.totalLiquidityEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
              <p className="text-[11px] text-slate-400 mt-1">{summary.accounts.length} active treasury accounts</p>
            </div>

            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm">
              <p className="text-xs font-semibold text-slate-500 dark:text-slate-400">Bank Accounts (EUR eq.)</p>
              <p className="text-2xl font-extrabold text-blue-600 dark:text-cyan-400 mt-1">
                €{summary.bankLiquidityEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
              <p className="text-[11px] text-slate-400 mt-1">{summary.unreconciledBankLinesCount} unreconciled lines</p>
            </div>

            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm">
              <p className="text-xs font-semibold text-slate-500 dark:text-slate-400">Physical Safes (EUR eq.)</p>
              <p className="text-2xl font-extrabold text-emerald-600 dark:text-emerald-400 mt-1" data-testid="kpi-safe-liquidity">
                €{summary.safeLiquidityEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
              <p className="text-[11px] text-slate-400 mt-1">Overdraft locked on all safes</p>
            </div>

            <div className="bg-white dark:bg-[#1E293B] p-4 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm">
              <p className="text-xs font-semibold text-slate-500 dark:text-slate-400">Guide Cash in Custody</p>
              <p className="text-2xl font-extrabold text-amber-600 dark:text-amber-400 mt-1" data-testid="kpi-guide-custody">
                €{summary.guideCashInTransitEur.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </p>
              <p className="text-[11px] text-slate-400 mt-1">{summary.pendingHandoverToursCount} tours awaiting safe handover</p>
            </div>
          </div>

          {/* Account Cards */}
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-3">
            {summary.accounts.map(acc => {
              const isSelected = selectedAccountId === acc.id;
              return (
                <button
                  key={acc.id}
                  type="button"
                  data-testid={`treasury-account-card-${acc.code}`}
                  onClick={() => setSelectedAccountId(isSelected ? null : acc.id)}
                  className={`text-left p-4 rounded-2xl border transition-all cursor-pointer ${
                    isSelected
                      ? "bg-blue-50/70 dark:bg-cyan-950/40 border-blue-500 dark:border-cyan-400 shadow-sm"
                      : "bg-white dark:bg-[#1E293B] border-slate-200 dark:border-slate-800 hover:border-slate-300"
                  }`}
                >
                  <div className="flex items-center justify-between gap-2 mb-1.5">
                    <span className="text-[11px] font-bold uppercase tracking-wider px-2 py-0.5 rounded-md bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-300">
                      {acc.code}
                    </span>
                    {acc.accountType === 2 ? (
                      <Vault className="w-4 h-4 text-emerald-600 dark:text-emerald-400" />
                    ) : (
                      <Landmark className="w-4 h-4 text-blue-600 dark:text-cyan-400" />
                    )}
                  </div>
                  <p className="text-sm font-bold text-slate-800 dark:text-slate-100 truncate">{acc.name}</p>
                  <p className="text-lg font-extrabold text-slate-900 dark:text-white mt-1">
                    {acc.currentBalance.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {acc.currency}
                  </p>
                  <div className="flex items-center justify-between text-[11px] text-slate-400 mt-1">
                    <span>≈ €{acc.balanceEur.toLocaleString()}</span>
                    {acc.belowBufferThreshold && (
                      <span className="text-rose-500 font-bold">Below buffer</span>
                    )}
                  </div>
                </button>
              );
            })}
          </div>
        </>
      )}

      {/* Transactions Ledger */}
      <div className="bg-white dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-hidden">
        <div className="px-5 py-3 border-b border-slate-100 dark:border-slate-800 flex items-center justify-between">
          <h3 className="text-sm font-bold text-slate-800 dark:text-slate-100">
            Treasury Cash &amp; Bank Movements {selectedAccountId ? "(Filtered Account)" : "(All Accounts)"}
          </h3>
          {selectedAccountId && (
            <button
              type="button"
              onClick={() => setSelectedAccountId(null)}
              className="text-xs font-semibold text-blue-600 hover:underline cursor-pointer"
            >
              Show All Accounts
            </button>
          )}
        </div>
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50 dark:bg-slate-900/60 text-slate-500 dark:text-slate-400 uppercase font-bold">
              <tr>
                <th className="px-4 py-2.5">Date</th>
                <th className="px-4 py-2.5">Account</th>
                <th className="px-4 py-2.5">Direction</th>
                <th className="px-4 py-2.5">Counterparty</th>
                <th className="px-4 py-2.5">VS / Voucher</th>
                <th className="px-4 py-2.5 text-right">Amount</th>
                <th className="px-4 py-2.5">State</th>
                <th className="px-4 py-2.5 text-right">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {transactions.length === 0 ? (
                <tr>
                  <td colSpan={8} className="px-4 py-8 text-center text-slate-400">
                    No treasury transactions recorded yet.
                  </td>
                </tr>
              ) : (
                transactions.slice(0, 80).map(tx => (
                  <tr key={tx.id} className="hover:bg-slate-50/70 dark:hover:bg-slate-800/40">
                    <td className="px-4 py-2.5 text-slate-500 whitespace-nowrap">
                      {new Date(tx.transactionDate).toLocaleDateString("en-GB")}
                    </td>
                    <td className="px-4 py-2.5 font-semibold text-slate-700 dark:text-slate-200">
                      {tx.treasuryAccount?.code || `#${tx.treasuryAccountId}`}
                    </td>
                    <td className="px-4 py-2.5">
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                          tx.direction === 1
                            ? "bg-emerald-100 text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300"
                            : "bg-rose-100 text-rose-700 dark:bg-rose-950/60 dark:text-rose-300"
                        }`}
                      >
                        {tx.direction === 1 ? "INFLOW" : tx.direction === 2 ? "OUTFLOW" : "XFER"}
                      </span>
                    </td>
                    <td className="px-4 py-2.5 font-medium text-slate-800 dark:text-slate-100">
                      {tx.counterpartyName}
                      {tx.notes && <p className="text-[11px] text-slate-400 truncate max-w-[260px]">{tx.notes}</p>}
                    </td>
                    <td className="px-4 py-2.5 font-mono text-slate-500">
                      {tx.variableSymbol || tx.internalVoucherNo || "-"}
                    </td>
                    <td className={`px-4 py-2.5 text-right font-bold ${tx.direction === 1 ? "text-emerald-600" : "text-rose-600"}`}>
                      {tx.direction === 1 ? "+" : "-"}
                      {tx.amount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {tx.currency}
                    </td>
                    <td className="px-4 py-2.5">
                      <span
                        className={`px-2 py-0.5 rounded-md text-[10px] font-bold ${
                          tx.reconciliationState === 2
                            ? "bg-emerald-50 text-emerald-700 border border-emerald-200"
                            : tx.reconciliationState === 1
                            ? "bg-amber-50 text-amber-700 border border-amber-200"
                            : "bg-slate-100 text-slate-600"
                        }`}
                      >
                        {tx.reconciliationState === 2
                          ? "Matched"
                          : tx.reconciliationState === 1
                          ? "Suggested Match"
                          : tx.reconciliationState === 3
                          ? "Ignored"
                          : "Unmatched"}
                      </span>
                    </td>
                    <td className="px-4 py-2.5 text-right">
                      {canWrite && (tx.suggestedInvoiceId || tx.suggestedMilestoneId) && tx.reconciliationState !== 2 && (
                        <button
                          type="button"
                          onClick={() => handleConfirmMatch(tx)}
                          className="px-2.5 py-1 rounded-lg bg-blue-600 hover:bg-blue-700 text-white text-[11px] font-bold inline-flex items-center gap-1 cursor-pointer"
                        >
                          <Link2 className="w-3 h-3" /> Confirm Match
                        </button>
                      )}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Record Transaction Modal */}
      {isTxModalOpen && summary && (
        <div className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-700 max-w-md w-full p-5 space-y-4 shadow-xl">
            <div className="flex items-center justify-between">
              <h3 className="font-bold text-slate-800 dark:text-white">Record Treasury Movement</h3>
              <button type="button" onClick={() => setIsTxModalOpen(false)} className="text-slate-400 hover:text-slate-600">
                <X className="w-4 h-4" />
              </button>
            </div>
            <form onSubmit={handleRecordTx} className="space-y-3">
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Account</label>
                <select
                  data-testid="tx-account-select"
                  value={txAccountId}
                  onChange={e => setTxAccountId(Number(e.target.value))}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                >
                  {summary.accounts.map(a => (
                    <option key={a.id} value={a.id}>
                      {a.code} — {a.name} ({a.currentBalance.toLocaleString()} {a.currency})
                    </option>
                  ))}
                </select>
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Direction</label>
                  <select
                    data-testid="tx-direction-select"
                    value={txDirection}
                    onChange={e => setTxDirection(Number(e.target.value))}
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  >
                    <option value={1}>Inflow (+)</option>
                    <option value={2}>Outflow (-)</option>
                  </select>
                </div>
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Amount</label>
                  <NumericInput
                    allowDecimal
                    min={0.01}
                    value={txAmount}
                    onValueChange={(v: number) => setTxAmount(v)}
                    data-testid="tx-amount-input"
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  />
                </div>
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Counterparty</label>
                <input
                  required
                  value={txCounterparty}
                  onChange={e => setTxCounterparty(e.target.value)}
                  placeholder="Partner / Supplier / Safe Custodian"
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Variable Symbol</label>
                  <input
                    value={txVs}
                    onChange={e => setTxVs(e.target.value)}
                    placeholder="Optional"
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-bold text-slate-600 mb-1">Notes</label>
                  <input
                    value={txNotes}
                    onChange={e => setTxNotes(e.target.value)}
                    placeholder="Voucher reason"
                    className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                  />
                </div>
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <button type="button" onClick={() => setIsTxModalOpen(false)} className="px-3.5 py-2 rounded-xl border text-xs font-semibold">
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={submitting}
                  data-testid="btn-submit-treasury-tx"
                  className="px-4 py-2 rounded-xl bg-blue-600 text-white text-xs font-bold cursor-pointer"
                >
                  {submitting ? "Posting..." : "Post Movement"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* FX Transfer Modal */}
      {isTransferOpen && summary && (
        <div className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-700 max-w-md w-full p-5 space-y-4 shadow-xl">
            <div className="flex items-center justify-between">
              <h3 className="font-bold text-slate-800 dark:text-white">Internal FX Transfer</h3>
              <button type="button" onClick={() => setIsTransferOpen(false)} className="text-slate-400 hover:text-slate-600">
                <X className="w-4 h-4" />
              </button>
            </div>
            <form onSubmit={handleTransfer} className="space-y-3">
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">From Account</label>
                <select
                  value={fromAccId}
                  onChange={e => setFromAccId(Number(e.target.value))}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                >
                  {summary.accounts.map(a => (
                    <option key={a.id} value={a.id}>{a.code} ({a.currentBalance.toLocaleString()} {a.currency})</option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">To Account</label>
                <select
                  value={toAccId}
                  onChange={e => setToAccId(Number(e.target.value))}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                >
                  {summary.accounts.map(a => (
                    <option key={a.id} value={a.id}>{a.code} ({a.currentBalance.toLocaleString()} {a.currency})</option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Source Amount</label>
                <NumericInput
                  allowDecimal
                  min={0.01}
                  value={transferAmount}
                  onValueChange={(v: number) => setTransferAmount(v)}
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                />
              </div>
              <div>
                <label className="block text-xs font-bold text-slate-600 mb-1">Memo</label>
                <input
                  value={transferNotes}
                  onChange={e => setTransferNotes(e.target.value)}
                  placeholder="Optional FX note"
                  className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
                />
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <button type="button" onClick={() => setIsTransferOpen(false)} className="px-3.5 py-2 rounded-xl border text-xs font-semibold">
                  Cancel
                </button>
                <button type="submit" disabled={submitting} className="px-4 py-2 rounded-xl bg-indigo-600 text-white text-xs font-bold cursor-pointer">
                  {submitting ? "Transferring..." : "Execute FX Transfer"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {isImportOpen && summary && (
        <BankCsvImportWizardModal
          accounts={summary.accounts}
          onClose={() => setIsImportOpen(false)}
          onImported={() => {
            setIsImportOpen(false);
            loadData();
          }}
        />
      )}
    </div>
  );
}
