"use client"
import React, { useEffect, useState, useRef } from 'react';
import { useParams, useRouter } from 'next/navigation';
import { ArrowLeft, Loader2, Edit, Trash2, LayoutDashboard, Users, LineChart, Plus, X, MapPin, CalendarDays, Users as UsersIcon, DollarSign, Save, PlaneLanding, PlaneTakeoff, History, ExternalLink, TrendingUp, Scale, Compass, Maximize2, Minimize2, ChevronDown, ChevronUp, ChevronRight, Folder, FolderOpen, FileText, Archive } from 'lucide-react';
import Can from '@/components/Can';
import { getAuthHeaders } from '@/lib/auth';
import EntityAuditHistorySection from '@/components/EntityAuditHistorySection';
import ProjectItinerariesTab from '@/components/projects/ProjectItinerariesTab';
import { formatDate, getFlightAwareUrl } from '@/lib/utils';
import { isArchivableStatus, isTourArchivedByAge, DEFAULT_COMPLETED_RETENTION_DAYS } from '@/lib/tourRetention';
import { DndContext, DragOverlay, closestCorners, KeyboardSensor, PointerSensor, useSensor, useSensors, useDroppable } from '@dnd-kit/core';
import { SortableContext, sortableKeyboardCoordinates, verticalListSortingStrategy } from '@dnd-kit/sortable';
import { useSortable } from '@dnd-kit/sortable';
import { CSS } from '@dnd-kit/utilities';
import { getApiUrl } from '@/lib/apiConfig';
import { useFeatureFlags, FEATURE_FLAGS } from '@/context/FeatureFlagsContext';
import NumericInput from '@/components/ui/NumericInput';
import ProjectFinanceCockpitTab from '@/components/projects/ProjectFinanceCockpitTab';

const API = getApiUrl();

interface Client { id: number; name: string; location?: string; avatarUrl?: string; }
interface TourStatus { id: number; name: string; orderIndex: number; }
interface Tour {
  id: number;
  tourCode: string;
  destination: string;
  arrivalDate: string;
  endDate: string;
  pax: number;
  adults?: number;
  children?: number;
  infants?: number;
  baseFee?: number;
  totalFee?: number;
  tourStatusId: number;
  projectId: number;
  arrivalFlight?: string;
  departureFlight?: string;
  [key: string]: any;
}
interface Project {
  id: number;
  projectCode: string;
  clientId: number;
  client?: Client;
  startDate: string;
  endDate: string;
  description?: string;
  approxBudget: number;
  [key: string]: any;
}

/* ──── Tour Card (Sortable) ──── */
function SortableTourCard({ id, tour, projectId, isCollapsed, onToggleCollapse, isArchived }: { id: string; tour: Tour; projectId: number; isCollapsed?: boolean; onToggleCollapse?: (id: number) => void; isArchived?: boolean }) {
  const { attributes, listeners, setNodeRef, transform, transition, isDragging } = useSortable({ id, data: tour });
  const style = { transform: CSS.Transform.toString(transform), transition, opacity: isDragging ? 0.5 : 1 };
  return (
    <div
      ref={setNodeRef}
      style={style}
      {...attributes}
      {...listeners}
      data-testid={`tour-card-${tour.id}`}
      data-collapsed={isCollapsed ? 'true' : 'false'}
      data-archived={isArchived ? 'true' : 'false'}
      onClick={() => window.location.href = `/projects/${projectId}/tours/${tour.id}`}
      onDoubleClick={(e) => {
        if (onToggleCollapse) {
          e.stopPropagation();
          onToggleCollapse(tour.id);
        }
      }}
      className={`rounded-xl border shadow-sm cursor-pointer mb-3 hover:shadow-md hover:border-blue-300 dark:hover:border-blue-500 transition-all group ${
        isArchived
          ? 'bg-slate-50/90 dark:bg-slate-900/80 border-dashed border-slate-300 dark:border-slate-700'
          : 'bg-white dark:bg-[#1E293B] border-slate-200 dark:border-slate-800'
      } ${
        isCollapsed ? 'p-2' : 'p-4'
      }`}
    >
      <div className={`flex justify-between items-center gap-1.5 ${isCollapsed ? 'mb-0' : 'mb-2'}`}>
        <div className="flex items-center gap-1.5 min-w-0">
          <span className="text-xs font-bold text-blue-600 dark:text-blue-400 bg-blue-50 dark:bg-blue-950/50 px-2 py-1 rounded-md truncate">{tour.tourCode}</span>
          {isArchived && (
            <span
              data-testid={`archived-badge-${tour.id}`}
              className="inline-flex items-center gap-0.5 text-[9px] font-bold uppercase tracking-wide px-1.5 py-0.5 rounded bg-amber-100 dark:bg-amber-950/70 text-amber-800 dark:text-amber-300 border border-amber-200 dark:border-amber-800 shrink-0"
            >
              <Archive className="w-2.5 h-2.5" />
              Archived
            </span>
          )}
        </div>
        <div className="flex items-center gap-1.5">
          <div className="flex items-center text-slate-500 dark:text-slate-400 text-xs font-medium">
            <UsersIcon className="w-3 h-3 mr-1" /> {tour.pax} Pax
          </div>
          {onToggleCollapse && (
            <button
              type="button"
              data-testid={`toggle-card-${tour.id}`}
              onClick={(e) => {
                e.stopPropagation();
                onToggleCollapse(tour.id);
              }}
              title={isCollapsed ? "Extend card" : "Collapse card"}
              className="opacity-0 group-hover:opacity-100 transition-opacity p-0.5 rounded hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-400"
            >
              {isCollapsed ? <ChevronDown className="w-3 h-3" /> : <ChevronUp className="w-3 h-3" />}
            </button>
          )}
        </div>
      </div>
      {!isCollapsed && (
        <>
          <h4 className="font-bold text-slate-800 dark:text-slate-100 text-sm mb-1 flex items-center">
            <MapPin className="w-3.5 h-3.5 mr-1 text-indigo-400" /> {tour.destination}
          </h4>
          <p className="text-xs text-slate-500 dark:text-slate-400 mb-3">
            {formatDate(tour.arrivalDate)} — {formatDate(tour.endDate)}
          </p>
          <div className="space-y-1.5 border-t border-slate-100 dark:border-slate-800 pt-3">
            <div className="flex items-center text-xs text-slate-600 dark:text-slate-300">
              <PlaneLanding className="w-3.5 h-3.5 mr-2 text-indigo-400 shrink-0" />
              {tour.arrivalFlight && tour.arrivalFlight !== 'TBD' ? (
                <a
                  href={getFlightAwareUrl(tour.arrivalFlight)}
                  target="_blank"
                  rel="noopener noreferrer"
                  onClick={(e) => e.stopPropagation()}
                  title={`Track ${tour.arrivalFlight} live on FlightAware`}
                  className="inline-flex items-center gap-1 font-semibold text-indigo-600 dark:text-indigo-400 hover:text-indigo-800 dark:hover:text-indigo-300 hover:underline truncate cursor-pointer"
                >
                  <span>{tour.arrivalFlight}</span>
                  <ExternalLink className="w-2.5 h-2.5 shrink-0" />
                </a>
              ) : (
                <span className="truncate text-slate-400">{tour.arrivalFlight || 'TBD'}</span>
              )}
            </div>
            <div className="flex items-center text-xs text-slate-600 dark:text-slate-300">
              <PlaneTakeoff className="w-3.5 h-3.5 mr-2 text-indigo-400 shrink-0" />
              {tour.departureFlight && tour.departureFlight !== 'TBD' ? (
                <a
                  href={getFlightAwareUrl(tour.departureFlight)}
                  target="_blank"
                  rel="noopener noreferrer"
                  onClick={(e) => e.stopPropagation()}
                  title={`Track ${tour.departureFlight} live on FlightAware`}
                  className="inline-flex items-center gap-1 font-semibold text-indigo-600 dark:text-indigo-400 hover:text-indigo-800 dark:hover:text-indigo-300 hover:underline truncate cursor-pointer"
                >
                  <span>{tour.departureFlight}</span>
                  <ExternalLink className="w-2.5 h-2.5 shrink-0" />
                </a>
              ) : (
                <span className="truncate text-slate-400">{tour.departureFlight || 'TBD'}</span>
              )}
            </div>
          </div>
        </>
      )}
    </div>
  );
}

