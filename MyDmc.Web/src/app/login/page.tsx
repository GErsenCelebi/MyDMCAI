"use client";

import React, { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import { Lock, Mail, Key, ShieldCheck, ArrowRight, Sparkles, CheckCircle2, Globe, Calendar, Layers, Database, Building2 } from 'lucide-react';
import { useAuth } from '@/context/AuthContext';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';
import { getApiUrl } from '@/lib/apiConfig';
import { getSelectedTenantSlug, setSelectedTenantSlug } from '@/lib/auth';

interface TenantDirectoryItem {
  id: number;
  slug: string;
  displayName: string;
  logoUrl: string;
  primaryColor: string;
  isPrimaryDefault: boolean;
}

export default function LoginPage() {
  const router = useRouter();
  const { user, isAuthenticated, login } = useAuth();
  const { refreshTenantBootstrap } = useTenantBootstrap();
  const [tenants, setTenants] = useState<TenantDirectoryItem[]>([]);
  const [selectedSlug, setSelectedSlug] = useState<string>('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [sessionExpiredNotice, setSessionExpiredNotice] = useState(false);
  const [tenantMismatchNotice, setTenantMismatchNotice] = useState(false);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    document.title = 'Sign In — MyDMC.ai';
    const searchParams = typeof window !== 'undefined' ? new URLSearchParams(window.location.search) : null;
    if (isAuthenticated && user) {
      const redirectParam = searchParams?.get('redirect');
      if (redirectParam && redirectParam.startsWith('/')) {
        router.replace(redirectParam);
      } else if (user.role === 'Guide') {
        router.replace('/tours');
      } else {
        router.replace('/dashboard');
      }
      return;
    }

    if (searchParams?.get('expired') === '1') {
      setSessionExpiredNotice(true);
    }
    if (searchParams?.get('tenantMismatch') === '1') {
      setTenantMismatchNotice(true);
    }
  }, [isAuthenticated, user, router]);

  useEffect(() => {
    let active = true;
    (async () => {
      try {
        const res = await fetch(`${getApiUrl()}/tenant/directory`, { cache: 'no-store' });
        if (!res.ok) return;
        const list: TenantDirectoryItem[] = await res.json();
        if (!active || !Array.isArray(list) || list.length === 0) return;
        setTenants(list);
        const saved = getSelectedTenantSlug();
        const match = saved ? list.find(t => t.slug.toLowerCase() === saved.toLowerCase()) : null;
        const initial = match ? match.slug : list[0].slug;
        setSelectedSlug(initial);
        setSelectedTenantSlug(initial);
      } catch {
        // Directory unavailable; login still proceeds via host resolution
      }
    })();
    return () => { active = false; };
  }, []);

  const selectedTenant = tenants.find(t => t.slug === selectedSlug) || null;

  const handleTenantChange = (slug: string) => {
    setSelectedSlug(slug);
    setSelectedTenantSlug(slug);
    setError('');
    void refreshTenantBootstrap(slug);
  };

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setSessionExpiredNotice(false);
    setLoading(true);

    try {
      const result = await login(email, password, selectedSlug || undefined);
      if (result.success && result.user) {
        await refreshTenantBootstrap(result.user.tenantSlug || selectedSlug || undefined);
        const searchParams = typeof window !== 'undefined' ? new URLSearchParams(window.location.search) : null;
        const redirectParam = searchParams?.get('redirect');
        if (redirectParam && redirectParam.startsWith('/') && !redirectParam.startsWith('//')) {
          router.replace(redirectParam);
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

  return (
    <div className="min-h-[100dvh] lg:h-screen lg:max-h-screen w-full bg-slate-950 text-slate-100 flex flex-col justify-between relative overflow-x-hidden overflow-y-auto lg:overflow-hidden font-sans">
      {/* Dynamic Background Gradients */}
      <div className="absolute -top-40 -left-40 w-96 h-96 bg-blue-600/30 rounded-full blur-3xl pointer-events-none"></div>
      <div className="absolute top-1/2 right-0 w-[500px] h-[500px] bg-indigo-600/20 rounded-full blur-3xl pointer-events-none"></div>
      <div className="absolute -bottom-40 left-1/3 w-[600px] h-[600px] bg-sky-600/15 rounded-full blur-3xl pointer-events-none"></div>

      {/* Grid Pattern Overlay */}
      <div className="absolute inset-0 bg-[linear-gradient(to_right,#1e293b_1px,transparent_1px),linear-gradient(to_bottom,#1e293b_1px,transparent_1px)] bg-[size:4rem_4rem] [mask-image:radial-gradient(ellipse_60%_50%_at_50%_0%,#000_70%,transparent_100%)] opacity-25 pointer-events-none"></div>

      {/* Top Header */}
      <header className="relative z-10 w-full max-w-7xl mx-auto px-6 py-2.5 border-b border-slate-900/80 flex items-center justify-between shrink-0">
        <div className="flex items-center space-x-2.5">
          <div className="p-1 bg-gradient-to-tr from-blue-600 to-indigo-500 rounded-xl shadow-md shadow-blue-500/20">
            <img src="/mydmc-logo.svg" alt="MyDMC.ai" className="w-6 h-6 object-contain" />
          </div>
          <div className="flex items-center">
            <span className="text-base font-extrabold tracking-tight bg-gradient-to-r from-white via-slate-200 to-blue-200 bg-clip-text text-transparent">
              MyDMC.ai
            </span>
            <span className="ml-2 text-[11px] font-semibold px-2 py-0.5 rounded-full bg-blue-500/10 border border-blue-500/20 text-blue-400">
              AI-Powered DMC Platform
            </span>
          </div>
        </div>

        <div className="hidden md:flex items-center space-x-6 text-xs text-slate-400 font-medium">
          <span className="flex items-center"><Globe className="w-3.5 h-3.5 mr-1 text-blue-400" /> Global DMC Operations</span>
          <span className="flex items-center"><ShieldCheck className="w-3.5 h-3.5 mr-1 text-emerald-400" /> Enterprise Secure</span>
        </div>
      </header>

      {/* Main Content Area */}
      <main className="relative z-10 flex-1 lg:min-h-0 w-full max-w-7xl mx-auto px-4 sm:px-6 py-4 lg:py-2 flex flex-col lg:flex-row items-center justify-center lg:justify-between gap-6 lg:gap-8 overflow-visible lg:overflow-hidden">

        {/* Left Column: Hero Showcase & Feature Cards */}
        <div className="order-last lg:order-first flex-1 max-w-2xl w-full text-left space-y-2.5">
          <div className="inline-flex items-center space-x-1.5 px-2.5 py-0.5 rounded-full bg-slate-900/80 border border-slate-800 text-blue-400 text-[11px] font-semibold backdrop-blur-md">
            <Sparkles className="w-3 h-3 text-blue-400" />
            <span>Multi-Tenant AI Destination Management</span>
          </div>

          <h1 className="text-2xl sm:text-3xl lg:text-4xl font-extrabold tracking-tight leading-tight text-slate-100">
            Destination Management <br />
            <span className="bg-gradient-to-r from-blue-400 via-sky-300 to-indigo-400 bg-clip-text text-transparent">
              Simplified &amp; Automated
            </span>
          </h1>

          <p className="text-xs sm:text-sm text-slate-400 leading-snug font-normal max-w-xl">
            Streamline your DMC tour projects, hotel rooming allocations, licensed guide schedules, fleet logistics, master data management, and AI-assisted financial projections in one isolated workspace.
          </p>

          <div className="grid grid-cols-2 gap-2.5 pt-1">
            <div className="p-2.5 rounded-xl bg-slate-900/60 border border-slate-800/80 backdrop-blur-md space-y-0.5 hover:border-slate-700 transition-all">
              <div className="flex items-center text-blue-400 font-semibold text-xs">
                <Layers className="w-3.5 h-3.5 mr-1.5 shrink-0" /> Project Management
              </div>
              <p className="text-[11px] leading-snug text-slate-400">Track multi-destination group itineraries, client proposals, and revenues.</p>
            </div>

            <div className="p-2.5 rounded-xl bg-slate-900/60 border border-slate-800/80 backdrop-blur-md space-y-0.5 hover:border-slate-700 transition-all">
              <div className="flex items-center text-indigo-400 font-semibold text-xs">
                <Calendar className="w-3.5 h-3.5 mr-1.5 shrink-0" /> Tour Calendar
              </div>
              <p className="text-[11px] leading-snug text-slate-400">Interactive timeline with real-time guide double-booking conflict detection.</p>
            </div>

            <div className="p-2.5 rounded-xl bg-slate-900/60 border border-slate-800/80 backdrop-blur-md space-y-0.5 hover:border-slate-700 transition-all">
              <div className="flex items-center text-emerald-400 font-semibold text-xs">
                <Database className="w-3.5 h-3.5 mr-1.5 shrink-0" /> Master Data Catalog
              </div>
              <p className="text-[11px] leading-snug text-slate-400">Centralized database for Hotels, Guides, Drivers, Transport &amp; Excursions.</p>
            </div>

            <div className="p-2.5 rounded-xl bg-slate-900/60 border border-slate-800/80 backdrop-blur-md space-y-0.5 hover:border-slate-700 transition-all">
              <div className="flex items-center text-amber-400 font-semibold text-xs">
                <CheckCircle2 className="w-3.5 h-3.5 mr-1.5 shrink-0" /> Automated Calculations
              </div>
              <p className="text-[11px] leading-snug text-slate-400">Instant pax pricing, room rate multipliers, city taxes, and profit margins.</p>
            </div>
          </div>
        </div>

        {/* Right Column: Login Card */}
        <div className="order-first lg:order-last w-full max-w-md shrink-0">
          <div className="bg-slate-900/90 border border-slate-800 rounded-2xl p-5 shadow-2xl shadow-blue-950/50 backdrop-blur-xl relative">
            <div className="absolute top-0 right-0 w-28 h-28 bg-blue-500/10 rounded-full blur-2xl pointer-events-none"></div>

            <div className="text-center space-y-1 mb-3">
              <div className="inline-flex items-center justify-center p-2 bg-blue-600/10 border border-blue-500/20 rounded-xl text-blue-400 mb-0.5">
                {selectedTenant ? (
                  <img
                    src={selectedTenant.logoUrl || '/mydmc-logo.svg'}
                    alt={selectedTenant.displayName}
                    className="w-7 h-7 object-contain rounded"
                    data-testid="login-tenant-logo"
                    onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/mydmc-logo.svg'; }}
                  />
                ) : (
                  <Lock className="w-5 h-5" />
                )}
              </div>
              <h2 className="text-lg font-bold text-slate-100 tracking-tight">
                Sign In to MyDMC.ai
              </h2>
              <p className="text-xs text-slate-400">Select your organization workspace and enter your credentials</p>
            </div>

            {tenantMismatchNotice && !error && (
              <div
                data-testid="tenant-mismatch-banner"
                className="mb-3 p-2.5 rounded-xl bg-rose-500/10 border border-rose-500/30 text-rose-300 text-xs font-medium flex items-center space-x-2"
              >
                <div className="w-2 h-2 rounded-full bg-rose-400 shrink-0"></div>
                <span>Your previous session belonged to a different organization workspace. Please sign in again.</span>
              </div>
            )}

            {sessionExpiredNotice && !error && (
              <div
                data-testid="session-expired-banner"
                className="mb-3 p-2.5 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs font-medium flex items-center space-x-2"
              >
                <div className="w-2 h-2 rounded-full bg-amber-400 shrink-0"></div>
                <span>Your session expired or became invalid. Please sign in again to continue.</span>
              </div>
            )}

            {error && (
              <div className="mb-3 p-2 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-400 text-xs font-medium flex items-center space-x-2 animate-shake">
                <div className="w-2 h-2 rounded-full bg-rose-500 shrink-0"></div>
                <span>{error}</span>
              </div>
            )}

            <form onSubmit={handleLogin} className="space-y-2.5">
              {tenants.length > 0 && (
                <div className="space-y-1">
                  <label htmlFor="tenant-instance-select" className="text-xs font-medium text-slate-300 flex items-center">
                    <Building2 className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Tenant Instance / Workspace
                  </label>
                  <select
                    id="tenant-instance-select"
                    data-testid="tenant-instance-select"
                    value={selectedSlug}
                    onChange={(e) => handleTenantChange(e.target.value)}
                    className="w-full px-3.5 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-base sm:text-sm text-slate-100 focus:outline-none focus:ring-2 focus:ring-blue-500/50 focus:border-blue-500 transition-all cursor-pointer"
                  >
                    {tenants.map((t) => (
                      <option key={t.slug} value={t.slug} className="bg-slate-950 text-slate-100">
                        {t.displayName} ({t.slug})
                      </option>
                    ))}
                  </select>
                </div>
              )}

              <div className="space-y-1">
                <label className="text-xs font-medium text-slate-300 flex items-center">
                  <Mail className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Username / Email
                </label>
                <input
                  type="text"
                  required
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="name@company.com"
                  inputMode="email"
                  autoComplete="username"
                  autoCapitalize="none"
                  autoCorrect="off"
                  spellCheck={false}
                  className="w-full px-3.5 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-base sm:text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-blue-500/50 focus:border-blue-500 transition-all"
                />
              </div>

              <div className="space-y-1">
                <label className="text-xs font-medium text-slate-300 flex items-center">
                  <Key className="w-3.5 h-3.5 mr-1.5 text-slate-400" /> Password
                </label>
                <input
                  type="password"
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••••••"
                  autoComplete="current-password"
                  className="w-full px-3.5 py-2 bg-slate-950/80 border border-slate-800 rounded-xl text-base sm:text-sm text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-blue-500/50 focus:border-blue-500 transition-all"
                />
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full py-2.5 px-4 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-500 hover:to-indigo-500 text-white font-semibold text-sm rounded-xl shadow-lg shadow-blue-600/25 transition-all duration-200 flex items-center justify-center space-x-2 disabled:opacity-50 mt-1 cursor-pointer"
              >
                {loading ? (
                  <div className="w-5 h-5 border-2 border-white border-t-transparent rounded-full animate-spin"></div>
                ) : (
                  <>
                    <span>Sign In to Dashboard</span>
                    <ArrowRight className="w-4 h-4" />
                  </>
                )}
              </button>
            </form>
          </div>
        </div>
      </main>

      <footer className="relative z-10 w-full max-w-7xl mx-auto px-6 py-2 border-t border-slate-900/60 flex items-center justify-between text-[11px] text-slate-500 shrink-0">
        <span>© {new Date().getFullYear()} MyDMC.ai · Multi-Tenant DMC Operations Platform</span>
        <span className="hidden sm:inline">Isolated Workspaces · Enterprise AI</span>
      </footer>
    </div>
  );
}
