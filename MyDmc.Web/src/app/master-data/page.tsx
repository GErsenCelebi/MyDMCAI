"use client"
import React, { useEffect, useState, FormEvent, useRef, useCallback, useMemo } from 'react';
import { Search, Bell, LayoutDashboard, Users, CalendarDays, LineChart, Settings, Plus, X, Trash2, Edit2, Database, MapPin, Star, Phone, FileText, Truck, Clock, DollarSign, BarChart3, TrendingUp, Target, Activity, ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, Upload, FileSpreadsheet, CheckCircle2, AlertCircle, Download, Loader2, LayoutTemplate, Sparkles, RefreshCw, Package, Folder, Flag, ShieldCheck, Layers, ShieldAlert, Compass, Globe } from 'lucide-react';
import * as XLSX from 'xlsx';
import { getCurrentUser, getAuthHeaders, UserSession } from '@/lib/auth';
import { getApiUrl } from '@/lib/apiConfig';
import { useAuth } from '@/context/AuthContext';
import { useFeatureFlags, FEATURE_FLAGS } from '@/context/FeatureFlagsContext';
import EntityAuditHistorySection from '@/components/EntityAuditHistorySection';
import { DataTable, ColumnDef } from '@/components/common/DataTable';
import NumericInput from '@/components/ui/NumericInput';
import TourPacksPanel from './TourPacksPanel';
import ImportProjectItineraryModal, { ProjectItineraryImportSummary } from '@/components/projects/ImportProjectItineraryModal';

const API = getApiUrl();

type TabType = 'projectStatuses' | 'clients' | 'excelImport' | 'hotels' | 'guides' | 'transports' | 'drivers' | 'vendors' | 'excursions' | 'tourPacks' | 'tourStatuses' | 'serviceCategories' | 'aiKnowledge' | 'kpis' | 'featureFlags';

const MODULAR_TABLE_TABS: TabType[] = [
  'projectStatuses',
  'clients',
  'hotels',
  'guides',
  'transports',
  'drivers',
  'vendors',
  'excursions',
  'tourStatuses',
  'serviceCategories',
];

interface GenericData {
  id: number;
  [key: string]: any;
}

const TAB_CONFIG: Record<string, { title: string; icon: any; endpoint: string; fields: { key: string; label: string; type: string; optionsEndpoint?: string; optionLabel?: string; required?: boolean }[] }> = {
  projectStatuses: { title: 'Project Statuses', icon: Folder, endpoint: 'ProjectStatuses', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'orderIndex', label: 'Order Index', type: 'number' }] },
  clients: { title: 'Clients', icon: Users, endpoint: 'Clients', fields: [{ key: 'avatarUrl', label: 'Logo', type: 'image' }, { key: 'name', label: 'Name', type: 'text' }, { key: 'location', label: 'Location', type: 'text' }, { key: 'contactName', label: 'Contact Name', type: 'text' }, { key: 'contactRole', label: 'Contact Role', type: 'text' }, { key: 'phone', label: 'Phone', type: 'text' }, { key: 'email', label: 'Email', type: 'text' }] },
  hotels: { title: 'Hotels', icon: MapPin, endpoint: 'Hotels', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'location', label: 'Location', type: 'text' }, { key: 'contactName', label: 'Contact Name', type: 'text' }, { key: 'contactRole', label: 'Contact Role', type: 'text' }, { key: 'phone', label: 'Phone', type: 'text' }, { key: 'email', label: 'Email', type: 'text' }, { key: 'starRating', label: 'Star (1-5)', type: 'number' }, { key: 'singleRoomRate', label: 'Sgl Room (€)', type: 'number' }, { key: 'singlePaxRate', label: 'Sgl Pax (€)', type: 'number' }, { key: 'doubleRoomRate', label: 'Dbl Room (€)', type: 'number' }, { key: 'doublePaxRate', label: 'Dbl Pax (€)', type: 'number' }, { key: 'twinRoomRate', label: 'Twn Room (€)', type: 'number' }, { key: 'twinPaxRate', label: 'Twn Pax (€)', type: 'number' }, { key: 'tripleRoomRate', label: 'Trp Room (€)', type: 'number' }, { key: 'triplePaxRate', label: 'Trp Pax (€)', type: 'number' }, { key: 'dblEbRoomRate', label: 'Dbl+EB Room (€)', type: 'number' }, { key: 'dblEbPaxRate', label: 'Dbl+EB Pax (€)', type: 'number' }] },
  guides: { title: 'Guides', icon: Users, endpoint: 'Guides', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'language', label: 'Language', type: 'text' }, { key: 'phoneNumber', label: 'Phone Number', type: 'text' }, { key: 'dailyRate', label: 'Daily Rate (€)', type: 'number' }] },
  transports: { title: 'Transport', icon: Truck, endpoint: 'TransportCompanies', fields: [{ key: 'name', label: 'Company Name', type: 'text' }, { key: 'contactName', label: 'Contact Name', type: 'text' }, { key: 'contactRole', label: 'Contact Role', type: 'text' }, { key: 'phone', label: 'Phone', type: 'text' }, { key: 'email', label: 'Email', type: 'text' }, { key: 'fleetSize', label: 'Fleet Size', type: 'number' }] },
  drivers: { title: 'Drivers', icon: FileText, endpoint: 'Drivers', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'phoneNumber', label: 'Phone Number', type: 'text' }, { key: 'transportCompanyId', label: 'Transport Company', type: 'select', optionsEndpoint: 'TransportCompanies', optionLabel: 'name' }] },
  vendors: { title: 'Vendors', icon: Users, endpoint: 'Vendors', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'contactName', label: 'Contact Name', type: 'text' }, { key: 'contactRole', label: 'Contact Role', type: 'text' }, { key: 'phone', label: 'Phone', type: 'text' }, { key: 'email', label: 'Email', type: 'text' }, { key: 'serviceType', label: 'Service Type', type: 'text' }] },
  excursions: { title: 'Excursions', icon: Clock, endpoint: 'Excursions', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'type', label: 'Type', type: 'text' }, { key: 'timeSlotType', label: 'Slot Type (DayTrip/NightProgramme)', type: 'text', required: false }, { key: 'price', label: 'Cost (€)', type: 'number' }, { key: 'salePrice', label: 'Sale (€)', type: 'number' }, { key: 'tourCode', label: 'Tour Code', type: 'text', required: false }, { key: 'vendorId', label: 'Vendor', type: 'select', optionsEndpoint: 'Vendors', optionLabel: 'name', required: false }] },
  tourPacks: { title: 'Tour Packs / Bundles', icon: Package, endpoint: 'excursion-packages', fields: [] },
  tourStatuses: { title: 'Tour Statuses', icon: Clock, endpoint: 'TourStatuses', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'orderIndex', label: 'Order Index', type: 'number' }] },
  serviceCategories: { title: 'Service Categories', icon: Database, endpoint: 'ServiceCategories', fields: [{ key: 'name', label: 'Name', type: 'text' }, { key: 'classification', label: 'Classification', type: 'text' }, { key: 'isBase', label: 'Is Base', type: 'boolean' }, { key: 'isRevenue', label: 'Is Revenue', type: 'boolean' }, { key: 'isOperational', label: 'Is Operational', type: 'boolean' }, { key: 'isCost', label: 'Is Cost', type: 'boolean' }, { key: 'isExpandable', label: 'Is Expandable', type: 'boolean' }] },
  aiKnowledge: { title: 'AI Knowledge Base', icon: Sparkles, endpoint: 'AiKnowledgeItems', fields: [{ key: 'category', label: 'Category', type: 'text' }, { key: 'subTopic', label: 'Sub-Topic', type: 'text' }, { key: 'sourceFile', label: 'Source File', type: 'text' }, { key: 'questionPattern', label: 'Question Pattern', type: 'text' }, { key: 'keywords', label: 'Keywords', type: 'text' }, { key: 'answerMarkdown', label: 'Answer Markdown', type: 'text' }, { key: 'targetUrl', label: 'Target URL', type: 'text' }, { key: 'actionLabel', label: 'Action Label', type: 'text' }] },
  excelImport: { title: 'Excel Import', icon: FileSpreadsheet, endpoint: '', fields: [] },
  kpis: { title: 'KPIs', icon: BarChart3, endpoint: '', fields: [] },
  featureFlags: { title: 'Feature Flags', icon: Flag, endpoint: '', fields: [] },
};

interface SectionDef {
  label: string;
  icon: any;
  gradient: string;
  tabs: TabType[];
  adminOnly?: boolean;
}

const SECTIONS: SectionDef[] = [
  { label: 'Project Data', icon: Folder, gradient: 'from-blue-500 to-indigo-600', tabs: ['projectStatuses', 'clients', 'excelImport'] },
  { label: 'Tours Data', icon: FileText, gradient: 'from-emerald-500 to-teal-600', tabs: ['hotels', 'guides', 'transports', 'drivers', 'vendors', 'excursions', 'tourPacks', 'tourStatuses', 'serviceCategories'] },
  { label: 'AI Knowledge & SOPs', icon: Sparkles, gradient: 'from-amber-500 to-orange-600', tabs: ['aiKnowledge'] },
  { label: 'Reports & KPIs', icon: BarChart3, gradient: 'from-violet-500 to-purple-600', tabs: ['kpis'] },
  { label: 'Feature Flags', icon: Flag, gradient: 'from-cyan-500 to-indigo-600', tabs: ['featureFlags'], adminOnly: true },
];

/* ─── Helper: parse sheet to array of objects ─── */
function sheetToRows(wb: XLSX.WorkBook, name: string): Record<string, any>[] {
  const ws = wb.Sheets[name];
  if (!ws) return [];
  return XLSX.utils.sheet_to_json(ws, { defval: '' });
}

async function apiGet(ep: string) {
  const r = await fetch(`${API}/${ep}`, { cache: 'no-store', headers: getAuthHeaders() }); if (!r.ok) return [];
  const j = await r.json(); return Array.isArray(j) ? j : j.value || j.$values || [];
}
async function apiPost(ep: string, body: any) {
  const r = await fetch(`${API}/${ep}`, { method: 'POST', headers: { 'Content-Type': 'application/json', ...getAuthHeaders() }, body: JSON.stringify(body) });
  if (!r.ok) throw new Error(await r.text());
  return r.json();
}

function excelDateToISO(v: any): string {
  if (!v) return '';
  if (typeof v === 'number') {
    const d = XLSX.SSF.parse_date_code(v);
    return `${d.y}-${String(d.m).padStart(2,'0')}-${String(d.d).padStart(2,'0')}`;
  }
  const s = String(v);
  if (s.includes('-')) return s.slice(0, 10);
  if (s.includes('/')) { const p = s.split('/'); return `${p[2]}-${p[0].padStart(2,'0')}-${p[1].padStart(2,'0')}`; }
  return s;
}

