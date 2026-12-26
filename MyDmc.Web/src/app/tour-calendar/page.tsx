"use client";

import React, { useEffect, useState, useRef, useCallback } from 'react';
import { ChevronLeft, ChevronRight, Filter, Loader2, Calendar as CalendarIcon, MapPin, Users, AlertTriangle, User, Search, ChevronDown, Check, Folder, UploadCloud } from 'lucide-react';
import { useRouter } from 'next/navigation';
import { formatDate } from '@/lib/utils';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import { useFeatureFlags, FEATURE_FLAGS } from '@/context/FeatureFlagsContext';
import { toLocalDateStr, extractDateStr, diffCalendarDays } from '@/lib/dateUtils';
import RouteGuideUploadModal from '@/components/route-plans/RouteGuideUploadModal';

const API = getApiUrl();

interface HotelStay {
  hotelId: number;
  hotelName: string;
  city: string;
  startDate?: string;
  endDate?: string;
}

interface TourEvent {
  tourId: number;
  projectId?: number;
  tourCode: string;
  destination: string;
  arrivalDate: string;
  endDate: string;
  pax: number;
  statusName: string;
  tourStatusId?: number;
  tourStatusName?: string;
  assignedGuideIds: number[];
  assignedGuideNames: string[];
  guideAssignments: any[];
  hasGuideConflict: boolean;
  hotelStays?: HotelStay[];
  cities?: string[];
  missingMainServices?: string[];
  hasMissingServices?: boolean;
}

const getStayForEventAndDate = (event: TourEvent, date?: Date | null, useDateOnlyStr = false): HotelStay | null => {
  if (!event.hotelStays || event.hotelStays.length === 0) return null;

  const pickBestStay = (matches: HotelStay[]): HotelStay | null => {
    if (matches.length === 0) return null;
    if (matches.length === 1) return matches[0];
    // Prefer the most specific stay (latest check-in startDate, then shortest duration)
    // so a multi-day staff/driver room never shadows the guest hotel in Vienna/Budapest!
    return [...matches].sort((a, b) => {
      if (useDateOnlyStr) {
        const aStartStr = extractDateStr(a.startDate);
        const bStartStr = extractDateStr(b.startDate);
        if (bStartStr !== aStartStr) return bStartStr.localeCompare(aStartStr);
        const aSpan = diffCalendarDays(aStartStr, extractDateStr(a.endDate) || aStartStr);
        const bSpan = diffCalendarDays(bStartStr, extractDateStr(b.endDate) || bStartStr);
        return aSpan - bSpan;
      }
      const aStart = a.startDate ? new Date(a.startDate).getTime() : 0;
      const bStart = b.startDate ? new Date(b.startDate).getTime() : 0;
      if (bStart !== aStart) return bStart - aStart;
      const aSpan = (a.endDate ? new Date(a.endDate).getTime() : aStart) - aStart;
      const bSpan = (b.endDate ? new Date(b.endDate).getTime() : bStart) - bStart;
      return aSpan - bSpan;
    })[0];
  };

  if (useDateOnlyStr) {
    const targetStr = date ? toLocalDateStr(date) : toLocalDateStr(new Date());
    if (date) {
      // Check if date falls in [startDate, endDate)
      const coveringStays = event.hotelStays.filter(h => {
        const sStr = extractDateStr(h.startDate);
        const eStr = extractDateStr(h.endDate);
        if (!sStr || !eStr) return false;
        return targetStr >= sStr && targetStr < eStr;
      });
      const best = pickBestStay(coveringStays);
      if (best) return best;

      // Check if date matches the checkout day of the final stay
      const finalStay = event.hotelStays[event.hotelStays.length - 1];
      if (finalStay && finalStay.endDate) {
        const feStr = extractDateStr(finalStay.endDate);
        if (feStr && targetStr === feStr) {
          return finalStay;
        }
      }
    } else {
      const currentStays = event.hotelStays.filter(h => {
        const sStr = extractDateStr(h.startDate);
        const eStr = extractDateStr(h.endDate);
        if (!sStr || !eStr) return false;
        return targetStr >= sStr && targetStr <= eStr;
      });
      const best = pickBestStay(currentStays);
      if (best) return best;
    }
    return null;
  }

  if (date) {
    const d = new Date(date);
    d.setHours(12, 0, 0, 0); // midday
    // Check if date falls in [startDate, endDate)
    const coveringStays = event.hotelStays.filter(h => {
      if (!h.startDate || !h.endDate) return false;
      const s = new Date(h.startDate); s.setHours(0, 0, 0, 0);
      const e = new Date(h.endDate); e.setHours(0, 0, 0, 0);
      return d >= s && d < e;
    });
    const best = pickBestStay(coveringStays);
    if (best) return best;

    // Check if date matches the checkout day of the final stay
    const finalStay = event.hotelStays[event.hotelStays.length - 1];
    if (finalStay && finalStay.endDate) {
      const fe = new Date(finalStay.endDate); fe.setHours(0, 0, 0, 0);
      const cd = new Date(date); cd.setHours(0, 0, 0, 0);
      if (cd.getTime() === fe.getTime()) {
        return finalStay;
      }
    }
  } else {
    // If no date provided (e.g. general overview), check if today matches any stay
    const today = new Date();
    today.setHours(12, 0, 0, 0);
    const currentStays = event.hotelStays.filter(h => {
      if (!h.startDate || !h.endDate) return false;
      const s = new Date(h.startDate); s.setHours(0, 0, 0, 0);
      const e = new Date(h.endDate); e.setHours(0, 0, 0, 0);
      return today >= s && today <= e;
    });
    const best = pickBestStay(currentStays);
    if (best) return best;
  }
  return null;
};

const getCityForEventAndDate = (event: TourEvent, date?: Date | null, useDateOnlyStr = false): string => {
  const stay = getStayForEventAndDate(event, date, useDateOnlyStr);
  if (stay && stay.city) return stay.city;

  // Fallback: list of distinct cities or destination
  if (event.cities && event.cities.length > 0) {
    return event.cities.join(' - ');
  }
  return event.destination || '';
};