/* ──── Droppable Column for Kanban ──── */
function DroppableColumn({
  status,
  tours,
  projectId,
  isTourCollapsed,
  onToggleTourCollapse,
  showArchived,
  onToggleArchived,
}: {
  status: TourStatus;
  tours: Tour[];
  projectId: number;
  isTourCollapsed: (id: number) => boolean;
  onToggleTourCollapse: (id: number) => void;
  showArchived: boolean;
  onToggleArchived: () => void;
}) {
  const { setNodeRef, isOver } = useDroppable({ id: `col-${status.id}` });
  const isArchivableLane = isArchivableStatus(status.id, status.name);
  const activeTours = isArchivableLane
    ? tours.filter(t => !isTourArchivedByAge(t, status.name, DEFAULT_COMPLETED_RETENTION_DAYS))
    : tours;
  const archivedTours = isArchivableLane
    ? tours.filter(t => isTourArchivedByAge(t, status.name, DEFAULT_COMPLETED_RETENTION_DAYS))
    : [];
  const visibleTours = isArchivableLane && !showArchived ? activeTours : tours;

  return (
    <div
      data-testid={`project-tour-lane-${status.id}`}
      className={`kanban-column flex flex-col rounded-2xl w-80 shrink-0 border overflow-hidden h-full transition-colors ${isOver ? 'border-blue-400 bg-blue-50/60 dark:bg-blue-950/40' : 'bg-slate-100/50 dark:bg-slate-900/60 border-slate-200 dark:border-slate-800'}`}
    >
      <div className="p-4 border-b border-slate-200 dark:border-slate-800 bg-slate-100 dark:bg-slate-900/80 flex justify-between items-center sticky top-0 z-10">
        <h3 className="font-bold text-slate-700 dark:text-slate-200">{status.name}</h3>
        <span
          data-testid={`project-lane-count-${status.id}`}
          title={
            isArchivableLane && archivedTours.length > 0 && !showArchived
              ? `${visibleTours.length} recent (+${archivedTours.length} archived > 30 days)`
              : `${visibleTours.length} tours`
          }
          className="bg-slate-200 dark:bg-slate-800 text-slate-600 dark:text-slate-300 text-xs font-bold px-2 py-1 rounded-full"
        >
          {visibleTours.length}
        </span>
      </div>
      <div ref={setNodeRef} className="flex-1 overflow-y-auto p-3 min-h-[80px]">
        <SortableContext id={`col-${status.id}`} items={visibleTours.map(t => t.id.toString())} strategy={verticalListSortingStrategy}>
          {visibleTours.map(t => (
            <SortableTourCard
              key={t.id}
              id={t.id.toString()}
              tour={t}
              projectId={projectId}
              isCollapsed={isTourCollapsed(t.id)}
              onToggleCollapse={onToggleTourCollapse}
              isArchived={isArchivableLane && isTourArchivedByAge(t, status.name, DEFAULT_COMPLETED_RETENTION_DAYS)}
            />
          ))}
        </SortableContext>
        {isArchivableLane && archivedTours.length > 0 && (
          <button
            type="button"
            data-testid={`toggle-project-archived-lane-${status.id}`}
            onClick={onToggleArchived}
            className={`w-full mt-1 py-2 px-3 rounded-xl border text-xs font-semibold flex items-center justify-center gap-1.5 transition-all cursor-pointer ${
              showArchived
                ? 'border-slate-300 dark:border-slate-700 bg-slate-200/80 dark:bg-slate-800 text-slate-700 dark:text-slate-200 hover:bg-slate-300/80'
                : 'border-dashed border-slate-300 dark:border-slate-700 bg-white/85 dark:bg-slate-900/70 text-slate-600 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800 shadow-2xs'
            }`}
          >
            {showArchived ? (
              <>
                <ChevronUp className="w-3.5 h-3.5 shrink-0" />
                <span>Hide older tours ({archivedTours.length} archived)</span>
              </>
            ) : (
              <>
                <FolderOpen className="w-3.5 h-3.5 text-amber-500 shrink-0" />
                <span>Show older tours (+{archivedTours.length} archived)</span>
              </>
            )}
          </button>
        )}
      </div>
    </div>
  );
}

