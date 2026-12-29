"use client";

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { useAuth } from '@/context/AuthContext';
import { getApiUrl } from '@/lib/apiConfig';
import { extractLandingSlug, getSelectedTenantSlug, getLoginRedirectUrl, setSelectedTenantSlug } from '@/lib/auth';
import PublicWebsiteHomepage, { PublicLandingConfig } from '@/components/website/PublicWebsiteHomepage';

export default function Home() {
  const router = useRouter();
  const { user, isAuthenticated, isLoading } = useAuth();
  const [landingConfig, setLandingConfig] = useState<PublicLandingConfig | null>(null);
  const [checkedLanding, setCheckedLanding] = useState(false);

  useEffect(() => {
    let active = true;
    let slug: string | null = null;
    if (typeof window !== 'undefined') {
      const qsSlug = new URLSearchParams(window.location.search).get('slug')?.trim().toLowerCase() || null;
      const pathSlug = extractLandingSlug(window.location.pathname);
      slug = qsSlug || pathSlug || getSelectedTenantSlug();
      if ((qsSlug || pathSlug) && !isAuthenticated) {
        setSelectedTenantSlug(slug);
      }
    } else {
      slug = getSelectedTenantSlug();
    }
    const qs = slug ? `?slug=${encodeURIComponent(slug)}` : '';
    fetch(`${getApiUrl()}/public/landing-config${qs}`, { cache: 'no-store' })
      .then((res) => (res.ok ? res.json() : null))
      .then((data: PublicLandingConfig | null) => {
        if (!active) return;
        if (data && data.websiteLive) {
          setLandingConfig(data);
        }
      })
      .catch(() => {})
      .finally(() => {
        if (active) setCheckedLanding(true);
      });
    return () => { active = false; };
  }, [isAuthenticated]);

  useEffect(() => {
    if (isLoading || !checkedLanding) return;
    if (landingConfig?.websiteLive) return;

    if (isAuthenticated && user) {
      if (user.role === 'Guide') {
        router.replace('/tours');
      } else {
        router.replace('/dashboard');
      }
    } else {
      router.replace(getLoginRedirectUrl(getSelectedTenantSlug(), false));
    }
  }, [isLoading, checkedLanding, landingConfig, isAuthenticated, user, router]);

  if (checkedLanding && landingConfig?.websiteLive) {
    return <PublicWebsiteHomepage config={landingConfig} isAuthenticated={isAuthenticated} />;
  }

  return (
    <div className="min-h-screen bg-[#0B0F19] flex items-center justify-center">
      <div className="flex flex-col items-center gap-3">
        <div className="w-8 h-8 border-4 border-blue-500 border-t-transparent rounded-full animate-spin"></div>
        <p className="text-slate-400 text-xs font-medium animate-pulse">Initializing DMSAgent.AI...</p>
      </div>
    </div>
  );
}
