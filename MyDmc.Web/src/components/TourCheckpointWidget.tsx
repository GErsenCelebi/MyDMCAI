"use client"
import React, { useEffect, useState } from 'react';
import { ShieldCheck, ShieldAlert, CheckCircle2, XCircle, ArrowRight, Loader2, ChevronDown, ChevronUp } from 'lucide-react';

interface Checkpoint {
  id: number;
  checkpointKey: string;
  name: string;
  description: string;
  isMandatory: boolean;
  warningThresholdDays?: number;
  isSatisfied: boolean;
  reason: string;
}

interface EvaluationData {
  tourId: number;
  tourCode: string;
  currentStatusId: number;
  currentStatusName: string;
  targetStatusId: number;
  canAdvance: boolean;
  missingMandatoryCount: number;
  checkpoints: Checkpoint[];
}

export default function TourCheckpointWidget({ tourId, onStatusUpdated, refreshTrigger }: { tourId: number; onStatusUpdated?: () => void; refreshTrigger?: any }) {
  const [data, setData] = useState<EvaluationData | null>(null);
  const [loading, setLoading] = useState(true);
  const [advancing, setAdvancing] = useState(false);
  const [isOpen, setIsOpen] = useState(false); // Collapsible: closed by default
  const [message, setMessage] = useState<{ text: string; type: 'success' | 'error' } | null>(null);

  const fetchCheckpoints = async () => {
    try {
      setLoading(true);
      const res = await fetch(`/api/tourstatuscheckpoints/evaluate/${tourId}`);
      if (res.ok) {
        setData(await res.json());
      }
    } catch (err) {
      console.error(err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchCheckpoints();
  }, [tourId, refreshTrigger]);

  const handleAutoAdvance = async (e: React.MouseEvent) => {
    e.stopPropagation();
    if (!data || !data.canAdvance) return;
    try {
      setAdvancing(true);
      setMessage(null);
      const res = await fetch(`/api/tourstatuscheckpoints/advance-status/${tourId}`, { method: 'POST' });
      const json = await res.json();
      if (res.ok) {
        setMessage({ text: json.message || 'Tour status successfully advanced!', type: 'success' });
        fetchCheckpoints();
        if (onStatusUpdated) onStatusUpdated();
      } else {
        setMessage({ text: json.message || 'Failed to advance status', type: 'error' });
      }
    } catch (err) {
      console.error(err);
      setMessage({ text: 'Error advancing tour status', type: 'error' });
    } finally {
      setAdvancing(false);
    }
  };

  if (loading) {
    return (
      <div className="mt-4 bg-white dark:bg-slate-900 rounded-xl border border-slate-200 dark:border-slate-800 p-3 shadow-sm flex items-center justify-center text-xs text-slate-400 dark:text-slate-500 gap-2">
        <Loader2 className="w-3.5 h-3.5 animate-spin text-blue-600 dark:text-blue-400" />
        Evaluating transition checkpoints...
      </div>
    );
  }

  if (!data) return null;
  if (data.currentStatusId === 6 || (data.currentStatusName || '').toLowerCase().includes('cancel')) return null;

  const STATUS_NAMES: Record<number, string> = { 1: 'Draft', 2: 'Proposal', 3: 'Confirmed', 4: 'In Progress', 5: 'Completed' };
  const targetName = STATUS_NAMES[data.targetStatusId] || `Status #${data.targetStatusId}`;

  return (
    <div className="mt-2 bg-white dark:bg-slate-900 rounded-lg border border-slate-200 dark:border-slate-800 shadow-2xs overflow-hidden">
      {/* Collapsible Bar Header */}
      <div 
        onClick={() => setIsOpen(!isOpen)}
        className="bg-slate-900 dark:bg-slate-950 text-white px-3 py-1.5 flex items-center justify-between gap-2 cursor-pointer hover:bg-slate-800 dark:hover:bg-slate-900 transition-colors select-none"
      >
        <div className="flex items-center gap-2 min-w-0">
          {data.canAdvance ? (
            <div className="w-5 h-5 rounded bg-emerald-500/20 border border-emerald-500/30 flex items-center justify-center shrink-0">
              <ShieldCheck className="w-3 h-3 text-emerald-400" />
            </div>
          ) : (
            <div className="w-5 h-5 rounded bg-amber-500/20 border border-amber-500/30 flex items-center justify-center shrink-0">
              <ShieldAlert className="w-3 h-3 text-amber-400" />
            </div>
          )}
          <div className="flex items-center gap-1.5 min-w-0">
            <h3 className="text-[11px] font-bold text-white shrink-0">Status Gate Readiness</h3>
            <span className={`text-[9px] font-bold px-1.5 py-0.2 rounded-full shrink-0 ${data.canAdvance ? 'bg-emerald-500 text-white' : 'bg-amber-500 text-slate-950'}`}>
              {data.canAdvance ? 'GATE READY' : `${data.missingMandatoryCount} BLOCKED`}
            </span>
            <span className="text-[10px] text-slate-400 truncate hidden sm:inline">
              Current: <strong className="text-slate-200">{data.currentStatusName}</strong> ➔ Target: <strong className="text-blue-400">{targetName}</strong>
            </span>
          </div>
        </div>

        <div className="flex items-center gap-1.5 shrink-0">
          {data.currentStatusId < 5 && (
            <button
              onClick={handleAutoAdvance}
              disabled={!data.canAdvance || advancing}
              className={`flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold transition-all ${
                data.canAdvance
                  ? 'bg-blue-600 hover:bg-blue-500 text-white shadow-2xs cursor-pointer'
                  : 'bg-slate-800 text-slate-500 cursor-not-allowed border border-slate-700'
              }`}
            >
              {advancing ? <Loader2 className="w-2.5 h-2.5 animate-spin" /> : <ArrowRight className="w-2.5 h-2.5" />}
              Advance to {targetName}
            </button>
          )}

          <div className="p-0.5 text-slate-400 hover:text-white transition-colors">
            {isOpen ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
          </div>
        </div>
      </div>

      {message && (
        <div className={`px-3 py-1 text-[11px] font-semibold ${message.type === 'success' ? 'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-800 dark:text-emerald-300 border-b border-emerald-100 dark:border-emerald-800' : 'bg-rose-50 dark:bg-rose-950/60 text-rose-800 dark:text-rose-300 border-b border-rose-100 dark:border-rose-800'}`}>
          {message.text}
        </div>
      )}

      {/* Expandable Checkpoints Checklist Grid */}
      {isOpen && (
        <div className="p-2 grid grid-cols-1 md:grid-cols-2 gap-1.5 bg-slate-50/50 dark:bg-slate-900/50 border-t border-slate-100 dark:border-slate-800">
          {data.checkpoints.map(chk => (
            <div
              key={chk.id || chk.checkpointKey}
              className={`px-2.5 py-1 rounded-md border flex items-start gap-1.5 transition-colors ${
                chk.isSatisfied
                  ? 'bg-white dark:bg-slate-800/80 border-emerald-200/80 dark:border-emerald-800/50 shadow-2xs'
                  : chk.isMandatory
                  ? 'bg-rose-50/50 dark:bg-rose-950/30 border-rose-200/80 dark:border-rose-900/50'
                  : 'bg-amber-50/50 dark:bg-amber-950/30 border-amber-200/80 dark:border-amber-900/50'
              }`}
            >
              {chk.isSatisfied ? (
                <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600 dark:text-emerald-400 shrink-0 mt-0.5" />
              ) : (
                <XCircle className="w-3.5 h-3.5 text-rose-500 dark:text-rose-400 shrink-0 mt-0.5" />
              )}
              <div className="min-w-0 flex-1">
                <div className="flex items-center justify-between gap-1">
                  <span className={`text-[10.5px] font-bold truncate ${chk.isSatisfied ? 'text-slate-800 dark:text-slate-200' : 'text-slate-900 dark:text-slate-100'}`}>
                    {chk.name}
                  </span>
                  {chk.isMandatory && !chk.isSatisfied && (
                    <span className="text-[8px] font-bold text-rose-700 dark:text-rose-300 bg-rose-100 dark:bg-rose-900/50 px-1 py-0 rounded">REQUIRED</span>
                  )}
                </div>
                <p className="text-[9.5px] text-slate-500 dark:text-slate-400 leading-tight">{chk.reason}</p>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
