"use client";

import React, { useEffect, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Compass,
  Globe,
  Loader2,
  MapPin,
  ShieldCheck,
  X,
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";

const API = getApiUrl();

export interface TourItineraryCandidateDay {
  dayNumber: number;
  fromCity: string;
  toCity: string;
  overnightCity: string;
  routeSegment: string;
  programContent: string;
  activityType: string;
}

export interface TourItineraryCandidateItem {
  itineraryId: number;
  projectId: number;
  projectCode: string;
  itineraryCode: string;
  title: string;
  destination: string;
  durationNights: number;
  durationDays: number;
  season: string;
  status: string;
  isPrimary: boolean;
  isFromSameProject: boolean;
  isCurrentlyLinked: boolean;
  matchMode: string;
  confidenceScore: number;
  matchReason: string;
  daysCount: number;
  previewDays: TourItineraryCandidateDay[];
}

interface TourItineraryDailyPlanModalProps {
  isOpen: boolean;
  onClose: () => void;
  tourId: number;
  tourCode?: string;
  onApplied: () => void;
}

export default function TourItineraryDailyPlanModal({
  isOpen,
  onClose,
  tourId,
  tourCode,
  onApplied,
}: TourItineraryDailyPlanModalProps) {
  const [includeAllProjects, setIncludeAllProjects] = useState(false);
  const [loading, setLoading] = useState(false);
  const [applying, setApplying] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const [tourInfo, setTourInfo] = useState<{
    tourCode: string;
    projectCode: string;
    tourNights: number;
    tourDays: number;
    originItineraryId?: number | null;
    sameProjectItinerariesCount: number;
    totalAvailableCount: number;
  } | null>(null);
  const [candidates, setCandidates] = useState<TourItineraryCandidateItem[]>([]);
  const [selectedItineraryId, setSelectedItineraryId] = useState<number | null>(null);
  const [directionMode, setDirectionMode] = useState<"Auto" | "Forward" | "Reversed">("Auto");
  const [forceOverwriteManual, setForceOverwriteManual] = useState(false);

  const fetchCandidates = async (allProjects: boolean) => {
    setLoading(true);
    setErrorMsg(null);
    try {
      const res = await fetch(
        `${API}/tours/${tourId}/itinerary-candidates?includeAllProjects=${allProjects ? "true" : "false"}`,
        { headers: { ...getAuthHeaders() } }
      );
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err?.error || `Failed to load project itineraries (${res.status})`);
      }
      const data = await res.json();
      setTourInfo({
        tourCode: data.tourCode,
        projectCode: data.projectCode,
        tourNights: data.tourNights,
        tourDays: data.tourDays,
        originItineraryId: data.originItineraryId,
        sameProjectItinerariesCount: data.sameProjectItinerariesCount,
        totalAvailableCount: data.totalAvailableCount,
      });
      const list: TourItineraryCandidateItem[] = Array.isArray(data.candidates) ? data.candidates : [];
      setCandidates(list);

      const linkedOrBest = list.find((c) => c.isCurrentlyLinked) || list[0] || null;
      setSelectedItineraryId(linkedOrBest ? linkedOrBest.itineraryId : null);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to load itinerary candidates.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && tourId) {
      setSuccessMsg(null);
      fetchCandidates(includeAllProjects);
    }
  }, [isOpen, tourId, includeAllProjects]);

  if (!isOpen) return null;

  const selectedCandidate = candidates.find((c) => c.itineraryId === selectedItineraryId) || null;

  const handleApply = async () => {
    if (!selectedCandidate) {
      setErrorMsg("Select an itinerary from the list first.");
      return;
    }

    setApplying(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/tours/${tourId}/apply-itinerary/${selectedCandidate.itineraryId}`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          matchMode: directionMode,
          forceOverwriteManualEdits: forceOverwriteManual,
        }),
      });
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err?.error || `Failed to apply itinerary (${res.status})`);
      }

      const result = await res.json();
      setSuccessMsg(
        `Linked "${result.itineraryCode}" (${result.matchMode}) and populated ${result.appliedDaysCount} daily plan day(s) (` +
          `${result.preservedManualDaysCount} manual edit(s) preserved, ${result.tourServicesMutatedCount} TourServices touched).`
      );
      onApplied();
      await fetchCandidates(includeAllProjects);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to apply itinerary.");
    } finally {
      setApplying(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-[80] bg-slate-950/70 backdrop-blur-xs flex items-center justify-center p-4"
      data-testid="tour-select-itinerary-modal"
    >
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl shadow-2xl max-w-5xl w-full max-h-[92vh] flex flex-col overflow-hidden">
        <div className="px-6 py-4 bg-gradient-to-r from-blue-900 via-indigo-900 to-slate-900 text-white flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="p-2 rounded-xl bg-white/15">
              <Compass className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-base font-extrabold">
                Select Daily Plan from Existing Itinerary
              </h3>
              <p className="text-xs text-blue-200">
                Tour {tourInfo?.tourCode || tourCode || `#${tourId}`} ({tourInfo?.tourNights ?? "-"}N/{tourInfo?.tourDays ?? "-"}D) •{" "}
                Snapshot-safe daily calendar binding with zero TourServices mutation.
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-lg text-white/75 hover:text-white hover:bg-white/10 cursor-pointer"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="p-6 overflow-y-auto space-y-4 flex-1">
          {errorMsg && (
            <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}

          {successMsg && (
            <div
              data-testid="tour-itinerary-apply-success"
              className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-900 text-xs flex items-center gap-2 font-semibold"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0 text-emerald-600" />
              <span>{successMsg}</span>
            </div>
          )}

          {/* Scope Bar */}
          <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700 flex flex-wrap items-center justify-between gap-3">
            <div className="text-xs text-slate-700 dark:text-slate-200 flex items-center gap-2">
              <ShieldCheck className="w-4 h-4 text-blue-600" />
              <span>
                Scope:{" "}
                <strong>
                  {includeAllProjects
                    ? `All Projects (${tourInfo?.totalAvailableCount ?? candidates.length} itineraries)`
                    : `Project ${tourInfo?.projectCode || ""} (${tourInfo?.sameProjectItinerariesCount ?? candidates.length} itineraries)`}
                </strong>
              </span>
            </div>

            <label className="flex items-center gap-2 text-xs font-semibold text-indigo-800 dark:text-indigo-300 cursor-pointer select-none">
              <input
                type="checkbox"
                checked={includeAllProjects}
                onChange={(e) => setIncludeAllProjects(e.target.checked)}
                data-testid="toggle-all-projects-itineraries"
                className="rounded border-slate-300"
              />
              <Globe className="w-3.5 h-3.5" />
              <span>Extend to All Projects&apos; Itineraries</span>
            </label>
          </div>

          {loading ? (
            <div className="py-12 flex flex-col items-center justify-center text-slate-500 gap-2 text-xs">
              <Loader2 className="w-6 h-6 animate-spin text-blue-600" />
              <span>Matching project itineraries against {tourInfo?.tourCode || tourCode}...</span>
            </div>
          ) : candidates.length === 0 ? (
            <div
              data-testid="tour-itinerary-empty"
              className="p-6 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-xs space-y-2"
            >
              <div className="font-bold">
                No itineraries exist in Project {tourInfo?.projectCode || `#${tourId}`} yet.
              </div>
              <p>
                Import routes under the Project → Itinerary tab first, or check{" "}
                <strong>Extend to All Projects&apos; Itineraries</strong> above to browse itineraries from other projects.
              </p>
            </div>
          ) : (
            <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
              {/* Left: Ranked Candidates */}
              <div className="space-y-2 max-h-[380px] overflow-y-auto pr-1">
                {candidates.map((c) => {
                  const isSelected = c.itineraryId === selectedItineraryId;
                  return (
                    <button
                      type="button"
                      key={c.itineraryId}
                      onClick={() => setSelectedItineraryId(c.itineraryId)}
                      data-testid={`itinerary-candidate-${c.itineraryCode}`}
                      className={`w-full text-left p-3.5 rounded-xl border transition-all cursor-pointer ${
                        isSelected
                          ? "border-blue-600 bg-blue-50/70 dark:bg-blue-950/30 ring-1 ring-blue-500/40"
                          : "border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 hover:border-blue-300"
                      }`}
                    >
                      <div className="flex flex-wrap items-center justify-between gap-1.5">
                        <div className="flex flex-wrap items-center gap-1.5">
                          <span className="px-2 py-0.5 rounded bg-slate-900 text-white font-mono text-[10px] font-bold">
                            {c.itineraryCode}
                          </span>
                          {c.isCurrentlyLinked && (
                            <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 text-[10px] font-bold">
                              Currently Linked
                            </span>
                          )}
                          {!c.isFromSameProject && (
                            <span className="px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 text-[10px] font-semibold">
                              Project: {c.projectCode}
                            </span>
                          )}
                        </div>
                        <span
                          className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                            c.matchMode === "Exact"
                              ? "bg-emerald-100 text-emerald-800"
                              : c.matchMode === "Reversed"
                              ? "bg-indigo-100 text-indigo-800"
                              : c.matchMode === "Adapted"
                              ? "bg-amber-100 text-amber-800"
                              : "bg-slate-100 text-slate-600"
                          }`}
                        >
                          {c.matchMode} ({c.confidenceScore}%)
                        </span>
                      </div>

                      <div className="mt-1.5 text-xs font-bold text-slate-800 dark:text-slate-100">{c.title}</div>
                      <div className="text-[11px] text-slate-600 dark:text-slate-300 flex items-center gap-1 mt-0.5">
                        <MapPin className="w-3 h-3 text-indigo-500 shrink-0" />
                        <span className="truncate">{c.destination}</span>
                        <span className="shrink-0 font-semibold">
                          • {c.durationNights}N/{c.durationDays}D
                        </span>
                      </div>
                      <div className="mt-1 text-[10px] text-slate-500 dark:text-slate-400">{c.matchReason}</div>
                    </button>
                  );
                })}
              </div>

              {/* Right: Preview Days & Apply Controls */}
              <div className="border border-slate-200 dark:border-slate-700 rounded-xl bg-slate-50/70 dark:bg-slate-800/40 p-4 flex flex-col justify-between space-y-3">
                {selectedCandidate ? (
                  <>
                    <div className="space-y-2">
                      <div className="flex items-center justify-between gap-2">
                        <span className="text-xs font-extrabold text-slate-800 dark:text-slate-100">
                          Daily Plan Preview ({selectedCandidate.previewDays.length} Day(s))
                        </span>
                        <select
                          value={directionMode}
                          onChange={(e) => setDirectionMode(e.target.value as any)}
                          className="px-2 py-1 border border-slate-200 rounded-lg text-[11px] bg-white text-slate-900 font-semibold"
                        >
                          <option value="Auto">Auto Match ({selectedCandidate.matchMode})</option>
                          <option value="Forward">Keep Forward Order</option>
                          <option value="Reversed">Invert Direction (Reversed)</option>
                        </select>
                      </div>

                      <div className="max-h-60 overflow-y-auto space-y-1.5 pr-1">
                        {selectedCandidate.previewDays.map((d) => (
                          <div
                            key={d.dayNumber}
                            className="p-2 rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-[11px]"
                          >
                            <div className="flex items-center justify-between font-bold text-slate-800 dark:text-slate-100">
                              <span>
                                Day {d.dayNumber}: {d.routeSegment}
                              </span>
                              <span className="text-[10px] text-indigo-600">{d.overnightCity}</span>
                            </div>
                            <div className="text-slate-500 dark:text-slate-400 line-clamp-2 mt-0.5">
                              {d.programContent}
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>

                    <div className="pt-2 border-t border-slate-200 dark:border-slate-700 space-y-2.5">
                      <label className="flex items-center gap-2 text-[11px] text-slate-600 dark:text-slate-300 cursor-pointer">
                        <input
                          type="checkbox"
                          checked={forceOverwriteManual}
                          onChange={(e) => setForceOverwriteManual(e.target.checked)}
                        />
                        <span>Overwrite manually edited Tour Daily Plan days</span>
                      </label>

                      <button
                        type="button"
                        onClick={handleApply}
                        disabled={applying}
                        data-testid="apply-itinerary-to-tour-btn"
                        className="w-full py-2.5 px-4 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center justify-center gap-1.5 shadow-md cursor-pointer disabled:opacity-50"
                      >
                        {applying ? <Loader2 className="w-4 h-4 animate-spin" /> : <CheckCircle2 className="w-4 h-4" />}
                        <span>Match &amp; Apply Itinerary to Daily Plan</span>
                      </button>
                    </div>
                  </>
                ) : (
                  <div className="text-xs text-slate-500 py-10 text-center">
                    Select an itinerary on the left to preview its daily schedule.
                  </div>
                )}
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
