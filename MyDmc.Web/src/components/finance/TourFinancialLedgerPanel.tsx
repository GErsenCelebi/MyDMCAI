"use client";

import React, { useState, useEffect, useCallback, useMemo, FormEvent } from 'react';
import {
  RefreshCw,
  Lock,
  Unlock,
  TrendingUp,
  Wallet,
  CreditCard,
  Building2,
  Coins,
  Receipt,
  Plus,
  Trash2,
  CheckCircle2,
  Clock,
  ChevronDown,
  ChevronUp,
  AlertTriangle,
  FileCode2,
  Scale,
  ArrowUpRight,
  ArrowDownRight,
  Loader2,
  X,
} from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { useGenericCrud } from '@/lib/hooks/useGenericCrud';
import { useIdentity } from '@/lib/hooks/useIdentity';
import { sanitizeNumericInput, parseSafeNumber } from '@/lib/numericInput';
import { DataTable, ColumnDef } from '@/components/common/DataTable';
import { formatDateTime } from '@/lib/utils';
import { useFeatureFlags, FEATURE_FLAGS } from '@/context/FeatureFlagsContext';
import TourCashLiquidityStrip, { TourCashflowSummaryDto } from '@/components/finance/TourCashLiquidityStrip';
import TourCashMiniTimeline from '@/components/finance/TourCashMiniTimeline';
import PaymentPlanGeneratorModal from '@/components/finance/PaymentPlanGeneratorModal';
import MilestoneSettlementDrawer from '@/components/finance/MilestoneSettlementDrawer';

export type ReconciliationStatusLabel =
  | 'Pending'
  | 'MatchedClean'
  | 'DiscrepancyUnderGrace'
  | 'DiscrepancyFlagged'
  | 'Resolved';

export function normalizeReconciliationStatus(raw: unknown): ReconciliationStatusLabel {
  if (raw === 1 || String(raw).toLowerCase() === 'matchedclean') return 'MatchedClean';
  if (raw === 2 || String(raw).toLowerCase() === 'discrepancyundergrace') return 'DiscrepancyUnderGrace';
  if (raw === 3 || String(raw).toLowerCase() === 'discrepancyflagged') return 'DiscrepancyFlagged';
  if (raw === 4 || String(raw).toLowerCase() === 'resolved') return 'Resolved';
  return 'Pending';
}

