"use client";

import React, { useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  ArrowRight,
  BedDouble,
  Bus,
  CheckCircle2,
  Clock,
  Compass,
  Hotel,
  Loader2,
  MapPin,
  Plus,
  Route,
  Search,
  ShieldCheck,
  Sparkles,
  Star,
  Trash2,
  UploadCloud,
  Users,
  X,
} from "lucide-react";
import { getApiUrl } from "@/lib/apiConfig";
import { getAuthHeaders } from "@/lib/auth";
import NumericInput from "@/components/ui/NumericInput";

const API = getApiUrl();

export interface Stage1Stop {
  stopOrder: number;
  city: string;
  countryCode: string;
  rateHawkRegionId: number;
  nights: number;
  distanceFromPrevKm: number;
  estimatedDrivingHours: number;
  mandatoryEc561BreakInserted: boolean;
}

export interface Stage1RoutePlan {
  regionKey: string;
  regionDisplayName: string;
  routeTopology: string;
  seasonAnchorMode: string;
  totalNights: number;
  totalDays: number;
  totalPax: number;
  totalCoachKm: number;
  ec561Compliant: boolean;
  stops: Stage1Stop[];
  appliedRegulations: string[];
}

export interface MulticompleteHit {
  regionId: number;
  city: string;
  countryCode: string;
  displayLabel: string;
  cacheSource: string;
}

export interface SoftBookingHotelOption {
  alternativeRank: number;
  alternativeLabel: string;
  starRating: number;
  city: string;
  hotelName: string;
  nights: number;
  effectiveDblRate: number;
  effectiveTplRate: number;
  effectiveSglRate: number;
  usedDblRooms: number;
  usedTplRooms: number;
  usedSglRooms: number;
  usedTotalRooms: number;
  isTplSubstituted: boolean;
  additionalRoomsDelta: number;
  blendedEurPerRoomNight: number;
  blendedEurPerPaxNight: number;
  totalStayCostEur: number;
  provenance: string;
}

export interface SoftBookingTierMatrix {
  tierKey: string;
  starRating: number;
  alternativeRank: number;
  alternativeLabel: string;
  blendedEurPerRoomNight: number;
  blendedEurPerPaxNight: number;
  totalPackageHotelCostEur: number;
  anyTplSubstitutedCount: number;
  cityHotels: SoftBookingHotelOption[];
}

export interface SoftBookingMatrixResponse {
  zeroHardBookingCallsVerified: boolean;
  quoteTtlMinutes: number;
  quoteExpiresAtUtc: string;
  seasonAnchorMode: string;
  checkInAnchorDate: string;
  providerUsed?: string;
  provenanceBanner?: string;
  fallbackWarning?: string | null;
  cacheHitCount?: number;
  outboundHttpCallCount?: number;
  requestedRoomMix: {
    totalPax: number;
    dblRooms: number;
    tplRooms: number;
    sglRooms: number;
    totalRooms: number;
    capacityCheckPax: number;
  };
  matrixTiers: SoftBookingTierMatrix[];
}

interface ProjectOption {
  id: number;
  name?: string;
  projectName?: string;
  projectCode?: string;
}

interface RateHawkSoftBookingWizardProps {
  isOpen: boolean;
  onClose: () => void;
  defaultProjectId?: number;
  defaultPrompt?: string;
  onSnapshotSaved?: (savedItinerary: any) => void;
}

