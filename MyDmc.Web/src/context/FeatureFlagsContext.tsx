"use client";

import React, { createContext, useContext, useState, useEffect, useCallback, useMemo, ReactNode } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { useAuth } from '@/context/AuthContext';

export const FEATURE_FLAGS = {
  // ─── Release 29112026 Production Flags (12) ───
  Fix72_CanonicalBaseFeeSync: 'Fix72_CanonicalBaseFeeSync',
  Fix73_BaseFeeCardReconciliation: 'Fix73_BaseFeeCardReconciliation',
  Fix74_InvoicedFeeModalPaxFix: 'Fix74_InvoicedFeeModalPaxFix',
  Fix75_StructuredServicePaxAndGuards: 'Fix75_StructuredServicePaxAndGuards',
  Fix76_DisableRoomingAutoHotels: 'Fix76_DisableRoomingAutoHotels',
  Fix77_RoomingUploadAndHotelUiGuards: 'Fix77_RoomingUploadAndHotelUiGuards',
  Fix78_HotelStaffDatesAndCalendarDedup: 'Fix78_HotelStaffDatesAndCalendarDedup',
  Fix79_StaffStayModalAndHotelPillsDedup: 'Fix79_StaffStayModalAndHotelPillsDedup',
  Fix80_CalendarTimezoneAndExcursionCrud: 'Fix80_CalendarTimezoneAndExcursionCrud',
  TourCalendar_CursorFollowPopup: 'TourCalendar_CursorFollowPopup',
  TourHeader_HotelCostPerPaxCard: 'TourHeader_HotelCostPerPaxCard',
  TourHeader_ExcursionCostPerPaxCard: 'TourHeader_ExcursionCostPerPaxCard',

  // ─── Modernization Architecture Flags (6) ───
  UseYarpApiGateway: 'UseYarpApiGateway',
  RateHawkLiveHardBooking: 'RateHawkLiveHardBooking',
  PohodaMServerDirectSync: 'PohodaMServerDirectSync',
  AiCopilotV2Engine: 'AiCopilotV2Engine',
  SqlServerDistributedCache: 'SqlServerDistributedCache',
  ModularFrontendCrud: 'ModularFrontendCrud',
  InvoiceTab_UniversalAttachmentPreview: 'InvoiceTab_UniversalAttachmentPreview',

  // ─── Sprints 09–15 Cash Flow, AI Copilot & RateHawk Flags (6) ───
  CashFlow_Phase1_ArApPlans: 'CashFlow_Phase1_ArApPlans',
  CashFlow_Phase2_TreasuryOpex: 'CashFlow_Phase2_TreasuryOpex',
  CashFlow_Phase3_ForecastRadar: 'CashFlow_Phase3_ForecastRadar',
  CashFlow_Phase4_ScenarioSimulator: 'CashFlow_Phase4_ScenarioSimulator',
  CashFlow_AiCopilotE2E: 'CashFlow_AiCopilotE2E',
  RateHawk_SoftBookingItinerary: 'RateHawk_SoftBookingItinerary',
  WebsiteLive: 'WebsiteLive',
  CashFlow_StrictFinancialCloseGate: 'CashFlow_StrictFinancialCloseGate',
} as const;

export type FeatureFlagKey = (typeof FEATURE_FLAGS)[keyof typeof FEATURE_FLAGS];

export interface FeatureFlagItem {
  key: string;
  displayName?: string;
  isEnabled: boolean;
  issueNumber: string;
  layer: 'Backend' | 'Frontend' | 'Gateway' | 'Backend/AI' | string;
  category?: 'Release29112026' | 'Modernization' | string;
  description: string;
  allowedRoles?: string | null;
  allowedTenants?: string | null;
  safetyNote?: string | null;
  updatedBy?: string | null;
  updatedAt?: string | null;
}