export function ReconciliationStatusBadge({
  status,
  varianceNotes,
}: {
  status: unknown;
  varianceNotes?: string | null;
}) {
  const normalized = normalizeReconciliationStatus(status);
  const meta: Record<ReconciliationStatusLabel, { label: string; classes: string }> = {
    Pending: {
      label: 'Pending',
      classes:
        'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700',
    },
    MatchedClean: {
      label: 'MatchedClean',
      classes:
        'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800',
    },
    DiscrepancyUnderGrace: {
      label: 'DiscrepancyUnderGrace',
      classes:
        'bg-sky-50 dark:bg-sky-950/60 text-sky-700 dark:text-sky-300 border-sky-200 dark:border-sky-800',
    },
    DiscrepancyFlagged: {
      label: 'DiscrepancyFlagged',
      classes:
        'bg-rose-50 dark:bg-rose-950/60 text-rose-700 dark:text-rose-300 border-rose-200 dark:border-rose-800',
    },
    Resolved: {
      label: 'Resolved',
      classes:
        'bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300 border-indigo-200 dark:border-indigo-800',
    },
  };

  const config = meta[normalized];
  return (
    <span
      title={varianceNotes || config.label}
      data-testid={`reconciliation-badge-${normalized}`}
      className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-bold border ${config.classes}`}
    >
      {normalized === 'MatchedClean' || normalized === 'Resolved' ? (
        <CheckCircle2 className="w-3 h-3 shrink-0" />
      ) : normalized === 'DiscrepancyFlagged' ? (
        <AlertTriangle className="w-3 h-3 shrink-0" />
      ) : (
        <Scale className="w-3 h-3 shrink-0" />
      )}
      <span>{config.label}</span>
    </span>
  );
}

export interface TourFinancialLedgerDto {
  id: number;
  tourId: number;
  contractedPackageRevenue: number;
  optionalExcursionRevenue: number;
  cashExcursionRevenue: number;
  creditCardExcursionRevenue: number;
  agencyOfficeExcursionRevenue: number;
  netCashHandover: number;
  contractedHotelCost: number;
  contractedTransportCost: number;
  contractedGuideCost: number;
  contractedEntranceCost: number;
  guideCommissionsPayable: number;
  totalInvoicedClientAmount: number;
  totalBilledSupplierAmount: number;
  isAccountingSealed: boolean;
  lastCalculatedUtc: string | null;
  lastTriggerReason: string | null;
  totalGrossRevenue: number;
  totalDirectCosts: number;
  grossProfit: number;
  profitMarginPct: number;
  costVariance: number;
}

export interface CashflowMilestoneDto {
  id: number;
  tourId: number;
  projectId?: number | null;
  direction: number | 'Inflow' | 'Outflow';
  title: string;
  counterparty?: string | null;
  amount: number;
  settledAmount?: number;
  milestoneStage?: string;
  sourceType?: string;
  linkedInvoiceId?: number | null;
  status?: number;
  currency: string;
  dueDate: string;
  isSettled: boolean;
  settledAtUtc?: string | null;
  notes?: string | null;
  createdAtUtc?: string | null;
}

export interface PohodaPpdPreviewDto {
  tourId: number;
  tourCode?: string;
  voucherType: string;
  currency: string;
  syncTransportMode?: string;
  cashExcursionRevenue: number;
  creditCardExcursionRevenue: number;
  agencyOfficeExcursionRevenue: number;
  guideCommissionsPayable: number;
  netCashHandover: number;
  cashTicketCount?: number;
  excludedNonCashTicketCount?: number;
  complianceNote: string;
  xmlPreview?: string | null;
}

function toNum(val: unknown, fallback: number = 0): number {
  const n = Number(val);
  return Number.isFinite(n) ? n : fallback;
}

function normalizeLedger(raw: any, tourId: number, fallbackSealed: boolean): TourFinancialLedgerDto {
  const src = raw?.ledger ?? raw?.Ledger ?? raw ?? {};
  const contractedPackageRevenue = toNum(src.contractedPackageRevenue ?? src.ContractedPackageRevenue);
  const cashExcursionRevenue = toNum(src.cashExcursionRevenue ?? src.CashExcursionRevenue);
  const creditCardExcursionRevenue = toNum(src.creditCardExcursionRevenue ?? src.CreditCardExcursionRevenue);
  const agencyOfficeExcursionRevenue = toNum(src.agencyOfficeExcursionRevenue ?? src.AgencyOfficeExcursionRevenue);
  const optionalExcursionRevenue = toNum(
    src.optionalExcursionRevenue ?? src.OptionalExcursionRevenue,
    cashExcursionRevenue + creditCardExcursionRevenue + agencyOfficeExcursionRevenue
  );
  const guideCommissionsPayable = toNum(src.guideCommissionsPayable ?? src.GuideCommissionsPayable);
  const netCashHandover = toNum(
    src.netCashHandover ?? src.NetCashHandover,
    Math.round((cashExcursionRevenue - guideCommissionsPayable) * 100) / 100
  );
  const contractedHotelCost = toNum(src.contractedHotelCost ?? src.ContractedHotelCost);
  const contractedTransportCost = toNum(src.contractedTransportCost ?? src.ContractedTransportCost);
  const contractedGuideCost = toNum(src.contractedGuideCost ?? src.ContractedGuideCost);
  const contractedEntranceCost = toNum(src.contractedEntranceCost ?? src.ContractedEntranceCost);
  const totalInvoicedClientAmount = toNum(src.totalInvoicedClientAmount ?? src.TotalInvoicedClientAmount);
  const totalBilledSupplierAmount = toNum(src.totalBilledSupplierAmount ?? src.TotalBilledSupplierAmount);

  const totalGrossRevenue = toNum(
    src.totalGrossRevenue ?? src.TotalGrossRevenue,
    Math.round((contractedPackageRevenue + optionalExcursionRevenue) * 100) / 100
  );
  const totalDirectCosts = toNum(
    src.totalDirectCosts ?? src.TotalDirectCosts,
    Math.round(
      (contractedHotelCost +
        contractedTransportCost +
        contractedGuideCost +
        contractedEntranceCost +
        guideCommissionsPayable) *
        100
    ) / 100
  );
  const grossProfit = toNum(
    src.grossProfit ?? src.GrossProfit,
    Math.round((totalGrossRevenue - totalDirectCosts) * 100) / 100
  );
  const profitMarginPct = toNum(
    src.profitMarginPct ?? src.ProfitMarginPct,
    totalGrossRevenue > 0 ? Math.round((grossProfit / totalGrossRevenue) * 10000) / 100 : 0
  );
  const costVariance = toNum(
    src.costVariance ?? src.CostVariance,
    Math.round(
      (totalBilledSupplierAmount -
        (contractedHotelCost + contractedTransportCost + contractedGuideCost + contractedEntranceCost)) *
        100
    ) / 100
  );

  return {
    id: toNum(src.id ?? src.Id),
    tourId: toNum(src.tourId ?? src.TourId, tourId),
    contractedPackageRevenue,
    optionalExcursionRevenue,
    cashExcursionRevenue,
    creditCardExcursionRevenue,
    agencyOfficeExcursionRevenue,
    netCashHandover,
    contractedHotelCost,
    contractedTransportCost,
    contractedGuideCost,
    contractedEntranceCost,
    guideCommissionsPayable,
    totalInvoicedClientAmount,
    totalBilledSupplierAmount,
    isAccountingSealed: Boolean(src.isAccountingSealed ?? src.IsAccountingSealed ?? fallbackSealed),
    lastCalculatedUtc: src.lastCalculatedUtc ?? src.LastCalculatedUtc ?? null,
    lastTriggerReason: src.lastTriggerReason ?? src.LastTriggerReason ?? null,
    totalGrossRevenue,
    totalDirectCosts,
    grossProfit,
    profitMarginPct,
    costVariance,
  };
}

function normalizeDirection(raw: unknown): 'Inflow' | 'Outflow' {
  if (raw === 2 || String(raw).toLowerCase() === 'outflow') return 'Outflow';
  return 'Inflow';
}

function normalizeMilestone(raw: any, tourId: number): CashflowMilestoneDto {
  const amt = toNum(raw?.amount ?? raw?.Amount ?? raw?.projectedAmount ?? raw?.ProjectedAmount);
  const settledFlag = Boolean(raw?.isSettled ?? raw?.IsSettled ?? false);
  const settledAmt = toNum(raw?.settledAmount ?? raw?.SettledAmount, settledFlag ? amt : 0);
  return {
    id: toNum(raw?.id ?? raw?.Id),
    tourId: toNum(raw?.tourId ?? raw?.TourId, tourId),
    projectId: raw?.projectId ?? raw?.ProjectId ?? null,
    direction: normalizeDirection(raw?.direction ?? raw?.Direction),
    title: String(raw?.title ?? raw?.Title ?? raw?.milestoneDescription ?? raw?.MilestoneDescription ?? ''),
    counterparty: raw?.counterparty ?? raw?.Counterparty ?? raw?.counterpartyName ?? raw?.CounterpartyName ?? '',
    amount: amt,
    settledAmount: settledFlag ? Math.max(settledAmt, amt) : settledAmt,
    milestoneStage: String(raw?.milestoneStage ?? raw?.MilestoneStage ?? 'Custom'),
    sourceType: String(raw?.sourceType ?? raw?.SourceType ?? 'Manual'),
    linkedInvoiceId: raw?.linkedInvoiceId ?? raw?.LinkedInvoiceId ?? null,
    status: typeof (raw?.status ?? raw?.Status) === 'number' ? Number(raw?.status ?? raw?.Status) : undefined,
    currency: String(raw?.currency ?? raw?.Currency ?? 'EUR'),
    dueDate: String(raw?.dueDate ?? raw?.DueDate ?? raw?.expectedDate ?? raw?.ExpectedDate ?? ''),
    isSettled: settledFlag,
    settledAtUtc: raw?.settledAtUtc ?? raw?.SettledAtUtc ?? raw?.actualSettledDate ?? null,
    notes: raw?.notes ?? raw?.Notes ?? null,
    createdAtUtc: raw?.createdAtUtc ?? raw?.CreatedAtUtc ?? null,
  };
}

function normalizePpdPreview(raw: any, tourId: number, ledger: TourFinancialLedgerDto | null): PohodaPpdPreviewDto {
  const cashAmount = toNum(
    raw?.cashGrossAmount ??
      raw?.CashGrossAmount ??
      raw?.cashExcursionRevenue ??
      raw?.CashExcursionRevenue ??
      raw?.physicalCashAmount ??
      raw?.PhysicalCashAmount ??
      raw?.ppdAmount ??
      raw?.PpdAmount ??
      ledger?.cashExcursionRevenue
  );
  const cardAmount = toNum(
    raw?.excludedCreditCardAmount ??
      raw?.ExcludedCreditCardAmount ??
      raw?.creditCardExcursionRevenue ??
      raw?.CreditCardExcursionRevenue ??
      ledger?.creditCardExcursionRevenue
  );
  const agencyAmount = toNum(
    raw?.excludedAgencyOfficeAmount ??
      raw?.ExcludedAgencyOfficeAmount ??
      raw?.agencyOfficeExcursionRevenue ??
      raw?.AgencyOfficeExcursionRevenue ??
      ledger?.agencyOfficeExcursionRevenue
  );
  const guideComm = toNum(
    raw?.guideCommissionPayable ??
      raw?.GuideCommissionPayable ??
      raw?.guideCommissionsPayable ??
      raw?.GuideCommissionsPayable ??
      raw?.guideCommission ??
      ledger?.guideCommissionsPayable
  );
  const netHandover = toNum(
    raw?.netCashHandoverAmount ??
      raw?.NetCashHandoverAmount ??
      raw?.netCashHandover ??
      raw?.NetCashHandover ??
      ledger?.netCashHandover,
    Math.round(Math.max(0, cashAmount - guideComm) * 100) / 100
  );

  return {
    tourId: toNum(raw?.tourId ?? raw?.TourId, tourId),
    tourCode: raw?.tourCode ?? raw?.TourCode,
    voucherType: String(
      raw?.voucherType ?? raw?.VoucherType ?? 'POHODA PPD — Cash Receipt Voucher (Cash EUR Only)'
    ),
    currency: String(raw?.currency ?? raw?.Currency ?? 'EUR'),
    syncTransportMode: raw?.syncTransportMode ?? raw?.SyncTransportMode ?? undefined,
    cashExcursionRevenue: cashAmount,
    creditCardExcursionRevenue: cardAmount,
    agencyOfficeExcursionRevenue: agencyAmount,
    guideCommissionsPayable: guideComm,
    netCashHandover: netHandover,
    cashTicketCount: typeof (raw?.cashTicketCount ?? raw?.CashTicketCount) === 'number'
      ? Number(raw?.cashTicketCount ?? raw?.CashTicketCount)
      : undefined,
    excludedNonCashTicketCount: typeof (raw?.excludedNonCashTicketCount ?? raw?.ExcludedNonCashTicketCount) === 'number'
      ? Number(raw?.excludedNonCashTicketCount ?? raw?.ExcludedNonCashTicketCount)
      : undefined,
    complianceNote: String(
      raw?.complianceNote ??
        raw?.ComplianceNote ??
        raw?.note ??
        raw?.Note ??
        'GAP-05 Rule: Strictly includes physical Cash EUR collections. Credit Card (POS) and Agency Office pre-paid revenues are excluded from physical cash drawer PPD vouchers.'
    ),
    xmlPreview: raw?.pohodaXmlPreview ?? raw?.PohodaXmlPreview ?? raw?.xmlPreview ?? raw?.XmlPreview ?? raw?.previewXml ?? null,
  };
}

function formatEur(amount: number): string {
  const sign = amount < 0 ? '-' : '';
  return `${sign}€${Math.abs(amount).toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;
}

export interface TourFinancialLedgerPanelProps {
  tourId: number;
  projectId?: number | null;
  arrivalDate?: string;
  tourCode?: string;
  accountingClosed?: boolean;
  refreshTrigger?: number;
}

export default function TourFinancialLedgerPanel({
  tourId,
  projectId = null,
  arrivalDate,
  tourCode,
  accountingClosed = false,
  refreshTrigger = 0,
}: TourFinancialLedgerPanelProps) {
  const { canEditFinances } = useIdentity();
  const { isEnabled } = useFeatureFlags();
  const cashFlowP1Enabled = isEnabled(FEATURE_FLAGS.CashFlow_Phase1_ArApPlans);

  const [cashflowSummary, setCashflowSummary] = useState<TourCashflowSummaryDto | null>(null);
  const [umbrellaDeposits, setUmbrellaDeposits] = useState<any[]>([]);
  const [rebalancingAr, setRebalancingAr] = useState(false);
  const [planModalDir, setPlanModalDir] = useState<'AR' | 'AP' | null>(null);
  const [settlementMilestone, setSettlementMilestone] = useState<CashflowMilestoneDto | null>(null);

  const [isExpanded, setIsExpanded] = useState(true);
  const [ledger, setLedger] = useState<TourFinancialLedgerDto | null>(null);
  const [ledgerLoading, setLedgerLoading] = useState<boolean>(true);
  const [recalculating, setRecalculating] = useState<boolean>(false);
  const [ledgerError, setLedgerError] = useState<string | null>(null);
  const [statusBanner, setStatusBanner] = useState<{ text: string; type: 'ok' | 'err' } | null>(null);

  // POHODA PPD Preview state
  const [ppdPreview, setPpdPreview] = useState<PohodaPpdPreviewDto | null>(null);
  const [ppdLoading, setPpdLoading] = useState<boolean>(false);
  const [showPpdDetails, setShowPpdDetails] = useState<boolean>(false);

  // Add Milestone form state (uses Fix #82 sanitizeNumericInput!)
  const [showAddMilestone, setShowAddMilestone] = useState<boolean>(false);
  const [msDirection, setMsDirection] = useState<'Inflow' | 'Outflow'>('Inflow');
  const [msTitle, setMsTitle] = useState<string>('');
  const [msCounterparty, setMsCounterparty] = useState<string>('');
  const [msAmountRaw, setMsAmountRaw] = useState<string>('');
  const [msDueDate, setMsDueDate] = useState<string>(() => new Date().toISOString().slice(0, 10));
  const [msNotes, setMsNotes] = useState<string>('');

  // Cashflow Milestones via standardized useGenericCrud<T>
  const {
    items: rawMilestones,
    loading: milestonesLoading,
    saving: milestonesSaving,
    error: milestonesError,
    refresh: refreshMilestones,
    createItem: createMilestone,
    updateItem: updateMilestone,
    deleteItem: deleteMilestone,
  } = useGenericCrud<CashflowMilestoneDto>({
    endpoint: `/tours/${tourId}/cashflow-milestones`,
    autoFetch: Boolean(tourId),
  });

  const milestones = useMemo(
    () => rawMilestones.map((m) => normalizeMilestone(m, tourId)),
    [rawMilestones, tourId]
  );

  const fetchLedger = useCallback(async () => {
    if (!tourId) return;
    setLedgerLoading(true);
    setLedgerError(null);
    try {
      const res = await fetch(`${getApiUrl()}/tours/${tourId}/ledger`, {
        method: 'GET',
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) {
        const data = await res.json();
        setLedger(normalizeLedger(data, tourId, accountingClosed));
      } else {
        const text = await res.text().catch(() => '');
        setLedgerError(text || `Unable to load financial ledger (HTTP ${res.status}).`);
      }
    } catch (err: unknown) {
      setLedgerError(err instanceof Error ? err.message : 'Unable to reach financial ledger API.');
    } finally {
      setLedgerLoading(false);
    }
  }, [tourId, accountingClosed]);

  const fetchPpdPreview = useCallback(async () => {
    if (!tourId) return;
    setPpdLoading(true);
    try {
      const res = await fetch(`${getApiUrl()}/invoices/tour/${tourId}/pohoda-ppd-preview`, {
        method: 'GET',
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) {
        const data = await res.json();
        setPpdPreview(normalizePpdPreview(data, tourId, ledger));
      }
    } catch {
      // Keep graceful fallback derived from ledger
    } finally {
      setPpdLoading(false);
    }
  }, [tourId, ledger]);

  const fetchCashflowSummary = useCallback(async () => {
    if (!tourId || !cashFlowP1Enabled) return;
    try {
      const res = await fetch(`${getApiUrl()}/tours/${tourId}/cashflow-summary`, {
        method: 'GET',
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (res.ok) {
        const data = await res.json();
        setCashflowSummary(data);
      }
      if (projectId) {
        const pRes = await fetch(`${getApiUrl()}/projects/${projectId}/finance-summary`, {
          method: 'GET',
          headers: getAuthHeaders(),
          cache: 'no-store',
        });
        if (pRes.ok) {
          const pData = await pRes.json();
          setUmbrellaDeposits(Array.isArray(pData?.umbrellaDeposits) ? pData.umbrellaDeposits : []);
        }
      }
    } catch {
      // Non-blocking Phase 1 summary fallback
    }
  }, [tourId, projectId, cashFlowP1Enabled]);

  useEffect(() => {
    void fetchLedger();
    void fetchCashflowSummary();
  }, [fetchLedger, fetchCashflowSummary, refreshTrigger]);

  useEffect(() => {
    if (tourId) {
      void fetchPpdPreview();
    }
  }, [tourId, refreshTrigger]); // eslint-disable-line react-hooks/exhaustive-deps

  const handleRecalculateLedger = async () => {
    if (!tourId) return;
    setRecalculating(true);
    setStatusBanner(null);
    try {
      const res = await fetch(`${getApiUrl()}/tours/${tourId}/ledger/recalculate`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          ...getAuthHeaders(),
        },
        body: JSON.stringify({ reason: 'ManualRecalculateFromInvoiceTab' }),
      });
      if (res.ok) {
        const data = await res.json().catch(() => null);
        if (data) {
          setLedger(normalizeLedger(data, tourId, accountingClosed));
        } else {
          await fetchLedger();
        }
        await fetchPpdPreview();
        setStatusBanner({ text: 'Tour financial ledger recalculated cleanly.', type: 'ok' });
      } else {
        const errBody = await res.json().catch(() => null);
        setStatusBanner({
          text: errBody?.error || errBody?.message || `Recalculation failed (HTTP ${res.status}).`,
          type: 'err',
        });
      }
    } catch (err: unknown) {
      setStatusBanner({
        text: err instanceof Error ? err.message : 'Failed to recalculate ledger.',
        type: 'err',
      });
    } finally {
      setRecalculating(false);
    }
  };

  const isSealed = Boolean(accountingClosed || ledger?.isAccountingSealed);
  const canMutate = canEditFinances && !isSealed;

  const handleRebalanceAr = useCallback(async () => {
    if (!canMutate) return;
    setRebalancingAr(true);
    try {
      const res = await fetch(`${getApiUrl()}/tours/${tourId}/payment-plans/rebalance-ar`, {
        method: 'POST',
        headers: getAuthHeaders(),
      });
      if (res.ok) {
        setStatusBanner({ text: 'Final AR installment rebalanced to contracted tour revenue.', type: 'ok' });
        await Promise.all([fetchLedger(), fetchCashflowSummary(), refreshMilestones()]);
      }
    } finally {
      setRebalancingAr(false);
    }
  }, [canMutate, tourId, fetchLedger, fetchCashflowSummary, refreshMilestones]);

  const handleAddMilestone = async (e: FormEvent) => {
    e.preventDefault();
    if (!canMutate) return;

    const cleanTitle = msTitle.trim();
    const numericAmount = parseSafeNumber(msAmountRaw, 0);
    if (!cleanTitle || numericAmount <= 0) {
      setStatusBanner({ text: 'Please enter a milestone title and an amount greater than €0.', type: 'err' });
      return;
    }

    const created = await createMilestone({
      tourId,
      direction: msDirection === 'Inflow' ? 1 : 2,
      title: cleanTitle,
      counterparty: msCounterparty.trim() || undefined,
      amount: numericAmount,
      currency: 'EUR',
      dueDate: msDueDate || new Date().toISOString().slice(0, 10),
      isSettled: false,
      notes: msNotes.trim() || undefined,
    } as Partial<CashflowMilestoneDto>);

    if (created) {
      setMsTitle('');
      setMsCounterparty('');
      setMsAmountRaw('');
      setMsNotes('');
      setShowAddMilestone(false);
      setStatusBanner({ text: `Cashflow milestone "${cleanTitle}" added.`, type: 'ok' });
      void refreshMilestones();
    } else {
      setStatusBanner({ text: 'Failed to create cashflow milestone.', type: 'err' });
    }
  };

  const handleToggleSettled = useCallback(
    async (row: CashflowMilestoneDto) => {
      if (!canMutate) return;
      const nextSettled = !row.isSettled;
      const updated = await updateMilestone(row.id, {
        ...row,
        direction: normalizeDirection(row.direction) === 'Inflow' ? 1 : 2,
        isSettled: nextSettled,
        settledAtUtc: nextSettled ? new Date().toISOString() : null,
      });
      if (updated) {
        setStatusBanner({
          text: `Milestone "${row.title}" marked ${nextSettled ? 'Settled' : 'Open'}.`,
          type: 'ok',
        });
        void refreshMilestones();
      }
    },
    [canMutate, updateMilestone, refreshMilestones]
  );

  const handleDeleteMilestone = useCallback(
    async (row: CashflowMilestoneDto) => {
      if (!canMutate) return;
      if (!confirm(`Delete cashflow milestone "${row.title}"?`)) return;
      const ok = await deleteMilestone(row.id);
      if (ok) {
        setStatusBanner({ text: `Milestone "${row.title}" deleted.`, type: 'ok' });
      }
    },
    [canMutate, deleteMilestone]
  );

  const milestoneSummary = useMemo(() => {
    let inflow = 0;
    let outflow = 0;
    let settledCount = 0;
    milestones.forEach((m) => {
      const dir = normalizeDirection(m.direction);
      if (dir === 'Inflow') inflow += m.amount;
      else outflow += m.amount;
      if (m.isSettled) settledCount += 1;
    });
    return {
      inflow: Math.round(inflow * 100) / 100,
      outflow: Math.round(outflow * 100) / 100,
      net: Math.round((inflow - outflow) * 100) / 100,
      settledCount,
    };
  }, [milestones]);

  const milestoneColumns = useMemo<ColumnDef<CashflowMilestoneDto>[]>(
    () => [
      {
        key: 'direction',
        header: 'Flow',
        sortable: true,
        exportValue: (row) => normalizeDirection(row.direction),
        render: (row) => {
          const isInflow = normalizeDirection(row.direction) === 'Inflow';
          return (
            <span
              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-bold border ${
                isInflow
                  ? 'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800'
                  : 'bg-rose-50 dark:bg-rose-950/60 text-rose-700 dark:text-rose-300 border-rose-200 dark:border-rose-800'
              }`}
            >
              {isInflow ? <ArrowDownRight className="w-3 h-3" /> : <ArrowUpRight className="w-3 h-3" />}
              {isInflow ? 'Inflow' : 'Outflow'}
            </span>
          );
        },
      },
      {
        key: 'title',
        header: 'Milestone',
        sortable: true,
        render: (row) => (
          <div>
            <div className="flex items-center gap-1.5 flex-wrap">
              <span className="font-semibold text-slate-800 dark:text-slate-100">{row.title}</span>
              {row.milestoneStage && row.milestoneStage !== 'Custom' && (
                <span className="px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 text-[10px] font-bold">
                  {row.milestoneStage}
                </span>
              )}
            </div>
            {Number(row.settledAmount || 0) > 0 && !row.isSettled && (
              <div className="text-[10px] font-semibold text-blue-600 dark:text-cyan-400 tabular-nums">
                Planned: {formatEur(row.amount)} · Actual: {formatEur(Number(row.settledAmount || 0))} · Open:{' '}
                {formatEur(Math.max(0, row.amount - Number(row.settledAmount || 0)))}
              </div>
            )}
            {row.notes && <div className="text-[11px] text-slate-400 truncate max-w-[220px]">{row.notes}</div>}
          </div>
        ),
      },
      {
        key: 'counterparty',
        header: 'Counterparty',
        sortable: true,
        format: 'text',
      },
      {
        key: 'dueDate',
        header: 'Due Date',
        sortable: true,
        format: 'date',
      },
      {
        key: 'amount',
        header: 'Amount',
        sortable: true,
        format: 'currency',
        align: 'right',
      },
      {
        key: 'isSettled',
        header: 'Status',
        sortable: true,
        exportValue: (row) =>
          row.isSettled ? 'Settled' : Number(row.settledAmount || 0) > 0 ? 'Partially Settled' : 'Open',
        render: (row) => {
          const isPartial = !row.isSettled && Number(row.settledAmount || 0) > 0;
          return (
            <span
              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] font-bold border ${
                row.isSettled
                  ? 'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800'
                  : isPartial
                  ? 'bg-sky-50 dark:bg-sky-950/60 text-sky-700 dark:text-sky-300 border-sky-200 dark:border-sky-800'
                  : 'bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300 border-amber-200 dark:border-amber-800'
              }`}
            >
              {row.isSettled ? <CheckCircle2 className="w-3 h-3" /> : <Clock className="w-3 h-3" />}
              {row.isSettled ? 'Settled' : isPartial ? 'Partially Settled' : 'Open'}
            </span>
          );
        },
      },
      {
        key: '__actions',
        header: 'Actions',
        sortable: false,
        align: 'right',
        render: (row) => (
          <div className="inline-flex items-center justify-end gap-1.5">
            {cashFlowP1Enabled && !row.isSettled && (
              <button
                type="button"
                data-testid={`record-payment-btn-${row.id}`}
                disabled={!canMutate || milestonesSaving}
                onClick={() => setSettlementMilestone(row)}
                className="px-2.5 py-1 rounded-lg text-[11px] font-semibold border bg-blue-50 dark:bg-blue-950/60 text-blue-700 dark:text-cyan-300 border-blue-200 dark:border-blue-800 hover:bg-blue-100 transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
              >
                Record Payment
              </button>
            )}
            <button
              type="button"
              disabled={!canMutate || milestonesSaving}
              onClick={() => handleToggleSettled(row)}
              className={`px-2.5 py-1 rounded-lg text-[11px] font-semibold border transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed ${
                row.isSettled
                  ? 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700 hover:bg-slate-200 dark:hover:bg-slate-700'
                  : 'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800 hover:bg-emerald-100 dark:hover:bg-emerald-900/60'
              }`}
            >
              {row.isSettled ? 'Reopen' : 'Settle'}
            </button>
            <button
              type="button"
              disabled={!canMutate || milestonesSaving}
              onClick={() => handleDeleteMilestone(row)}
              title="Delete milestone"
              className="p-1.5 rounded-lg text-rose-500 hover:text-rose-700 hover:bg-rose-50 dark:hover:bg-rose-950/50 transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
            >
              <Trash2 className="w-3.5 h-3.5" />
            </button>
          </div>
        ),
      },
    ],
    [cashFlowP1Enabled, canMutate, milestonesSaving, handleToggleSettled, handleDeleteMilestone]
  );

  const effectivePpd = ppdPreview ?? (ledger ? normalizePpdPreview({}, tourId, ledger) : null);

  return (
    <div
      data-testid="tour-financial-ledger-panel"
      className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-hidden"
    >
      {/* Panel Header */}
      <div className="px-5 py-4 bg-gradient-to-r from-slate-50 via-indigo-50/40 to-cyan-50/40 dark:from-slate-900 dark:via-indigo-950/30 dark:to-cyan-950/20 border-b border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-gradient-to-br from-indigo-600 to-cyan-600 text-white flex items-center justify-center shadow-xs shrink-0">
            <TrendingUp className="w-4 h-4" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="text-sm font-bold text-slate-900 dark:text-white">
                DDD Financial Ledger &amp; Cashflow Schedule
              </h3>
              <span
                data-testid="ledger-accounting-seal-badge"
                className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold border ${
                  isSealed
                    ? 'bg-emerald-100 dark:bg-emerald-950/70 text-emerald-700 dark:text-emerald-300 border-emerald-300 dark:border-emerald-800'
                    : 'bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-300 border-indigo-200 dark:border-indigo-800'
                }`}
              >
                {isSealed ? <Lock className="w-2.5 h-2.5" /> : <Unlock className="w-2.5 h-2.5" />}
                {isSealed ? 'Accounting Sealed' : 'Live Sync Open'}
              </span>
              {ledger?.lastTriggerReason && (
                <span className="hidden md:inline-flex px-2 py-0.5 rounded-md text-[10px] font-medium bg-slate-100 dark:bg-slate-800 text-slate-500 dark:text-slate-400 border border-slate-200 dark:border-slate-700">
                  Trigger: {ledger.lastTriggerReason}
                </span>
              )}
            </div>
            <p className="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              Single source of truth for Tour {tourCode || `#${tourId}`} profitability, payment-mode cash separation &amp; liquidity milestones
              {ledger?.lastCalculatedUtc ? ` · Updated ${formatDateTime(ledger.lastCalculatedUtc)}` : ''}
            </p>
          </div>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            data-testid="recalculate-ledger-btn"
            onClick={handleRecalculateLedger}
            disabled={recalculating || ledgerLoading}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-indigo-600 hover:bg-indigo-700 text-white shadow-2xs transition-colors cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${recalculating ? 'animate-spin' : ''}`} />
            {recalculating ? 'Recalculating...' : 'Recalculate Ledger'}
          </button>
          <button
            type="button"
            onClick={() => setIsExpanded((prev) => !prev)}
            aria-label={isExpanded ? 'Collapse financial ledger' : 'Expand financial ledger'}
            className="p-1.5 rounded-lg bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-slate-500 hover:text-slate-800 dark:text-slate-300 dark:hover:text-white transition-colors cursor-pointer"
          >
            {isExpanded ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
          </button>
        </div>
      </div>

      {isExpanded && (
        <div className="p-5 space-y-5">
          {statusBanner && (
            <div
              className={`px-3.5 py-2 rounded-xl text-xs font-semibold border flex items-center justify-between ${
                statusBanner.type === 'ok'
                  ? 'bg-emerald-50 dark:bg-emerald-950/40 text-emerald-800 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800'
                  : 'bg-rose-50 dark:bg-rose-950/40 text-rose-800 dark:text-rose-300 border-rose-200 dark:border-rose-800'
              }`}
            >
              <span>{statusBanner.text}</span>
              <button type="button" onClick={() => setStatusBanner(null)} className="opacity-70 hover:opacity-100">
                <X className="w-3.5 h-3.5" />
              </button>
            </div>
          )}

          {ledgerError && !ledger && (
            <div className="p-3.5 rounded-xl bg-amber-50 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-800 text-xs text-amber-800 dark:text-amber-300 flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{ledgerError}</span>
            </div>
          )}

          {/* 1. Unified Financial Ledger KPI Strip */}
          {ledgerLoading && !ledger ? (
            <div className="py-8 flex items-center justify-center gap-2 text-xs text-slate-500 dark:text-slate-400">
              <Loader2 className="w-5 h-5 animate-spin text-indigo-600" />
              <span>Loading unified tour financial ledger...</span>
            </div>
          ) : ledger ? (
            <>
              <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-5 gap-3">
                <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700/80">
                  <div className="text-[10px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    Gross Revenue
                  </div>
                  <div
                    data-testid="ledger-gross-revenue"
                    className="text-lg font-extrabold tabular-nums text-slate-900 dark:text-white mt-1"
                  >
                    {formatEur(ledger.totalGrossRevenue)}
                  </div>
                  <div className="text-[10px] text-slate-500 dark:text-slate-400 mt-1 truncate">
                    Pkg {formatEur(ledger.contractedPackageRevenue)} · Exc {formatEur(ledger.optionalExcursionRevenue)}
                  </div>
                </div>

                <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700/80">
                  <div className="text-[10px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    Direct Costs
                  </div>
                  <div
                    data-testid="ledger-direct-costs"
                    className="text-lg font-extrabold tabular-nums text-slate-900 dark:text-white mt-1"
                  >
                    {formatEur(ledger.totalDirectCosts)}
                  </div>
                  <div className="text-[10px] text-slate-500 dark:text-slate-400 mt-1 truncate">
                    Htl {formatEur(ledger.contractedHotelCost)} · Trn {formatEur(ledger.contractedTransportCost)}
                  </div>
                </div>

                <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700/80">
                  <div className="text-[10px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    Gross Profit
                  </div>
                  <div
                    data-testid="ledger-gross-profit"
                    className={`text-lg font-extrabold tabular-nums mt-1 ${
                      ledger.grossProfit >= 0
                        ? 'text-emerald-600 dark:text-emerald-400'
                        : 'text-rose-600 dark:text-rose-400'
                    }`}
                  >
                    {formatEur(ledger.grossProfit)}
                  </div>
                  <div className="text-[10px] text-slate-500 dark:text-slate-400 mt-1">
                    Revenue minus Direct Costs
                  </div>
                </div>

                <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700/80">
                  <div className="text-[10px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    Profit Margin %
                  </div>
                  <div
                    data-testid="ledger-profit-margin"
                    className={`text-lg font-extrabold tabular-nums mt-1 ${
                      ledger.profitMarginPct >= 15
                        ? 'text-emerald-600 dark:text-emerald-400'
                        : ledger.profitMarginPct >= 5
                          ? 'text-amber-600 dark:text-amber-400'
                          : 'text-rose-600 dark:text-rose-400'
                    }`}
                  >
                    {ledger.profitMarginPct.toFixed(2)}%
                  </div>
                  <div className="text-[10px] text-slate-500 dark:text-slate-400 mt-1">
                    Guide &amp; Entr {formatEur(ledger.contractedGuideCost + ledger.contractedEntranceCost)}
                  </div>
                </div>

                <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700/80 col-span-2 md:col-span-1">
                  <div className="text-[10px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    AR / AP Variance
                  </div>
                  <div
                    data-testid="ledger-cost-variance"
                    className={`text-lg font-extrabold tabular-nums mt-1 ${
                      Math.abs(ledger.costVariance) < 0.01
                        ? 'text-emerald-600 dark:text-emerald-400'
                        : 'text-amber-600 dark:text-amber-400'
                    }`}
                  >
                    {formatEur(ledger.costVariance)}
                  </div>
                  <div className="text-[10px] text-slate-500 dark:text-slate-400 mt-1 truncate">
                    AR {formatEur(ledger.totalInvoicedClientAmount)} · AP {formatEur(ledger.totalBilledSupplierAmount)}
                  </div>
                </div>
              </div>

              {/* 1b. Cash Flow Phase 1 Live Cash Liquidity Strip (#140) */}
              {cashFlowP1Enabled && (
                <TourCashLiquidityStrip
                  summary={cashflowSummary}
                  guideCashCollected={ledger.cashExcursionRevenue}
                  accountingClosed={!canMutate}
                  rebalancing={rebalancingAr}
                  onRebalance={handleRebalanceAr}
                  onOpenPlanModal={(dir) => setPlanModalDir(dir)}
                />
              )}

              {/* 2. Payment-Mode Excursion Breakdown & POHODA PPD Strip (GAP-05) */}
              <div
                data-testid="ledger-payment-mode-breakdown"
                className="rounded-xl border border-slate-200 dark:border-slate-800 bg-slate-50/70 dark:bg-slate-950/40 p-4 space-y-3"
              >
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex items-center gap-2">
                    <Receipt className="w-4 h-4 text-emerald-600 dark:text-emerald-400" />
                    <h4 className="text-xs font-bold text-slate-800 dark:text-slate-100 uppercase tracking-wider">
                      Excursion Payment-Mode Segregation &amp; POHODA PPD Cash Drawer
                    </h4>
                  </div>
                  <button
                    type="button"
                    data-testid="pohoda-ppd-preview-btn"
                    onClick={() => {
                      const next = !showPpdDetails;
                      setShowPpdDetails(next);
                      if (next) void fetchPpdPreview();
                    }}
                    className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-[11px] font-semibold bg-white dark:bg-slate-800 text-indigo-700 dark:text-cyan-400 border border-indigo-200 dark:border-slate-700 hover:bg-indigo-50 dark:hover:bg-slate-700 transition-colors cursor-pointer"
                  >
                    <FileCode2 className="w-3.5 h-3.5" />
                    {ppdLoading ? 'Loading PPD...' : showPpdDetails ? 'Hide POHODA PPD Preview' : 'Preview POHODA PPD'}
                  </button>
                </div>

                <div className="grid grid-cols-2 md:grid-cols-5 gap-2.5">
                  <div className="p-3 rounded-xl bg-emerald-50/80 dark:bg-emerald-950/30 border border-emerald-200 dark:border-emerald-900/60">
                    <div className="flex items-center gap-1.5 text-[10px] font-bold text-emerald-700 dark:text-emerald-300 uppercase">
                      <Wallet className="w-3.5 h-3.5" /> Cash EUR
                    </div>
                    <div className="text-sm font-extrabold tabular-nums text-emerald-800 dark:text-emerald-200 mt-1">
                      {formatEur(ledger.cashExcursionRevenue)}
                    </div>
                    <div className="text-[10px] text-emerald-700/80 dark:text-emerald-400/80 mt-0.5">
                      POHODA PPD Eligible
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-sky-50/80 dark:bg-sky-950/30 border border-sky-200 dark:border-sky-900/60">
                    <div className="flex items-center gap-1.5 text-[10px] font-bold text-sky-700 dark:text-sky-300 uppercase">
                      <CreditCard className="w-3.5 h-3.5" /> Credit Card
                    </div>
                    <div className="text-sm font-extrabold tabular-nums text-sky-800 dark:text-sky-200 mt-1">
                      {formatEur(ledger.creditCardExcursionRevenue)}
                    </div>
                    <div className="text-[10px] text-sky-700/80 dark:text-sky-400/80 mt-0.5">
                      POS · Excluded from PPD
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-violet-50/80 dark:bg-violet-950/30 border border-violet-200 dark:border-violet-900/60">
                    <div className="flex items-center gap-1.5 text-[10px] font-bold text-violet-700 dark:text-violet-300 uppercase">
                      <Building2 className="w-3.5 h-3.5" /> Agency Office
                    </div>
                    <div className="text-sm font-extrabold tabular-nums text-violet-800 dark:text-violet-200 mt-1">
                      {formatEur(ledger.agencyOfficeExcursionRevenue)}
                    </div>
                    <div className="text-[10px] text-violet-700/80 dark:text-violet-400/80 mt-0.5">
                      Pre-Paid · Excluded
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-amber-50/80 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-900/60">
                    <div className="flex items-center gap-1.5 text-[10px] font-bold text-amber-700 dark:text-amber-300 uppercase">
                      <Coins className="w-3.5 h-3.5" /> Guide Commission
                    </div>
                    <div className="text-sm font-extrabold tabular-nums text-amber-800 dark:text-amber-200 mt-1">
                      {formatEur(ledger.guideCommissionsPayable)}
                    </div>
                    <div className="text-[10px] text-amber-700/80 dark:text-amber-400/80 mt-0.5">
                      Payable to Guide
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-indigo-50/90 dark:bg-indigo-950/40 border border-indigo-200 dark:border-indigo-800 col-span-2 md:col-span-1">
                    <div className="flex items-center gap-1.5 text-[10px] font-bold text-indigo-700 dark:text-indigo-300 uppercase">
                      <Receipt className="w-3.5 h-3.5" /> Net Cash Handover
                    </div>
                    <div
                      data-testid="ledger-net-cash-handover"
                      className="text-sm font-extrabold tabular-nums text-indigo-900 dark:text-indigo-200 mt-1"
                    >
                      {formatEur(ledger.netCashHandover)}
                    </div>
                    <div className="text-[10px] text-indigo-700/80 dark:text-indigo-400/80 mt-0.5">
                      POHODA PPD Envelope
                    </div>
                  </div>
                </div>

                {showPpdDetails && effectivePpd && (
                  <div
                    data-testid="pohoda-ppd-preview-drawer"
                    className="p-3.5 rounded-xl bg-white dark:bg-slate-900 border border-indigo-200 dark:border-indigo-800/80 text-xs space-y-2"
                  >
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-bold text-indigo-700 dark:text-cyan-400">
                          {effectivePpd.voucherType}
                        </span>
                        {effectivePpd.syncTransportMode && (
                          <span className="px-2 py-0.5 rounded-md bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border border-slate-200 dark:border-slate-700 text-[10px] font-semibold">
                            Transport: {effectivePpd.syncTransportMode}
                          </span>
                        )}
                      </div>
                      <span className="px-2 py-0.5 rounded-md bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border border-emerald-200 dark:border-emerald-800 font-bold tabular-nums">
                        PPD Cash Amount: {formatEur(effectivePpd.cashExcursionRevenue)} · Net Handover: {formatEur(effectivePpd.netCashHandover)}
                      </span>
                    </div>
                    <p className="text-[11px] text-slate-600 dark:text-slate-400">
                      {effectivePpd.complianceNote}
                    </p>
                    {effectivePpd.xmlPreview && (
                      <pre className="p-3 rounded-lg bg-slate-900 text-emerald-300 text-[11px] font-mono overflow-x-auto max-h-48">
                        {effectivePpd.xmlPreview}
                      </pre>
                    )}
                  </div>
                )}
              </div>
            </>
          ) : null}

          {/* 3. Cashflow Milestones Schedule (useGenericCrud + DataTable + Fix #82 sanitizeNumericInput) */}
          <div className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <h4 className="text-xs font-bold text-slate-800 dark:text-slate-100 uppercase tracking-wider">
                  Cashflow Milestones ({milestones.length})
                </h4>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border border-emerald-200 dark:border-emerald-800 tabular-nums">
                  Inflow: {formatEur(milestoneSummary.inflow)}
                </span>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-rose-50 dark:bg-rose-950/60 text-rose-700 dark:text-rose-300 border border-rose-200 dark:border-rose-800 tabular-nums">
                  Outflow: {formatEur(milestoneSummary.outflow)}
                </span>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 border border-slate-200 dark:border-slate-700 tabular-nums">
                  Net: {formatEur(milestoneSummary.net)}
                </span>
              </div>

              {canMutate && (
                <button
                  type="button"
                  data-testid="toggle-add-milestone-btn"
                  onClick={() => setShowAddMilestone((prev) => !prev)}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-blue-600 hover:bg-blue-700 text-white shadow-2xs transition-colors cursor-pointer"
                >
                  <Plus className="w-3.5 h-3.5" />
                  {showAddMilestone ? 'Cancel' : 'Add Milestone'}
                </button>
              )}
            </div>

            {showAddMilestone && canMutate && (
              <form
                onSubmit={handleAddMilestone}
                data-testid="add-milestone-form"
                className="p-4 rounded-xl bg-slate-50 dark:bg-slate-800/60 border border-slate-200 dark:border-slate-700 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-6 gap-3 items-end"
              >
                <div>
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">
                    Direction
                  </label>
                  <select
                    data-testid="milestone-direction-select"
                    value={msDirection}
                    onChange={(e) => setMsDirection(e.target.value as 'Inflow' | 'Outflow')}
                    className="w-full px-2.5 py-1.5 text-xs rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100"
                  >
                    <option value="Inflow">Inflow (AR)</option>
                    <option value="Outflow">Outflow (AP)</option>
                  </select>
                </div>

                <div className="lg:col-span-2">
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">
                    Milestone Title *
                  </label>
                  <input
                    type="text"
                    required
                    data-testid="milestone-title-input"
                    placeholder="e.g. Agency 50% Deposit or Hotel Prepayment"
                    value={msTitle}
                    onChange={(e) => setMsTitle(e.target.value)}
                    className="w-full px-2.5 py-1.5 text-xs rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100"
                  />
                </div>

                <div>
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">
                    Counterparty
                  </label>
                  <input
                    type="text"
                    data-testid="milestone-counterparty-input"
                    placeholder="Client / Supplier"
                    value={msCounterparty}
                    onChange={(e) => setMsCounterparty(e.target.value)}
                    className="w-full px-2.5 py-1.5 text-xs rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100"
                  />
                </div>

                <div>
                  <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">
                    Amount (€) *
                  </label>
                  <input
                    type="text"
                    inputMode="decimal"
                    required
                    data-testid="milestone-amount-input"
                    placeholder="0.00"
                    value={msAmountRaw}
                    onChange={(e) => setMsAmountRaw(sanitizeNumericInput(e.target.value, true))}
                    className="w-full px-2.5 py-1.5 text-xs rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 tabular-nums"
                  />
                </div>

                <div className="flex items-end gap-2">
                  <div className="flex-1">
                    <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">
                      Due Date *
                    </label>
                    <input
                      type="date"
                      required
                      data-testid="milestone-due-date-input"
                      value={msDueDate}
                      onChange={(e) => setMsDueDate(e.target.value)}
                      className="w-full px-2 py-1.5 text-xs rounded-lg bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100"
                    />
                  </div>
                  <button
                    type="submit"
                    data-testid="milestone-submit-btn"
                    disabled={milestonesSaving}
                    className="px-3 py-1.5 rounded-lg text-xs font-bold bg-emerald-600 hover:bg-emerald-700 text-white shadow-2xs transition-colors cursor-pointer disabled:opacity-50 shrink-0"
                  >
                    {milestonesSaving ? 'Saving...' : 'Save'}
                  </button>
                </div>
              </form>
            )}

            {milestonesError && (
              <div className="px-3 py-2 rounded-lg bg-amber-50 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-800 text-xs text-amber-700 dark:text-amber-300">
                {milestonesError}
              </div>
            )}

            <TourCashMiniTimeline
              milestones={cashFlowP1Enabled ? milestones : []}
              arrivalDate={arrivalDate}
            />

            <DataTable<CashflowMilestoneDto>
              testId="cashflow-milestones-table"
              data={milestones}
              columns={milestoneColumns}
              loading={milestonesLoading}
              compact={true}
              searchPlaceholder="Search milestones by title, counterparty, status..."
              exportFileName={`tour_${tourCode || tourId}_cashflow_milestones`}
              emptyTitle="No cashflow milestones scheduled yet"
              emptyDescription="Add client deposit inflows or hotel/supplier prepayment outflows to track tour liquidity."
            />
          </div>
        </div>
      )}

      {planModalDir && (
        <PaymentPlanGeneratorModal
          isOpen={Boolean(planModalDir)}
          onClose={() => setPlanModalDir(null)}
          tourId={tourId}
          defaultDirection={planModalDir}
          contractedRevenue={ledger?.contractedPackageRevenue || 0}
          onGenerated={() => {
            void fetchLedger();
            void fetchCashflowSummary();
            void refreshMilestones();
          }}
        />
      )}

      <MilestoneSettlementDrawer
        isOpen={Boolean(settlementMilestone)}
        onClose={() => setSettlementMilestone(null)}
        milestone={settlementMilestone}
        projectId={projectId}
        tourId={tourId}
        umbrellaDeposits={umbrellaDeposits}
        onSettled={() => {
          void fetchLedger();
          void fetchCashflowSummary();
          void refreshMilestones();
        }}
      />
    </div>
  );
}
