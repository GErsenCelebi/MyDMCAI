"use client";

import React, { useState } from "react";
import { UploadCloud, X, CheckCircle2, AlertTriangle } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import type { TreasuryAccountDto } from "./TreasuryAccountsCockpit";

const API = getApiUrl();

interface Props {
  accounts: TreasuryAccountDto[];
  onClose: () => void;
  onImported: () => void;
}

export default function BankCsvImportWizardModal({ accounts, onClose, onImported }: Props) {
  const bankAccounts = accounts.filter(a => a.accountType !== 2);
  const [accountId, setAccountId] = useState<number>(bankAccounts[0]?.id || accounts[0]?.id || 1);
  const [fileName, setFileName] = useState("bank_statement.csv");
  const [rawContent, setRawContent] = useState(
    "Date,Amount,Currency,Counterparty,VariableSymbol,Note\n2026-10-12,1500.00,EUR,Sample Partner,VS-1001,Deposit"
  );
  const [submitting, setSubmitting] = useState(false);
  const [result, setResult] = useState<any>(null);
  const [error, setError] = useState<string | null>(null);

  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setFileName(file.name);
    setRawContent(await file.text());
  };

  const handleImport = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    setError(null);
    try {
      const res = await fetch(`${API}/treasury/bank-import`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          treasuryAccountId: accountId,
          fileName,
          rawContent
        })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || "Import failed.");
      setResult(data);
    } catch (err: any) {
      setError(err.message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs z-50 flex items-center justify-center p-4">
      <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-700 max-w-xl w-full p-5 space-y-4 shadow-xl">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <UploadCloud className="w-5 h-5 text-emerald-600" />
            <h3 className="font-bold text-slate-800 dark:text-white">Import Bank Statement (CSV or Czech ABO .gpc)</h3>
          </div>
          <button type="button" onClick={onClose} className="text-slate-400 hover:text-slate-600">
            <X className="w-4 h-4" />
          </button>
        </div>

        {error && (
          <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-xs font-semibold flex items-center gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0" />
            <span>{error}</span>
          </div>
        )}

        {result ? (
          <div className="space-y-4" data-testid="bank-import-result">
            <div className="p-4 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 space-y-1">
              <p className="font-bold flex items-center gap-1.5 text-sm">
                <CheckCircle2 className="w-4 h-4" /> Import Complete ({result.format})
              </p>
              <p className="text-xs">
                Total Rows: <strong>{result.totalRows}</strong> · Imported: <strong>{result.importedRows}</strong> · Skipped Duplicates: <strong>{result.skippedDuplicates}</strong> · Auto-Matched: <strong>{result.autoMatchedCount}</strong>
              </p>
            </div>
            <div className="flex justify-end">
              <button
                type="button"
                data-testid="btn-import-done"
                onClick={onImported}
                className="px-4 py-2 rounded-xl bg-blue-600 text-white text-xs font-bold cursor-pointer"
              >
                Done &amp; Refresh Ledger
              </button>
            </div>
          </div>
        ) : (
          <form onSubmit={handleImport} className="space-y-3">
            <div>
              <label className="block text-xs font-bold text-slate-600 mb-1">Target Bank Account</label>
              <select
                value={accountId}
                onChange={e => setAccountId(Number(e.target.value))}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-sm"
              >
                {accounts.map(a => (
                  <option key={a.id} value={a.id}>{a.code} — {a.name} ({a.currency})</option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold text-slate-600 mb-1">Choose .CSV or .GPC File (or paste below)</label>
              <input type="file" accept=".csv,.gpc,.abo,.txt" onChange={handleFileChange} className="text-xs" />
            </div>
            <div>
              <label className="block text-xs font-bold text-slate-600 mb-1">Statement File Name</label>
              <input
                value={fileName}
                onChange={e => setFileName(e.target.value)}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs font-mono"
              />
            </div>
            <div>
              <label className="block text-xs font-bold text-slate-600 mb-1">Raw Statement Payload</label>
              <textarea
                rows={5}
                value={rawContent}
                onChange={e => setRawContent(e.target.value)}
                data-testid="bank-import-textarea"
                className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs font-mono"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={onClose} className="px-3.5 py-2 rounded-xl border text-xs font-semibold">
                Cancel
              </button>
              <button
                type="submit"
                disabled={submitting}
                data-testid="btn-submit-bank-import"
                className="px-4 py-2 rounded-xl bg-emerald-600 text-white text-xs font-bold cursor-pointer"
              >
                {submitting ? "Importing..." : "Import Statement"}
              </button>
            </div>
          </form>
        )}
      </div>
    </div>
  );
}