/* ─── ExcelImportPanel Component ─── */
function ExcelImportPanel() {
  const { isEnabled } = useFeatureFlags();
  const fix77Enabled = isEnabled(FEATURE_FLAGS.Fix77_RoomingUploadAndHotelUiGuards);
  const [logs, setLogs] = useState<{ msg: string; type: 'info' | 'ok' | 'err' }[]>([]);
  const [importing, setImporting] = useState(false);
  const [fileName, setFileName] = useState('');
  const [summary, setSummary] = useState<Record<string, string | number>>({});
  const [hotelNoticeBanner, setHotelNoticeBanner] = useState<string | null>(null);
  const [targetRoomingTourCode, setTargetRoomingTourCode] = useState('');
  const fileRef = useRef<HTMLInputElement>(null);
  const logRef = useRef<HTMLDivElement>(null);

  const log = useCallback((msg: string, type: 'info' | 'ok' | 'err' = 'info') => {
    setLogs(prev => [...prev, { msg, type }]);
  }, []);

  useEffect(() => { logRef.current?.scrollTo(0, logRef.current.scrollHeight); }, [logs]);

  const handleUniversalImport = async (file: File, label: string = 'Excel', fieldMode: 'masterdata' | 'rooming' | 'sales' | 'dynamic' = 'dynamic') => {
    setImporting(true);
    setFileName(`[${label}] ${file.name}`);
    setHotelNoticeBanner(null);
    setLogs([{ msg: `🚀 Uploading ${label} workbook: ${file.name}...`, type: 'info' }]);
    const formData = new FormData();
    if (fieldMode === 'masterdata') {
      formData.append('masterdataFile', file);
    } else if (fieldMode === 'rooming') {
      formData.append('roomingFile', file);
      if (targetRoomingTourCode.trim()) {
        formData.append('targetTourCode', targetRoomingTourCode.trim());
      }
      if (fix77Enabled) {
        formData.append('autoGenerateHotels', 'false');
      }
    } else if (fieldMode === 'sales') {
      formData.append('salesFile', file);
    } else {
      formData.append('file', file);
    }

    try {
      const res = await fetch(`${API}/tourimport/import`, {
        method: 'POST',
        headers: getAuthHeaders(),
        body: formData
      });
      let data: any;
      const text = await res.text();
      try { data = JSON.parse(text); } catch { data = text; }

      if (res.ok) {
        const tourCode = data.tourCode || data.TourCode;
        const pax = data.pax ?? data.Pax ?? data.passengersCount ?? data.PassengersCount;
        const excCount = data.excursionCount ?? data.ExcursionCount ?? 0;
        const excSales = data.excursionSalesCount ?? data.ExcursionSalesCount ?? 0;
        const baseServices = data.baseServicesCount ?? data.BaseServicesCount ?? 0;
        const rev = data.totalRevenue ?? data.TotalRevenue ?? 0;
        const projectsCount = data.projectsCount ?? data.ProjectsCount ?? 0;
        const toursCount = data.toursCount ?? data.ToursCount ?? 0;
        const childAdjustments = data.childDiscountAdjustmentsCount ?? data.ChildDiscountAdjustmentsCount ?? 0;
        const warnings: string[] = data.reconciliationWarnings ?? data.ReconciliationWarnings ?? [];
        const horizontalTotal = data.horizontalTotal ?? data.HorizontalTotal ?? 0;
        const verticalTotal = data.verticalTotal ?? data.VerticalTotal ?? 0;
        const hotelsImportedCount = data.hotelsImportedCount ?? data.HotelsImportedCount ?? data.hotelsCount ?? data.HotelsCount;
        const hotelNotice: string = data.hotelNotice ?? data.HotelNotice ?? '';

        const summaryObj: Record<string, string | number> = {};
        if (tourCode) summaryObj.TourCode = tourCode;
        if (pax != null) summaryObj.Pax = pax;
        if (fix77Enabled && (fieldMode === 'rooming' || hotelsImportedCount !== undefined || hotelNotice)) {
          summaryObj['Hotels Imported'] = hotelsImportedCount ?? 0;
        }
        if (excSales > 0) summaryObj.ExcursionSales = excSales;
        if (baseServices > 0) summaryObj.BaseServices = baseServices;
        if (rev > 0) summaryObj.Revenue = `€${rev.toLocaleString()}`;
        if (childAdjustments > 0) summaryObj.Child50PctAdjusted = childAdjustments;
        if (projectsCount > 0) summaryObj.Projects = projectsCount;
        if (toursCount > 0) summaryObj.Tours = toursCount;
        setSummary(summaryObj);

        if (fix77Enabled && (fieldMode === 'rooming' || hotelNotice)) {
          const resolvedCount = hotelsImportedCount ?? 0;
          setHotelNoticeBanner(
            hotelNotice ||
            (resolvedCount === 0
              ? 'Hotels imported: 0 — Auto-generation is disabled for Rooming uploads. Add hotels manually on the Tour Services tab.'
              : `Hotels imported: ${resolvedCount}`)
          );
        }

        // Dispatch real-time update event
        if (typeof window !== 'undefined') {
          window.dispatchEvent(new CustomEvent('uno-erp-data-updated', {
            detail: { entity: 'import', action: 'bulk-import', result: data }
          }));
        }

        const successLogs: { msg: string; type: 'info' | 'ok' | 'err' }[] = [
          { msg: `🎉 ${data.message || 'Excel Import Committed Successfully!'}`, type: 'ok' }
        ];
        if (tourCode) {
          successLogs.push({ msg: `  👉 Target Tour: ${tourCode} (${pax ?? 0} Pax)`, type: 'ok' });
        }
        if (fix77Enabled && (fieldMode === 'rooming' || hotelsImportedCount !== undefined || hotelNotice)) {
          const resolvedCount = hotelsImportedCount ?? 0;
          successLogs.push({
            msg: `  👉 Hotels imported: ${resolvedCount}${hotelNotice ? ` (${hotelNotice})` : ' — add hotels manually in Tour Services.'}`,
            type: 'info'
          });
        }
        if (excSales > 0) {
          successLogs.push({ msg: `  👉 Excursion Sales: ${excSales} passenger tickets recorded across ${excCount} excursions (Horizontal €${horizontalTotal.toLocaleString()} === Vertical €${verticalTotal.toLocaleString()} ✓)`, type: 'ok' });
        } else if (fieldMode === 'sales' && excCount > 0) {
          successLogs.push({ msg: `  ⚠️ Warning: ${excCount} Excursion Services exist, but 0 passenger-level Excursion Sales were inserted.`, type: 'err' });
        }
        if (baseServices > 0) {
          successLogs.push({ msg: `  👉 Base Services: ${baseServices} invoiced fee & tax lines created`, type: 'ok' });
        }
        if (toursCount > 1 || projectsCount > 1) {
          successLogs.push({ msg: `  👉 Projects: ${projectsCount}, Tours: ${toursCount}`, type: 'ok' });
        }
        warnings.forEach(w => successLogs.push({ msg: `  ⚠️ ${w}`, type: 'info' }));
        setLogs(prev => [...prev, ...successLogs]);
      } else {
        const errorMsg = typeof data === 'string' ? data : (data?.error || data?.message || JSON.stringify(data));
        setLogs(prev => [...prev, { msg: `❌ Import Failed: ${errorMsg}`, type: 'err' }]);
      }
    } catch (err: any) {
      setLogs(prev => [...prev, { msg: `💥 Error: ${err.message}`, type: 'err' }]);
    }
    setImporting(false);
  };

  const handleFile = (file: File) => handleUniversalImport(file, 'Master Catalogs', 'masterdata');
  const handleTourRoomingFile = (file: File) => handleUniversalImport(file, 'Tour & Rooming', 'rooming');
  const handleTourSalesFile = (file: File) => handleUniversalImport(file, 'Tour Sales & Base Fees', 'sales');
  const roomingRef = useRef<HTMLInputElement>(null);
  const salesRef = useRef<HTMLInputElement>(null);
  const dynamicRef = useRef<HTMLInputElement>(null);
  const itineraryRef = useRef<HTMLInputElement>(null);
  const [showItineraryImportModal, setShowItineraryImportModal] = useState(false);
  const [itineraryImportFile, setItineraryImportFile] = useState<File | null>(null);
  const handleDynamicImportFile = (file: File) => handleUniversalImport(file, 'Dynamic Multi-Tour', 'dynamic');
  const handleItineraryImportFile = (file: File) => {
    setFileName(`[Project Itineraries] ${file.name}`);
    setLogs([{ msg: `🗺️ Opening aligned Project Itinerary importer for ${file.name}...`, type: 'info' }]);
    setItineraryImportFile(file);
    setShowItineraryImportModal(true);
  };
  const handleItineraryImported = (res?: ProjectItineraryImportSummary) => {
    if (!res) return;
    setSummary({
      Project: res.projectCode || `#${res.projectId}`,
      ItinerariesCreated: res.createdCount,
      ItinerariesUpdated: res.updatedCount,
    });
    setLogs(prev => [
      ...prev,
      {
        msg: `🎉 Imported ${res.createdCount} new / ${res.updatedCount} updated Project Itinerary(ies) into Project ${res.projectCode || `#${res.projectId}`} (TourServices untouched ✓).`,
        type: 'ok',
      },
    ]);
  };

  return (
    <div className="bg-slate-50 dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-hidden flex-1 p-6 space-y-6">
      <div className="flex items-center justify-between border-b border-slate-200 dark:border-slate-800 pb-4">
        <div>
          <h3 className="text-xl font-bold text-slate-800 dark:text-white">Excel Import Hub</h3>
          <p className="text-sm text-slate-500 dark:text-slate-400">Select the dedicated import section based on your Excel template type.</p>
        </div>
      </div>

      <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-6">
        {/* CARD 1: MASTER DATA */}
        <div className="bg-white dark:bg-slate-900 rounded-2xl p-6 shadow-sm border border-emerald-100 dark:border-emerald-900/40 flex flex-col justify-between hover:shadow-md transition-shadow">
          <div>
            <div className="flex items-center justify-between mb-3">
              <span className="p-2.5 bg-emerald-50 dark:bg-emerald-950/60 text-emerald-600 dark:text-emerald-400 rounded-xl font-bold text-xs uppercase tracking-wider">1. Master Catalogs</span>
              <a href="/templates/MasterData_Import_Template.xlsx" download className="p-2 text-xs font-semibold text-emerald-700 dark:text-emerald-400 hover:bg-emerald-50 dark:hover:bg-emerald-950/40 rounded-lg flex items-center gap-1 border border-emerald-200 dark:border-emerald-800">
                <Download className="w-3.5 h-3.5" /> Template
              </a>
            </div>
            <h4 className="font-bold text-slate-800 dark:text-white text-base mb-1">Master Data Import</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400 mb-4">Import Clients, Hotels, Guides, Transport Companies, Drivers, Excursions, and Projects.</p>
            <input ref={fileRef} type="file" accept=".xlsx,.xls,.csv" className="hidden" onChange={e => { if (e.target.files?.[0]) handleFile(e.target.files[0]); }} />
          </div>
          <div
            onClick={() => !importing && fileRef.current?.click()}
            onDragOver={e => { e.preventDefault(); e.stopPropagation(); }}
            onDrop={e => { e.preventDefault(); e.stopPropagation(); if (e.dataTransfer.files?.[0]) handleFile(e.dataTransfer.files[0]); }}
            className={`border-2 border-dashed rounded-xl p-5 text-center transition-all cursor-pointer ${importing ? 'border-emerald-300 dark:border-emerald-700 bg-emerald-50/20 dark:bg-emerald-950/20' : 'border-emerald-200 dark:border-emerald-800/80 hover:border-emerald-400 dark:hover:border-emerald-600 hover:bg-emerald-50/30 dark:hover:bg-emerald-950/30'}`}
          >
            <Upload className="w-6 h-6 text-emerald-500 mx-auto mb-2" />
            <span className="text-xs font-bold text-slate-700 dark:text-slate-200 block">Drop Master Excel</span>
            <span className="text-[10px] text-slate-400">or click to browse</span>
          </div>
        </div>

        {/* CARD 2: TOUR & ROOMING */}
        <div className="bg-white dark:bg-slate-900 rounded-2xl p-6 shadow-sm border border-indigo-100 dark:border-indigo-900/40 flex flex-col justify-between hover:shadow-md transition-shadow">
          <div>
            <div className="flex items-center justify-between mb-3">
              <span className="p-2.5 bg-indigo-50 dark:bg-indigo-950/60 text-indigo-600 dark:text-indigo-400 rounded-xl font-bold text-xs uppercase tracking-wider">2. Tour & Rooming</span>
              <a href={`${API}/tourtemplates/tour-import`} download className="p-2 text-xs font-semibold text-indigo-700 dark:text-indigo-400 hover:bg-indigo-50 dark:hover:bg-indigo-950/40 rounded-lg flex items-center gap-1 border border-indigo-200 dark:border-indigo-800">
                <Download className="w-3.5 h-3.5" /> Template
              </a>
            </div>
            <h4 className="font-bold text-slate-800 dark:text-white text-base mb-1">Tour & Rooming Import</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400 mb-3">
              {fix77Enabled
                ? 'Import Flights and Passenger Rooming Lists (.xlsx/.xls/.csv — hotels added manually on Tour Services).'
                : 'Import Flights, Passenger Rooming Lists, and Hotel Allocations.'}
            </p>
            <input
              type="text"
              value={targetRoomingTourCode}
              onChange={e => setTargetRoomingTourCode(e.target.value)}
              placeholder="Target Tour Code (optional if in filename)"
              className="w-full mb-3 px-3 py-1.5 text-xs rounded-lg border border-indigo-200 dark:border-indigo-800 bg-slate-50 dark:bg-slate-800 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-indigo-500"
            />
            <input ref={roomingRef} type="file" accept=".xlsx,.xls,.csv" className="hidden" onChange={e => { if (e.target.files?.[0]) handleTourRoomingFile(e.target.files[0]); }} />
          </div>
          <div
            onClick={() => !importing && roomingRef.current?.click()}
            onDragOver={e => { e.preventDefault(); e.stopPropagation(); }}
            onDrop={e => { e.preventDefault(); e.stopPropagation(); if (e.dataTransfer.files?.[0]) handleTourRoomingFile(e.dataTransfer.files[0]); }}
            className={`border-2 border-dashed rounded-xl p-5 text-center transition-all cursor-pointer ${importing ? 'border-indigo-300 dark:border-indigo-700 bg-indigo-50/20 dark:bg-indigo-950/20' : 'border-indigo-200 dark:border-indigo-800/80 hover:border-indigo-400 dark:hover:border-indigo-600 hover:bg-indigo-50/30 dark:hover:bg-indigo-950/30'}`}
          >
            <Upload className="w-6 h-6 text-indigo-500 mx-auto mb-2" />
            <span className="text-xs font-bold text-slate-700 dark:text-slate-200 block">Drop Rooming List Excel</span>
            <span className="text-[10px] text-slate-400">or click to browse</span>
          </div>
        </div>

        {/* CARD 3: TOUR SALES & BASE SERVICES */}
        <div className="bg-white dark:bg-slate-900 rounded-2xl p-6 shadow-sm border border-amber-100 dark:border-amber-900/40 flex flex-col justify-between hover:shadow-md transition-shadow">
          <div>
            <div className="flex items-center justify-between mb-3">
              <span className="p-2.5 bg-amber-50 dark:bg-amber-950/60 text-amber-600 dark:text-amber-400 rounded-xl font-bold text-xs uppercase tracking-wider">3. Tour Sales & Fees</span>
              <a href={`${API}/tourtemplates/sales-import`} download className="p-2 text-xs font-semibold text-amber-700 dark:text-amber-400 hover:bg-amber-50 dark:hover:bg-amber-950/40 rounded-lg flex items-center gap-1 border border-amber-200 dark:border-amber-800">
                <Download className="w-3.5 h-3.5" /> Template (v2)
              </a>
            </div>
            <h4 className="font-bold text-slate-800 dark:text-white text-base mb-1">Tour Sales & Base Fees</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400 mb-4">Import Excursion Sales Grid (Checkboxes) & Base Invoicing Fees.</p>
            <input ref={salesRef} type="file" accept=".xlsx,.xls" className="hidden" onChange={e => { if (e.target.files?.[0]) handleTourSalesFile(e.target.files[0]); }} />
          </div>
          <div
            onClick={() => !importing && salesRef.current?.click()}
            onDragOver={e => { e.preventDefault(); e.stopPropagation(); }}
            onDrop={e => { e.preventDefault(); e.stopPropagation(); if (e.dataTransfer.files?.[0]) handleTourSalesFile(e.dataTransfer.files[0]); }}
            className={`border-2 border-dashed rounded-xl p-5 text-center transition-all cursor-pointer ${importing ? 'border-amber-300 dark:border-amber-700 bg-amber-50/20 dark:bg-amber-950/20' : 'border-amber-200 dark:border-amber-800/80 hover:border-amber-400 dark:hover:border-amber-600 hover:bg-amber-50/30 dark:hover:bg-amber-950/30'}`}
          >
            <Upload className="w-6 h-6 text-amber-500 mx-auto mb-2" />
            <span className="text-xs font-bold text-slate-700 dark:text-slate-200 block">Drop Excursion Sales Excel</span>
            <span className="text-[10px] text-slate-400">or click to browse</span>
          </div>
        </div>
              {/* CARD 4: DYNAMIC MULTI-PROJECT & MULTI-TOUR */}
        <div className="bg-white dark:bg-slate-900 rounded-2xl p-6 shadow-sm border border-purple-100 dark:border-purple-900/40 flex flex-col justify-between hover:shadow-md transition-shadow">
          <div>
            <div className="flex items-center justify-between mb-3">
              <span className="p-2.5 bg-purple-50 dark:bg-purple-950/60 text-purple-600 dark:text-purple-400 rounded-xl font-bold text-xs uppercase tracking-wider">4. Multi-Tour ERP</span>
              <a href={`${API}/tourtemplates/dynamic-import`} download className="p-2 text-xs font-semibold text-purple-700 dark:text-purple-400 hover:bg-purple-50 dark:hover:bg-purple-950/40 rounded-lg flex items-center gap-1 border border-purple-200 dark:border-purple-800">
                <Download className="w-3.5 h-3.5" /> Template
              </a>
            </div>
            <h4 className="font-bold text-slate-800 dark:text-white text-base mb-1">Multi-Project & Tour Import</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400 mb-4">Batch import multiple Projects, Tours, Rooming Lists, Hotels, Guides, and Excursions with Tour Code correlation.</p>
            <input ref={dynamicRef} type="file" accept=".xlsx,.xls" className="hidden" onChange={e => { if (e.target.files?.[0]) handleDynamicImportFile(e.target.files[0]); }} />
          </div>
          <div
            onClick={() => !importing && dynamicRef.current?.click()}
            onDragOver={e => { e.preventDefault(); e.stopPropagation(); }}
            onDrop={e => { e.preventDefault(); e.stopPropagation(); if (e.dataTransfer.files?.[0]) handleDynamicImportFile(e.dataTransfer.files[0]); }}
            className={`border-2 border-dashed rounded-xl p-5 text-center transition-all cursor-pointer ${importing ? 'border-purple-300 dark:border-purple-700 bg-purple-50/20 dark:bg-purple-950/20' : 'border-purple-200 dark:border-purple-800/80 hover:border-purple-400 dark:hover:border-purple-600 hover:bg-purple-50/30 dark:hover:bg-purple-950/30'}`}
          >
            <Upload className="w-6 h-6 text-purple-500 mx-auto mb-2" />
            <span className="text-xs font-bold text-slate-700 dark:text-slate-200 block">Drop Dynamic Multi-Tour Excel</span>
            <span className="text-[10px] text-slate-400">or click to browse</span>
          </div>
        </div>

        {/* CARD 5: PROJECT ITINERARIES & ROUTE GUIDE (ALIGNED WITH ROUTE-GUIDE & AI ASSISTANT) */}
        <div
          data-testid="master-data-itinerary-import-card"
          className="bg-white dark:bg-slate-900 rounded-2xl p-6 shadow-sm border border-cyan-100 dark:border-cyan-900/40 flex flex-col justify-between hover:shadow-md transition-shadow"
        >
          <div>
            <div className="flex items-center justify-between mb-3">
              <span className="p-2.5 bg-cyan-50 dark:bg-cyan-950/60 text-cyan-700 dark:text-cyan-400 rounded-xl font-bold text-xs uppercase tracking-wider">5. Project Itineraries</span>
              <button
                type="button"
                onClick={() => {
                  setItineraryImportFile(null);
                  setShowItineraryImportModal(true);
                }}
                data-testid="master-data-open-itinerary-modal-btn"
                className="p-2 text-xs font-semibold text-cyan-700 dark:text-cyan-400 hover:bg-cyan-50 dark:hover:bg-cyan-950/40 rounded-lg flex items-center gap-1 border border-cyan-200 dark:border-cyan-800 cursor-pointer"
              >
                <Compass className="w-3.5 h-3.5" /> Open Wizard
              </button>
            </div>
            <h4 className="font-bold text-slate-800 dark:text-white text-base mb-1">Itinerary & Route-Guide Import</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400 mb-4">Import multi-sheet Excel (.xlsx/.csv) or poster (.jpeg) route guides into Project Itineraries with sheet matching & -V2 versioning.</p>
            <input
              ref={itineraryRef}
              type="file"
              accept=".xlsx,.xls,.csv,.jpg,.jpeg,.png,.webp,.pdf,.docx,.txt,.json"
              data-testid="master-data-itinerary-file-input"
              className="hidden"
              onChange={e => { if (e.target.files?.[0]) handleItineraryImportFile(e.target.files[0]); }}
            />
          </div>
          <div
            onClick={() => !importing && itineraryRef.current?.click()}
            onDragOver={e => { e.preventDefault(); e.stopPropagation(); }}
            onDrop={e => { e.preventDefault(); e.stopPropagation(); if (e.dataTransfer.files?.[0]) handleItineraryImportFile(e.dataTransfer.files[0]); }}
            className={`border-2 border-dashed rounded-xl p-5 text-center transition-all cursor-pointer ${importing ? 'border-cyan-300 dark:border-cyan-700 bg-cyan-50/20 dark:bg-cyan-950/20' : 'border-cyan-200 dark:border-cyan-800/80 hover:border-cyan-400 dark:hover:border-cyan-600 hover:bg-cyan-50/30 dark:hover:bg-cyan-950/30'}`}
          >
            <Upload className="w-6 h-6 text-cyan-500 mx-auto mb-2" />
            <span className="text-xs font-bold text-slate-700 dark:text-slate-200 block">Drop Route-Guide Excel / Poster</span>
            <span className="text-[10px] text-slate-400">or click to browse (.xlsx / .csv / .jpeg)</span>
          </div>
        </div>
      </div>

      <ImportProjectItineraryModal
        isOpen={showItineraryImportModal}
        onClose={() => {
          setShowItineraryImportModal(false);
          setItineraryImportFile(null);
        }}
        initialFile={itineraryImportFile}
        autoAnalyzeOnOpen={Boolean(itineraryImportFile)}
        onImported={handleItineraryImported}
      />

      {/* STATUS DISPLAY */}
      {importing && (
        <div className="p-4 bg-blue-50 border border-blue-200 rounded-xl flex items-center gap-3">
          <Loader2 className="w-5 h-5 text-blue-600 animate-spin" />
          <span className="text-sm font-bold text-blue-700">Uploading and processing {fileName}...</span>
        </div>
      )}

      {/* Hotel Import Notice Banner (Fix #77) */}
      {fix77Enabled && hotelNoticeBanner && (
        <div className="p-3.5 bg-indigo-50 dark:bg-indigo-950/40 border border-indigo-200 dark:border-indigo-800/70 rounded-xl flex items-center gap-2.5 text-xs font-semibold text-indigo-800 dark:text-indigo-200">
          <AlertCircle className="w-4 h-4 text-indigo-600 dark:text-indigo-400 shrink-0" />
          <span>{hotelNoticeBanner}</span>
        </div>
      )}

      {/* Summary badges */}
      {Object.keys(summary).length > 0 && (
        <div className="flex flex-wrap gap-2">
          {Object.entries(summary).map(([k, v]) => (
            <span key={k} className="px-3 py-1.5 bg-emerald-50 dark:bg-emerald-950/50 text-emerald-700 dark:text-emerald-300 text-xs font-bold rounded-full border border-emerald-200 dark:border-emerald-800">
              {k}: {v}
            </span>
          ))}
        </div>
      )}

      {/* Logs */}
      {logs.length > 0 && (
        <div ref={logRef} className="bg-slate-900 rounded-xl p-4 max-h-72 overflow-y-auto font-mono text-xs">
          {logs.map((l, i) => (
            <div key={i} className={l.type === 'ok' ? 'text-emerald-400 font-bold' : l.type === 'err' ? 'text-rose-400 font-bold' : 'text-slate-300'}>{l.msg}</div>
          ))}
        </div>
      )}
    </div>
  );
}

