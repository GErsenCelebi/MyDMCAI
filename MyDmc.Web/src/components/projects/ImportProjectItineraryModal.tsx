"use client";

import React, { useEffect, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  Folder,
  Loader2,
  MapPin,
  Sparkles,
  UploadCloud,
  X,
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";
import type { ExtractedRouteItem } from "@/components/route-plans/RouteGuideUploadModal";

const API = getApiUrl();

export interface ProjectItineraryImportPreviewItem {
  route: ExtractedRouteItem;
  recommendedForProject: boolean;
  projectMatchScore: number;
  projectMatchReason: string;
  matchedProjectTourCodes: string[];
  alreadyExistsInProject: boolean;
  existingItineraryId?: number | null;
}

export interface ProjectItineraryImportSummary {
  projectId: number;
  projectCode?: string;
  createdCount: number;
  updatedCount: number;
}

interface ProjectOption {
  id: number;
  projectCode: string;
  description?: string;
}

interface ImportProjectItineraryModalProps {
  isOpen: boolean;
  onClose: () => void;
  projectId?: number;
  projectCode?: string;
  initialFile?: File | null;
  autoAnalyzeOnOpen?: boolean;
  onImported?: (result?: ProjectItineraryImportSummary) => void;
}

export default function ImportProjectItineraryModal({
  isOpen,
  onClose,
  projectId,
  projectCode,
  initialFile = null,
  autoAnalyzeOnOpen = false,
  onImported,
}: ImportProjectItineraryModalProps) {
  const [projectsList, setProjectsList] = useState<ProjectOption[]>([]);
  const [activeProjectId, setActiveProjectId] = useState<number>(projectId || 0);
  const [loadingProjects, setLoadingProjects] = useState(false);

  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [analyzing, setAnalyzing] = useState(false);
  const [committing, setCommitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [extractionSource, setExtractionSource] = useState<string | null>(null);
  const [resolvedProjectCode, setResolvedProjectCode] = useState<string>(projectCode || "");
  const [items, setItems] = useState<ProjectItineraryImportPreviewItem[]>([]);
  const [selectedKeys, setSelectedKeys] = useState<Record<string, boolean>>({});
  const [createNewVersionIfExists, setCreateNewVersionIfExists] = useState(true);

  const handleAnalyze = async (fileOverride?: File | null, targetProjIdOverride?: number) => {
    const pid = targetProjIdOverride ?? activeProjectId ?? 0;
    const f = fileOverride !== undefined ? fileOverride : selectedFile;
    if (!pid || pid <= 0) {
      setErrorMsg("Select a Target Project before scanning route-guide itineraries.");
      return;
    }

    setAnalyzing(true);
    setErrorMsg(null);
    setItems([]);
    try {
      const form = new FormData();
      form.append("projectId", String(pid));
      form.append("documentName", f?.name || "TourRoutes.jpeg");
      if (f) {
        form.append("file", f);
      }

      const res = await fetch(`${API}/projectitineraries/import-route-guide/preview`, {
        method: "POST",
        headers: { ...getAuthHeaders() },
        body: form,
      });
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err?.error || `Analyze failed (${res.status})`);
      }

      const data = await res.json();
      const loadedItems: ProjectItineraryImportPreviewItem[] = Array.isArray(data?.items) ? data.items : [];
      setItems(loadedItems);
      setExtractionSource(data?.extractionSource || null);
      if (data?.projectCode) setResolvedProjectCode(data.projectCode);

      const recommendedCount = loadedItems.filter((i) => i.recommendedForProject).length;
      const initSel: Record<string, boolean> = {};
      loadedItems.forEach((it, idx) => {
        const key = `${it.route.sheetName ?? ""}|${it.route.routeCode}|${it.route.nights}|${idx}`;
        initSel[key] = recommendedCount > 0 ? it.recommendedForProject : true;
      });
      setSelectedKeys(initSel);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to analyze route guide file.");
    } finally {
      setAnalyzing(false);
    }
  };

  useEffect(() => {
    if (!isOpen) return;

    let cancelled = false;
    setErrorMsg(null);
    setItems([]);
    setSelectedKeys({});
    setExtractionSource(null);
    setSelectedFile(initialFile ?? null);

    if (projectId && projectId > 0) {
      setActiveProjectId(projectId);
      setResolvedProjectCode(projectCode || "");
      if (autoAnalyzeOnOpen && initialFile) {
        handleAnalyze(initialFile, projectId);
      }
      return;
    }

    setLoadingProjects(true);
    fetch(`${API}/projects`, { headers: { ...getAuthHeaders() } })
      .then((r) => (r.ok ? r.json() : []))
      .then((list) => {
        if (cancelled) return;
        const arr: ProjectOption[] = Array.isArray(list) ? list : list?.value || list?.$values || [];
        setProjectsList(arr);
        const firstId = arr[0]?.id || 0;
        const firstCode = arr[0]?.projectCode || "";
        setActiveProjectId(firstId);
        setResolvedProjectCode(firstCode);
        if (autoAnalyzeOnOpen && initialFile && firstId > 0) {
          handleAnalyze(initialFile, firstId);
        }
      })
      .catch(() => {
        if (!cancelled) setErrorMsg("Failed to load projects list.");
      })
      .finally(() => {
        if (!cancelled) setLoadingProjects(false);
      });

    return () => {
      cancelled = true;
    };
  }, [isOpen, projectId, initialFile, autoAnalyzeOnOpen]);

  if (!isOpen) return null;

  const getItemKey = (item: ProjectItineraryImportPreviewItem, idx: number) =>
    `${item.route.sheetName ?? ""}|${item.route.routeCode}|${item.route.nights}|${idx}`;

  const handleSelectRecommended = () => {
    const next: Record<string, boolean> = {};
    items.forEach((it, idx) => {
      next[getItemKey(it, idx)] = it.recommendedForProject;
    });
    setSelectedKeys(next);
  };

  const handleSelectAll = (checked: boolean) => {
    const next: Record<string, boolean> = {};
    items.forEach((it, idx) => {
      next[getItemKey(it, idx)] = checked;
    });
    setSelectedKeys(next);
  };

  const selectedRoutes = items
    .filter((it, idx) => selectedKeys[getItemKey(it, idx)])
    .map((it) => it.route);

  const anomalyItems = items.filter((i) => i.route.hasAnomalyFlag);

  const handleProjectChange = (nextPid: number) => {
    setActiveProjectId(nextPid);
    const found = projectsList.find((p) => p.id === nextPid);
    if (found) setResolvedProjectCode(found.projectCode);
    if (nextPid > 0 && (selectedFile || items.length > 0)) {
      handleAnalyze(selectedFile, nextPid);
    }
  };

  const handleCommit = async () => {
    if (!activeProjectId || activeProjectId <= 0) {
      setErrorMsg("Select a target Project first.");
      return;
    }
    if (selectedRoutes.length === 0) {
      setErrorMsg("Select at least one route block to import into this project's itineraries.");
      return;
    }

    setCommitting(true);
    setErrorMsg(null);
    try {
      const res = await fetch(`${API}/projectitineraries/import-route-guide/commit`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          projectId: activeProjectId,
          createNewVersionIfExists,
          routes: selectedRoutes,
        }),
      });
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err?.error || `Import failed (${res.status})`);
      }
      const data = await res.json();

      if (typeof window !== "undefined") {
        window.dispatchEvent(
          new CustomEvent("uno-erp-data-updated", {
            detail: { entity: "itinerary", action: "import", projectId: activeProjectId, result: data },
          })
        );
      }

      if (onImported) {
        onImported({
          projectId: activeProjectId,
          projectCode: resolvedProjectCode || undefined,
          createdCount: Number(data?.createdCount ?? selectedRoutes.length),
          updatedCount: Number(data?.updatedCount ?? 0),
        });
      }
      onClose();
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to import itineraries.");
    } finally {
      setCommitting(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-[80] bg-slate-950/70 backdrop-blur-xs flex items-center justify-center p-4"
      data-testid="import-project-itinerary-modal"
    >
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-2xl shadow-2xl max-w-5xl w-full max-h-[92vh] flex flex-col overflow-hidden">
        <div className="px-6 py-4 bg-gradient-to-r from-indigo-900 via-purple-900 to-slate-900 text-white flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="p-2 rounded-xl bg-white/15">
              <UploadCloud className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-base font-extrabold">
                Import Project Itineraries from Route Guide
              </h3>
              <p className="text-xs text-purple-200">
                Project {resolvedProjectCode || (activeProjectId > 0 ? `#${activeProjectId}` : "Selection")} • Upload TourRoutes_2027.xlsx, CSV, or TourRoutes.jpeg to create editable itineraries.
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

          {/* Target Project Picker when invoked from Master Data Hub or AI Assistant without a locked project */}
          {(!projectId || projectId <= 0) && (
            <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/70 border border-slate-200 dark:border-slate-700 flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-2 text-xs font-bold text-slate-800 dark:text-slate-100">
                <Folder className="w-4 h-4 text-indigo-600" />
                <span>Target Project:</span>
              </div>
              {loadingProjects ? (
                <span className="text-xs text-slate-500 flex items-center gap-1.5">
                  <Loader2 className="w-3.5 h-3.5 animate-spin" /> Loading projects...
                </span>
              ) : (
                <select
                  value={activeProjectId || ""}
                  onChange={(e) => handleProjectChange(Number(e.target.value))}
                  data-testid="project-itinerary-target-project-select"
                  className="px-3 py-1.5 border border-slate-300 dark:border-slate-600 rounded-lg text-xs font-semibold bg-white text-slate-900 min-w-[260px]"
                >
                  {projectsList.length === 0 && <option value="">-- No projects found --</option>}
                  {projectsList.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.projectCode} {p.description ? `— ${p.description}` : ""}
                    </option>
                  ))}
                </select>
              )}
            </div>
          )}

          <div className="p-4 rounded-2xl border border-dashed border-purple-300 bg-purple-50/40 dark:bg-purple-950/20 flex flex-wrap items-center justify-between gap-3">
            <div className="space-y-1">
              <div className="text-xs font-bold text-slate-800 dark:text-slate-100">
                Select Route Guide Workbook / Poster (.xlsx / .xls / .csv / .jpeg / .pdf)
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <input
                  type="file"
                  accept=".jpg,.jpeg,.png,.webp,.pdf,.docx,.xlsx,.xls,.csv,.txt,.json"
                  onChange={(e) => setSelectedFile(e.target.files?.[0] || null)}
                  data-testid="project-itinerary-file-input"
                  className="text-xs text-slate-700 dark:text-slate-300"
                />
                {selectedFile && (
                  <span className="px-2 py-0.5 rounded bg-indigo-100 text-indigo-800 text-[11px] font-semibold">
                    {selectedFile.name}
                  </span>
                )}
              </div>
            </div>
            <button
              type="button"
              onClick={() => handleAnalyze()}
              disabled={analyzing}
              data-testid="project-itinerary-analyze-btn"
              className="px-4 py-2.5 rounded-xl bg-purple-600 hover:bg-purple-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-md cursor-pointer disabled:opacity-50"
            >
              {analyzing ? <Loader2 className="w-4 h-4 animate-spin" /> : <Sparkles className="w-4 h-4" />}
              <span>{selectedFile ? "Scan Uploaded Route Guide" : "Analyze 2027 Route Catalog"}</span>
            </button>
          </div>

          {items.length > 0 && (
            <div className="space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                <div className="flex items-center gap-2 font-bold text-slate-800 dark:text-slate-100">
                  <span>
                    Found {items.length} Route(s) ({extractionSource})
                  </span>
                  <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 text-[10px]">
                    {items.filter((i) => i.recommendedForProject).length} recommended for this project
                  </span>
                  {anomalyItems.length > 0 && (
                    <span className="px-2 py-0.5 rounded-full bg-amber-100 text-amber-800 border border-amber-200 text-[10px]">
                      {anomalyItems.length} duration anomaly flagged
                    </span>
                  )}
                </div>

                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    onClick={handleSelectRecommended}
                    className="px-2.5 py-1 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-800 text-[11px] font-bold hover:bg-emerald-100 cursor-pointer"
                  >
                    Select Recommended
                  </button>
                  <button
                    type="button"
                    onClick={() => handleSelectAll(true)}
                    className="px-2.5 py-1 rounded-lg bg-slate-100 border border-slate-200 text-slate-700 text-[11px] font-semibold hover:bg-slate-200 cursor-pointer"
                  >
                    Select All
                  </button>
                  <button
                    type="button"
                    onClick={() => handleSelectAll(false)}
                    className="px-2.5 py-1 rounded-lg bg-slate-100 border border-slate-200 text-slate-700 text-[11px] font-semibold hover:bg-slate-200 cursor-pointer"
                  >
                    Clear
                  </button>
                </div>
              </div>

              {anomalyItems.map((a, i) => (
                <div
                  key={`${a.route.routeCode}-${i}`}
                  className="p-2.5 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-xs flex items-center gap-2"
                >
                  <AlertTriangle className="w-4 h-4 text-amber-600 shrink-0" />
                  <span>
                    <strong>{a.route.routeCode}</strong>: {a.route.anomalyMessage}
                  </span>
                </div>
              ))}

              <div className="border border-slate-200 dark:border-slate-700 rounded-xl overflow-hidden bg-white dark:bg-slate-900">
                <div className="max-h-72 overflow-y-auto">
                  <table className="w-full text-left text-xs">
                    <thead className="bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 uppercase text-[10px] sticky top-0">
                      <tr>
                        <th className="px-3 py-2">Import</th>
                        <th className="px-3 py-2">Code / Sheet</th>
                        <th className="px-3 py-2">Corridor & Title</th>
                        <th className="px-3 py-2">Duration</th>
                        <th className="px-3 py-2">Project Relevance</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                      {items.map((it, idx) => {
                        const key = getItemKey(it, idx);
                        const checked = !!selectedKeys[key];
                        return (
                          <tr key={key} className="hover:bg-slate-50 dark:hover:bg-slate-800/50">
                            <td className="px-3 py-2">
                              <input
                                type="checkbox"
                                checked={checked}
                                onChange={(e) =>
                                  setSelectedKeys((prev) => ({ ...prev, [key]: e.target.checked }))
                                }
                              />
                            </td>
                            <td className="px-3 py-2 font-mono font-bold text-slate-800 dark:text-slate-100">
                              <div className="flex flex-wrap items-center gap-1">
                                <span>{it.route.routeCode}</span>
                                {it.route.sheetName && (
                                  <span className="px-1.5 py-0.5 rounded bg-indigo-50 border border-indigo-200 text-indigo-700 text-[10px] font-semibold">
                                    Sheet: {it.route.sheetName}
                                  </span>
                                )}
                                {it.alreadyExistsInProject && (
                                  <span className="px-1.5 py-0.5 rounded bg-amber-50 border border-amber-200 text-amber-800 text-[10px] font-semibold">
                                    Exists in Project
                                  </span>
                                )}
                              </div>
                            </td>
                            <td className="px-3 py-2">
                              <div className="font-semibold text-slate-800 dark:text-slate-100 flex items-center gap-1">
                                <MapPin className="w-3 h-3 text-indigo-500 shrink-0" />
                                <span>{it.route.originIata} → {it.route.destinationIata}</span>
                              </div>
                              <div className="text-[11px] text-slate-500 truncate max-w-xs">{it.route.title}</div>
                            </td>
                            <td className="px-3 py-2 font-semibold text-slate-700 dark:text-slate-200">
                              {it.route.hasAnomalyFlag && it.route.anomalySuggestedNights
                                ? `${it.route.anomalySuggestedNights}N / ${it.route.daysList?.length || it.route.days}D`
                                : `${it.route.nights}N / ${it.route.days}D`}
                            </td>
                            <td className="px-3 py-2">
                              {it.recommendedForProject ? (
                                <span className="inline-block px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 text-[10px] font-bold">
                                  Recommended ({it.projectMatchScore}%)
                                </span>
                              ) : (
                                <span className="inline-block px-2 py-0.5 rounded-full bg-slate-100 text-slate-600 text-[10px]">
                                  Catalog Route
                                </span>
                              )}
                              <div className="text-[11px] text-slate-500 mt-0.5">{it.projectMatchReason}</div>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-3 pt-2">
                <label className="flex items-center gap-2 text-xs text-slate-700 dark:text-slate-300 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={createNewVersionIfExists}
                    onChange={(e) => setCreateNewVersionIfExists(e.target.checked)}
                  />
                  <span>
                    Save as new itinerary version (-V2) when code already exists (recommended — zero regression on linked tours)
                  </span>
                </label>

                <button
                  type="button"
                  onClick={handleCommit}
                  disabled={committing || selectedRoutes.length === 0}
                  data-testid="project-itinerary-commit-btn"
                  className="px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-md cursor-pointer disabled:opacity-50"
                >
                  {committing ? <Loader2 className="w-4 h-4 animate-spin" /> : <CheckCircle2 className="w-4 h-4" />}
                  <span>Import {selectedRoutes.length} Itinerary(ies) to Project</span>
                </button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
