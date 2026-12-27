"use client";

import React, { createContext, useContext, useEffect, useState, ReactNode } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { extractLoginSlug, getSelectedTenantSlug, isLoginPath } from '@/lib/auth';

export interface TenantBrandingConfig {
  appTitle: string;
  brandName: string;
  smartAgentName: string;
  subtitle: string;
  logoUrl: string;
  primaryColor: string;
  accentColor: string;
  sidebarBg: string;
  isUnoClassic: boolean;
}

const TRAILING_SUFFIX_RE = /(?:[\s,\-·]+)(?:dmc|czechia|travel|tours|tour|international|group|s\.r\.o\.?|ltd\.?|llc|inc\.?|gmbh|co\.?|corp\.?)$/i;

export function deriveSmartAgentName(displayName?: string | null): string {
  const raw = (displayName || '').trim();
  if (!raw) return 'Workspace Smart Agent';
  let cleaned = raw.replace(/[\s,\-·]+$/, '');
  for (let i = 0; i < 6; i++) {
    const next = cleaned.replace(TRAILING_SUFFIX_RE, '').replace(/[\s,\-·]+$/, '');
    if (next === cleaned) break;
    cleaned = next;
  }
  cleaned = cleaned.replace(/[\s,\-·.]+$/, '');
  return `${cleaned || raw} Smart Agent`;
}

export interface TenantNavItem {
  key: string;
  label: string;
  href: string;
}

export interface TenantBootstrapConfig {
  tenantId: number;
  slug: string;
  displayName: string;
  legalName: string;
  planTier: string;
  isPrimaryDefault: boolean;
  isUnoClassic: boolean;
  isControlPlane: boolean;
  resolutionSource: string;
  defaultCurrency: string;
  defaultTimezone: string;
  defaultLocale: string;
  presetVersion: number;
  branding: TenantBrandingConfig;
  navigation?: TenantNavItem[];
  featureFlags: Record<string, boolean>;
  effectiveCapabilities: Record<string, boolean>;
  quotas?: {
    planTier: string;
    usersCurrent: number;
    usersLimit: number;
    activeToursCurrent: number;
    activeToursLimit: number;
    storageGbLimit: number;
    monthlyAiTokensLimit: number;
  };
}

export const MYDMC_PLATFORM_FALLBACK: TenantBootstrapConfig = {
  tenantId: 1,
  slug: '',
  displayName: 'MyDMC.ai',
  legalName: '',
  planTier: 'Enterprise',
  isPrimaryDefault: false,
  isUnoClassic: false,
  isControlPlane: false,
  resolutionSource: 'FallbackDefault',
  defaultCurrency: 'EUR',
  defaultTimezone: 'Europe/Prague',
  defaultLocale: 'en',
  presetVersion: 1,
  branding: {
    appTitle: 'Workspace',
    brandName: 'Workspace',
    smartAgentName: 'Workspace Smart Agent',
    subtitle: 'Destination Management Platform',
    logoUrl: '/dmsagent-ai-icon-badge.png',
    primaryColor: '#2563eb',
    accentColor: '#0ea5e9',
    sidebarBg: '#0f172a',
    isUnoClassic: false
  },
  featureFlags: {},
  effectiveCapabilities: {}
};

interface TenantBootstrapContextValue {
  tenant: TenantBootstrapConfig;
  isBootstrapped: boolean;
  refreshTenantBootstrap: (slugOverride?: string) => Promise<void>;
}

const TenantBootstrapContext = createContext<TenantBootstrapContextValue>({
  tenant: MYDMC_PLATFORM_FALLBACK,
  isBootstrapped: false,
  refreshTenantBootstrap: async () => {}
});

