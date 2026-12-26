"use client";

import React, { useEffect } from 'react';
import { usePathname, useRouter } from 'next/navigation';
import Sidebar from '@/components/Sidebar';
import AIChatDrawer from '@/components/AIChatDrawer';
import ActivityTracker from '@/components/ActivityTracker';
import SuperAdminImpersonationBanner from '@/components/SuperAdminImpersonationBanner';
import { useTheme } from '@/context/ThemeContext';
import { useAuth } from '@/context/AuthContext';

export default function AppLayout({ children }: { children: React.ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const { isDark } = useTheme();
  const { user, isAuthenticated, isLoading } = useAuth();

  const isLoginPage = pathname === '/login';
  const isGuideMobilePage = pathname?.startsWith('/guide');

  // Enforce Authentication & RBAC boundaries across all application routes
  useEffect(() => {
    if (isLoading) return;

    if (!isAuthenticated) {
      if (!isLoginPage) {
        const redirectUrl = pathname ? `/login?redirect=${encodeURIComponent(pathname)}` : '/login';
        router.replace(redirectUrl);
      }
      return;
    }

    // Authenticated user on /login -> redirect to home screen
    if (isLoginPage && user) {
      if (user.role === 'Guide') {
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

  // 5. Authenticated standard application view
  return (
    <div className={`flex h-[100dvh] w-full overflow-hidden ${isDark ? 'bg-[#0B0F19]' : 'bg-slate-50'} relative transition-colors duration-200`}>
      <ActivityTracker />
      <Sidebar />
      <main className="flex-1 min-w-0 overflow-x-hidden overflow-y-auto flex flex-col relative print:block print:h-auto print:overflow-visible print:bg-white">
        <SuperAdminImpersonationBanner />
        {children}
      </main>
      <AIChatDrawer />
    </div>
  );
}