interface TourTheme {
  name: string;
  bg: string;
  border: string;
  leftBorder: string;
  titleColor: string;
  subtextColor: string;
  accent: string;
}

const TOUR_PALETTE: TourTheme[] = [
  {
    name: 'blue',
    bg: 'bg-blue-100 dark:bg-blue-950/70',
    border: 'border-blue-300 dark:border-blue-800',
    leftBorder: 'border-l-blue-600',
    titleColor: 'text-blue-950 dark:text-blue-200',
    subtextColor: 'text-blue-800 dark:text-blue-300',
    accent: '#2563eb'
  },
  {
    name: 'amber',
    bg: 'bg-amber-100 dark:bg-amber-950/70',
    border: 'border-amber-300 dark:border-amber-800',
    leftBorder: 'border-l-amber-600',
    titleColor: 'text-amber-950 dark:text-amber-200',
    subtextColor: 'text-amber-800 dark:text-amber-300',
    accent: '#d97706'
  },
  {
    name: 'emerald',
    bg: 'bg-emerald-100 dark:bg-emerald-950/70',
    border: 'border-emerald-300 dark:border-emerald-800',
    leftBorder: 'border-l-emerald-600',
    titleColor: 'text-emerald-950 dark:text-emerald-200',
    subtextColor: 'text-emerald-800 dark:text-emerald-300',
    accent: '#059669'
  },
  {
    name: 'rose',
    bg: 'bg-rose-100 dark:bg-rose-950/70',
    border: 'border-rose-300 dark:border-rose-800',
    leftBorder: 'border-l-rose-600',
    titleColor: 'text-rose-950 dark:text-rose-200',
    subtextColor: 'text-rose-800 dark:text-rose-300',
    accent: '#e11d48'
  },
  {
    name: 'purple',
    bg: 'bg-purple-100 dark:bg-purple-950/70',
    border: 'border-purple-300 dark:border-purple-800',
    leftBorder: 'border-l-purple-600',
    titleColor: 'text-purple-950 dark:text-purple-200',
    subtextColor: 'text-purple-800 dark:text-purple-300',
    accent: '#7c3aed'
  },
  {
    name: 'orange',
    bg: 'bg-orange-100 dark:bg-orange-950/70',
    border: 'border-orange-300 dark:border-orange-800',
    leftBorder: 'border-l-orange-600',
    titleColor: 'text-orange-950 dark:text-orange-200',
    subtextColor: 'text-orange-800 dark:text-orange-300',
    accent: '#ea580c'
  },
  {
    name: 'teal',
    bg: 'bg-teal-100 dark:bg-teal-950/70',
    border: 'border-teal-300 dark:border-teal-800',
    leftBorder: 'border-l-teal-600',
    titleColor: 'text-teal-950 dark:text-teal-200',
    subtextColor: 'text-teal-800 dark:text-teal-300',
    accent: '#0d9488'
  },
  {
    name: 'pink',
    bg: 'bg-pink-100 dark:bg-pink-950/70',
    border: 'border-pink-300 dark:border-pink-800',
    leftBorder: 'border-l-pink-600',
    titleColor: 'text-pink-950 dark:text-pink-200',
    subtextColor: 'text-pink-800 dark:text-pink-300',
    accent: '#db2777'
  },
  {
    name: 'lime',
    bg: 'bg-lime-100 dark:bg-lime-950/70',
    border: 'border-lime-400 dark:border-lime-800',
    leftBorder: 'border-l-lime-600',
    titleColor: 'text-lime-950 dark:text-lime-200',
    subtextColor: 'text-lime-800 dark:text-lime-300',
    accent: '#65a30d'
  },
  {
    name: 'indigo',
    bg: 'bg-indigo-100 dark:bg-indigo-950/70',
    border: 'border-indigo-300 dark:border-indigo-800',
    leftBorder: 'border-l-indigo-600',
    titleColor: 'text-indigo-950 dark:text-indigo-200',
    subtextColor: 'text-indigo-800 dark:text-indigo-300',
    accent: '#4f46e5'
  }
];

const getTourTheme = (tourId?: number, tourCode?: string): TourTheme => {
  if (tourId) {
    const idx = Math.abs(tourId) % TOUR_PALETTE.length;
    return TOUR_PALETTE[idx];
  }
  let h = 0;
  for (let i = 0; i < (tourCode || '').length; i++) {
    h = ((h << 5) - h) + (tourCode || '').charCodeAt(i);
  }
  const idx = Math.abs(h) % TOUR_PALETTE.length;
  return TOUR_PALETTE[idx];
};

const getTourColor = (tourCode?: string, tourId?: number) => {
  return getTourTheme(tourId, tourCode).accent;
};

const STATUS_COLORS: Record<string, { bg: string; border: string; gradient: string; dot: string; text: string }> = {
  'Draft':             { bg: 'bg-slate-50 dark:bg-slate-800/80',   border: 'border-slate-200 dark:border-slate-700',  gradient: 'from-slate-500 to-slate-700',    dot: 'bg-slate-400',   text: 'text-slate-700 dark:text-slate-200' },
  'Services Proposal': { bg: 'bg-amber-50 dark:bg-amber-950/60',   border: 'border-amber-200 dark:border-amber-800',  gradient: 'from-amber-500 to-orange-600',   dot: 'bg-amber-400',   text: 'text-amber-700 dark:text-amber-300' },
  'Proposal':          { bg: 'bg-amber-50 dark:bg-amber-950/60',   border: 'border-amber-200 dark:border-amber-800',  gradient: 'from-amber-500 to-orange-600',   dot: 'bg-amber-400',   text: 'text-amber-700 dark:text-amber-300' },
  'Confirmed':         { bg: 'bg-indigo-50 dark:bg-indigo-950/60',  border: 'border-indigo-200 dark:border-indigo-800', gradient: 'from-indigo-500 to-blue-600',    dot: 'bg-indigo-400',  text: 'text-indigo-700 dark:text-indigo-300' },
  'In Progress':       { bg: 'bg-violet-50 dark:bg-violet-950/60',  border: 'border-violet-200 dark:border-violet-800', gradient: 'from-violet-500 to-purple-600',  dot: 'bg-violet-400',  text: 'text-violet-700 dark:text-violet-300' },
  'Completed':         { bg: 'bg-emerald-50 dark:bg-emerald-950/60', border: 'border-emerald-200 dark:border-emerald-800',gradient: 'from-emerald-500 to-green-600',  dot: 'bg-emerald-400', text: 'text-emerald-700 dark:text-emerald-300' },
  'Cancelled':         { bg: 'bg-rose-50 dark:bg-rose-950/60',    border: 'border-rose-200 dark:border-rose-800',   gradient: 'from-rose-500 to-red-600',       dot: 'bg-rose-400',    text: 'text-rose-700 dark:text-rose-300' },
};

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