const DEFAULT_FLAG_CATALOG: FeatureFlagItem[] = [
  {
    key: FEATURE_FLAGS.Fix72_CanonicalBaseFeeSync,
    isEnabled: true,
    issueNumber: '#72',
    layer: 'Backend',
    category: 'Release29112026',
    description: 'Sync Tour.BaseFee canonically with the primary Base Tour Fee revenue service instead of Child City Tax.',
  },
  {
    key: FEATURE_FLAGS.Fix73_BaseFeeCardReconciliation,
    isEnabled: true,
    issueNumber: '#73',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Reconcile header Base Fee KPI card with canonical Base Tour Fee service, calculation tooltip, and amber drift warning.',
  },
  {
    key: FEATURE_FLAGS.Fix74_InvoicedFeeModalPaxFix,
    isEnabled: true,
    issueNumber: '#74',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Hydrate Adults/Children/Infants in Invoiced Fee modal from structured/parsed fields and prevent zero-pax wipe on save.',
  },
  {
    key: FEATURE_FLAGS.Fix75_StructuredServicePaxAndGuards,
    isEnabled: true,
    issueNumber: '#75',
    layer: 'Backend',
    category: 'Release29112026',
    description: 'Persist structured AdultCount/ChildCount/InfantCount on TourServices with zero-wipe and validation guards.',
  },
  {
    key: FEATURE_FLAGS.Fix76_DisableRoomingAutoHotels,
    isEnabled: true,
    issueNumber: '#76',
    layer: 'Backend',
    category: 'Release29112026',
    description: 'Disable hardcoded BVP auto-hotel creation during Rooming List Excel imports unless explicitly requested.',
  },
  {
    key: FEATURE_FLAGS.Fix77_RoomingUploadAndHotelUiGuards,
    isEnabled: true,
    issueNumber: '#77',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Hide hardcoded Auto-Generate Hotels buttons, send autoGenerateHotels=false on rooming uploads, and show accurate hotel import notices.',
  },
  {
    key: FEATURE_FLAGS.Fix78_HotelStaffDatesAndCalendarDedup,
    isEnabled: true,
    issueNumber: '#78',
    layer: 'Backend',
    category: 'Release29112026',
    description: 'Align hotel staff stay ServiceDate/StartDate, block duplicate bookings (HTTP 409), and deduplicate TourCalendar stays.',
  },
  {
    key: FEATURE_FLAGS.Fix79_StaffStayModalAndHotelPillsDedup,
    isEnabled: true,
    issueNumber: '#79',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Isolate Guide/Driver stay modal from guest room auto-fill, add submit lock & 409 handling, deduplicate hotel pills & calendar staff cards.',
  },
  {
    key: FEATURE_FLAGS.Fix80_CalendarTimezoneAndExcursionCrud,
    isEnabled: true,
    issueNumber: '#80',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Use DST-safe local YYYY-MM-DD calendar arithmetic, fix Flight/Excursion filter & Tour Pack dedup, and clean up paired AP rows on delete.',
  },
  {
    key: FEATURE_FLAGS.TourCalendar_CursorFollowPopup,
    isEnabled: true,
    issueNumber: 'UI',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Position the Tour Calendar hover details popup dynamically at the mouse cursor with viewport edge clamping instead of center screen.',
  },
  {
    key: FEATURE_FLAGS.TourHeader_HotelCostPerPaxCard,
    isEnabled: true,
    issueNumber: 'UI',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Display Hotel Cost / Pax (matching Services Cost & Revenue Breakdown) in the Tour Detail header KPI bar replacing Guide Commission.',
  },
  {
    key: FEATURE_FLAGS.TourHeader_ExcursionCostPerPaxCard,
    isEnabled: true,
    issueNumber: 'UI',
    layer: 'Frontend',
    category: 'Release29112026',
    description: 'Display Excursion Cost / Pax (matching Services Cost & Revenue Breakdown) between Hotel Cost / Pax and Σ Cost / Pax in Tour Detail header.',
  },
];

