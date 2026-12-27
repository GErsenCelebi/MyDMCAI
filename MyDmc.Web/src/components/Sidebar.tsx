"use client";

import React, { useState, useEffect } from 'react';
import Link from 'next/link';
import { usePathname, useRouter } from 'next/navigation';
import { LayoutDashboard, Database, ChevronLeft, ChevronRight, ChevronDown, Map, Settings, Layers, Folder, LayoutTemplate, LogOut, History, Users, TrendingUp, Sun, Moon, FileText, Menu, X, BarChart3, Landmark, Clock, FileSpreadsheet, Sparkles, CreditCard, ShieldCheck } from 'lucide-react';
import { useTheme } from '@/context/ThemeContext';
import { useAuth } from '@/context/AuthContext';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';
import { FEATURE_FLAGS, useFeatureFlag } from '@/context/FeatureFlagsContext';

export default function Sidebar() {
  const pathname = usePathname();
  const router = useRouter();
  const { theme, isDark, toggleTheme } = useTheme();
  const { user, logout } = useAuth();
  const { tenant } = useTenantBootstrap();
  const phase2TreasuryEnabled = useFeatureFlag(FEATURE_FLAGS.CashFlow_Phase2_TreasuryOpex);
  const [isCollapsed, setIsCollapsed] = useState(false);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [isMobileViewport, setIsMobileViewport] = useState(false);
  const [isDashboardOpen, setIsDashboardOpen] = useState(true);
  const [isProjectsOpen, setIsProjectsOpen] = useState(true);

  useEffect(() => {
    setMobileOpen(false);
  }, [pathname]);

  useEffect(() => {
    if (typeof window === 'undefined' || !window.matchMedia) return;
    const mq = window.matchMedia('(max-width: 767px)');
    const sync = () => setIsMobileViewport(mq.matches);
    sync();
    mq.addEventListener('change', sync);
    return () => mq.removeEventListener('change', sync);
  }, []);

  const handleLogout = () => {
    logout();
  };

  const isDashboardActive = pathname === '/dashboard' || pathname?.startsWith('/dashboard');
  const isExecutiveActive = pathname === '/dashboard/executive';
  const isOverviewActive = pathname === '/dashboard';
  const isDarkMode = isDark;

  const isProjectsActive = pathname?.startsWith('/projects') || pathname?.startsWith('/tours');
  const isToursActive = pathname?.startsWith('/tours');
  const isSuperAdmin = user?.role?.toLowerCase() === 'superadmin';
  const isAdmin = user?.role === 'Administrator' || isSuperAdmin;
  const hasAdminMenuItems = isSuperAdmin || isAdmin || user?.role !== 'Guide';
  const isUserAccountsActive = pathname === '/settings' || pathname === '/settings/';
  const isPlatformContext = Boolean(user?.isPlatformLogin) || Boolean(pathname?.startsWith('/platform'));
  const sidebarLogoSrc = isPlatformContext
    ? (isCollapsed
        ? '/dmsagent-ai-icon-badge.png'
        : (isDarkMode ? '/dmsagent-ai-horizontal-dark.png' : '/dmsagent-ai-horizontal-light.png'))
    : (tenant.branding.logoUrl || '/dmsagent-ai-icon-badge.png');
  const sidebarLogoAlt = isPlatformContext
    ? 'DMSAgent.AI Platform'
    : (tenant.branding.brandName || tenant.displayName || 'Workspace Logo');

  const bottomItems = [
    { name: 'Master Data', href: '/master-data', icon: Database },
  ];

  return (
    <>
      {/* Mobile Off-Canvas Drawer Trigger (< 768px) — frees 100% screen width on phones */}
      {!mobileOpen && (
        <button
          type="button"
          data-testid="mobile-sidebar-toggle"
          aria-label="Open Navigation Menu"
          onClick={() => setMobileOpen(true)}
          className={`md:hidden print:hidden fixed bottom-[72px] left-3 z-20 p-2.5 rounded-2xl border shadow-lg backdrop-blur-xs transition-all active:scale-95 ${
            isDarkMode
              ? 'bg-slate-900/90 border-slate-700 text-slate-200 hover:text-white'
              : 'bg-white/95 border-slate-300 text-slate-700 hover:text-slate-900'
          }`}
        >
          <Menu className="w-5 h-5" />
        </button>
      )}

      {/* Mobile Drawer Backdrop */}
      {mobileOpen && (
        <div
          onClick={() => setMobileOpen(false)}
          className="md:hidden fixed inset-0 bg-slate-950/60 backdrop-blur-xs z-[55]"
        />
      )}

      <aside
        className={`print:hidden ${isDarkMode ? 'bg-[#0B0F19] border-r border-slate-800' : 'bg-white border-r border-slate-200'} flex flex-col shrink-0 shadow-sm transition-all duration-300 ease-in-out fixed inset-y-0 left-0 z-[60] md:static md:z-50 md:translate-x-0 ${
          mobileOpen ? 'translate-x-0' : '-translate-x-full'
        } ${isCollapsed ? 'md:w-16 w-60' : 'w-60 md:w-52'}`}
      >
        {/* Mobile Drawer Close Button */}
        <button
          type="button"
          aria-label="Close Navigation Menu"
          onClick={() => setMobileOpen(false)}
          className={`md:hidden absolute top-3.5 right-3 p-1.5 rounded-lg border ${
            isDarkMode
              ? 'bg-slate-800 border-slate-700 text-slate-300 hover:text-white'
              : 'bg-slate-100 border-slate-200 text-slate-600 hover:text-slate-900'
          }`}
        >
          <X className="w-4 h-4" />
        </button>

        {/* Desktop Collapse Toggle */}
        <button 
          suppressHydrationWarning
          onClick={() => setIsCollapsed(!isCollapsed)}
          className={`hidden md:flex absolute -right-3.5 top-5 ${isDarkMode ? 'bg-[#0F172A] border-slate-700 text-slate-400 hover:text-cyan-400 hover:bg-slate-800' : 'bg-white border-slate-200 text-slate-400 hover:text-blue-600 hover:bg-slate-50'} border rounded-full p-1 shadow-sm z-50 transition-colors`}
        >
          {isCollapsed ? <ChevronRight className="w-4 h-4" /> : <ChevronLeft className="w-4 h-4" />}
        </button>

      <div
        data-testid={!isMobileViewport ? 'workspace-topbar' : undefined}
        className={`h-12 sm:h-14 flex items-center ${isDarkMode ? 'border-b border-slate-800/90' : 'border-b border-slate-200'} shrink-0 ${isCollapsed ? 'justify-center px-0' : 'px-3 justify-between gap-2'}`}
      >
        <div className="flex items-center min-w-0">
          <img
            src={sidebarLogoSrc}
            alt={sidebarLogoAlt}
            data-testid={!isMobileViewport ? 'topbar-tenant-logo' : undefined}
            onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
            className={isCollapsed ? 'w-8 h-8 object-contain rounded' : 'h-8 max-w-[140px] object-contain rounded'}
          />
        </div>
        {!isCollapsed && (
          <button
            type="button"
            onClick={toggleTheme}
            title={isDarkMode ? "Switch to Light Theme" : "Switch to Dark Theme"}
            className={`p-1.5 rounded-lg border transition-colors cursor-pointer shrink-0 ${
              isDarkMode 
                ? 'bg-slate-800/80 border-slate-700 text-cyan-400 hover:bg-slate-700 hover:text-cyan-300' 
                : 'bg-slate-100 border-slate-200 text-slate-600 hover:bg-slate-200 hover:text-slate-900'
            }`}
          >
            {isDarkMode ? <Moon className="w-4 h-4 text-cyan-400" /> : <Sun className="w-4 h-4 text-amber-500" />}
          </button>
        )}
      </div>

      {/* Logged in User Profile & Logout (Above Dashboard) */}
      {user && (
        <div className={`${isDarkMode ? 'border-b border-slate-800/80' : 'border-b border-slate-200/80'} py-2.5 ${isCollapsed ? 'px-2' : 'px-3'}`}>
          {!isCollapsed ? (
            <div className={`flex items-center justify-between px-2 py-1.5 ${isDarkMode ? 'bg-[#111827] hover:bg-slate-800/80 border-slate-800' : 'bg-slate-50 hover:bg-slate-100/70 border-slate-200/60'} rounded-xl border transition-colors`}>
              <div className="flex items-center space-x-2 truncate">
                <div className={`w-7 h-7 rounded-lg ${isDarkMode ? 'bg-gradient-to-tr from-cyan-600 to-blue-600' : 'bg-blue-600'} text-white font-bold text-xs flex items-center justify-center shrink-0 shadow-xs`}>
                  {user.name.charAt(0)}
                </div>
                <div className="truncate">
                  <div className={`text-xs font-semibold ${isDarkMode ? 'text-slate-200' : 'text-slate-800'} truncate flex items-center gap-1.5`}>
                    <span>{user.name}</span>
                  </div>
                  <div className={`flex items-center gap-1 text-[10px] ${isDarkMode ? 'text-slate-400' : 'text-slate-500'} truncate`}>
                    <span className={`px-1.5 py-0.2 rounded text-[9px] font-bold uppercase tracking-wider ${
                      isDarkMode 
                        ? (user.role === 'Administrator' ? 'bg-purple-950 text-purple-300 border border-purple-800' :
                           user.role === 'TourAdmin' ? 'bg-emerald-950 text-emerald-300 border border-emerald-800' :
                           user.role === 'Guide' ? 'bg-amber-950 text-amber-300 border border-amber-800' :
                           'bg-cyan-950 text-cyan-300 border border-cyan-800')
                        : (user.role === 'Administrator' ? 'bg-purple-100 text-purple-700' :
                           user.role === 'TourAdmin' ? 'bg-emerald-100 text-emerald-700' :
                           user.role === 'Guide' ? 'bg-amber-100 text-amber-800' :
                           'bg-blue-100 text-blue-700')
                    }`}>
                      {user.role || 'User'}
                    </span>
                  </div>
                </div>
              </div>
              <button
                onClick={handleLogout}
                title="Log out"
                className={`p-1 ${isDarkMode ? 'text-slate-400 hover:text-rose-400 hover:bg-rose-950/40' : 'text-slate-400 hover:text-rose-600 hover:bg-rose-50'} rounded-lg transition-colors ml-1 shrink-0`}
              >
                <LogOut className="w-4 h-4" />
              </button>
            </div>
          ) : (
            <button
              onClick={handleLogout}
              title={`Logged in as ${user.name}. Click to Log out`}
              className={`w-full flex items-center justify-center p-2 ${isDarkMode ? 'text-slate-400 hover:text-rose-400 hover:bg-slate-800' : 'text-slate-400 hover:text-rose-600 hover:bg-rose-50'} rounded-lg transition-colors`}
            >
              <LogOut className="w-4 h-4" />
            </button>
          )}
        </div>
      )}
      
      <nav
        data-testid="sidebar-scroll-nav"
        className={`flex-1 min-h-0 py-3 space-y-1 overflow-y-auto overflow-x-hidden sidebar-scroll ${isCollapsed ? 'px-2.5' : 'px-3'}`}
      >
        {!isCollapsed && (
          <div
            data-testid="sidebar-section-user"
            className={`px-2.5 pb-1 text-[10px] font-bold uppercase tracking-widest ${
              isDarkMode ? 'text-slate-400' : 'text-slate-500'
            }`}
          >
            User Menu
          </div>
        )}
        {/* Dashboard with sub-menu (hidden for Guides) */}
        {user?.role !== 'Guide' && (
        <div>
          {isCollapsed ? (
            <Link
              href="/dashboard"
              prefetch={false}
              title="Dashboard"
              className={`flex items-center justify-center py-2 rounded-lg font-medium text-sm transition-colors ${
                isDashboardActive
                  ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/40' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                  : (isDarkMode ? 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200' : 'text-slate-600 hover:bg-slate-50')
              }`}
            >
              <LayoutDashboard className={`w-4 h-4 ${isDashboardActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
            </Link>
          ) : (
            <>
              <button
                suppressHydrationWarning
                onClick={() => setIsDashboardOpen(!isDashboardOpen)}
                className={`w-full flex items-center py-2 px-3 rounded-lg font-medium text-sm transition-colors ${
                  isDashboardActive
                    ? (isDarkMode ? 'bg-cyan-500/15 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <LayoutDashboard className={`w-4 h-4 mr-2.5 ${isDashboardActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
                <span className="whitespace-nowrap overflow-hidden flex-1 text-left">Dashboard</span>
                <ChevronDown className={`w-3.5 h-3.5 transition-transform duration-200 ${isDashboardActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-400') : 'text-slate-400'} ${isDashboardOpen ? 'rotate-0' : '-rotate-90'}`} />
              </button>

              {/* Dashboard Sub-items */}
              <div className={`overflow-hidden transition-all duration-200 ease-in-out ${isDashboardOpen ? 'max-h-40 opacity-100' : 'max-h-0 opacity-0'}`}>
                <Link
                  href="/dashboard"
                  prefetch={false}
                  className={`flex items-center py-1.5 pl-10 pr-3 rounded-lg text-xs font-medium transition-colors mt-0.5 ${
                    isOverviewActive
                      ? (isDarkMode ? 'text-cyan-400 bg-cyan-950/40 font-bold border-l-2 border-cyan-400' : 'text-blue-700 bg-blue-50/60 font-semibold')
                      : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/40' : 'text-slate-500 hover:text-slate-700 hover:bg-slate-50')
                  }`}
                >
                  <LayoutTemplate className={`w-3.5 h-3.5 mr-2 ${isOverviewActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-500') : 'text-slate-400'}`} />
                  Overview
                </Link>
                <Link
                  href="/dashboard/executive"
                  prefetch={false}
                  className={`flex items-center py-1.5 pl-10 pr-3 rounded-lg text-xs font-medium transition-colors mt-0.5 ${
                    isExecutiveActive
                      ? (isDarkMode ? 'text-cyan-400 bg-cyan-950/40 font-bold border-l-2 border-cyan-400' : 'text-blue-700 bg-blue-50/60 font-semibold')
                      : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/40' : 'text-slate-500 hover:text-slate-700 hover:bg-slate-50')
                  }`}
                >
                  <TrendingUp className={`w-3.5 h-3.5 mr-2 ${isExecutiveActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-500') : 'text-slate-400'}`} />
                  Executive KPI Cockpit
                </Link>
              </div>
            </>
          )}
        </div>
        )}

        {/* If user is Guide, show only My Tours; otherwise show Projects accordion */}
        {user?.role === 'Guide' ? (
          <div>
            <Link
              href="/tours"
              prefetch={false}
              title={isCollapsed ? "My Tours" : undefined}
              className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                isToursActive
                  ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/40 font-bold' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100 font-bold')
                  : (isDarkMode ? 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200' : 'text-slate-600 hover:bg-slate-50')
              }`}
            >
              <FileText className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${isToursActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
              {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">My Tours</span>}
            </Link>
          </div>
        ) : (
        /* Projects with sub-menu */
        <div>
          {isCollapsed ? (
            <Link
              href="/projects"
              prefetch={false}
              title="Projection"
              className={`flex items-center justify-center py-2 rounded-lg font-medium text-sm transition-colors ${
                isProjectsActive
                  ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/40' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                  : (isDarkMode ? 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200' : 'text-slate-600 hover:bg-slate-50')
              }`}
            >
              <Folder className={`w-4 h-4 ${isProjectsActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
            </Link>
          ) : (
            <>
              <button
                suppressHydrationWarning
                onClick={() => setIsProjectsOpen(!isProjectsOpen)}
                className={`w-full flex items-center py-2 px-3 rounded-lg font-medium text-sm transition-colors ${
                  isProjectsActive
                    ? (isDarkMode ? 'bg-cyan-500/15 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:bg-slate-800/60 hover:text-slate-200' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <Folder className={`w-4 h-4 mr-2.5 ${isProjectsActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
                <span className="whitespace-nowrap overflow-hidden flex-1 text-left">Projection</span>
                <ChevronDown className={`w-3.5 h-3.5 transition-transform duration-200 ${isProjectsActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-400') : 'text-slate-400'} ${isProjectsOpen ? 'rotate-0' : '-rotate-90'}`} />
              </button>

              {/* Sub-items */}
              <div className={`overflow-hidden transition-all duration-200 ease-in-out ${isProjectsOpen ? 'max-h-40 opacity-100' : 'max-h-0 opacity-0'}`}>
                <Link
                  href="/projects"
                  prefetch={false}
                  className={`flex items-center py-1.5 pl-10 pr-3 rounded-lg text-xs font-medium transition-colors mt-0.5 ${
                    pathname === '/projects' || (pathname?.startsWith('/projects/') && !pathname?.startsWith('/tours'))
                      ? (isDarkMode ? 'text-cyan-400 bg-cyan-950/40 font-bold' : 'text-blue-700 bg-blue-50/60')
                      : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/40' : 'text-slate-500 hover:text-slate-700 hover:bg-slate-50')
                  }`}
                >
                  <Folder className={`w-3.5 h-3.5 mr-2 ${pathname === '/projects' || (pathname?.startsWith('/projects/') && !pathname?.startsWith('/tours')) ? (isDarkMode ? 'text-cyan-400' : 'text-blue-500') : 'text-slate-400'}`} />
                  Projects
                </Link>
                <Link
                  href="/tours"
                  prefetch={false}
                  className={`flex items-center py-1.5 pl-10 pr-3 rounded-lg text-xs font-medium transition-colors mt-0.5 ${
                    isToursActive
                      ? (isDarkMode ? 'text-cyan-400 bg-cyan-950/40 font-bold' : 'text-blue-700 bg-blue-50/60')
                      : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/40' : 'text-slate-500 hover:text-slate-700 hover:bg-slate-50')
                  }`}
                >
                  <FileText className={`w-3.5 h-3.5 mr-2 ${isToursActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-500') : 'text-slate-400'}`} />
                  Tours
                </Link>
                <Link
                  href="/tour-calendar"
                  prefetch={false}
                  className={`flex items-center py-1.5 pl-10 pr-3 rounded-lg text-xs font-medium transition-colors mt-0.5 ${
                    pathname?.startsWith('/tour-calendar')
                      ? (isDarkMode ? 'text-cyan-400 bg-cyan-950/40 font-bold' : 'text-blue-700 bg-blue-50/60')
                      : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/40' : 'text-slate-500 hover:text-slate-700 hover:bg-slate-50')
                  }`}
                >
                  <Map className={`w-3.5 h-3.5 mr-2 ${pathname?.startsWith('/tour-calendar') ? (isDarkMode ? 'text-cyan-400' : 'text-blue-500') : 'text-slate-400'}`} />
                  Tour Calendar
                </Link>
              </div>
            </>
          )}
        </div>
        )}

        {/* Finance & Treasury Workspace (Sprint 10 #145: Administrator, Accountant, Manager) */}
        {phase2TreasuryEnabled && (user?.role === 'Administrator' || user?.role === 'Accountant' || user?.role === 'Manager') && (
          <Link
            href="/finance"
            prefetch={false}
            data-testid="sidebar-finance-link"
            title={isCollapsed ? 'Finance & Treasury' : undefined}
            className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
              pathname?.startsWith('/finance')
                ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30 font-bold' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100 font-bold')
                : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
            }`}
          >
            <Landmark className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${pathname?.startsWith('/finance') ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
            {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Finance &amp; Treasury</span>}
          </Link>
        )}

        {/* Reports Module (Administrator, Manager & Accountant) */}
        {(user?.role === 'Administrator' || user?.role === 'Manager' || user?.role === 'Accountant') && (
          <Link
            href="/reports"
            prefetch={false}
            data-testid="sidebar-reports-link"
            title={isCollapsed ? 'Reports' : undefined}
            className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
              pathname?.startsWith('/reports')
                ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30 font-bold' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100 font-bold')
                : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
            }`}
          >
            <BarChart3 className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${pathname?.startsWith('/reports') ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
            {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Reports</span>}
          </Link>
        )}

        {/* My Dashboard (Personal Task Inbox — User Menu section) */}
        <Link
          href="/my-dashboard"
          prefetch={false}
          title={isCollapsed ? 'My Dashboard' : undefined}
          className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
            pathname?.startsWith('/my-dashboard')
              ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30 font-bold' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100 font-bold')
              : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
          }`}
        >
          <Clock className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${pathname?.startsWith('/my-dashboard') ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
          {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">My Dashboard</span>}
        </Link>

        {/* Master Data (hidden for Guides) */}
        {user?.role !== 'Guide' && bottomItems.map((item) => {
          const Icon = item.icon;
          const isActive = pathname?.startsWith(item.href);
          return (
            <Link 
              key={item.name} 
              href={item.href}
              prefetch={false}
              title={isCollapsed ? item.name : undefined}
              className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                isActive 
                  ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100') 
                  : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
              }`}
            >
              <Icon className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${isActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
              {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">{item.name}</span>}
            </Link>
          );
        })}
        {hasAdminMenuItems && (
          <div className={`mt-3 pt-3 border-t-2 space-y-1 ${isDarkMode ? 'border-slate-700/80' : 'border-slate-200'}`}>
            {!isCollapsed ? (
              <div
                data-testid="sidebar-section-admin"
                className={`mb-1.5 px-2.5 py-1 rounded-lg flex items-center gap-1.5 text-[10px] font-bold uppercase tracking-widest ${
                  isSuperAdmin
                    ? (isDarkMode ? 'bg-rose-500/10 text-rose-300 border border-rose-500/25' : 'bg-rose-50 text-rose-700 border border-rose-200')
                    : (isDarkMode ? 'bg-slate-800/80 text-cyan-300 border border-slate-700/80' : 'bg-slate-100 text-slate-700 border border-slate-200')
                }`}
              >
                <ShieldCheck className="w-3.5 h-3.5 shrink-0" />
                <span>{isSuperAdmin ? 'Admin & SuperAdmin' : 'Administration'}</span>
              </div>
            ) : (
              <div
                data-testid="sidebar-section-admin"
                className={`my-2 border-t-2 ${isDarkMode ? 'border-slate-700/80' : 'border-slate-200'}`}
              />
            )}

            {isSuperAdmin && (
              <Link
                href="/platform/tenants"
                prefetch={false}
                title={isCollapsed ? 'Platform Tenants' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/platform/tenants')
                    ? (isDarkMode ? 'bg-rose-500/20 text-rose-300 shadow-sm border border-rose-500/30' : 'bg-rose-50 text-rose-700 shadow-sm border border-rose-100')
                    : (isDarkMode ? 'text-rose-300/90 hover:text-white hover:bg-slate-800/60' : 'text-rose-600 hover:bg-rose-50')
                }`}
              >
                <Layers className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Platform Tenants</span>}
              </Link>
            )}

            {isSuperAdmin && (
              <Link
                href="/platform/feature-matrix"
                prefetch={false}
                title={isCollapsed ? 'Feature Matrix' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/platform/feature-matrix')
                    ? (isDarkMode ? 'bg-indigo-500/20 text-indigo-300 shadow-sm border border-indigo-500/30' : 'bg-indigo-50 text-indigo-700 shadow-sm border border-indigo-100')
                    : (isDarkMode ? 'text-indigo-300/90 hover:text-white hover:bg-slate-800/60' : 'text-indigo-600 hover:bg-indigo-50')
                }`}
              >
                <BarChart3 className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Feature Matrix</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/tour-tasks"
                prefetch={false}
                title={isCollapsed ? 'Tour Tasks Studio' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/tour-tasks')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <FileSpreadsheet className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Tour Tasks Studio</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/workflows"
                prefetch={false}
                title={isCollapsed ? 'Workflow Studio' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/workflows')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <Settings className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Workflow Studio</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/ai-workspace"
                prefetch={false}
                title={isCollapsed ? 'AI Workspace' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/ai-workspace')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <Sparkles className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">AI Workspace</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/billing"
                prefetch={false}
                title={isCollapsed ? 'Billing & Export' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/billing')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <CreditCard className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Billing &amp; Export</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/plan-and-permissions"
                prefetch={false}
                title={isCollapsed ? 'Plan & RBAC' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/plan-and-permissions')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <TrendingUp className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Plan &amp; RBAC</span>}
              </Link>
            )}

            {isAdmin && (
              <Link
                href="/settings/organization"
                prefetch={false}
                title={isCollapsed ? 'Organization' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  pathname?.startsWith('/settings/organization')
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <Settings className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">Organization</span>}
              </Link>
            )}

            {user?.role !== 'Guide' && (
              <Link
                href="/settings"
                prefetch={false}
                title={isCollapsed ? 'User Accounts' : undefined}
                className={`flex items-center py-2 rounded-lg font-medium text-sm transition-colors ${isCollapsed ? 'justify-center px-0' : 'px-3'} ${
                  isUserAccountsActive
                    ? (isDarkMode ? 'bg-cyan-500/20 text-cyan-400 shadow-sm border border-cyan-500/30' : 'bg-blue-50 text-blue-700 shadow-sm border border-blue-100')
                    : (isDarkMode ? 'text-slate-400 hover:text-slate-200 hover:bg-slate-800/60' : 'text-slate-600 hover:bg-slate-50')
                }`}
              >
                <Users className={`w-4 h-4 ${isCollapsed ? 'mr-0' : 'mr-2.5'} ${isUserAccountsActive ? (isDarkMode ? 'text-cyan-400' : 'text-blue-600') : 'text-slate-400'}`} />
                {!isCollapsed && <span className="whitespace-nowrap overflow-hidden">User Accounts</span>}
              </Link>
            )}
          </div>
        )}
      </nav>

      <div className={`p-2.5 ${isDarkMode ? 'border-t border-slate-800' : 'border-t border-slate-200'} shrink-0 overflow-x-hidden ${isCollapsed ? 'px-2' : 'px-3'}`}>
        <button
          type="button"
          onClick={toggleTheme}
          title={isDarkMode ? "Switch to Light Theme" : "Switch to Dark Theme"}
          className={`w-full flex items-center py-2 rounded-lg font-medium text-xs transition-colors cursor-pointer ${
            isCollapsed ? 'justify-center px-0' : 'px-2.5 justify-between'
          } ${
            isDarkMode 
              ? 'bg-slate-900/80 hover:bg-slate-800 text-slate-200 border border-slate-800' 
              : 'bg-slate-100 hover:bg-slate-200/70 text-slate-700 border border-slate-200'
          }`}
        >
          <div className="flex items-center gap-2">
            {isDarkMode ? <Moon className="w-4 h-4 text-cyan-400 shrink-0" /> : <Sun className="w-4 h-4 text-amber-500 shrink-0" />}
            {!isCollapsed && <span className="font-semibold">{isDarkMode ? 'Dark Theme' : 'Light Theme'}</span>}
          </div>
          {!isCollapsed && (
            <div className={`w-7 h-4 rounded-full p-0.5 ${isDarkMode ? 'bg-cyan-500' : 'bg-slate-300'} flex items-center ${isDarkMode ? 'justify-end' : 'justify-start'} transition-colors shadow-2xs`}>
              <div className="w-3 h-3 rounded-full bg-white shadow-xs transition-transform" />
            </div>
          )}
        </button>
      </div>
    </aside>
    </>
  );
}

