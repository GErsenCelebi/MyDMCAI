"use client";

import React, { useState, useEffect, useMemo, useRef } from 'react';
import { 
  Compass, 
  Search, 
  Check, 
  X, 
  Sparkles, 
  DollarSign, 
  Users, 
  CheckCircle2, 
  RefreshCw, 
  FileText, 
  Calendar,
  Layers,
  ChevronDown,
  ChevronUp,
  Tag,
  Package,
  AlertTriangle,
  Upload,
  ShieldCheck,
  Info,
  Banknote,
  CreditCard,
  Building2,
  Filter
} from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';

const API = getApiUrl();

export interface ExcursionItem {
  id: number;
  name: string;
  code: string;
  type: string;
  price: number;
  salePrice: number;
  isSelected?: boolean;
  soldCount?: number;
}

export interface TourPackageComponent {
  id?: number;
  excursionId: number;
  excursionName?: string;
  dayNumber?: number | null;
  displayOrder?: number;
}

export interface TourPackageItem {
  id: number;
  name: string;
  code: string;
  salePrice: number;
  currency?: string;
  destination?: string;
  itemCount: number;
  items?: TourPackageComponent[];
  isSelected?: boolean;
  soldCount?: number;
}

export interface PassengerItem {
  id: number;
  name: string;
  firstName?: string;
  lastName?: string;
  room: string;
  roomNumber?: number;
  roomType?: string;
  paxType?: string;
  isChild?: boolean;
  isInfant?: boolean;
}

export const getPassengerExcursionPrice = (basePrice: number, pax?: PassengerItem): number => {
  if (!pax) return basePrice;
  const pType = (pax.paxType || '').toLowerCase();
  if (pax.isInfant || pType.includes('infant') || pType.includes('bebek') || pType === 'inf') {
    return 0;
  }
  if (pax.isChild || pType.includes('child') || pType.includes('chd') || pType.includes('çocuk') || pType.includes('cocuk')) {
    return Math.round((basePrice * 0.5) * 100) / 100;
  }
  return basePrice;
};

interface SaleRecord {
  passengerId: number;
  excursionId?: number | null;
  excursionPackageId?: number | null;
  unitPrice: number;
  isCustomPrice?: boolean;
  paymentMethod: string;
}

interface ReconciliationInfo {
  mode: 'ManualServicesOnly' | 'Synced' | 'OutOfSync' | 'Empty' | string;
  isInSync: boolean;
  isMatrixConsistent: boolean;
  servicesRevenueTotal: number;
  servicesCostTotal: number;
  servicesExcursionCount: number;
  salesLedgerTotal: number;
  horizontalTotal: number;
  verticalTotal: number;
  variance: number;
  serviceExcursionIds: number[];
}

interface GuideExcursionSalesPortalProps {
  tourId: number | string;
  projectId?: number | string;
  tour?: any;
  isStandaloneMobile?: boolean;
  onSettled?: () => void;
}