const DEFAULT_MODERNIZATION_CATALOG: FeatureFlagItem[] = [
  {
    key: FEATURE_FLAGS.UseYarpApiGateway,
    displayName: 'YARP Edge API Gateway',
    isEnabled: false,
    issueNumber: '#102',
    layer: 'Gateway',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'When OFF, direct Uno_API routing stays active with zero downtime.',
    description: 'Routes client traffic through Uno.Gateway reverse proxy and enforces downstream X-Gateway-Key cluster verification.',
  },
  {
    key: FEATURE_FLAGS.RateHawkLiveHardBooking,
    displayName: 'RateHawk Live Hard Booking',
    isEnabled: false,
    issueNumber: '#105',
    layer: 'Backend/AI',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'Turned OFF by default — awaiting API_Key details (RATEHAWK_KEY_ID & RATEHAWK_API_KEY) from RateHawk. Dry-run safety lock enforced while OFF.',
    description: 'Turned off by default — awaiting API_Key details from RateHawk. Gates live DMC hotel booking debits on RateHawk B2B API; falls back to dry-run preview when disabled.',
  },
  {
    key: FEATURE_FLAGS.PohodaMServerDirectSync,
    displayName: 'POHODA mServer Direct Sync',
    isEnabled: false,
    issueNumber: '#65/#103',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'When OFF, generates Win-1250 XML download batches (Cash EUR PPD only) for manual POHODA import.',
    description: 'Enables direct HTTP POHODA mServer synchronization (port 3880) with strict physical Cash EUR PPD isolation.',
  },
  {
    key: FEATURE_FLAGS.AiCopilotV2Engine,
    displayName: 'AI Copilot V2 Deterministic Engine',
    isEnabled: true,
    issueNumber: '#105',
    layer: 'Backend/AI',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,TourAdmin',
    safetyNote: 'Sub-4s DeterministicPackageBuilder active by default.',
    description: 'Activates the deterministic sub-4s itinerary & package builder engine with grounded SQL/KB retrieval.',
  },
  {
    key: FEATURE_FLAGS.SqlServerDistributedCache,
    displayName: 'SQL Server Distributed Cache',
    isEnabled: true,
    issueNumber: '#103',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'Backed by [dbo].[Uno_DistributedCache]; falls back to in-memory cache if disabled.',
    description: 'Activates SQL Server IDistributedCache across master catalogs, Excel tagging taxonomy, and AI KB retrieval.',
  },
  {
    key: FEATURE_FLAGS.ModularFrontendCrud,
    displayName: 'Modular Frontend CRUD (<DataTable>)',
    isEnabled: false,
    issueNumber: '#104',
    layer: 'Frontend',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'Incremental UI rollout: preserves Guide Mobile 2D Freeze-Pane & TourPlanExportModal exemptions.',
    description: 'Activates strongly-typed <DataTable<T>> with instant sort, search, and UTF-8 CSV export on standard Master Data catalogs.',
  },
  {
    key: FEATURE_FLAGS.InvoiceTab_UniversalAttachmentPreview,
    displayName: 'Invoice Tab Universal Attachment Preview',
    isEnabled: false,
    issueNumber: 'UI',
    layer: 'Frontend',
    category: 'Modernization',
    allowedRoles: 'Administrator',
    safetyNote: 'When OFF, clicking View on Invoice attachments falls back to direct browser tab links.',
    description: 'Opens Excel (.xlsx/.xls/.csv), PDF, Image, and Text invoice attachments in an embedded in-app preview modal instead of forcing downloads.',
  },
  {
    key: FEATURE_FLAGS.CashFlow_Phase1_ArApPlans,
    displayName: 'Cash Flow P1: AR/AP Sub-Ledgers & Payment Plans',
    isEnabled: true,
    issueNumber: '#134',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,Accountant,TourAdmin',
    description: 'Activates Counterparty AR/AP payment terms, Payment Plan templates, Umbrella Deposit Pool drawdowns, Finance & Invoices UI, Project Finance cockpit & Reports R1–R3.',
  },
  {
    key: FEATURE_FLAGS.CashFlow_Phase2_TreasuryOpex,
    displayName: 'Cash Flow P2: Treasury Safe/Bank & OPEX',
    isEnabled: true,
    issueNumber: '#135',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,Accountant',
    description: 'Activates Multi-Currency Bank/Cash Treasury Accounts, Guide Cash-to-Safe Handover, Bank CSV/ABO Import, OPEX Overhead with Payroll Confidentiality RBAC & Reports R4–R5.',
  },
  {
    key: FEATURE_FLAGS.CashFlow_Phase3_ForecastRadar,
    displayName: 'Cash Flow P3: FX, Calendar & Deficit Radar',
    isEnabled: true,
    issueNumber: '#136',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,Accountant',
    description: 'Activates ČNB/ECB FX Snapshots, Daily/Weekly/Monthly Liquidity Calendar (R6), 30/60/90/180/365d Rolling Forecast & Deficit Early-Warning Radar (R7).',
  },
  {
    key: FEATURE_FLAGS.CashFlow_Phase4_ScenarioSimulator,
    displayName: 'Cash Flow P4: What-If Scenario Simulator',
    isEnabled: true,
    issueNumber: '#137',
    layer: 'Backend',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,Accountant',
    description: 'Activates non-destructive What-If Cash-Flow Scenario Simulator Studio (R8) with Baseline vs. Simulated curves and Smart Agent liquidity tools.',
  },
  {
    key: FEATURE_FLAGS.CashFlow_AiCopilotE2E,
    displayName: 'Cash Flow & Treasury AI Copilot',
    isEnabled: true,
    issueNumber: '#153',
    layer: 'Backend/AI',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,Accountant,TourAdmin',
    description: 'Activates multilingual Cash-Flow AI Copilot intent routing, 8-domain live SQL grounding, R1–R8 instant report recommender, proactive digest banner & zero-leakage RBAC sentinel.',
  },
  {
    key: FEATURE_FLAGS.RateHawk_SoftBookingItinerary,
    displayName: 'RateHawk Soft-Booking Itinerary & EU AI Routes',
    isEnabled: true,
    issueNumber: '#58',
    layer: 'Backend/AI',
    category: 'Modernization',
    allowedRoles: 'Administrator,Manager,TourAdmin',
    description: 'Activates stateless RateHawk /multicomplete & /serp/region soft-booking matrix, Elastic TPL->DBL+SGL split, EU EC 561/2006 route solver & ProjectItinerary snapshots.',
  },
  {
    key: FEATURE_FLAGS.WebsiteLive,
    displayName: 'Public Website Landing Page (WebsiteLive)',
    isEnabled: false,
    issueNumber: '#76',
    layer: 'Frontend',
    category: 'Modernization',
    allowedRoles: 'Administrator,SuperAdmin',
    safetyNote: 'STRICTLY OFF by default across ALL plans. When OFF, "/" redirects directly to tenant login or workspace dashboard.',
    description: 'Enables the white-label public marketing homepage at "/" with an ERP Login CTA button.',
  },
  {
    key: FEATURE_FLAGS.CashFlow_StrictFinancialCloseGate,
    displayName: 'Strict Financial Close Gate',
    isEnabled: false,
    issueNumber: '#80',
    layer: 'Backend/Frontend',
    category: 'Modernization',
    allowedRoles: 'Administrator,SuperAdmin,Manager',
    safetyNote: 'STRICTLY OFF by default across ALL plans. When ON, blocks moving a tour to Completed while any Expense/Revenue line remains Open.',
    description: 'Enforces ALL_FINANCIAL_ITEMS_SETTLED guard and enables expandable Financial Closure Audit Footer blocking mode.',
  },
];

