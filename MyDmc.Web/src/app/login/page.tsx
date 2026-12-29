"use client";

import React, { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import Link from 'next/link';
import {
  Lock, Mail, Key, ShieldCheck, ArrowRight, Building2, AlertTriangle, Loader2, Globe, Eye, EyeOff, UserCheck, Copy, Check, Video
} from 'lucide-react';
import { useAuth } from '@/context/AuthContext';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';
import { getApiUrl } from '@/lib/apiConfig';
import {
  extractLoginSlug,
  getSelectedTenantSlug,
  setSelectedTenantSlug
} from '@/lib/auth';

interface TenantDirectoryItem {
  id: number;
  slug: string;
  displayName: string;
  logoUrl: string;
  primaryColor: string;
  isPrimaryDefault: boolean;
}

interface SlugBootstrapInfo {
  tenantId: number;
  slug: string;
  displayName: string;
  legalName?: string;
  status: string;
  isSuspended?: boolean;
  branding: {
    appTitle?: string;
    brandName?: string;
    smartAgentName?: string;
    subtitle?: string;
    logoUrl?: string;
    primaryColor?: string;
    accentColor?: string;
    sidebarBg?: string;
    landingVideos?: Array<{
      id: string;
      language: string;
      title: string;
      url: string;
    }>;
    visitorDemoLogin?: {
      enabled: boolean;
      email: string;
      password: string;
      role?: string;
      roleLabel?: string;
      restrictionsNote?: string;
    };
  };
}

export default function LoginPage() {
  const router = useRouter();
  const { user, isAuthenticated, login } = useAuth();
  const { refreshTenantBootstrap } = useTenantBootstrap();

  const [mode, setMode] = useState<'loading' | 'platform' | 'tenant' | 'legacy'>('loading');
  const [routeSlug, setRouteSlug] = useState<string | null>(null);
  const [orgInfo, setOrgInfo] = useState<SlugBootstrapInfo | null>(null);
  const [orgNotFound, setOrgNotFound] = useState(false);

  // Legacy dev directory fallback (only available in Development or for SuperAdmin)
  const [tenants, setTenants] = useState<TenantDirectoryItem[]>([]);
  const [selectedSlug, setSelectedSlug] = useState<string>('');
  const [directoryRestricted, setDirectoryRestricted] = useState(false);

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState('');
  const [sessionExpiredNotice, setSessionExpiredNotice] = useState(false);
  const [tenantMismatchNotice, setTenantMismatchNotice] = useState(false);
  const [loading, setLoading] = useState(false);
  const [copiedField, setCopiedField] = useState<string | null>(null);

  useEffect(() => {
    if (typeof window === 'undefined') return;
    const searchParams = new URLSearchParams(window.location.search);
    if (searchParams.get('expired') === '1') setSessionExpiredNotice(true);
    if (searchParams.get('tenantMismatch') === '1') setTenantMismatchNotice(true);

    const parsed = extractLoginSlug(window.location.pathname);
    setRouteSlug(parsed.slug);

    if (isAuthenticated && user) {
      const shouldAutoRedirect =
        parsed.mode === 'platform'
          ? Boolean(user.isPlatformLogin && user.role?.toLowerCase() === 'superadmin')
          : parsed.mode === 'tenant'
            ? Boolean(!user.isPlatformLogin && parsed.slug && (user.tenantSlug || '').toLowerCase() === parsed.slug)
            : true;

      if (shouldAutoRedirect) {
        const redirectParam = searchParams.get('redirect');
        if (redirectParam && redirectParam.startsWith('/') && !redirectParam.startsWith('//')) {
          router.replace(redirectParam);
        } else if (parsed.mode === 'platform' && user.role?.toLowerCase() === 'superadmin') {
          router.replace('/platform/tenants');
        } else if (user.role === 'Guide') {
          router.replace('/tours');
        } else {
          router.replace('/dashboard');
        }
        return;
      }
    }

    if (parsed.mode === 'platform') {
      document.title = 'Platform Control Plane — Sign In';
      setMode('platform');
      return;
    }

    if (parsed.mode === 'tenant' && parsed.slug) {
      let active = true;
      (async () => {
        try {
          const res = await fetch(`${getApiUrl()}/tenant/bootstrap/by-slug/${encodeURIComponent(parsed.slug!)}`, {
            cache: 'no-store'
          });
          if (!active) return;
          if (res.status === 404 || !res.ok) {
            setOrgNotFound(true);
            document.title = 'Organization Not Found';
            setMode('tenant');
            return;
          }
          const data: SlugBootstrapInfo = await res.json();
          setOrgInfo(data);
          if (!isAuthenticated) {
            setSelectedTenantSlug(data.slug);
          }
          const vDemo = data.branding?.visitorDemoLogin;
          if (searchParams.get('visitor') === '1' && vDemo?.enabled && vDemo.email && vDemo.password) {
            setEmail(vDemo.email);
            setPassword(vDemo.password);
          }
          document.title = `Sign In — ${data.displayName}`;
          setMode('tenant');
        } catch {
          if (active) {
            setOrgNotFound(true);
            setMode('tenant');
          }
        }
      })();
      return () => { active = false; };
    }

    // Legacy /login route
    document.title = 'Sign In — MyDMC.ai';
    setMode('legacy');
    let active = true;
    (async () => {
      try {
        const res = await fetch(`${getApiUrl()}/tenant/directory`, { cache: 'no-store' });
        if (!active) return;
        if (res.status === 403) {
          setDirectoryRestricted(true);
          return;
        }
        if (!res.ok) return;
        const list: TenantDirectoryItem[] = await res.json();
        if (!Array.isArray(list) || list.length === 0) return;
        setTenants(list);
        const saved = getSelectedTenantSlug();
        const match = saved ? list.find(t => t.slug.toLowerCase() === saved.toLowerCase()) : null;
        const initial = match ? match.slug : list[0].slug;
        setSelectedSlug(initial);
        setSelectedTenantSlug(initial);
      } catch {
        // Directory unavailable
      }
    })();
    return () => { active = false; };
  }, [isAuthenticated, user, router]);

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setSessionExpiredNotice(false);
    setLoading(true);

    try {
      const liveParsed = typeof window !== 'undefined'
        ? extractLoginSlug(window.location.pathname)
        : { mode: 'legacy' as const, slug: null };
      const isPlatform = mode === 'platform';
      const targetSlug = isPlatform
        ? undefined
        : mode === 'tenant'
          ? (routeSlug || orgInfo?.slug || liveParsed.slug || undefined)
          : (selectedSlug || undefined);

      const cleanEmail = email.replace(/[\u200B-\u200D\uFEFF]/g, '').trim();
      const cleanPassword = password.replace(/[\u200B-\u200D\uFEFF]/g, '').trim();

      const result = await login(cleanEmail, cleanPassword, targetSlug, isPlatform);
      if (result.success && result.user) {
        if (!isPlatform) {
          await refreshTenantBootstrap(result.user.tenantSlug || targetSlug);
        }
        const searchParams = typeof window !== 'undefined' ? new URLSearchParams(window.location.search) : null;
        const redirectParam = searchParams?.get('redirect');
        if (redirectParam && redirectParam.startsWith('/') && !redirectParam.startsWith('//')) {
          router.replace(redirectParam);
        } else if (isPlatform || (result.user.isPlatformLogin && result.user.role?.toLowerCase() === 'superadmin')) {
          router.replace('/platform/tenants');
        } else if (result.user.role === 'Guide') {
          router.replace('/tours');
        } else {
          router.replace('/dashboard');
        }
      } else {
        setError(result.error || 'Authentication failed');
        setLoading(false);
      }
    } catch {
      setError('An unexpected error occurred during authentication');
      setLoading(false);
    }
  };

  // Loading state while resolving /{slug}/login
  if (mode === 'loading') {
    return (
      <div className="min-h-[100dvh] w-full bg-slate-950 flex items-center justify-center text-slate-300">
        <Loader2 className="w-7 h-7 animate-spin text-blue-500" />
      </div>
    );
  }

  // 404 Organization Not Found (strictly isolated, zero tenant bleed)
  if (mode === 'tenant' && orgNotFound) {
    return (
      <div
        data-testid="org-not-found-card"
        className="min-h-[100dvh] w-full bg-slate-950 text-slate-100 flex items-center justify-center p-6"
      >
        <div className="max-w-md w-full bg-slate-900/90 border border-slate-800 rounded-2xl p-8 text-center space-y-4 shadow-2xl">
          <div className="w-12 h-12 rounded-2xl bg-rose-500/10 border border-rose-500/30 text-rose-400 flex items-center justify-center mx-auto">
            <AlertTriangle className="w-6 h-6" />
          </div>
          <h1 className="text-xl font-extrabold tracking-tight">404 — Organization Not Found</h1>
          <p className="text-sm text-slate-400">
            No active organization workspace matches <span className="font-mono text-slate-200">/{routeSlug}/login</span>. Please verify the login link provided by your administrator.
          </p>
        </div>
      </div>
    );
  }

  // White-label tenant-locked login page (/{slug}/login) — ZERO platform brand text, NO tenant dropdown
  if (mode === 'tenant' && orgInfo) {
    const primary = orgInfo.branding?.primaryColor || '#2563eb';
    const accent = orgInfo.branding?.accentColor || '#0ea5e9';
    const logoUrl = orgInfo.branding?.logoUrl || '/dmsagent-ai-icon-badge.png';
    const visitorDemo = orgInfo.branding?.visitorDemoLogin?.enabled ? orgInfo.branding.visitorDemoLogin : null;
    const hasLandingVideos = Array.isArray(orgInfo.branding?.landingVideos) && orgInfo.branding.landingVideos.length > 0;

    const copyVisitorValue = async (key: string, value: string) => {
      try {
        if (typeof navigator !== 'undefined' && navigator.clipboard) {
          await navigator.clipboard.writeText(value);
        }
        setCopiedField(key);
        window.setTimeout(() => setCopiedField((prev) => (prev === key ? null : prev)), 1600);
      } catch {}
    };

    return (
      <div
        data-testid="tenant-login-page"
        className="min-h-[100dvh] w-full bg-slate-950 text-slate-100 flex flex-col items-center justify-center px-4 py-8 sm:px-6 relative overflow-x-hidden font-sans"
      >
        <div
          className="absolute -top-40 -left-40 w-96 h-96 rounded-full blur-3xl opacity-25 pointer-events-none"
          style={{ backgroundColor: primary }}
        />
        <div
          className="absolute -bottom-40 -right-40 w-96 h-96 rounded-full blur-3xl opacity-20 pointer-events-none"
          style={{ backgroundColor: accent }}
        />

        <div className="relative z-10 w-full max-w-md bg-slate-900/90 border border-slate-800 rounded-2xl p-6 sm:p-8 shadow-2xl backdrop-blur-xl space-y-5">
          <div className="text-center space-y-3">
            <div className="inline-flex items-center justify-center p-2.5 bg-white/5 border border-slate-700/80 rounded-2xl">
              <img
                src={logoUrl}
                alt={orgInfo.displayName}
                data-testid="login-tenant-logo"
                onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                className="h-12 max-w-[200px] object-contain rounded"
              />
            </div>
            <div>
              <h1 className="text-xl font-extrabold tracking-tight text-white">
                {orgInfo.displayName}
              </h1>
              <p className="text-xs text-slate-400 mt-1">
                Sign in with your organization account
              </p>
            </div>
          </div>

          {orgInfo.isSuspended && (
            <div className="p-3 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs font-medium flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>This workspace is currently suspended. Read-only access only.</span>
            </div>
          )}

          {tenantMismatchNotice && !error && (
            <div data-testid="tenant-mismatch-banner" className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/30 text-rose-300 text-xs font-medium">
              Your previous session belonged to a different workspace. Please sign in again.
            </div>
          )}

          {sessionExpiredNotice && !error && (
            <div data-testid="session-expired-banner" className="p-2.5 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs font-medium">
              Your session expired. Please sign in again to continue.
            </div>
          )}

          {error && (
            <div data-testid="login-error-banner" className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-400 text-xs font-medium">
              {error}
            </div>
          )}

          <form onSubmit={handleLogin} className="space-y-3.5">
            <div className="space-y-1">
              <label className="text-xs font-medium text-slate-300 flex items-center">
                <Mail className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Email / Username
              </label>
              <input
                type="text"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="name@company.com"
                autoComplete="username"
                autoCapitalize="none"
                spellCheck={false}
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 focus:border-transparent transition-all"
                style={{ '--tw-ring-color': primary } as React.CSSProperties}
              />
            </div>

            <div className="space-y-1">
              <label className="text-xs font-medium text-slate-300 flex items-center">
                <Key className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Password
              </label>
              <div className="relative">
                <input
                  type={showPassword ? 'text' : 'password'}
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••••••"
                  autoComplete="current-password"
                  className="w-full px-3.5 pr-10 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 transition-all"
                />
                <button
                  type="button"
                  data-testid="toggle-password-visibility"
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                  onClick={() => setShowPassword(prev => !prev)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-200 p-1 cursor-pointer"
                >
                  {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                </button>
              </div>
            </div>

            <button
              type="submit"
              disabled={loading}
              style={{ background: `linear-gradient(135deg, ${primary}, ${accent})` }}
              className="w-full py-2.5 px-4 text-white font-semibold text-sm rounded-xl shadow-lg transition-all duration-200 flex items-center justify-center gap-2 disabled:opacity-50 cursor-pointer"
            >
              {loading ? (
                <div className="w-5 h-5 border-2 border-white border-t-transparent rounded-full animate-spin" />
              ) : (
                <>
                  <span>Sign In</span>
                  <ArrowRight className="w-4 h-4" />
                </>
              )}
            </button>
          </form>

          {visitorDemo && (
            <div
              data-testid="login-visitor-demo-card"
              className="rounded-xl border border-emerald-500/30 bg-slate-950/70 p-4 space-y-2.5"
            >
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2 text-xs font-bold text-emerald-400">
                  <UserCheck className="w-4 h-4 shrink-0" />
                  <span>{visitorDemo.roleLabel || 'Manager (Visitor Access)'}</span>
                </div>
                <button
                  type="button"
                  data-testid="fill-visitor-credentials-btn"
                  onClick={() => {
                    setEmail(visitorDemo.email);
                    setPassword(visitorDemo.password);
                    setError('');
                  }}
                  className="text-[11px] font-bold px-2.5 py-1 rounded-lg bg-emerald-600/20 border border-emerald-500/40 text-emerald-300 hover:bg-emerald-600/30 transition-colors cursor-pointer"
                >
                  Fill Credentials
                </button>
              </div>
              <div className="grid grid-cols-1 gap-1.5 text-[11px] font-mono">
                <div className="flex items-center justify-between gap-2 bg-slate-900/90 border border-slate-800 rounded-lg px-2.5 py-1.5">
                  <span className="text-slate-300 truncate">{visitorDemo.email}</span>
                  <button
                    type="button"
                    aria-label="Copy visitor email"
                    onClick={() => copyVisitorValue('email', visitorDemo.email)}
                    className="text-slate-400 hover:text-white cursor-pointer shrink-0"
                  >
                    {copiedField === 'email' ? <Check className="w-3.5 h-3.5 text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                  </button>
                </div>
                <div className="flex items-center justify-between gap-2 bg-slate-900/90 border border-slate-800 rounded-lg px-2.5 py-1.5">
                  <span className="text-slate-300 truncate">{visitorDemo.password}</span>
                  <button
                    type="button"
                    aria-label="Copy visitor password"
                    onClick={() => copyVisitorValue('password', visitorDemo.password)}
                    className="text-slate-400 hover:text-white cursor-pointer shrink-0"
                  >
                    {copiedField === 'password' ? <Check className="w-3.5 h-3.5 text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                  </button>
                </div>
              </div>
              {visitorDemo.restrictionsNote && (
                <p className="text-[11px] text-slate-400 leading-snug">
                  {visitorDemo.restrictionsNote}
                </p>
              )}
              {hasLandingVideos && (
                <Link
                  href={`/?slug=${encodeURIComponent(orgInfo.slug)}#demo-videos`}
                  data-testid="login-watch-demo-videos-link"
                  className="inline-flex items-center gap-1.5 text-[11px] font-semibold hover:underline pt-0.5"
                  style={{ color: accent }}
                >
                  <Video className="w-3.5 h-3.5" /> Watch English &amp; Turkish Demo Videos
                </Link>
              )}
            </div>
          )}

          <p className="text-center text-[11px] text-slate-500 pt-1">
            © {new Date().getFullYear()} {orgInfo.displayName}
          </p>
        </div>
      </div>
    );
  }

  // Platform SuperAdmin Control Plane login (/platform/login)
  if (mode === 'platform') {
    return (
      <div
        data-testid="platform-login-page"
        className="min-h-[100dvh] w-full bg-slate-950 text-slate-100 flex flex-col items-center justify-center p-4 sm:p-6 relative overflow-hidden font-sans"
      >
        <div className="absolute -top-40 -left-40 w-96 h-96 bg-blue-600/25 rounded-full blur-3xl pointer-events-none" />
        <div className="absolute -bottom-40 -right-40 w-96 h-96 bg-indigo-600/20 rounded-full blur-3xl pointer-events-none" />

        <div className="relative z-10 w-full max-w-md bg-slate-900/90 border border-slate-800 rounded-2xl p-6 sm:p-8 shadow-2xl backdrop-blur-xl space-y-5">
          <div className="text-center space-y-2.5">
            <div className="inline-flex items-center justify-center px-4 py-2.5 bg-slate-950/70 border border-cyan-500/25 rounded-2xl">
              <img
                src="/dmsagent-ai-horizontal-dark.png"
                alt="DMSAgent.AI Platform"
                data-testid="platform-login-logo"
                onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                className="h-12 max-w-[260px] object-contain"
              />
            </div>
            <div>
              <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-rose-500/10 border border-rose-500/30 text-rose-300 text-[10px] font-bold uppercase tracking-wider mb-1.5">
                <ShieldCheck className="w-3 h-3" /> SuperAdmin Control Plane
              </span>
              <h1 className="text-xl font-extrabold tracking-tight text-white">
                Platform Operator Sign In
              </h1>
              <p className="text-xs text-slate-400 mt-1">
                Sign in to manage organizations, branding, quotas &amp; demo tenants
              </p>
            </div>
          </div>

          {tenantMismatchNotice && !error && (
            <div data-testid="tenant-mismatch-banner" className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/30 text-rose-300 text-xs font-medium">
              Your previous session belonged to a different workspace. Please sign in again.
            </div>
          )}

          {sessionExpiredNotice && !error && (
            <div data-testid="session-expired-banner" className="p-2.5 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs font-medium">
              Your session expired. Please sign in again to continue.
            </div>
          )}

          {error && (
            <div data-testid="login-error-banner" className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-400 text-xs font-medium">
              {error}
            </div>
          )}

          <form onSubmit={handleLogin} className="space-y-3.5">
            <div className="space-y-1">
              <label className="text-xs font-medium text-slate-300 flex items-center">
                <Mail className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> SuperAdmin Email
              </label>
              <input
                type="text"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="operator@mydmc.ai"
                autoComplete="username"
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-blue-500/50"
              />
            </div>

            <div className="space-y-1">
              <label className="text-xs font-medium text-slate-300 flex items-center">
                <Key className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Password
              </label>
              <div className="relative">
                <input
                  type={showPassword ? 'text' : 'password'}
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••••••"
                  autoComplete="current-password"
                  className="w-full px-3.5 pr-10 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-blue-500/50"
                />
                <button
                  type="button"
                  data-testid="toggle-password-visibility"
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                  onClick={() => setShowPassword(prev => !prev)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-200 p-1 cursor-pointer"
                >
                  {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                </button>
              </div>
            </div>

            <button
              type="submit"
              disabled={loading}
              className="w-full py-2.5 px-4 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-500 hover:to-indigo-500 text-white font-semibold text-sm rounded-xl shadow-lg flex items-center justify-center gap-2 disabled:opacity-50 cursor-pointer"
            >
              {loading ? <Loader2 className="w-4 h-4 animate-spin" /> : <><span>Enter Control Plane</span><ArrowRight className="w-4 h-4" /></>}
            </button>
          </form>
        </div>
      </div>
    );
  }

  // Legacy /login fallback (Development directory helper or Production entry hint)
  const selectedTenant = tenants.find(t => t.slug === selectedSlug) || null;
  return (
    <div className="min-h-[100dvh] w-full bg-slate-950 text-slate-100 flex flex-col items-center justify-center p-4 sm:p-6 relative overflow-hidden font-sans">
      <div className="relative z-10 w-full max-w-md bg-slate-900/90 border border-slate-800 rounded-2xl p-6 sm:p-8 shadow-2xl space-y-4">
        <div className="text-center space-y-2">
          <div className="inline-flex items-center justify-center p-2 bg-blue-600/10 border border-blue-500/20 rounded-xl">
            {selectedTenant ? (
              <img
                src={selectedTenant.logoUrl || '/dmsagent-ai-icon-badge.png'}
                alt={selectedTenant.displayName}
                data-testid="login-tenant-logo"
                onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                className="h-9 max-w-[160px] object-contain rounded"
              />
            ) : (
              <img
                src="/dmsagent-ai-horizontal-dark.png"
                alt="DMSAgent.AI Platform"
                onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
                className="h-10 max-w-[220px] object-contain"
              />
            )}
          </div>
          <h2 className="text-lg font-bold text-slate-100">Sign In to MyDMC.ai</h2>
          <p className="text-xs text-slate-400">
            {directoryRestricted
              ? 'Use your unique organization login URL (/{slug}/login).'
              : 'Select an organization workspace or use your unique /{slug}/login URL.'}
          </p>
        </div>

        {error && (
          <div className="p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-400 text-xs font-medium">{error}</div>
        )}

        {directoryRestricted ? (
          <div className="text-center space-y-3 py-2">
            <div className="text-xs text-slate-400 flex items-center justify-center gap-1.5">
              <Globe className="w-4 h-4 text-blue-400" /> Directory listing is disabled in Production.
            </div>
            <Link
              href="/platform/login"
              className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-blue-600 hover:bg-blue-700 text-white text-sm font-semibold"
            >
              <ShieldCheck className="w-4 h-4" /> Platform SuperAdmin Login
            </Link>
          </div>
        ) : (
          <form onSubmit={handleLogin} className="space-y-3">
            {tenants.length > 0 && (
              <div className="space-y-1">
                <label htmlFor="tenant-instance-select" className="text-xs font-medium text-slate-300 flex items-center">
                  <Building2 className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Organization Workspace
                </label>
                <select
                  id="tenant-instance-select"
                  data-testid="tenant-instance-select"
                  value={selectedSlug}
                  onChange={(e) => {
                    const slug = e.target.value;
                    setSelectedSlug(slug);
                    setSelectedTenantSlug(slug);
                    void refreshTenantBootstrap(slug);
                  }}
                  className="w-full px-3.5 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100"
                >
                  {tenants.map((t) => (
                    <option key={t.slug} value={t.slug} className="bg-slate-950 text-slate-100">
                      {t.displayName} ({t.slug})
                    </option>
                  ))}
                </select>
              </div>
            )}

            <input
              type="text"
              required
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="name@company.com"
              className="w-full px-3.5 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100"
            />
            <div className="relative">
              <input
                type={showPassword ? 'text' : 'password'}
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="Password"
                className="w-full px-3.5 pr-10 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-sm text-slate-100"
              />
              <button
                type="button"
                data-testid="toggle-password-visibility"
                aria-label={showPassword ? 'Hide password' : 'Show password'}
                onClick={() => setShowPassword(prev => !prev)}
                className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-200 p-1 cursor-pointer"
              >
                {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
              </button>
            </div>
            <button
              type="submit"
              disabled={loading}
              className="w-full py-2.5 bg-blue-600 hover:bg-blue-500 text-white font-semibold text-sm rounded-xl flex items-center justify-center gap-2 cursor-pointer"
            >
              {loading ? <Loader2 className="w-4 h-4 animate-spin" /> : <><span>Sign In</span><ArrowRight className="w-4 h-4" /></>}
            </button>
            <div className="pt-2 text-center">
              <Link href="/platform/login" className="text-xs text-blue-400 hover:underline">
                Platform SuperAdmin Control Plane →
              </Link>
            </div>
          </form>
        )}
      </div>
    </div>
  );
}
