"use client"
import React, { useEffect, useState, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { Search, Map, Filter, Loader2, CalendarDays, Users, MapPin, ChevronDown, ChevronUp, ChevronsUp, ChevronsDown, Maximize2, Minimize2, ArrowRight, FolderOpen, X, Plus, User, Check, History, AlertTriangle, FileText, Folder, Archive } from 'lucide-react';
import AuditHistoryTab from '@/components/AuditHistoryTab';
import Can from '@/components/Can';
import SLAWarningBanner from '@/components/SLAWarningBanner';
import { formatDate } from '@/lib/utils';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders, getCurrentUser, UserSession } from '@/lib/auth';
import { isArchivableStatus, isTourArchivedByAge, DEFAULT_COMPLETED_RETENTION_DAYS } from '@/lib/tourRetention';

const API = getApiUrl();

interface TourStatus {
  id: number;
  name: string;
  orderIndex: number;
}

const DEFAULT_STATUSES: TourStatus[] = [
  { id: 1, name: 'Draft', orderIndex: 1 },
  { id: 2, name: 'Proposal', orderIndex: 2 },
  { id: 3, name: 'Confirmed', orderIndex: 3 },
  { id: 4, name: 'In Progress', orderIndex: 4 },
  { id: 5, name: 'Completed', orderIndex: 5 },
  { id: 6, name: 'Cancelled', orderIndex: 6 },
];

interface Tour {
  id: number;
  tourCode: string;
  destination: string;
  pax: number;
  startDate: string;
  endDate: string;
  tourStatusId: number;
  projectId: number;
  project?: { id: number; projectCode: string; client?: { name: string } };
  tourServices?: any[];
  [key: string]: any;
}

interface Project {
  id: number;
  projectCode: string;
  client?: { name: string };
}

const STATUS_COLORS: Record<string, { bg: string; border: string; gradient: string; dot: string; text: string }> = {
  'Draft':             { bg: 'bg-slate-50 dark:bg-slate-900/60',   border: 'border-slate-200 dark:border-slate-800',  gradient: 'from-slate-500 to-slate-700',    dot: 'bg-slate-400',   text: 'text-slate-700 dark:text-slate-300' },
  'Services Proposal': { bg: 'bg-amber-50 dark:bg-amber-950/40',   border: 'border-amber-200 dark:border-amber-900/60',  gradient: 'from-amber-500 to-orange-600',   dot: 'bg-amber-400',   text: 'text-amber-700 dark:text-amber-300' },
  'Proposal':          { bg: 'bg-amber-50 dark:bg-amber-950/40',   border: 'border-amber-200 dark:border-amber-900/60',  gradient: 'from-amber-500 to-orange-600',   dot: 'bg-amber-400',   text: 'text-amber-700 dark:text-amber-300' },
  'Confirmed':         { bg: 'bg-indigo-50 dark:bg-indigo-950/40',  border: 'border-indigo-200 dark:border-indigo-900/60', gradient: 'from-indigo-500 to-blue-600',    dot: 'bg-indigo-400',  text: 'text-indigo-700 dark:text-indigo-300' },
  'In Progress':       { bg: 'bg-violet-50 dark:bg-violet-950/40',  border: 'border-violet-200 dark:border-violet-900/60', gradient: 'from-violet-500 to-purple-600',  dot: 'bg-violet-400',  text: 'text-violet-700 dark:text-violet-300' },
  'Completed':         { bg: 'bg-emerald-50 dark:bg-emerald-950/40', border: 'border-emerald-200 dark:border-emerald-900/60',gradient: 'from-emerald-500 to-green-600',  dot: 'bg-emerald-400', text: 'text-emerald-700 dark:text-emerald-300' },
  'Cancelled':         { bg: 'bg-rose-50 dark:bg-rose-950/40',    border: 'border-rose-200 dark:border-rose-900/60',   gradient: 'from-rose-500 to-red-600',       dot: 'bg-rose-400',    text: 'text-rose-700 dark:text-rose-300' },
  'Canceled':          { bg: 'bg-rose-50 dark:bg-rose-950/40',    border: 'border-rose-200 dark:border-rose-900/60',   gradient: 'from-rose-500 to-red-600',       dot: 'bg-rose-400',    text: 'text-rose-700 dark:text-rose-300' },
};

const getStatusColor = (name: string) => STATUS_COLORS[name] || STATUS_COLORS['Draft'];