const RELEASE_KEY_LOOKUP: Record<string, true> = DEFAULT_FLAG_CATALOG.reduce((acc, item) => {
  acc[item.key] = true;
  return acc;
}, {} as Record<string, true>);

const MODERNIZATION_KEY_LOOKUP: Record<string, true> = DEFAULT_MODERNIZATION_CATALOG.reduce((acc, item) => {
  acc[item.key] = true;
  return acc;
}, {} as Record<string, true>);

const DEFAULT_FLAGS_MAP: Record<string, boolean> = DEFAULT_FLAG_CATALOG.reduce((acc, item) => {
  acc[item.key] = item.isEnabled;
  return acc;
}, {} as Record<string, boolean>);

const DEFAULT_MODERNIZATION_FLAGS_MAP: Record<string, boolean> = DEFAULT_MODERNIZATION_CATALOG.reduce((acc, item) => {
  acc[item.key] = item.isEnabled;
  return acc;
}, {} as Record<string, boolean>);

export interface FeatureFlagsContextType {
  /** 12 Release 29112026 production flags (backward-compatible map) */
  flags: Record<string, boolean>;
  /** 12 Release 29112026 production flag items (backward-compatible list for TC-UI-32) */
  items: FeatureFlagItem[];
  /** 6 Modernization Architecture flags map */
  modernizationFlags: Record<string, boolean>;
  /** 6 Modernization Architecture flag items */
  modernizationItems: FeatureFlagItem[];
  /** Unified 18-flag map (Release 29112026 + Modernization) */
  allFlags: Record<string, boolean>;
  /** Unified 18-flag catalog (Release 29112026 + Modernization) */
  allItems: FeatureFlagItem[];
  loading: boolean;
  isEnabled: (key: string) => boolean;
  refreshFlags: () => Promise<void>;
  toggleFlag: (key: string, isEnabled: boolean) => Promise<boolean>;
}

