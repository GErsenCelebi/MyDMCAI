"use client";

import React, { useEffect, useState } from "react";
import { AlertTriangle, Calendar, CheckCircle2, FileText, Hotel, Loader2, Lock, ShieldAlert, ShieldCheck, Users, X } from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";

const API = getApiUrl();

interface RateHawkHardBookingModalProps {
  isOpen: boolean;
  tourService: any | null;
  onClose: () => void;
  onUpdated?: () => void;
}

export default function RateHawkHardBookingModal({
  isOpen,
  tourService,
  onClose,
  onUpdated,
}: RateHawkHardBookingModalProps) {
  const [loading, setLoading] = useState(false);
  const [committing, setCommitting] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [preview, setPreview] = useState<any | null>(null);
  const [partnerOrderId, setPartnerOrderId] = useState("");
  const [forceOverride, setForceOverride] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  useEffect(() => {
    if (!isOpen || !tourService?.id) return;
    setErrorMsg(null);
    setSuccessMsg(null);
    setPartnerOrderId(tourService.partnerOrderId || `UNO-RH-${tourService.id}-${Date.now()}`);
    setLoading(true);
    fetch(`${API}/ratehawk/hard-booking/prebook-preview`, {
      method: "POST",
      headers: { "Content-Type": "application/json", ...getAuthHeaders() },
      body: JSON.stringify({ tourServiceId: tourService.id }),
    })
      .then((r) => (r.ok ? r.json() : null))
      .then((data) => setPreview(data))
      .catch(() => setErrorMsg("Failed to fetch RateHawk hard-booking preview."))
      .finally(() => setLoading(false));
  }, [isOpen, tourService]);

  const handleCommit = async () => {
    if (!tourService?.id) return;
    setErrorMsg(null);
    setSuccessMsg(null);
    setCommitting(true);
    try {
      const res = await fetch(`${API}/ratehawk/hard-booking/commit`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          tourServiceId: tourService.id,
          partnerOrderId,
          prebookToken: preview?.prebookToken,
        }),
      });
      const body = await res.json().catch(() => ({}));
      if (!res.ok) {
        setErrorMsg(body?.error || `Blocked with HTTP ${res.status}`);
      } else {
        setSuccessMsg(`Committed ${body.externalBookingReference} & accrued AP Milestone #${body.linkedApMilestoneId}`);
        if (onUpdated) onUpdated();
      }
    } catch (err: any) {
      setErrorMsg(err?.message || "Commit failed");
    } finally {
      setCommitting(false);
    }
  };

  const handleCancel = async () => {
    if (!tourService?.id) return;
    setErrorMsg(null);
    setSuccessMsg(null);
    setCancelling(true);
    try {
      const res = await fetch(`${API}/ratehawk/hard-booking/cancel`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          tourServiceId: tourService.id,
          forceAdminOverride: forceOverride,
          reason: "Requested from Tour Detail Hard-Booking Modal",
        }),
      });
      const body = await res.json().catch(() => ({}));
      if (!res.ok) {
        setErrorMsg(body?.error || `Cancel blocked with HTTP ${res.status}`);
      } else {
        setSuccessMsg(`Cancelled booking ${body.externalBookingReference}`);
        if (onUpdated) onUpdated();
      }
    } finally {
      setCancelling(false);
    }
  };

  if (!isOpen || !tourService) return null;

  const lockActive = preview ? Boolean(preview.safetyLockActive) : true;

  return (
    <div
      className="fixed inset-0 z-[75] bg-slate-950/70 backdrop-blur-xs flex items-center justify-center p-4"
      data-testid="ratehawk-hardbooking-modal"
    >
      <div className="bg-white dark:bg-[#0F172A] border border-slate-200 dark:border-slate-800 rounded-2xl shadow-2xl w-full max-w-2xl overflow-hidden">
        <div className="px-5 py-4 bg-gradient-to-r from-slate-900 via-indigo-950 to-slate-900 text-white flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <Hotel className="w-5 h-5 text-cyan-400" />
            <div>
              <h3 className="text-sm font-extrabold">RateHawk Live Hard-Booking Console</h3>
              <p className="text-[11px] text-slate-300">{tourService.description}</p>
              <div className="flex flex-wrap items-center gap-1.5 pt-1" data-testid="hardbooking-supplier-badge">
                <span className="px-2 py-0.5 rounded bg-cyan-500/20 text-cyan-200 text-[10px] font-bold">
                  {tourService.rateHawkHid
                    ? `RH HID: ${tourService.rateHawkHid}`
                    : tourService.dataForSeoHotelId
                    ? `DFS ID: ${tourService.dataForSeoHotelId}`
                    : "Manual / Contracted Hotel"}
                </span>
                {tourService.rateHawkHotelSlug && (
                  <span className="px-2 py-0.5 rounded bg-white/10 text-slate-200 text-[10px] font-mono">
                    {tourService.rateHawkHotelSlug}
                  </span>
                )}
              </div>
            </div>
          </div>
          <button type="button" onClick={onClose} className="p-1.5 rounded-lg hover:bg-white/10 cursor-pointer">
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="p-5 space-y-4 max-h-[80vh] overflow-y-auto text-xs">
          {/* Safety Lock Banner */}
          {lockActive ? (
            <div
              className="p-3 rounded-xl bg-amber-50 dark:bg-amber-950/40 border border-amber-300 dark:border-amber-700 text-amber-900 dark:text-amber-200 flex items-start gap-2.5"
              data-testid="hardbooking-safety-lock-banner"
            >
              <Lock className="w-4 h-4 text-amber-600 shrink-0 mt-0.5" />
              <div>
                <div className="font-extrabold">🔒 Safety Lock ON — Dry-Run Preview Only (Awaiting RateHawk API_Key)</div>
                <p className="text-[11px] mt-0.5">
                  Feature flag <code className="font-mono font-semibold">RateHawkLiveHardBooking</code> is turned{" "}
                  <strong>off by default — awaiting API_Key details from RateHawk</strong>. Live commits &amp; partner credit deductions are strictly blocked (HTTP 403).
                </p>
              </div>
            </div>
          ) : (
            <div className="p-3 rounded-xl bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-300 dark:border-emerald-700 text-emerald-900 dark:text-emerald-200 flex items-center gap-2">
              <ShieldCheck className="w-4 h-4 text-emerald-600 shrink-0" />
              <span className="font-bold">Live RateHawk Hard-Booking Armed (AP Milestone + Voucher active)</span>
            </div>
          )}

          {errorMsg && (
            <div className="p-3 rounded-xl bg-rose-50 dark:bg-rose-950/40 border border-rose-300 dark:border-rose-800 text-rose-800 dark:text-rose-200 flex items-center gap-2">
              <ShieldAlert className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}
          {successMsg && (
            <div className="p-3 rounded-xl bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-300 dark:border-emerald-800 text-emerald-800 dark:text-emerald-200 flex items-center gap-2">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{successMsg}</span>
            </div>
          )}

          {loading ? (
            <div className="py-10 flex items-center justify-center gap-2 text-slate-400">
              <Loader2 className="w-5 h-5 animate-spin text-indigo-500" />
              <span>Loading passenger rooming &amp; prebook telemetry...</span>
            </div>
          ) : (
            preview && (
              <>
                <div className="grid grid-cols-2 sm:grid-cols-3 gap-3">
                  <div className="p-3 rounded-xl bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-800">
                    <div className="text-[10px] text-slate-400 uppercase font-bold">Locked Stay Total</div>
                    <div className="text-base font-black text-indigo-700 dark:text-indigo-300">
                      €{Number(preview.lockedTotalAmountEur || 0).toLocaleString()}
                    </div>
                  </div>
                  <div className="p-3 rounded-xl bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-800">
                    <div className="text-[10px] text-slate-400 uppercase font-bold">Check-In / Out</div>
                    <div className="font-bold text-slate-800 dark:text-slate-200 flex items-center gap-1 mt-0.5">
                      <Calendar className="w-3.5 h-3.5 text-cyan-600" />
                      {String(preview.checkInDate || "").slice(0, 10)} → {String(preview.checkOutDate || "").slice(0, 10)}
                    </div>
                  </div>
                  <div className="p-3 rounded-xl bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-800">
                    <div className="text-[10px] text-slate-400 uppercase font-bold">5-Day Free-Cancel Deadline</div>
                    <div className="font-bold text-amber-700 dark:text-amber-300 mt-0.5">
                      {String(preview.freeCancellationDeadlineUtc || "").slice(0, 10)}
                    </div>
                  </div>
                </div>

                {/* Passenger Rooming Preview */}
                <div className="border border-slate-200 dark:border-slate-800 rounded-xl p-3 space-y-2">
                  <div className="font-bold text-slate-800 dark:text-white flex items-center gap-1.5">
                    <Users className="w-3.5 h-3.5 text-indigo-500" />
                    <span>Mapped Rooming Roster ({preview.mappedPassengerCount} Pax)</span>
                  </div>
                  {Array.isArray(preview.roomGuestAssignments) && preview.roomGuestAssignments.length > 0 ? (
                    <div className="max-h-36 overflow-y-auto space-y-1">
                      {preview.roomGuestAssignments.map((r: string, idx: number) => (
                        <div key={idx} className="px-2.5 py-1 rounded-lg bg-slate-50 dark:bg-slate-900 text-[11px] text-slate-700 dark:text-slate-300">
                          {r}
                        </div>
                      ))}
                    </div>
                  ) : (
                    <p className="text-[11px] text-slate-400 italic">No rooming roster rows uploaded for this tour yet.</p>
                  )}
                </div>

                {tourService.isHardBooked && (
                  <div className="p-3 rounded-xl bg-emerald-50 dark:bg-emerald-950/30 border border-emerald-200 dark:border-emerald-800 space-y-2">
                    <div className="flex items-center justify-between">
                      <span className="font-bold text-emerald-800 dark:text-emerald-300">
                        Confirmed Ref: {tourService.externalBookingReference} ({tourService.rateHawkStatus})
                      </span>
                      {tourService.voucherUrl && (
                        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-emerald-600 text-white text-[10px] font-bold">
                          <FileText className="w-3 h-3" /> Voucher Linked
                        </span>
                      )}
                    </div>
                    <label className="flex items-center gap-2 text-[11px] text-slate-700 dark:text-slate-300">
                      <input
                        type="checkbox"
                        checked={forceOverride}
                        onChange={(e) => setForceOverride(e.target.checked)}
                      />
                      <span>Force Administrator override inside 5-day free-cancellation window</span>
                    </label>
                    <button
                      type="button"
                      onClick={handleCancel}
                      disabled={cancelling}
                      className="px-3 py-1.5 rounded-lg bg-rose-600 hover:bg-rose-700 text-white font-bold text-xs cursor-pointer"
                    >
                      {cancelling ? "Cancelling..." : "Cancel RateHawk Hard-Booking"}
                    </button>
                  </div>
                )}

                <div className="flex items-center justify-between gap-3 pt-2 border-t border-slate-200 dark:border-slate-800">
                  <div className="text-[11px] text-slate-500">
                    Idempotency Key: <code className="font-mono">{partnerOrderId}</code>
                  </div>
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={onClose}
                      className="px-3 py-1.5 rounded-xl border border-slate-200 dark:border-slate-700 font-semibold text-slate-600 dark:text-slate-300 cursor-pointer"
                    >
                      Close
                    </button>
                    <button
                      type="button"
                      onClick={handleCommit}
                      disabled={committing || lockActive}
                      data-testid="hardbooking-commit-btn"
                      title={lockActive ? "Blocked while RateHawkLiveHardBooking is off by default (awaiting API_Key details from RateHawk)" : "Commit live RateHawk hotel order"}
                      className="px-4 py-1.5 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white font-bold flex items-center gap-1.5 disabled:opacity-40 cursor-pointer"
                    >
                      {committing ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Lock className="w-3.5 h-3.5" />}
                      <span>{lockActive ? "Commit Locked (Safety ON)" : "Commit Live Order & Accrue AP"}</span>
                    </button>
                  </div>
                </div>
              </>
            )
          )}
        </div>
      </div>
    </div>
  );
}
