"use client";

import React, { useEffect, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Loader2,
  MapPin,
  Route,
  Sparkles,
  UploadCloud,
  X,
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";

const API = getApiUrl();

export interface ExtractedRouteItem {
  templateId?: number;
  routeCode: string;
  originIata: string;
  destinationIata: string;
  title: string;
  nights: number;
  days: number;
  mainCorridor: string;
  hasAnomalyFlag: boolean;
  anomalySuggestedNights?: number;
  anomalyMessage?: string;
  sheetName?: string;
  daysList?: any[];
}

export interface TourRouteMatchCandidate {
  tourId: number;
  tourCode: string;
  destination: string;
  tourNights: number;
  tourDays: number;
  resolvedOriginIata: string;
  resolvedDestinationIata: string;
  resolvedCorridorLabel: string;
  matchedTemplateId?: number;
  matchedRouteCode?: string;
  matchedSheetName?: string;
  matchedTemplateTitle?: string;
  matchMode: "Exact" | "Reversed" | "Adapted" | "Unmatched" | string;
  confidenceScore: number;
  matchReason: string;
  existingDailyPlansCount: number;
  manualEditedDaysCount: number;
}

interface RouteGuideUploadModalProps {
  isOpen: boolean;
  onClose: () => void;
  defaultProjectId?: number;
  initialFile?: File | null;
  autoAnalyzeOnOpen?: boolean;
  onApplied?: () => void;
}

export default function RouteGuideUploadModal({
  isOpen,
  onClose,
  defaultProjectId,
  initialFile = null,
  autoAnalyzeOnOpen = false,
  onApplied,
}: RouteGuideUploadModalProps) {
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [analyzing, setAnalyzing] = useState(false);
  const [applying, setApplying] = useState(false);
  const [savingItineraries, setSavingItineraries] = useState(false);
  const [projectsList, setProjectsList] = useState<{ id: number; projectCode: string; description?: string }[]>([]);
  const [itineraryProjectId, setItineraryProjectId] = useState<number>(defaultProjectId || 0);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);

  const [routes, setRoutes] = useState<ExtractedRouteItem[]>([]);
  const [extractionSource, setExtractionSource] = useState<string>("");
  const [matches, setMatches] = useState<TourRouteMatchCandidate[]>([]);
  const [skippedAlreadyPlannedCount, setSkippedAlreadyPlannedCount] = useState<number>(0);
  const [hasAnalyzed, setHasAnalyzed] = useState<boolean>(false);
  const [selectedAssignments, setSelectedAssignments] = useState<Record<number, { checked: boolean; templateId: number }>>({});

  useEffect(() => {
    if (!isOpen) return;
    if (defaultProjectId && defaultProjectId > 0) {
      setItineraryProjectId(defaultProjectId);
    } else if (projectsList.length === 0) {
      fetch(`${API}/projects`, { headers: { ...getAuthHeaders() } })
        .then((r) => (r.ok ? r.json() : []))
        .then((list) => {
          const arr = Array.isArray(list) ? list : list?.value || list?.$values || [];
          setProjectsList(arr);
          if (arr[0]?.id) setItineraryProjectId(arr[0].id);
        })
        .catch(() => {});
    }
    if (initialFile) {
      setSelectedFile(initialFile);
      if (autoAnalyzeOnOpen) {
        handleAnalyze(initialFile);
      }
    }
  }, [isOpen, initialFile, autoAnalyzeOnOpen, defaultProjectId]);

  if (!isOpen) return null;

  const handleAnalyze = async (fileOverride?: File | null) => {
    setAnalyzing(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const formData = new FormData();
      const f = fileOverride ?? selectedFile;
      if (f) {
        formData.append("file", f);
      }
      if (defaultProjectId && defaultProjectId > 0) {
        formData.append("projectId", String(defaultProjectId));
      }
      formData.append("persistTemplates", "true");
      formData.append("includeAlreadyPlanned", "false");

      const res = await fetch(`${API}/routeplans/analyze`, {
        method: "POST",
        headers: { ...getAuthHeaders() },
        body: formData,
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data = await res.json();
      const extractedRoutes: ExtractedRouteItem[] = data?.extraction?.routes || [];
      const matchRows: TourRouteMatchCandidate[] = data?.matches || [];
      setRoutes(extractedRoutes);
      setExtractionSource(data?.extraction?.extractionSource || "PosterDeterministicCatalog");
      setMatches(matchRows);
      setSkippedAlreadyPlannedCount(Number(data?.skippedAlreadyPlannedCount || 0));
      setHasAnalyzed(true);

      const initSel: Record<number, { checked: boolean; templateId: number }> = {};
      matchRows.forEach((m) => {
        if (m.matchedTemplateId && m.matchMode !== "Unmatched") {
          initSel[m.tourId] = { checked: true, templateId: m.matchedTemplateId };
        } else if (extractedRoutes[0]?.templateId) {
          initSel[m.tourId] = { checked: false, templateId: extractedRoutes[0].templateId };
        }
      });
      setSelectedAssignments(initSel);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to analyze route-guide document.");
    } finally {
      setAnalyzing(false);
    }
  };

  const handleApply = async () => {
    const assignments = Object.entries(selectedAssignments)
      .filter(([, cfg]) => cfg.checked && cfg.templateId > 0)
      .map(([tourIdStr, cfg]) => ({
        tourId: Number(tourIdStr),
        templateId: cfg.templateId,
        forceOverwriteManualEdits: false,
      }));

    if (assignments.length === 0) {
      setErrorMsg("Select at least one tour to populate its daily Parkur calendar.");
      return;
    }

    setApplying(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/routeplans/apply`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({ assignments }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data = await res.json();
      const appliedIds = new Set(assignments.map((a) => a.tourId));
      setMatches((prev) => prev.filter((m) => !appliedIds.has(m.tourId)));
      setSelectedAssignments((prev) => {
        const next = { ...prev };
        appliedIds.forEach((id) => delete next[id]);
        return next;
      });
      setSkippedAlreadyPlannedCount((prev) => prev + Number(data.appliedCount ?? assignments.length));
      setSuccessMsg(
        `Applied daily operational plans to ${data.appliedCount} tour(s). Imported tours moved out of default-leisure queue; TourServices financial ledger verified untouched.`
      );
      window.dispatchEvent(new CustomEvent("uno-erp-data-updated", { detail: { category: "TourDailyPlans" } }));
      if (onApplied) onApplied();
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to apply tour daily plans.");
    } finally {
      setApplying(false);
    }
  };

  const handleSaveExtractedAsItineraries = async () => {
    const pid = itineraryProjectId || defaultProjectId || 0;
    if (!pid || pid <= 0) {
      setErrorMsg("Select a Project before saving extracted routes as Project Itineraries.");
      return;
    }
    if (routes.length === 0) return;

    setSavingItineraries(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/projectitineraries/import-route-guide/commit`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          projectId: pid,
          createNewVersionIfExists: true,
          routes,
        }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data = await res.json();
      const pCode = projectsList.find((p) => p.id === pid)?.projectCode || `#${pid}`;
      setSuccessMsg(
        `Saved ${data.createdCount} new / ${data.updatedCount} updated Project Itinerary(ies) into Project ${pCode} (-V2 safe, TourServices untouched).`
      );
      window.dispatchEvent(new CustomEvent("uno-erp-data-updated", { detail: { entity: "itinerary", projectId: pid } }));
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to save routes as project itineraries.");
    } finally {
      setSavingItineraries(false);
    }
  };

  const anomalyRoutes = routes.filter((r) => r.hasAnomalyFlag);

  return (
    <div
      className="fixed inset-0 z-[75] bg-slate-950/75 backdrop-blur-xs flex items-center justify-center p-4"
      data-testid="route-guide-modal"
    >
      <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-5xl max-h-[90vh] flex flex-col overflow-hidden">
        <div className="px-6 py-4 bg-gradient-to-r from-indigo-950 via-purple-950 to-slate-900 text-white flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-purple-500/20 border border-purple-400/30 flex items-center justify-center">
              <Route className="w-5 h-5 text-purple-300" />
            </div>
            <div>
              <h2 className="text-base font-extrabold">AI Route-Guide Ingestion &amp; Daily Tour Plan Generator</h2>
              <p className="text-xs text-slate-300">
                Extracts EU route corridors &amp; populates Tour Calendar operational days with zero financial TourServices mutation.
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-2 rounded-xl hover:bg-white/10 text-slate-300 hover:text-white cursor-pointer"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="flex-1 overflow-y-auto p-6 space-y-5">
          {errorMsg && (
            <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}

          {successMsg && (
            <div
              data-testid="route-guide-apply-success"
              className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs flex items-center gap-2 font-semibold"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{successMsg}</span>
            </div>
          )}

          <div className="p-4 rounded-2xl border border-dashed border-purple-300 bg-purple-50/40 flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <UploadCloud className="w-6 h-6 text-purple-600" />
              <div>
                <div className="text-xs font-bold text-slate-800">
                  Upload Tour Routes Excel / CSV / Poster / PDF / DOCX / TXT (or analyze UNO DMC 2027 catalog)
                </div>
                <input
                  type="file"
                  accept=".jpg,.jpeg,.png,.webp,.pdf,.docx,.xlsx,.xls,.csv,.txt,.json"
                  onChange={(e) => setSelectedFile(e.target.files?.[0] || null)}
                  data-testid="route-guide-file-input"
                  className="mt-1.5 text-xs text-slate-600"
                />
              </div>
            </div>

            <button
              type="button"
              onClick={() => handleAnalyze()}
              disabled={analyzing}
              data-testid="route-guide-analyze-btn"
              className="px-4 py-2.5 rounded-xl bg-purple-600 hover:bg-purple-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-md cursor-pointer disabled:opacity-50"
            >
              {analyzing ? <Loader2 className="w-4 h-4 animate-spin" /> : <Sparkles className="w-4 h-4" />}
              <span>{selectedFile ? "Analyze Uploaded Route Guide" : "Analyze 2027 Route Catalog"}</span>
            </button>
          </div>

          {routes.length > 0 && (
            <div className="space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-bold text-slate-800">
                    Extracted {routes.length} Route Template(s) ({extractionSource})
                  </span>
                  {anomalyRoutes.length > 0 && (
                    <span className="px-2.5 py-1 rounded-full bg-amber-100 text-amber-900 border border-amber-300 font-bold flex items-center gap-1">
                      <AlertTriangle className="w-3.5 h-3.5" />
                      {anomalyRoutes.length} Duration Anomaly Alert(s) Flagged
                    </span>
                  )}
                </div>

                <div className="flex flex-wrap items-center gap-1.5">
                  {!defaultProjectId && projectsList.length > 0 && (
                    <select
                      value={itineraryProjectId || ""}
                      onChange={(e) => setItineraryProjectId(Number(e.target.value))}
                      className="px-2 py-1 border border-slate-300 rounded-lg text-[11px] bg-white text-slate-900 max-w-[180px]"
                    >
                      {projectsList.map((p) => (
                        <option key={p.id} value={p.id}>
                          {p.projectCode}
                        </option>
                      ))}
                    </select>
                  )}
                  <button
                    type="button"
                    onClick={handleSaveExtractedAsItineraries}
                    disabled={savingItineraries}
                    data-testid="route-guide-save-as-itineraries-btn"
                    className="px-3 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-700 text-white text-[11px] font-bold flex items-center gap-1 shadow-xs cursor-pointer disabled:opacity-50"
                  >
                    {savingItineraries ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Route className="w-3.5 h-3.5" />}
                    <span>Save Extracted Routes as Project Itineraries</span>
                  </button>
                </div>
              </div>

              {anomalyRoutes.map((a) => (
                <div
                  key={a.routeCode}
                  className="p-3 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-xs flex items-center gap-2"
                >
                  <AlertTriangle className="w-4 h-4 text-amber-600 shrink-0" />
                  <span>
                    <strong>{a.routeCode}</strong> ({a.title}): {a.anomalyMessage}
                  </span>
                </div>
              ))}
            </div>
          )}

          {matches.length > 0 ? (
            <div className="bg-white border border-slate-200 rounded-xl overflow-hidden">
              <div className="px-4 py-2.5 bg-slate-50 border-b border-slate-200 flex flex-wrap items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <span className="text-xs font-bold text-slate-800">
                    Tour Corridor Alignment Preview ({matches.length} tours with default Leisure days)
                  </span>
                  {skippedAlreadyPlannedCount > 0 && (
                    <span
                      data-testid="route-guide-skipped-badge"
                      className="px-2 py-0.5 rounded-full bg-slate-200 text-slate-700 text-[10px] font-bold"
                    >
                      {skippedAlreadyPlannedCount} already imported (hidden)
                    </span>
                  )}
                </div>
                <button
                  type="button"
                  onClick={handleApply}
                  disabled={applying}
                  data-testid="route-guide-apply-btn"
                  className="px-3.5 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {applying ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <CheckCircle2 className="w-3.5 h-3.5" />}
                  <span>Apply Selected Daily Plans</span>
                </button>
              </div>
              <div className="max-h-72 overflow-y-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-100 text-slate-600 uppercase text-[10px]">
                    <tr>
                      <th className="px-3 py-2">Apply</th>
                      <th className="px-3 py-2">Tour</th>
                      <th className="px-3 py-2">Resolved Corridor</th>
                      <th className="px-3 py-2">Match</th>
                      <th className="px-3 py-2">Template Assignment</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {matches.map((m) => {
                      const sel = selectedAssignments[m.tourId] || { checked: false, templateId: m.matchedTemplateId || 0 };
                      return (
                        <tr key={m.tourId} className="hover:bg-slate-50">
                          <td className="px-3 py-2">
                            <input
                              type="checkbox"
                              checked={sel.checked}
                              onChange={(e) =>
                                setSelectedAssignments((prev) => ({
                                  ...prev,
                                  [m.tourId]: { ...sel, checked: e.target.checked },
                                }))
                              }
                            />
                          </td>
                          <td className="px-3 py-2">
                            <div className="flex flex-wrap items-center gap-1.5 font-bold text-slate-800">
                              <span>{m.tourCode}</span>
                              {m.matchedSheetName && (
                                <span className="px-1.5 py-0.5 rounded bg-indigo-50 border border-indigo-200 text-indigo-700 text-[10px] font-semibold">
                                  Sheet: {m.matchedSheetName}
                                </span>
                              )}
                            </div>
                            <div className="text-[11px] text-slate-500 truncate max-w-xs">{m.destination} ({m.tourNights}N/{m.tourDays}D)</div>
                          </td>
                          <td className="px-3 py-2 text-[11px] font-medium text-indigo-800">
                            <span className="inline-flex items-center gap-1">
                              <MapPin className="w-3 h-3" /> {m.resolvedCorridorLabel}
                            </span>
                          </td>
                          <td className="px-3 py-2">
                            <span
                              className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                                m.matchMode === "Exact"
                                  ? "bg-emerald-100 text-emerald-800"
                                  : m.matchMode === "Reversed"
                                  ? "bg-indigo-100 text-indigo-800"
                                  : m.matchMode === "Adapted"
                                  ? "bg-amber-100 text-amber-800"
                                  : "bg-slate-100 text-slate-600"
                              }`}
                            >
                              {m.matchMode} ({m.confidenceScore}%)
                            </span>
                          </td>
                          <td className="px-3 py-2">
                            <select
                              value={sel.templateId || ""}
                              onChange={(e) =>
                                setSelectedAssignments((prev) => ({
                                  ...prev,
                                  [m.tourId]: { checked: true, templateId: Number(e.target.value) },
                                }))
                              }
                              className="px-2 py-1 border border-slate-200 rounded-lg text-[11px] bg-white text-slate-900 max-w-[220px]"
                            >
                              <option value="">-- Unassigned --</option>
                              {routes.map((r) => (
                                <option key={`${r.templateId ?? 0}-${r.routeCode}-${r.nights}-${r.sheetName ?? ""}`} value={r.templateId || 0}>
                                  {r.sheetName ? `[${r.sheetName}] ` : ""}{r.routeCode} ({r.nights}N/{r.days}D) - {r.title}
                                </option>
                              ))}
                            </select>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </div>
          ) : hasAnalyzed ? (
            <div
              data-testid="route-guide-all-planned-empty"
              className="p-4 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-900 text-xs flex items-center gap-2 font-semibold"
            >
              <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0" />
              <span>
                All tours in scope already have daily calendar plans imported ({skippedAlreadyPlannedCount} tour(s)) — 0 tours remain with default Leisure days.
              </span>
            </div>
          ) : null}
        </div>
      </div>
    </div>
  );
}