const FeatureFlagsContext = createContext<FeatureFlagsContextType | undefined>(undefined);

function isModernizationFlagKey(key: string, category?: string): boolean {
  if (MODERNIZATION_KEY_LOOKUP[key]) return true;
  if (category && category.toLowerCase().includes('modernization')) return true;
  return false;
}

function normalizeFlagPayload(raw: any): {
  flagsMap: Record<string, boolean>;
  mergedItems: FeatureFlagItem[];
  modernizationFlagsMap: Record<string, boolean>;
  mergedModernizationItems: FeatureFlagItem[];
} {
  const releaseByKey = new Map<string, FeatureFlagItem>();
  DEFAULT_FLAG_CATALOG.forEach((def) => {
    releaseByKey.set(def.key, { ...def });
  });

  const modernizationByKey = new Map<string, FeatureFlagItem>();
  DEFAULT_MODERNIZATION_CATALOG.forEach((def) => {
    modernizationByKey.set(def.key, { ...def });
  });

  const mergeOne = (entry: any, forceCategory?: 'Release29112026' | 'Modernization') => {
    if (!entry || typeof entry !== 'object') return;
    const key = entry.key ?? entry.Key ?? entry.flagKey ?? entry.FlagKey;
    if (!key || typeof key !== 'string') return;

    const rawCategory = forceCategory ?? entry.category ?? entry.Category;
    const isMod = isModernizationFlagKey(key, rawCategory);
    const targetMap = isMod ? modernizationByKey : releaseByKey;
    const existing = targetMap.get(key);

    const enabledVal = entry.isEnabled ?? entry.IsEnabled ?? entry.enabled ?? entry.Enabled;
    const rawIssue = entry.issueNumber ?? entry.IssueNumber ?? entry.issue ?? entry.Issue;
    const formattedIssue =
      rawIssue !== undefined && rawIssue !== null && String(rawIssue).trim() !== ''
        ? (String(rawIssue).startsWith('#') || String(rawIssue).toUpperCase() === 'UI'
            ? String(rawIssue)
            : `#${rawIssue}`)
        : (existing?.issueNumber || '—');

    targetMap.set(key, {
      key,
      displayName: entry.displayName ?? entry.DisplayName ?? existing?.displayName,
      isEnabled:
        typeof enabledVal === 'boolean'
          ? enabledVal
          : (existing?.isEnabled ?? (isMod ? false : true)),
      issueNumber: formattedIssue,
      layer: entry.layer ?? entry.Layer ?? entry.scope ?? entry.Scope ?? existing?.layer ?? 'System',
      category: rawCategory ?? existing?.category ?? (isMod ? 'Modernization' : 'Release29112026'),
      description: entry.description ?? entry.Description ?? existing?.description ?? '',
      allowedRoles: entry.allowedRoles ?? entry.AllowedRoles ?? existing?.allowedRoles ?? null,
      allowedTenants: entry.allowedTenants ?? entry.AllowedTenants ?? existing?.allowedTenants ?? null,
      safetyNote: entry.safetyNote ?? entry.SafetyNote ?? existing?.safetyNote ?? null,
      updatedBy: entry.updatedBy ?? entry.UpdatedBy ?? existing?.updatedBy ?? null,
      updatedAt: entry.updatedAt ?? entry.UpdatedAt ?? existing?.updatedAt ?? null,
    });
  };

  const mergeMapObject = (mapObj: Record<string, any>, forceCategory?: 'Release29112026' | 'Modernization') => {
    Object.entries(mapObj).forEach(([k, v]) => {
      if (typeof v === 'boolean') {
        mergeOne({ key: k, isEnabled: v }, forceCategory);
      } else if (v && typeof v === 'object') {
        mergeOne({ key: k, ...(v as object) }, forceCategory);
      }
    });
  };

  if (Array.isArray(raw)) {
    raw.forEach((item) => mergeOne(item));
  } else if (raw && typeof raw === 'object') {
    const allItemsArr = raw.allItems ?? raw.AllItems;
    if (Array.isArray(allItemsArr)) {
      allItemsArr.forEach((item: any) => mergeOne(item));
    }

    const releaseArr = raw.items ?? raw.Items ?? raw.data ?? raw.Data ?? raw.value;
    if (Array.isArray(releaseArr)) {
      releaseArr.forEach((item: any) => mergeOne(item));
    }

    const modArr = raw.modernizationItems ?? raw.ModernizationItems;
    if (Array.isArray(modArr)) {
      modArr.forEach((item: any) => mergeOne(item, 'Modernization'));
    }

    const allFlagsObj = raw.allFlags ?? raw.AllFlags;
    if (allFlagsObj && typeof allFlagsObj === 'object' && !Array.isArray(allFlagsObj)) {
      mergeMapObject(allFlagsObj);
    }

    const flagsObj = raw.flags ?? raw.Flags;
    if (flagsObj && typeof flagsObj === 'object' && !Array.isArray(flagsObj)) {
      mergeMapObject(flagsObj);
    }

    const modFlagsObj = raw.modernizationFlags ?? raw.ModernizationFlags;
    if (modFlagsObj && typeof modFlagsObj === 'object' && !Array.isArray(modFlagsObj)) {
      mergeMapObject(modFlagsObj, 'Modernization');
    }

    if (!allItemsArr && !releaseArr && !modArr && !flagsObj && !modFlagsObj && !allFlagsObj) {
      Object.entries(raw).forEach(([k, v]) => {
        if (typeof v === 'boolean') {
          mergeOne({ key: k, isEnabled: v });
        }
      });
    }
  }

  const mergedItems = Array.from(releaseByKey.values());
  const flagsMap: Record<string, boolean> = {};
  mergedItems.forEach((item) => {
    flagsMap[item.key] = item.isEnabled;
  });

  const mergedModernizationItems = Array.from(modernizationByKey.values());
  const modernizationFlagsMap: Record<string, boolean> = {};
  mergedModernizationItems.forEach((item) => {
    modernizationFlagsMap[item.key] = item.isEnabled;
  });

  return { flagsMap, mergedItems, modernizationFlagsMap, mergedModernizationItems };
}