export default function RateHawkSoftBookingWizard({
  isOpen,
  onClose,
  defaultProjectId,
  defaultPrompt = "Central Europe Imperial 6 nights 36 pax Prague Vienna Budapest",
  onSnapshotSaved,
}: RateHawkSoftBookingWizardProps) {
  const [prompt, setPrompt] = useState(defaultPrompt);
  const [routeTopology, setRouteTopology] = useState<"OpenJaw" | "CircularLoop">("OpenJaw");
  const [seasonAnchorMode, setSeasonAnchorMode] = useState<"ShoulderMayOct" | "PeakSummer" | "ExactDate">("ShoulderMayOct");
  const [exactCheckInDate, setExactCheckInDate] = useState<string>("");
  const [totalPax, setTotalPax] = useState<number>(36);
  const [totalNights, setTotalNights] = useState<number>(6);
  const [targetMarginPct, setTargetMarginPct] = useState<number>(20);
  const [explicitTplRooms, setExplicitTplRooms] = useState<number>(2);

  const [routePlan, setRoutePlan] = useState<Stage1RoutePlan | null>(null);
  const [stops, setStops] = useState<{ city: string; countryCode: string; nights: number; drivingHours?: number; breakInserted?: boolean }[]>([
    { city: "Prague", countryCode: "CZ", nights: 2 },
    { city: "Vienna", countryCode: "AT", nights: 2 },
    { city: "Budapest", countryCode: "HU", nights: 2 },
  ]);

  const [cityQuery, setCityQuery] = useState("");
  const [cityHits, setCityHits] = useState<MulticompleteHit[]>([]);
  const [loadingPlan, setLoadingPlan] = useState(false);
  const [loadingMatrix, setLoadingMatrix] = useState(false);
  const [savingTierKey, setSavingTierKey] = useState<string | null>(null);
  const [matrix, setMatrix] = useState<SoftBookingMatrixResponse | null>(null);
  const [selectedTierKey, setSelectedTierKey] = useState<string>("4star-alt1");
  const [selectedProjectId, setSelectedProjectId] = useState<number>(defaultProjectId || 0);
  const [projects, setProjects] = useState<ProjectOption[]>([]);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [useMasterDataOnly, setUseMasterDataOnly] = useState<boolean>(false);
  const [docFile, setDocFile] = useState<File | null>(null);
  const [uploadingDoc, setUploadingDoc] = useState<boolean>(false);
  const [docQuoteResult, setDocQuoteResult] = useState<any | null>(null);
  const [savingDocQuote, setSavingDocQuote] = useState<boolean>(false);
  const [selectedDocTierKey, setSelectedDocTierKey] = useState<string>("");

  useEffect(() => {
    if (!isOpen) return;
    if (defaultProjectId && defaultProjectId > 0) {
      setSelectedProjectId(defaultProjectId);
    } else {
      fetch(`${API}/projects`, { headers: getAuthHeaders() })
        .then((r) => (r.ok ? r.json() : []))
        .then((rows) => {
          const list = Array.isArray(rows) ? rows : rows?.items || [];
          setProjects(list);
          if (list.length > 0 && !selectedProjectId) {
            setSelectedProjectId(list[0].id);
          }
        })
        .catch(() => {});
    }
  }, [isOpen, defaultProjectId]);

  useEffect(() => {
    if (!isOpen) return;
    if (!cityQuery.trim() || cityQuery.trim().length < 2) {
      setCityHits([]);
      return;
    }
    const t = setTimeout(async () => {
      try {
        const res = await fetch(`${API}/ratehawk/soft-booking/multicomplete`, {
          method: "POST",
          headers: { "Content-Type": "application/json", ...getAuthHeaders() },
          body: JSON.stringify({ query: cityQuery.trim() }),
        });
        if (res.ok) {
          setCityHits(await res.json());
        }
      } catch {
        setCityHits([]);
      }
    }, 180);
    return () => clearTimeout(t);
  }, [cityQuery, isOpen]);

  const computedTotalNights = useMemo(
    () => stops.reduce((acc, s) => acc + Math.max(1, Number(s.nights || 1)), 0),
    [stops]
  );

  const handlePlanRoute = async () => {
    setErrorMsg(null);
    setSuccessMsg(null);
    setLoadingPlan(true);
    try {
      const res = await fetch(`${API}/ratehawk/soft-booking/plan-route`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          prompt,
          routeTopology,
          seasonAnchorMode,
          nights: totalNights,
          totalPax,
        }),
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const plan: Stage1RoutePlan = await res.json();
      setRoutePlan(plan);
      setStops(
        (plan.stops || []).map((s) => ({
          city: s.city,
          countryCode: s.countryCode,
          nights: s.nights,
          drivingHours: s.estimatedDrivingHours,
          breakInserted: s.mandatoryEc561BreakInserted,
        }))
      );
      setTotalNights(plan.totalNights);
      setTotalPax(plan.totalPax);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to plan EU corridor.");
    } finally {
      setLoadingPlan(false);
    }
  };

  const handleBuildMatrix = async () => {
    setErrorMsg(null);
    setSuccessMsg(null);
    setLoadingMatrix(true);
    try {
      const res = await fetch(`${API}/itinerary-pricing/soft-booking/matrix`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          totalPax,
          seasonAnchorMode,
          exactCheckInDate: seasonAnchorMode === "ExactDate" && exactCheckInDate ? exactCheckInDate : null,
          explicitTplRooms: explicitTplRooms > 0 ? explicitTplRooms : null,
          useExistingMasterDataHotelsOnly: useMasterDataOnly,
          stops: stops.map((s) => ({ city: s.city, countryCode: s.countryCode, nights: Math.max(1, s.nights) })),
        }),
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data: SoftBookingMatrixResponse = await res.json();
      setMatrix(data);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to build EU 3x(3★/4★) Soft-Booking matrix.");
    } finally {
      setLoadingMatrix(false);
    }
  };

  const handleQuoteFile = async () => {
    if (!docFile) return;
    setUploadingDoc(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    setDocQuoteResult(null);
    try {
      const fd = new FormData();
      fd.append("file", docFile);
      fd.append("masterDataOnly", String(useMasterDataOnly));
      fd.append("targetMarginPct", String(targetMarginPct || 20));
      const res = await fetch(`${API}/itinerary-softbooking/quote-file`, {
        method: "POST",
        headers: { ...getAuthHeaders() },
        body: fd,
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const data = await res.json();
      setDocQuoteResult(data);
      setMatrix(null);

      // Hydrate Stage 1 Corridor Builder from the parsed brief
      const brief = data?.brief;
      if (brief) {
        const activeLegs = Array.isArray(brief.legs)
          ? brief.legs.filter((l: any) => !l.isTransitOnly && Number(l.nights) > 0)
          : [];
        if (activeLegs.length > 0) {
          setStops(
            activeLegs.map((l: any) => ({
              city: l.city,
              countryCode: l.countryCode || "EU",
              nights: Math.max(1, Number(l.nights) || 1),
            }))
          );
          setRoutePlan(null);
        }
        if (Number(brief.totalPax) > 0) setTotalPax(Number(brief.totalPax));
        if (Number(brief.totalNights) > 0) setTotalNights(Number(brief.totalNights));
        if (brief.roomMix && brief.roomMix.tplRooms !== undefined) {
          setExplicitTplRooms(Math.max(0, Number(brief.roomMix.tplRooms) || 0));
        }
        if (brief.startDate) {
          setSeasonAnchorMode("ExactDate");
          setExactCheckInDate(String(brief.startDate).slice(0, 10));
        }
        setPrompt(brief.routeLabel || brief.title || docFile.name);
      }
      setSelectedDocTierKey(data?.tiers?.[0]?.tierKey || "");
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to parse and quote uploaded proposal document.");
    } finally {
      setUploadingDoc(false);
    }
  };

  const handleSaveDocQuote = async () => {
    if (!docQuoteResult?.brief) return;
    const pid = defaultProjectId && defaultProjectId > 0 ? defaultProjectId : selectedProjectId;
    if (!pid) {
      setErrorMsg("Please select a target Project first to save this document quote.");
      return;
    }
    setSavingDocQuote(true);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const res = await fetch(`${API}/itinerary-softbooking/quote`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          brief: docQuoteResult.brief,
          masterDataOnly: useMasterDataOnly,
          targetMarginPct: targetMarginPct || 20,
          saveToProjectId: pid,
          saveTierKey: selectedDocTierKey || undefined,
          useLlm: false,
        }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const saved = await res.json();
      setDocQuoteResult(saved);
      setSuccessMsg(`Saved Document Quote (${saved.savedItineraryCode || "Itinerary"}) to Project #${pid}!`);
      window.dispatchEvent(new CustomEvent("uno-erp-data-updated", { detail: { category: "ProjectItinerary", projectId: pid } }));
      if (onSnapshotSaved) onSnapshotSaved(saved);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to save document quote to project.");
    } finally {
      setSavingDocQuote(false);
    }
  };

  const handleSaveSnapshot = async (tier: SoftBookingTierMatrix) => {
    const pid = defaultProjectId && defaultProjectId > 0 ? defaultProjectId : selectedProjectId;
    if (!pid) {
      setErrorMsg("Please select a target Project first to store this soft-booking snapshot.");
      return;
    }
    setSavingTierKey(tier.tierKey);
    setErrorMsg(null);
    setSuccessMsg(null);
    try {
      const routeTitle = stops.map((s) => s.city).join(" - ");
      const daysPayload = tier.cityHotels.flatMap((h, idx) =>
        Array.from({ length: Math.max(1, h.nights) }, (_, d) => ({
          DayNumber: idx * 2 + d + 1,
          Title: `${h.city} (${h.starRating}★ ${h.hotelName})`,
          City: h.city,
          OvernightCity: h.city,
          MealsIncluded: "Breakfast",
          TransitLeg: idx > 0 && d === 0 ? `Coach transfer to ${h.city}` : "",
          Description: `RateHawk Soft-Booking Quote (${h.alternativeLabel}) — €${h.blendedEurPerPaxNight}/pax/night (${h.usedDblRooms} DBL, ${h.usedTplRooms} TPL, ${h.usedSglRooms} SGL${h.isTplSubstituted ? "; TPL→DBL+SGL substituted" : ""}).`,
        }))
      );

      const res = await fetch(`${API}/ratehawk/soft-booking/save-snapshot`, {
        method: "POST",
        headers: { "Content-Type": "application/json", ...getAuthHeaders() },
        body: JSON.stringify({
          projectId: pid,
          title: `${routePlan?.regionDisplayName || routeTitle} (${tier.starRating}★ ${tier.alternativeLabel})`,
          destination: routeTitle,
          totalNights: computedTotalNights,
          targetPax: totalPax,
          season: seasonAnchorMode === "PeakSummer" ? "Peak Summer 2026" : "Shoulder May-Oct 2026",
          estimatedCostPerPax: Number((tier.totalPackageHotelCostEur / Math.max(1, totalPax)).toFixed(2)),
          targetMarginPct,
          description: `RateHawk Soft-Booking Snapshot (Zero Hard-Booking Calls Verified). Tier: ${tier.tierKey} | 30m TTL Quote | Blended €${tier.blendedEurPerRoomNight}/room/night.`,
          snapshotPayload: daysPayload,
        }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.error || `HTTP ${res.status}`);
      }
      const saved = await res.json();
      setSuccessMsg(`Saved Soft-Booking Quote (${saved.itineraryCode}) to Project #${pid}!`);
      window.dispatchEvent(new CustomEvent("uno-erp-data-updated", { detail: { category: "ProjectItinerary", projectId: pid } }));
      if (onSnapshotSaved) onSnapshotSaved(saved);
    } catch (err: any) {
      setErrorMsg(err?.message || "Failed to save soft-booking snapshot.");
    } finally {
      setSavingTierKey(null);
    }
  };

  if (!isOpen) return null;

  return (
    <div
      className="fixed inset-0 z-[70] bg-slate-950/70 backdrop-blur-xs flex items-center justify-center p-4"
      data-testid="ratehawk-softbooking-modal"
    >
      <div className="bg-white dark:bg-[#0F172A] border border-slate-200 dark:border-slate-800 rounded-2xl shadow-2xl w-full max-w-6xl max-h-[92vh] flex flex-col overflow-hidden">
        {/* Header */}
        <div className="px-6 py-4 bg-gradient-to-r from-indigo-950 via-slate-900 to-cyan-950 text-white flex items-center justify-between border-b border-white/10">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-cyan-500/20 border border-cyan-400/30 flex items-center justify-center">
              <Hotel className="w-5 h-5 text-cyan-300" />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h2 className="text-base font-extrabold tracking-tight">
                  EU Soft-Booking Studio (DataForSEO / Master Data)
                </h2>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-500/20 text-emerald-300 border border-emerald-400/30">
                  ZERO HARD-BOOKING CALLS
                </span>
              </div>
              <p className="text-xs text-slate-300">
                Stage 1: EC 561/2006 Multi-City Corridor • Stage 2: DataForSEO Google Hotels / Master Data 3×(3★ &amp; 4★) Dual-Pricing Matrix
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            data-testid="close-softbooking-modal"
            className="p-2 rounded-xl hover:bg-white/10 text-slate-300 hover:text-white transition-colors cursor-pointer"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="px-6 py-2 bg-slate-50 dark:bg-slate-900 border-b border-slate-200 dark:border-slate-800 empty:hidden space-y-2">
          {errorMsg && (
            <div className="p-3 rounded-xl bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 text-rose-800 dark:text-rose-200 text-xs flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{errorMsg}</span>
            </div>
          )}
          {successMsg && (
            <div
              className="p-3 rounded-xl bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-200 dark:border-emerald-800 text-emerald-800 dark:text-emerald-200 text-xs flex items-center gap-2"
              data-testid="softbooking-save-success"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span className="font-semibold">{successMsg}</span>
            </div>
          )}
        </div>

        <div className="flex-1 overflow-y-auto p-6 space-y-6">

          {/* Stage 1: EU Corridor & Constraints */}
          <div className="bg-slate-50 dark:bg-slate-900/70 border border-slate-200 dark:border-slate-800 rounded-2xl p-4 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <Compass className="w-4 h-4 text-indigo-600 dark:text-indigo-400" />
                <h3 className="text-sm font-bold text-slate-800 dark:text-white">
                  Stage 1 — EU Coach-Tour Corridor &amp; Constraints
                </h3>
              </div>
              {routePlan && (
                <div className="flex items-center gap-2 text-[11px]">
                  <span className="px-2.5 py-1 rounded-lg bg-emerald-100 dark:bg-emerald-950/60 text-emerald-800 dark:text-emerald-300 font-bold flex items-center gap-1">
                    <ShieldCheck className="w-3.5 h-3.5" />
                    {routePlan.ec561Compliant ? "EC 561/2006 Compliant" : "Driver Relief Needed"}
                  </span>
                  <span className="px-2.5 py-1 rounded-lg bg-slate-200 dark:bg-slate-800 text-slate-700 dark:text-slate-300 font-semibold">
                    Coach: {routePlan.totalCoachKm} km
                  </span>
                </div>
              )}
            </div>

            <div className="grid grid-cols-1 lg:grid-cols-12 gap-3">
              <div className="lg:col-span-6">
                <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">
                  Multilingual Corridor Prompt (EN / TR / DE / CZ / ES / IT / FR)
                </label>
                <div className="flex gap-2">
                  <input
                    type="text"
                    value={prompt}
                    onChange={(e) => setPrompt(e.target.value)}
                    data-testid="softbooking-prompt-input"
                    placeholder="e.g. Orta Avrupa 6 gece Prag Viyana Budapeşte 36 kişi..."
                    className="flex-1 px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 text-xs text-slate-900 dark:text-white"
                  />
                  <button
                    type="button"
                    onClick={handlePlanRoute}
                    disabled={loadingPlan}
                    data-testid="softbooking-plan-route-btn"
                    className="px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                  >
                    {loadingPlan ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
                    <span>Solve Corridor</span>
                  </button>
                </div>
              </div>

              <div className="lg:col-span-2">
                <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">
                  Topology
                </label>
                <div className="grid grid-cols-2 gap-1 bg-slate-200/70 dark:bg-slate-800 p-1 rounded-xl">
                  {(["OpenJaw", "CircularLoop"] as const).map((topo) => (
                    <button
                      key={topo}
                      type="button"
                      onClick={() => setRouteTopology(topo)}
                      className={`py-1.5 rounded-lg text-[11px] font-bold transition-colors cursor-pointer ${
                        routeTopology === topo
                          ? "bg-white dark:bg-slate-950 text-indigo-700 dark:text-indigo-300 shadow-xs"
                          : "text-slate-600 dark:text-slate-400"
                      }`}
                    >
                      {topo === "OpenJaw" ? "OpenJaw" : "Loop"}
                    </button>
                  ))}
                </div>
              </div>

              <div className="lg:col-span-2">
                <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">
                  Season Anchor
                </label>
                <select
                  value={seasonAnchorMode}
                  onChange={(e) => setSeasonAnchorMode(e.target.value as any)}
                  className="w-full px-2.5 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 text-xs text-slate-900 dark:text-white"
                >
                  <option value="ShoulderMayOct">Shoulder (May/Oct)</option>
                  <option value="PeakSummer">Peak Summer (+28%)</option>
                  <option value="ExactDate">Exact Check-in</option>
                </select>
              </div>

              <div className="lg:col-span-2 grid grid-cols-2 gap-2">
                <div>
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">Pax</label>
                  <NumericInput
                    value={totalPax}
                    onValueChange={(v) => setTotalPax(Math.max(1, v))}
                    min={1}
                    max={150}
                    className="w-full px-2.5 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 text-xs text-slate-900 dark:text-white"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">TPL Rms</label>
                  <NumericInput
                    value={explicitTplRooms}
                    onValueChange={(v) => setExplicitTplRooms(Math.max(0, v))}
                    min={0}
                    max={25}
                    className="w-full px-2.5 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 text-xs text-slate-900 dark:text-white"
                  />
                </div>
              </div>
            </div>

            {seasonAnchorMode === "ExactDate" && (
              <div className="max-w-xs">
                <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-400 mb-1">
                  Exact Check-In Date
                </label>
                <input
                  type="date"
                  value={exactCheckInDate}
                  onChange={(e) => setExactCheckInDate(e.target.value)}
                  className="w-full px-3 py-1.5 rounded-xl border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-950 text-xs"
                />
              </div>
            )}

            {/* Selected City Stops + Multicomplete Search */}
            <div className="flex flex-wrap items-center gap-2 pt-1">
              {stops.map((stop, idx) => (
                <div
                  key={`${stop.city}-${idx}`}
                  className="flex items-center gap-1.5 px-2.5 py-1.5 rounded-xl bg-white dark:bg-slate-950 border border-slate-200 dark:border-slate-700 text-xs shadow-2xs"
                >
                  <MapPin className="w-3.5 h-3.5 text-cyan-600" />
                  <span className="font-bold text-slate-800 dark:text-slate-100">
                    {idx + 1}. {stop.city}
                  </span>
                  <span className="text-[10px] text-slate-400">({stop.countryCode})</span>
                  <input
                    type="number"
                    min={1}
                    max={14}
                    value={stop.nights}
                    onChange={(e) => {
                      const val = Math.max(1, Number(e.target.value) || 1);
                      setStops((prev) => prev.map((x, i) => (i === idx ? { ...x, nights: val } : x)));
                    }}
                    className="w-11 px-1.5 py-0.5 rounded-md border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-900 text-center text-xs font-bold"
                  />
                  <span className="text-[10px] text-slate-500">N</span>
                  {stop.breakInserted && (
                    <span title="EC 561/2006 45m rest inserted" className="px-1 py-0.5 rounded bg-amber-100 text-amber-800 text-[9px] font-bold">
                      45m Break
                    </span>
                  )}
                  {stops.length > 1 && (
                    <button
                      type="button"
                      onClick={() => setStops((prev) => prev.filter((_, i) => i !== idx))}
                      className="text-slate-400 hover:text-rose-600 ml-0.5 cursor-pointer"
                    >
                      <Trash2 className="w-3 h-3" />
                    </button>
                  )}
                </div>
              ))}

              {/* EU City Typeahead */}
              <div className="relative">
                <div className="flex items-center gap-1 px-2.5 py-1.5 rounded-xl border border-dashed border-cyan-500/60 bg-cyan-50/40 dark:bg-cyan-950/20">
                  <Search className="w-3.5 h-3.5 text-cyan-600" />
                  <input
                    type="text"
                    value={cityQuery}
                    onChange={(e) => setCityQuery(e.target.value)}
                    placeholder="Add EU hub (e.g. Salzburg)..."
                    className="bg-transparent text-xs outline-none w-44 text-slate-800 dark:text-slate-200"
                  />
                </div>
                {cityHits.length > 0 && (
                  <div className="absolute left-0 top-full mt-1 w-64 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-xl shadow-xl z-20 max-h-48 overflow-y-auto">
                    {cityHits.map((h) => (
                      <button
                        key={h.regionId}
                        type="button"
                        onClick={() => {
                          setStops((prev) => [...prev, { city: h.city, countryCode: h.countryCode, nights: 2 }]);
                          setCityQuery("");
                          setCityHits([]);
                        }}
                        className="w-full text-left px-3 py-2 hover:bg-indigo-50 dark:hover:bg-indigo-950/40 text-xs flex items-center justify-between cursor-pointer"
                      >
                        <span className="font-semibold text-slate-800 dark:text-slate-100">{h.displayLabel}</span>
                        <span className="text-[10px] text-cyan-600 font-mono">#{h.regionId}</span>
                      </button>
                    ))}
                  </div>
                )}
              </div>

              <label className="inline-flex items-center gap-2 px-3 py-1.5 rounded-xl bg-white dark:bg-slate-950 border border-slate-300 dark:border-slate-700 text-xs font-bold text-slate-700 dark:text-slate-200 cursor-pointer">
                <input
                  type="checkbox"
                  checked={useMasterDataOnly}
                  onChange={(e) => setUseMasterDataOnly(e.target.checked)}
                  data-testid="toggle-master-data-hotels-only"
                  className="w-4 h-4 text-indigo-600 rounded"
                />
                <span>Use Existing Master Data Hotels Only (Metadata)</span>
              </label>

              <button
                type="button"
                onClick={handleBuildMatrix}
                disabled={loadingMatrix || stops.length === 0}
                data-testid="softbooking-build-matrix-btn"
                className="ml-auto px-4 py-2 rounded-xl bg-gradient-to-r from-cyan-600 to-blue-600 hover:from-cyan-700 hover:to-blue-700 text-white text-xs font-extrabold shadow-md flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {loadingMatrix ? <Loader2 className="w-4 h-4 animate-spin" /> : <BedDouble className="w-4 h-4" />}
                <span>Fetch 3×(3★ &amp; 4★) Dual-Pricing Matrix</span>
              </button>
            </div>

            {/* Client Proposal Document Upload (.docx / .pdf / .txt) */}
            <div className="pt-2 border-t border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2 text-xs text-slate-600 dark:text-slate-300">
                <UploadCloud className="w-4 h-4 text-cyan-600" />
                <span className="font-semibold">Quote From Client Brief (.docx / .pdf / .txt):</span>
                <input
                  type="file"
                  accept=".docx,.pdf,.txt,.md,.eml"
                  onChange={(e) => setDocFile(e.target.files?.[0] || null)}
                  data-testid="softbooking-doc-upload"
                  className="text-xs"
                />
              </div>
              {docFile && (
                <button
                  type="button"
                  onClick={handleQuoteFile}
                  disabled={uploadingDoc}
                  data-testid="softbooking-doc-quote-btn"
                  className="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-900 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                >
                  {uploadingDoc ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
                  <span>Extract &amp; Quote File</span>
                </button>
              )}
            </div>

            {docQuoteResult && (
              <div
                data-testid="softbooking-doc-quote-result"
                className="p-4 rounded-2xl bg-white dark:bg-slate-950 border border-cyan-200 dark:border-cyan-800 text-xs space-y-3 shadow-xs"
              >
                <div className="flex flex-wrap items-center justify-between gap-2 pb-2 border-b border-slate-100 dark:border-slate-800">
                  <div>
                    <div className="font-extrabold text-sm text-cyan-900 dark:text-cyan-200">
                      Document Quote: {docQuoteResult?.brief?.routeLabel || docQuoteResult?.brief?.title}
                    </div>
                    <div className="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
                      {docQuoteResult?.brief?.startDate ? String(docQuoteResult.brief.startDate).slice(0, 10) : "Flexible"} →{" "}
                      {docQuoteResult?.brief?.endDate ? String(docQuoteResult.brief.endDate).slice(0, 10) : "—"} •{" "}
                      <strong>{docQuoteResult?.brief?.totalNights || 0}N</strong> •{" "}
                      <strong>{docQuoteResult?.brief?.totalPax || 0} pax</strong> (
                      {docQuoteResult?.brief?.roomMix?.dblRooms || 0} DBL, {docQuoteResult?.brief?.roomMix?.tplRooms || 0} TPL,{" "}
                      {docQuoteResult?.brief?.roomMix?.sglRooms || 0} SGL)
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-1.5">
                    <span className="px-2.5 py-0.5 rounded-full bg-cyan-50 dark:bg-cyan-950/60 border border-cyan-200 dark:border-cyan-800 text-cyan-800 dark:text-cyan-300 font-bold text-[10px]">
                      {docQuoteResult?.primaryProvider || "SoftBooking"}
                    </span>
                    {Array.isArray(docQuoteResult?.brief?.dayTripCities) && docQuoteResult.brief.dayTripCities.length > 0 && (
                      <span className="px-2.5 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 text-[10px] font-semibold">
                        Day trips: {docQuoteResult.brief.dayTripCities.join(", ")}
                      </span>
                    )}
                  </div>
                </div>

                {Array.isArray(docQuoteResult?.tiers) && docQuoteResult.tiers.length > 0 && (
                  <div className="overflow-x-auto rounded-xl border border-slate-200 dark:border-slate-800">
                    <table data-testid="softbooking-doc-quote-table" className="w-full text-left text-[11px]">
                      <thead className="bg-slate-50 dark:bg-slate-900 text-slate-600 dark:text-slate-400 uppercase text-[10px]">
                        <tr>
                          <th className="px-3 py-2">Option</th>
                          <th className="px-3 py-2">Hotels</th>
                          <th className="px-3 py-2 text-right">€/Room/N</th>
                          <th className="px-3 py-2 text-right">€/Pax/N</th>
                          <th className="px-3 py-2 text-right">Hotel Total</th>
                          <th className="px-3 py-2 text-right">Cost/Pax</th>
                          <th className="px-3 py-2 text-right">Sell/Pax</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                        {docQuoteResult.tiers.map((t: any) => {
                          const selected = selectedDocTierKey === t.tierKey;
                          return (
                            <tr
                              key={t.tierKey}
                              onClick={() => setSelectedDocTierKey(t.tierKey)}
                              className={`cursor-pointer transition-colors ${
                                selected ? "bg-cyan-50/70 dark:bg-cyan-950/30" : "hover:bg-slate-50 dark:hover:bg-slate-900/50"
                              }`}
                            >
                              <td className="px-3 py-2 font-bold text-slate-800 dark:text-slate-100 whitespace-nowrap">
                                <input
                                  type="radio"
                                  name="docQuoteTier"
                                  checked={selected}
                                  onChange={() => setSelectedDocTierKey(t.tierKey)}
                                  className="mr-2 align-middle"
                                />
                                {t.starRating}★ {t.alternativeLabel}
                                {t.containsEstimates && (
                                  <span className="ml-1.5 px-1.5 py-0.5 rounded bg-amber-100 text-amber-800 text-[9px] font-bold">ESTIMATE</span>
                                )}
                              </td>
                              <td className="px-3 py-2 text-slate-700 dark:text-slate-300">
                                {(t.cityHotels || []).map((ch: any) => `${ch.request?.city || ch.hotel?.city}: ${ch.hotel?.hotelName}`).join(" • ")}
                              </td>
                              <td className="px-3 py-2 text-right font-semibold">€{Number(t.blendedEurPerRoomNight || 0).toFixed(2)}</td>
                              <td className="px-3 py-2 text-right">€{Number(t.blendedEurPerPaxNight || 0).toFixed(2)}</td>
                              <td className="px-3 py-2 text-right font-bold text-emerald-700 dark:text-emerald-400">
                                €{Number(t.totalHotelCostEur || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                              </td>
                              <td className="px-3 py-2 text-right">€{Number(t.hotelCostPerPaxEur || 0).toFixed(2)}</td>
                              <td className="px-3 py-2 text-right font-bold text-indigo-700 dark:text-indigo-300">
                                €{Number(t.suggestedSellPerPaxEur || 0).toFixed(2)}
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                )}

                {((docQuoteResult?.brief?.warnings?.length || 0) > 0 || (docQuoteResult?.providerMessages?.length || 0) > 0) && (
                  <ul className="list-disc pl-4 space-y-0.5 text-[11px] text-amber-800 dark:text-amber-300 bg-amber-50/70 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-800 rounded-xl p-2.5">
                    {(docQuoteResult?.brief?.warnings || []).map((w: string, idx: number) => (
                      <li key={`w-${idx}`}>{w}</li>
                    ))}
                    {(docQuoteResult?.providerMessages || []).map((pm: string, idx: number) => (
                      <li key={`pm-${idx}`}>{pm}</li>
                    ))}
                  </ul>
                )}

                <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                  {!defaultProjectId ? (
                    <div className="flex items-center gap-2">
                      <span className="text-[11px] font-semibold text-slate-600 dark:text-slate-300">Target Project:</span>
                      <select
                        value={selectedProjectId}
                        onChange={(e) => setSelectedProjectId(Number(e.target.value))}
                        className="px-2.5 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-xs"
                      >
                        {projects.map((p) => (
                          <option key={p.id} value={p.id}>
                            #{p.id} {p.projectName || p.name || p.projectCode}
                          </option>
                        ))}
                      </select>
                    </div>
                  ) : (
                    <span className="text-[11px] text-slate-500">Target Project #{defaultProjectId}</span>
                  )}

                  <div className="flex flex-wrap items-center gap-2 ml-auto">
                    <button
                      type="button"
                      onClick={handleBuildMatrix}
                      disabled={loadingMatrix || stops.length === 0}
                      className="px-3 py-1.5 rounded-lg border border-indigo-200 dark:border-indigo-700 bg-indigo-50 dark:bg-indigo-950/40 text-indigo-700 dark:text-indigo-200 text-xs font-bold hover:bg-indigo-100 cursor-pointer disabled:opacity-50"
                    >
                      Fetch Full 3×(3★ &amp; 4★) Matrix for Extracted Stops
                    </button>
                    <button
                      type="button"
                      onClick={handleSaveDocQuote}
                      disabled={savingDocQuote || !(docQuoteResult?.tiers?.length > 0)}
                      data-testid="softbooking-doc-save-btn"
                      className="px-3.5 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
                    >
                      {savingDocQuote ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Plus className="w-3.5 h-3.5" />}
                      <span>Save Selected Tier to Project</span>
                    </button>
                  </div>
                </div>
              </div>
            )}
          </div>

          {/* Stage 2: 3x(3★ & 4★) Matrix Output */}
          {matrix && (
            <div className="space-y-4" data-testid="softbooking-matrix-results">
              {matrix.fallbackWarning && (
                <div
                  data-testid="softbooking-fallback-warning"
                  className="p-3 rounded-xl bg-amber-50 dark:bg-amber-950/40 border border-amber-300 dark:border-amber-700 text-amber-900 dark:text-amber-200 text-xs flex items-center gap-2 font-semibold"
                >
                  <AlertTriangle className="w-4 h-4 text-amber-600 shrink-0" />
                  <span>{matrix.fallbackWarning}</span>
                </div>
              )}

              <div className="flex flex-wrap items-center justify-between gap-3 bg-indigo-50/70 dark:bg-indigo-950/30 border border-indigo-200 dark:border-indigo-800 rounded-xl px-4 py-2.5 text-xs">
                <div className="flex flex-wrap items-center gap-3">
                  <span
                    data-testid="softbooking-provider-banner"
                    className="px-2.5 py-0.5 rounded-full bg-white dark:bg-slate-900 border border-indigo-200 dark:border-indigo-700 font-bold text-indigo-800 dark:text-indigo-200"
                  >
                    {matrix.provenanceBanner || matrix.providerUsed || "MASTER_DATA_ONLY"} • HTTP: {matrix.outboundHttpCallCount ?? 0} • Cache Hits: {matrix.cacheHitCount ?? 0}
                  </span>
                  <span className="font-bold text-indigo-900 dark:text-indigo-200 flex items-center gap-1.5">
                    <Users className="w-4 h-4 text-indigo-600" />
                    Group Mix: {matrix.requestedRoomMix.dblRooms} DBL + {matrix.requestedRoomMix.tplRooms} TPL + {matrix.requestedRoomMix.sglRooms} SGL ={" "}
                    {matrix.requestedRoomMix.totalRooms} Rooms ({matrix.requestedRoomMix.capacityCheckPax} Beds)
                  </span>
                  <span className="px-2 py-0.5 rounded-full bg-amber-100 dark:bg-amber-950/60 text-amber-800 dark:text-amber-200 font-bold flex items-center gap-1">
                    <Clock className="w-3 h-3" /> {matrix.quoteTtlMinutes}m Quote TTL
                  </span>
                </div>

                {!defaultProjectId && (
                  <div className="flex items-center gap-2">
                    <span className="text-[11px] font-semibold text-slate-600 dark:text-slate-300">Target Project:</span>
                    <select
                      value={selectedProjectId}
                      onChange={(e) => setSelectedProjectId(Number(e.target.value))}
                      className="px-2.5 py-1 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-xs"
                    >
                      {projects.map((p) => (
                        <option key={p.id} value={p.id}>
                          #{p.id} {p.projectName || p.name || p.projectCode}
                        </option>
                      ))}
                    </select>
                  </div>
                )}
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                {matrix.matrixTiers.map((tier) => {
                  const isSelected = selectedTierKey === tier.tierKey;
                  const isFourStar = tier.starRating === 4;
                  return (
                    <div
                      key={tier.tierKey}
                      onClick={() => setSelectedTierKey(tier.tierKey)}
                      data-testid={`softbooking-tier-${tier.tierKey}`}
                      className={`rounded-2xl border p-4 transition-all cursor-pointer flex flex-col justify-between ${
                        isSelected
                          ? "border-indigo-500 ring-2 ring-indigo-500/30 bg-white dark:bg-slate-900 shadow-lg"
                          : "border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900/60 hover:border-slate-300"
                      }`}
                    >
                      <div className="space-y-3">
                        <div className="flex items-start justify-between gap-2">
                          <div>
                            <div className="flex items-center gap-1.5">
                              <span
                                className={`px-2 py-0.5 rounded-md text-[10px] font-black ${
                                  isFourStar
                                    ? "bg-amber-100 text-amber-800 dark:bg-amber-950/60 dark:text-amber-300"
                                    : "bg-sky-100 text-sky-800 dark:bg-sky-950/60 dark:text-sky-300"
                                }`}
                              >
                                {tier.starRating}★ Tier
                              </span>
                              {tier.anyTplSubstitutedCount > 0 && (
                                <span
                                  className="px-2 py-0.5 rounded-md text-[10px] font-bold bg-amber-500/20 text-amber-800 dark:text-amber-300 border border-amber-400/40"
                                  data-testid={`tpl-sub-badge-${tier.tierKey}`}
                                >
                                  🔄 TPL→DBL+SGL ({tier.anyTplSubstitutedCount})
                                </span>
                              )}
                            </div>
                            <h4 className="text-xs font-extrabold text-slate-800 dark:text-white mt-1.5">
                              {tier.alternativeLabel}
                            </h4>
                          </div>
                          <div className="text-right">
                            <div className="text-base font-black text-indigo-700 dark:text-indigo-300">
                              €{tier.blendedEurPerPaxNight.toFixed(2)}
                            </div>
                            <div className="text-[10px] text-slate-500">/ pax / night</div>
                          </div>
                        </div>

                        <div className="grid grid-cols-2 gap-2 p-2.5 rounded-xl bg-slate-50 dark:bg-slate-950/70 text-[11px]">
                          <div>
                            <div className="text-slate-400">Blended Room/N</div>
                            <div className="font-bold text-slate-800 dark:text-slate-100">
                              €{tier.blendedEurPerRoomNight.toFixed(2)}
                            </div>
                          </div>
                          <div className="text-right">
                            <div className="text-slate-400">Stay Total ({computedTotalNights}N)</div>
                            <div className="font-bold text-emerald-700 dark:text-emerald-400">
                              €{tier.totalPackageHotelCostEur.toLocaleString()}
                            </div>
                          </div>
                        </div>

                        <div className="space-y-1.5">
                          {tier.cityHotels.map((ch, i) => (
                            <div
                              key={`${ch.city}-${i}`}
                              className="text-[11px] px-2.5 py-1.5 rounded-lg border border-slate-100 dark:border-slate-800 bg-slate-50/50 dark:bg-slate-950/30 flex items-center justify-between gap-2"
                            >
                              <div className="truncate">
                                <div className="font-semibold text-slate-800 dark:text-slate-200 truncate">
                                  {ch.hotelName}
                                </div>
                                <div className="text-[10px] text-slate-500">
                                  {ch.nights}N • {ch.usedDblRooms} DBL, {ch.usedTplRooms} TPL, {ch.usedSglRooms} SGL
                                  {ch.isTplSubstituted && (
                                    <span className="ml-1 text-amber-600 font-semibold">(+DBL+SGL)</span>
                                  )}
                                </div>
                              </div>
                              <span className="font-bold text-slate-700 dark:text-slate-300 shrink-0">
                                €{ch.effectiveDblRate.toFixed(0)}
                              </span>
                            </div>
                          ))}
                        </div>
                      </div>

                      <button
                        type="button"
                        onClick={(e) => {
                          e.stopPropagation();
                          handleSaveSnapshot(tier);
                        }}
                        disabled={savingTierKey === tier.tierKey}
                        data-testid={`save-snapshot-${tier.tierKey}`}
                        className="mt-4 w-full py-2 rounded-xl bg-slate-900 dark:bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center justify-center gap-1.5 transition-colors cursor-pointer disabled:opacity-50"
                      >
                        {savingTierKey === tier.tierKey ? (
                          <Loader2 className="w-3.5 h-3.5 animate-spin" />
                        ) : (
                          <Plus className="w-3.5 h-3.5" />
                        )}
                        <span>Save Soft-Booking Snapshot to Project</span>
                      </button>
                    </div>
                  );
                })}
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