export default function GuideExcursionSalesPortal({
  tourId,
  projectId,
  tour: initialTour,
  isStandaloneMobile = false,
  onSettled
}: GuideExcursionSalesPortalProps) {
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [tourData, setTourData] = useState<any>(null);
  
  // All excursions from catalog
  const [allExcursions, setAllExcursions] = useState<ExcursionItem[]>([]);
  // IDs of excursions currently selected to appear in the matrix columns
  const [selectedExcursionIds, setSelectedExcursionIds] = useState<number[]>([]);
  const [isExcursionSelectorOpen, setIsExcursionSelectorOpen] = useState(false);
  const [excursionSearchQuery, setExcursionSearchQuery] = useState('');

  // Tour Packages from catalog
  const [allPackages, setAllPackages] = useState<TourPackageItem[]>([]);
  const [selectedPackageIds, setSelectedPackageIds] = useState<number[]>([]);
  const [savingCatalogScope, setSavingCatalogScope] = useState(false);
  const selectedExcIdsRef = useRef<number[]>([]);
  const selectedPkgIdsRef = useRef<number[]>([]);
  const catalogSaveSeqRef = useRef(0);

  // Passengers
  const [passengers, setPassengers] = useState<PassengerItem[]>([]);
  const [paxSearch, setPaxSearch] = useState('');

  // Sales maps:
  // Standalone: `${passengerId}-${excursionId}` -> { unitPrice, paymentMethod, isCustomPrice }
  const [salesMap, setSalesMap] = useState<Record<string, { unitPrice: number; paymentMethod: string; isCustomPrice?: boolean }>>({});
  // Tour Packs: `${passengerId}-pkg-${packageId}` -> { unitPrice, paymentMethod, isCustomPrice }
  const [packageSalesMap, setPackageSalesMap] = useState<Record<string, { unitPrice: number; paymentMethod: string; isCustomPrice?: boolean }>>({});

  // Global & Passenger payment methods
  const [globalPaymentMode, setGlobalPaymentMode] = useState<string>('All');
  const [paxPayments, setPaxPayments] = useState<Record<number, string>>({});

  // Reconciliation & Guardrails
  const [reconciliation, setReconciliation] = useState<ReconciliationInfo | null>(null);
  const [showConfirmModal, setShowConfirmModal] = useState(false);
  const [uploadingExcel, setUploadingExcel] = useState(false);
  const excelUploadRef = useRef<HTMLInputElement>(null);

  // Settlement status
  const [isSettled, setIsSettled] = useState(false);
  const [settledAt, setSettledAt] = useState<string | null>(null);
  const [settledBy, setSettledBy] = useState<string | null>(null);
  const [voucherNumber, setVoucherNumber] = useState<string | null>(null);
  const [showToast, setShowToast] = useState(false);
  const [toastMessage, setToastMessage] = useState('');

  // Mobile Docked Financial Summary Drawer (Issues #86-#88)
  const [mobileSummaryExpanded, setMobileSummaryExpanded] = useState(false);

  // Sprint M12B (#86): Operating Days Ribbon, Day-Slot Matcher & Clash Guard
  const [operatingDays, setOperatingDays] = useState<any[]>([]);
  const [schedules, setSchedules] = useState<any[]>([]);
  const [isItineraryScoped, setIsItineraryScoped] = useState(false);
  const [slotClashBanner, setSlotClashBanner] = useState<string | null>(null);
  const [schedulingExcId, setSchedulingExcId] = useState<number | null>(null);

  const handleScheduleExcursionSlot = async (exc: ExcursionItem, dayNumber: number) => {
    setSlotClashBanner(null);
    setSchedulingExcId(exc.id);
    try {
      const slotType = (exc as any).timeSlotType || 'DayTrip';
      const res = await fetch(`${API}/tours/${tourId}/excursion-sales/schedule`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({
          dayNumber,
          timeSlotType: slotType,
          excursionId: exc.id,
          excursionName: exc.name
        })
      });
      const body = await res.json().catch(() => ({}));
      if (res.status === 409) {
        setSlotClashBanner(body.error || `Day ${dayNumber} already has a ${slotType} scheduled.`);
        return;
      }
      if (!res.ok) {
        setSlotClashBanner(body.error || `Failed to schedule excursion (HTTP ${res.status}).`);
        return;
      }
      setOperatingDays(Array.isArray(body.operatingDays) ? body.operatingDays : []);
      setSchedules(Array.isArray(body.schedules) ? body.schedules : []);
      setIsItineraryScoped(Array.isArray(body.schedules) && body.schedules.length > 0);
      setToastMessage(`Scheduled '${exc.name}' on Day ${dayNumber} (${slotType}).`);
      window.dispatchEvent(new CustomEvent('uno-erp-data-updated', { detail: { entity: 'excursion-sales', tourId } }));
    } finally {
      setSchedulingExcId(null);
    }
  };

  // Fetch data
  const fetchData = async () => {
    try {
      setLoading(true);
      const res = await fetch(`${API}/tours/${tourId}/excursion-sales`, {
        headers: getAuthHeaders()
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data = await res.json();
      setTourData(data);
      setReconciliation(data.reconciliation || null);
      setOperatingDays(Array.isArray(data.operatingDays) ? data.operatingDays : []);
      setSchedules(Array.isArray(data.schedules) ? data.schedules : []);
      setIsItineraryScoped(Boolean(data.isItineraryScoped));

      const excList: ExcursionItem[] = data.excursions || [];
      setAllExcursions(excList);

      const pkgList: TourPackageItem[] = data.packages || [];
      setAllPackages(pkgList);

      const hasCustomCatalogSelection = !!data.hasCustomCatalogSelection;

      const nextPkgIds: number[] = Array.isArray(data.selectedPackageIds)
        ? data.selectedPackageIds
        : hasCustomCatalogSelection
          ? pkgList.filter(p => p.isSelected).map(p => p.id)
          : pkgList.map(p => p.id);

      let nextExcIds: number[] = Array.isArray(data.selectedExcursionIds)
        ? data.selectedExcursionIds
        : excList
            .filter(e => e.isSelected || (!hasCustomCatalogSelection && e.soldCount && e.soldCount > 0))
            .map(e => e.id);

      if (!hasCustomCatalogSelection && nextExcIds.length === 0 && excList.length > 0) {
        nextExcIds = excList.slice(0, 4).map(e => e.id);
      }

      selectedPkgIdsRef.current = nextPkgIds;
      selectedExcIdsRef.current = nextExcIds;
      setSelectedPackageIds(nextPkgIds);
      setSelectedExcursionIds(nextExcIds);

      setPassengers(data.passengers || []);

      const newSalesMap: Record<string, { unitPrice: number; paymentMethod: string; isCustomPrice?: boolean }> = {};
      const newPackageSalesMap: Record<string, { unitPrice: number; paymentMethod: string; isCustomPrice?: boolean }> = {};
      const newPaxPayments: Record<number, string> = {};
      const paxLookup = new Map<number, PassengerItem>((data.passengers || []).map((p: any) => [p.id, p]));
      const excLookup = new Map<number, ExcursionItem>(excList.map(e => [e.id, e]));
      const pkgLookup = new Map<number, TourPackageItem>(pkgList.map(p => [p.id, p]));

      (data.sales || []).forEach((s: any) => {
        const pax = paxLookup.get(s.passengerId);
        const hasStoredPrice = s.unitPrice !== undefined && s.unitPrice !== null;

        if (s.excursionPackageId) {
          const pKey = `${s.passengerId}-pkg-${s.excursionPackageId}`;
          const pkg = pkgLookup.get(s.excursionPackageId);
          const basePrice = pkg ? pkg.salePrice : (s.unitPrice ?? 0);
          const finalPrice = hasStoredPrice
            ? Number(s.unitPrice)
            : getPassengerExcursionPrice(basePrice, pax);
          newPackageSalesMap[pKey] = {
            unitPrice: finalPrice,
            isCustomPrice: !!s.isCustomPrice,
            paymentMethod: s.paymentMethod || 'Cash EUR'
          };
        } else if (s.excursionId) {
          const key = `${s.passengerId}-${s.excursionId}`;
          const exc = excLookup.get(s.excursionId);
          const basePrice = exc ? (exc.salePrice || exc.price || 35.0) : (s.unitPrice ?? 0);
          const finalPrice = hasStoredPrice
            ? Number(s.unitPrice)
            : getPassengerExcursionPrice(basePrice, pax);
          newSalesMap[key] = {
            unitPrice: finalPrice,
            isCustomPrice: !!s.isCustomPrice,
            paymentMethod: s.paymentMethod || 'Cash EUR'
          };
        }

        if (!newPaxPayments[s.passengerId]) {
          newPaxPayments[s.passengerId] = s.paymentMethod || 'Cash EUR';
        }
      });

      // Preserve 'All' payment mode by default on initial load
      if (data.sales && data.sales.length > 0 && data.sales[0].paymentMethod) {
        // Kept as 'All' unless user explicitly chooses a specific payment method filter
      }

      (data.passengers || []).forEach((p: any) => {
        if (!newPaxPayments[p.id]) {
          newPaxPayments[p.id] = 'Cash EUR';
        }
      });

      setSalesMap(newSalesMap);
      setPackageSalesMap(newPackageSalesMap);
      setPaxPayments(newPaxPayments);
      setIsSettled(!!data.isSettled);
      setSettledAt(data.settledAt || null);
      setSettledBy(data.settledBy || null);
    } catch (err) {
      console.error('Failed to load excursion sales data:', err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (tourId) {
      fetchData();
    }
  }, [tourId]);

  useEffect(() => {
    const onExternalUpdate = () => {
      if (tourId) fetchData();
    };
    window.addEventListener('uno-erp-data-updated', onExternalUpdate);
    return () => window.removeEventListener('uno-erp-data-updated', onExternalUpdate);
  }, [tourId]);

  const handlePortalSalesExcelUpload = async (file: File) => {
    const targetCode = tourData?.tourCode || initialTour?.tourCode;
    if (!targetCode) {
      alert('Tour code not loaded yet. Please wait and try again.');
      return;
    }
    setUploadingExcel(true);
    try {
      const formData = new FormData();
      formData.append('salesFile', file);
      formData.append('targetTourCode', targetCode);

      const res = await fetch(`${API}/tourimport/import`, {
        method: 'POST',
        headers: getAuthHeaders(),
        body: formData
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        alert(`Sales Excel import failed: ${data.error || data.message || `HTTP ${res.status}`}`);
        return;
      }

      const warnings: string[] = data.reconciliationWarnings || data.ReconciliationWarnings || [];
      const salesCount = data.excursionSalesCount ?? data.ExcursionSalesCount ?? 0;
      const horiz = data.horizontalTotal ?? data.HorizontalTotal ?? 0;
      const vert = data.verticalTotal ?? data.VerticalTotal ?? 0;
      const childAdj = data.childDiscountAdjustmentsCount ?? data.ChildDiscountAdjustmentsCount ?? 0;

      setToastMessage(
        `Imported ${salesCount} passenger tickets (Horizontal €${Number(horiz).toFixed(2)} === Vertical €${Number(vert).toFixed(2)} ✓${childAdj > 0 ? ` • ${childAdj} child 50% adjusted` : ''}). Services synced automatically.`
      );
      setShowToast(true);
      setTimeout(() => setShowToast(false), 9000);

      if (warnings.length > 0) {
        alert(`Excel Import Completed with Reconciliation Notes:\n\n• ${warnings.join('\n• ')}`);
      }

      await fetchData();
      if (onSettled) onSettled();
      window.dispatchEvent(new CustomEvent('uno-erp-data-updated', { detail: { entity: 'excursion-sales', tourId } }));
    } catch (err: any) {
      alert(`Failed to upload Sales Excel: ${err?.message || 'Network error'}`);
    } finally {
      setUploadingExcel(false);
      if (excelUploadRef.current) excelUploadRef.current.value = '';
    }
  };

  // Excursions currently displayed in the matrix
  const activeExcursions = useMemo(() => {
    return allExcursions.filter(e => selectedExcursionIds.includes(e.id));
  }, [allExcursions, selectedExcursionIds]);

  // Packages currently displayed in the matrix
  const activePackages = useMemo(() => {
    return allPackages.filter(p => selectedPackageIds.includes(p.id));
  }, [allPackages, selectedPackageIds]);

  // Filtered excursions inside selector drawer
  const filteredCatalogExcursions = useMemo(() => {
    if (!excursionSearchQuery.trim()) return allExcursions;
    const q = excursionSearchQuery.toLowerCase();
    return allExcursions.filter(e => 
      e.name.toLowerCase().includes(q) || 
      (e.code && e.code.toLowerCase().includes(q)) ||
      (e.type && e.type.toLowerCase().includes(q))
    );
  }, [allExcursions, excursionSearchQuery]);

  // Filtered Tour Packs inside selector drawer
  const filteredCatalogPackages = useMemo(() => {
    if (!excursionSearchQuery.trim()) return allPackages;
    const q = excursionSearchQuery.toLowerCase();
    return allPackages.filter(p =>
      p.name.toLowerCase().includes(q) ||
      (p.code && p.code.toLowerCase().includes(q)) ||
      (p.destination && p.destination.toLowerCase().includes(q))
    );
  }, [allPackages, excursionSearchQuery]);

  // Persist catalog selection immediately to SQL Server so deselections survive reload
  const persistCatalogSelection = async (nextExcIds: number[], nextPkgIds: number[]) => {
    if (tourData?.accountingClosed) {
      setToastMessage('Accounting is closed for this tour. Catalog selection is locked.');
      setShowToast(true);
      setTimeout(() => setShowToast(false), 5000);
      return;
    }

    const cleanExcIds = Array.from(new Set(nextExcIds.filter(id => id > 0)));
    const cleanPkgIds = Array.from(new Set(nextPkgIds.filter(id => id > 0)));
    const prevExcIds = selectedExcIdsRef.current;
    const prevPkgIds = selectedPkgIdsRef.current;

    selectedExcIdsRef.current = cleanExcIds;
    selectedPkgIdsRef.current = cleanPkgIds;
    setSelectedExcursionIds(cleanExcIds);
    setSelectedPackageIds(cleanPkgIds);

    const seq = ++catalogSaveSeqRef.current;
    setSavingCatalogScope(true);
    try {
      const res = await fetch(`${API}/tours/${tourId}/excursion-sales/catalog-selection`, {
        method: 'PUT',
        headers: {
          'Content-Type': 'application/json',
          ...getAuthHeaders()
        },
        body: JSON.stringify({
          selectedExcursionIds: cleanExcIds,
          selectedPackageIds: cleanPkgIds
        })
      });

      if (!res.ok) {
        const errData = await res.json().catch(() => ({}));
        throw new Error(errData.error || `HTTP ${res.status}`);
      }
    } catch (err: any) {
      console.error('Failed to persist catalog selection:', err);
      if (seq === catalogSaveSeqRef.current) {
        selectedExcIdsRef.current = prevExcIds;
        selectedPkgIdsRef.current = prevPkgIds;
        setSelectedExcursionIds(prevExcIds);
        setSelectedPackageIds(prevPkgIds);
      }
      setToastMessage(`Failed to save catalog selection: ${err?.message || 'Network error'}`);
      setShowToast(true);
      setTimeout(() => setShowToast(false), 6000);
    } finally {
      if (seq === catalogSaveSeqRef.current) {
        setSavingCatalogScope(false);
      }
    }
  };

  // Toggle an excursion in/out of the matrix
  const toggleExcursionSelection = (excursionId: number) => {
    const currentExc = selectedExcIdsRef.current;
    const nextExc = currentExc.includes(excursionId)
      ? currentExc.filter(id => id !== excursionId)
      : [...currentExc, excursionId];
    void persistCatalogSelection(nextExc, selectedPkgIdsRef.current);
  };

  // Toggle a package in/out of the matrix
  const togglePackageSelection = (pkgId: number) => {
    const currentPkg = selectedPkgIdsRef.current;
    const nextPkg = currentPkg.includes(pkgId)
      ? currentPkg.filter(id => id !== pkgId)
      : [...currentPkg, pkgId];
    void persistCatalogSelection(selectedExcIdsRef.current, nextPkg);
  };

  const selectTop4Excursions = () => {
    const top4 = allExcursions.filter(e => 
      e.code === 'BDP-Boat' || e.code === 'PRG-KV' || e.code === 'VN-Hallst' || e.code === 'PRG-Folk' ||
      e.name.toLowerCase().includes('danube') || e.name.toLowerCase().includes('karlovy') ||
      e.name.toLowerCase().includes('hallstatt') || e.name.toLowerCase().includes('folklore')
    ).map(e => e.id);

    const nextExc = top4.length > 0 ? top4 : allExcursions.slice(0, 4).map(e => e.id);
    void persistCatalogSelection(nextExc, selectedPkgIdsRef.current);
  };

  const selectAllExcursions = () => {
    void persistCatalogSelection(allExcursions.map(e => e.id), selectedPkgIdsRef.current);
  };

  const clearSelectedExcursions = () => {
    void persistCatalogSelection([], []);
  };

  // Toggle sale for a specific passenger & standalone excursion
  const toggleSale = (pax: PassengerItem, excId: number, basePrice: number) => {
    const key = `${pax.id}-${excId}`;
    setSalesMap(prev => {
      const next = { ...prev };
      const currentSale = next[key];
      const targetMethod = globalPaymentMode === 'All' 
        ? (paxPayments[pax.id] || 'Cash EUR') 
        : globalPaymentMode;

      if (currentSale) {
        if (globalPaymentMode !== 'All' && currentSale.paymentMethod !== globalPaymentMode) {
          // Switch payment method to current mode if clicked
          next[key] = {
            ...currentSale,
            paymentMethod: globalPaymentMode
          };
        } else {
          // Toggle off
          delete next[key];
        }
      } else {
        const price = getPassengerExcursionPrice(basePrice, pax);
        next[key] = {
          unitPrice: price,
          paymentMethod: targetMethod
        };
      }
      return next;
    });
  };

  // Toggle sale for a specific passenger & Tour Pack
  const togglePackageSale = (pax: PassengerItem, pkg: TourPackageItem) => {
    const pKey = `${pax.id}-pkg-${pkg.id}`;
    setPackageSalesMap(prev => {
      const next = { ...prev };
      const currentSale = next[pKey];
      const targetMethod = globalPaymentMode === 'All' 
        ? (paxPayments[pax.id] || 'Cash EUR') 
        : globalPaymentMode;

      if (currentSale) {
        if (globalPaymentMode !== 'All' && currentSale.paymentMethod !== globalPaymentMode) {
          next[pKey] = {
            ...currentSale,
            paymentMethod: globalPaymentMode
          };
        } else {
          delete next[pKey];
        }
      } else {
        const price = getPassengerExcursionPrice(pkg.salePrice, pax);
        next[pKey] = {
          unitPrice: price,
          paymentMethod: targetMethod
        };
      }
      return next;
    });
  };

  // Check if an excursion is covered by any tour pack purchased by this passenger
  const getCoveringPackage = (paxId: number, excId: number): TourPackageItem | null => {
    for (const pkg of activePackages) {
      const pKey = `${paxId}-pkg-${pkg.id}`;
      if (packageSalesMap[pKey] && pkg.items) {
        if (pkg.items.some(it => it.excursionId === excId)) {
          return pkg;
        }
      }
    }
    return null;
  };

  // Change payment mode filter across the view (Non-destructive: keeps payments marked for each method)
  const handlePaymentModeChange = (mode: string) => {
    setGlobalPaymentMode(mode);
  };

  // Change individual passenger's payment method and update their existing sales
  const handlePassengerPaymentMethodChange = (paxId: number, method: string) => {
    setPaxPayments(prev => ({ ...prev, [paxId]: method }));
    setSalesMap(prev => {
      const next = { ...prev };
      let changed = false;
      Object.keys(next).forEach(k => {
        if (k.startsWith(`${paxId}-`)) {
          next[k] = { ...next[k], paymentMethod: method };
          changed = true;
        }
      });
      return changed ? next : prev;
    });
    setPackageSalesMap(prev => {
      const next = { ...prev };
      let changed = false;
      Object.keys(next).forEach(k => {
        if (k.startsWith(`${paxId}-pkg-`)) {
          next[k] = { ...next[k], paymentMethod: method };
          changed = true;
        }
      });
      return changed ? next : prev;
    });
  };

  // Quick select all active excursions for all passengers
  const quickSelectAll = (sold: boolean) => {
    setSalesMap(prev => {
      const next = { ...prev };
      passengers.forEach(p => {
        const targetMethod = globalPaymentMode === 'All' 
          ? (paxPayments[p.id] || 'Cash EUR') 
          : globalPaymentMode;

        activeExcursions.forEach(exc => {
          const key = `${p.id}-${exc.id}`;
          if (sold) {
            const basePrice = exc.salePrice || exc.price || 35.0;
            const unitPrice = getPassengerExcursionPrice(basePrice, p);
            next[key] = {
              unitPrice: unitPrice,
              paymentMethod: targetMethod
            };
          } else {
            if (globalPaymentMode !== 'All') {
              if (next[key] && next[key].paymentMethod === globalPaymentMode) {
                delete next[key];
              }
            } else {
              delete next[key];
            }
          }
        });
      });
      return next;
    });
    if (!sold) {
      if (globalPaymentMode === 'All') {
        setPackageSalesMap({});
      } else {
        setPackageSalesMap(prev => {
          const next = { ...prev };
          Object.keys(next).forEach(k => {
            if (next[k].paymentMethod === globalPaymentMode) {
              delete next[k];
            }
          });
          return next;
        });
      }
    }
  };

  // Calculate multi-method payment breakdown with distinct Revenue and Cash calculations
  const paymentBreakdown = useMemo(() => {
    const methods = ['Cash EUR', 'Credit Card', 'Agency Office'];
    const breakdown: Record<string, {
      tickets: number;
      packageTickets: number;
      adults: number;
      children: number;
      infants: number;
      grossRevenue: number;
      guideCommission: number;
      netCash: number;
    }> = {};

    methods.forEach(m => {
      breakdown[m] = { tickets: 0, packageTickets: 0, adults: 0, children: 0, infants: 0, grossRevenue: 0, guideCommission: 0, netCash: 0 };
    });

    const commRate = (tourData?.guideCommissionRate || 10.0) / 100;

    passengers.forEach(p => {
      const pType = (p.paxType || '').toLowerCase();
      const isInf = p.isInfant || pType.includes('infant') || pType.includes('bebek') || pType === 'inf';
      const isChd = p.isChild || pType.includes('child') || pType.includes('chd') || pType.includes('çocuk') || pType.includes('cocuk');

      // Standalone excursions
      activeExcursions.forEach(exc => {
        const key = `${p.id}-${exc.id}`;
        const sale = salesMap[key];
        if (sale) {
          const method = sale.paymentMethod || 'Cash EUR';
          if (!breakdown[method]) {
            breakdown[method] = { tickets: 0, packageTickets: 0, adults: 0, children: 0, infants: 0, grossRevenue: 0, guideCommission: 0, netCash: 0 };
          }
          breakdown[method].tickets += 1;
          breakdown[method].grossRevenue += sale.unitPrice;
          if (isInf) breakdown[method].infants += 1;
          else if (isChd) breakdown[method].children += 1;
          else breakdown[method].adults += 1;
        }
      });

      // Tour Packs
      activePackages.forEach(pkg => {
        const pKey = `${p.id}-pkg-${pkg.id}`;
        const sale = packageSalesMap[pKey];
        if (sale) {
          const method = sale.paymentMethod || 'Cash EUR';
          if (!breakdown[method]) {
            breakdown[method] = { tickets: 0, packageTickets: 0, adults: 0, children: 0, infants: 0, grossRevenue: 0, guideCommission: 0, netCash: 0 };
          }
          breakdown[method].tickets += 1;
          breakdown[method].packageTickets += 1;
          breakdown[method].grossRevenue += sale.unitPrice;
          if (isInf) breakdown[method].infants += 1;
          else if (isChd) breakdown[method].children += 1;
          else breakdown[method].adults += 1;
        }
      });
    });

    // Calculate commission and net cash per method
    methods.forEach(m => {
      const b = breakdown[m];
      b.grossRevenue = Math.round(b.grossRevenue * 100) / 100;
      b.guideCommission = Math.round(b.grossRevenue * commRate * 100) / 100;
      // Cash EUR represents physical envelope cash to office after commission
      // Credit Card POS and Agency Office pre-paid are non-cash revenue (physical cash = 0)
      if (m === 'Cash EUR') {
        b.netCash = Math.round((b.grossRevenue - b.guideCommission) * 100) / 100;
      } else {
        b.netCash = 0;
      }
    });

    const totalGross = Object.values(breakdown).reduce((sum, b) => sum + b.grossRevenue, 0);
    const totalTickets = Object.values(breakdown).reduce((sum, b) => sum + b.tickets, 0);
    const totalPackageTickets = Object.values(breakdown).reduce((sum, b) => sum + b.packageTickets, 0);
    const totalAdults = Object.values(breakdown).reduce((sum, b) => sum + b.adults, 0);
    const totalChildren = Object.values(breakdown).reduce((sum, b) => sum + b.children, 0);
    const totalInfants = Object.values(breakdown).reduce((sum, b) => sum + b.infants, 0);
    const totalComm = Math.round(totalGross * commRate * 100) / 100;
    const physicalCashGross = breakdown['Cash EUR']?.grossRevenue || 0;
    const physicalCashNet = breakdown['Cash EUR']?.netCash || 0;
    const nonCashRevenue = Math.round(((breakdown['Credit Card']?.grossRevenue || 0) + (breakdown['Agency Office']?.grossRevenue || 0)) * 100) / 100;

    return {
      byMethod: breakdown,
      totalGross: Math.round(totalGross * 100) / 100,
      totalTickets,
      totalPackageTickets,
      totalAdults,
      totalChildren,
      totalInfants,
      totalCommission: totalComm,
      physicalCashGross,
      physicalCashNet,
      nonCashRevenue
    };
  }, [passengers, activeExcursions, activePackages, salesMap, packageSalesMap, tourData]);

  // Active view totals (isolated strictly to active payment method when not 'All')
  const isFilteredMode = globalPaymentMode !== 'All';
  const activeMethodStats = paymentBreakdown.byMethod[globalPaymentMode] || {
    tickets: 0,
    packageTickets: 0,
    adults: 0,
    children: 0,
    infants: 0,
    grossRevenue: 0,
    guideCommission: 0,
    netCash: 0
  };

  const totalTickets = isFilteredMode ? activeMethodStats.tickets : paymentBreakdown.totalTickets;
  const packageTicketsCount = isFilteredMode ? activeMethodStats.packageTickets : paymentBreakdown.totalPackageTickets;
  const adultTickets = isFilteredMode ? activeMethodStats.adults : paymentBreakdown.totalAdults;
  const childTickets = isFilteredMode ? activeMethodStats.children : paymentBreakdown.totalChildren;
  const infantTickets = isFilteredMode ? activeMethodStats.infants : paymentBreakdown.totalInfants;
  const grossRevenue = isFilteredMode ? activeMethodStats.grossRevenue : paymentBreakdown.totalGross;
  const guideCommission = isFilteredMode ? activeMethodStats.guideCommission : paymentBreakdown.totalCommission;
  const netCompanyAmount = isFilteredMode ? activeMethodStats.netCash : paymentBreakdown.physicalCashNet;

  // Compute exact Vertical Column Summaries + Horizontal Row Sum verification (strictly filtered by active mode)
  const { verticalPkgTotals, verticalExcTotals, horizontalTotalSum, verticalTotalSum, hiddenSalesCount } = useMemo(() => {
    const pkgMap: Record<number, { qty: number; total: number }> = {};
    const excMap: Record<number, { qty: number; total: number }> = {};
    let hSum = 0;

    activePackages.forEach(pkg => { pkgMap[pkg.id] = { qty: 0, total: 0 }; });
    activeExcursions.forEach(exc => { excMap[exc.id] = { qty: 0, total: 0 }; });

    passengers.forEach(p => {
      activePackages.forEach(pkg => {
        const sale = packageSalesMap[`${p.id}-pkg-${pkg.id}`];
        if (sale && (globalPaymentMode === 'All' || sale.paymentMethod === globalPaymentMode)) {
          pkgMap[pkg.id].qty += 1;
          pkgMap[pkg.id].total = Math.round((pkgMap[pkg.id].total + sale.unitPrice) * 100) / 100;
          hSum += sale.unitPrice;
        }
      });
      activeExcursions.forEach(exc => {
        const sale = salesMap[`${p.id}-${exc.id}`];
        if (sale && (globalPaymentMode === 'All' || sale.paymentMethod === globalPaymentMode)) {
          excMap[exc.id].qty += 1;
          excMap[exc.id].total = Math.round((excMap[exc.id].total + sale.unitPrice) * 100) / 100;
          hSum += sale.unitPrice;
        }
      });
    });

    const vSum =
      Object.values(pkgMap).reduce((s, v) => s + v.total, 0) +
      Object.values(excMap).reduce((s, v) => s + v.total, 0);

    // Count persisted sales in hidden columns so they are NEVER silently dropped
    const visibleExcIds = new Set(activeExcursions.map(e => e.id));
    const visiblePkgIds = new Set(activePackages.map(p => p.id));
    let hiddenCnt = 0;
    Object.keys(salesMap).forEach(k => {
      const parts = k.split('-');
      const eId = Number(parts[1]);
      if (eId && !visibleExcIds.has(eId)) hiddenCnt++;
    });
    Object.keys(packageSalesMap).forEach(k => {
      const parts = k.split('-pkg-');
      const pId = Number(parts[1]);
      if (pId && !visiblePkgIds.has(pId)) hiddenCnt++;
    });

    return {
      verticalPkgTotals: pkgMap,
      verticalExcTotals: excMap,
      horizontalTotalSum: Math.round(hSum * 100) / 100,
      verticalTotalSum: Math.round(vSum * 100) / 100,
      hiddenSalesCount: hiddenCnt
    };
  }, [passengers, activeExcursions, activePackages, salesMap, packageSalesMap, globalPaymentMode]);

  // Submit settlement (Step 1: TourExcursionSales -> Step 2: Chained TourServices AR+AP Sync)
  const handleSubmitSettlement = async () => {
    try {
      setSubmitting(true);
      const salesPayload: SaleRecord[] = [];
      const paxIds = new Set(passengers.map(p => p.id));

      // Include ALL standalone excursion sales in salesMap (preserves hidden-column sales!)
      Object.entries(salesMap).forEach(([key, val]) => {
        const [pIdStr, excIdStr] = key.split('-');
        const pId = Number(pIdStr);
        const excId = Number(excIdStr);
        if (paxIds.has(pId) && excId > 0) {
          salesPayload.push({
            passengerId: pId,
            excursionId: excId,
            unitPrice: val.unitPrice,
            isCustomPrice: !!val.isCustomPrice,
            paymentMethod: val.paymentMethod || paxPayments[pId] || 'Cash EUR'
          });
        }
      });

      // Include ALL package sales in packageSalesMap (preserves hidden-column packs!)
      Object.entries(packageSalesMap).forEach(([key, val]) => {
        const [pIdStr, pkgIdStr] = key.split('-pkg-');
        const pId = Number(pIdStr);
        const pkgId = Number(pkgIdStr);
        if (paxIds.has(pId) && pkgId > 0) {
          salesPayload.push({
            passengerId: pId,
            excursionPackageId: pkgId,
            unitPrice: val.unitPrice,
            isCustomPrice: !!val.isCustomPrice,
            paymentMethod: val.paymentMethod || paxPayments[pId] || 'Cash EUR'
          });
        }
      });

      const body = {
        settledBy: tourData?.guideName || 'Guide',
        sales: salesPayload,
        selectedExcursionIds: activeExcursions.map(e => e.id),
        selectedPackageIds: activePackages.map(p => p.id),
        totalGross: paymentBreakdown.totalGross,
        guideCommission: paymentBreakdown.totalCommission,
        netCashHandover: paymentBreakdown.physicalCashNet,
        confirmClearAll: false
      };

      const res = await fetch(`${API}/tours/${tourId}/excursion-sales/bulk-settlement`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          ...getAuthHeaders()
        },
        body: JSON.stringify(body)
      });

      if (!res.ok) {
        const errData = await res.json().catch(() => ({}));
        throw new Error(errData.error || `HTTP ${res.status}`);
      }

      const resData = await res.json();
      setShowConfirmModal(false);
      setIsSettled(true);
      setSettledAt(resData.settledAt || new Date().toISOString());
      setSettledBy(resData.settledBy || tourData?.guideName || 'Guide');
      setVoucherNumber(resData.voucherNo);
      setToastMessage(
        resData.message ||
        `Settlement #${resData.voucherNo} committed! Horizontal €${Number(resData.horizontalSum ?? resData.totalGross).toFixed(2)} === Vertical €${Number(resData.verticalSum ?? resData.totalGross).toFixed(2)} === Services €${Number(resData.servicesSyncedRevenue ?? resData.totalGross).toFixed(2)} ✓`
      );
      setShowToast(true);

      await fetchData();
      if (onSettled) {
        onSettled();
      }
      window.dispatchEvent(new CustomEvent('uno-erp-data-updated', { detail: { entity: 'excursion-sales', tourId } }));

      setTimeout(() => {
        setShowToast(false);
      }, 8000);
    } catch (err: any) {
      alert(`Failed to submit settlement: ${err.message}`);
    } finally {
      setSubmitting(false);
    }
  };

  // Filter passengers
  const filteredPassengers = useMemo(() => {
    if (!paxSearch.trim()) return passengers;
    const q = paxSearch.toLowerCase();
    return passengers.filter(p => 
      p.name.toLowerCase().includes(q) || 
      (p.room && p.room.toLowerCase().includes(q))
    );
  }, [passengers, paxSearch]);

  if (loading) {
    return (
      <div className="flex flex-col items-center justify-center p-12 space-y-3">
        <RefreshCw className="w-8 h-8 text-blue-600 animate-spin" />
        <p className="text-sm font-medium text-slate-500">Loading guide excursion sales matrix...</p>
      </div>
    );
  }

  return (
    <div className="space-y-3 sm:space-y-4 pb-20 md:pb-0">
      <div className="bg-white dark:bg-slate-900 rounded-xl sm:rounded-2xl border border-slate-200 dark:border-slate-800 shadow-sm overflow-x-clip">
        
        {/* ──── 1. HEADER BANNER ──── */}
        <div className="p-3 sm:p-5 bg-gradient-to-r from-blue-600 via-indigo-600 to-purple-600 text-white rounded-t-xl sm:rounded-t-2xl flex flex-col md:flex-row md:items-center justify-between gap-2.5 sm:gap-4">
          <div className="min-w-0">
            <div className="flex items-center gap-2 flex-wrap">
              <Compass className="w-5 h-5 sm:w-6 sm:h-6 stroke-[2.2] shrink-0" />
              <h2 className="text-sm sm:text-lg font-bold tracking-tight leading-tight">Guide Excursion & Tour Pack Sales Portal</h2>
              <span className="px-2 py-0.5 rounded-full text-[10px] font-bold uppercase tracking-wider bg-white/20 border border-white/30 backdrop-blur-xs">
                Real-Time Matrix
              </span>
            </div>
            <p className="text-[11px] sm:text-xs text-blue-100 mt-1 truncate">
              Tour <strong className="text-white font-mono">{tourData?.tourCode || `#${tourId}`}</strong> • Destination: <strong className="text-white">{tourData?.destination || 'N/A'}</strong> • Project: <strong className="text-white">{tourData?.projectCode || 'N/A'}</strong>
            </p>
          </div>

          <div className="flex items-center gap-2.5 flex-wrap">
            <input
              ref={excelUploadRef}
              type="file"
              accept=".xlsx,.xls"
              className="hidden"
              onChange={(e) => {
                const f = e.target.files?.[0];
                if (f) handlePortalSalesExcelUpload(f);
              }}
            />
            <button
              type="button"
              disabled={uploadingExcel || !!tourData?.accountingClosed}
              onClick={() => excelUploadRef.current?.click()}
              className="px-3 py-1.5 rounded-xl bg-white/15 hover:bg-white/25 border border-white/30 text-white text-xs font-bold flex items-center gap-1.5 transition-all cursor-pointer disabled:opacity-50"
              title="Upload Sales Excel for this tour (populates Excursion Sales Matrix + automatically updates Services with 50% child pricing)"
            >
              {uploadingExcel ? <RefreshCw className="w-3.5 h-3.5 animate-spin" /> : <Upload className="w-3.5 h-3.5" />}
              <span>{uploadingExcel ? 'Importing...' : 'Upload Sales Excel'}</span>
            </button>

            {isSettled ? (
              <div className="bg-emerald-500/20 border border-emerald-300/40 text-emerald-100 rounded-xl px-3 py-1.5 flex items-center gap-2 backdrop-blur-xs">
                <CheckCircle2 className="w-4 h-4 text-emerald-300" />
                <div className="text-left text-[11px]">
                  <p className="font-bold leading-tight">Settlement Confirmed</p>
                  <p className="text-[10px] opacity-80">{voucherNumber ? `Voucher #${voucherNumber}` : settledAt ? new Date(settledAt).toLocaleDateString() : 'Settled'}</p>
                </div>
              </div>
            ) : (
              <div className="bg-amber-500/20 border border-amber-300/40 text-amber-100 rounded-xl px-3 py-1.5 flex items-center gap-2 backdrop-blur-xs">
                <Calendar className="w-4 h-4 text-amber-300" />
                <div className="text-left text-[11px]">
                  <p className="font-bold leading-tight">Draft Settlement</p>
                  <p className="text-[10px] opacity-80">Pending Guide Handover</p>
                </div>
              </div>
            )}
          </div>
        </div>

        {/* ──── 1B. SERVICES <-> EXCURSION SALES RECONCILIATION BANNER ──── */}
        {/* Sprint M12B (#86): Top Tour Operating Days Ribbon & 1-DayTrip/1-Night Clash Guard */}
        {operatingDays.length > 0 && (
          <div className="px-4 py-3 bg-slate-50 dark:bg-slate-900/70 border-b border-slate-200 dark:border-slate-800 space-y-2.5 text-xs">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2 flex-wrap">
                <Calendar className="w-4 h-4 text-indigo-600 dark:text-indigo-400" />
                <span className="font-bold text-slate-800 dark:text-slate-100">Tour Operating Days &amp; Slot Schedule</span>
                {isItineraryScoped && (
                  <span
                    data-testid="itinerary-scoped-badge"
                    className="px-2 py-0.5 rounded-full bg-indigo-500/15 text-indigo-700 dark:text-indigo-300 text-[10px] font-bold"
                  >
                    Itinerary-Scoped Matrix ({schedules.length} scheduled)
                  </span>
                )}
              </div>
              <span className="text-[11px] text-slate-500">Max 1 Day Trip + 1 Night Programme per day</span>
            </div>

            <div data-testid="operating-days-ribbon" className="flex gap-2 overflow-x-auto pb-1">
              {operatingDays.map((day: any) => (
                <div
                  key={day.dayNumber}
                  data-testid={`operating-day-chip-${day.dayNumber}`}
                  className="shrink-0 min-w-[160px] rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800 p-2 space-y-1"
                >
                  <div className="font-bold text-[11px] text-slate-800 dark:text-white flex items-center justify-between gap-1">
                    <span>{day.displayLabel}</span>
                  </div>
                  {day.overnightCity && (
                    <div className="text-[10px] text-slate-400 truncate">{day.overnightCity}</div>
                  )}
                  <div className="space-y-0.5 text-[10px]">
                    <div className={`px-1.5 py-0.5 rounded truncate ${day.dayTripOccupied ? 'bg-amber-500/15 text-amber-700 dark:text-amber-300 font-semibold' : 'bg-slate-100 dark:bg-slate-900 text-slate-400'}`}>
                      ☀️ {day.dayTripOccupied ? day.dayTripName : 'Day Trip open'}
                    </div>
                    <div className={`px-1.5 py-0.5 rounded truncate ${day.nightProgrammeOccupied ? 'bg-indigo-500/15 text-indigo-700 dark:text-indigo-300 font-semibold' : 'bg-slate-100 dark:bg-slate-900 text-slate-400'}`}>
                      🌙 {day.nightProgrammeOccupied ? day.nightProgrammeName : 'Night open'}
                    </div>
                  </div>
                </div>
              ))}
            </div>

            {/* Compact Day-Slot Matcher per Active Excursion */}
            {allExcursions.length > 0 && (
              <div className="flex flex-wrap gap-2 pt-1">
                {allExcursions.slice(0, 8).map((exc: any) => {
                  const assigned = schedules.find((s: any) => s.excursionId === exc.id);
                  const isNight = exc.timeSlotType === 'NightProgramme';
                  return (
                    <div key={exc.id} className="inline-flex items-center gap-1.5 px-2 py-1 rounded-lg border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800">
                      <span className="text-[10px] font-semibold max-w-[130px] truncate">{isNight ? '🌙' : '☀️'} {exc.name}</span>
                      <select
                        data-testid={`excursion-day-slot-select-${exc.id}`}
                        disabled={schedulingExcId === exc.id}
                        value={assigned?.dayNumber ?? ''}
                        onChange={(e) => {
                          const dn = Number(e.target.value);
                          if (dn > 0) void handleScheduleExcursionSlot(exc, dn);
                        }}
                        className="text-[10px] px-1.5 py-0.5 rounded border border-slate-300 dark:border-slate-600 bg-transparent cursor-pointer"
                      >
                        <option value="">Assign day…</option>
                        {operatingDays.map((d: any) => {
                          const taken = isNight ? d.nightProgrammeOccupied && d.nightProgrammeName !== exc.name : d.dayTripOccupied && d.dayTripName !== exc.name;
                          return (
                            <option key={d.dayNumber} value={d.dayNumber}>
                              Day {d.dayNumber} ({d.dateIso.slice(5)}){taken ? ' [Occupied]' : ''}
                            </option>
                          );
                        })}
                      </select>
                    </div>
                  );
                })}
              </div>
            )}

            {slotClashBanner && (
              <div
                data-testid="excursion-slot-clash-banner"
                className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/40 text-rose-700 dark:text-rose-300 text-xs font-semibold flex items-center justify-between gap-2"
              >
                <span>{slotClashBanner}</span>
                <button type="button" onClick={() => setSlotClashBanner(null)} className="p-0.5 cursor-pointer"><X className="w-3.5 h-3.5" /></button>
              </div>
            )}
          </div>
        )}

        {reconciliation && reconciliation.mode === 'ManualServicesOnly' && (
          <div className="px-4 py-3 bg-amber-50 dark:bg-amber-950/40 border-b border-amber-200 dark:border-amber-800/70 flex flex-wrap items-center justify-between gap-3 text-xs">
            <div className="flex items-start gap-2.5 text-amber-900 dark:text-amber-200">
              <Info className="w-4 h-4 text-amber-600 dark:text-amber-400 shrink-0 mt-0.5" />
              <div>
                <p className="font-bold">
                  Manual / Historical Services Mode — Services Tab has €{reconciliation.servicesRevenueTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })} ({reconciliation.servicesExcursionCount} excursion lines), while Passenger Sales Matrix is empty (€0.00).
                </p>
                <p className="text-[11px] text-amber-800/90 dark:text-amber-300/80 mt-0.5">
                  Manual Services are protected from empty submission. Upload a Sales Excel or fill passenger tickets below to synchronize all 3 views (Excel === Sales Form === Services).
                </p>
              </div>
            </div>
            <button
              type="button"
              disabled={uploadingExcel || !!tourData?.accountingClosed}
              onClick={() => excelUploadRef.current?.click()}
              className="px-3 py-1.5 rounded-lg bg-amber-600 hover:bg-amber-700 text-white font-bold text-xs flex items-center gap-1.5 shadow-xs cursor-pointer disabled:opacity-50"
            >
              <Upload className="w-3.5 h-3.5" /> Import Sales Excel
            </button>
          </div>
        )}

        {reconciliation && reconciliation.mode === 'OutOfSync' && (
          <div className="px-4 py-3 bg-rose-50 dark:bg-rose-950/40 border-b border-rose-200 dark:border-rose-800/70 flex flex-wrap items-center justify-between gap-3 text-xs">
            <div className="flex items-start gap-2.5 text-rose-900 dark:text-rose-200">
              <AlertTriangle className="w-4 h-4 text-rose-600 dark:text-rose-400 shrink-0 mt-0.5" />
              <div>
                <p className="font-bold">
                  Out of Sync with Services Tab (Δ €{Math.abs(reconciliation.variance).toLocaleString('en-US', { minimumFractionDigits: 2 })})
                </p>
                <p className="text-[11px] text-rose-800/90 dark:text-rose-300/80 mt-0.5">
                  Services Tab (Cat 6): <strong>€{reconciliation.servicesRevenueTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })}</strong> vs. Excursion Sales Ledger: <strong>€{reconciliation.salesLedgerTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })}</strong>. Re-submit settlement or re-import Sales Excel to re-align.
                </p>
              </div>
            </div>
          </div>
        )}

        {reconciliation && reconciliation.mode === 'Synced' && (
          <div className="px-4 py-2 bg-emerald-50/80 dark:bg-emerald-950/30 border-b border-emerald-200 dark:border-emerald-800/60 flex flex-wrap items-center justify-between gap-2 text-xs text-emerald-900 dark:text-emerald-200">
            <div className="flex items-center gap-2 font-semibold">
              <ShieldCheck className="w-4 h-4 text-emerald-600 dark:text-emerald-400" />
              <span>
                3-Way Synced ✓ — Excursion Sales (€{reconciliation.salesLedgerTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })}) === Services Tab (€{reconciliation.servicesRevenueTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })}) • Supplier AP: €{reconciliation.servicesCostTotal.toLocaleString('en-US', { minimumFractionDigits: 2 })}
              </span>
            </div>
            <span className="text-[10px] font-bold uppercase tracking-wider px-2 py-0.5 rounded bg-emerald-100 dark:bg-emerald-900/60 text-emerald-800 dark:text-emerald-200">
              Horizontal === Vertical Verified
            </span>
          </div>
        )}

        {/* ──── 2. EXCURSION & TOUR PACK SELECTOR DRAWER ──── */}
        <div className="bg-slate-50 dark:bg-slate-800/50 border-b border-slate-200 dark:border-slate-800 px-4 py-3 space-y-2.5">
          <div className="flex items-center justify-between flex-wrap gap-2">
            <div className="flex items-center gap-2 flex-wrap">
              <Layers className="w-4 h-4 text-blue-600 dark:text-blue-400" />
              <span className="text-xs font-bold text-slate-800 dark:text-slate-200">Catalog Scope:</span>
              <span className="text-[11px] text-indigo-700 dark:text-indigo-400 font-bold bg-indigo-50 dark:bg-indigo-950/60 px-2 py-0.5 rounded-md border border-indigo-200 dark:border-indigo-800">
                {activePackages.length} Tour Pack{activePackages.length !== 1 ? 's' : ''}
              </span>
              <span className="text-[11px] text-blue-700 dark:text-blue-400 font-bold bg-blue-50 dark:bg-blue-950/60 px-2 py-0.5 rounded-md border border-blue-200 dark:border-blue-800">
                {activeExcursions.length} Standalone Excursions
              </span>
              {savingCatalogScope && (
                <span data-testid="catalog-saving-badge" className="text-[10px] font-semibold text-amber-700 dark:text-amber-300 bg-amber-50 dark:bg-amber-950/50 px-2 py-0.5 rounded-md border border-amber-200 dark:border-amber-800 animate-pulse">
                  Saving...
                </span>
              )}
            </div>

            <div className="flex items-center gap-2 flex-wrap">
              <button 
                type="button"
                data-testid="catalog-top4-btn"
                disabled={!!tourData?.accountingClosed}
                onClick={selectTop4Excursions}
                className="px-2.5 py-1 text-[11px] font-medium rounded-lg bg-white dark:bg-slate-700 border border-slate-200 dark:border-slate-600 text-slate-700 dark:text-slate-200 hover:bg-slate-100 transition-colors cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed"
                title="Select 4 standard destination excursions"
              >
                Top 4 Standard
              </button>
              <button 
                type="button"
                data-testid="catalog-select-all-btn"
                disabled={!!tourData?.accountingClosed}
                onClick={selectAllExcursions}
                className="px-2.5 py-1 text-[11px] font-medium rounded-lg bg-white dark:bg-slate-700 border border-slate-200 dark:border-slate-600 text-slate-700 dark:text-slate-200 hover:bg-slate-100 transition-colors cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Select All ({allExcursions.length})
              </button>
              <button 
                type="button"
                data-testid="catalog-clear-btn"
                disabled={!!tourData?.accountingClosed}
                onClick={clearSelectedExcursions}
                className="px-2.5 py-1 text-[11px] font-medium rounded-lg bg-white dark:bg-slate-700 border border-slate-200 dark:border-slate-600 text-slate-500 hover:bg-slate-100 transition-colors cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Clear
              </button>
              <button
                type="button"
                data-testid="browse-catalog-btn"
                onClick={() => setIsExcursionSelectorOpen(!isExcursionSelectorOpen)}
                className="flex items-center gap-1 px-3 py-1 text-xs font-semibold rounded-lg bg-blue-50 dark:bg-blue-950/40 text-blue-600 dark:text-blue-400 border border-blue-200 dark:border-blue-800 hover:bg-blue-100 transition-colors cursor-pointer"
              >
                <span>Browse Catalog</span>
                {isExcursionSelectorOpen ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
              </button>
            </div>
          </div>

          {/* Active Quick Chips (Horizontal swipeable strip on mobile, wrap on desktop) */}
          <div className="flex items-center gap-1.5 overflow-x-auto no-scrollbar sm:flex-wrap pb-0.5 sm:pb-0">
            {activePackages.map(pkg => (
              <span 
                key={`chip-pkg-${pkg.id}`}
                data-testid={`catalog-chip-pkg-${pkg.id}`}
                className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-xs font-bold bg-indigo-100 dark:bg-indigo-950/80 text-indigo-900 dark:text-indigo-200 border border-indigo-300 dark:border-indigo-700 shadow-2xs shrink-0"
              >
                <Package className="w-3 h-3 text-indigo-600 dark:text-indigo-400" />
                <span>{pkg.name}</span>
                <span className="text-[10px] text-indigo-700 dark:text-indigo-300 font-extrabold">€{pkg.salePrice.toFixed(2)}</span>
                <button 
                  type="button"
                  data-testid={`catalog-remove-pkg-${pkg.id}`}
                  disabled={!!tourData?.accountingClosed}
                  onClick={() => togglePackageSelection(pkg.id)}
                  className="hover:text-rose-600 transition-colors ml-0.5 cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                  title={`Remove ${pkg.name} column`}
                >
                  <X className="w-3 h-3" />
                </button>
              </span>
            ))}

            {activeExcursions.map(exc => (
              <span 
                key={`chip-exc-${exc.id}`}
                data-testid={`catalog-chip-exc-${exc.id}`}
                className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-xs font-semibold bg-blue-100/70 dark:bg-blue-900/40 text-blue-800 dark:text-blue-300 border border-blue-200 dark:border-blue-700 shrink-0"
              >
                <span>{exc.name}</span>
                <span className="text-[10px] text-blue-600 dark:text-blue-400 font-bold">€{(exc.salePrice || exc.price).toFixed(2)}</span>
                <button 
                  type="button"
                  data-testid={`catalog-remove-exc-${exc.id}`}
                  disabled={!!tourData?.accountingClosed}
                  onClick={() => toggleExcursionSelection(exc.id)}
                  className="hover:text-rose-600 transition-colors ml-0.5 cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                  title={`Remove ${exc.name} from matrix`}
                >
                  <X className="w-3 h-3" />
                </button>
              </span>
            ))}

            {activePackages.length === 0 && activeExcursions.length === 0 && (
              <div
                data-testid="empty-catalog-selection-banner"
                className="w-full flex items-center justify-between gap-2 px-3 py-2 rounded-lg bg-white dark:bg-slate-900 border border-dashed border-slate-300 dark:border-slate-700 text-xs text-slate-600 dark:text-slate-300"
              >
                <span>No excursions or tour packs selected for this tour. Click Browse Catalog to add tours.</span>
                <button
                  type="button"
                  onClick={() => setIsExcursionSelectorOpen(true)}
                  className="px-2.5 py-1 rounded-md bg-blue-600 text-white font-semibold hover:bg-blue-700 transition-colors cursor-pointer shrink-0"
                >
                  Open Catalog
                </button>
              </div>
            )}
          </div>

          {/* Dropdown Catalog Multi-Select Box */}
          {isExcursionSelectorOpen && (
            <div className="mt-3 p-3 bg-white dark:bg-slate-900 rounded-xl border border-slate-300 dark:border-slate-700 shadow-lg space-y-3">
              <div className="flex items-center justify-between gap-2">
                <div className="relative flex-1">
                  <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={excursionSearchQuery}
                    onChange={e => setExcursionSearchQuery(e.target.value)}
                    placeholder="Search excursions or tour packs by name, code..."
                    className="w-full pl-8 pr-3 py-1.5 text-xs rounded-lg border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-blue-500"
                  />
                </div>
              </div>

              {/* Tour Packs Selector Grid */}
              {filteredCatalogPackages.length > 0 && (
                <div>
                  <div className="text-[10px] font-bold text-indigo-700 dark:text-indigo-400 uppercase tracking-wider mb-1.5 flex items-center gap-1">
                    <Package className="w-3 h-3" /> Tour Packs & Bundles
                  </div>
                  <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2">
                    {filteredCatalogPackages.map(pkg => {
                      const isChecked = selectedPackageIds.includes(pkg.id);
                      return (
                        <label 
                          key={`sel-pkg-${pkg.id}`}
                          className={`flex items-center justify-between p-2 rounded-lg border text-xs cursor-pointer select-none transition-all ${
                            isChecked 
                              ? 'bg-indigo-50 dark:bg-indigo-950/40 border-indigo-400 dark:border-indigo-700 text-indigo-900 dark:text-indigo-100 font-semibold' 
                              : 'bg-white dark:bg-slate-800 border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 hover:bg-slate-50'
                          }`}
                        >
                          <div className="flex items-center gap-2 truncate">
                            <input
                              type="checkbox"
                              data-testid={`catalog-checkbox-pkg-${pkg.id}`}
                              disabled={!!tourData?.accountingClosed}
                              checked={isChecked}
                              onChange={() => togglePackageSelection(pkg.id)}
                              className="w-3.5 h-3.5 text-indigo-600 rounded border-slate-300"
                            />
                            <div className="truncate">
                              <p className="truncate font-bold">{pkg.name}</p>
                              <p className="text-[10px] text-slate-400 font-mono">{pkg.code}</p>
                            </div>
                          </div>
                          <span className="text-[11px] font-extrabold text-indigo-600 dark:text-indigo-400">€{pkg.salePrice.toFixed(2)}</span>
                        </label>
                      );
                    })}
                  </div>
                </div>
              )}

              {/* Standalone Excursions Grid */}
              <div>
                <div className="text-[10px] font-bold text-blue-700 dark:text-blue-400 uppercase tracking-wider mb-1.5 flex items-center gap-1">
                  <Compass className="w-3 h-3" /> Standalone Excursions
                </div>
                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2 max-h-56 overflow-y-auto pr-1">
                  {filteredCatalogExcursions.map(exc => {
                    const isChecked = selectedExcursionIds.includes(exc.id);
                    const price = exc.salePrice || exc.price || 0;
                    return (
                      <label 
                        key={exc.id} 
                        className={`flex items-center justify-between p-2 rounded-lg border text-xs cursor-pointer select-none transition-all ${
                          isChecked 
                            ? 'bg-blue-50 dark:bg-blue-950/30 border-blue-400 dark:border-blue-700 text-blue-900 dark:text-blue-100 font-medium' 
                            : 'bg-white dark:bg-slate-800 border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 hover:bg-slate-50'
                        }`}
                      >
                        <div className="flex items-center gap-2 truncate">
                          <input
                            type="checkbox"
                            data-testid={`catalog-checkbox-exc-${exc.id}`}
                            disabled={!!tourData?.accountingClosed}
                            checked={isChecked}
                            onChange={() => toggleExcursionSelection(exc.id)}
                            className="w-3.5 h-3.5 text-blue-600 rounded border-slate-300 focus:ring-blue-500"
                          />
                          <div className="truncate">
                            <p className="truncate font-semibold">{exc.name}</p>
                            <p className="text-[10px] text-slate-400">{exc.code || exc.type}</p>
                          </div>
                        </div>
                        <div className="text-right shrink-0 ml-2">
                          <span className="text-[11px] font-bold text-blue-600 dark:text-blue-400">€{price.toFixed(2)}</span>
                        </div>
                      </label>
                    );
                  })}
                </div>
              </div>
            </div>
          )}
        </div>

        {/* ──── 3. SUB-HEADER & ACTION BAR (2-TIER MOBILE RESPONSIVE TOOLBAR) ──── */}
        <div className="p-2.5 sm:p-4 bg-slate-50 dark:bg-slate-900/80 border-b border-slate-200 dark:border-slate-800 flex flex-col lg:flex-row lg:items-center justify-between gap-2 sm:gap-3 text-xs">
          {/* Tier 1: Quick Action Pills & Legend (Horizontal Swipeable on Mobile) */}
          <div className="flex items-center gap-1.5 sm:gap-2 overflow-x-auto no-scrollbar sm:flex-wrap pb-0.5 sm:pb-0">
            <span className="hidden sm:inline font-medium text-slate-500 dark:text-slate-400 shrink-0">Tap passenger cells to toggle tickets:</span>
            <button 
              onClick={() => quickSelectAll(true)} 
              className="px-2.5 py-1.5 sm:py-1 rounded-md bg-white dark:bg-slate-800 hover:bg-slate-100 dark:hover:bg-slate-700 border border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 font-semibold text-xs shadow-2xs transition-colors cursor-pointer shrink-0 active:scale-95"
            >
              All On
            </button>
            <button 
              onClick={() => quickSelectAll(false)} 
              className="px-2.5 py-1.5 sm:py-1 rounded-md bg-white dark:bg-slate-800 hover:bg-slate-100 dark:hover:bg-slate-700 border border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 font-semibold text-xs shadow-2xs transition-colors cursor-pointer shrink-0 active:scale-95"
            >
              Reset
            </button>
            <span className="inline-flex items-center gap-1 px-2 py-1 sm:py-0.5 rounded bg-indigo-50 dark:bg-indigo-950/40 text-indigo-700 dark:text-indigo-400 font-bold border border-indigo-200 dark:border-indigo-800 shrink-0">
              <Package className="w-3 h-3" /> Tour Pack
            </span>
            <span className="inline-flex items-center gap-1 px-2 py-1 sm:py-0.5 rounded bg-blue-50 dark:bg-blue-950/40 text-blue-600 dark:text-blue-400 font-semibold border border-blue-200 dark:border-blue-800 shrink-0">
              <Check className="w-3 h-3" /> Excursion Sold
            </span>

            {/* Pricing Discount Policy Badge */}
            <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-md bg-amber-50 dark:bg-amber-950/40 text-amber-800 dark:text-amber-300 font-semibold border border-amber-200 dark:border-amber-800 shrink-0">
              <Tag className="w-3 h-3 text-amber-500" />
              <span>Children: 50% Off • Infants: Free</span>
            </span>
          </div>

          {/* Tier 2: Payment Mode Selector & Passenger Search (Ergonomic Mobile Row) */}
          <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-2 lg:shrink-0">
            {/* Payment Mode Selector */}
            <div className="flex items-center justify-between sm:justify-start gap-1.5 sm:pl-3 sm:border-l border-slate-200 dark:border-slate-700">
              <span className="font-semibold text-slate-600 dark:text-slate-300 text-xs flex items-center gap-1 shrink-0">
                <Filter className="w-3 h-3 text-slate-400" />
                <span>Payment Mode:</span>
              </span>
              <select
                id="payment-mode-selector"
                value={globalPaymentMode}
                onChange={e => handlePaymentModeChange(e.target.value)}
                className="flex-1 sm:flex-none min-h-[34px] sm:min-h-0 text-xs bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-md px-2.5 py-1 font-bold text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-1 focus:ring-blue-500 shadow-2xs cursor-pointer"
              >
                <option value="All">All Payment Methods</option>
                <option value="Cash EUR">Cash EUR</option>
                <option value="Credit Card">Credit Card (POS)</option>
                <option value="Agency Office">Agency Office (Pre-paid)</option>
              </select>
            </div>

            {/* Filter / Search */}
            <div className="relative flex-1 sm:flex-none">
              <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={paxSearch}
                onChange={e => setPaxSearch(e.target.value)}
                placeholder="Filter passenger or room..."
                className="w-full sm:w-56 min-h-[34px] sm:min-h-0 pl-8 pr-7 py-1 text-xs rounded-lg border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-800 focus:outline-none focus:ring-1 focus:ring-blue-500 text-slate-800 dark:text-slate-100"
              />
              {paxSearch && (
                <button
                  type="button"
                  onClick={() => setPaxSearch('')}
                  aria-label="Clear passenger search"
                  className="absolute right-2 top-1/2 -translate-y-1/2 p-0.5 rounded-full text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>
          </div>
        </div>

        {/* Active Filter Mode Banner */}
        {globalPaymentMode !== 'All' && (
          <div className="mx-2.5 sm:mx-3 my-2 px-3 py-1.5 rounded-lg bg-blue-50 dark:bg-blue-950/40 border border-blue-200 dark:border-blue-800 flex flex-wrap items-center justify-between gap-2 text-xs text-blue-900 dark:text-blue-200">
            <div className="flex items-center gap-1.5 flex-wrap">
              <Filter className="w-3.5 h-3.5 text-blue-600 dark:text-blue-400 shrink-0" />
              <span>Filtered view: showing only payments marked for </span>
              <span className="font-bold underline uppercase">{globalPaymentMode}</span>
              <span className="text-slate-500 dark:text-slate-400 text-[11px] hidden sm:inline">— other payment methods are kept intact.</span>
            </div>
            <button
              type="button"
              onClick={() => setGlobalPaymentMode('All')}
              className="px-2.5 py-1 sm:py-0.5 rounded bg-blue-600 text-white font-semibold hover:bg-blue-700 transition-colors cursor-pointer text-[11px] shrink-0"
            >
              Show All Methods
            </button>
          </div>
        )}

        {/* Mobile Freeze-Pane Swipe Indicator */}
        <div className="md:hidden px-3 py-1.5 bg-slate-100/80 dark:bg-slate-800/60 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between text-[10px] font-semibold text-slate-500 dark:text-slate-400">
          <span>❄️ Top &amp; Left columns frozen (Excel mode)</span>
          <span>↔ Swipe grid to slide excursions</span>
        </div>

        {/* ──── 4. PASSENGER × PACKS × EXCURSIONS MATRIX TABLE (2D EXCEL FREEZE-PANE) ──── */}
        <div
          id="excursion-matrix-scroll-container"
          data-testid="excursion-matrix-scroll-container"
          className="excursion-matrix-scroll overflow-auto max-h-[62vh] sm:max-h-[540px] relative divide-y divide-slate-200 dark:divide-slate-800"
        >
          <table className="w-full text-left text-xs border-separate border-spacing-0">
            <thead className="sticky top-0 bg-white dark:bg-slate-900 z-30 shadow-xs">
              <tr>
                <th
                  data-testid="matrix-freeze-anchor"
                  className="py-2 sm:py-2.5 px-2 sm:px-2.5 font-semibold text-slate-800 dark:text-slate-200 bg-white dark:bg-slate-900 sticky top-0 left-0 z-40 w-[128px] min-w-[128px] max-w-[136px] sm:w-[155px] sm:min-w-[155px] sm:max-w-[180px] shadow-[3px_0_6px_-2px_rgba(0,0,0,0.14)] border-b border-r border-slate-200 dark:border-slate-800"
                >
                  Passenger Name & Room
                </th>

                {/* Tour Pack Columns (Rendered First with distinct Indigo styling) */}
                {activePackages.map(pkg => (
                  <th 
                    key={`th-pkg-${pkg.id}`} 
                    className="py-2 px-1.5 font-semibold text-indigo-950 dark:text-indigo-100 text-center min-w-[78px] sm:min-w-[95px] bg-indigo-50 dark:bg-indigo-950 border-b-2 border-r border-indigo-500/80 border-r-slate-200 dark:border-r-slate-800"
                  >
                    <div className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[9px] font-black bg-indigo-600 text-white uppercase tracking-wider">
                      PACK
                    </div>
                    <div className="truncate font-bold max-w-[92px] sm:max-w-full mx-auto text-[11px] mt-0.5" title={pkg.name}>
                      {pkg.name}
                    </div>
                    <div className="text-[10px] text-indigo-600 dark:text-indigo-400 font-extrabold">
                      €{pkg.salePrice.toFixed(2)}
                    </div>
                    <div className="text-[9px] text-slate-400 font-mono truncate max-w-[84px] sm:max-w-full mx-auto">{pkg.code}</div>
                  </th>
                ))}

                {/* Standalone Excursion Columns */}
                {activeExcursions.map(exc => (
                  <th key={exc.id} className="py-2 px-1.5 font-semibold text-slate-800 dark:text-slate-200 bg-white dark:bg-slate-900 text-center min-w-[68px] sm:min-w-[84px] border-b border-r border-slate-200 dark:border-slate-800">
                    <div className="truncate font-bold max-w-[76px] sm:max-w-full mx-auto text-[11px]" title={exc.name}>{exc.name}</div>
                    <div className="text-[10px] text-blue-600 dark:text-blue-400 font-bold">
                      €{(exc.salePrice || exc.price).toFixed(2)}
                    </div>
                    <div className="text-[9px] text-slate-400 font-normal truncate max-w-[72px] sm:max-w-full mx-auto">{exc.code}</div>
                  </th>
                ))}

                <th className="py-2 px-1.5 font-semibold text-slate-800 dark:text-slate-200 text-center min-w-[68px] sm:min-w-[80px] bg-amber-50 dark:bg-amber-950 border-b border-slate-200 dark:border-slate-800">
                  <div className="text-[11px]">Pax Total</div>
                  <div className="text-[9px] text-amber-600 dark:text-amber-400 font-bold">Per Person</div>
                </th>
              </tr>
            </thead>

            <tbody>
              {filteredPassengers.length === 0 ? (
                <tr>
                  <td colSpan={activePackages.length + activeExcursions.length + 2} className="py-8 text-center text-slate-400 border-b border-slate-200 dark:border-slate-800">
                    {paxSearch ? `No passengers matched "${paxSearch}".` : 'No passengers found for this tour.'}
                  </td>
                </tr>
              ) : (
                filteredPassengers.map((p) => {
                  let paxTotal = 0;
                  
                  // Standalone excursions total for this pax (filtered strictly by active payment mode)
                  activeExcursions.forEach(exc => {
                    const key = `${p.id}-${exc.id}`;
                    const sale = salesMap[key];
                    if (sale && (globalPaymentMode === 'All' || sale.paymentMethod === globalPaymentMode)) {
                      paxTotal += sale.unitPrice;
                    }
                  });

                  // Tour packs total for this pax (filtered strictly by active payment mode)
                  activePackages.forEach(pkg => {
                    const pKey = `${p.id}-pkg-${pkg.id}`;
                    const sale = packageSalesMap[pKey];
                    if (sale && (globalPaymentMode === 'All' || sale.paymentMethod === globalPaymentMode)) {
                      paxTotal += sale.unitPrice;
                    }
                  });

                  return (
                    <tr 
                      key={p.id} 
                      className="group hover:bg-slate-50 dark:hover:bg-slate-800/60 transition-colors"
                    >
                      {/* Frozen Left Passenger Name & Room Column */}
                      <td
                        data-testid={`matrix-pax-cell-${p.id}`}
                        className="py-1.5 px-2 sm:px-2.5 sticky left-0 bg-white dark:bg-slate-900 group-hover:bg-slate-50 dark:group-hover:bg-slate-800 z-20 w-[128px] min-w-[128px] max-w-[136px] sm:w-[155px] sm:min-w-[155px] sm:max-w-[180px] shadow-[3px_0_6px_-2px_rgba(0,0,0,0.12)] border-b border-r border-slate-200 dark:border-slate-800"
                      >
                        <div
                          title={p.name}
                          className={`font-medium leading-tight truncate text-[11px] sm:text-xs ${
                            p.isInfant ? 'text-purple-600 dark:text-purple-400 font-semibold' :
                            p.isChild ? 'text-rose-600 dark:text-rose-400 font-semibold' : 
                            'text-slate-900 dark:text-slate-100'
                          }`}
                        >
                          {p.name}
                        </div>
                        <div className="text-[10px] text-slate-400 flex items-center gap-1 mt-0.5 flex-wrap">
                          <span className="truncate max-w-[68px]">{p.room}</span>
                          {p.isInfant ? (
                            <span className="text-[8px] sm:text-[9px] bg-purple-100 text-purple-700 dark:bg-purple-950/60 dark:text-purple-300 px-1 py-0.2 rounded font-bold uppercase tracking-wide">
                              INF
                            </span>
                          ) : p.isChild ? (
                            <span className="text-[8px] sm:text-[9px] bg-rose-100 text-rose-700 dark:bg-rose-950/60 dark:text-rose-300 px-1 py-0.2 rounded font-bold uppercase tracking-wide">
                              CHD -50%
                            </span>
                          ) : null}
                        </div>
                        {/* Per-Passenger Payment Method Selector */}
                        <div className="mt-1 flex items-center gap-1">
                          <select
                            value={paxPayments[p.id] || 'Cash EUR'}
                            onChange={(e) => handlePassengerPaymentMethodChange(p.id, e.target.value)}
                            title="Set passenger payment method"
                            className="w-full max-w-[108px] min-h-[26px] sm:min-h-0 text-[10px] sm:text-[9px] py-0.5 px-1 rounded bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 font-medium cursor-pointer hover:border-slate-400 focus:outline-none"
                          >
                            <option value="Cash EUR">💶 Cash</option>
                            <option value="Credit Card">💳 Card</option>
                            <option value="Agency Office">🏢 Pre-paid</option>
                          </select>
                        </div>
                      </td>

                      {/* Tour Pack Toggle Cells (44px+ Mobile Ergonomic Hit Target) */}
                      {activePackages.map(pkg => {
                        const pKey = `${p.id}-pkg-${pkg.id}`;
                        const saleEntry = packageSalesMap[pKey];
                        const isSold = !!saleEntry;
                        const isSoldInCurrentMethod = isSold && (globalPaymentMode === 'All' || saleEntry.paymentMethod === globalPaymentMode);
                        const isSoldOtherMethod = isSold && globalPaymentMode !== 'All' && saleEntry.paymentMethod !== globalPaymentMode;
                        const effectivePrice = isSold ? saleEntry.unitPrice : getPassengerExcursionPrice(pkg.salePrice, p);

                        return (
                          <td
                            key={`td-pkg-${pkg.id}`}
                            data-testid={`matrix-pkg-cell-${p.id}-${pkg.id}`}
                            className={`py-1.5 px-1 min-w-[78px] sm:min-w-[95px] min-h-[44px] relative z-10 text-center cursor-pointer select-none touch-manipulation border-b border-r border-slate-200 dark:border-slate-800 bg-indigo-50/20 dark:bg-indigo-950/10 ${
                              isSoldOtherMethod ? 'opacity-40 bg-slate-100/50 dark:bg-slate-800/30' : ''
                            }`}
                            onClick={() => togglePackageSale(p, pkg)}
                            title={
                              isSoldOtherMethod 
                                ? `${p.name} - ${pkg.name}: Paid via "${saleEntry.paymentMethod}" (€${effectivePrice.toFixed(2)}). Click to switch to ${globalPaymentMode}.`
                                : `${p.name} - ${pkg.name}: €${effectivePrice.toFixed(2)}${saleEntry?.isCustomPrice ? ' (Custom Price)' : ''} [${saleEntry?.paymentMethod || paxPayments[p.id] || 'Cash EUR'}]`
                            }
                          >
                            <button
                              type="button"
                              className={`w-8 h-8 sm:w-6 sm:h-6 rounded-lg sm:rounded-md inline-flex items-center justify-center transition-transform active:scale-90 touch-manipulation ${
                                isSoldInCurrentMethod 
                                  ? 'bg-gradient-to-br from-indigo-600 to-purple-600 text-white shadow-xs sm:scale-105' 
                                  : isSoldOtherMethod
                                    ? 'bg-slate-200 dark:bg-slate-700 text-slate-500 border border-dashed border-slate-400'
                                    : 'bg-white dark:bg-slate-800 border border-indigo-200 dark:border-indigo-800 text-transparent hover:border-indigo-400'
                              }`}
                            >
                              {isSoldInCurrentMethod ? (
                                <Check className="w-4 h-4 sm:w-3.5 sm:h-3.5 stroke-[2.75] opacity-100 text-white" />
                              ) : isSoldOtherMethod ? (
                                <span className="text-[8px] sm:text-[7px] font-black uppercase tracking-tighter">
                                  {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'CSH'}
                                </span>
                              ) : (
                                <Check className="w-4 h-4 sm:w-3.5 sm:h-3.5 stroke-[2.5] opacity-0" />
                              )}
                            </button>
                            {isSoldInCurrentMethod ? (
                              <div className={`text-[9px] font-extrabold mt-0.5 leading-none ${saleEntry?.isCustomPrice ? 'text-amber-600 dark:text-amber-400' : 'text-indigo-700 dark:text-indigo-300'}`}>
                                {effectivePrice === 0 ? '€0' : `€${effectivePrice.toFixed(effectivePrice % 1 === 0 ? 0 : 2)}${saleEntry?.isCustomPrice ? '*' : ''}`}
                                {globalPaymentMode === 'All' && saleEntry?.paymentMethod && (
                                  <span className={`block text-[7px] font-black uppercase mt-0.5 ${
                                    saleEntry.paymentMethod === 'Credit Card' ? 'text-blue-500' :
                                    saleEntry.paymentMethod === 'Agency Office' ? 'text-indigo-500' :
                                    'text-emerald-500'
                                  }`}>
                                    {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'CSH'}
                                  </span>
                                )}
                              </div>
                            ) : isSoldOtherMethod ? (
                              <div className="text-[8px] font-semibold mt-0.5 leading-none text-slate-400">
                                {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'Cash'}
                              </div>
                            ) : null}
                          </td>
                        );
                      })}

                      {/* Standalone Excursion Toggle Cells (44px+ Mobile Ergonomic Hit Target) */}
                      {activeExcursions.map(exc => {
                        const key = `${p.id}-${exc.id}`;
                        const saleEntry = salesMap[key];
                        const isSold = !!saleEntry;
                        const isSoldInCurrentMethod = isSold && (globalPaymentMode === 'All' || saleEntry.paymentMethod === globalPaymentMode);
                        const isSoldOtherMethod = isSold && globalPaymentMode !== 'All' && saleEntry.paymentMethod !== globalPaymentMode;
                        const coveringPkg = getCoveringPackage(p.id, exc.id);
                        const basePrice = exc.salePrice || exc.price || 35.0;
                        const effectivePrice = isSold ? saleEntry.unitPrice : getPassengerExcursionPrice(basePrice, p);

                        return (
                          <td 
                            key={exc.id}
                            data-testid={`matrix-exc-cell-${p.id}-${exc.id}`}
                            className={`py-1.5 px-1 min-w-[68px] sm:min-w-[84px] min-h-[44px] relative z-10 text-center cursor-pointer select-none touch-manipulation border-b border-r border-slate-200 dark:border-slate-800 ${
                              coveringPkg ? 'bg-indigo-50/30 dark:bg-indigo-950/20' : ''
                            } ${isSoldOtherMethod ? 'opacity-40 bg-slate-100/50 dark:bg-slate-800/30' : ''}`}
                            onClick={() => toggleSale(p, exc.id, basePrice)}
                            title={
                              isSoldOtherMethod
                                ? `${p.name} - ${exc.name}: Paid via "${saleEntry.paymentMethod}" (€${effectivePrice.toFixed(2)}). Click to switch to ${globalPaymentMode}.`
                                : coveringPkg 
                                  ? `${p.name} attendance covered by Tour Pack "${coveringPkg.name}"` 
                                  : `${p.name} - ${exc.name}: €${effectivePrice.toFixed(2)}${saleEntry?.isCustomPrice ? ' (Custom Price)' : ''} [${saleEntry?.paymentMethod || paxPayments[p.id] || 'Cash EUR'}]`
                            }
                          >
                            <button
                              type="button"
                              className={`w-8 h-8 sm:w-6 sm:h-6 rounded-lg sm:rounded-md inline-flex items-center justify-center transition-transform active:scale-90 touch-manipulation ${
                                isSoldInCurrentMethod 
                                  ? (p.isInfant ? 'bg-purple-600 text-white shadow-xs sm:scale-105' :
                                     p.isChild ? 'bg-rose-600 text-white shadow-xs sm:scale-105' :
                                     saleEntry?.paymentMethod === 'Credit Card' ? 'bg-blue-600 text-white shadow-xs sm:scale-105' :
                                     saleEntry?.paymentMethod === 'Agency Office' ? 'bg-indigo-600 text-white shadow-xs sm:scale-105' :
                                     'bg-emerald-600 text-white shadow-xs sm:scale-105') 
                                  : isSoldOtherMethod
                                    ? 'bg-slate-200 dark:bg-slate-700 text-slate-500 border border-dashed border-slate-400'
                                    : coveringPkg
                                      ? 'bg-indigo-100 dark:bg-indigo-950 text-indigo-600 dark:text-indigo-300 border border-indigo-300 dark:border-indigo-700'
                                      : 'bg-slate-100 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 text-transparent hover:border-slate-400'
                              }`}
                            >
                              {isSoldInCurrentMethod ? (
                                <Check className="w-4 h-4 sm:w-3.5 sm:h-3.5 stroke-[2.75] opacity-100 text-white" />
                              ) : isSoldOtherMethod ? (
                                <span className="text-[8px] sm:text-[7px] font-black uppercase tracking-tighter">
                                  {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'CSH'}
                                </span>
                              ) : coveringPkg ? (
                                <span className="text-[8px] font-black tracking-tighter">PACK</span>
                              ) : (
                                <Check className="w-4 h-4 sm:w-3.5 sm:h-3.5 stroke-[2.5] opacity-0" />
                              )}
                            </button>
                            {isSoldInCurrentMethod ? (
                              <div className={`text-[9px] font-bold mt-0.5 leading-none ${saleEntry?.isCustomPrice ? 'text-amber-600 dark:text-amber-400' : 'text-slate-600 dark:text-slate-300'}`}>
                                {effectivePrice === 0 ? '€0' : `€${effectivePrice.toFixed(effectivePrice % 1 === 0 ? 0 : 2)}${saleEntry?.isCustomPrice ? '*' : ''}`}
                                {globalPaymentMode === 'All' && saleEntry?.paymentMethod && (
                                  <span className={`block text-[7px] font-black uppercase mt-0.5 ${
                                    saleEntry.paymentMethod === 'Credit Card' ? 'text-blue-500' :
                                    saleEntry.paymentMethod === 'Agency Office' ? 'text-indigo-500' :
                                    'text-emerald-500'
                                  }`}>
                                    {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'CSH'}
                                  </span>
                                )}
                              </div>
                            ) : isSoldOtherMethod ? (
                              <div className="text-[8px] font-semibold mt-0.5 leading-none text-slate-400">
                                {saleEntry.paymentMethod === 'Credit Card' ? 'POS' : saleEntry.paymentMethod === 'Agency Office' ? 'PRE' : 'Cash'}
                              </div>
                            ) : coveringPkg ? (
                              <div className="text-[8px] font-bold mt-0.5 leading-none text-indigo-600 dark:text-indigo-400">
                                In Pack
                              </div>
                            ) : null}
                          </td>
                        );
                      })}

                      {/* Pax Total (Horizontal Row Sum) */}
                      <td className="py-1.5 px-1.5 text-center font-bold text-amber-600 dark:text-amber-400 bg-amber-50/20 dark:bg-amber-950/10 border-b border-slate-200 dark:border-slate-800">
                        €{paxTotal.toFixed(2)}
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
            {passengers.length > 0 && (
              <tfoot className="sticky bottom-0 z-30 bg-slate-100 dark:bg-slate-800 text-xs font-bold shadow-[0_-2px_6px_-2px_rgba(0,0,0,0.1)]">
                <tr>
                  <td
                    data-testid="matrix-footer-anchor"
                    className="py-2 px-2 sm:px-2.5 sticky bottom-0 left-0 bg-slate-100 dark:bg-slate-800 z-40 text-slate-800 dark:text-slate-100 shadow-[3px_0_6px_-2px_rgba(0,0,0,0.12)] border-t-2 border-r border-slate-300 dark:border-slate-700"
                  >
                    <div>Vertical Totals</div>
                    <div className="text-[9px] font-semibold text-emerald-700 dark:text-emerald-400">
                      {Math.abs(horizontalTotalSum - verticalTotalSum) < 0.01 ? 'Σ Rows === Σ Cols ✓' : 'Check Summary!'}
                    </div>
                  </td>
                  {activePackages.map(pkg => {
                    const col = verticalPkgTotals[pkg.id] || { qty: 0, total: 0 };
                    return (
                      <td key={`tf-pkg-${pkg.id}`} className="py-2 px-1 text-center bg-indigo-50 dark:bg-indigo-950 border-t-2 border-r border-slate-300 dark:border-slate-700">
                        <div className="text-[10px] text-indigo-700 dark:text-indigo-300">{col.qty} pax</div>
                        <div className="text-xs font-extrabold text-indigo-900 dark:text-indigo-100">€{col.total.toFixed(2)}</div>
                      </td>
                    );
                  })}
                  {activeExcursions.map(exc => {
                    const col = verticalExcTotals[exc.id] || { qty: 0, total: 0 };
                    return (
                      <td key={`tf-exc-${exc.id}`} className="py-2 px-1 text-center bg-slate-100 dark:bg-slate-800 border-t-2 border-r border-slate-300 dark:border-slate-700">
                        <div className="text-[10px] text-slate-500 dark:text-slate-400">{col.qty} pax</div>
                        <div className="text-xs font-extrabold text-slate-900 dark:text-slate-100">€{col.total.toFixed(2)}</div>
                      </td>
                    );
                  })}
                  <td className="py-2 px-1.5 text-center bg-emerald-100 dark:bg-emerald-950 text-emerald-900 dark:text-emerald-200 border-t-2 border-slate-300 dark:border-slate-700">
                    <div className="text-[10px]">{totalTickets} tix</div>
                    <div className="text-xs font-black">€{verticalTotalSum.toFixed(2)}</div>
                  </td>
                </tr>
              </tfoot>
            )}
          </table>
        </div>

        {/* ──── 5. REAL-TIME FINANCIAL SETTLEMENT SUMMARY BAR ──── */}
        {globalPaymentMode === 'All' ? (
          /* ── 5A. SLIM BREAKDOWN SUMMARY BAR (WHEN 'ALL' IS SELECTED) ── */
          <div id="summary-section-all" className="bg-slate-50 dark:bg-slate-900 px-3.5 py-2.5 sm:px-4 sm:py-3 border-t border-slate-200 dark:border-slate-800 space-y-2">
            
            {/* Top Row: Overall Totals & Action Button (Distinguishing Revenue vs Physical Cash) */}
            <div className="flex flex-col lg:flex-row lg:items-center justify-between gap-2.5 pb-2 border-b border-slate-200 dark:border-slate-800">
              <div className="flex items-center gap-2.5 sm:gap-4 flex-wrap text-xs">
                {/* Total Tickets */}
                <div className="flex items-center gap-1.5 bg-white dark:bg-slate-800 px-2.5 py-1 rounded-md border border-slate-200 dark:border-slate-700 shadow-2xs">
                  <span className="text-[10px] uppercase font-bold text-slate-500 dark:text-slate-400">Total Tickets:</span>
                  <span className="font-extrabold text-blue-600 dark:text-blue-400 text-xs sm:text-sm">{paymentBreakdown.totalTickets}</span>
                  <span className="text-[10px] text-slate-400">({paymentBreakdown.totalAdults} Ad • {paymentBreakdown.totalChildren} Chd • {paymentBreakdown.totalInfants} Inf)</span>
                </div>

                {/* Gross Revenue */}
                <div className="flex items-center gap-1.5 bg-emerald-50 dark:bg-emerald-950/40 px-2.5 py-1 rounded-md border border-emerald-200 dark:border-emerald-800 shadow-2xs">
                  <span className="text-[10px] uppercase font-bold text-emerald-700 dark:text-emerald-400">Total Gross Revenue:</span>
                  <span className="font-extrabold text-emerald-600 dark:text-emerald-300 text-xs sm:text-sm">
                    €{paymentBreakdown.totalGross.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                  </span>
                </div>

                {/* Guide Commission */}
                <div className="flex items-center gap-1.5 bg-amber-50 dark:bg-amber-950/40 px-2.5 py-1 rounded-md border border-amber-200 dark:border-amber-800 shadow-2xs">
                  <span className="text-[10px] uppercase font-bold text-amber-700 dark:text-amber-400">
                    Guide Comm ({(tourData?.guideCommissionRate || 10).toFixed(0)}%):
                  </span>
                  <span className="font-extrabold text-amber-600 dark:text-amber-300 text-xs sm:text-sm">
                    €{paymentBreakdown.totalCommission.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                  </span>
                </div>

                {/* PHYSICAL CASH TO OFFICE (Key Distinct KPI) */}
                <div className="flex items-center gap-1.5 bg-purple-50 dark:bg-purple-950/50 px-3 py-1 rounded-md border border-purple-300 dark:border-purple-800 shadow-2xs">
                  <span className="text-[10px] uppercase font-black text-purple-700 dark:text-purple-300">
                    💵 Physical Net Cash to Office:
                  </span>
                  <span className="font-black text-purple-600 dark:text-purple-200 text-sm sm:text-base">
                    €{paymentBreakdown.physicalCashNet.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                  </span>
                </div>
              </div>

              {/* Settlement Submit Action Button */}
              <div className="shrink-0 flex items-center gap-2">
                {(() => {
                  const wouldWipeServices = totalTickets === 0 && (reconciliation?.servicesRevenueTotal || 0) > 0;
                  const isAccountingClosed = !!tourData?.accountingClosed;
                  const isBlocked = submitting || wouldWipeServices || isAccountingClosed || totalTickets === 0;
                  return (
                    <button
                      type="button"
                      onClick={() => !isBlocked && setShowConfirmModal(true)}
                      disabled={isBlocked}
                      title={
                        isAccountingClosed
                          ? 'Accounting is closed for this tour.'
                          : wouldWipeServices
                            ? `Blocked: Submitting an empty matrix would wipe €${reconciliation?.servicesRevenueTotal.toFixed(2)} of Excursion Revenue from Services.`
                            : totalTickets === 0
                              ? 'Select at least one passenger excursion ticket before submitting settlement.'
                              : 'Review and submit Guide Settlement (updates Excursion Sales + Services AR/AP atomically)'
                      }
                      className={`px-4 py-2 rounded-lg font-semibold text-xs shadow-xs transition-all flex items-center justify-center gap-1.5 ${
                        isBlocked
                          ? 'bg-slate-400 dark:bg-slate-600 text-white opacity-60 cursor-not-allowed'
                          : isSettled
                            ? 'bg-emerald-600 text-white hover:bg-emerald-700 shadow-emerald-500/20 active:scale-95 cursor-pointer'
                            : 'bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white shadow-blue-500/20 active:scale-95 cursor-pointer'
                      }`}
                    >
                      {submitting ? (
                        <>
                          <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                          <span>Syncing...</span>
                        </>
                      ) : wouldWipeServices ? (
                        <>
                          <AlertTriangle className="w-3.5 h-3.5" />
                          <span>Empty Blocked</span>
                        </>
                      ) : isSettled ? (
                        <>
                          <CheckCircle2 className="w-3.5 h-3.5" />
                          <span>Re-Submit Settlement</span>
                        </>
                      ) : (
                        <>
                          <Check className="w-3.5 h-3.5" />
                          <span>Submit Guide Settlement</span>
                        </>
                      )}
                    </button>
                  );
                })()}
              </div>
            </div>

            {/* Bottom Row: Breakdown into Payment Methods (Cash EUR, Credit Card POS, Agency Office) */}
            <div className="grid grid-cols-1 sm:grid-cols-3 gap-2 text-xs">
              {/* 1. Cash EUR */}
              <div className="p-2 rounded-md border border-emerald-200 dark:border-emerald-900 bg-white dark:bg-slate-800/90 shadow-2xs">
                <div className="flex items-center justify-between pb-1 border-b border-emerald-100 dark:border-emerald-950">
                  <div className="flex items-center gap-1.5">
                    <Banknote className="w-3.5 h-3.5 text-emerald-600 dark:text-emerald-400" />
                    <span className="font-bold text-emerald-800 dark:text-emerald-300 text-[11px] uppercase tracking-wide">Cash EUR</span>
                  </div>
                  <span className="text-[10px] font-bold px-1.5 py-0.2 rounded bg-emerald-100 dark:bg-emerald-950 text-emerald-800 dark:text-emerald-300">
                    {paymentBreakdown.byMethod['Cash EUR'].tickets} tickets
                  </span>
                </div>
                <div className="mt-1 flex items-baseline justify-between text-xs">
                  <span className="text-[10px] text-slate-500 dark:text-slate-400">
                    Rev: <strong className="text-slate-800 dark:text-slate-200">€{paymentBreakdown.byMethod['Cash EUR'].grossRevenue.toFixed(2)}</strong>
                  </span>
                  <span className="text-[10px] text-amber-600 dark:text-amber-400">
                    Comm: -€{paymentBreakdown.byMethod['Cash EUR'].guideCommission.toFixed(2)}
                  </span>
                  <span className="font-black text-emerald-600 dark:text-emerald-400 text-xs">
                    Net Cash: €{paymentBreakdown.byMethod['Cash EUR'].netCash.toFixed(2)}
                  </span>
                </div>
              </div>

              {/* 2. Credit Card (POS) */}
              <div className="p-2 rounded-md border border-blue-200 dark:border-blue-900 bg-white dark:bg-slate-800/90 shadow-2xs">
                <div className="flex items-center justify-between pb-1 border-b border-blue-100 dark:border-blue-950">
                  <div className="flex items-center gap-1.5">
                    <CreditCard className="w-3.5 h-3.5 text-blue-600 dark:text-blue-400" />
                    <span className="font-bold text-blue-800 dark:text-blue-300 text-[11px] uppercase tracking-wide">Credit Card (POS)</span>
                  </div>
                  <span className="text-[10px] font-bold px-1.5 py-0.2 rounded bg-blue-100 dark:bg-blue-950 text-blue-800 dark:text-blue-300">
                    {paymentBreakdown.byMethod['Credit Card'].tickets} tickets
                  </span>
                </div>
                <div className="mt-1 flex items-baseline justify-between text-xs">
                  <span className="text-[10px] text-slate-500 dark:text-slate-400">
                    Rev: <strong className="text-slate-800 dark:text-slate-200">€{paymentBreakdown.byMethod['Credit Card'].grossRevenue.toFixed(2)}</strong>
                  </span>
                  <span className="text-[10px] text-amber-600 dark:text-amber-400">
                    Comm: €{paymentBreakdown.byMethod['Credit Card'].guideCommission.toFixed(2)}
                  </span>
                  <span className="font-bold text-blue-600 dark:text-blue-400 text-[10px]">
                    Non-Cash (Bank POS)
                  </span>
                </div>
              </div>

              {/* 3. Agency Office (Pre-paid) */}
              <div className="p-2 rounded-md border border-indigo-200 dark:border-indigo-900 bg-white dark:bg-slate-800/90 shadow-2xs">
                <div className="flex items-center justify-between pb-1 border-b border-indigo-100 dark:border-indigo-950">
                  <div className="flex items-center gap-1.5">
                    <Building2 className="w-3.5 h-3.5 text-indigo-600 dark:text-indigo-400" />
                    <span className="font-bold text-indigo-800 dark:text-indigo-300 text-[11px] uppercase tracking-wide">Agency Office (Pre-paid)</span>
                  </div>
                  <span className="text-[10px] font-bold px-1.5 py-0.2 rounded bg-indigo-100 dark:bg-indigo-950 text-indigo-800 dark:text-indigo-300">
                    {paymentBreakdown.byMethod['Agency Office'].tickets} tickets
                  </span>
                </div>
                <div className="mt-1 flex items-baseline justify-between text-xs">
                  <span className="text-[10px] text-slate-500 dark:text-slate-400">
                    Rev: <strong className="text-slate-800 dark:text-slate-200">€{paymentBreakdown.byMethod['Agency Office'].grossRevenue.toFixed(2)}</strong>
                  </span>
                  <span className="text-[10px] text-amber-600 dark:text-amber-400">
                    Comm: €{paymentBreakdown.byMethod['Agency Office'].guideCommission.toFixed(2)}
                  </span>
                  <span className="font-bold text-indigo-600 dark:text-indigo-400 text-[10px]">
                    Non-Cash (Pre-paid)
                  </span>
                </div>
              </div>
            </div>

          </div>
        ) : (
          /* ── 5B. FOCUSED SUMMARY BAR (WHEN SINGLE PAYMENT METHOD IS SELECTED) ── */
          <div id="summary-section-filtered" className="bg-slate-50 dark:bg-slate-900 p-3.5 sm:p-4 border-t border-slate-200 dark:border-slate-800 flex flex-col md:flex-row md:items-center justify-between gap-3">
            
            {/* Key Metric KPI Chips (Strictly Isolated to Active Method) */}
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 flex-1">
              <div className="bg-white dark:bg-slate-800 p-2.5 rounded-lg border border-slate-200 dark:border-slate-700 shadow-2xs">
                <div className="text-[10px] uppercase tracking-wider text-slate-500 dark:text-slate-400 font-semibold truncate">
                  Tickets ({globalPaymentMode})
                </div>
                <div className="text-base sm:text-lg font-bold text-blue-600 dark:text-blue-400 flex items-baseline gap-1">
                  <span>{totalTickets}</span> 
                  <span className="text-[10px] text-slate-400 font-normal">sold</span>
                </div>
                <div className="text-[10px] text-slate-500 dark:text-slate-400 font-normal mt-0.5 truncate">
                  {packageTicketsCount > 0 && <span className="text-indigo-600 font-bold mr-1">{packageTicketsCount} Packs •</span>}
                  {adultTickets} Ad • {childTickets} Chd • {infantTickets} Inf
                </div>
              </div>

              <div className="bg-white dark:bg-slate-800 p-2.5 rounded-lg border border-slate-200 dark:border-slate-700 shadow-2xs">
                <div className="text-[10px] uppercase tracking-wider text-slate-500 dark:text-slate-400 font-semibold truncate">
                  Revenue ({globalPaymentMode})
                </div>
                <div className="text-base sm:text-lg font-bold text-emerald-600 dark:text-emerald-400">
                  €{grossRevenue.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                </div>
              </div>

              <div className="bg-white dark:bg-slate-800 p-2.5 rounded-lg border border-amber-300 dark:border-amber-800 bg-amber-50/30 dark:bg-amber-950/20 shadow-2xs">
                <div className="text-[10px] uppercase tracking-wider text-amber-700 dark:text-amber-400 font-semibold truncate">
                  Commission ({(tourData?.guideCommissionRate || 10).toFixed(0)}%)
                </div>
                <div className="text-base sm:text-lg font-bold text-amber-600 dark:text-amber-400">
                  €{guideCommission.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                </div>
              </div>

              <div className="bg-white dark:bg-slate-800 p-2.5 rounded-lg border border-purple-300 dark:border-purple-800 bg-purple-50/30 dark:bg-purple-950/20 shadow-2xs">
                <div className="text-[10px] uppercase tracking-wider text-purple-700 dark:text-purple-400 font-semibold truncate">
                  {globalPaymentMode === 'Cash EUR' ? 'Net Cash to Office' : 'Settlement Type'}
                </div>
                <div className="text-base sm:text-lg font-bold text-purple-600 dark:text-purple-400">
                  {globalPaymentMode === 'Cash EUR'
                    ? `€${netCompanyAmount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
                    : globalPaymentMode === 'Credit Card'
                      ? 'POS Non-Cash'
                      : 'Pre-paid Non-Cash'}
                </div>
              </div>
            </div>

            {/* Action Button */}
            <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-2 shrink-0">
              {(() => {
                const wouldWipeServices = paymentBreakdown.totalTickets === 0 && (reconciliation?.servicesRevenueTotal || 0) > 0;
                const isAccountingClosed = !!tourData?.accountingClosed;
                const isBlocked = submitting || wouldWipeServices || isAccountingClosed || paymentBreakdown.totalTickets === 0;
                return (
                  <button
                    type="button"
                    onClick={() => !isBlocked && setShowConfirmModal(true)}
                    disabled={isBlocked}
                    title={
                      isAccountingClosed
                        ? 'Accounting is closed for this tour.'
                        : wouldWipeServices
                          ? `Blocked: Submitting an empty matrix would wipe €${reconciliation?.servicesRevenueTotal.toFixed(2)} of Excursion Revenue from Services.`
                          : paymentBreakdown.totalTickets === 0
                            ? 'Select at least one passenger excursion ticket before submitting settlement.'
                            : 'Review and submit Guide Settlement (updates Excursion Sales + Services AR/AP atomically)'
                    }
                    className={`px-4 py-2.5 rounded-lg font-semibold text-xs shadow-xs transition-all flex items-center justify-center gap-1.5 ${
                      isBlocked
                        ? 'bg-slate-400 dark:bg-slate-600 text-white opacity-60 cursor-not-allowed'
                        : isSettled
                          ? 'bg-emerald-600 text-white hover:bg-emerald-700 shadow-emerald-500/20 active:scale-95 cursor-pointer'
                          : 'bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white shadow-blue-500/20 active:scale-95 cursor-pointer'
                    }`}
                  >
                    {submitting ? (
                      <>
                        <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                        <span>Syncing...</span>
                      </>
                    ) : wouldWipeServices ? (
                      <>
                        <AlertTriangle className="w-3.5 h-3.5" />
                        <span>Empty Blocked</span>
                      </>
                    ) : isSettled ? (
                      <>
                        <CheckCircle2 className="w-3.5 h-3.5" />
                        <span>Re-Submit Settlement</span>
                      </>
                    ) : (
                      <>
                        <Check className="w-3.5 h-3.5" />
                        <span>Submit Guide Settlement</span>
                      </>
                    )}
                  </button>
                );
              })()}
            </div>

          </div>
        )}

        {/* ──── 5B. NON-DESTRUCTIVE SETTLEMENT CONFIRMATION MODAL ──── */}
        {showConfirmModal && (
          <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs flex items-center justify-center z-50 p-4">
            <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-700 shadow-2xl max-w-md w-full p-5 space-y-4">
              <div className="flex items-center justify-between border-b border-slate-100 dark:border-slate-800 pb-3">
                <div className="flex items-center gap-2">
                  <ShieldCheck className="w-5 h-5 text-blue-600 dark:text-blue-400" />
                  <h3 className="text-sm font-bold text-slate-900 dark:text-white">Confirm Guide Settlement &amp; Services Sync</h3>
                </div>
                <button type="button" onClick={() => setShowConfirmModal(false)} className="text-slate-400 hover:text-slate-600">
                  <X className="w-4 h-4" />
                </button>
              </div>

              <div className="space-y-2 text-xs text-slate-700 dark:text-slate-300">
                <div className="grid grid-cols-2 gap-2 bg-slate-50 dark:bg-slate-800/70 p-3 rounded-xl border border-slate-200 dark:border-slate-700">
                  <div>
                    <span className="text-[10px] text-slate-500 block">Tickets / Packs</span>
                    <strong className="text-sm text-blue-600 dark:text-blue-400">{paymentBreakdown.totalTickets} sold</strong>
                  </div>
                  <div>
                    <span className="text-[10px] text-slate-500 block">Horizontal === Vertical</span>
                    <strong className="text-sm text-emerald-600 dark:text-emerald-400">€{paymentBreakdown.totalGross.toFixed(2)} ✓</strong>
                  </div>
                  <div>
                    <span className="text-[10px] text-slate-500 block">Services Tab (Before)</span>
                    <strong>€{(reconciliation?.servicesRevenueTotal || 0).toFixed(2)}</strong>
                  </div>
                  <div>
                    <span className="text-[10px] text-slate-500 block">Services Tab (After)</span>
                    <strong className="text-emerald-700 dark:text-emerald-300">€{paymentBreakdown.totalGross.toFixed(2)}</strong>
                  </div>
                </div>

                {hiddenSalesCount > 0 && (
                  <div className="p-2.5 bg-blue-50 dark:bg-blue-950/40 border border-blue-200 dark:border-blue-800 rounded-lg text-[11px] text-blue-800 dark:text-blue-200">
                    Note: <strong>{hiddenSalesCount}</strong> persisted sale(s) in hidden columns will be safely preserved.
                  </div>
                )}

                {(reconciliation?.servicesRevenueTotal || 0) > paymentBreakdown.totalGross && (
                  <div className="p-2.5 bg-amber-50 dark:bg-amber-950/40 border border-amber-200 dark:border-amber-800 rounded-lg text-[11px] text-amber-900 dark:text-amber-200 flex items-start gap-2">
                    <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5 text-amber-600" />
                    <span>
                      Services Excursion Revenue will change from <strong>€{(reconciliation?.servicesRevenueTotal || 0).toFixed(2)}</strong> to <strong>€{paymentBreakdown.totalGross.toFixed(2)}</strong>. Both AR Revenue and AP Supplier Expense lines will be synced atomically.
                    </span>
                  </div>
                )}
              </div>

              <div className="flex justify-end gap-2 pt-2 border-t border-slate-100 dark:border-slate-800">
                <button
                  type="button"
                  onClick={() => setShowConfirmModal(false)}
                  className="px-4 py-2 rounded-xl border border-slate-200 dark:border-slate-700 text-xs font-semibold text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 cursor-pointer"
                >
                  Cancel
                </button>
                <button
                  type="button"
                  disabled={submitting}
                  onClick={handleSubmitSettlement}
                  className="px-4 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-xs font-bold flex items-center gap-1.5 shadow-sm cursor-pointer disabled:opacity-50"
                >
                  {submitting ? <RefreshCw className="w-3.5 h-3.5 animate-spin" /> : <Check className="w-3.5 h-3.5" />}
                  Confirm &amp; Sync Services
                </button>
              </div>
            </div>
          </div>
        )}

        {/* ──── 6. NOTIFICATION TOAST ──── */}
        {showToast && (
          <div className="p-3 bg-emerald-600 text-white text-xs font-medium text-center flex items-center justify-center gap-2 transition-all shadow-inner">
            <CheckCircle2 className="w-4 h-4" />
            <span>{toastMessage}</span>
          </div>
        )}

      </div>

      {/* ──── 7. DOCKED MOBILE STICKY FINANCIAL SUMMARY BAR & EXPANDABLE DRAWER (< 768px) ──── */}
      <div
        id="mobile-docked-summary-bar"
        data-testid="mobile-docked-summary-bar"
        className="md:hidden fixed bottom-0 left-0 right-0 z-40 bg-white/95 dark:bg-slate-900/95 backdrop-blur-md border-t border-slate-200 dark:border-slate-800 shadow-[0_-6px_20px_-4px_rgba(0,0,0,0.18)]"
      >
        {/* Expandable 3-Method Breakdown Drawer */}
        {mobileSummaryExpanded && (
          <div
            data-testid="mobile-summary-drawer"
            className="px-3 pt-3 pb-2.5 border-b border-slate-200 dark:border-slate-800 bg-slate-50/95 dark:bg-slate-900/95 space-y-2 max-h-[55vh] overflow-y-auto"
          >
            <div className="flex items-center justify-between text-[11px] font-bold text-slate-700 dark:text-slate-200">
              <span>Payment Method Breakdown ({globalPaymentMode})</span>
              <span className="text-amber-600 dark:text-amber-400">
                Comm ({(tourData?.guideCommissionRate || 10).toFixed(0)}%): €{paymentBreakdown.totalCommission.toFixed(2)}
              </span>
            </div>

            <div className="grid grid-cols-1 gap-1.5 text-xs">
              {/* Cash EUR */}
              <button
                type="button"
                onClick={() => handlePaymentModeChange(globalPaymentMode === 'Cash EUR' ? 'All' : 'Cash EUR')}
                className={`w-full text-left p-2 rounded-lg border transition-colors ${
                  globalPaymentMode === 'Cash EUR'
                    ? 'border-emerald-500 bg-emerald-50 dark:bg-emerald-950/50'
                    : 'border-emerald-200 dark:border-emerald-900 bg-white dark:bg-slate-800/90'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-bold text-emerald-700 dark:text-emerald-300 flex items-center gap-1.5 text-[11px]">
                    <Banknote className="w-3.5 h-3.5" /> Cash EUR ({paymentBreakdown.byMethod['Cash EUR'].tickets} tix)
                  </span>
                  <span className="font-black text-emerald-600 dark:text-emerald-400 text-xs">
                    Net Cash: €{paymentBreakdown.byMethod['Cash EUR'].netCash.toFixed(2)}
                  </span>
                </div>
                <div className="mt-0.5 flex items-center justify-between text-[10px] text-slate-500 dark:text-slate-400">
                  <span>Rev: €{paymentBreakdown.byMethod['Cash EUR'].grossRevenue.toFixed(2)}</span>
                  <span>Comm: -€{paymentBreakdown.byMethod['Cash EUR'].guideCommission.toFixed(2)}</span>
                </div>
              </button>

              {/* Credit Card (POS) */}
              <button
                type="button"
                onClick={() => handlePaymentModeChange(globalPaymentMode === 'Credit Card' ? 'All' : 'Credit Card')}
                className={`w-full text-left p-2 rounded-lg border transition-colors ${
                  globalPaymentMode === 'Credit Card'
                    ? 'border-blue-500 bg-blue-50 dark:bg-blue-950/50'
                    : 'border-blue-200 dark:border-blue-900 bg-white dark:bg-slate-800/90'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-bold text-blue-700 dark:text-blue-300 flex items-center gap-1.5 text-[11px]">
                    <CreditCard className="w-3.5 h-3.5" /> Credit Card POS ({paymentBreakdown.byMethod['Credit Card'].tickets} tix)
                  </span>
                  <span className="font-bold text-blue-600 dark:text-blue-400 text-xs">
                    €{paymentBreakdown.byMethod['Credit Card'].grossRevenue.toFixed(2)}
                  </span>
                </div>
                <div className="mt-0.5 flex items-center justify-between text-[10px] text-slate-500 dark:text-slate-400">
                  <span>Non-Cash (Bank POS)</span>
                  <span>Comm: €{paymentBreakdown.byMethod['Credit Card'].guideCommission.toFixed(2)}</span>
                </div>
              </button>

              {/* Agency Office (Pre-paid) */}
              <button
                type="button"
                onClick={() => handlePaymentModeChange(globalPaymentMode === 'Agency Office' ? 'All' : 'Agency Office')}
                className={`w-full text-left p-2 rounded-lg border transition-colors ${
                  globalPaymentMode === 'Agency Office'
                    ? 'border-indigo-500 bg-indigo-50 dark:bg-indigo-950/50'
                    : 'border-indigo-200 dark:border-indigo-900 bg-white dark:bg-slate-800/90'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-bold text-indigo-700 dark:text-indigo-300 flex items-center gap-1.5 text-[11px]">
                    <Building2 className="w-3.5 h-3.5" /> Agency Pre-paid ({paymentBreakdown.byMethod['Agency Office'].tickets} tix)
                  </span>
                  <span className="font-bold text-indigo-600 dark:text-indigo-400 text-xs">
                    €{paymentBreakdown.byMethod['Agency Office'].grossRevenue.toFixed(2)}
                  </span>
                </div>
                <div className="mt-0.5 flex items-center justify-between text-[10px] text-slate-500 dark:text-slate-400">
                  <span>Non-Cash (Agency Voucher)</span>
                  <span>Comm: €{paymentBreakdown.byMethod['Agency Office'].guideCommission.toFixed(2)}</span>
                </div>
              </button>
            </div>
          </div>
        )}

        {/* Compact Docked Footer Strip */}
        <div className="px-3 py-2 flex items-center justify-between gap-2">
          <button
            type="button"
            data-testid="mobile-summary-expand-btn"
            onClick={() => setMobileSummaryExpanded(prev => !prev)}
            className="flex items-center gap-1.5 text-left min-h-[40px] pr-1 cursor-pointer active:scale-95 transition-transform"
          >
            <div>
              <div className="text-[9px] uppercase font-bold text-purple-600 dark:text-purple-400 leading-none">
                💵 Net Cash
              </div>
              <div data-testid="mobile-docked-cash-value" className="text-sm font-black text-purple-700 dark:text-purple-300 leading-tight mt-0.5">
                €{paymentBreakdown.physicalCashNet.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
              </div>
            </div>
            <ChevronUp className={`w-4 h-4 text-slate-400 transition-transform ${mobileSummaryExpanded ? 'rotate-180' : ''}`} />
          </button>

          <div className="text-right">
            <div className="text-[9px] uppercase font-bold text-emerald-600 dark:text-emerald-400 leading-none">
              Revenue ({totalTickets} tix)
            </div>
            <div data-testid="mobile-docked-revenue-value" className="text-xs font-extrabold text-emerald-700 dark:text-emerald-300 leading-tight mt-0.5">
              €{grossRevenue.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
            </div>
          </div>

          {(() => {
            const wouldWipeServices = paymentBreakdown.totalTickets === 0 && (reconciliation?.servicesRevenueTotal || 0) > 0;
            const isAccountingClosed = !!tourData?.accountingClosed;
            const isBlocked = submitting || wouldWipeServices || isAccountingClosed || paymentBreakdown.totalTickets === 0;
            return (
              <button
                type="button"
                data-testid="mobile-docked-submit-btn"
                onClick={() => !isBlocked && setShowConfirmModal(true)}
                disabled={isBlocked}
                className={`min-h-[40px] px-3.5 py-2 rounded-xl font-bold text-xs shadow-sm transition-all flex items-center justify-center gap-1.5 shrink-0 ${
                  isBlocked
                    ? 'bg-slate-400 dark:bg-slate-600 text-white opacity-60 cursor-not-allowed'
                    : isSettled
                      ? 'bg-emerald-600 text-white hover:bg-emerald-700 active:scale-95 cursor-pointer'
                      : 'bg-gradient-to-r from-blue-600 to-indigo-600 text-white active:scale-95 cursor-pointer'
                }`}
              >
                {submitting ? (
                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                ) : (
                  <Check className="w-3.5 h-3.5" />
                )}
                <span>{isSettled ? 'Update' : 'Submit'}</span>
              </button>
            );
          })()}
        </div>
      </div>
    </div>
  );
}