/* ─── FeatureFlagsAdminPanel Component (Administrators Only) ─── */
function FeatureFlagsAdminPanel() {
  const { items, modernizationItems, allItems, loading, refreshFlags, toggleFlag } = useFeatureFlags();
  const [categoryTab, setCategoryTab] = useState<'release' | 'modernization'>('release');
  const [layerFilter, setLayerFilter] = useState<'All' | 'Gateway' | 'Backend' | 'Frontend'>('All');
  const [togglingKey, setTogglingKey] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<{ text: string; type: 'ok' | 'err' } | null>(null);

  const activeCatalog = categoryTab === 'release' ? items : modernizationItems;
  const availableLayers: ('All' | 'Gateway' | 'Backend' | 'Frontend')[] =
    categoryTab === 'release'
      ? ['All', 'Backend', 'Frontend']
      : ['All', 'Gateway', 'Backend', 'Frontend'];

  const filteredItems = activeCatalog.filter(item => {
    if (layerFilter === 'All') return true;
    const itemLayer = String(item.layer || '').toLowerCase();
    if (layerFilter === 'Backend') {
      return itemLayer === 'backend' || itemLayer.includes('backend');
    }
    return itemLayer === layerFilter.toLowerCase();
  });

  const enabledCount = activeCatalog.filter(i => i.isEnabled).length;
  const totalAllEnabled = allItems.filter(i => i.isEnabled).length;

  const handleCategorySwitch = (nextTab: 'release' | 'modernization') => {
    setCategoryTab(nextTab);
    setLayerFilter('All');
    setStatusMessage(null);
  };

  const handleToggle = async (key: string, currentVal: boolean) => {
    setTogglingKey(key);
    setStatusMessage(null);
    const ok = await toggleFlag(key, !currentVal);
    if (ok) {
      setStatusMessage({
        text: `${key} ${!currentVal ? 'enabled' : 'disabled'} live.`,
        type: 'ok',
      });
    } else {
      setStatusMessage({
        text: `Failed to update ${key}. Verify Administrator permissions and API connectivity.`,
        type: 'err',
      });
    }
    setTogglingKey(null);
  };

  const getLayerBadgeClasses = (layer: string) => {
    const lower = layer.toLowerCase();
    if (lower === 'gateway') {
      return 'bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300 border-amber-200 dark:border-amber-800';
    }
    if (lower.includes('ai')) {
      return 'bg-violet-50 dark:bg-violet-950/60 text-violet-700 dark:text-violet-300 border-violet-200 dark:border-violet-800';
    }
    if (lower.includes('backend')) {
      return 'bg-purple-50 dark:bg-purple-950/60 text-purple-700 dark:text-purple-300 border-purple-200 dark:border-purple-800';
    }
    return 'bg-cyan-50 dark:bg-cyan-950/60 text-cyan-700 dark:text-cyan-300 border-cyan-200 dark:border-cyan-800';
  };

  return (
    <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 overflow-hidden flex-1 flex flex-col">
      <div className="px-6 py-4 bg-slate-50/80 dark:bg-slate-900/60 border-b border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <div className="p-2 rounded-xl bg-gradient-to-br from-cyan-500 to-indigo-600 text-white shadow-xs">
            <ShieldCheck className="w-4 h-4" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="text-sm font-bold text-slate-900 dark:text-white">Runtime Feature Flags</h3>
              <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-100 dark:bg-emerald-950/70 text-emerald-700 dark:text-emerald-300 border border-emerald-200 dark:border-emerald-800">
                {enabledCount} / {activeCatalog.length} Enabled
              </span>
              <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border border-slate-200 dark:border-slate-700">
                Unified Catalog: {totalAllEnabled} / {allItems.length} Active
              </span>
            </div>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              Live SQL kill-switches synced with <code className="font-mono text-[11px] text-indigo-600 dark:text-cyan-400">/api/featureflags</code> ({categoryTab === 'release' ? 'Release 29112026 Issues #72–#80 & UI' : 'Modernization Architecture Issues #102–#105'}).
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="inline-flex bg-slate-100 dark:bg-slate-900 p-0.5 rounded-lg border border-slate-200 dark:border-slate-700">
            {availableLayers.map(layer => (
              <button
                key={layer}
                type="button"
                onClick={() => setLayerFilter(layer)}
                className={`px-2.5 py-1 rounded-md text-xs font-semibold transition-all cursor-pointer ${
                  layerFilter === layer
                    ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-2xs'
                    : 'text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-200'
                }`}
              >
                {layer}
              </button>
            ))}
          </div>
          <button
            type="button"
            onClick={() => refreshFlags()}
            disabled={loading}
            className="flex items-center gap-1.5 px-3 py-1.5 bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200 rounded-lg text-xs font-semibold border border-slate-200 dark:border-slate-700 transition-colors cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            Refresh
          </button>
        </div>
      </div>

      {/* Category Switcher Bar: Release 29112026 Flags (12) | Modernization Architecture (6) */}
      <div className="px-6 py-3 bg-white dark:bg-[#1E293B] border-b border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
        <div className="inline-flex flex-wrap items-center gap-2">
          <button
            type="button"
            data-testid="feature-flags-tab-release"
            onClick={() => handleCategorySwitch('release')}
            className={`inline-flex items-center gap-2 px-3.5 py-1.5 rounded-xl text-xs font-bold transition-all cursor-pointer border ${
              categoryTab === 'release'
                ? 'bg-indigo-600 text-white border-indigo-600 shadow-xs'
                : 'bg-slate-50 dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
            }`}
          >
            <ShieldCheck className="w-3.5 h-3.5" />
            <span>Release 29112026 Flags ({items.length})</span>
          </button>

          <button
            type="button"
            data-testid="feature-flags-tab-modernization"
            onClick={() => handleCategorySwitch('modernization')}
            className={`inline-flex items-center gap-2 px-3.5 py-1.5 rounded-xl text-xs font-bold transition-all cursor-pointer border ${
              categoryTab === 'modernization'
                ? 'bg-gradient-to-r from-cyan-600 to-indigo-600 text-white border-cyan-600 shadow-xs'
                : 'bg-slate-50 dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800'
            }`}
          >
            <Layers className="w-3.5 h-3.5" />
            <span>Modernization Architecture ({modernizationItems.length})</span>
          </button>
        </div>

        {categoryTab === 'modernization' && (
          <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-amber-700 dark:text-amber-300 bg-amber-50 dark:bg-amber-950/40 border border-amber-200 dark:border-amber-800 px-2.5 py-1 rounded-lg">
            <ShieldAlert className="w-3.5 h-3.5 shrink-0" />
            Administrator-audited SQL toggles — safe fallbacks active when OFF
          </span>
        )}
      </div>

      {statusMessage && (
        <div
          className={`mx-6 mt-4 px-3.5 py-2.5 rounded-xl text-xs font-semibold border flex items-center justify-between ${
            statusMessage.type === 'ok'
              ? 'bg-emerald-50 dark:bg-emerald-950/40 text-emerald-800 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800'
              : 'bg-rose-50 dark:bg-rose-950/40 text-rose-800 dark:text-rose-300 border-rose-200 dark:border-rose-800'
          }`}
        >
          <span>{statusMessage.text}</span>
          <button type="button" onClick={() => setStatusMessage(null)} className="opacity-70 hover:opacity-100">
            <X className="w-3.5 h-3.5" />
          </button>
        </div>
      )}

      <div className="p-6 divide-y divide-slate-100 dark:divide-slate-800">
        {filteredItems.map(item => {
          const isBusy = togglingKey === item.key;

          return (
            <div
              key={item.key}
              className="py-3.5 first:pt-0 last:pb-0 flex flex-col sm:flex-row sm:items-center justify-between gap-3"
            >
              <div className="min-w-0 flex-1 space-y-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="px-2 py-0.5 rounded-md text-[10px] font-extrabold tracking-wide bg-indigo-50 dark:bg-indigo-950/70 text-indigo-700 dark:text-indigo-300 border border-indigo-200 dark:border-indigo-800">
                    {item.issueNumber}
                  </span>
                  <span
                    className={`px-2 py-0.5 rounded-md text-[10px] font-bold uppercase tracking-wider border ${getLayerBadgeClasses(
                      String(item.layer || '')
                    )}`}
                  >
                    {item.layer}
                  </span>
                  <code className="text-xs font-mono font-bold text-slate-800 dark:text-slate-100 break-all">
                    {item.key}
                  </code>
                  {item.displayName && (
                    <span className="text-xs font-semibold text-slate-500 dark:text-slate-400">
                      — {item.displayName}
                    </span>
                  )}
                  {categoryTab === 'modernization' && item.allowedRoles && (
                    <span className="px-2 py-0.5 rounded-md text-[10px] font-bold bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border border-slate-200 dark:border-slate-700">
                      Roles: {item.allowedRoles}
                    </span>
                  )}
                </div>
                <p className="text-xs text-slate-600 dark:text-slate-400 leading-relaxed">
                  {item.description}
                </p>
                {categoryTab === 'modernization' && item.safetyNote && (
                  <p className="text-[11px] font-medium text-amber-700 dark:text-amber-300/90 flex items-center gap-1.5">
                    <ShieldAlert className="w-3 h-3 shrink-0" />
                    <span>{item.safetyNote}</span>
                  </p>
                )}
                {(item.updatedBy || item.updatedAt) && (
                  <p className="text-[10px] text-slate-400 dark:text-slate-500">
                    Last updated{item.updatedBy ? ` by ${item.updatedBy}` : ''}{item.updatedAt ? ` · ${new Date(item.updatedAt).toLocaleString()}` : ''}
                  </p>
                )}
              </div>

              <div className="flex items-center gap-3 shrink-0 self-end sm:self-center">
                <span
                  className={`text-[11px] font-bold min-w-[44px] text-right ${
                    item.isEnabled ? 'text-emerald-600 dark:text-emerald-400' : 'text-slate-400 dark:text-slate-500'
                  }`}
                >
                  {item.isEnabled ? 'ON' : 'OFF'}
                </span>
                <button
                  type="button"
                  role="switch"
                  aria-checked={item.isEnabled}
                  aria-label={`Toggle ${item.key}`}
                  data-testid={`feature-flag-switch-${item.key}`}
                  disabled={isBusy}
                  onClick={() => handleToggle(item.key, item.isEnabled)}
                  className={`relative inline-flex h-6 w-11 items-center rounded-full transition-colors focus:outline-none focus:ring-2 focus:ring-indigo-500 focus:ring-offset-1 dark:focus:ring-offset-slate-900 cursor-pointer disabled:opacity-50 ${
                    item.isEnabled ? 'bg-emerald-500 dark:bg-emerald-500' : 'bg-slate-300 dark:bg-slate-700'
                  }`}
                >
                  <span
                    className={`inline-flex h-4 w-4 items-center justify-center transform rounded-full bg-white shadow transition-transform ${
                      item.isEnabled ? 'translate-x-6' : 'translate-x-1'
                    }`}
                  >
                    {isBusy && <Loader2 className="w-2.5 h-2.5 animate-spin text-indigo-600" />}
                  </span>
                </button>
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}

export default function MasterDataPage() {
  const [activeTab, setActiveTab] = useState<TabType>('projectStatuses');
  const [user, setUser] = useState<UserSession | null>(null);
  const { user: authUser } = useAuth();
  const { isEnabled: isFeatureFlagEnabled } = useFeatureFlags();
  const modularCrudEnabled = isFeatureFlagEnabled(FEATURE_FLAGS.ModularFrontendCrud);
  const isAdmin = ((authUser?.role || user?.role || '').toLowerCase() === 'administrator');
  const visibleSections = SECTIONS.filter(s => !s.adminOnly || isAdmin);

  useEffect(() => {
    setUser(getCurrentUser());
  }, []);
  const [data, setData] = useState<GenericData[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectOptions, setSelectOptions] = useState<Record<string, any[]>>({});
  const [collapsedSections, setCollapsedSections] = useState<Record<string, boolean>>({});
  const [searchQuery, setSearchQuery] = useState('');
  
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [editingItem, setEditingItem] = useState<GenericData | null>(null);
  const [formData, setFormData] = useState<Record<string, any>>({});

  const [pageSize, setPageSize] = useState<number>(25);
  const [currentPage, setCurrentPage] = useState<number>(1);

  // AI Knowledge Test Search Sandbox State
  const [testSearchQuery, setTestSearchQuery] = useState('');
  const [testSearchResults, setTestSearchResults] = useState<any[] | null>(null);
  const [isSearchingTest, setIsSearchingTest] = useState(false);

  // Sprint M11 (#70 — Track A): Unified [Hotels] Supplier Sync state
  const [hotelSourceFilter, setHotelSourceFilter] = useState<string>('ALL');
  const [hotelCityFilter, setHotelCityFilter] = useState<string>('');
  const [hotelRegionFilter, setHotelRegionFilter] = useState<string>('ALL');
  const [hotelSyncCapEnabled, setHotelSyncCapEnabled] = useState<boolean>(false);
  const [syncModalOpen, setSyncModalOpen] = useState<boolean>(false);
  const [syncRegionCode, setSyncRegionCode] = useState<string>('CENTRAL_EUROPE');
  const [syncCities, setSyncCities] = useState<string>('Prague, Vienna');
  const [syncProvider, setSyncProvider] = useState<string>('ALL');
  const [syncRunning, setSyncRunning] = useState<boolean>(false);
  const [syncResult, setSyncResult] = useState<any | null>(null);

  useEffect(() => {
    fetch(`${API}/tenant/plan-and-permissions`, { headers: getAuthHeaders() })
      .then(r => (r.ok ? r.json() : null))
      .then(d => {
        const caps = d?.effectiveCapabilities || {};
        setHotelSyncCapEnabled(Boolean(caps['Sourcing.MetadataHotelCatalogSync']));
      })
      .catch(() => setHotelSyncCapEnabled(false));
  }, []);

  const handleRunRegionalHotelSync = async () => {
    setSyncRunning(true);
    setSyncResult(null);
    try {
      const cities = syncCities.split(',').map(c => c.trim()).filter(Boolean);
      const res = await fetch(`${API}/hotels/supplier-sync`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({
          regionCode: syncRegionCode,
          cities: cities.length > 0 ? cities : undefined,
          starRatings: [3, 4, 5],
          provider: syncProvider
        })
      });
      const body = await res.json().catch(() => ({}));
      if (!res.ok) {
        setSyncResult({ error: body.error || `HTTP ${res.status}` });
      } else {
        setSyncResult(body);
        await fetchTabItems('hotels');
      }
    } catch (e: any) {
      setSyncResult({ error: e?.message || 'Sync failed.' });
    } finally {
      setSyncRunning(false);
    }
  };

  const handleTestSearch = async () => {
    if (!testSearchQuery.trim()) return;
    setIsSearchingTest(true);
    try {
      const res = await fetch(`${API}/aiknowledgeitems/test-search`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({ query: testSearchQuery.trim() })
      });
      if (res.ok) {
        const results = await res.json();
        setTestSearchResults(results);
      } else {
        alert('Test search failed');
      }
    } catch (e) {
      alert('Error performing test search');
    } finally {
      setIsSearchingTest(false);
    }
  };

  const fetchTabItems = async (tab: TabType) => {
    setLoading(true);
    setCurrentPage(1);
    setSearchQuery('');
    try {
      const config = TAB_CONFIG[tab];
      if (config.endpoint) {
        const res = await fetch(`/api/${config.endpoint}`, { cache: 'no-store', headers: getAuthHeaders() });
        if (res.ok) {
          const result = await res.json();
          setData(result);
        } else {
          setData([]);
        }
      } else {
        setData([]);
      }

      // Fetch options for select fields
      const newSelectOptions: Record<string, any[]> = {};
      for (const field of config.fields) {
        if (field.type === 'select' && (field as any).optionsEndpoint) {
          const optRes = await fetch(`/api/${(field as any).optionsEndpoint}`, { cache: 'no-store', headers: getAuthHeaders() });
          if (optRes.ok) {
            newSelectOptions[field.key] = await optRes.json();
          }
        }
      }
      setSelectOptions(newSelectOptions);

    } catch (err) {
      console.error(err);
      setData([]);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchTabItems(activeTab);
  }, [activeTab]);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    const endpoint = TAB_CONFIG[activeTab].endpoint;
    const url = editingItem 
      ? `/api/${endpoint}/${editingItem.id}` 
      : `/api/${endpoint}`;
    
    const method = editingItem ? 'PUT' : 'POST';
    const body = editingItem ? { ...formData, id: editingItem.id } : formData;

    try {
      const res = await fetch(url, {
        method,
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify(body)
      });

      if (res.ok) {
        setIsModalOpen(false);
        fetchTabItems(activeTab);
      } else {
        console.error("API error");
        setIsModalOpen(false);
      }
    } catch (err) {
      console.error(err);
      setIsModalOpen(false);
    }
  };

  const handleDelete = async (id: number) => {
    if (!confirm('Are you sure you want to delete this record?')) return;
    const endpoint = TAB_CONFIG[activeTab].endpoint;
    try {
      const res = await fetch(`/api/${endpoint}/${id}`, { method: 'DELETE', headers: getAuthHeaders() });
      if (res.ok) {
        fetchTabItems(activeTab);
      }
    } catch (err) {
      console.error(err);
    }
  };

  const openModal = (item?: GenericData) => {
    const config = TAB_CONFIG[activeTab];
    const counterpartyKeys = ['clients', 'hotels', 'transports', 'guides', 'vendors'];
    const isCp = counterpartyKeys.includes(activeTab);
    if (item) {
      setEditingItem(item);
      const initialData: Record<string, any> = {};
      config.fields.forEach(f => initialData[f.key] = item[f.key]);
      if (isCp) {
        initialData.defaultCurrency = item.defaultCurrency || 'EUR';
        initialData.paymentTermsDays = item.paymentTermsDays ?? 14;
        initialData.depositPct = item.depositPct ?? (activeTab === 'guides' ? 0 : 30);
        initialData.depositDueDaysBeforeArrival = item.depositDueDaysBeforeArrival ?? (activeTab === 'hotels' ? 45 : activeTab === 'guides' ? 0 : 30);
        initialData.balanceDueDaysBeforeArrival = item.balanceDueDaysBeforeArrival ?? (activeTab === 'guides' ? -7 : activeTab === 'hotels' ? 14 : 7);
        initialData.bankAccountIban = item.bankAccountIban || '';
        initialData.bankSwiftBic = item.bankSwiftBic || '';
        initialData.vatNumber = item.vatNumber || '';
        if (activeTab === 'clients') initialData.creditLimitEur = item.creditLimitEur ?? null;
      }
      setFormData(initialData);
    } else {
      setEditingItem(null);
      const initialData: Record<string, any> = {};
      config.fields.forEach(f => {
        if (f.type === 'select') initialData[f.key] = null;
        else if (f.type === 'number') initialData[f.key] = 0;
        else if (f.type === 'boolean') initialData[f.key] = false;
        else initialData[f.key] = '';
      });
      if (isCp) {
        initialData.defaultCurrency = 'EUR';
        initialData.paymentTermsDays = 14;
        initialData.depositPct = activeTab === 'guides' ? 0 : 30;
        initialData.depositDueDaysBeforeArrival = activeTab === 'hotels' ? 45 : activeTab === 'guides' ? 0 : 30;
        initialData.balanceDueDaysBeforeArrival = activeTab === 'guides' ? -7 : activeTab === 'hotels' ? 14 : 7;
        initialData.bankAccountIban = '';
        initialData.bankSwiftBic = '';
        initialData.vatNumber = '';
        if (activeTab === 'clients') initialData.creditLimitEur = null;
      }
      setFormData(initialData);
    }
    setIsModalOpen(true);
  };

  const currentConfig = TAB_CONFIG[activeTab];
  const isModularTableTab = modularCrudEnabled && MODULAR_TABLE_TABS.includes(activeTab);

  const modularColumns = useMemo<ColumnDef<GenericData>[]>(() => {
    const fieldCols: ColumnDef<GenericData>[] = currentConfig.fields.map((f) => {
      if (f.type === 'select') {
        const optionLabelKey = f.optionLabel || 'name';
        return {
          key: f.key,
          header: f.label,
          sortable: true,
          exportValue: (row: GenericData) => {
            const match = selectOptions[f.key]?.find((opt) => opt.id === row[f.key]);
            return match ? match[optionLabelKey] : (row[f.key] ?? '');
          },
          render: (row: GenericData) => {
            const match = selectOptions[f.key]?.find((opt) => opt.id === row[f.key]);
            return <span className="font-medium">{match ? match[optionLabelKey] : (row[f.key] ?? '—')}</span>;
          },
        };
      }

      if (f.type === 'image') {
        return {
          key: f.key,
          header: f.label,
          sortable: false,
          exportValue: (row: GenericData) => row[f.key] ?? '',
          render: (row: GenericData) =>
            row[f.key] ? (
              <img
                src={`/${row[f.key]}`}
                alt="Logo"
                className="w-9 h-9 rounded-full object-cover border border-slate-200 dark:border-slate-700"
                onError={(e) => {
                  e.currentTarget.src = 'https://via.placeholder.com/40?text=No+Logo';
                }}
              />
            ) : (
              <span className="text-slate-400">—</span>
            ),
        };
      }

      if (f.type === 'boolean') {
        return {
          key: f.key,
          header: f.label,
          sortable: true,
          format: 'badge',
          exportValue: (row: GenericData) => (row[f.key] ? 'Yes' : 'No'),
        };
      }

      if (f.type === 'number') {
        const isCurrency = f.label.includes('€');
        return {
          key: f.key,
          header: f.label,
          sortable: true,
          format: isCurrency ? 'currency' : 'text',
          align: 'right',
        };
      }

      return {
        key: f.key,
        header: f.label,
        sortable: true,
        format: 'text',
      };
    });

    fieldCols.push({
      key: '__actions',
      header: 'Actions',
      sortable: false,
      align: 'right',
      render: (row: GenericData) => (
        <div className="inline-flex items-center justify-end gap-1">
          <button
            type="button"
            onClick={(e) => {
              e.stopPropagation();
              openModal(row);
            }}
            className="text-blue-600 dark:text-blue-400 hover:text-blue-900 dark:hover:text-blue-300 p-1.5 rounded-lg hover:bg-blue-50 dark:hover:bg-slate-800 transition-colors"
            title={`Edit ${currentConfig.title}`}
          >
            <Edit2 className="w-4 h-4" />
          </button>
          <button
            type="button"
            onClick={(e) => {
              e.stopPropagation();
              handleDelete(row.id);
            }}
            className="text-red-600 dark:text-red-400 hover:text-red-900 dark:hover:text-red-300 p-1.5 rounded-lg hover:bg-red-50 dark:hover:bg-slate-800 transition-colors"
            title={`Delete ${currentConfig.title}`}
          >
            <Trash2 className="w-4 h-4" />
          </button>
        </div>
      ),
    });

    return fieldCols;
  }, [currentConfig, selectOptions]);

  return (
    <>
        <header className="bg-white/95 dark:bg-[#0F172A]/95 backdrop-blur-md border-b border-slate-200 dark:border-slate-800 shrink-0 z-20 sticky top-0 shadow-2xs">
          {/* Top Tier: Title, Section Category Menu (from 2nd SS), Bell */}
          <div className="min-h-12 py-2 md:py-0 md:h-12 px-3 md:px-6 flex flex-wrap md:flex-nowrap items-center justify-between gap-2 md:gap-4">
            {/* Page Title */}
            <div className="flex items-center gap-2.5 shrink-0">
              <div className="p-1 bg-gradient-to-br from-blue-500 to-indigo-600 rounded shadow-xs">
                <Database className="w-3.5 h-3.5 text-white" />
              </div>
              <h1 className="text-sm font-bold text-slate-900 dark:text-white tracking-tight">Master Data</h1>
            </div>

            {/* Category Navigation Menu (from 2nd SS) */}
            <div className="flex items-center gap-1.5 bg-slate-100/90 dark:bg-slate-900/90 p-1 rounded-xl border border-slate-200/60 dark:border-slate-800 shadow-2xs max-w-full overflow-x-auto no-scrollbar">
              {visibleSections.map((section) => {
                const SectionIcon = section.icon;
                const hasActiveTab = section.tabs.includes(activeTab);
                return (
                  <button
                    key={section.label}
                    onClick={() => {
                      if (!hasActiveTab) setActiveTab(section.tabs[0]);
                    }}
                    className={`flex items-center gap-2 px-3.5 py-1.5 rounded-lg text-xs font-bold transition-all duration-150 cursor-pointer shrink-0 ${
                      hasActiveTab
                        ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs ring-1 ring-slate-200/70 dark:ring-slate-700'
                        : 'text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-200 hover:bg-white/60 dark:hover:bg-slate-800/60'
                    }`}
                  >
                    <div className={`p-0.5 bg-gradient-to-br ${section.gradient} rounded ${hasActiveTab ? 'shadow-2xs opacity-100' : 'opacity-70'}`}>
                      <SectionIcon className="w-3 h-3 text-white" />
                    </div>
                    <span>{section.label}</span>
                  </button>
                );
              })}
            </div>

            {/* Notification Bell */}
            <div className="flex items-center justify-end shrink-0">
              <button suppressHydrationWarning className="relative p-1.5 text-slate-400 hover:text-blue-600 dark:hover:text-blue-400 transition-colors bg-slate-50 dark:bg-slate-800 rounded-full hover:bg-blue-50 dark:hover:bg-slate-700">
                <Bell className="w-4 h-4" />
              </button>
            </div>
          </div>

          {/* Sub-Tier: Active section sub-tabs */}
          {visibleSections.filter(s => s.tabs.includes(activeTab)).map(section => (
            <div key={section.label} className="px-6 py-2 bg-slate-50/70 dark:bg-slate-900/70 border-t border-slate-100 dark:border-slate-800 flex items-center gap-1.5 overflow-x-auto">
              {section.tabs.map((key) => {
                const isActive = activeTab === key;
                const config = TAB_CONFIG[key];
                const Icon = config.icon;
                return (
                  <button
                    key={key}
                    onClick={() => setActiveTab(key)}
                    className={`flex items-center px-3 py-1 font-semibold text-xs rounded-lg transition-all shrink-0 cursor-pointer ${
                      isActive
                        ? 'bg-white dark:bg-slate-800 text-blue-700 dark:text-blue-400 shadow-2xs border border-blue-200 dark:border-blue-900/60'
                        : 'text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-200 hover:bg-slate-200/50 dark:hover:bg-slate-800/50'
                    }`}
                  >
                    <Icon className="w-3.5 h-3.5 mr-1.5" />
                    {config.title}
                  </button>
                );
              })}
            </div>
          ))}
        </header>

        <div className="flex-1 overflow-auto p-4 md:p-6 flex flex-col bg-slate-50/50 dark:bg-[#0B0F19] relative">
          <div className="absolute top-0 left-0 w-full h-96 bg-gradient-to-b from-blue-50/50 dark:from-blue-950/20 to-transparent pointer-events-none"></div>

          <div className="w-full px-2 md:px-4 mx-auto flex-1 flex flex-col relative z-0">

            {activeTab === 'featureFlags' && isAdmin ? (
              <FeatureFlagsAdminPanel />
            ) : activeTab === 'tourPacks' ? (
              <TourPacksPanel />
            ) : activeTab === 'excelImport' ? (
              <ExcelImportPanel />
            ) : activeTab === 'kpis' ? (
              <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 overflow-hidden flex-1">
                <div className="p-8">
                  <div className="grid grid-cols-1 md:grid-cols-3 gap-6 mb-8">
                    {/* KPI Cards */}
                    <div className="bg-gradient-to-br from-blue-50 to-indigo-50 dark:from-blue-950/40 dark:to-indigo-950/40 rounded-2xl p-6 border border-blue-100 dark:border-blue-900/50">
                      <div className="flex items-center gap-3 mb-3">
                        <div className="p-2 bg-blue-500 rounded-xl">
                          <Folder className="w-5 h-5 text-white" />
                        </div>
                        <span className="text-sm font-semibold text-slate-600 dark:text-slate-300">Active Projects</span>
                      </div>
                      <p className="text-3xl font-extrabold text-slate-900 dark:text-white">—</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">Total active projects</p>
                    </div>
                    <div className="bg-gradient-to-br from-emerald-50 to-teal-50 dark:from-emerald-950/40 dark:to-teal-950/40 rounded-2xl p-6 border border-emerald-100 dark:border-emerald-900/50">
                      <div className="flex items-center gap-3 mb-3">
                        <div className="p-2 bg-emerald-500 rounded-xl">
                          <TrendingUp className="w-5 h-5 text-white" />
                        </div>
                        <span className="text-sm font-semibold text-slate-600 dark:text-slate-300">Total Revenue</span>
                      </div>
                      <p className="text-3xl font-extrabold text-slate-900 dark:text-white">—</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">Across all confirmed tours</p>
                    </div>
                    <div className="bg-gradient-to-br from-violet-50 to-purple-50 dark:from-violet-950/40 dark:to-purple-950/40 rounded-2xl p-6 border border-violet-100 dark:border-violet-900/50">
                      <div className="flex items-center gap-3 mb-3">
                        <div className="p-2 bg-violet-500 rounded-xl">
                          <Target className="w-5 h-5 text-white" />
                        </div>
                        <span className="text-sm font-semibold text-slate-600 dark:text-slate-300">Conversion Rate</span>
                      </div>
                      <p className="text-3xl font-extrabold text-slate-900 dark:text-white">—</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">Proposals → Confirmed</p>
                    </div>
                  </div>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
                    <div className="bg-gradient-to-br from-amber-50 to-orange-50 dark:from-amber-950/40 dark:to-orange-950/40 rounded-2xl p-6 border border-amber-100 dark:border-amber-900/50">
                      <div className="flex items-center gap-3 mb-3">
                        <div className="p-2 bg-amber-500 rounded-xl">
                          <Activity className="w-5 h-5 text-white" />
                        </div>
                        <span className="text-sm font-semibold text-slate-600 dark:text-slate-300">Tours In Progress</span>
                      </div>
                      <p className="text-3xl font-extrabold text-slate-900 dark:text-white">—</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">Currently running tours</p>
                    </div>
                    <div className="bg-gradient-to-br from-rose-50 to-pink-50 dark:from-rose-950/40 dark:to-pink-950/40 rounded-2xl p-6 border border-rose-100 dark:border-rose-900/50">
                      <div className="flex items-center gap-3 mb-3">
                        <div className="p-2 bg-rose-500 rounded-xl">
                          <DollarSign className="w-5 h-5 text-white" />
                        </div>
                        <span className="text-sm font-semibold text-slate-600 dark:text-slate-300">Avg. Service Cost</span>
                      </div>
                      <p className="text-3xl font-extrabold text-slate-900 dark:text-white">—</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">Per tour average</p>
                    </div>
                  </div>
                  <div className="mt-8 p-6 bg-slate-50 dark:bg-slate-900 rounded-2xl border border-dashed border-slate-300 dark:border-slate-700 text-center">
                    <BarChart3 className="w-10 h-10 text-slate-300 dark:text-slate-600 mx-auto mb-3" />
                    <h3 className="text-sm font-bold text-slate-600 dark:text-slate-300 mb-1">Detailed Reports Coming Soon</h3>
                    <p className="text-xs text-slate-400">Revenue breakdowns, occupancy rates, service utilization charts, and more will be available here.</p>
                  </div>
                </div>
              </div>
            ) : isModularTableTab ? (
              <DataTable<GenericData>
                data={data}
                columns={modularColumns}
                loading={loading}
                searchPlaceholder={`Search ${currentConfig.title} by any field...`}
                exportFileName={`uno_erp_${activeTab}`}
                paginated={true}
                initialPageSize={pageSize}
                emptyTitle={`No matching ${currentConfig.title} found`}
                headerMeta={
                  <span
                    data-testid="modular-crud-badge"
                    className="hidden sm:inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[10px] font-bold uppercase tracking-wider bg-cyan-50 dark:bg-cyan-950/60 text-cyan-700 dark:text-cyan-300 border border-cyan-200 dark:border-cyan-800"
                  >
                    <Layers className="w-3 h-3" />
                    Modular CRUD
                  </span>
                }
                actionButton={
                  <button
                    type="button"
                    onClick={() => openModal()}
                    className="flex items-center px-3.5 py-2 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white font-semibold rounded-xl shadow-sm transition-all text-xs cursor-pointer"
                  >
                    <Plus className="w-4 h-4 mr-1.5" /> Add {currentConfig.title}
                  </button>
                }
              />
            ) : loading ? (
              <div className="flex justify-center items-center py-20">
                <div className="animate-spin rounded-full h-12 w-12 border-b-2 border-blue-600"></div>
              </div>
            ) : (
              <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 overflow-hidden flex-1 flex flex-col justify-between">
                {/* Search & Action Bar */}
                <div className="px-6 py-4 bg-slate-50/50 dark:bg-slate-900/50 border-b border-slate-200 dark:border-slate-800 flex flex-col sm:flex-row items-center justify-between gap-4">
                  <div className="relative flex-1 w-full sm:max-w-md">
                    <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                    <input
                      type="text"
                      placeholder={`Search ${currentConfig.title} by any field...`}
                      value={searchQuery}
                      onChange={(e) => {
                        setSearchQuery(e.target.value);
                        setCurrentPage(1);
                      }}
                      className="w-full pl-9 pr-8 py-2 text-xs border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-900 focus:outline-none focus:ring-2 focus:ring-blue-500 shadow-sm transition-all text-slate-800 dark:text-slate-100"
                    />
                    {searchQuery && (
                      <button onClick={() => setSearchQuery('')} className="absolute right-3 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600 dark:hover:text-slate-300">
                        <X className="w-3.5 h-3.5" />
                      </button>
                    )}
                  </div>
                  <div className="flex items-center gap-3 w-full sm:w-auto justify-end">
                    {activeTab === 'aiKnowledge' && (
                      <>
                        <button 
                          onClick={async () => {
                            setLoading(true);
                            try {
                              const res = await fetch(`${API}/aiknowledgeitems/sync-repository`, { method: 'POST', headers: getAuthHeaders() });
                              if (res.ok) {
                                const resultData = await res.json();
                                alert(`Successfully synced Documentation Repository!\nProcessed ${resultData.totalFilesProcessed} markdown files and ingested ${resultData.totalKnowledgeItemsIngested} knowledge items into AppDB.`);
                                fetchTabItems('aiKnowledge');
                              }
                            } catch (err) {
                              alert('Failed to sync documentation repository.');
                            } finally {
                              setLoading(false);
                            }
                          }}
                          className="flex items-center px-3.5 py-2 bg-gradient-to-r from-amber-600 to-orange-600 hover:from-amber-700 hover:to-orange-700 text-white font-semibold rounded-xl shadow-sm transition-all text-xs"
                          title="Sync all .md files from UserManuals and repository into AI Knowledge Base"
                        >
                          <RefreshCw className="w-3.5 h-3.5 mr-1.5" /> Sync Repository (.md Files)
                        </button>
                        <label className="flex items-center px-3.5 py-2 bg-gradient-to-r from-emerald-600 to-teal-600 hover:from-emerald-700 hover:to-teal-700 text-white font-semibold rounded-xl shadow-sm transition-all text-xs cursor-pointer" title="Upload custom .md file to automatically parse and add into AI Knowledge Base">
                          <Upload className="w-3.5 h-3.5 mr-1.5" /> Upload .md File
                          <input 
                            type="file" 
                            accept=".md" 
                            className="hidden" 
                            onChange={async (e) => {
                              const file = e.target.files?.[0];
                              if (!file) return;
                              setLoading(true);
                              try {
                                const formData = new FormData();
                                formData.append('file', file);
                                const res = await fetch(`${API}/aiknowledgeitems/upload-md`, { method: 'POST', headers: getAuthHeaders(), body: formData });
                                if (res.ok) {
                                  const data = await res.json();
                                  alert(data.message || 'File uploaded successfully!');
                                  fetchTabItems('aiKnowledge');
                                } else {
                                  const err = await res.text();
                                  alert('Upload failed: ' + err);
                                }
                              } catch (err) {
                                alert('Error uploading .md file.');
                              } finally {
                                setLoading(false);
                              }
                            }}
                          />
                        </label>
                      </>
                    )}
                    {activeTab === 'hotels' && (
                      <div className="flex flex-wrap items-center gap-2">
                        <select
                          data-testid="hotel-source-filter"
                          value={hotelSourceFilter}
                          onChange={e => { setHotelSourceFilter(e.target.value); setCurrentPage(1); }}
                          className="px-2.5 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 text-xs font-semibold"
                        >
                          <option value="ALL">All Sources</option>
                          <option value="CONTRACTED">Contracted Only</option>
                          <option value="RATEHAWK">RateHawk (RH)</option>
                          <option value="DATAFORSEO">DataForSEO (DFS)</option>
                          <option value="DUAL">Dual-Linked (RH+DFS)</option>
                        </select>
                        <input
                          data-testid="hotel-city-filter"
                          value={hotelCityFilter}
                          onChange={e => { setHotelCityFilter(e.target.value); setCurrentPage(1); }}
                          placeholder="Filter city..."
                          className="px-2.5 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-white dark:bg-slate-900 text-xs w-28"
                        />
                        {hotelSyncCapEnabled && (
                          <button
                            type="button"
                            data-testid="fetch-regional-hotels-btn"
                            onClick={() => { setSyncResult(null); setSyncModalOpen(true); }}
                            className="flex items-center px-3.5 py-2 bg-gradient-to-r from-cyan-600 to-teal-600 hover:from-cyan-700 hover:to-teal-700 text-white font-semibold rounded-xl shadow-sm transition-all text-xs cursor-pointer"
                          >
                            <Globe className="w-3.5 h-3.5 mr-1.5" /> Fetch Regional Hotels
                          </button>
                        )}
                      </div>
                    )}
                    {activeTab !== 'aiKnowledge' && (
                      <button onClick={() => openModal()} className="flex items-center px-3.5 py-2 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white font-semibold rounded-xl shadow-sm transition-all text-xs">
                        <Plus className="w-4 h-4 mr-1.5" /> Add {currentConfig.title}
                      </button>
                    )}
                  </div>
                </div>

                {/* AI Knowledge Test & Diagnostics Sandbox */}
                {activeTab === 'aiKnowledge' && (
                  <div className="mx-6 my-4 p-4 bg-gradient-to-r from-amber-500/10 via-orange-500/10 to-amber-500/10 border border-amber-200/80 rounded-2xl flex flex-col gap-3">
                    <div className="flex items-center justify-between">
                      <div className="flex items-center gap-2">
                        <Sparkles className="w-4 h-4 text-amber-600" />
                        <span className="text-xs font-bold text-slate-800">AI Knowledge Retrieval Test Sandbox (BM25 Hybrid)</span>
                        <span className="text-[10px] bg-amber-100 text-amber-800 px-2 py-0.5 rounded-full font-semibold border border-amber-200">Interactive</span>
                      </div>
                      {testSearchResults && (
                        <button 
                          onClick={() => setTestSearchResults(null)}
                          className="text-xs text-slate-400 hover:text-slate-600 font-semibold"
                        >
                          Clear Results
                        </button>
                      )}
                    </div>

                    <form 
                      onSubmit={(e) => { e.preventDefault(); handleTestSearch(); }}
                      className="flex items-center gap-2"
                    >
                      <input 
                        type="text"
                        placeholder="Enter test user prompt (e.g. 'What is Rule 4?', 'How is hotel cost calculated?', 'How to advance to Confirmed?')..."
                        value={testSearchQuery}
                        onChange={(e) => setTestSearchQuery(e.target.value)}
                        className="flex-1 px-3.5 py-2 text-xs border border-slate-200 rounded-xl bg-white focus:outline-none focus:ring-2 focus:ring-amber-500 text-slate-800"
                      />
                      <button
                        type="submit"
                        disabled={isSearchingTest || !testSearchQuery.trim()}
                        className="px-4 py-2 bg-gradient-to-r from-amber-600 to-orange-600 hover:from-amber-700 hover:to-orange-700 text-white font-semibold rounded-xl text-xs flex items-center gap-1.5 shadow-sm transition-all disabled:opacity-50"
                      >
                        {isSearchingTest ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Sparkles className="w-3.5 h-3.5" />}
                        Test Retrieval
                      </button>
                    </form>

                    {testSearchResults && (
                      <div className="space-y-2 mt-2 pt-2 border-t border-amber-200/60">
                        <div className="text-[11px] font-bold text-slate-700">
                          Search Results ({testSearchResults.length} match{testSearchResults.length !== 1 ? 'es' : ''}):
                        </div>
                        {testSearchResults.length === 0 ? (
                          <div className="text-xs text-slate-500 italic p-3 bg-white/80 rounded-xl border border-slate-200">
                            No matching knowledge items met the threshold score (score &ge; 8.0). Try adding more trigger queries or keywords to your manuals.
                          </div>
                        ) : (
                          <div className="grid grid-cols-1 gap-2">
                            {testSearchResults.map((res: any, idx: number) => (
                              <div key={idx} className="p-3 bg-white/90 rounded-xl border border-amber-200 text-xs space-y-1.5 shadow-xs">
                                <div className="flex items-center justify-between">
                                  <div className="flex items-center gap-2">
                                    <span className="font-bold text-slate-900">{res.item?.subTopic || res.item?.category}:</span>
                                    <span className="text-slate-700 font-medium">{res.item?.questionPattern}</span>
                                  </div>
                                  <div className="flex items-center gap-2">
                                    <span className="px-2 py-0.5 bg-purple-100 text-purple-800 rounded font-mono text-[10px]">
                                      Match: {res.matchType}
                                    </span>
                                    <span className="px-2 py-0.5 bg-emerald-100 text-emerald-800 rounded font-mono font-bold text-[10px]">
                                      Score: {res.score?.toFixed(1)}
                                    </span>
                                  </div>
                                </div>
                                <div className="text-[11px] text-slate-500 flex items-center gap-3">
                                  <span>📄 Source: <code className="font-mono text-slate-700">{res.item?.sourceFile}</code></span>
                                  <span>📁 Category: <strong className="text-slate-700">{res.item?.category}</strong></span>
                                  {res.matchedTerms?.length > 0 && (
                                    <span>🎯 Terms: <code className="text-amber-800">{res.matchedTerms.slice(0, 5).join(', ')}</code></span>
                                  )}
                                </div>
                                <div className="p-2 bg-slate-50 rounded-lg text-slate-700 text-[11px] font-mono whitespace-pre-wrap max-h-24 overflow-y-auto border border-slate-100">
                                  {res.item?.answerMarkdown}
                                </div>
                              </div>
                            ))}
                          </div>
                        )}
                      </div>
                    )}
                  </div>
                )}

                {(() => {
                  const filteredData = data.filter(item => {
                    if (activeTab === 'hotels') {
                      if (hotelSourceFilter === 'CONTRACTED' && !item.hasDirectContract) return false;
                      if (hotelSourceFilter === 'RATEHAWK' && !item.isRateHawkSynced) return false;
                      if (hotelSourceFilter === 'DATAFORSEO' && !item.isDataForSeoSynced) return false;
                      if (hotelSourceFilter === 'DUAL' && !(item.isRateHawkSynced && item.isDataForSeoSynced)) return false;
                      if (hotelRegionFilter !== 'ALL' && String(item.regionCode || '').toUpperCase() !== hotelRegionFilter) return false;
                      if (hotelCityFilter.trim() && !String(item.location || '').toLowerCase().includes(hotelCityFilter.trim().toLowerCase())) return false;
                    }
                    if (!searchQuery.trim()) return true;
                    const q = searchQuery.toLowerCase();
                    return currentConfig.fields.some(f => {
                      const val = item[f.key];
                      if (val === null || val === undefined) return false;
                      if (f.type === 'select') {
                        const optLabel = selectOptions[f.key]?.find(opt => opt.id === val)?.[(f as any).optionLabel || 'name'];
                        return String(optLabel || val).toLowerCase().includes(q);
                      }
                      return String(val).toLowerCase().includes(q);
                    });
                  });

                  if (filteredData.length === 0) {
                    return (
                      <div className="flex flex-col items-center justify-center py-24 px-4 text-center">
                        <Database className="w-16 h-16 text-slate-300 mb-4" />
                        <h3 className="text-lg font-bold text-slate-700 mb-2">No matching {currentConfig.title} found</h3>
                        <p className="text-slate-500 max-w-md">
                          {searchQuery ? `No records matched "${searchQuery}". Try clearing your search query.` : `There are currently no records available in this category.`}
                        </p>
                      </div>
                    );
                  }

                  const totalRecords = filteredData.length;
                  const totalPages = Math.ceil(totalRecords / pageSize) || 1;
                  const startIndex = (currentPage - 1) * pageSize;
                  const endIndex = Math.min(startIndex + pageSize, totalRecords);
                  const paginatedData = filteredData.slice(startIndex, endIndex);

                  return (
                    <>
                      <div className="overflow-x-auto flex-1">
                        <table className="min-w-full divide-y divide-slate-200 dark:divide-slate-800">
                            <thead className="bg-slate-50 dark:bg-slate-900/60">
                              <tr>
                                {currentConfig.fields.map(f => (
                                  <th key={f.key} className="px-6 py-4 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">{f.label}</th>
                                ))}
                                <th className="px-6 py-4 text-right text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">Actions</th>
                              </tr>
                            </thead>
                            <tbody className="bg-white dark:bg-[#1E293B] divide-y divide-slate-200 dark:divide-slate-800">
                              {paginatedData.map((item, idx) => (
                                <tr key={item.id || idx} className="hover:bg-slate-50 dark:hover:bg-slate-800/50 transition-colors">
                                  {currentConfig.fields.map(f => (
                                    <td key={f.key} className="px-6 py-4 whitespace-nowrap">
                                      <div className="text-sm font-medium text-slate-900 dark:text-slate-200 flex flex-wrap items-center gap-1.5">
                                        {f.type === 'select' 
                                          ? (selectOptions[f.key]?.find(opt => opt.id === item[f.key])?.[(f as any).optionLabel || 'name'] || item[f.key]) 
                                          : f.type === 'image' && item[f.key]
                                            ? <img src={`/${item[f.key]}`} alt="Logo" className="w-10 h-10 rounded-full object-cover border border-slate-200 dark:border-slate-700" onError={(e) => { e.currentTarget.src = 'https://via.placeholder.com/40?text=No+Logo'; }} />
                                            : f.type === 'boolean'
                                              ? (item[f.key] ? 'Yes' : 'No')
                                              : (item[f.key] || '-')}
                                        {activeTab === 'hotels' && f.key === 'name' && (
                                          <span className="inline-flex items-center gap-1">
                                            {item.hasDirectContract && (
                                              <span className="px-1.5 py-0.5 rounded bg-emerald-500/15 text-emerald-700 dark:text-emerald-300 text-[10px] font-bold">Contracted</span>
                                            )}
                                            {item.isRateHawkSynced && (
                                              <span className="px-1.5 py-0.5 rounded bg-cyan-500/15 text-cyan-700 dark:text-cyan-300 text-[10px] font-bold">RH</span>
                                            )}
                                            {item.isDataForSeoSynced && (
                                              <span className="px-1.5 py-0.5 rounded bg-indigo-500/15 text-indigo-700 dark:text-indigo-300 text-[10px] font-bold">DFS</span>
                                            )}
                                          </span>
                                        )}
                                      </div>
                                    </td>
                                  ))}
                                  <td className="px-6 py-4 whitespace-nowrap text-right text-sm font-medium">
                                    <button onClick={() => openModal(item)} className="text-blue-600 dark:text-blue-400 hover:text-blue-900 dark:hover:text-blue-300 mr-4 p-1 rounded hover:bg-blue-50 dark:hover:bg-slate-800">
                                      <Edit2 className="w-4 h-4" />
                                    </button>
                                    <button onClick={() => handleDelete(item.id)} className="text-red-600 dark:text-red-400 hover:text-red-900 dark:hover:text-red-300 p-1 rounded hover:bg-red-50 dark:hover:bg-slate-800">
                                      <Trash2 className="w-4 h-4" />
                                    </button>
                                  </td>
                                </tr>
                              ))}
                            </tbody>
                            </table>
                          </div>

                          {/* PAGINATION FOOTER */}
                          <div className="px-6 py-3.5 bg-slate-50 dark:bg-slate-900/60 border-t border-slate-200 dark:border-slate-800 flex flex-col sm:flex-row items-center justify-between gap-4 shrink-0">
                            <div className="text-xs text-slate-500 dark:text-slate-400 font-medium">
                              Showing <span className="font-bold text-slate-800 dark:text-slate-200">{totalRecords > 0 ? startIndex + 1 : 0}</span> to <span className="font-bold text-slate-800 dark:text-slate-200">{endIndex}</span> of <span className="font-bold text-slate-800 dark:text-slate-200">{totalRecords}</span> records
                            </div>

                            <div className="flex items-center gap-6">
                              <div className="flex items-center gap-2">
                                <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">Rows per page:</span>
                                <select
                                  value={pageSize}
                                  onChange={(e) => {
                                    setPageSize(Number(e.target.value));
                                    setCurrentPage(1);
                                  }}
                                  className="px-2.5 py-1 text-xs bg-white dark:bg-slate-800 border border-slate-300 dark:border-slate-700 rounded-lg font-bold text-slate-700 dark:text-slate-200 focus:ring-2 focus:ring-blue-500 focus:outline-none shadow-sm cursor-pointer"
                                >
                                  <option value={25}>25</option>
                                  <option value={50}>50</option>
                                  <option value={100}>100</option>
                                </select>
                              </div>

                              <div className="flex items-center gap-1">
                                <button
                                  onClick={() => setCurrentPage(1)}
                                  disabled={currentPage === 1}
                                  className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                                  title="First Page"
                                >
                                  <ChevronsLeft className="w-4 h-4" />
                                </button>
                                <button
                                  onClick={() => setCurrentPage(prev => Math.max(prev - 1, 1))}
                                  disabled={currentPage === 1}
                                  className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                                  title="Previous Page"
                                >
                                  <ChevronLeft className="w-4 h-4" />
                                </button>

                                <span className="px-3 py-1 text-xs font-bold text-slate-700 dark:text-slate-200 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg shadow-sm">
                                  Page {currentPage} of {totalPages}
                                </span>

                                <button
                                  onClick={() => setCurrentPage(prev => Math.min(prev + 1, totalPages))}
                                  disabled={currentPage >= totalPages}
                                  className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                                  title="Next Page"
                                >
                                  <ChevronRight className="w-4 h-4" />
                                </button>
                                <button
                                  onClick={() => setCurrentPage(totalPages)}
                                  disabled={currentPage >= totalPages}
                                  className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                                  title="Last Page"
                                >
                                  <ChevronsRight className="w-4 h-4" />
                                </button>
                              </div>
                            </div>
                          </div>
                        </>
                      );
                    })()}
              </div>
            )}

            {/* Master Data Audit History Section */}
            {(() => {
              const entityMap: Partial<Record<TabType, { name: string; title: string }>> = {
                hotels: { name: 'Hotel', title: 'Hotels Audit History' },
                guides: { name: 'Guide', title: 'Guides Audit History' },
                transports: { name: 'TransportCompany', title: 'Transport Companies Audit History' },
                drivers: { name: 'Driver', title: 'Drivers Audit History' },
                vendors: { name: 'Vendor', title: 'Vendors Audit History' },
                excursions: { name: 'Excursion', title: 'Excursions Audit History' },
                tourStatuses: { name: 'TourStatus', title: 'Tour Statuses Audit History' },
                projectStatuses: { name: 'ProjectStatus', title: 'Project Statuses Audit History' },
                serviceCategories: { name: 'ServiceCategory', title: 'Service Categories Audit History' },
                clients: { name: 'Client', title: 'Clients Audit History' },
              };

              const currentEntity = entityMap[activeTab] || {
                name: 'Hotel,Guide,Driver,TransportCompany,Vendor,Excursion,ServiceCategory,Client',
                title: 'Master Data Audit History',
              };

              return (
                <EntityAuditHistorySection
                  key={currentEntity.name}
                  entityName={currentEntity.name}
                  title={currentEntity.title}
                  subtitle={`Chronological audit trail of created and modified records for ${currentEntity.title.toLowerCase()}`}
                />
              );
            })()}
          </div>
        </div>


      {isModalOpen && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-sm flex items-center justify-center z-50 p-4">
          <div className={`bg-white dark:bg-[#1E293B] rounded-2xl shadow-2xl w-full ${currentConfig.fields.length > 4 ? 'max-w-3xl' : 'max-w-md'} max-h-[90vh] flex flex-col overflow-hidden animate-in fade-in zoom-in-95 duration-200 border border-slate-100 dark:border-slate-800`}>
            {/* Header */}
            <div className="px-6 py-4 border-b border-slate-100 dark:border-slate-800 flex justify-between items-center bg-slate-50/80 dark:bg-slate-900/80 shrink-0">
              <div className="flex items-center gap-2">
                <div className="p-2 bg-blue-50 dark:bg-blue-950/60 text-blue-600 dark:text-blue-400 rounded-lg">
                  {React.createElement(currentConfig.icon, { className: "w-5 h-5" })}
                </div>
                <h2 className="text-lg font-bold text-slate-800 dark:text-white">{editingItem ? `Edit ${currentConfig.title}` : `Add New ${currentConfig.title}`}</h2>
              </div>
              <button onClick={() => setIsModalOpen(false)} className="text-slate-400 hover:text-slate-600 dark:hover:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800 p-1.5 rounded-full transition-colors">
                <X className="w-5 h-5" />
              </button>
            </div>

            {/* Scrollable Form Body */}
            <form id="master-data-modal-form" onSubmit={handleSubmit} className="p-6 overflow-y-auto flex-1 space-y-6">
              {activeTab === 'hotels' ? (
                <>
                  {/* Hotel General Information */}
                  <div>
                    <h3 className="text-xs font-bold text-blue-600 uppercase tracking-wider mb-3 flex items-center gap-1.5 border-b border-blue-50 pb-1">
                      <MapPin className="w-3.5 h-3.5" /> General Hotel Information
                    </h3>
                    <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                      <div className="md:col-span-2">
                        <label htmlFor="name" className="block text-xs font-semibold text-slate-700 mb-1">Hotel Name *</label>
                        <input id="name" required type="text" value={formData['name'] || ''} onChange={e => setFormData({...formData, name: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm font-medium text-slate-800" placeholder="e.g. Grand Hotel Prague" />
                      </div>
                      <div>
                        <label htmlFor="location" className="block text-xs font-semibold text-slate-700 mb-1">Location / City *</label>
                        <input id="location" required type="text" value={formData['location'] || ''} onChange={e => setFormData({...formData, location: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="e.g. Prague" />
                      </div>
                      <div>
                        <label htmlFor="starRating" className="block text-xs font-semibold text-slate-700 mb-1">Star Rating</label>
                        <NumericInput id="starRating" min={1} max={5} value={formData['starRating'] ?? ''} onValueChange={v => setFormData({...formData, starRating: v})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="4" />
                      </div>
                    </div>
                  </div>

                  {/* Contact Person Details */}
                  <div>
                    <h3 className="text-xs font-bold text-slate-600 uppercase tracking-wider mb-3 flex items-center gap-1.5 border-b border-slate-100 pb-1">
                      <Phone className="w-3.5 h-3.5" /> Contact Details
                    </h3>
                    <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                      <div>
                        <label htmlFor="contactName" className="block text-xs font-semibold text-slate-700 mb-1">Contact Name</label>
                        <input id="contactName" type="text" value={formData['contactName'] || ''} onChange={e => setFormData({...formData, contactName: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="e.g. John Smith" />
                      </div>
                      <div>
                        <label htmlFor="contactRole" className="block text-xs font-semibold text-slate-700 mb-1">Contact Role</label>
                        <input id="contactRole" type="text" value={formData['contactRole'] || ''} onChange={e => setFormData({...formData, contactRole: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="e.g. Contracting Manager" />
                      </div>
                      <div>
                        <label htmlFor="phone" className="block text-xs font-semibold text-slate-700 mb-1">Phone</label>
                        <input id="phone" type="text" value={formData['phone'] || ''} onChange={e => setFormData({...formData, phone: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="+420 123 456 789" />
                      </div>
                      <div>
                        <label htmlFor="email" className="block text-xs font-semibold text-slate-700 mb-1">Email</label>
                        <input id="email" type="email" value={formData['email'] || ''} onChange={e => setFormData({...formData, email: e.target.value})} className="w-full px-3.5 py-2 bg-slate-50 border border-slate-200 rounded-xl focus:bg-white focus:ring-2 focus:ring-blue-500 text-sm" placeholder="reservations@hotel.com" />
                      </div>
                    </div>
                  </div>

                  {/* Room & Pax Rates */}
                  <div>
                    <h3 className="text-xs font-bold text-emerald-600 dark:text-emerald-400 uppercase tracking-wider mb-3 flex items-center gap-1.5 border-b border-emerald-100 dark:border-emerald-900/50 pb-1">
                      <DollarSign className="w-3.5 h-3.5" /> Room/Night &amp; Pax/Night Rates (€) — Auto-Synced
                    </h3>
                    <div className="grid grid-cols-1 md:grid-cols-2 gap-4 bg-emerald-50/40 dark:bg-emerald-950/20 p-4 rounded-xl border border-emerald-100 dark:border-emerald-900/50">
                      {/* Single */}
                      <div className="bg-white dark:bg-slate-900 p-3 rounded-lg border border-slate-200 dark:border-slate-700 space-y-2">
                        <span className="text-xs font-bold text-slate-800 dark:text-slate-100">Single Room (1 Pax)</span>
                        <div className="grid grid-cols-2 gap-2">
                          <div>
                            <label className="block text-[10px] font-semibold text-blue-700 dark:text-blue-400 mb-0.5">Room / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['singleRoomRate'] ?? ''} onValueChange={v => setFormData({...formData, singleRoomRate: v, singlePaxRate: v})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="100" />
                          </div>
                          <div>
                            <label className="block text-[10px] font-semibold text-indigo-700 dark:text-indigo-400 mb-0.5">Pax / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['singlePaxRate'] ?? ''} onValueChange={v => setFormData({...formData, singlePaxRate: v, singleRoomRate: v})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="100" />
                          </div>
                        </div>
                      </div>

                      {/* Double */}
                      <div className="bg-white dark:bg-slate-900 p-3 rounded-lg border border-slate-200 dark:border-slate-700 space-y-2">
                        <span className="text-xs font-bold text-slate-800 dark:text-slate-100">Double Room (2 Pax)</span>
                        <div className="grid grid-cols-2 gap-2">
                          <div>
                            <label className="block text-[10px] font-semibold text-blue-700 dark:text-blue-400 mb-0.5">Room / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['doubleRoomRate'] ?? ''} onValueChange={v => setFormData({...formData, doubleRoomRate: v, doublePaxRate: Math.round((v / 2) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="140" />
                          </div>
                          <div>
                            <label className="block text-[10px] font-semibold text-indigo-700 dark:text-indigo-400 mb-0.5">Pax / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['doublePaxRate'] ?? ''} onValueChange={v => setFormData({...formData, doublePaxRate: v, doubleRoomRate: Math.round((v * 2) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="70" />
                          </div>
                        </div>
                      </div>

                      {/* Twin */}
                      <div className="bg-white dark:bg-slate-900 p-3 rounded-lg border border-slate-200 dark:border-slate-700 space-y-2">
                        <span className="text-xs font-bold text-slate-800 dark:text-slate-100">Twin Room (2 Pax)</span>
                        <div className="grid grid-cols-2 gap-2">
                          <div>
                            <label className="block text-[10px] font-semibold text-blue-700 dark:text-blue-400 mb-0.5">Room / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['twinRoomRate'] ?? ''} onValueChange={v => setFormData({...formData, twinRoomRate: v, twinPaxRate: Math.round((v / 2) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="140" />
                          </div>
                          <div>
                            <label className="block text-[10px] font-semibold text-indigo-700 dark:text-indigo-400 mb-0.5">Pax / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['twinPaxRate'] ?? ''} onValueChange={v => setFormData({...formData, twinPaxRate: v, twinRoomRate: Math.round((v * 2) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="70" />
                          </div>
                        </div>
                      </div>

                      {/* Triple */}
                      <div className="bg-white dark:bg-slate-900 p-3 rounded-lg border border-slate-200 dark:border-slate-700 space-y-2">
                        <span className="text-xs font-bold text-slate-800 dark:text-slate-100">Triple Room (3 Pax)</span>
                        <div className="grid grid-cols-2 gap-2">
                          <div>
                            <label className="block text-[10px] font-semibold text-blue-700 dark:text-blue-400 mb-0.5">Room / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['tripleRoomRate'] ?? ''} onValueChange={v => setFormData({...formData, tripleRoomRate: v, triplePaxRate: Math.round((v / 3) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="180" />
                          </div>
                          <div>
                            <label className="block text-[10px] font-semibold text-indigo-700 dark:text-indigo-400 mb-0.5">Pax / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['triplePaxRate'] ?? ''} onValueChange={v => setFormData({...formData, triplePaxRate: v, tripleRoomRate: Math.round((v * 3) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs text-slate-900 dark:text-slate-100" placeholder="60" />
                          </div>
                        </div>
                      </div>

                      {/* Double + Extra Bed (DBL + EB) */}
                      <div className="bg-purple-50/50 dark:bg-purple-950/30 p-3 rounded-lg border border-purple-200 dark:border-purple-800 space-y-2">
                        <span className="text-xs font-bold text-purple-900 dark:text-purple-200">Double + Extra Bed (DBL + EB, 3 Pax)</span>
                        <div className="grid grid-cols-2 gap-2">
                          <div>
                            <label className="block text-[10px] font-semibold text-purple-700 dark:text-purple-300 mb-0.5">Room / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['dblEbRoomRate'] ?? ''} onValueChange={v => setFormData({...formData, dblEbRoomRate: v, dblEbPaxRate: Math.round((v / 3) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-white dark:bg-slate-800 border border-purple-200 dark:border-purple-700 rounded-lg text-xs font-medium text-purple-900 dark:text-purple-100" placeholder="170" />
                          </div>
                          <div>
                            <label className="block text-[10px] font-semibold text-purple-700 dark:text-purple-300 mb-0.5">Pax / Night (€)</label>
                            <NumericInput allowDecimal min={0} value={formData['dblEbPaxRate'] ?? ''} onValueChange={v => setFormData({...formData, dblEbPaxRate: v, dblEbRoomRate: Math.round((v * 3) * 100) / 100})} className="w-full px-2.5 py-1.5 bg-white dark:bg-slate-800 border border-purple-200 dark:border-purple-700 rounded-lg text-xs font-medium text-purple-900 dark:text-purple-100" placeholder="56.67" />
                          </div>
                        </div>
                      </div>
                    </div>
                  </div>
                  {/* Sprint M11: Contract-Rate Shield Toggle */}
                  <div className="flex flex-wrap items-center justify-between gap-2 p-3 rounded-xl bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700">
                    <label className="flex items-center gap-2 text-xs font-semibold text-slate-700 dark:text-slate-200 cursor-pointer">
                      <input
                        type="checkbox"
                        data-testid="hotel-direct-contract-toggle"
                        checked={Boolean(formData.hasDirectContract)}
                        onChange={async (e) => {
                          const next = e.target.checked;
                          setFormData({ ...formData, hasDirectContract: next });
                          if (editingItem?.id) {
                            await fetch(`${API}/hotels/${editingItem.id}/direct-contract`, {
                              method: 'PATCH',
                              headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
                              body: JSON.stringify({ hasDirectContract: next })
                            }).catch(() => {});
                          }
                        }}
                        className="w-4 h-4 rounded text-emerald-600"
                      />
                      <span>Direct Contract Rate Shield (protect contracted rates from supplier sync overwrites)</span>
                    </label>
                    {(formData.lastBenchmarkDblRateEur || formData.rateHawkHid || formData.dataForSeoHotelId) && (
                      <div className="text-[11px] font-mono text-slate-500">
                        {formData.rateHawkHid ? `RH:${formData.rateHawkHid} ` : ''}
                        {formData.dataForSeoHotelId ? `DFS:${formData.dataForSeoHotelId} ` : ''}
                        {formData.lastBenchmarkDblRateEur ? `Bench: €${formData.lastBenchmarkDblRateEur}` : ''}
                      </div>
                    )}
                  </div>
                </>
              ) : (
                /* Dynamic Multi-column Grid for Generic Master Data Forms */
                <div className={`grid grid-cols-1 ${currentConfig.fields.length > 4 ? 'md:grid-cols-2 gap-x-6 gap-y-4' : 'gap-4'}`}>
                  {currentConfig.fields.map(f => (
                    <div key={f.key} className={f.key === 'name' || f.key === 'avatarUrl' ? 'md:col-span-2' : ''}>
                      <label htmlFor={f.key} className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">{f.label}</label>
                      {f.type === 'select' ? (
                        <select
                          id={f.key}
                          required={(f as any).required !== false}
                          value={formData[f.key] === null || formData[f.key] === undefined ? '' : formData[f.key]}
                          onChange={e => setFormData({...formData, [f.key]: e.target.value === "" ? null : Number(e.target.value)})}
                          className="w-full px-3.5 py-2 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 text-sm text-slate-800 dark:text-slate-100"
                        >
                          <option value="" disabled={(f as any).required !== false} hidden={(f as any).required !== false}>
                            {(f as any).required === false ? 'None' : 'Select an option'}
                          </option>
                          {(selectOptions[f.key] || []).map(opt => (
                            <option key={opt.id} value={opt.id}>{opt[(f as any).optionLabel || 'name']}</option>
                          ))}
                        </select>
                      ) : f.type === 'boolean' ? (
                        <div className="flex items-center gap-2 pt-2">
                          <input 
                            id={f.key}
                            type="checkbox"
                            checked={!!formData[f.key]}
                            onChange={e => setFormData({...formData, [f.key]: e.target.checked})}
                            className="w-4 h-4 rounded border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900 text-blue-600 focus:ring-blue-500"
                          />
                          <span className="text-xs text-slate-600 dark:text-slate-300 font-medium">Enable {f.label}</span>
                        </div>
                      ) : f.type === 'number' ? (
                        <NumericInput
                          id={f.key}
                          allowDecimal
                          required={(f as any).required !== false}
                          value={formData[f.key] ?? ''}
                          onValueChange={v => setFormData({...formData, [f.key]: v})}
                          className="w-full px-3.5 py-2 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 text-sm text-slate-800 dark:text-slate-100"
                        />
                      ) : (
                        <input 
                          id={f.key}
                          required={f.type !== 'image' && (f as any).required !== false} 
                          type="text" 
                          value={formData[f.key] || ''} 
                          onChange={e => setFormData({...formData, [f.key]: e.target.value})} 
                          className="w-full px-3.5 py-2 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 text-sm text-slate-800 dark:text-slate-100" 
                        />
                      )}
                    </div>
                  ))}
                </div>
              )}

              {/* Collapsible Counterparty AR/AP Payment Terms & Banking (#140) */}
              {['clients', 'hotels', 'transports', 'guides', 'vendors'].includes(activeTab) && (
                <details
                  data-testid="counterparty-payment-terms-section"
                  className="border border-slate-200 dark:border-slate-700 rounded-xl bg-slate-50/60 dark:bg-slate-900/50 p-3.5"
                >
                  <summary className="cursor-pointer text-xs font-bold text-slate-700 dark:text-slate-200 flex items-center justify-between select-none">
                    <span>Payment Terms &amp; Banking ({activeTab === 'clients' ? 'AR Receivables' : 'AP Payables'})</span>
                    <span className="text-[11px] font-medium text-blue-600 dark:text-cyan-400">
                      {formData.defaultCurrency || 'EUR'} · Deposit {formData.depositPct ?? 30}% · Terms {formData.paymentTermsDays ?? 14}d
                    </span>
                  </summary>
                  <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 mt-3 pt-3 border-t border-slate-200 dark:border-slate-700">
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Default Currency</label>
                      <select
                        value={formData.defaultCurrency || 'EUR'}
                        onChange={e => setFormData({ ...formData, defaultCurrency: e.target.value })}
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      >
                        <option value="EUR">EUR (€)</option>
                        <option value="CZK">CZK (Kč)</option>
                        <option value="USD">USD ($)</option>
                        <option value="GBP">GBP (£)</option>
                      </select>
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Deposit %</label>
                      <NumericInput
                        allowDecimal
                        min={0}
                        max={100}
                        value={formData.depositPct ?? 30}
                        onValueChange={v => setFormData({ ...formData, depositPct: v })}
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Payment Terms (Days)</label>
                      <NumericInput
                        min={0}
                        max={365}
                        value={formData.paymentTermsDays ?? 14}
                        onValueChange={v => setFormData({ ...formData, paymentTermsDays: v })}
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Deposit Due (Days Before Arrival)</label>
                      <NumericInput
                        value={formData.depositDueDaysBeforeArrival ?? 30}
                        onValueChange={v => setFormData({ ...formData, depositDueDaysBeforeArrival: v })}
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Balance Due (Days Before Arrival)</label>
                      <NumericInput
                        value={formData.balanceDueDaysBeforeArrival ?? 7}
                        onValueChange={v => setFormData({ ...formData, balanceDueDaysBeforeArrival: v })}
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    {activeTab === 'clients' && (
                      <div>
                        <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">Credit Limit (EUR)</label>
                        <NumericInput
                          allowDecimal
                          min={0}
                          value={formData.creditLimitEur ?? ''}
                          onValueChange={(v, raw) => setFormData({ ...formData, creditLimitEur: raw ? v : null })}
                          placeholder="Optional"
                          className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                        />
                      </div>
                    )}
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">IBAN</label>
                      <input
                        type="text"
                        value={formData.bankAccountIban || ''}
                        onChange={e => setFormData({ ...formData, bankAccountIban: e.target.value })}
                        placeholder="CZ65 0800 ..."
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">SWIFT / BIC</label>
                      <input
                        type="text"
                        value={formData.bankSwiftBic || ''}
                        onChange={e => setFormData({ ...formData, bankSwiftBic: e.target.value })}
                        placeholder="GIBACZPX"
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                    <div>
                      <label className="block text-[11px] font-semibold text-slate-600 dark:text-slate-300 mb-1">VAT ID / DIČ</label>
                      <input
                        type="text"
                        value={formData.vatNumber || ''}
                        onChange={e => setFormData({ ...formData, vatNumber: e.target.value })}
                        placeholder="CZ12345678"
                        className="w-full px-3 py-1.5 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-xs"
                      />
                    </div>
                  </div>
                </details>
              )}
            </form>

            {/* Sticky Action Footer */}
            <div className="px-6 py-4 border-t border-slate-100 dark:border-slate-800 bg-slate-50/80 dark:bg-slate-900/80 flex justify-end space-x-3 shrink-0">
              <button type="button" onClick={() => setIsModalOpen(false)} className="px-4 py-2.5 text-slate-600 dark:text-slate-400 font-semibold text-xs hover:bg-slate-200/60 dark:hover:bg-slate-800 rounded-xl transition-colors">Cancel</button>
              <button type="submit" form="master-data-modal-form" className="px-5 py-2.5 bg-blue-600 hover:bg-blue-500 text-white font-bold text-xs rounded-xl shadow-md transition-all">{editingItem ? 'Save Changes' : 'Create Record'}</button>
            </div>
          </div>
        </div>
      )}

      {/* Sprint M11 (#70): Fetch Regional Hotels Supplier Sync Modal */}
      {syncModalOpen && (
        <div className="fixed inset-0 z-[70] bg-slate-900/60 backdrop-blur-sm flex items-center justify-center p-4" data-testid="regional-hotel-sync-modal">
          <div className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-2xl w-full max-w-lg border border-slate-200 dark:border-slate-700 overflow-hidden">
            <div className="px-5 py-4 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between">
              <div className="font-bold text-sm flex items-center gap-2"><Globe className="w-4 h-4 text-cyan-600" /> Fetch Regional Hotels (RH / DFS Sync)</div>
              <button type="button" onClick={() => setSyncModalOpen(false)} className="p-1 text-slate-400 hover:text-slate-600 cursor-pointer"><X className="w-4 h-4" /></button>
            </div>
            <div className="p-5 space-y-3 text-xs">
              <p className="text-slate-500">
                Upserts supplier hotel catalogs into your tenant-scoped Master Data with 3-tier de-duplication. Direct contracted hotel rates are strictly shielded.
              </p>
              <label className="block space-y-1">
                <span className="font-semibold">Region Preset</span>
                <select value={syncRegionCode} onChange={e => setSyncRegionCode(e.target.value)} className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-transparent">
                  <option value="CENTRAL_EUROPE">Central Europe (Prague, Vienna, Budapest)</option>
                  <option value="ANDALUSIA">Andalusia (Seville, Granada, Cordoba, Malaga)</option>
                  <option value="BAVARIA_ALPS">Bavaria &amp; Alps (Munich, Salzburg, Hallstatt)</option>
                  <option value="ITALY_CLASSIC">Italy Classic (Rome, Florence, Venice)</option>
                  <option value="IBERIA">Iberia (Madrid, Seville, Lisbon)</option>
                  <option value="NORDICS">Nordics (Copenhagen, Oslo, Stockholm)</option>
                </select>
              </label>
              <label className="block space-y-1">
                <span className="font-semibold">Cities (comma-separated override)</span>
                <input value={syncCities} onChange={e => setSyncCities(e.target.value)} placeholder="Prague, Vienna" className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-transparent" />
              </label>
              <label className="block space-y-1">
                <span className="font-semibold">Supplier Provider</span>
                <select value={syncProvider} onChange={e => setSyncProvider(e.target.value)} className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-transparent">
                  <option value="ALL">Both RateHawk (RH) &amp; DataForSEO (DFS)</option>
                  <option value="RH">RateHawk (RH) Only</option>
                  <option value="DFS">DataForSEO (DFS) Only</option>
                </select>
              </label>
              {syncResult && (
                <div data-testid="regional-hotel-sync-result" className={`p-3 rounded-xl border ${syncResult.error ? 'bg-rose-50 border-rose-200 text-rose-700' : 'bg-emerald-50 border-emerald-200 text-emerald-800'}`}>
                  {syncResult.error
                    ? syncResult.error
                    : `Processed ${syncResult.totalProcessed}: ${syncResult.insertedCount} inserted, ${syncResult.updatedCount} updated, ${syncResult.shieldedContractCount} contract-shielded.`}
                </div>
              )}
            </div>
            <div className="px-5 py-3 border-t border-slate-200 dark:border-slate-800 flex justify-end gap-2">
              <button type="button" onClick={() => setSyncModalOpen(false)} className="px-4 py-2 rounded-xl text-xs font-semibold text-slate-500 cursor-pointer">Close</button>
              <button type="button" data-testid="run-regional-hotel-sync-btn" disabled={syncRunning} onClick={handleRunRegionalHotelSync} className="px-4 py-2 rounded-xl bg-cyan-600 hover:bg-cyan-700 text-white text-xs font-bold cursor-pointer">
                {syncRunning ? 'Syncing...' : 'Run Supplier Sync'}
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}

