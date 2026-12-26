"use client";

import React, { useEffect } from 'react';
import { usePathname, useRouter } from 'next/navigation';
import Sidebar from '@/components/Sidebar';
import AIChatDrawer from '@/components/AIChatDrawer';
import ActivityTracker from '@/components/ActivityTracker';
import SuperAdminImpersonationBanner from '@/components/SuperAdminImpersonationBanner';
import { useTheme } from '@/context/ThemeContext';
import { useAuth } from '@/context/AuthContext';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';
import { getLoginRedirectUrl, getSelectedTenantSlug, isLoginPath } from '@/lib/auth';

export default function AppLayout({ children }: { children: React.ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const { isDark } = useTheme();
  const { user, isAuthenticated, isLoading } = useAuth();
  const { tenant } = useTenantBootstrap();

  const isLoginPage = isLoginPath(pathname);
  const isGuideMobilePage = pathname?.startsWith('/guide');

  // Enforce Authentication & RBAC boundaries across all application routes
  useEffect(() => {
    if (isLoading) return;

    if (!isAuthenticated) {
      if (!isLoginPage) {
        const baseLogin = getLoginRedirectUrl(getSelectedTenantSlug(), false);
        const redirectUrl = pathname ? `${baseLogin}?redirect=${encodeURIComponent(pathname)}` : baseLogin;
        router.replace(redirectUrl);
      }
      return;
    }

    // Authenticated user on login page -> redirect to home screen
    if (isLoginPage && user) {
      if (user.isPlatformLogin && user.role?.toLowerCase() === 'superadmin') {
        router.replace('/platform/tenants');
      } else if (user.role === 'Guide') {
        router.replace('/tours');
      } else {
        router.replace('/dashboard');
      }
      return;
    }

    // Role-based boundary enforcement: Guides can only access Tours and Guide mobile views
    if (user?.role === 'Guide') {
      const isTourDetail = pathname ? pathname.includes('/tours/') : false;
      const isToursList = pathname === '/tours' || pathname === '/tours/';
      const isGuideRoute = pathname ? pathname.startsWith('/guide') : false;

      if (!isToursList && !isTourDetail && !isGuideRoute) {
        router.replace('/tours');
      }
    }
  }, [pathname, isLoginPage, isAuthenticated, isLoading, user, router]);

  // 1. Session verification loading gate (prevents Flash of Unauthenticated Content - FOUC)
  if (isLoading) {
    return (
      <div className="flex h-[100dvh] w-full items-center justify-center bg-[#0B0F19]">
        <div className="flex flex-col items-center gap-3">
          <div className="w-10 h-10 border-4 border-blue-500 border-t-transparent rounded-full animate-spin"></div>
          <p className="text-slate-400 text-sm font-medium animate-pulse">Verifying authentication...</p>
        </div>
      </div>
    );
  }

  // 2. Unauthenticated access guard: Never render protected modules or child components
  if (!isAuthenticated && !isLoginPage) {
    return (
      <div className="flex h-[100dvh] w-full items-center justify-center bg-[#0B0F19]">
        <div className="flex flex-col items-center gap-3">
          <div className="w-8 h-8 border-4 border-amber-500 border-t-transparent rounded-full animate-spin"></div>
          <p className="text-amber-400 text-sm font-medium">Redirecting to login...</p>
        </div>
      </div>
    );
  }

  // 3. Login page view
  if (isLoginPage) {
    return <div className="w-full min-h-[100dvh] lg:h-screen overflow-y-auto lg:overflow-hidden bg-slate-950">{children}</div>;
  }

  // 4. Authenticated Guide mobile view
  if (isGuideMobilePage) {
    return (
      <div className="w-full min-h-[100dvh] bg-slate-950">
        <ActivityTracker />
        {children}
      </div>
    );
  }

  // 5. Authenticated standard application view (Logo-Only Top-Right Header for ALL tenants)
  return (
    <div className={`flex h-[100dvh] w-full overflow-hidden ${isDark ? 'bg-[#0B0F19]' : 'bg-slate-50'} relative transition-colors duration-200`}>
      <ActivityTracker />
      <Sidebar />
      <div className="flex-1 flex flex-col min-w-0 overflow-hidden">
        <header
          data-testid="workspace-topbar"
          className={`print:hidden h-12 sm:h-14 shrink-0 px-4 sm:px-6 flex items-center justify-end border-b ${
            isDark ? 'bg-[#0B0F19]/90 border-slate-800/80' : 'bg-white/95 border-slate-200/80'
          }`}
        >
          <img
            src={tenant.branding.logoUrl || '/mydmc-logo.svg'}
            alt={tenant.branding.brandName || tenant.displayName || 'Workspace Logo'}
            data-testid="topbar-tenant-logo"
            onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/mydmc-logo.svg'; }}
            className="h-8 max-w-[160px] object-contain"
          />
        </header>
        <main className="flex-1 min-w-0 overflow-x-hidden overflow-y-auto flex flex-col relative print:block print:h-auto print:overflow-visible print:bg-white">
          <SuperAdminImpersonationBanner />
          {children}
        </main>
      </div>
      <AIChatDrawer />
    </div>
  );
}