function applyTenantThemeTokens(config: TenantBootstrapConfig) {
  if (typeof document === 'undefined') return;
  const root = document.documentElement;
  const b = config.branding || MYDMC_PLATFORM_FALLBACK.branding;
  root.style.setProperty('--tenant-primary', b.primaryColor || '#2563eb');
  root.style.setProperty('--tenant-accent', b.accentColor || '#0ea5e9');
  root.style.setProperty('--tenant-sidebar-bg', b.sidebarBg || '#0f172a');
  root.dataset.tenantSlug = config.slug || '';
  root.dataset.tenantId = String(config.tenantId || 1);

  if (typeof window === 'undefined' || !isLoginPath(window.location.pathname)) {
    document.title = b.appTitle || b.brandName || config.displayName || 'Workspace';
  }
}

export function TenantBootstrapProvider({ children }: { children: ReactNode }) {
  const [tenant, setTenant] = useState<TenantBootstrapConfig>(MYDMC_PLATFORM_FALLBACK);
  const [isBootstrapped, setIsBootstrapped] = useState<boolean>(false);

  const loadBootstrap = async (slugOverride?: string) => {
    try {
      const slug = (slugOverride ?? getSelectedTenantSlug() ?? '').trim().toLowerCase();
      const headers: Record<string, string> = {};
      if (slug) {
        headers['X-Tenant-Slug'] = slug;
      }
      const res = await fetch(`${getApiUrl()}/tenant/bootstrap`, {
        method: 'GET',
        headers,
        cache: 'no-store'
      });
      if (!res.ok) {
        applyTenantThemeTokens(MYDMC_PLATFORM_FALLBACK);
        return;
      }
      const data = await res.json();
      const brandingRaw = data.branding || {};
      const isUnoClassic = Boolean(data.isUnoClassic ?? data.isPrimaryDefault ?? false);
      const displayName = data.displayName || 'Workspace';
      const smartAgentName = brandingRaw.smartAgentName || deriveSmartAgentName(brandingRaw.brandName || displayName);
      const merged: TenantBootstrapConfig = {
        ...MYDMC_PLATFORM_FALLBACK,
        ...data,
        displayName,
        isUnoClassic,
        branding: {
          appTitle: brandingRaw.appTitle || displayName,
          brandName: brandingRaw.brandName || displayName,
          smartAgentName,
          subtitle: brandingRaw.subtitle || MYDMC_PLATFORM_FALLBACK.branding.subtitle,
          logoUrl: brandingRaw.logoUrl || '/dmsagent-ai-icon-badge.png',
          primaryColor: brandingRaw.primaryColor || '#2563eb',
          accentColor: brandingRaw.accentColor || '#0ea5e9',
          sidebarBg: brandingRaw.sidebarBg || '#0f172a',
          isUnoClassic
        },
        featureFlags: data.featureFlags || {},
        effectiveCapabilities: data.effectiveCapabilities || {},
        quotas: data.quotas
      };
      setTenant(merged);
      applyTenantThemeTokens(merged);
    } catch {
      applyTenantThemeTokens(MYDMC_PLATFORM_FALLBACK);
    } finally {
      setIsBootstrapped(true);
    }
  };

  useEffect(() => {
    applyTenantThemeTokens(MYDMC_PLATFORM_FALLBACK);
    const parsed = typeof window !== 'undefined'
      ? extractLoginSlug(window.location.pathname)
      : { mode: 'legacy' as const, slug: null };

    if (parsed.mode === 'platform') {
      setIsBootstrapped(true);
    } else if (parsed.mode === 'tenant' && parsed.slug) {
      void loadBootstrap(parsed.slug);
    } else {
      void loadBootstrap();
    }

    const onAuthLogin = (e: Event) => {
      const detail = (e as CustomEvent<{ tenantSlug?: string; isPlatformLogin?: boolean }>).detail;
      if (detail?.tenantSlug) {
        void loadBootstrap(detail.tenantSlug);
      }
    };
    window.addEventListener('mydmc-auth-login', onAuthLogin);
    return () => {
      window.removeEventListener('mydmc-auth-login', onAuthLogin);
    };
  }, []);

  return (
    <TenantBootstrapContext.Provider value={{ tenant, isBootstrapped, refreshTenantBootstrap: loadBootstrap }}>
      {children}
    </TenantBootstrapContext.Provider>
  );
}

export function useTenantBootstrap() {
  return useContext(TenantBootstrapContext);
}