export default function TourCalendarPage() {
  const router = useRouter();
  const { isEnabled: isFeatureFlagEnabled } = useFeatureFlags();
  const fix80Enabled = isFeatureFlagEnabled(FEATURE_FLAGS.Fix80_CalendarTimezoneAndExcursionCrud);
  const cursorPopupEnabled = isFeatureFlagEnabled(FEATURE_FLAGS.TourCalendar_CursorFollowPopup);
  const [currentDate, setCurrentDate] = useState(new Date());
  const [viewMode, setViewMode] = useState<'year' | 'month' | 'week' | 'day'>('month');
  const [events, setEvents] = useState<TourEvent[]>([]);
  const [loading, setLoading] = useState(true);

  const [projects, setProjects] = useState<{ id: number, projectCode: string, client?: { name: string } }[]>([]);
  const [guides, setGuides] = useState<{ id: number, name: string }[]>([]);
  const [tourStatuses, setTourStatuses] = useState<{ id: number, name: string }[]>([]);

  const [selectedGuideIds, setSelectedGuideIds] = useState<number[]>([]);
  const [selectedProjectIds, setSelectedProjectIds] = useState<number[]>([]);
  const [selectedStatusIds, setSelectedStatusIds] = useState<number[]>([]);
  const [searchQuery, setSearchQuery] = useState<string>('');
  
  const [debouncedSearch, setDebouncedSearch] = useState<string>('');
  const [hoveredItem, setHoveredItem] = useState<{ event: TourEvent; date?: Date | null } | null>(null);
  const [cursorPos, setCursorPos] = useState<{ x: number; y: number } | null>(null);
  const hoverPopupRef = useRef<HTMLDivElement>(null);
  const [isRouteGuideModalOpen, setIsRouteGuideModalOpen] = useState(false);

  useEffect(() => {
    const handler = setTimeout(() => {
      setDebouncedSearch(searchQuery);
    }, 300);
    return () => clearTimeout(handler);
  }, [searchQuery]);

  useEffect(() => {
    const fetchDropdownData = async () => {
      try {
        const [projRes, guidesRes, statusRes] = await Promise.all([
          fetch(`${API}/projects`, { cache: 'no-store', headers: getAuthHeaders() }),
          fetch(`${API}/guides`, { cache: 'no-store', headers: getAuthHeaders() }),
          fetch(`${API}/tourstatuses`, { cache: 'no-store', headers: getAuthHeaders() })
        ]);
        if (projRes.ok) setProjects(await projRes.json());
        if (guidesRes.ok) setGuides(await guidesRes.json());
        if (statusRes.ok) {
          const allStatuses = await statusRes.json();
          setTourStatuses(allStatuses.filter((s: any) => s.id !== 6 && !String(s.name || '').toLowerCase().includes('cancel')));
        }
      } catch (e) {
        console.error("Failed to load filter dropdown data", e);
      }
    };
    fetchDropdownData();
  }, []);

  const fetchEvents = useCallback(async () => {
    setLoading(true);
    try {
      const year = currentDate.getFullYear();
      const month = currentDate.getMonth() + 1;
      
      let startDate, endDate;
      if (fix80Enabled) {
        if (viewMode === 'year') {
          startDate = toLocalDateStr(new Date(year, 0, 1));
          endDate = toLocalDateStr(new Date(year, 11, 31));
        } else {
          startDate = toLocalDateStr(new Date(year, month - 2, 1));
          endDate = toLocalDateStr(new Date(year, month + 1, 0));
        }
      } else {
        if (viewMode === 'year') {
           startDate = new Date(year, 0, 1).toISOString();
           endDate = new Date(year, 12, 0).toISOString();
        } else {
           startDate = new Date(year, month - 2, 1).toISOString();
           endDate = new Date(year, month + 1, 0).toISOString();
        }
      }
      
      let url = `${API}/TourCalendar?StartDate=${startDate}&EndDate=${endDate}`;
      
      selectedGuideIds.forEach(id => url += `&GuideIds=${id}`);
      selectedProjectIds.forEach(id => url += `&ProjectIds=${id}`);
      selectedStatusIds.forEach(id => url += `&TourStatusIds=${id}`);
      if (debouncedSearch) {
        url += `&SearchQuery=${encodeURIComponent(debouncedSearch)}`;
      }

      const res = await fetch(url, { cache: 'no-store', headers: getAuthHeaders() });
      if (res.ok) {
        const data: TourEvent[] = await res.json();
        setEvents(data.filter(ev => ev.tourStatusId !== 6 && !String(ev.statusName || ev.tourStatusName || '').toLowerCase().includes('cancel')));
      }
    } catch (error) {
      console.error("Failed to fetch calendar events", error);
    } finally {
      setLoading(false);
    }
  }, [currentDate, viewMode, selectedGuideIds, selectedProjectIds, selectedStatusIds, debouncedSearch, fix80Enabled]);

  useEffect(() => {
    fetchEvents();
  }, [fetchEvents]);

  useEffect(() => {
    if (!fix80Enabled) return;
    const handleRefresh = () => {
      fetchEvents();
    };
    window.addEventListener('uno-erp-data-updated', handleRefresh);
    window.addEventListener('uno-erp-feature-flags-updated', handleRefresh);
    return () => {
      window.removeEventListener('uno-erp-data-updated', handleRefresh);
      window.removeEventListener('uno-erp-feature-flags-updated', handleRefresh);
    };
  }, [fix80Enabled, fetchEvents]);

  const nextPeriod = () => {
    setCurrentDate(prev => {
      const d = new Date(prev);
      if (viewMode === 'year') d.setFullYear(d.getFullYear() + 1);
      else if (viewMode === 'month') d.setMonth(d.getMonth() + 1);
      else if (viewMode === 'week') d.setDate(d.getDate() + 7);
      else if (viewMode === 'day') d.setDate(d.getDate() + 1);
      return d;
    });
  };
  const prevPeriod = () => {
    setCurrentDate(prev => {
      const d = new Date(prev);
      if (viewMode === 'year') d.setFullYear(d.getFullYear() - 1);
      else if (viewMode === 'month') d.setMonth(d.getMonth() - 1);
      else if (viewMode === 'week') d.setDate(d.getDate() - 7);
      else if (viewMode === 'day') d.setDate(d.getDate() - 1);
      return d;
    });
  };
  const goToToday = () => setCurrentDate(new Date());

  const formatHeaderTitle = () => {
    if (viewMode === 'year') return currentDate.getFullYear().toString();
    if (viewMode === 'month') return currentDate.toLocaleDateString('en-US', { month: 'long', year: 'numeric' });
    if (viewMode === 'week') {
       const start = new Date(currentDate);
       start.setDate(currentDate.getDate() - currentDate.getDay() + (currentDate.getDay() === 0 ? -6 : 1));
       const end = new Date(start);
       end.setDate(end.getDate() + 6);
       return `${start.toLocaleDateString('en-US', { month: 'short', day: 'numeric' })} - ${end.toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' })}`;
    }
    return currentDate.toLocaleDateString('en-US', { weekday: 'long', month: 'long', day: 'numeric', year: 'numeric' });
  };

  const getEventsForRange = (dateStart: Date, dateEnd: Date) => {
    if (fix80Enabled) {
      const sStr = toLocalDateStr(dateStart);
      const eStr = toLocalDateStr(dateEnd);
      const seenTourIds = new Set<number>();
      return events.filter(e => {
        const startStr = extractDateStr(e.arrivalDate);
        const endStr = extractDateStr(e.endDate) || startStr;
        if (!startStr) return false;
        if (!(startStr <= eStr && endStr >= sStr)) return false;
        if (seenTourIds.has(e.tourId)) return false;
        seenTourIds.add(e.tourId);
        return true;
      });
    }
    return events.filter(e => {
      const start = new Date(e.arrivalDate);
      const end = new Date(e.endDate);
      start.setHours(0,0,0,0);
      end.setHours(23,59,59,999);
      const s = new Date(dateStart); s.setHours(0,0,0,0);
      const e2 = new Date(dateEnd); e2.setHours(23,59,59,999);
      return (start <= e2 && end >= s);
    });
  };

  const renderEventCard = (event: TourEvent, date?: Date | null) => {
    const theme = getTourTheme(event.tourId, event.tourCode);
    const isInProgress = event.statusName === 'In Progress';
    const dayCity = isInProgress ? getCityForEventAndDate(event, date, fix80Enabled) : null;
    const hasMissing = Boolean(event.hasMissingServices || (event.missingMainServices && event.missingMainServices.length > 0));

    return (
      <div 
        key={event.tourId} 
        className={`relative group px-1.5 py-1 text-[10px] rounded border border-l-[4px] ${theme.bg} ${theme.border} ${theme.leftBorder} ${hasMissing ? 'ring-1 ring-red-400' : ''} cursor-pointer truncate shadow-2xs font-medium hover:shadow-md hover:z-10 hover:-translate-y-px transition-all my-0.5`}
        onMouseEnter={(e) => {
          setHoveredItem({ event, date });
          setCursorPos({ x: e.clientX, y: e.clientY });
        }}
        onMouseMove={(e) => {
          if (cursorPopupEnabled) {
            setCursorPos({ x: e.clientX, y: e.clientY });
          }
        }}
        onMouseLeave={() => {
          setHoveredItem(null);
          setCursorPos(null);
        }}
        onClick={() => {
          console.log('[TourCalendar] Tour clicked:', event.tourId, 'projectId:', event.projectId);
          router.push(`/projects/${event.projectId || 0}/tours/${event.tourId}?tab=calendar`);
        }}
      >
        <div className="flex items-center justify-between gap-1 overflow-hidden">
          <div className="flex items-center gap-1 min-w-0 flex-1">
            <span className={`font-bold shrink-0 ${theme.titleColor}`}>
              {event.tourCode}
            </span>
            {isInProgress && dayCity ? (
              <span className="inline-flex items-center gap-0.5 px-1 py-0.2 bg-white/95 text-slate-900 rounded font-bold text-[9px] truncate border border-slate-300 shadow-2xs">
                <MapPin className="w-2.5 h-2.5 inline shrink-0 text-slate-700" />
                <span className="truncate">{dayCity}</span>
              </span>
            ) : (
              event.destination && (
                <span className={`truncate font-semibold text-[9.5px] ${theme.subtextColor}`}>
                  - {event.destination}
                </span>
              )
            )}
          </div>
          <div className="flex items-center gap-1 shrink-0">
            {hasMissing && (
              <span 
                className="px-1 py-0.2 bg-red-600 text-white rounded font-black text-[8px] tracking-wider uppercase flex items-center gap-0.5 shadow-2xs animate-pulse"
                title={`Missing: ${(event.missingMainServices || []).join(', ')}`}
              >
                <AlertTriangle className="w-2.5 h-2.5 text-white" />
                MISSING
              </span>
            )}
            {event.hasGuideConflict && (
              <AlertTriangle className="w-3 h-3 text-red-500 flex-shrink-0" />
            )}
          </div>
        </div>
      </div>
    );
  };

  const renderMonthView = () => {
    const year = currentDate.getFullYear();
    const month = currentDate.getMonth();
    const daysInMonth = new Date(year, month + 1, 0).getDate();
    let firstDay = new Date(year, month, 1).getDay() - 1;
    if (firstDay === -1) firstDay = 6;

    const days = [];
    for (let i = 0; i < firstDay; i++) days.push(null);
    for (let i = 1; i <= daysInMonth; i++) days.push(new Date(year, month, i));

    return (
      <div className="grid grid-cols-7 gap-px bg-slate-200 dark:bg-slate-800 border border-slate-200 dark:border-slate-800 rounded-lg overflow-hidden h-full min-h-[600px] shadow-sm">
        {['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map(day => (
          <div key={day} className="bg-slate-100 dark:bg-slate-900 py-2 text-center font-semibold text-xs text-slate-600 dark:text-slate-400 uppercase tracking-wider">
            {day}
          </div>
        ))}
        {days.map((date, index) => {
          const isToday = date && date.toDateString() === new Date().toDateString();
          const dayEvents = date ? getEventsForRange(date, date) : [];
          return (
            <div key={index} className={`bg-white dark:bg-[#1E293B] min-h-[100px] p-1 flex flex-col transition-colors ${date ? 'hover:bg-slate-50/50 dark:hover:bg-slate-800/60' : 'bg-slate-50/30 dark:bg-slate-900/40'}`}>
              {date && (
                <>
                  <div className={`text-right p-1 ${isToday ? 'mb-1' : ''}`}>
                    <span className={`inline-flex items-center justify-center w-6 h-6 text-xs font-semibold rounded-full ${isToday ? 'bg-blue-600 text-white shadow-sm' : 'text-slate-500 dark:text-slate-400'}`}>
                      {date.getDate()}
                    </span>
                  </div>
                  <div className="flex-1 space-y-1 overflow-y-auto no-scrollbar pb-1 px-0.5">
                    {dayEvents.map(event => renderEventCard(event, date))}
                  </div>
                </>
              )}
            </div>
          );
        })}
      </div>
    );
  };

  const renderYearView = () => {
    const year = currentDate.getFullYear();
    const months = Array.from({ length: 12 }, (_, i) => new Date(year, i, 1));

    return (
      <div className="grid grid-cols-3 gap-4 h-full min-h-[600px] overflow-auto pb-8">
        {months.map((monthDate, i) => {
          const mStart = new Date(year, i, 1);
          const mEnd = new Date(year, i + 1, 0);
          const mEvents = getEventsForRange(mStart, mEnd);
          
          return (
            <div key={i} className="bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800 rounded-lg p-3 shadow-sm hover:shadow transition-shadow flex flex-col min-h-[200px]">
              <h3 className="font-bold text-slate-800 dark:text-slate-100 border-b border-slate-100 dark:border-slate-800 pb-2 mb-2 text-sm flex justify-between">
                {monthDate.toLocaleDateString('en-US', { month: 'long' })}
                <span className="text-xs bg-blue-50 dark:bg-blue-950/60 text-blue-600 dark:text-blue-400 px-2 py-0.5 rounded-full">{mEvents.length}</span>
              </h3>
              <div className="flex-1 overflow-y-auto space-y-1 pr-1">
                {mEvents.length === 0 && <p className="text-xs text-slate-400 dark:text-slate-500 italic">No tours</p>}
                {mEvents.map(event => renderEventCard(event, null))}
              </div>
            </div>
          );
        })}
      </div>
    );
  };

  const renderWeekView = () => {
    const start = new Date(currentDate);
    start.setDate(currentDate.getDate() - currentDate.getDay() + (currentDate.getDay() === 0 ? -6 : 1)); // Monday
    
    const weekDays = Array.from({ length: 7 }, (_, i) => {
      const d = new Date(start);
      d.setDate(d.getDate() + i);
      return d;
    });

    return (
      <div className="grid grid-cols-7 gap-px bg-slate-200 dark:bg-slate-800 border border-slate-200 dark:border-slate-800 rounded-lg overflow-hidden h-full min-h-[600px] shadow-sm">
        {weekDays.map(date => {
          const isToday = fix80Enabled ? toLocalDateStr(date) === toLocalDateStr(new Date()) : date.toDateString() === new Date().toDateString();
          const dayEvents = getEventsForRange(date, date);
          
          return (
            <div key={fix80Enabled ? toLocalDateStr(date) : date.toISOString()} className="bg-white dark:bg-[#1E293B] flex flex-col transition-colors hover:bg-slate-50/50 dark:hover:bg-slate-800/50">
              <div className={`bg-slate-100 dark:bg-slate-900 py-2 text-center font-semibold text-xs text-slate-600 dark:text-slate-400 uppercase tracking-wider ${isToday ? 'bg-blue-50 dark:bg-blue-950/60 text-blue-700 dark:text-blue-300' : ''}`}>
                {date.toLocaleDateString('en-US', { weekday: 'short' })}
                <div className={`mt-1 text-sm ${isToday ? 'font-bold' : ''}`}>{date.getDate()}</div>
              </div>
              <div className="flex-1 p-1 overflow-y-auto space-y-1">
                {dayEvents.map(event => renderEventCard(event, date))}
              </div>
            </div>
          );
        })}
      </div>
    );
  };

  const renderDayView = () => {
    const dayEvents = getEventsForRange(currentDate, currentDate);
    return (
      <div className="bg-white dark:bg-[#1E293B] border border-slate-200 dark:border-slate-800 rounded-lg h-full min-h-[600px] shadow-sm flex flex-col">
        <div className="bg-slate-100 dark:bg-slate-900/80 p-4 border-b border-slate-200 dark:border-slate-800 flex justify-between items-center">
          <h2 className="font-bold text-lg text-slate-800 dark:text-white">
            {currentDate.toLocaleDateString('en-US', { weekday: 'long', month: 'long', day: 'numeric', year: 'numeric' })}
          </h2>
          <span className="bg-blue-100 dark:bg-blue-950/60 text-blue-800 dark:text-blue-300 px-3 py-1 rounded-full text-sm font-semibold">{dayEvents.length} Tours</span>
        </div>
        <div className="flex-1 p-6 overflow-y-auto">
          {dayEvents.length === 0 ? (
            <div className="flex flex-col items-center justify-center h-full text-slate-400 dark:text-slate-500">
              <CalendarIcon className="w-12 h-12 mb-2 opacity-50" />
              <p>No tours scheduled for this date</p>
            </div>
          ) : (
            <div className="grid grid-cols-2 gap-4">
              {dayEvents.map(event => {
                const style = STATUS_COLORS[event.statusName] || STATUS_COLORS['Draft'];
                const theme = getTourTheme(event.tourId, event.tourCode);
                const isInProgress = event.statusName === 'In Progress';
                const dayCity = isInProgress ? getCityForEventAndDate(event, currentDate, fix80Enabled) : null;
                return (
                  <div key={event.tourId} onClick={() => router.push(`/projects/${event.projectId || 0}/tours/${event.tourId}?tab=calendar`)} className={`bg-white dark:bg-slate-900 border ${theme.border} border-l-4 ${theme.leftBorder} rounded-xl p-4 shadow-sm hover:shadow-md cursor-pointer transition-shadow`}>
                    <div className="flex justify-between items-start mb-3">
                      <div>
                        <div className="flex items-center gap-2 flex-wrap">
                          <h3 className={`font-bold text-lg ${theme.titleColor}`}>{event.tourCode}</h3>
                          {isInProgress && dayCity && (
                            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-xs font-bold bg-violet-100 dark:bg-violet-950/60 text-violet-800 dark:text-violet-300 border border-violet-300 dark:border-violet-700">
                              <MapPin className="w-3.5 h-3.5 text-violet-600 dark:text-violet-400" />
                              {dayCity}
                            </span>
                          )}
                        </div>
                        <p className="text-sm text-slate-500 dark:text-slate-400 flex items-center gap-1 mt-1">
                          <MapPin className="w-3.5 h-3.5"/> {event.destination}
                          {event.cities && event.cities.length > 0 && (
                            <span className="text-xs text-slate-400 dark:text-slate-500 font-normal">({event.cities.join(' → ')})</span>
                          )}
                        </p>
                      </div>
                      <div className="flex items-center gap-2">
                        {event.missingMainServices && event.missingMainServices.length > 0 && (
                          <span className="bg-red-100 dark:bg-red-950/60 border border-red-300 dark:border-red-800 text-red-700 dark:text-red-300 px-2 py-0.5 rounded text-xs font-bold flex items-center gap-1">
                            <AlertTriangle className="w-3.5 h-3.5 text-red-600 dark:text-red-400" />
                            Missing: {event.missingMainServices.join(', ')}
                          </span>
                        )}
                        <span className={`px-2.5 py-1 rounded-md text-xs font-bold ${style.bg} ${style.text}`}>{event.statusName}</span>
                      </div>
                    </div>
                    
                    <div className="flex items-center gap-4 text-sm text-slate-600 dark:text-slate-300 mb-4 bg-slate-50 dark:bg-slate-800 p-2 rounded-lg">
                      <div className="flex items-center gap-1.5"><CalendarIcon className="w-4 h-4 text-blue-500" /> {formatDate(event.arrivalDate)} - {formatDate(event.endDate)}</div>
                      <div className="w-px h-4 bg-slate-300 dark:bg-slate-700"></div>
                      <div className="flex items-center gap-1.5"><Users className="w-4 h-4 text-indigo-500" /> {event.pax} Pax</div>
                    </div>

                    {event.guideAssignments && event.guideAssignments.length > 0 && (
                      <div className="border-t border-slate-100 dark:border-slate-800 pt-3">
                        <p className="text-xs font-semibold text-slate-400 uppercase mb-2">Guides ({event.guideAssignments.length})</p>
                        <div className="flex flex-wrap gap-2">
                          {event.guideAssignments.map((ga: any, i: number) => (
                            <span key={i} className="inline-flex items-center gap-1.5 bg-blue-50 dark:bg-blue-950/60 text-blue-700 dark:text-blue-300 px-2.5 py-1 rounded-full text-xs font-medium">
                              <User className="w-3.5 h-3.5" />
                              {ga.guideName}
                            </span>
                          ))}
                        </div>
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>
    );
  };

  return (
    <div className="flex flex-col h-[100dvh] bg-slate-50 dark:bg-[#0B0F19] overflow-hidden text-sm w-full">
      <header className="bg-white dark:bg-[#0F172A] border-b border-slate-200 dark:border-slate-800 shrink-0 z-20 shadow-sm">
        <div className="min-h-14 py-2 lg:py-0 lg:h-14 flex flex-wrap lg:flex-nowrap items-center justify-between gap-2 px-3 lg:px-6 border-b border-slate-100 dark:border-slate-800">
          <div className="flex items-center gap-2 sm:gap-4 flex-wrap">
            <h1 className="text-lg font-bold text-slate-800 dark:text-white tracking-tight flex items-center gap-2">
              <CalendarIcon className="w-5 h-5 text-blue-600 dark:text-blue-400" />
              Tour Calendar
            </h1>
            <div className="flex bg-slate-100 dark:bg-slate-900 p-1 rounded-lg ml-2">
              {(['year', 'month', 'week', 'day'] as const).map((v) => (
                <button 
                  key={v}
                  className={`px-3 py-1 text-xs font-medium rounded-md transition-colors capitalize ${viewMode === v ? 'bg-white dark:bg-slate-800 shadow-sm text-blue-700 dark:text-blue-400' : 'text-slate-600 dark:text-slate-400 hover:bg-slate-200 dark:hover:bg-slate-800'}`}
                  onClick={() => setViewMode(v)}
                >
                  {v}
                </button>
              ))}
            </div>
          </div>

          <div className="flex items-center gap-2 flex-wrap max-w-full">
            <button
              type="button"
              onClick={() => setIsRouteGuideModalOpen(true)}
              data-testid="tour-calendar-import-route-guide-btn"
              className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-md text-xs font-bold bg-purple-600 hover:bg-purple-700 text-white shadow-sm transition-colors cursor-pointer"
            >
              <UploadCloud className="w-3.5 h-3.5" />
              <span>Import Route-Guide</span>
            </button>
            <button onClick={goToToday} className="px-3 py-1.5 bg-slate-100 dark:bg-slate-900 hover:bg-slate-200 dark:hover:bg-slate-800 text-slate-700 dark:text-slate-200 font-medium rounded-md shadow-sm transition-colors text-sm">
              Today
            </button>
            <div className="flex items-center bg-slate-100 dark:bg-slate-900 rounded-md p-0.5 shadow-sm min-w-[160px] sm:min-w-[200px] justify-between">
              <button onClick={prevPeriod} className="p-1 hover:bg-white dark:hover:bg-slate-800 rounded text-slate-600 dark:text-slate-400 transition-colors">
                <ChevronLeft className="w-4 h-4" />
              </button>
              <span className="text-center font-semibold text-slate-800 dark:text-slate-200 text-xs px-2">
                {formatHeaderTitle()}
              </span>
              <button onClick={nextPeriod} className="p-1 hover:bg-white dark:hover:bg-slate-800 rounded text-slate-600 dark:text-slate-400 transition-colors">
                <ChevronRight className="w-4 h-4" />
              </button>
            </div>
          </div>
        </div>

        <div className="min-h-12 py-2 lg:py-0 lg:h-12 flex flex-wrap lg:flex-nowrap items-center px-3 lg:px-6 gap-2 lg:gap-4 bg-slate-50/50 dark:bg-slate-900/50">
          <div className="relative w-full sm:w-64 shrink-0">
            <Search className="w-3.5 h-3.5 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
            <input
              type="text"
              placeholder="Search tours..."
              value={searchQuery}
              onChange={e => setSearchQuery(e.target.value)}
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
            options={tourStatuses.map(s => ({ label: s.name, value: s.id }))}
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

          <div className="lg:ml-auto flex flex-wrap items-center gap-2 sm:gap-3 text-[10px] text-slate-500 dark:text-slate-400">
             <div className="flex items-center gap-1.5 text-red-600 font-bold"><span className="px-1 py-0.2 bg-red-600 text-white rounded text-[8px] font-black uppercase">MISSING</span> Missing Services</div>
             <div className="flex items-center gap-1.5"><span className="w-2.5 h-2.5 bg-indigo-50 dark:bg-indigo-950/60 border border-indigo-200 dark:border-indigo-800 rounded block"></span> Confirmed</div>
             <div className="flex items-center gap-1.5"><span className="w-2.5 h-2.5 bg-violet-50 dark:bg-violet-950/60 border border-violet-200 dark:border-violet-800 rounded block"></span> In Progress</div>
             <div className="flex items-center gap-1.5"><span className="w-2.5 h-2.5 bg-emerald-50 dark:bg-emerald-950/60 border border-emerald-200 dark:border-emerald-800 rounded block"></span> Completed</div>
             <div className="flex items-center gap-1.5 text-yellow-600 dark:text-yellow-500 font-medium"><AlertTriangle className="w-3 h-3" /> Guide Conflict</div>
          </div>
        </div>
      </header>

      <div className="flex-1 overflow-auto p-4 relative bg-slate-50 dark:bg-[#0B0F19]">
        {loading && (
          <div className="absolute inset-0 z-20 flex items-center justify-center bg-slate-50/50 dark:bg-slate-900/50 backdrop-blur-sm">
            <Loader2 className="w-8 h-8 animate-spin text-blue-600 dark:text-blue-400" />
          </div>
        )}

        {viewMode === 'month' && renderMonthView()}
        {viewMode === 'year' && renderYearView()}
        {viewMode === 'week' && renderWeekView()}
        {viewMode === 'day' && renderDayView()}

        {hoveredItem && (() => {
          const hoveredEvent = hoveredItem.event;
          const hoveredDate = hoveredItem.date;
          const activeStay = getStayForEventAndDate(hoveredEvent, hoveredDate, fix80Enabled);
          const dayCity = getCityForEventAndDate(hoveredEvent, hoveredDate, fix80Enabled);
          const theme = getTourTheme(hoveredEvent.tourId, hoveredEvent.tourCode);

          let popupStyle: React.CSSProperties = { left: '50%', top: '50%' };
          let useCursorLayout = false;
          if (cursorPopupEnabled && cursorPos) {
            useCursorLayout = true;
            const popupW = hoverPopupRef.current?.offsetWidth || 320;
            const popupH = hoverPopupRef.current?.offsetHeight || 280;
            const offset = 16;
            const margin = 12;
            const vw = typeof window !== 'undefined' ? window.innerWidth : 1280;
            const vh = typeof window !== 'undefined' ? window.innerHeight : 800;

            let left = cursorPos.x + offset;
            if (left + popupW > vw - margin) {
              left = Math.max(margin, cursorPos.x - popupW - offset);
            }
            let top = cursorPos.y + offset;
            if (top + popupH > vh - margin) {
              top = Math.max(margin, cursorPos.y - popupH - offset);
            }
            popupStyle = { left: `${Math.round(left)}px`, top: `${Math.round(top)}px` };
          }

          return (
            <div
              ref={hoverPopupRef}
              data-testid="tour-calendar-hover-popup"
              className={`fixed z-50 bg-white dark:bg-[#1E293B] rounded-lg shadow-2xl border border-slate-200 dark:border-slate-700 p-4 w-80 pointer-events-none ${
                useCursorLayout ? '' : 'transform -translate-x-1/2 -translate-y-full mt-[-10px] ml-[100px]'
              }`}
              style={popupStyle}
            >
              {!useCursorLayout && (
                <div className="absolute -bottom-2 left-1/2 transform -translate-x-1/2 w-4 h-4 bg-white dark:bg-[#1E293B] border-b border-r border-slate-200 dark:border-slate-700 rotate-45"></div>
              )}
              
              <div className="flex items-start justify-between mb-3 relative z-10">
                <div>
                  <h4 className={`font-bold ${theme.titleColor}`}>{hoveredEvent.tourCode}</h4>
                  <p className="text-xs font-medium text-slate-500 dark:text-slate-400">{hoveredEvent.statusName}</p>
                </div>
                <div className="flex items-center gap-1">
                  {hoveredEvent.missingMainServices && hoveredEvent.missingMainServices.length > 0 && (
                    <div className="bg-red-600 text-white px-1.5 py-0.5 rounded text-[9px] font-black uppercase tracking-wider flex items-center gap-1 shadow-xs animate-pulse">
                      <AlertTriangle className="w-2.5 h-2.5" /> Action Required
                    </div>
                  )}
                  {hoveredEvent.hasGuideConflict && (
                    <div className="bg-red-50 dark:bg-red-950/60 text-red-600 dark:text-red-400 px-2 py-1 rounded text-[10px] font-bold flex items-center gap-1 border border-red-100 dark:border-red-900">
                      <AlertTriangle className="w-3 h-3" /> Conflict
                    </div>
                  )}
                </div>
              </div>
              
              <div className="space-y-2 text-xs relative z-10">
                {hoveredEvent.missingMainServices && hoveredEvent.missingMainServices.length > 0 && (
                  <div className="bg-red-50 dark:bg-red-950/60 border border-red-200 dark:border-red-800 text-red-800 dark:text-red-200 p-2.5 rounded-md space-y-1 shadow-2xs">
                    <div className="flex items-center gap-1.5 font-bold text-xs text-red-900 dark:text-red-100">
                      <AlertTriangle className="w-3.5 h-3.5 text-red-600 dark:text-red-400 shrink-0" />
                      <span>Missing Main Services ({hoveredEvent.missingMainServices.length})</span>
                    </div>
                    <div className="flex flex-wrap gap-1 pt-1">
                      {hoveredEvent.missingMainServices.map((svc: string, idx: number) => (
                        <span key={idx} className="bg-red-600 text-white text-[9px] font-bold px-1.5 py-0.5 rounded shadow-2xs">
                          {svc}
                        </span>
                      ))}
                    </div>
                    <p className="text-[10px] text-red-600 dark:text-red-300 font-medium pt-0.5">
                      Blocked from Confirmed & In Progress until resolved.
                    </p>
                  </div>
                )}
                {/* Specific calendar day & 1 city for this day */}
                {hoveredDate && (
                  <div className="flex items-center justify-between text-slate-500 dark:text-slate-400 font-medium pb-1.5 border-b border-slate-100 dark:border-slate-700">
                    <span className="flex items-center gap-1.5 text-[11px]">
                      <CalendarIcon className="w-3.5 h-3.5 text-blue-500" />
                      {hoveredDate.toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric' })}
                    </span>
                  </div>
                )}

                {/* 1 City and Hotel for that specific day */}
                {dayCity && (
                  <div className="flex items-center justify-between p-2 bg-violet-50 dark:bg-violet-950/60 text-violet-900 dark:text-violet-200 rounded-md border border-violet-200 dark:border-violet-800">
                    <div className="flex items-center gap-1.5 font-bold text-xs">
                      <MapPin className="w-4 h-4 text-violet-600 dark:text-violet-400 shrink-0" />
                      <span>City: {dayCity}</span>
                    </div>
                    {activeStay?.hotelName && (
                      <span className="text-[10.5px] text-violet-700 dark:text-violet-300 font-semibold truncate max-w-[130px]" title={activeStay.hotelName}>
                        {activeStay.hotelName}
                      </span>
                    )}
                  </div>
                )}

                <div className="flex items-center gap-2 text-slate-600 dark:text-slate-300">
                  <MapPin className="w-3.5 h-3.5 text-slate-400" />
                  <span className="truncate">{hoveredEvent.destination || 'No destination'}</span>
                </div>
                <div className="flex items-center gap-2 text-slate-600 dark:text-slate-300">
                  <CalendarIcon className="w-3.5 h-3.5 text-slate-400" />
                  <span>
                    {formatDate(hoveredEvent.arrivalDate)} - {formatDate(hoveredEvent.endDate)}
                  </span>
                </div>
                <div className="flex items-center gap-2 text-slate-600 dark:text-slate-300">
                  <Users className="w-3.5 h-3.5 text-slate-400" />
                  <span>{hoveredEvent.pax} Pax</span>
                </div>

                {hoveredEvent.guideAssignments && hoveredEvent.guideAssignments.length > 0 && (
                  <div className="pt-2 mt-2 border-t border-slate-100 dark:border-slate-700 space-y-1">
                    <div className="text-xs font-semibold text-slate-500 dark:text-slate-400 mb-1">Assigned Guides:</div>
                    {hoveredEvent.guideAssignments.map((ga: any, i: number) => (
                      <div key={i} className="flex flex-col gap-0.5 text-slate-700 dark:text-slate-200 font-medium">
                        <div className="flex items-center gap-2">
                          <User className="w-3.5 h-3.5 text-blue-500" />
                          <span>{ga.guideName}</span>
                        </div>
                        <span className="text-[10px] text-slate-400 font-normal ml-5">
                          {ga.startDate ? formatDate(ga.startDate) : '-'} to {ga.endDate ? formatDate(ga.endDate) : '-'}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          );
        })()}
      </div>

      <RouteGuideUploadModal
        isOpen={isRouteGuideModalOpen}
        onClose={() => setIsRouteGuideModalOpen(false)}
        onApplied={() => fetchEvents()}
      />
    </div>
  );
}
