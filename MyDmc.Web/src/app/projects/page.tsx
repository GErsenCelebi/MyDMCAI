"use client"
import React, { useEffect, useState, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { Search, Plus, X, LayoutTemplate, Users, CalendarDays, DollarSign, Loader2, FolderOpen, ChevronDown, ArrowRight, Map, AlertTriangle, Trash2, Folder } from 'lucide-react';
import Can from '@/components/Can';
import { formatDate } from '@/lib/utils';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';
import NumericInput from '@/components/ui/NumericInput';

const API = getApiUrl();

interface Client {
  id: number;
  name: string;
  location?: string;
  avatarUrl?: string;
}

interface ProjectStatus {
  id: number;
  name: string;
  orderIndex: number;
}

const DEFAULT_PROJECT_STATUSES: ProjectStatus[] = [
  { id: 1, name: 'Draft', orderIndex: 1 },
  { id: 2, name: 'Planning', orderIndex: 2 },
  { id: 3, name: 'Active', orderIndex: 3 },
  { id: 4, name: 'On Hold', orderIndex: 4 },
  { id: 5, name: 'Completed', orderIndex: 5 },
  { id: 6, name: 'Cancelled', orderIndex: 6 },
];

interface Project {
  id: number;
  projectCode: string;
  clientId: number;
  clientName?: string;
  client?: Client;
  projectStatusId: number;
  projectStatusName?: string;
  startDate: string;
  endDate: string;
  description?: string;
  approxBudget: number;
  tours?: any[];
  tourCount?: number;
  toursCount?: number;
  [key: string]: any;
}

const STATUS_COLORS: Record<string, { bg: string; border: string; gradient: string; dot: string; text: string }> = {
  'Draft':     { bg: 'bg-slate-50 dark:bg-slate-900/60',   border: 'border-slate-200 dark:border-slate-800',  gradient: 'from-slate-500 to-slate-700',    dot: 'bg-slate-400',   text: 'text-slate-700 dark:text-slate-300' },
  'Planning':  { bg: 'bg-amber-50 dark:bg-amber-950/40',   border: 'border-amber-200 dark:border-amber-900/60',  gradient: 'from-amber-500 to-orange-600',   dot: 'bg-amber-400',   text: 'text-amber-700 dark:text-amber-300' },
  'Active':    { bg: 'bg-indigo-50 dark:bg-indigo-950/40',  border: 'border-indigo-200 dark:border-indigo-900/60', gradient: 'from-indigo-500 to-blue-600',    dot: 'bg-indigo-400',  text: 'text-indigo-700 dark:text-indigo-300' },
  'On Hold':   { bg: 'bg-violet-50 dark:bg-violet-950/40',  border: 'border-violet-200 dark:border-violet-900/60', gradient: 'from-violet-500 to-purple-600',  dot: 'bg-violet-400',  text: 'text-violet-700 dark:text-violet-300' },
  'Completed': { bg: 'bg-emerald-50 dark:bg-emerald-950/40', border: 'border-emerald-200 dark:border-emerald-900/60',gradient: 'from-emerald-500 to-green-600',  dot: 'bg-emerald-400', text: 'text-emerald-700 dark:text-emerald-300' },
  'Cancelled': { bg: 'bg-rose-50 dark:bg-rose-950/40',    border: 'border-rose-200 dark:border-rose-900/60',   gradient: 'from-rose-500 to-red-600',       dot: 'bg-rose-400',    text: 'text-rose-700 dark:text-rose-300' },
};

const getStatusColor = (name: string) => STATUS_COLORS[name] || STATUS_COLORS['Draft'];

export default function ProjectsPage() {
  const router = useRouter();
  const [projects, setProjects] = useState<Project[]>([]);
  const [clients, setClients] = useState<Client[]>([]);
  const [statuses, setStatuses] = useState<ProjectStatus[]>(DEFAULT_PROJECT_STATUSES);
  const [loading, setLoading] = useState(true);
  const [fetchError, setFetchError] = useState<string | null>(null);
  const [moveError, setMoveError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState('');
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [moveDropdownOpen, setMoveDropdownOpen] = useState<number | null>(null);
  const moveRef = useRef<HTMLDivElement>(null);
  const [draggedProjectId, setDraggedProjectId] = useState<number | null>(null);
  const [dragOverStatusId, setDragOverStatusId] = useState<number | null>(null);
  const [newProject, setNewProject] = useState({
    projectCode: '',
    clientId: 0,
    startDate: '',
    endDate: '',
    description: '',
    approxBudget: 0,
    projectStatusId: 1,
  });

  const fetchData = async (silent = false) => {
    if (!silent) setLoading(true);
    setFetchError(null);
    try {
      const headers = getAuthHeaders();
      const [projRes, clientRes, statusRes] = await Promise.all([
        fetch(`${API}/projects`, { cache: 'no-store', headers }),
        fetch(`${API}/clients`, { cache: 'no-store', headers }),
        fetch(`${API}/projectstatuses`, { cache: 'no-store', headers }),
      ]);
      if (projRes.ok) setProjects(await projRes.json());
      if (clientRes.ok) setClients(await clientRes.json());
      if (statusRes.ok) {
        const s = await statusRes.json();
        if (Array.isArray(s) && s.length > 0) {
          const sorted = s.sort((a: ProjectStatus, b: ProjectStatus) => a.orderIndex - b.orderIndex);
          setStatuses(sorted);
          setNewProject(prev =>
            sorted.some((st: ProjectStatus) => st.id === prev.projectStatusId)
              ? prev
              : { ...prev, projectStatusId: sorted[0].id }
          );
        } else {
          setStatuses(DEFAULT_PROJECT_STATUSES);
        }
      } else {
        setStatuses(DEFAULT_PROJECT_STATUSES);
      }
    } catch (err) {
      console.warn('Backend API currently unreachable:', err);
      setFetchError(`Unable to reach MyDmc API backend (${getApiUrl()}). Please ensure MyDmc.Api is running.`);
      setStatuses(DEFAULT_PROJECT_STATUSES);
    } finally {
      if (!silent) setLoading(false);
    }
  };

  useEffect(() => {
    fetchData();
    const handleDataUpdated = () => { fetchData(); };
    window.addEventListener('uno-erp-data-updated', handleDataUpdated);
    return () => window.removeEventListener('uno-erp-data-updated', handleDataUpdated);
  }, []);

  const handleDeleteProjectCard = async (e: React.MouseEvent, project: Project) => {
    e.stopPropagation();
    const tCount = getTourCount(project);
    const confirmMsg = `Are you sure you want to delete Project "${project.projectCode}"?\n\nThis will permanently delete the project and all its ${tCount} associated tours with their services, bookings, and passengers.\n\nThis action cannot be undone.`;
    if (!window.confirm(confirmMsg)) return;

    try {
      const res = await fetch(`${API}/projects/${project.id}`, {
        method: 'DELETE',
        headers: getAuthHeaders(),
      });
      if (res.ok) {
        setProjects(prev => prev.filter(p => p.id !== project.id));
      } else {
        const data = await res.json().catch(() => null);
        alert(data?.error || 'Failed to delete project. Only Administrators are permitted to delete projects.');
      }
    } catch (err) {
      console.error('Failed to delete project:', err);
      alert('An error occurred while deleting the project.');
    }
  };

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

  const handleCreateProject = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      const res = await fetch(`${API}/projects`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify(newProject),
      });
      if (res.ok) {
        setIsModalOpen(false);
        setNewProject({ projectCode: '', clientId: 0, startDate: '', endDate: '', description: '', approxBudget: 0, projectStatusId: statuses[0]?.id || 1 });
        fetchData();
      }
    } catch (err) {
      console.error(err);
    } finally {
      setSaving(false);
    }
  };

  const handleMoveToStatus = async (project: Project, newStatusId: number) => {
    setMoveDropdownOpen(null);
    setMoveError(null);
    const previousStatusId = project.projectStatusId;
    setProjects(prev => prev.map(p => (p.id === project.id ? { ...p, projectStatusId: newStatusId } : p)));
    try {
      const res = await fetch(`${API}/projects/${project.id}/status`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json', ...getAuthHeaders() },
        body: JSON.stringify({ projectStatusId: newStatusId }),
      });
      if (res.ok) {
        await fetchData(true);
      } else {
        const data = await res.json().catch(() => null);
        setProjects(prev => prev.map(p => (p.id === project.id ? { ...p, projectStatusId: previousStatusId } : p)));
        setMoveError(data?.error || 'Failed to move project to the selected lane.');
      }
    } catch (err) {
      console.error('Failed to move project:', err);
      setProjects(prev => prev.map(p => (p.id === project.id ? { ...p, projectStatusId: previousStatusId } : p)));
      setMoveError('Failed to move project to the selected lane.');
    }
  };

  // Drag and drop handlers
  const handleDragStart = (e: React.DragEvent, project: Project) => {
    setDraggedProjectId(project.id);
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', String(project.id));
    // Make the drag image slightly transparent
    if (e.currentTarget instanceof HTMLElement) {
      e.currentTarget.style.opacity = '0.5';
    }
  };

  const handleDragEnd = (e: React.DragEvent) => {
    setDraggedProjectId(null);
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
    // Only clear if we're leaving the column entirely
    const relatedTarget = e.relatedTarget as HTMLElement;
    if (!e.currentTarget.contains(relatedTarget)) {
      setDragOverStatusId(null);
    }
  };

  const handleDrop = async (e: React.DragEvent, targetStatusId: number) => {
    e.preventDefault();
    setDragOverStatusId(null);
    const rawId = e.dataTransfer.getData('text/plain');
    const projectId = Number(rawId) || draggedProjectId;
    const project = projects.find(p => p.id === projectId);
    if (project && project.projectStatusId !== targetStatusId) {
      await handleMoveToStatus(project, targetStatusId);
    }
    setDraggedProjectId(null);
  };

  const getClientName = (p: Project) => p.clientName || p.client?.name || clients.find(c => c.id === p.clientId)?.name || 'Unknown';
  const getTourCount = (p: Project) => p.toursCount ?? p.tourCount ?? p.tours?.length ?? 0;

  const filtered = projects.filter(p => {
    const term = searchTerm.toLowerCase();
    if (!term) return true;
    return (
      p.projectCode?.toLowerCase().includes(term) ||
      getClientName(p).toLowerCase().includes(term) ||
      p.description?.toLowerCase().includes(term)
    );
  });

  return (
    <>
      <header className="h-10 bg-white/80 dark:bg-[#0F172A]/90 backdrop-blur-md border-b border-slate-200 dark:border-slate-800 flex items-center justify-between px-6 shrink-0 sticky top-0 z-20">
        <div className="flex items-center gap-6">
          <Can perform="edit-projects">
            <button
              onClick={() => setIsModalOpen(true)}
              className="flex items-center px-3 py-1.5 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white font-medium rounded-lg shadow-sm transition-all hover:-translate-y-0.5 text-xs"
            >
              <Plus className="w-3.5 h-3.5 mr-1" /> New Project
            </button>
          </Can>
          
          {/* Page Title */}
          <div className="flex items-center">
            <h1 className="text-sm font-bold text-slate-900 dark:text-white tracking-tight flex items-center gap-1.5">
              <div className="p-0.5 bg-gradient-to-br from-blue-500 to-indigo-600 rounded shadow-sm">
                <Folder className="w-3 h-3 text-white" />
              </div>
              Projects Board
            </h1>
          </div>

          {/* Search */}
          <div className="relative w-64">
            <Search className="w-3.5 h-3.5 absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
            <input
              type="text"
              placeholder="Search projects..."
              value={searchTerm}
              onChange={e => setSearchTerm(e.target.value)}
              className="w-full pl-9 pr-3 py-1.5 bg-slate-100 dark:bg-slate-900 border border-transparent dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-full focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 text-xs transition-all outline-none"
            />
          </div>
        </div>
      </header>

      {/* Content */}
      <div className="flex-1 overflow-auto p-8 bg-slate-50/50 dark:bg-[#0B0F19]">
        <div className="absolute top-0 left-0 w-full h-96 bg-gradient-to-b from-blue-50/50 dark:from-blue-950/20 to-transparent pointer-events-none" />

        <div className="relative z-0">
          {moveError && (
            <div className="mb-4 p-3.5 bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 rounded-xl flex items-center justify-between text-rose-800 dark:text-rose-200 text-xs shadow-sm" data-testid="project-move-error">
              <div className="flex items-center gap-2">
                <AlertTriangle className="w-4 h-4 text-rose-600 dark:text-rose-400 shrink-0" />
                <span className="font-medium">{moveError}</span>
              </div>
              <button
                type="button"
                onClick={() => setMoveError(null)}
                className="p-1 text-rose-500 hover:text-rose-700 dark:hover:text-rose-300 rounded-lg cursor-pointer"
                aria-label="Dismiss error"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            </div>
          )}

          {fetchError && (
            <div className="mb-6 p-4 bg-amber-50 border border-amber-200 rounded-2xl flex items-center justify-between text-amber-900 text-xs shadow-sm">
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
              <h3 className="text-lg font-bold text-slate-700 mb-2">No project statuses found</h3>
              <p className="text-slate-500 max-w-md">Configure project statuses in Master Data first.</p>
            </div>
          ) : (
            <div className="flex gap-4 pb-6" style={{ minHeight: 'calc(100vh - 220px)' }}>
              {statuses.map(status => {
                const color = getStatusColor(status.name);
                const columnProjects = filtered.filter(p => p.projectStatusId === status.id);

                return (
                  <div
                    key={status.id}
                    data-testid={`project-lane-${status.id}`}
                    data-status-name={status.name}
                    className={`flex-1 min-w-[200px] flex flex-col transition-all duration-200 ${dragOverStatusId === status.id ? 'scale-[1.01]' : ''}`}
                    onDragOver={(e) => handleDragOver(e, status.id)}
                    onDragLeave={handleDragLeave}
                    onDrop={(e) => handleDrop(e, status.id)}
                  >
                    {/* Column header */}
                    <div className={`bg-gradient-to-r ${color.gradient} rounded-t-xl px-3 py-2 shadow-sm`}>
                      <div className="flex items-center justify-between">
                        <h3 className="text-white font-semibold text-xs tracking-wide truncate">{status.name}</h3>
                        <span className="bg-white/20 text-white text-[10px] font-bold px-2 py-0.5 rounded-full backdrop-blur-sm flex-shrink-0">
                          {columnProjects.length}
                        </span>
                      </div>
                    </div>

                    {/* Column body */}
                    <div className={`flex-1 ${color.bg} ${color.border} border border-t-0 rounded-b-xl p-2 space-y-2 overflow-y-auto transition-all duration-200 ${dragOverStatusId === status.id ? 'ring-1 ring-blue-400 ring-inset bg-blue-50/50' : ''}`}>
                      {columnProjects.length === 0 ? (
                        <div className="flex flex-col items-center justify-center py-12 text-center">
                          <div className={`w-10 h-10 rounded-full ${color.bg} flex items-center justify-center mb-2`}>
                            <Folder className="w-5 h-5 text-slate-300" />
                          </div>
                          <p className="text-xs text-slate-400 font-medium">No projects</p>
                        </div>
                      ) : (
                        columnProjects.map((project, idx) => (
                          <div
                            key={project.id}
                            data-testid={`project-card-${project.id}`}
                            draggable
                            onDragStart={(e) => handleDragStart(e, project)}
                            onDragEnd={handleDragEnd}
                            className={`group relative bg-white/80 dark:bg-[#1E293B] backdrop-blur-sm rounded-xl border border-white/60 dark:border-slate-800 shadow-sm hover:shadow-md hover:bg-white dark:hover:bg-slate-800/90 transition-all duration-200 cursor-grab active:cursor-grabbing ${moveDropdownOpen === project.id ? 'z-30' : ''} ${draggedProjectId === project.id ? 'opacity-50 scale-95' : ''}`}
                          >
                            {/* Card body - clickable */}
                            <div
                              onClick={() => router.push(`/projects/${project.id}`)}
                              className="p-2.5"
                            >
                              <div className="flex items-start justify-between mb-2">
                                <span className="text-[10px] font-bold text-blue-600 dark:text-blue-400 bg-blue-50 dark:bg-blue-950/60 px-1.5 py-0.5 rounded truncate max-w-[110px]">
                                  {project.projectCode}
                                </span>
                                <div className="flex items-center gap-1">
                                  <div className="flex items-center text-[9px] font-medium text-slate-400 dark:text-slate-400 bg-slate-50 dark:bg-slate-900/80 px-1.5 py-0.5 rounded gap-1">
                                    <Map className="w-2.5 h-2.5" />
                                    {getTourCount(project)} Tours
                                  </div>
                                  <Can perform="delete-projects">
                                    <button
                                      type="button"
                                      onClick={(e) => handleDeleteProjectCard(e, project)}
                                      title={`Delete project ${project.projectCode}`}
                                      className="p-1 rounded text-slate-400 hover:text-rose-600 hover:bg-rose-50 dark:hover:bg-rose-950/40 transition-colors cursor-pointer"
                                    >
                                      <Trash2 className="w-3 h-3" />
                                    </button>
                                  </Can>
                                </div>
                              </div>

                              <div className="flex items-center gap-2 mb-2">
                                <div className="w-7 h-7 rounded-full bg-gradient-to-br from-blue-500 to-indigo-600 flex items-center justify-center text-white font-bold text-xs flex-shrink-0 shadow-sm">
                                  {project.projectCode.charAt(0)}
                                </div>
                                <div className="min-w-0 flex-1">
                                  <h4 className="font-bold text-xs text-slate-900 dark:text-slate-100 group-hover:text-blue-600 dark:group-hover:text-blue-400 transition-colors truncate">
                                    {project.projectCode}
                                  </h4>
                                  <p className="text-[10px] text-slate-500 dark:text-slate-400 truncate">
                                    Client: <span className="font-medium text-slate-700 dark:text-slate-300">{getClientName(project)}</span>
                                  </p>
                                  {project.description && (
                                    <p className="text-[9px] text-slate-400 dark:text-slate-500 truncate">{project.description}</p>
                                  )}
                                </div>
                              </div>

                              <div className="space-y-1 border-t border-slate-100 dark:border-slate-800 pt-2">
                                <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                  <CalendarDays className="w-3 h-3 text-slate-400" />
                                  <span>
                                    {formatDate(project.startDate)} → {formatDate(project.endDate)}
                                  </span>
                                </div>
                                <div className="flex items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                                  <DollarSign className="w-3 h-3 text-slate-400" />
                                  <span className="font-semibold text-emerald-600 dark:text-emerald-400">
                                    €{Number(project.approxBudget || 0).toLocaleString()}
                                  </span>
                                  <span className="text-slate-400 dark:text-slate-500">budget</span>
                                </div>
                              </div>
                            </div>

                            {/* Move action */}
                            <div className="relative border-t border-slate-100 dark:border-slate-800 px-2.5 py-1.5" ref={moveDropdownOpen === project.id ? moveRef : undefined}>
                              <button
                                type="button"
                                data-testid={`project-move-trigger-${project.id}`}
                                onClick={(e) => {
                                  e.stopPropagation();
                                  setMoveDropdownOpen(moveDropdownOpen === project.id ? null : project.id);
                                }}
                                className="flex items-center gap-1 text-[10px] font-medium text-slate-400 hover:text-blue-600 dark:hover:text-blue-400 transition-colors w-full cursor-pointer"
                              >
                                <ArrowRight className="w-2.5 h-2.5" />
                                Move to…
                                <ChevronDown className="w-2.5 h-2.5 ml-auto" />
                              </button>

                              {moveDropdownOpen === project.id && (
                                <div className={`absolute left-0 right-0 ${idx === 0 ? 'top-full mt-1' : 'bottom-full mb-1'} bg-white dark:bg-slate-900 rounded-lg shadow-xl border border-slate-200 dark:border-slate-800 z-40 py-1 mx-2`}>
                                  {statuses.filter(s => s.id !== project.projectStatusId).map(s => {
                                    const sc = getStatusColor(s.name);
                                    return (
                                      <button
                                        key={s.id}
                                        type="button"
                                        data-testid={`project-move-option-${project.id}-${s.id}`}
                                        onClick={(e) => {
                                          e.stopPropagation();
                                          handleMoveToStatus(project, s.id);
                                        }}
                                        className="w-full flex items-center gap-2 px-3 py-2 text-xs font-medium text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 transition-colors text-left cursor-pointer"
                                      >
                                        <span className={`w-2 h-2 rounded-full ${sc.dot}`} />
                                        {s.name}
                                      </button>
                                    );
                                  })}
                                </div>
                              )}
                            </div>
                          </div>
                        ))
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>

      {/* New Project Modal */}
      {isModalOpen && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-sm flex items-center justify-center z-50 p-4">
          <div className="bg-white dark:bg-[#1E293B] rounded-2xl w-full max-w-lg shadow-2xl overflow-hidden border border-slate-200 dark:border-slate-800">
            <div className="flex items-center justify-between px-6 py-3.5 border-b border-slate-100 dark:border-slate-800 bg-gradient-to-r from-blue-50 to-slate-50 dark:from-slate-900 dark:to-slate-900">
              <h2 className="text-base font-bold text-slate-800 dark:text-white">Create New Project</h2>
              <button onClick={() => setIsModalOpen(false)} className="p-1.5 text-slate-400 hover:text-slate-600 dark:hover:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800 rounded-full transition-colors">
                <X className="w-5 h-5" />
              </button>
            </div>

            <form onSubmit={handleCreateProject} className="p-6 space-y-5">
              <div>
                <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">Project Code</label>
                <input
                  required
                  type="text"
                  value={newProject.projectCode}
                  onChange={e => setNewProject({ ...newProject, projectCode: e.target.value })}
                  className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                  placeholder="e.g. PRJ-2025-001"
                />
              </div>

              <div>
                <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">Client</label>
                <select
                  required
                  value={newProject.clientId || ''}
                  onChange={e => setNewProject({ ...newProject, clientId: parseInt(e.target.value) })}
                  className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                >
                  <option value="" disabled>Select a client...</option>
                  {clients.map(c => (
                    <option key={c.id} value={c.id}>{c.name}{c.location ? ` — ${c.location}` : ''}</option>
                  ))}
                </select>
              </div>

              <div>
                <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">Description</label>
                <input
                  type="text"
                  value={newProject.description}
                  onChange={e => setNewProject({ ...newProject, description: e.target.value })}
                  className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                  placeholder="e.g. Summer group tour program"
                />
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">Start Date</label>
                  <input
                    required
                    type="date"
                    value={newProject.startDate}
                    onChange={e => setNewProject({ ...newProject, startDate: e.target.value })}
                    className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                  />
                </div>
                <div>
                  <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">End Date</label>
                  <input
                    required
                    type="date"
                    value={newProject.endDate}
                    onChange={e => setNewProject({ ...newProject, endDate: e.target.value })}
                    className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                  />
                </div>
              </div>

              <div>
                <label className="block text-sm font-medium text-slate-700 dark:text-slate-300 mb-1.5">Approximate Budget (€)</label>
                <NumericInput
                  required
                  allowDecimal
                  min={0}
                  value={newProject.approxBudget}
                  onValueChange={v => setNewProject({ ...newProject, approxBudget: v })}
                  className="w-full px-4 py-2.5 bg-slate-50 dark:bg-slate-900 border border-slate-200 dark:border-slate-700 text-slate-800 dark:text-slate-100 rounded-xl focus:bg-white dark:focus:bg-slate-800 focus:ring-2 focus:ring-blue-500 focus:border-transparent text-sm transition-all"
                  placeholder="e.g. 50000"
                />
              </div>

              <div className="pt-2 flex space-x-3">
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="flex-1 px-4 py-2.5 text-sm font-medium text-slate-700 dark:text-slate-300 bg-white dark:bg-slate-800 border border-slate-300 dark:border-slate-700 hover:bg-slate-50 dark:hover:bg-slate-700 rounded-xl transition-colors"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={saving}
                  className="flex-1 px-4 py-2.5 text-sm font-medium text-white bg-blue-600 hover:bg-blue-700 rounded-xl transition-colors shadow-sm disabled:opacity-60"
                >
                  {saving ? 'Creating...' : 'Create Project'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </>
  );
}