/* ──── Main Page ──── */
export default function ProjectDetailPage() {
  const params = useParams();
  const router = useRouter();

  let projectId = params?.id as string;
  if (typeof window !== 'undefined') {
    const parts = window.location.pathname.split('/').filter(Boolean);
    const projIdx = parts.indexOf('projects');
    if (projIdx !== -1 && parts[projIdx + 1] && parts[projIdx + 1] !== 'tours') {
      projectId = parts[projIdx + 1];
    }
  }

  const { isEnabled } = useFeatureFlags();
  const cashFlowP1Enabled = isEnabled(FEATURE_FLAGS.CashFlow_Phase1_ArApPlans);
  const [activeTab, setActiveTab] = useState('overview');
  const projectTabsBarRef = useRef<HTMLDivElement | null>(null);
  const [isToursCollapsedAll, setIsToursCollapsedAll] = useState(true);
  const [tourCollapseOverrides, setTourCollapseOverrides] = useState<Record<number, boolean>>({});
  const [expandedArchivedLanes, setExpandedArchivedLanes] = useState<Record<number, boolean>>({});

  const isTourCardCollapsed = (tourId: number) => {
    if (tourCollapseOverrides[tourId] !== undefined) return tourCollapseOverrides[tourId];
    return isToursCollapsedAll;
  };

  const toggleTourCardCollapse = (tourId: number) => {
    setTourCollapseOverrides(prev => {
      const cur = isTourCardCollapsed(tourId);
      return { ...prev, [tourId]: !cur };
    });
  };

  useEffect(() => {
    if (typeof window !== 'undefined') {
      const sp = new URLSearchParams(window.location.search);
      const tab = sp.get('tab');
      if (tab && ['overview', 'itinerary', 'tours', 'dashboard', 'finance'].includes(tab)) {
        setActiveTab(tab);
      }
    }
  }, []);
  const [project, setProject] = useState<Project | null>(null);
  const [projectNotFound, setProjectNotFound] = useState(false);
  const [clients, setClients] = useState<Client[]>([]);
  const [guides, setGuides] = useState<any[]>([]);
  const [loading, setLoading] = useState(true);
  const activeRequestRef = React.useRef(0);

  // Tours Kanban
  const [tours, setTours] = useState<Tour[]>([]);
  const [tourStatuses, setTourStatuses] = useState<TourStatus[]>([]);
  const [activeTour, setActiveTour] = useState<Tour | null>(null);

  // Edit project
  const [editData, setEditData] = useState<any>(null);
  const [isEditing, setIsEditing] = useState(false);
  const [saving, setSaving] = useState(false);

  // New tour modal
  const [isTourModalOpen, setIsTourModalOpen] = useState(false);
  const [newTour, setNewTour] = useState({ tourCode: '', destination: '', arrivalDate: '', endDate: '', adults: 1, children: 0, infants: 0, baseFee: 0, tourStatusId: 1, arrivalFlight: '', departureFlight: '' });

  // Tour services and bookings for finance/dashboard
  const [allServices, setAllServices] = useState<any[]>([]);
  const [allBookings, setAllBookings] = useState<any[]>([]);
  const [serviceCategories, setServiceCategories] = useState<any[]>([]);

  useEffect(() => {
    if (projectId) fetchAll();
  }, [projectId]);

  const fetchAll = async () => {
    const reqId = ++activeRequestRef.current;
    setLoading(true);
    setProjectNotFound(false);
    try {
      const [projRes, clientRes, tourRes, statusRes, guideRes, catRes] = await Promise.all([
        fetch(`${API}/projects/${projectId}`),
        fetch(`${API}/clients`).catch(() => null),
        fetch(`${API}/tours?projectId=${projectId}`).catch(() => null),
        fetch(`${API}/tourstatuses`).catch(() => null),
        fetch(`${API}/guides`).catch(() => null),
        fetch(`${API}/servicecategories`).catch(() => null),
      ]);
      if (reqId !== activeRequestRef.current) return;
      if (projRes.ok) {
        const p = await projRes.json();
        if (reqId !== activeRequestRef.current) return;
        setProject(p);
        setEditData({
          ...p,
          startDate: p.startDate?.split('T')[0] || '',
          endDate: p.endDate?.split('T')[0] || '',
        });
      } else if (projRes.status === 404) {
        setProject(null);
        setProjectNotFound(true);
      }
      if (clientRes?.ok) setClients(await clientRes.json());
      if (guideRes?.ok) setGuides(await guideRes.json());
      if (tourRes?.ok) setTours(await tourRes.json());
      if (catRes?.ok) setServiceCategories(await catRes.json());
      if (statusRes?.ok) {
        const s = await statusRes.json();
        setTourStatuses(s.sort((a: any, b: any) => a.orderIndex - b.orderIndex));
        if (s.length > 0 && newTour.tourStatusId === 1) {
          setNewTour(prev => ({ ...prev, tourStatusId: s[0].id }));
        }
      }
    } catch (err) {
      console.error(err);
    } finally {
      if (reqId === activeRequestRef.current) {
        setLoading(false);
      }
    }
  };

  // Fetch tour services and bookings for finance/dashboard
  const fetchAllServices = async () => {
    try {
      // Find the 'Cancelled' status ID to exclude those tours
      const cancelledStatus = tourStatuses.find(s => s.name.toLowerCase() === 'cancelled');
      const activeTours = cancelledStatus
        ? tours.filter(t => t.tourStatusId !== cancelledStatus.id)
        : tours;

      const svcResults: any[] = [];
      const bookResults: any[] = [];
      for (const tour of activeTours) {
        const [svcRes, bookRes] = await Promise.all([
          fetch(`${API}/tourservices?tourId=${tour.id}`).catch(() => null),
          fetch(`${API}/bookings?tourId=${tour.id}`).catch(() => null),
        ]);
        if (svcRes?.ok) {
          const services = await svcRes.json();
          svcResults.push(...services.map((s: any) => ({ ...s, tourCode: tour.tourCode })));
        }
        if (bookRes?.ok) {
          const bookings = await bookRes.json();
          const bookArray = Array.isArray(bookings) ? bookings : bookings.value || bookings.$values || [];
          bookResults.push(...bookArray.map((b: any) => ({ ...b, tourCode: tour.tourCode })));
        }
      }
      setAllServices(svcResults);
      setAllBookings(bookResults);
    } catch (err) { console.error(err); }
  };

  useEffect(() => {
    if ((activeTab === 'finance' || activeTab === 'dashboard') && tours.length > 0) fetchAllServices();
  }, [activeTab, tours, tourStatuses]);

  const [isDeletingProject, setIsDeletingProject] = useState(false);

  const handleDeleteProject = async () => {
    if (!project) return;
    const confirmMsg = `Are you sure you want to delete Project "${project.projectCode}"?\n\nThis will permanently delete the project and all its ${tours.length} associated tours with their services, bookings, and passengers.\n\nThis action cannot be undone.`;
    if (!window.confirm(confirmMsg)) return;

    setIsDeletingProject(true);
    try {
      const res = await fetch(`${API}/projects/${projectId}`, {
        method: 'DELETE',
        headers: getAuthHeaders(),
      });
      if (res.ok) {
        alert(`Project "${project.projectCode}" was successfully deleted.`);
        router.push('/projects');
      } else {
        const data = await res.json().catch(() => null);
        alert(data?.error || 'Failed to delete project. Only Administrators are permitted to delete projects.');
      }
    } catch (err) {
      console.error(err);
      alert('An error occurred while deleting the project.');
    } finally {
      setIsDeletingProject(false);
    }
  };

  const handleUpdateProject = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      const { client, tours: _tours, projectStatus: _projectStatus, itineraries: _itineraries, ...cleanData } = editData;
      const res = await fetch(`${API}/projects/${projectId}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify(cleanData),
      });
      if (res.ok) { setIsEditing(false); fetchAll(); }
    } catch (err) { console.error(err); } finally { setSaving(false); }
  };

  const handleCreateTour = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      const res = await fetch(`${API}/tours`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ ...newTour, pax: (newTour.adults || 0) + (newTour.children || 0) + (newTour.infants || 0), totalFee: ((newTour.adults || 0) * (newTour.baseFee || 0)) + ((newTour.children || 0) * (newTour.baseFee || 0) * 0.5), projectId: parseInt(projectId) }),
      });
      if (res.ok) {
        setIsTourModalOpen(false);
        setNewTour({ tourCode: '', destination: '', arrivalDate: '', endDate: '', adults: 1, children: 0, infants: 0, baseFee: 0, tourStatusId: tourStatuses[0]?.id || 1, arrivalFlight: '', departureFlight: '' });
        fetchAll();
      }
    } catch (err) { console.error(err); }
  };

  // DnD for Tours Kanban
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 5 } }),
    useSensor(KeyboardSensor, { coordinateGetter: sortableKeyboardCoordinates }),
  );

  const handleDragStart = (event: any) => {
    setActiveTour(tours.find(t => t.id.toString() === event.active.id) || null);
  };

  const handleDragEnd = async (event: any) => {
    const { active, over } = event;
    setActiveTour(null);
    if (!over) return;

    const activeId = active.id as string;
    const overId = over.id as string;
    const activeTourObj = tours.find(t => t.id.toString() === activeId);
    if (!activeTourObj) return;

    let destStatusId: number | null = null;
    if (overId.startsWith('col-')) {
      destStatusId = parseInt(overId.replace('col-', ''));
    } else {
      const overTour = tours.find(t => t.id.toString() === overId);
      destStatusId = overTour ? overTour.tourStatusId : null;
    }
    if (!destStatusId || activeTourObj.tourStatusId === destStatusId) return;

    // Optimistic update
    setTours(prev => prev.map(t => t.id === activeTourObj.id ? { ...t, tourStatusId: destStatusId! } : t));

    try {
      const { tourServices, bookings, passengers, tourStatus, project: _proj, missingMainServices, ...cleanTour } = activeTourObj as any;
      const res = await fetch(`${API}/tours/${activeTourObj.id}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({ ...cleanTour, tourStatusId: destStatusId }),
      });
      if (!res.ok) {
        const errData = await res.json().catch(() => null);
        if (errData?.message) alert(errData.message);
        throw new Error('Failed to update');
      }
    } catch (err) {
      console.error(err);
      fetchAll();
    }
  };

  const getClientName = () => project?.client?.name || clients.find(c => c.id === project?.clientId)?.name || 'Unknown';

  const getServiceClassification = (svc: any) => {
    const cat = svc.serviceCategory || serviceCategories.find(c => c.id === svc.serviceCategoryId);
    const catName = (cat?.name || '').toLowerCase();
    if (catName.includes('excursion') || catName.includes('balloon') || catName.includes('extra')) return 'Extra';
    return cat?.classification || 'Standard';
  };

  const getServiceCategoryName = (svc: any) => {
    const cat = svc.serviceCategory || serviceCategories.find(c => c.id === svc.serviceCategoryId);
    return cat?.name || svc.categoryName || '-';
  };

  const standardAllServices = allServices.filter(s => {
      const cls = getServiceClassification(s);
      return s.isRevenue === false || (s.isRevenue == null && (cls === 'Standard' || cls === 'Other'));
  });
  
  const extraAllServices = allServices.filter(s => {
      const cls = getServiceClassification(s);
      return s.isRevenue === true || (s.isRevenue == null && cls === 'Extra');
  });
  
  const totalServiceCost = standardAllServices.reduce((s, svc) => s + (svc.totalAmount || svc.unitPrice * (svc.quantity || 1) || 0), 0);
  const totalSales = extraAllServices.reduce((s, svc) => s + (svc.totalAmount || svc.unitPrice * (svc.quantity || 1) || 0), 0);
  const totalRevenue = totalSales; // Flat model for now
  
  const totalPax = tours.reduce((s, t) => s + (t.pax || 0), 0);
  const costPerPax = totalPax > 0 ? Math.round(totalServiceCost / totalPax) : 0;
  const salesPerPax = totalPax > 0 ? Math.round(totalSales / totalPax) : 0;

  const tabBtn = (tab: string, label: string, Icon: any) => (
    <button
      type="button"
      role="tab"
      aria-selected={activeTab === tab}
      data-testid={`project-tab-${tab}`}
      onClick={(e) => {
        setActiveTab(tab);
        e.currentTarget.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' });
      }}
      className={`flex items-center shrink-0 whitespace-nowrap px-3 sm:px-5 py-2.5 sm:py-3 font-medium text-xs sm:text-sm border-b-2 transition-colors cursor-pointer ${
        activeTab === tab ? 'border-blue-600 dark:border-blue-400 text-blue-600 dark:text-blue-400' : 'border-transparent text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-200'
      }`}
    >
      <Icon className="w-3.5 h-3.5 sm:w-4 sm:h-4 mr-1.5 sm:mr-2 shrink-0" /> {label}
    </button>
  );

  if (loading || (!project && !projectNotFound)) return <div className="flex justify-center items-center h-full"><Loader2 className="w-10 h-10 animate-spin text-blue-600" /></div>;
  if (projectNotFound || !project) return <div className="p-8 text-center text-slate-500">Project not found</div>;

  return (
    <div className="flex flex-col h-full min-w-0 bg-slate-50 dark:bg-[#0B0F19] w-full">
      {/* Header */}
      <header className="bg-white dark:bg-[#0F172A] border-b border-slate-200 dark:border-slate-800 flex flex-col lg:flex-row lg:items-center gap-2 lg:gap-4 px-3 sm:px-6 py-2.5 lg:py-2 lg:min-h-16 shrink-0 shadow-sm z-10">
        <div className="flex items-center min-w-0 flex-1">
          <button onClick={() => router.push('/projects')} className="mr-2 sm:mr-4 p-1.5 sm:p-2 hover:bg-slate-100 dark:hover:bg-slate-800 rounded-full transition-colors shrink-0">
            <ArrowLeft className="w-5 h-5 text-slate-600 dark:text-slate-300" />
          </button>
          <div className="flex-1 min-w-0">
            <div className="flex items-center gap-2 sm:gap-3 min-w-0">
              {project.client?.avatarUrl && (
                <img src={`/${project.client.avatarUrl}`} alt="Client Logo" className="w-7 h-7 sm:w-8 sm:h-8 rounded-full object-cover border border-slate-200 dark:border-slate-700 shrink-0" onError={(e) => { e.currentTarget.style.display = 'none'; }} />
              )}
              <h1 className="font-bold text-base sm:text-lg text-slate-800 dark:text-white truncate">{project.projectCode}</h1>
            </div>
            <p className="text-[11px] sm:text-xs text-slate-500 dark:text-slate-400 mt-0.5 truncate">
              {getClientName()} | {formatDate(project.startDate)} → {formatDate(project.endDate)} | Est. Total Revenue: €{Number(project.approxBudget || 0).toLocaleString()}
            </p>
          </div>
        </div>
        <div
          style={{ WebkitOverflowScrolling: 'touch' }}
          className="flex items-center gap-1.5 sm:gap-2 flex-nowrap overflow-x-auto no-scrollbar touch-pan-x w-full lg:w-auto lg:overflow-visible pb-0.5 lg:pb-0"
        >
          <span className="shrink-0 whitespace-nowrap bg-blue-100 dark:bg-blue-950/70 text-blue-700 dark:text-blue-300 px-3 py-1 rounded-full text-xs sm:text-sm font-semibold">{tours.length} Tours</span>
          {totalServiceCost > 0 && (
            <span className="shrink-0 whitespace-nowrap bg-amber-100 dark:bg-amber-950/70 text-amber-700 dark:text-amber-300 px-3 py-1 rounded-full text-xs sm:text-sm font-semibold">Cost: €{totalServiceCost.toLocaleString()}</span>
          )}
          {totalRevenue > 0 && (
            <span className="shrink-0 whitespace-nowrap bg-emerald-100 dark:bg-emerald-950/70 text-emerald-700 dark:text-emerald-300 px-3 py-1 rounded-full text-xs sm:text-sm font-semibold">Revenue: €{totalRevenue.toLocaleString()}</span>
          )}
        </div>
      </header>

      {/* Tabs */}
      <div className="flex items-center border-b border-slate-200 dark:border-slate-800 bg-white dark:bg-[#0F172A] shrink-0 relative z-[5] min-w-0">
        <div
          ref={projectTabsBarRef}
          role="tablist"
          aria-label="Project sections"
          data-testid="project-tabs-bar"
          style={{ WebkitOverflowScrolling: 'touch' }}
          className="flex flex-1 min-w-0 flex-nowrap items-center overflow-x-auto no-scrollbar touch-pan-x px-2 sm:px-6"
        >
          {tabBtn('overview', 'Overview', Folder)}
          {tabBtn('itinerary', 'Itinerary', Compass)}
          {tabBtn('tours', 'Tours', FileText)}
          {tabBtn('dashboard', 'Dashboard', LayoutDashboard)}
          {tabBtn('finance', 'Finance', LineChart)}
        </div>
        <button
          type="button"
          aria-label="Scroll project tabs"
          data-testid="project-tabs-scroll-next"
          onClick={() => {
            const el = projectTabsBarRef.current;
            if (!el) return;
            if (el.scrollLeft + el.clientWidth >= el.scrollWidth - 8) {
              el.scrollTo({ left: 0, behavior: 'smooth' });
            } else {
              el.scrollBy({ left: 180, behavior: 'smooth' });
            }
          }}
          className="md:hidden shrink-0 px-2 py-2.5 text-slate-500 dark:text-slate-300 hover:text-blue-600 dark:hover:text-cyan-400 border-l border-slate-200 dark:border-slate-800 bg-white dark:bg-[#0F172A] cursor-pointer"
          title="More tabs"
        >
          <ChevronRight className="w-4 h-4" />
        </button>
      </div>

      <div className="flex-1 min-w-0 overflow-auto">

        {/* ──── OVERVIEW TAB ──── */}
        {activeTab === 'overview' && (
          <div className="p-6 max-w-3xl mx-auto">
            <div className="bg-white dark:bg-[#1E293B] rounded-xl border border-slate-200 dark:border-slate-800 shadow-xs overflow-hidden">
              <div className="px-4 py-1.5 border-b border-slate-100 dark:border-slate-800 bg-gradient-to-r from-blue-50 to-slate-50 dark:from-slate-900/60 dark:to-slate-800/60 flex justify-between items-center">
                <div className="flex items-baseline gap-2">
                  <h2 className="text-sm font-bold text-slate-800 dark:text-slate-100">Project Information</h2>
                  <span className="text-[11px] text-slate-400 dark:text-slate-500 font-normal hidden sm:inline">• View and edit project details</span>
                </div>
                {!isEditing && (
                  <div className="flex items-center gap-2">
                    <button onClick={() => setIsEditing(true)} className="flex items-center px-2.5 py-1 bg-blue-600 text-white rounded-md text-xs font-semibold hover:bg-blue-700 transition-colors gap-1 shadow-2xs">
                      <Edit className="w-3 h-3" /> Edit
                    </button>
                    <Can perform="delete-projects">
                      <button 
                        onClick={handleDeleteProject} 
                        disabled={isDeletingProject}
                        title="Delete project (Administrators only)"
                        className="flex items-center px-2.5 py-1 bg-rose-600 text-white rounded-md text-xs font-semibold hover:bg-rose-700 transition-colors gap-1 shadow-2xs disabled:opacity-50"
                      >
                        <Trash2 className="w-3 h-3" /> {isDeletingProject ? 'Deleting...' : 'Delete'}
                      </button>
                    </Can>
                  </div>
                )}
              </div>

              {isEditing && editData ? (
                <form onSubmit={handleUpdateProject} className="p-4 space-y-3.5">
                  <div className="grid grid-cols-2 gap-3">
                    <div>
                      <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">Project Code</label>
                      <input required type="text" value={editData.projectCode} onChange={e => setEditData({ ...editData, projectCode: e.target.value })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs" />
                    </div>
                    <div>
                      <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">Client</label>
                      <select value={editData.clientId} onChange={e => setEditData({ ...editData, clientId: parseInt(e.target.value) })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs">
                        {clients.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                      </select>
                    </div>
                  </div>
                  <div>
                    <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">Description</label>
                    <input type="text" value={editData.description || ''} onChange={e => setEditData({ ...editData, description: e.target.value })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs" />
                  </div>
                  <div className="grid grid-cols-3 gap-3">
                    <div>
                      <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">Start Date</label>
                      <input required type="date" value={editData.startDate} onChange={e => setEditData({ ...editData, startDate: e.target.value })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs" />
                    </div>
                    <div>
                      <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">End Date</label>
                      <input required type="date" value={editData.endDate} onChange={e => setEditData({ ...editData, endDate: e.target.value })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs" />
                    </div>
                    <div>
                      <label className="block text-xs font-medium text-slate-700 dark:text-slate-300 mb-1">Estimated Total Revenue (€)</label>
                      <NumericInput required allowDecimal min={0} value={editData.approxBudget} onValueChange={v => setEditData({ ...editData, approxBudget: v })} className="w-full px-3 py-1.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 dark:text-slate-100 rounded-lg focus:ring-2 focus:ring-blue-500 text-xs" />
                    </div>
                  </div>
                  <div className="pt-1.5 flex gap-2">
                    <button type="button" onClick={() => setIsEditing(false)} className="flex-1 px-3 py-1.5 text-xs font-medium text-slate-700 dark:text-slate-300 bg-white dark:bg-slate-800 border border-slate-300 dark:border-slate-700 hover:bg-slate-50 dark:hover:bg-slate-700 rounded-lg">Cancel</button>
                    <button type="submit" disabled={saving} className="flex-1 px-3 py-1.5 text-xs font-medium text-white bg-blue-600 hover:bg-blue-700 rounded-lg shadow-xs disabled:opacity-60">
                      {saving ? 'Saving...' : 'Save Changes'}
                    </button>
                  </div>
                </form>
              ) : (
                <div className="p-4 space-y-3">
                  <div className="grid grid-cols-2 gap-3.5">
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Project Code</p>
                      <p className="text-xs font-bold text-slate-800 dark:text-slate-100">{project.projectCode}</p>
                    </div>
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Client</p>
                      <div className="flex items-center gap-1.5">
                        {project.client?.avatarUrl && (
                          <img src={`/${project.client.avatarUrl}`} alt="Client Logo" className="w-4 h-4 rounded-full object-cover" onError={(e) => { e.currentTarget.style.display = 'none'; }} />
                        )}
                        <p className="text-xs font-bold text-slate-800 dark:text-slate-100">{getClientName()}</p>
                      </div>
                    </div>
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Start Date</p>
                      <p className="text-xs text-slate-700 dark:text-slate-300">{formatDate(project.startDate)}</p>
                    </div>
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">End Date</p>
                      <p className="text-xs text-slate-700 dark:text-slate-300">{formatDate(project.endDate)}</p>
                    </div>
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Estimated Total Revenue</p>
                      <p className="text-xs font-bold text-emerald-600 dark:text-emerald-400">€{Number(project.approxBudget || 0).toLocaleString()}</p>
                    </div>
                    <div>
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Tours</p>
                      <p className="text-xs font-bold text-blue-600 dark:text-blue-400">{tours.length} tours</p>
                    </div>
                  </div>
                  {project.description && (
                    <div className="border-t border-slate-100 dark:border-slate-800 pt-2.5">
                      <p className="text-[10px] font-semibold text-slate-400 dark:text-slate-500 uppercase tracking-wider mb-0.5">Description</p>
                      <p className="text-xs text-slate-700 dark:text-slate-300">{project.description}</p>
                    </div>
                  )}
                </div>
              )}
            </div>

            {/* Project Audit History Section */}
            <EntityAuditHistorySection
              entityName="Project"
              entityId={project.id}
              title={`Project ${project.projectCode} Audit History`}
              subtitle="Chronological audit trail of all project modifications"
            />
          </div>
        )}

        {/* ──── ITINERARY TAB ──── */}
        {activeTab === 'itinerary' && (
          <ProjectItinerariesTab project={project} projectId={projectId} />
        )}

        {/* ──── TOURS KANBAN TAB ──── */}
        {activeTab === 'tours' && (
          <div className="flex flex-col h-full">
            <div className="flex items-center justify-between px-8 pt-6 pb-3">
              <div>
                <h2 className="text-xl font-bold text-slate-800 dark:text-white">Tour Pipeline</h2>
                <p className="text-sm text-slate-500 mt-0.5">Drag tours between columns to update their status</p>
              </div>
              <div className="flex items-center gap-3">
                <button
                  type="button"
                  data-testid="toggle-project-tours-collapse"
                  onClick={() => {
                    const next = !isToursCollapsedAll;
                    setIsToursCollapsedAll(next);
                    setTourCollapseOverrides({});
                  }}
                  title={isToursCollapsedAll ? "Extend all tour cards" : "Collapse all tour cards"}
                  className={`flex items-center gap-1.5 px-3 py-2 rounded-lg border text-xs font-semibold transition-all shadow-2xs ${
                    isToursCollapsedAll
                      ? 'bg-blue-50 dark:bg-blue-950/60 border-blue-200 dark:border-blue-800 text-blue-600 dark:text-cyan-400'
                      : 'bg-white dark:bg-slate-900 border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 hover:bg-slate-100'
                  }`}
                >
                  {isToursCollapsedAll ? (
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
                <button
                  onClick={() => setIsTourModalOpen(true)}
                  className="flex items-center px-4 py-2 bg-blue-600 hover:bg-blue-700 text-white rounded-lg font-medium text-sm shadow-sm transition-colors"
                >
                  <Plus className="w-4 h-4 mr-2" /> New Tour
                </button>
              </div>
            </div>
            <div className="flex-1 overflow-x-auto overflow-y-hidden px-8 pb-8">
              <DndContext sensors={sensors} collisionDetection={closestCorners} onDragStart={handleDragStart} onDragEnd={handleDragEnd}>
                <div className="flex space-x-6 h-full items-start">
                  {tourStatuses.map(status => (
                    <DroppableColumn
                      key={status.id}
                      status={status}
                      tours={tours.filter(t => t.tourStatusId === status.id)}
                      projectId={parseInt(projectId)}
                      isTourCollapsed={isTourCardCollapsed}
                      onToggleTourCollapse={toggleTourCardCollapse}
                      showArchived={Boolean(expandedArchivedLanes[status.id])}
                      onToggleArchived={() =>
                        setExpandedArchivedLanes(prev => ({ ...prev, [status.id]: !prev[status.id] }))
                      }
                    />
                  ))}
                </div>
                <DragOverlay>
                  {activeTour ? (
                    <div className="opacity-90 rotate-2 scale-105 shadow-xl">
                      <SortableTourCard id={activeTour.id.toString()} tour={activeTour} projectId={parseInt(projectId)} isCollapsed={isTourCardCollapsed(activeTour.id)} />
                    </div>
                  ) : null}
                </DragOverlay>
              </DndContext>
            </div>
          </div>
        )}

        {/* ──── DASHBOARD TAB ──── */}
        {activeTab === 'dashboard' && (
          <div className="p-4 space-y-3 max-w-6xl mx-auto">
            <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-6 gap-2.5">
              {[
                { label: 'Total Tours', value: tours.length, icon: MapPin, color: 'blue' },
                { label: 'Total Pax', value: totalPax, icon: UsersIcon, color: 'purple' },
                { label: 'Total Expense', value: `€${totalServiceCost.toLocaleString()}`, icon: LineChart, color: 'amber' },
                { label: 'Cost / Pax', value: `€${costPerPax.toLocaleString()}`, icon: UsersIcon, color: 'rose' },
                { label: 'Actual Revenue', value: `€${totalRevenue.toLocaleString()}`, icon: DollarSign, color: 'sky' },
                { label: 'Sale / Pax', value: `€${salesPerPax.toLocaleString()}`, icon: DollarSign, color: 'emerald' },
              ].map(kpi => (
                <div key={kpi.label} className="bg-white p-2.5 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">{kpi.label}</span>
                    <div className={`w-5 h-5 rounded-md bg-${kpi.color}-50 flex items-center justify-center shrink-0`}>
                      <kpi.icon className={`w-3 h-3 text-${kpi.color}-600`} />
                    </div>
                  </div>
                  <h3 className="text-base font-bold text-slate-800 leading-tight">{kpi.value}</h3>
                </div>
              ))}
            </div>

            {/* Estimated Total Revenue */}
            {project.approxBudget > 0 && (
              <div className="bg-white rounded-xl border border-slate-200 shadow-2xs p-3">
                <div className="flex justify-between items-center mb-1.5">
                  <h3 className="text-xs font-bold text-slate-700">Estimated Total Revenue Progress</h3>
                  <div className="flex items-center gap-2 text-xs">
                    <span className="text-slate-500 text-[11px]">€{totalRevenue.toLocaleString()} of €{Number(project.approxBudget).toLocaleString()}</span>
                    <span className="font-bold text-slate-700 bg-sky-50 text-sky-700 px-1.5 py-0.5 rounded text-[11px]">{Math.min(100, Math.round((totalRevenue / project.approxBudget) * 100))}%</span>
                  </div>
                </div>
                <div className="w-full bg-slate-100 rounded-full h-2">
                  <div
                    className="h-2 rounded-full transition-all bg-sky-500"
                    style={{ width: `${Math.min(100, (totalRevenue / project.approxBudget) * 100)}%` }}
                  />
                </div>
              </div>
            )}

            {/* Tours Status Breakdown */}
            <div className="bg-white rounded-xl border border-slate-200 shadow-2xs p-3">
              <h3 className="text-xs font-bold text-slate-700 mb-2">Tour Status Breakdown</h3>
              <div className="grid grid-cols-2 md:grid-cols-4 lg:grid-cols-6 gap-2">
                {tourStatuses.map(status => {
                  const count = tours.filter(t => t.tourStatusId === status.id).length;
                  return (
                    <div key={status.id} className="bg-slate-50 rounded-lg p-2 text-center border border-slate-100">
                      <p className="text-base font-bold text-slate-800 leading-tight">{count}</p>
                      <p className="text-[10px] text-slate-500 font-medium truncate mt-0.5">{status.name}</p>
                    </div>
                  );
                })}
              </div>
            </div>
          </div>
        )}

        {/* ──── FINANCE TAB ──── */}
        {activeTab === 'finance' && cashFlowP1Enabled && (
          <ProjectFinanceCockpitTab projectId={parseInt(projectId)} />
        )}
        {activeTab === 'finance' && !cashFlowP1Enabled && (
          <div className="p-4 space-y-3 max-w-6xl mx-auto">
            {/* 5 Financial KPI Summary Cards */}
            <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-5 gap-3">
              {/* 1. Estimated Total Revenue (Target) */}
              <div className="bg-white p-3 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">Est. Total Revenue</span>
                    <div className="w-5 h-5 rounded-md bg-blue-50 flex items-center justify-center shrink-0">
                      <DollarSign className="w-3 h-3 text-blue-600" />
                    </div>
                  </div>
                  <h3 className="text-base sm:text-lg font-bold text-blue-600 leading-tight">€{Number(project.approxBudget || 0).toLocaleString()}</h3>
                </div>
                <p className="text-[10px] text-slate-400 mt-1 truncate">Contract Target Budget</p>
              </div>

              {/* 2. Actual Revenue (Realized) */}
              <div className="bg-white p-3 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">Actual Revenue</span>
                    <div className="w-5 h-5 rounded-md bg-sky-50 flex items-center justify-center shrink-0">
                      <DollarSign className="w-3 h-3 text-sky-600" />
                    </div>
                  </div>
                  <h3 className="text-base sm:text-lg font-bold text-sky-600 leading-tight">€{totalRevenue.toLocaleString()}</h3>
                </div>
                <p className="text-[10px] text-slate-400 mt-1 truncate">
                  {project.approxBudget ? Math.round((totalRevenue / project.approxBudget) * 100) : 0}% Realized to date
                </p>
              </div>

              {/* 3. Total Service Cost (Expenses) */}
              <div className="bg-white p-3 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">Total Service Cost</span>
                    <div className="w-5 h-5 rounded-md bg-red-50 flex items-center justify-center shrink-0">
                      <LineChart className="w-3 h-3 text-red-600" />
                    </div>
                  </div>
                  <h3 className="text-base sm:text-lg font-bold text-red-600 leading-tight">€{totalServiceCost.toLocaleString()}</h3>
                </div>
                <p className="text-[10px] text-slate-400 mt-1 truncate">Across {tours.length} Tours</p>
              </div>

              {/* 4. Projected Net Profit */}
              <div className="bg-white p-3 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">Projected Net Profit</span>
                    <div className="w-5 h-5 rounded-md bg-emerald-50 flex items-center justify-center shrink-0">
                      <TrendingUp className="w-3 h-3 text-emerald-600" />
                    </div>
                  </div>
                  <h3 className={`text-base sm:text-lg font-bold leading-tight ${(project.approxBudget || 0) - totalServiceCost >= 0 ? 'text-emerald-600' : 'text-red-600'}`}>
                    {(project.approxBudget || 0) - totalServiceCost >= 0 ? '+' : ''}€{((project.approxBudget || 0) - totalServiceCost).toLocaleString()}
                  </h3>
                </div>
                <p className="text-[10px] text-slate-400 mt-1 truncate">
                  {project.approxBudget ? (((project.approxBudget - totalServiceCost) / project.approxBudget) * 100).toFixed(1) : 0}% Projected Margin
                </p>
              </div>

              {/* 5. Current Net Balance (Actual Realized P/L) */}
              <div className="bg-white p-3 rounded-xl border border-slate-200 shadow-2xs flex flex-col justify-between">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-tight truncate">Current Net Balance</span>
                    <div className={`w-5 h-5 rounded-md ${totalRevenue - totalServiceCost >= 0 ? 'bg-emerald-50' : 'bg-amber-50'} flex items-center justify-center shrink-0`}>
                      <Scale className={`w-3 h-3 ${totalRevenue - totalServiceCost >= 0 ? 'text-emerald-600' : 'text-amber-600'}`} />
                    </div>
                  </div>
                  <h3 className={`text-base sm:text-lg font-bold leading-tight ${totalRevenue - totalServiceCost >= 0 ? 'text-emerald-600' : 'text-amber-600'}`}>
                    {totalRevenue - totalServiceCost >= 0 ? '+' : '-'}€{Math.abs(totalRevenue - totalServiceCost).toLocaleString()}
                  </h3>
                </div>
                <p className="text-[10px] text-slate-400 mt-1 truncate">Actual Revenue − Cost</p>
              </div>
            </div>

            {/* Revenue Progress & Realization Bar */}
            {project.approxBudget > 0 && (
              <div className="bg-white rounded-xl border border-slate-200 shadow-2xs p-3">
                <div className="flex justify-between items-center mb-1.5">
                  <div className="flex items-center gap-2">
                    <h3 className="text-xs font-bold text-slate-800">Estimated Total Revenue Progress</h3>
                    <span className="text-[11px] text-slate-400 font-normal hidden sm:inline">• Actual Revenue vs Estimated Contract Target</span>
                  </div>
                  <div className="flex items-center gap-2 text-xs">
                    <span className="text-slate-500 text-[11px]">
                      €{totalRevenue.toLocaleString()} of €{Number(project.approxBudget).toLocaleString()}
                    </span>
                    <span className="font-bold text-slate-700 bg-sky-50 text-sky-700 px-1.5 py-0.5 rounded text-[11px]">
                      {Math.min(100, Math.round((totalRevenue / project.approxBudget) * 100))}%
                    </span>
                  </div>
                </div>
                <div className="w-full bg-slate-100 rounded-full h-2">
                  <div
                    className="h-2 rounded-full transition-all bg-sky-500"
                    style={{ width: `${Math.min(100, (totalRevenue / project.approxBudget) * 100)}%` }}
                  />
                </div>
                <div className="flex justify-between items-center mt-1 text-[10px] text-slate-400">
                  <span className="text-sky-600 font-medium">Realized Revenue: €{totalRevenue.toLocaleString()}</span>
                  <span className="text-slate-500 font-medium">Unrealized Target: €{Math.max(0, (project.approxBudget || 0) - totalRevenue).toLocaleString()}</span>
                </div>
              </div>
            )}

            <div className="bg-white rounded-xl border border-slate-200 shadow-2xs overflow-hidden mb-3">
              <div className="px-4 py-2 border-b border-slate-100 flex items-center gap-2 bg-gradient-to-r from-blue-50/50 to-slate-50/50">
                <h3 className="text-xs font-bold text-slate-800">Financial Performance by Tour</h3>
                <span className="text-[11px] text-slate-400 font-normal hidden sm:inline">• Monitor costs, revenues, and profit margins</span>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-50/80 text-slate-500 uppercase text-[10px] tracking-wider font-semibold border-b border-slate-100">
                    <tr>
                      <th className="px-3 py-1.5 whitespace-nowrap">Tour Code</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Guide Name</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Dates</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Pax</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Days</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Total Cost</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Total Sales (Extra)</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Total Revenue</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Profit (+/-)</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {tours.map(tour => {
                      const tourServices = allServices.filter(s => s.tourId === tour.id);
                      const standardSvcs = tourServices.filter(s => 
                         s.isRevenue === false || 
                         (s.isRevenue == null && (getServiceClassification(s) === 'Standard' || getServiceClassification(s) === 'Other'))
                      );
                      const extraSvcs = tourServices.filter(s => 
                         s.isRevenue === true || 
                         (s.isRevenue == null && getServiceClassification(s) === 'Extra')
                      );
                      
                      const cost = standardSvcs.reduce((sum, s) => sum + (s.totalAmount || (s.unitPrice * (s.quantity || 1)) || 0), 0);
                      const sales = extraSvcs.reduce((sum, s) => sum + (s.totalAmount || (s.unitPrice * (s.quantity || 1)) || 0), 0);
                      const revenue = sales; // Flat model for now
                      const profit = revenue - cost;
                      
                      // Find guide name(s) from services (any service with guideId)
                      const guideSvcs = tourServices.filter(s => s.guideId != null);
                      const guideNames = Array.from(new Set(guideSvcs.map(s => guides.find(g => g.id === s.guideId)?.name).filter(Boolean)));
                      const guideName = guideNames.length > 0 ? guideNames.join(', ') : '-';
                      
                      const startDate = new Date(tour.arrivalDate);
                      const endDate = new Date(tour.endDate);
                      const days = Math.max(1, Math.ceil((endDate.getTime() - startDate.getTime()) / (1000 * 3600 * 24)));

                      return (
                        <tr key={tour.id} className="hover:bg-slate-50 transition-colors">
                          <td className="px-3 py-1.5"><a href={`/projects/${projectId}/tours/${tour.id}`} className="font-semibold text-blue-600 hover:underline">{tour.tourCode}</a></td>
                          <td className="px-3 py-1.5 text-slate-600 truncate max-w-[120px]">{guideName}</td>
                          <td className="px-3 py-1.5 text-slate-600 whitespace-nowrap text-[11px]">{formatDate(startDate)} - {formatDate(endDate)}</td>
                          <td className="px-3 py-1.5 text-slate-600 font-medium">{tour.pax}</td>
                          <td className="px-3 py-1.5 text-slate-600">{days}</td>
                          <td className="px-3 py-1.5 font-medium text-amber-600">€{cost.toLocaleString()}</td>
                          <td className="px-3 py-1.5 font-medium text-blue-600">€{sales.toLocaleString()}</td>
                          <td className="px-3 py-1.5 font-medium text-sky-600">€{revenue.toLocaleString()}</td>
                          <td className={`px-3 py-1.5 font-bold ${profit >= 0 ? 'text-emerald-600' : 'text-red-600'}`}>
                            €{Math.abs(profit).toLocaleString()} {profit >= 0 ? '(+)' : '(-)'}
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                  <tfoot className="bg-slate-50/90 font-bold text-slate-800 border-t-2 border-slate-200 text-xs">
                    <tr>
                      <td className="px-3 py-2 text-blue-600">Total ({tours.length} Tours)</td>
                      <td className="px-3 py-2 text-slate-400">-</td>
                      <td className="px-3 py-2 text-slate-400">-</td>
                      <td className="px-3 py-2">{totalPax}</td>
                      <td className="px-3 py-2 text-slate-400">-</td>
                      <td className="px-3 py-2 text-amber-600">€{totalServiceCost.toLocaleString()}</td>
                      <td className="px-3 py-2 text-blue-600">€{totalSales.toLocaleString()}</td>
                      <td className="px-3 py-2 text-sky-600">€{totalRevenue.toLocaleString()}</td>
                      <td className={`px-3 py-2 font-bold ${totalRevenue - totalServiceCost >= 0 ? 'text-emerald-600' : 'text-red-600'}`}>
                        {totalRevenue - totalServiceCost >= 0 ? '+' : '-'}€{Math.abs(totalRevenue - totalServiceCost).toLocaleString()}
                      </td>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </div>

            <div className="bg-white rounded-xl border border-slate-200 shadow-2xs overflow-hidden">
              <div className="px-4 py-2 border-b border-slate-100 flex items-center gap-2 bg-gradient-to-r from-blue-50/50 to-slate-50/50">
                <h3 className="text-xs font-bold text-slate-800">All Tour Services</h3>
                <span className="text-[11px] text-slate-400 font-normal hidden sm:inline">• Aggregated services across all tours</span>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-slate-50/80 text-slate-500 uppercase text-[10px] tracking-wider font-semibold border-b border-slate-100">
                    <tr>
                      <th className="px-3 py-1.5 whitespace-nowrap">Tour</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Service</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Category</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Qty</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Unit Price</th>
                      <th className="px-3 py-1.5 whitespace-nowrap">Total</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {allServices.length === 0 ? (
                      <tr><td colSpan={6} className="px-3 py-6 text-center text-slate-400 text-xs">No services recorded yet across tours.</td></tr>
                    ) : [...allServices].sort((a, b) => {
                      const isRevA = a.isRevenue === true || (a.isRevenue == null && getServiceClassification(a) === 'Extra');
                      const isRevB = b.isRevenue === true || (b.isRevenue == null && getServiceClassification(b) === 'Extra');
                      return (isRevA === isRevB) ? 0 : isRevA ? -1 : 1;
                    }).map((svc, i) => {
                      const cls = getServiceClassification(svc);
                      const isRev = svc.isRevenue === true || (svc.isRevenue == null && cls === 'Extra');
                      const colorClass = isRev ? 'text-emerald-600' : 'text-red-600';
                      const badgeClass = isRev ? 'bg-emerald-50 text-emerald-700' : 'bg-red-50 text-red-700';

                      return (
                        <tr key={svc.id || i} className={`hover:bg-slate-50 transition-colors ${colorClass}`}>
                          <td className="px-3 py-1.5"><span className={`px-1.5 py-0.5 rounded text-[11px] font-semibold ${badgeClass}`}>{svc.tourCode}</span></td>
                          <td className="px-3 py-1.5 font-medium">{svc.description || svc.serviceName || '-'}</td>
                          <td className="px-3 py-1.5"><span className={`px-1.5 py-0.5 rounded text-[10px] ${badgeClass}`}>{getServiceCategoryName(svc)}</span></td>
                          <td className="px-3 py-1.5">{svc.quantity || 1}</td>
                          <td className="px-3 py-1.5">€{Number(svc.unitPrice || 0).toFixed(2)}</td>
                          <td className="px-3 py-1.5 font-bold">
                            {isRev ? '+' : '-'}€{Number(svc.totalAmount || svc.unitPrice * (svc.quantity || 1) || 0).toLocaleString()}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        )}
      </div>

      {/* ──── NEW TOUR MODAL ──── */}
      {isTourModalOpen && (
        <div className="fixed inset-0 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center z-50 p-4">
          <div className="bg-white rounded-2xl w-full max-w-lg shadow-2xl overflow-hidden border border-slate-200">
            <div className="flex items-center justify-between px-6 py-3.5 border-b border-slate-100 bg-gradient-to-r from-indigo-50 to-slate-50">
              <h2 className="text-base font-bold text-slate-800">Create New Tour</h2>
              <button onClick={() => setIsTourModalOpen(false)} className="p-1.5 text-slate-400 hover:text-slate-600 hover:bg-slate-100 rounded-full transition-colors">
                <X className="w-5 h-5" />
              </button>
            </div>
            <form onSubmit={handleCreateTour} className="p-6 space-y-5">
              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Tour Code</label>
                  <input required type="text" value={newTour.tourCode} onChange={e => setNewTour({ ...newTour, tourCode: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" placeholder="e.g. TR-001" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Destination</label>
                  <input required type="text" value={newTour.destination} onChange={e => setNewTour({ ...newTour, destination: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" placeholder="e.g. Istanbul" />
                </div>
              </div>
              <div className="grid grid-cols-3 gap-4">
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Arrival Date</label>
                  <input required type="date" value={newTour.arrivalDate} onChange={e => setNewTour({ ...newTour, arrivalDate: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">End Date</label>
                  <input required type="date" value={newTour.endDate} onChange={e => setNewTour({ ...newTour, endDate: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
              </div>
              <div className="grid grid-cols-4 gap-4">
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Adults</label>
                  <NumericInput required min={1} emptyFallback={1} value={newTour.adults} onValueChange={v => setNewTour({ ...newTour, adults: v })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Children</label>
                  <NumericInput required min={0} value={newTour.children} onValueChange={v => setNewTour({ ...newTour, children: v })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Infants</label>
                  <NumericInput required min={0} value={newTour.infants} onValueChange={v => setNewTour({ ...newTour, infants: v })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Base Fee (€)</label>
                  <NumericInput required allowDecimal min={0} value={newTour.baseFee} onValueChange={v => setNewTour({ ...newTour, baseFee: v })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-emerald-500 text-sm" />
                </div>
              </div>
              
              {newTour.baseFee > 0 && (
                <div className="bg-emerald-50 border border-emerald-100 p-4 rounded-xl flex justify-between items-center text-sm">
                  <span className="font-semibold text-emerald-800">Dynamic Total (Adults + 50% Children)</span>
                  <span className="font-bold text-emerald-900 text-lg">€{(((newTour.adults || 0) * (newTour.baseFee || 0)) + ((newTour.children || 0) * (newTour.baseFee || 0) * 0.5)).toLocaleString()}</span>
                </div>
              )}
              
              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Arrival Flight</label>
                  <input type="text" placeholder="e.g. TK 1234 10:30" value={newTour.arrivalFlight} onChange={e => setNewTour({ ...newTour, arrivalFlight: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Departure Flight</label>
                  <input type="text" placeholder="e.g. TK 1235 15:45" value={newTour.departureFlight} onChange={e => setNewTour({ ...newTour, departureFlight: e.target.value })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm" />
                </div>
              </div>

              {tourStatuses.length > 0 && (
                <div>
                  <label className="block text-sm font-medium text-slate-700 mb-1.5">Initial Status</label>
                  <select value={newTour.tourStatusId} onChange={e => setNewTour({ ...newTour, tourStatusId: parseInt(e.target.value) })} className="w-full px-4 py-2.5 bg-slate-50 border border-slate-200 rounded-xl focus:ring-2 focus:ring-blue-500 text-sm">
                    {tourStatuses.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
                  </select>
                </div>
              )}
              <div className="pt-2 flex space-x-3">
                <button type="button" onClick={() => setIsTourModalOpen(false)} className="flex-1 px-4 py-2.5 text-sm font-medium text-slate-700 bg-white border border-slate-300 hover:bg-slate-50 rounded-xl">Cancel</button>
                <button type="submit" className="flex-1 px-4 py-2.5 text-sm font-medium text-white bg-blue-600 hover:bg-blue-700 rounded-xl shadow-sm">Create Tour</button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}