const MultiSelectDropdown = ({ options, selectedValues, onChange, placeholder, icon: Icon }: any) => {
  const [open, setOpen] = useState(false);
  const dropdownRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const handleOutsideClick = (e: MouseEvent) => {
      if (dropdownRef.current && !dropdownRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    document.addEventListener('mousedown', handleOutsideClick);
    return () => document.removeEventListener('mousedown', handleOutsideClick);
  }, []);

  const toggleOption = (val: any) => {
    if (selectedValues.includes(val)) {
      onChange(selectedValues.filter((v: any) => v !== val));
    } else {
      onChange([...selectedValues, val]);
    }
  };

  const displayValue = selectedValues.length === 0 ? placeholder : `${selectedValues.length} selected`;

  return (
    <div className="relative" ref={dropdownRef}>
      <button
        type="button"
        suppressHydrationWarning
        onClick={() => setOpen(!open)}
        className="flex items-center gap-2 pl-3 pr-2 py-1.5 bg-slate-100 dark:bg-slate-900 rounded-full text-xs font-medium text-slate-700 dark:text-slate-300 hover:bg-slate-200 dark:hover:bg-slate-800 transition-colors focus:ring-1 focus:ring-blue-500 min-w-[120px] justify-between"
      >
        <div className="flex items-center gap-1.5">
          {Icon && <Icon className="w-3.5 h-3.5 text-slate-500 dark:text-slate-400" />}
          {displayValue}
        </div>
        <ChevronDown className="w-3.5 h-3.5 text-slate-400 ml-1" />
      </button>
      {open && (
        <div className="absolute top-full left-0 mt-1 w-56 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-lg shadow-xl z-50 max-h-60 overflow-y-auto py-1">
          {options.length === 0 ? <div className="px-3 py-2 text-xs text-slate-500 dark:text-slate-400">No options</div> : null}
          {options.map((opt: any) => (
            <div
              key={opt.value}
              onClick={() => toggleOption(opt.value)}
              className="flex items-center gap-2 px-3 py-2 text-xs text-slate-700 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 cursor-pointer"
            >
              <div className={`w-3.5 h-3.5 rounded-sm border flex items-center justify-center shrink-0 ${selectedValues.includes(opt.value) ? 'bg-blue-600 border-blue-600' : 'border-slate-300 dark:border-slate-600'}`}>
                {selectedValues.includes(opt.value) && <Check className="w-2.5 h-2.5 text-white" />}
              </div>
              <span className="truncate">{opt.label}</span>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};

export default function ToursPage() {
  const router = useRouter();
  const [user, setUser] = useState<UserSession | null>(null);
  const [tours, setTours] = useState<Tour[]>([]);

  useEffect(() => {
    setUser(getCurrentUser());
  }, []);
  const [statuses, setStatuses] = useState<TourStatus[]>(DEFAULT_STATUSES);
  const [projects, setProjects] = useState<Project[]>([]);
  const [guides, setGuides] = useState<{ id: number, name: string }[]>([]);
  const [loading, setLoading] = useState(true);
  const [fetchError, setFetchError] = useState<string | null>(null);
  const [selectedProjectIds, setSelectedProjectIds] = useState<number[]>([]);
  const [selectedStatusIds, setSelectedStatusIds] = useState<number[]>([]);
  const [selectedGuideIds, setSelectedGuideIds] = useState<number[]>([]);
  const [searchTerm, setSearchTerm] = useState('');
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [newTour, setNewTour] = useState({
    tourCode: '',
    destination: '',
    startDate: '',
    endDate: '',
    projectId: 0,
    tourStatusId: 1,
  });

  const [moveDropdownOpen, setMoveDropdownOpen] = useState<number | null>(null);
  const moveRef = useRef<HTMLDivElement>(null);
  const [draggedTourId, setDraggedTourId] = useState<number | null>(null);
  const [dragOverStatusId, setDragOverStatusId] = useState<number | null>(null);

  // Global collapse state & per-tour overrides
  const [isCollapsedAll, setIsCollapsedAll] = useState<boolean>(true);
  const [collapsedOverrides, setCollapsedOverrides] = useState<Record<number, boolean>>({});

  // Issue #92: Completed / Cancelled 30-day retention filter & archive expansion state
  const [archivedLoaded, setArchivedLoaded] = useState<boolean>(false);
  const [loadingArchived, setLoadingArchived] = useState<boolean>(false);
  const [archivedCountsFromServer, setArchivedCountsFromServer] = useState<{ total: number; completed: number; cancelled: number }>({
    total: 0,
    completed: 0,
    cancelled: 0,
  });
  const [expandedArchivedStatusIds, setExpandedArchivedStatusIds] = useState<Record<number, boolean>>({});

  useEffect(() => {
    try {
      const saved = typeof window !== 'undefined' ? localStorage.getItem('uno_tours_cards_collapsed') : null;
      if (saved !== null) {
        setIsCollapsedAll(saved === 'true');
      } else {
        setIsCollapsedAll(true);
      }
    } catch {}
  }, []);

  const isTourCollapsed = (tourId: number) => {
    if (collapsedOverrides[tourId] !== undefined) {
      return collapsedOverrides[tourId];
    }
    return isCollapsedAll;
  };

  const toggleTourCollapse = (tourId: number) => {
    setCollapsedOverrides(prev => {
      const current = isTourCollapsed(tourId);
      return { ...prev, [tourId]: !current };
    });
  };

  const handleToggleCollapseAll = () => {
    const next = !isCollapsedAll;
    setIsCollapsedAll(next);
    setCollapsedOverrides({});
    try {
      if (typeof window !== 'undefined') {
        localStorage.setItem('uno_tours_cards_collapsed', String(next));
      }
    } catch {}
  };

  const handleToggleLaneCollapse = (statusId: number, laneTours: Tour[]) => {
    const allCollapsed = laneTours.length > 0 && laneTours.every(t => isTourCollapsed(t.id));
    const newTarget = !allCollapsed;
    setCollapsedOverrides(prev => {
      const updated = { ...prev };
      laneTours.forEach(t => {
        updated[t.id] = newTarget;
      });
      return updated;
    });
  };

  const handleCreateTour = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      const payload = {
        ...newTour,
        arrivalDate: newTour.startDate || new Date().toISOString().split('T')[0],
        endDate: newTour.endDate || new Date(Date.now() + 7 * 86400000).toISOString().split('T')[0]
      };
      const res = await fetch(`${API}/tours`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify(payload),
      });
      if (res.ok) {
        setIsModalOpen(false);
        setNewTour({ tourCode: '', destination: '', startDate: '', endDate: '', projectId: 0, tourStatusId: 1 });
        fetchData();
      }
    } catch (err) {
      console.error(err);
    } finally {
      setSaving(false);
    }
  };

  const fetchData = async (forceIncludeArchived?: boolean) => {
    setLoading(true);
    setFetchError(null);
    const shouldIncludeArchived = forceIncludeArchived ?? archivedLoaded;
    try {
      const [toursRes, statusesRes, projectsRes, guidesRes] = await Promise.all([
        fetch(`${API}/tours?includeArchived=${shouldIncludeArchived ? 'true' : 'false'}&maxCompletedAgeDays=${DEFAULT_COMPLETED_RETENTION_DAYS}`, { cache: 'no-store', headers: getAuthHeaders() }),
        fetch(`${API}/tourstatuses`, { cache: 'no-store', headers: getAuthHeaders() }),
        fetch(`${API}/projects`, { cache: 'no-store', headers: getAuthHeaders() }),
        fetch(`${API}/guides`, { cache: 'no-store', headers: getAuthHeaders() }),
      ]);
      if (toursRes.ok) {
        const headerTotal = parseInt(toursRes.headers.get('X-Archived-Count') || '0', 10) || 0;
        const headerCompleted = parseInt(toursRes.headers.get('X-Archived-Completed-Count') || '0', 10) || 0;
        const headerCancelled = parseInt(toursRes.headers.get('X-Archived-Cancelled-Count') || '0', 10) || 0;
        setArchivedCountsFromServer({
          total: headerTotal,
          completed: headerCompleted,
          cancelled: headerCancelled,
        });
        setTours(await toursRes.json());
        if (shouldIncludeArchived) {
          setArchivedLoaded(true);
        }
      } else if (toursRes.status === 401) {
        setFetchError("Your session has expired (HTTP 401). Redirecting to sign in...");
      } else {
        setFetchError(`Failed to load tours (HTTP ${toursRes.status}). Please click Retry.`);
      }
      if (statusesRes.ok) {
        const s = await statusesRes.json();
        if (Array.isArray(s) && s.length > 0) {
          setStatuses(s.sort((a: TourStatus, b: TourStatus) => a.orderIndex - b.orderIndex));
        } else {
          setStatuses(DEFAULT_STATUSES);
        }
      } else {
        setStatuses(DEFAULT_STATUSES);
      }
      if (projectsRes.ok) setProjects(await projectsRes.json());
      if (guidesRes.ok) setGuides(await guidesRes.json());
    } catch (err) {
      console.warn('Backend API currently unreachable:', err);
      setFetchError("Unable to reach the UNO ERP API server. Please check your connection and click Retry.");
      setStatuses(DEFAULT_STATUSES);
    } finally {
      setLoading(false);
    }
  };

  const ensureArchivedLoaded = async () => {
    if (archivedLoaded || loadingArchived) return;
    setLoadingArchived(true);
    try {
      const toursRes = await fetch(
        `${API}/tours?includeArchived=true&maxCompletedAgeDays=${DEFAULT_COMPLETED_RETENTION_DAYS}`,
        { cache: 'no-store', headers: getAuthHeaders() }
      );
      if (toursRes.ok) {
        const headerTotal = parseInt(toursRes.headers.get('X-Archived-Count') || '0', 10) || 0;
        const headerCompleted = parseInt(toursRes.headers.get('X-Archived-Completed-Count') || '0', 10) || 0;
        const headerCancelled = parseInt(toursRes.headers.get('X-Archived-Cancelled-Count') || '0', 10) || 0;
        setArchivedCountsFromServer({
          total: headerTotal,
          completed: headerCompleted,
          cancelled: headerCancelled,
        });
        setTours(await toursRes.json());
        setArchivedLoaded(true);
      }
    } catch (err) {
      console.error('Failed to load archived tours:', err);
    } finally {
      setLoadingArchived(false);
    }
  };

  const handleToggleArchivedLane = async (statusId: number) => {
    const currentlyExpanded = Boolean(expandedArchivedStatusIds[statusId]);
    if (!currentlyExpanded) {
      await ensureArchivedLoaded();
      setExpandedArchivedStatusIds(prev => ({ ...prev, [statusId]: true }));
    } else {
      setExpandedArchivedStatusIds(prev => ({ ...prev, [statusId]: false }));
    }
  };

  // Global search & filter compatibility: automatically load archived tours so search matches all ages
  useEffect(() => {
    if ((searchTerm.trim().length > 0 || selectedProjectIds.length > 0 || selectedGuideIds.length > 0) && !archivedLoaded) {
      ensureArchivedLoaded();
    }
  }, [searchTerm, selectedProjectIds, selectedGuideIds, archivedLoaded]);

  const handleSeedStatuses = async () => {
    setLoading(true);
    try {
      for (const st of DEFAULT_STATUSES) {
        await fetch(`${API}/tourstatuses`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
          body: JSON.stringify({ name: st.name, orderIndex: st.orderIndex }),
        });
      }
      await fetchData();
    } catch (err) {
      console.error('Failed to seed tour statuses:', err);
      setStatuses(DEFAULT_STATUSES);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchData();
    const handleDataUpdated = () => { fetchData(); };
    window.addEventListener('uno-erp-data-updated', handleDataUpdated);
    return () => window.removeEventListener('uno-erp-data-updated', handleDataUpdated);
  }, []);

  // Close move dropdown on outside click
  useEffect(() => {
    const handler = (e: MouseEvent) => {
      if (moveRef.current && !moveRef.current.contains(e.target as Node)) {
        setMoveDropdownOpen(null);
      }
    };
    document.addEventListener('mousedown', handler);
    return () => document.removeEventListener('mousedown', handler);
  }, []);

  const handleMoveToStatus = async (tour: Tour, newStatusId: number) => {
    setMoveDropdownOpen(null);
    const previousStatusId = tour.tourStatusId;
    // Optimistic UI update
    setTours(prev => prev.map(t => t.id === tour.id ? { ...t, tourStatusId: newStatusId } : t));
    try {
      const { tourServices, bookings, passengers, project, tourStatus, missingMainServices, ...cleanTour } = tour as any;
      const res = await fetch(`${API}/tours/${tour.id}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({ ...cleanTour, tourStatusId: newStatusId }),
      });
      if (res.ok) {
        fetchData();
      } else {
        setTours(prev => prev.map(t => t.id === tour.id ? { ...t, tourStatusId: previousStatusId } : t));
        const errData = await res.json().catch(() => null);
        if (errData?.message) {
          alert(errData.message);
        }
      }
    } catch (err) {
      console.error('Failed to move tour:', err);
      setTours(prev => prev.map(t => t.id === tour.id ? { ...t, tourStatusId: previousStatusId } : t));
    }
  };

  // Drag and drop handlers
  const handleDragStart = (e: React.DragEvent, tour: Tour) => {
    setDraggedTourId(tour.id);
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', String(tour.id));
    if (e.currentTarget instanceof HTMLElement) {
      e.currentTarget.style.opacity = '0.5';
    }
  };

  const handleDragEnd = (e: React.DragEvent) => {
    setDraggedTourId(null);
    setDragOverStatusId(null);
    if (e.currentTarget instanceof HTMLElement) {
      e.currentTarget.style.opacity = '1';
    }
  };

  const handleDragOver = (e: React.DragEvent, statusId: number) => {
    e.preventDefault();
    e.dataTransfer.dropEffect = 'move';
    setDragOverStatusId(statusId);
  };

  const handleDragLeave = (e: React.DragEvent) => {
    const relatedTarget = e.relatedTarget as HTMLElement;
    if (!e.currentTarget.contains(relatedTarget)) {
      setDragOverStatusId(null);
    }
  };

  const handleDrop = async (e: React.DragEvent, targetStatusId: number) => {
    e.preventDefault();
    setDragOverStatusId(null);
    const tourId = parseInt(e.dataTransfer.getData('text/plain'));
    const tour = tours.find(t => t.id === tourId);
    if (tour && tour.tourStatusId !== targetStatusId) {
      await handleMoveToStatus(tour, targetStatusId);
    }
    setDraggedTourId(null);
  };

  const getProjectName = (tour: Tour): string => {
    if (tour.project?.client?.name) return tour.project.client.name;
    if (tour.project?.projectCode) return tour.project.projectCode;
    const proj = projects.find(p => p.id === tour.projectId);
    return proj?.projectCode || proj?.client?.name || `Project #${tour.projectId}`;
  };

  const getProjectCode = (tour: Tour): string => {
    if (tour.project?.projectCode) return tour.project.projectCode;
    const proj = projects.find(p => p.id === tour.projectId);
    return proj?.projectCode || `PRJ-${tour.projectId}`;
  };

  const getGuideNames = (tour: Tour): string => {
    const mainGuide = tour.guideId;
    const svcGuides = tour.tourServices?.filter((s: any) => s.guideId).map((s: any) => s.guideId) || [];
    const guideIds = Array.from(new Set([mainGuide, ...svcGuides].filter(Boolean)));
    
    const namesFromId = guideIds.map((id: any) => guides.find(g => g.id === id)?.name).filter(Boolean);
    if (namesFromId.length > 0) return namesFromId.join(', ');

    const svcGuideNames = tour.tourServices?.map((s: any) => s.guideName).filter(Boolean) || [];
    if (svcGuideNames.length > 0) return Array.from(new Set(svcGuideNames)).join(', ');

    const guideSvc = tour.tourServices?.find((s: any) => s.serviceCategoryId === 4 || (s.description || '').toLowerCase().includes('guide'));
    if (guideSvc?.description) {
      return guideSvc.description.replace(/^Guide\s*-\s*/i, '').trim();
    }

    return '';
  };

  const filtered = tours.filter(t => {
    // If logged in as Guide, only display tours assigned to this guide
    if (user?.role === 'Guide' && user.guideId) {
      const isAssigned = t.tourServices && t.tourServices.some((ts: any) => ts.guideId === user.guideId);
      if (!isAssigned) return false;
    }
    if (selectedProjectIds.length > 0 && !selectedProjectIds.includes(t.projectId)) return false;
    if (selectedStatusIds.length > 0 && !selectedStatusIds.includes(t.tourStatusId)) return false;
    
    if (selectedGuideIds.length > 0) {
      if (!t.tourServices) return false;
      const tourGuideIds = t.tourServices.filter((ts: any) => ts.guideId).map((ts: any) => ts.guideId);
      const matchesGuide = selectedGuideIds.some(id => tourGuideIds.includes(id));
      if (!matchesGuide) return false;
    }

    if (searchTerm) {
      const term = searchTerm.toLowerCase();
      return (
        t.tourCode?.toLowerCase().includes(term) ||
        t.destination?.toLowerCase().includes(term) ||
        getProjectName(t).toLowerCase().includes(term)
      );
    }
    return true;
  });

  return (
    <div className="flex flex-col h-full overflow-hidden">
      <header className="bg-white dark:bg-[#0F172A] border-b border-slate-200 dark:border-slate-800 shrink-0 z-20">
        <div className="min-h-14 py-2 md:py-0 md:h-14 flex flex-wrap md:flex-nowrap items-center justify-between gap-2 px-3 md:px-6 border-b border-slate-100 dark:border-slate-800">
          <div className="flex items-center gap-3 md:gap-6 flex-wrap">
            <Can perform="edit-tours">
              <button
                onClick={() => setIsModalOpen(true)}
                className="flex items-center px-3 py-1.5 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white font-medium rounded-lg shadow-sm transition-all hover:-translate-y-0.5 text-xs"
              >
                <Plus className="w-3.5 h-3.5 mr-1" /> New Tour
              </button>
            </Can>
            
            <div className="flex items-center">
              <h1 className="text-sm font-bold text-slate-900 dark:text-white tracking-tight flex items-center gap-1.5">
                <div className="p-0.5 bg-gradient-to-br from-blue-500 to-indigo-600 rounded shadow-sm">
                  <FileText className="w-3 h-3 text-white" />
                </div>
                {user?.role === 'Guide' ? 'My Assigned Tours' : 'Tours Board'}
              </h1>
            </div>
          </div>

          {/* Header Controls: Collapse / Extend Cards Toggle */}
          <div className="flex items-center gap-3">
            <button
              type="button"
              data-testid="toggle-collapse-all"
              onClick={handleToggleCollapseAll}
              title={isCollapsedAll ? 'Extend all tour cards (SS1 view)' : 'Collapse all tour cards (SS2 view)'}
              className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg border text-xs font-semibold transition-all shadow-2xs ${
                isCollapsedAll
                  ? 'bg-blue-50 dark:bg-blue-950/60 border-blue-200 dark:border-blue-800 text-blue-600 dark:text-cyan-400 hover:bg-blue-100 dark:hover:bg-blue-900/40'
                  : 'bg-white dark:bg-slate-900 border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800'
              }`}
            >
              {isCollapsedAll ? (
                <>
                  <Maximize2 className="w-3.5 h-3.5 text-blue-600 dark:text-cyan-400" />
                  <span>Extend All</span>
                </>
              ) : (
                <>
                  <Minimize2 className="w-3.5 h-3.5 text-slate-500 dark:text-slate-400" />
                  <span>Collapse All</span>
                </>
              )}
            </button>
          </div>
        </div>

        {/* Filters Row */}
        <div className="min-h-12 py-2 md:py-0 md:h-12 flex flex-wrap md:flex-nowrap items-center px-3 md:px-6 gap-2 md:gap-4 bg-slate-50/50 dark:bg-slate-900/50">
          <div className="relative w-full sm:w-64 shrink-0">
            <Search className="w-3.5 h-3.5 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
            <input
              type="text"
              placeholder="Search tours..."
              value={searchTerm}
              onChange={e => setSearchTerm(e.target.value)}
              suppressHydrationWarning
              className="w-full pl-9 pr-3 py-1.5 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 rounded-full focus:ring-1 focus:ring-blue-500 text-xs transition-all outline-none text-slate-800 dark:text-slate-100"
            />
          </div>
          
          <div className="hidden sm:block h-4 w-px bg-slate-200 dark:bg-slate-700 mx-1"></div>

          <MultiSelectDropdown 
            options={projects.map(p => ({ label: `${p.projectCode} ${p.client?.name ? `(${p.client.name})` : ''}`, value: p.id }))}
            selectedValues={selectedProjectIds}
            onChange={setSelectedProjectIds}
            placeholder="Projects"
            icon={Folder}
          />
          <MultiSelectDropdown 
            options={statuses.map(s => ({ label: s.name, value: s.id }))}
            selectedValues={selectedStatusIds}
            onChange={setSelectedStatusIds}
            placeholder="Statuses"
            icon={Filter}
          />
          <MultiSelectDropdown 
            options={guides.map(g => ({ label: g.name, value: g.id }))}
            selectedValues={selectedGuideIds}
            onChange={setSelectedGuideIds}
            placeholder="Guides"
            icon={User}
          />
        </div>
      </header>

      {/* Content */}
      <div className="flex-1 min-h-0 overflow-x-auto overflow-y-hidden p-4 bg-slate-50/50 dark:bg-[#0B0F19]">
        <div className="relative z-0 h-full flex flex-col">
          {fetchError && (
            <div data-testid="tours-fetch-error" className="mb-4 p-4 bg-amber-50 border border-amber-200 rounded-2xl flex items-center justify-between text-amber-900 text-xs shadow-sm shrink-0">
              <div className="flex items-center gap-2.5">
                <AlertTriangle className="w-5 h-5 text-amber-600 shrink-0" />
                <span className="font-medium">{fetchError}</span>
              </div>
              <button
                onClick={() => { setFetchError(null); fetchData(); }}
                className="px-3 py-1.5 bg-amber-600 hover:bg-amber-700 text-white rounded-lg text-xs font-semibold transition-colors"
              >
                Retry Connection
              </button>
            </div>
          )}

          {loading ? (
            <div className="flex justify-center items-center py-32">
              <Loader2 className="w-12 h-12 animate-spin text-blue-600" />
            </div>
          ) : statuses.length === 0 ? (
            <div className="flex flex-col items-center justify-center py-24 text-center">
              <FolderOpen className="w-16 h-16 text-slate-300 mb-4" />
              <h3 className="text-lg font-bold text-slate-700 mb-2">No tour statuses found</h3>
              <p className="text-slate-500 max-w-md mb-4">Tour statuses have not been loaded or configured yet.</p>
              <button
                onClick={handleSeedStatuses}
                className="px-4 py-2 bg-blue-600 hover:bg-blue-700 text-white rounded-lg text-sm font-semibold shadow-sm transition-colors"
              >
                Initialize Default Statuses
              </button>
            </div>
          ) : (
            <div className="flex-1 min-h-0 flex gap-3 pb-2">
              {statuses.map(status => {
                const color = getStatusColor(status.name);
                const columnTours = filtered.filter(t => t.tourStatusId === status.id);
                const isArchivableLane = isArchivableStatus(status.id, status.name);
                const hasActiveSearch = searchTerm.trim().length > 0;
                const activeLaneTours = isArchivableLane
                  ? columnTours.filter(t => !isTourArchivedByAge(t, status.name, DEFAULT_COMPLETED_RETENTION_DAYS))
                  : columnTours;
                const archivedLaneTours = isArchivableLane
                  ? columnTours.filter(t => isTourArchivedByAge(t, status.name, DEFAULT_COMPLETED_RETENTION_DAYS))
                  : [];

                const serverArchivedCountForLane =
                  status.id === 5
                    ? archivedCountsFromServer.completed
                    : status.id === 6
                      ? archivedCountsFromServer.cancelled
                      : 0;
                const archivedCountForLane = isArchivableLane
                  ? (archivedLoaded ? archivedLaneTours.length : Math.max(archivedLaneTours.length, serverArchivedCountForLane))
                  : 0;
                const isLaneArchivedExpanded = Boolean(expandedArchivedStatusIds[status.id]) || hasActiveSearch;
                const visibleLaneTours = isArchivableLane && !isLaneArchivedExpanded
                  ? activeLaneTours
                  : columnTours;

                return (
                  <div
                    key={status.id}
                    data-testid={`tour-lane-${status.id}`}
                    className={`flex-1 min-w-[160px] h-full min-h-0 flex flex-col transition-colors duration-200 ${dragOverStatusId === status.id ? 'ring-2 ring-blue-400 rounded-xl' : ''}`}
                    onDragOver={(e) => handleDragOver(e, status.id)}
                    onDragLeave={handleDragLeave}
                    onDrop={(e) => handleDrop(e, status.id)}
                  >
                    {/* Column header */}
                    <div className={`bg-gradient-to-r ${color.gradient} rounded-t-xl px-3 py-2 shadow-sm shrink-0`}>
                      <div className="flex items-center justify-between gap-1.5">
                        <h3 className="text-white font-semibold text-xs tracking-wide truncate">{status.name}</h3>
                        <div className="flex items-center gap-1.5 shrink-0">
                          <span
                            data-testid={`lane-count-${status.id}`}
                            title={
                              isArchivableLane && archivedCountForLane > 0 && !isLaneArchivedExpanded
                                ? `${visibleLaneTours.length} recent (+${archivedCountForLane} archived > 30 days)`
                                : `${visibleLaneTours.length} tours`
                            }
                            className="bg-white/20 text-white text-[10px] font-bold px-2 py-0.5 rounded-full flex-shrink-0"
                          >
                            {visibleLaneTours.length}
                          </span>
                          {visibleLaneTours.length > 0 && (
                            <button
                              type="button"
                              data-testid={`toggle-lane-${status.id}`}
                              onClick={() => handleToggleLaneCollapse(status.id, visibleLaneTours)}
                              title={visibleLaneTours.every(t => isTourCollapsed(t.id)) ? `Extend ${status.name} lane` : `Collapse ${status.name} lane`}
                              className="text-white/80 hover:text-white p-0.5 rounded hover:bg-white/20 transition-colors"
                            >
                              {visibleLaneTours.every(t => isTourCollapsed(t.id)) ? (
                                <ChevronsDown className="w-3.5 h-3.5" />
                              ) : (
                                <ChevronsUp className="w-3.5 h-3.5" />
                              )}
                            </button>
                          )}
                        </div>
                      </div>
                    </div>

                    {/* Column body */}
                    <div className={`flex-1 min-h-0 ${color.bg} ${color.border} border border-t-0 rounded-b-xl p-2 space-y-2 overflow-y-auto transition-colors duration-200 ${dragOverStatusId === status.id ? 'bg-blue-50/50 dark:bg-blue-950/30' : ''}`}>
                      {visibleLaneTours.length === 0 ? (
                        <div className="flex flex-col items-center justify-center py-8 text-center">
                          <div className={`w-10 h-10 rounded-full ${color.bg} flex items-center justify-center mb-2`}>
                            <Map className="w-5 h-5 text-slate-300" />
                          </div>
                          <p className="text-xs text-slate-400 font-medium">
                            {isArchivableLane && archivedCountForLane > 0
                              ? 'No recent tours (last 30 days)'
                              : 'No tours'}
                          </p>
                        </div>
                      ) : (
                        visibleLaneTours.map(tour => {
                          const isCollapsed = isTourCollapsed(tour.id);
                          const projCode = getProjectCode(tour);
                          const isArchivedTour = isArchivableLane && isTourArchivedByAge(tour, status.name, DEFAULT_COMPLETED_RETENTION_DAYS);
                          return (
                          <div
                            key={tour.id}
                            draggable={user?.role !== 'Guide'}
                            onDragStart={(e) => user?.role !== 'Guide' && handleDragStart(e, tour)}
                            onDragEnd={handleDragEnd}
                            data-testid={`tour-card-${tour.id}`}
                            data-collapsed={isCollapsed ? 'true' : 'false'}
                            data-archived={isArchivedTour ? 'true' : 'false'}
                            className={`group rounded-xl border shadow-sm hover:shadow-md hover:border-blue-300 dark:hover:border-slate-700 transition-colors duration-150 cursor-grab active:cursor-grabbing overflow-hidden ${
                              isArchivedTour
                                ? 'bg-slate-50/90 dark:bg-slate-900/80 border-dashed border-slate-300 dark:border-slate-700'
                                : 'bg-white dark:bg-[#1E293B] border-slate-200/80 dark:border-slate-800'
                            } ${draggedTourId === tour.id ? 'opacity-50' : ''}`}
                          >
                            <div
                              onClick={() => router.push(`/projects/${tour.projectId}/tours/${tour.id}`)}
                              onDoubleClick={(e) => {
                                e.stopPropagation();
                                toggleTourCollapse(tour.id);
                              }}
                              className={isCollapsed ? "p-2 cursor-pointer select-none" : "p-2.5 cursor-pointer"}
                            >
                              <div className={`flex items-center justify-between gap-1.5 min-w-0 ${isCollapsed ? 'mb-0' : 'mb-2'}`}>
                                <span
                                  title={tour.tourCode}
                                  className="text-[10px] font-bold text-blue-600 dark:text-blue-400 bg-blue-50 dark:bg-blue-950/60 px-1.5 py-0.5 rounded truncate max-w-[105px] shrink-0"
                                >
                                  {tour.tourCode}
                                </span>
                                <div className="flex items-center gap-1 min-w-0 shrink-0">
                                  {isArchivedTour ? (
                                    <span
                                      data-testid={`archived-badge-${tour.id}`}
                                      title={`Archived tour (${projCode})`}
                                      className="inline-flex items-center gap-0.5 text-[9px] font-bold uppercase tracking-wide px-1.5 py-0.5 rounded bg-amber-100 dark:bg-amber-950/70 text-amber-800 dark:text-amber-300 border border-amber-200 dark:border-amber-800 shrink-0"
                                    >
                                      <Archive className="w-2.5 h-2.5 shrink-0" />
                                      Archived
                                    </span>
                                  ) : (
                                    <span
                                      title={projCode}
                                      className="text-[9px] font-medium text-slate-500 dark:text-slate-400 bg-slate-50 dark:bg-slate-900/80 px-1.5 py-0.5 rounded flex items-center gap-1 min-w-0 max-w-[85px]"
                                    >
                                      <Folder className="w-2.5 h-2.5 shrink-0" />
                                      <span className="truncate">{projCode}</span>
                                    </span>
                                  )}
                                  <button
                                    type="button"
                                    data-testid={`toggle-card-${tour.id}`}
                                    onClick={(e) => {
                                      e.stopPropagation();
                                      toggleTourCollapse(tour.id);
                                    }}
                                    title={isCollapsed ? 'Extend card (SS1)' : 'Collapse card (SS2)'}
                                    className="opacity-0 group-hover:opacity-100 transition-opacity p-0.5 rounded hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 shrink-0"
                                  >
                                    {isCollapsed ? <ChevronDown className="w-3 h-3" /> : <ChevronUp className="w-3 h-3" />}
                                  </button>
                                </div>
                              </div>

                              {!isCollapsed && (
                                <>
                                  <div className="flex items-center gap-1.5 mb-2">
                                    <MapPin className="w-3 h-3 text-slate-400 flex-shrink-0" />
                                    <h4 className="font-semibold text-xs text-slate-800 dark:text-slate-100 group-hover:text-blue-700 dark:group-hover:text-blue-400 transition-colors truncate">
                                      {tour.destination || 'No destination'}
                                    </h4>
                                  </div>

                                  <div className="space-y-1">
                                    <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                      <Users className="w-3 h-3 text-slate-400" />
                                      <span>{tour.pax || 0} pax</span>
                                    </div>
                                    <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                      <CalendarDays className="w-3 h-3 text-slate-400" />
                                      <span>
                                        {formatDate(tour.startDate || tour.arrivalDate)} → {formatDate(tour.endDate)}
                                      </span>
                                    </div>
                                    <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                      <Folder className="w-3 h-3 text-slate-400" />
                                      <span className="truncate">{getProjectName(tour)}</span>
                                    </div>
                                    <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                      <User className="w-3 h-3 text-slate-400" />
                                      <span className="truncate">{getGuideNames(tour) || 'No Guide Assigned'}</span>
                                    </div>
                                  </div>
                                </>
                              )}
                            </div>

                            {/* Move action */}
                            {!isCollapsed && (
                              <div className="relative border-t border-slate-100 dark:border-slate-800 px-2.5 py-1.5" ref={moveDropdownOpen === tour.id ? moveRef : undefined}>
                                <button
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    setMoveDropdownOpen(moveDropdownOpen === tour.id ? null : tour.id);
                                  }}
                                  className="flex items-center gap-1 text-[10px] font-medium text-slate-400 hover:text-blue-600 dark:hover:text-blue-400 transition-colors w-full"
                                >
                                  <ArrowRight className="w-2.5 h-2.5" />
                                  Move to…
                                  <ChevronDown className="w-3 h-3 ml-auto" />
                                </button>

                                {moveDropdownOpen === tour.id && (
                                  <div className="absolute left-0 right-0 bottom-full mb-1 bg-white dark:bg-slate-900 rounded-lg shadow-xl border border-slate-200 dark:border-slate-800 z-30 py-1 mx-2">
                                    {statuses.filter(s => s.id !== tour.tourStatusId).map(s => {
                                      const sc = getStatusColor(s.name);
                                      return (
                                        <button
                                          key={s.id}
                                          onClick={(e) => {
                                            e.stopPropagation();
                                            handleMoveToStatus(tour, s.id);
                                          }}
                                          className="w-full flex items-center gap-2 px-3 py-2 text-xs font-medium text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 transition-colors text-left"
                                        >
                                          <span className={`w-2 h-2 rounded-full ${sc.dot}`} />
                                          {s.name}
                                        </button>
                                      );
                                    })}
                                  </div>
                                )}
                              </div>
                            )}
                          </div>
                          );
                        })
                      )}

                      {/* Issue #92: In-Lane Archive Toggle Button for Completed & Cancelled Lanes */}
                      {isArchivableLane && !hasActiveSearch && archivedCountForLane > 0 && (
                        <button
                          type="button"
                          data-testid={`toggle-archived-lane-${status.id}`}
                          disabled={loadingArchived}
                          onClick={() => handleToggleArchivedLane(status.id)}
                          className={`w-full mt-1 py-2 px-2.5 rounded-xl border text-[11px] font-semibold flex items-center justify-center gap-1.5 transition-all cursor-pointer ${
                            isLaneArchivedExpanded
                              ? 'border-slate-300 dark:border-slate-700 bg-slate-100/90 dark:bg-slate-800/80 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200'
                              : 'border-dashed border-slate-300 dark:border-slate-700 bg-white/85 dark:bg-slate-900/70 hover:bg-slate-100 dark:hover:bg-slate-800 text-slate-600 dark:text-slate-300 shadow-2xs'
                          }`}
                        >
                          {loadingArchived ? (
                            <>
                              <Loader2 className="w-3.5 h-3.5 animate-spin text-blue-500 shrink-0" />
                              <span>Loading older tours...</span>
                            </>
                          ) : isLaneArchivedExpanded ? (
                            <>
                              <ChevronUp className="w-3.5 h-3.5 shrink-0" />
                              <span>Hide older tours ({archivedCountForLane} archived)</span>
                            </>
                          ) : (
                            <>
                              <FolderOpen className="w-3.5 h-3.5 text-amber-500 shrink-0" />
                              <span>Show older tours (+{archivedCountForLane} archived)</span>
                            </>
                          )}
                        </button>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>

      {/* Create Tour Modal */}
      {isModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 backdrop-blur-sm p-4">
          <div className="bg-white dark:bg-[#1E293B] rounded-xl shadow-xl w-full max-w-md overflow-hidden flex flex-col max-h-[90vh] border border-slate-100 dark:border-slate-800">
            <div className="px-6 py-4 border-b border-slate-100 dark:border-slate-800 flex justify-between items-center bg-slate-50/50 dark:bg-slate-900/50">
              <h2 className="text-lg font-bold text-slate-800 dark:text-white">Create New Tour</h2>
              <button onClick={() => setIsModalOpen(false)} className="text-slate-400 hover:text-slate-600 dark:hover:text-slate-300 transition-colors">
                <X className="w-5 h-5" />
              </button>
            </div>
            <form onSubmit={handleCreateTour} className="p-6 overflow-y-auto flex-1 flex flex-col gap-4">
              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">Tour Code</label>
                <input required type="text" value={newTour.tourCode} onChange={e => setNewTour({...newTour, tourCode: e.target.value})} className="w-full px-3 py-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-lg text-sm focus:ring-2 focus:ring-blue-500 focus:border-blue-500 outline-none transition-all" placeholder="e.g. EU-2025" />
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">Destination</label>
                <input required type="text" value={newTour.destination} onChange={e => setNewTour({...newTour, destination: e.target.value})} className="w-full px-3 py-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-lg text-sm focus:ring-2 focus:ring-blue-500 focus:border-blue-500 outline-none transition-all" placeholder="e.g. Paris, France" />
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">Project</label>
                <select required value={newTour.projectId || ''} onChange={e => setNewTour({...newTour, projectId: Number(e.target.value)})} className="w-full px-3 py-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-lg text-sm focus:ring-2 focus:ring-blue-500 focus:border-blue-500 outline-none transition-all">
                  <option value="" disabled>Select a Project...</option>
                  {projects.map(p => (
                    <option key={p.id} value={p.id}>{p.projectCode} {p.client?.name ? `(${p.client.name})` : ''}</option>
                  ))}
                </select>
              </div>
              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">Start Date</label>
                  <input required type="date" value={newTour.startDate} onChange={e => setNewTour({...newTour, startDate: e.target.value})} className="w-full px-3 py-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-lg text-sm focus:ring-2 focus:ring-blue-500 focus:border-blue-500 outline-none transition-all" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1.5">End Date</label>
                  <input required type="date" value={newTour.endDate} onChange={e => setNewTour({...newTour, endDate: e.target.value})} className="w-full px-3 py-2 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-lg text-sm focus:ring-2 focus:ring-blue-500 focus:border-blue-500 outline-none transition-all" />
                </div>
              </div>
              <div className="mt-4 flex justify-end gap-3 pt-4 border-t border-slate-100 dark:border-slate-800">
                <button type="button" onClick={() => setIsModalOpen(false)} className="px-4 py-2 text-sm font-medium text-slate-600 dark:text-slate-400 hover:bg-slate-50 dark:hover:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg transition-colors">Cancel</button>
                <button type="submit" disabled={saving} className="px-4 py-2 text-sm font-medium text-white bg-blue-600 hover:bg-blue-700 rounded-lg transition-colors flex items-center gap-2">
                  {saving && <Loader2 className="w-4 h-4 animate-spin" />}
                  Create Tour
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