export function FeatureFlagsProvider({ children }: { children: ReactNode }) {
  const { isAuthenticated, isLoading: authLoading } = useAuth();
  const [flags, setFlags] = useState<Record<string, boolean>>({ ...DEFAULT_FLAGS_MAP });
  const [items, setItems] = useState<FeatureFlagItem[]>(DEFAULT_FLAG_CATALOG.map((i) => ({ ...i })));
  const [modernizationFlags, setModernizationFlags] = useState<Record<string, boolean>>({
    ...DEFAULT_MODERNIZATION_FLAGS_MAP,
  });
  const [modernizationItems, setModernizationItems] = useState<FeatureFlagItem[]>(
    DEFAULT_MODERNIZATION_CATALOG.map((i) => ({ ...i }))
  );
  const [loading, setLoading] = useState<boolean>(false);

  const refreshFlags = useCallback(async () => {
    setLoading(true);
    try {
      const api = getApiUrl();
      const res = await fetch(`${api}/featureflags`, {
        method: 'GET',
        headers: {
          ...getAuthHeaders(),
        },
        cache: 'no-store',
      });
      if (res.ok) {
        const data = await res.json().catch(() => null);
        if (data) {
          const {
            flagsMap,
            mergedItems,
            modernizationFlagsMap,
            mergedModernizationItems,
          } = normalizeFlagPayload(data);
          setFlags(flagsMap);
          setItems(mergedItems);
          setModernizationFlags(modernizationFlagsMap);
          setModernizationItems(mergedModernizationItems);
        }
      }
    } catch (err) {
      console.warn('[FeatureFlags] Could not fetch /api/featureflags; retaining default fallback map.', err);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (!authLoading && isAuthenticated) {
      void refreshFlags();
    }
  }, [authLoading, isAuthenticated, refreshFlags]);

  const isEnabled = useCallback(
    (key: string): boolean => {
      if (Object.prototype.hasOwnProperty.call(flags, key)) {
        return Boolean(flags[key]);
      }
      if (Object.prototype.hasOwnProperty.call(modernizationFlags, key)) {
        return Boolean(modernizationFlags[key]);
      }
      if (Object.prototype.hasOwnProperty.call(DEFAULT_MODERNIZATION_FLAGS_MAP, key)) {
        return DEFAULT_MODERNIZATION_FLAGS_MAP[key];
      }
      return DEFAULT_FLAGS_MAP[key] ?? true;
    },
    [flags, modernizationFlags]
  );

  const toggleFlag = useCallback(
    async (key: string, nextEnabled: boolean): Promise<boolean> => {
      const isMod =
        isModernizationFlagKey(key) ||
        Object.prototype.hasOwnProperty.call(modernizationFlags, key);

      const prevValue = isMod
        ? (modernizationFlags[key] ?? DEFAULT_MODERNIZATION_FLAGS_MAP[key] ?? false)
        : (flags[key] ?? DEFAULT_FLAGS_MAP[key] ?? true);

      // Optimistic update on the appropriate bucket
      if (isMod) {
        setModernizationFlags((prev) => ({ ...prev, [key]: nextEnabled }));
        setModernizationItems((prev) =>
          prev.map((item) => (item.key === key ? { ...item, isEnabled: nextEnabled } : item))
        );
      } else {
        setFlags((prev) => ({ ...prev, [key]: nextEnabled }));
        setItems((prev) =>
          prev.map((item) => (item.key === key ? { ...item, isEnabled: nextEnabled } : item))
        );
      }

      const rollback = () => {
        if (isMod) {
          setModernizationFlags((prev) => ({ ...prev, [key]: prevValue }));
          setModernizationItems((prev) =>
            prev.map((item) => (item.key === key ? { ...item, isEnabled: prevValue } : item))
          );
        } else {
          setFlags((prev) => ({ ...prev, [key]: prevValue }));
          setItems((prev) =>
            prev.map((item) => (item.key === key ? { ...item, isEnabled: prevValue } : item))
          );
        }
      };

      try {
        const api = getApiUrl();
        const res = await fetch(`${api}/featureflags/${encodeURIComponent(key)}`, {
          method: 'PUT',
          headers: {
            'Content-Type': 'application/json',
            ...getAuthHeaders(),
          },
          body: JSON.stringify({ isEnabled: nextEnabled }),
        });

        if (!res.ok) {
          rollback();
          return false;
        }

        const updated = await res.json().catch(() => null);
        if (updated && typeof updated === 'object') {
          const updatedItem = updated.item ?? updated.Item ?? updated;
          const serverEnabled = updatedItem.isEnabled ?? updatedItem.IsEnabled ?? nextEnabled;
          const serverUpdatedBy = updatedItem.updatedBy ?? updatedItem.UpdatedBy ?? undefined;
          const serverUpdatedAt = updatedItem.updatedAt ?? updatedItem.UpdatedAt ?? new Date().toISOString();
          const serverDisplayName = updatedItem.displayName ?? updatedItem.DisplayName ?? undefined;
          const serverAllowedRoles = updatedItem.allowedRoles ?? updatedItem.AllowedRoles ?? undefined;

          // Sync server maps if returned
          const serverReleaseFlags = updated.flags ?? updated.Flags;
          if (serverReleaseFlags && typeof serverReleaseFlags === 'object' && !Array.isArray(serverReleaseFlags)) {
            setFlags((prev) => {
              const next = { ...prev };
              Object.entries(serverReleaseFlags).forEach(([fk, fv]) => {
                if (typeof fv === 'boolean' && !isModernizationFlagKey(fk)) {
                  next[fk] = fv;
                }
              });
              if (!isMod) next[key] = Boolean(serverEnabled);
              return next;
            });
          } else if (!isMod) {
            setFlags((prev) => ({ ...prev, [key]: Boolean(serverEnabled) }));
          }

          const serverModFlags = updated.modernizationFlags ?? updated.ModernizationFlags ?? updated.allFlags ?? updated.AllFlags;
          if (serverModFlags && typeof serverModFlags === 'object' && !Array.isArray(serverModFlags)) {
            setModernizationFlags((prev) => {
              const next = { ...prev };
              Object.entries(serverModFlags).forEach(([fk, fv]) => {
                if (typeof fv === 'boolean' && isModernizationFlagKey(fk)) {
                  next[fk] = fv;
                }
              });
              if (isMod) next[key] = Boolean(serverEnabled);
              return next;
            });
          } else if (isMod) {
            setModernizationFlags((prev) => ({ ...prev, [key]: Boolean(serverEnabled) }));
          }

          const patchList = (list: FeatureFlagItem[]) =>
            list.map((item) =>
              item.key === key
                ? {
                    ...item,
                    displayName: serverDisplayName !== undefined ? serverDisplayName : item.displayName,
                    allowedRoles: serverAllowedRoles !== undefined ? serverAllowedRoles : item.allowedRoles,
                    isEnabled: Boolean(serverEnabled),
                    updatedBy: serverUpdatedBy !== undefined ? serverUpdatedBy : item.updatedBy,
                    updatedAt: serverUpdatedAt,
                  }
                : item
            );

          if (isMod) {
            setModernizationItems(patchList);
          } else {
            setItems(patchList);
          }
        }

        if (typeof window !== 'undefined') {
          window.dispatchEvent(
            new CustomEvent('uno-erp-feature-flags-updated', {
              detail: { key, isEnabled: nextEnabled },
            })
          );
        }

        return true;
      } catch (err) {
        console.error(`[FeatureFlags] Failed to toggle ${key}:`, err);
        rollback();
        return false;
      }
    },
    [flags, modernizationFlags]
  );

  const allItems = useMemo(() => [...items, ...modernizationItems], [items, modernizationItems]);
  const allFlags = useMemo(
    () => ({ ...flags, ...modernizationFlags }),
    [flags, modernizationFlags]
  );

  // Preserve unused lookup reference cleanly for strict mode
  void RELEASE_KEY_LOOKUP;

  return (
    <FeatureFlagsContext.Provider
      value={{
        flags,
        items,
        modernizationFlags,
        modernizationItems,
        allFlags,
        allItems,
        loading,
        isEnabled,
        refreshFlags,
        toggleFlag,
      }}
    >
      {children}
    </FeatureFlagsContext.Provider>
  );
}

export function useFeatureFlags(): FeatureFlagsContextType {
  const ctx = useContext(FeatureFlagsContext);
  if (!ctx) {
    return {
      flags: DEFAULT_FLAGS_MAP,
      items: DEFAULT_FLAG_CATALOG,
      modernizationFlags: DEFAULT_MODERNIZATION_FLAGS_MAP,
      modernizationItems: DEFAULT_MODERNIZATION_CATALOG,
      allFlags: { ...DEFAULT_FLAGS_MAP, ...DEFAULT_MODERNIZATION_FLAGS_MAP },
      allItems: [...DEFAULT_FLAG_CATALOG, ...DEFAULT_MODERNIZATION_CATALOG],
      loading: false,
      isEnabled: (key: string) =>
        Object.prototype.hasOwnProperty.call(DEFAULT_MODERNIZATION_FLAGS_MAP, key)
          ? DEFAULT_MODERNIZATION_FLAGS_MAP[key]
          : (DEFAULT_FLAGS_MAP[key] ?? true),
      refreshFlags: async () => {},
      toggleFlag: async () => false,
    };
  }
  return ctx;
}

export function useFeatureFlag(key: string): boolean {
  const { isEnabled } = useFeatureFlags();
  return isEnabled(key);
}
