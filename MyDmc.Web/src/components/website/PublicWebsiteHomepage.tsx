"use client";

import React, { useMemo, useState } from 'react';
import Link from 'next/link';
import {
  ArrowRight,
  Globe2,
  ShieldCheck,
  Sparkles,
  Compass,
  Building2,
  PlayCircle,
  ExternalLink,
  Copy,
  Check,
  Lock,
  UserCheck,
  Video
} from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';

export interface LandingVideoItem {
  id: string;
  language: string;
  languageLabel: string;
  title: string;
  subtitle?: string;
  duration?: string;
  category?: string;
  featured?: boolean;
  fileName: string;
  url: string;
}

export interface VisitorDemoLoginConfig {
  enabled: boolean;
  email: string;
  password: string;
  role?: string;
  roleLabel?: string;
  restrictionsNote?: string;
}

export interface PublicLandingConfig {
  websiteLive: boolean;
  slug: string;
  brandName: string;
  loginPath: string;
  primaryColor: string;
  accentColor: string;
  tagline: string;
  logoUrl: string;
  currency?: string;
  landingVideos?: LandingVideoItem[];
  visitorDemoLogin?: VisitorDemoLoginConfig | null;
}

interface PublicWebsiteHomepageProps {
  config: PublicLandingConfig;
  isAuthenticated?: boolean;
}

function resolveMediaUrl(rawUrl: string): string {
  if (!rawUrl) return '';
  if (/^https?:\/\//i.test(rawUrl)) return rawUrl;
  const apiBase = getApiUrl().replace(/\/+$/, '');
  if (rawUrl.startsWith('/api/')) {
    return `${apiBase}${rawUrl.slice(4)}`;
  }
  if (rawUrl.startsWith('/')) {
    return `${apiBase}${rawUrl}`;
  }
  return `${apiBase}/${rawUrl}`;
}

export default function PublicWebsiteHomepage({ config, isAuthenticated = false }: PublicWebsiteHomepageProps) {
  const primary = config.primaryColor || '#2563EB';
  const accent = config.accentColor || '#0EA5E9';
  const ctaHref = isAuthenticated ? '/dashboard' : (config.loginPath || '/login');
  const ctaLabel = isAuthenticated ? 'Open Workspace' : 'ERP Login';
  const visitorLoginHref = config.loginPath ? `${config.loginPath}?visitor=1` : '/login?visitor=1';

  const videos = useMemo(
    () => (Array.isArray(config.landingVideos) ? config.landingVideos : []),
    [config.landingVideos]
  );
  const enCount = useMemo(() => videos.filter((v) => v.language?.toLowerCase() === 'en').length, [videos]);
  const trCount = useMemo(() => videos.filter((v) => v.language?.toLowerCase() === 'tr').length, [videos]);

  const [langFilter, setLangFilter] = useState<'all' | 'en' | 'tr'>('all');
  const [selectedVideoId, setSelectedVideoId] = useState<string>(() => videos[0]?.id || '');
  const [copiedKey, setCopiedKey] = useState<string | null>(null);

  const filteredVideos = useMemo(() => {
    if (langFilter === 'all') return videos;
    return videos.filter((v) => v.language?.toLowerCase() === langFilter);
  }, [videos, langFilter]);

  const activeVideo = useMemo(() => {
    const inFiltered = filteredVideos.find((v) => v.id === selectedVideoId);
    if (inFiltered) return inFiltered;
    return filteredVideos[0] || videos[0] || null;
  }, [filteredVideos, videos, selectedVideoId]);

  const visitor = config.visitorDemoLogin?.enabled ? config.visitorDemoLogin : null;

  const handleCopy = async (key: string, value: string) => {
    try {
      if (typeof navigator !== 'undefined' && navigator.clipboard) {
        await navigator.clipboard.writeText(value);
      }
      setCopiedKey(key);
      window.setTimeout(() => setCopiedKey((prev) => (prev === key ? null : prev)), 1800);
    } catch {
      // Clipboard API unavailable in restricted contexts
    }
  };

  return (
    <div
      data-testid="public-website-homepage"
      className="min-h-screen bg-[#070B14] text-slate-100 flex flex-col overflow-x-hidden"
    >
      {/* White-Label Top Navigation */}
      <header className="sticky top-0 z-30 border-b border-slate-800/80 bg-[#070B14]/85 backdrop-blur-md">
        <div className="max-w-6xl mx-auto px-6 h-16 flex items-center justify-between gap-4">
          <div className="flex items-center gap-3 min-w-0">
            <img
              src={config.logoUrl || '/dmsagent-ai-icon-badge.png'}
              alt={config.brandName}
              onError={(e) => { (e.currentTarget as HTMLImageElement).src = '/dmsagent-ai-icon-badge.png'; }}
              className="h-9 max-w-[160px] object-contain rounded"
            />
            <span className="font-extrabold text-base tracking-tight truncate">{config.brandName}</span>
          </div>
          <nav className="flex items-center gap-3 sm:gap-5">
            {videos.length > 0 && (
              <a
                href="#demo-videos"
                data-testid="nav-demo-videos-link"
                className="hidden sm:inline-flex items-center gap-1.5 text-sm font-semibold text-slate-300 hover:text-white transition-colors"
              >
                <Video className="w-4 h-4" style={{ color: accent }} />
                Demo Videos (EN / TR)
              </a>
            )}
            <Link
              href={ctaHref}
              data-testid="public-landing-erp-login-btn"
              style={{ backgroundColor: primary }}
              className="inline-flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-bold text-white shadow-lg hover:brightness-110 transition-all shrink-0"
            >
              {ctaLabel} <ArrowRight className="w-4 h-4" />
            </Link>
          </nav>
        </div>
      </header>

      {/* Main Content */}
      <main className="flex-1 flex flex-col">
        {/* Hero + Pre-Login Visitor Access Card */}
        <section className="relative max-w-6xl mx-auto px-6 pt-16 pb-12 lg:pt-20 lg:pb-16 w-full">
          <div
            className="absolute -top-10 right-0 w-96 h-96 rounded-full blur-3xl opacity-20 pointer-events-none"
            style={{ background: `radial-gradient(circle, ${accent}, transparent 70%)` }}
          />
          <div className={`grid grid-cols-1 ${visitor ? 'lg:grid-cols-12 gap-8 items-start' : ''} relative z-10`}>
            <div className={`${visitor ? 'lg:col-span-7' : 'max-w-3xl'} space-y-6`}>
              <div
                className="inline-flex items-center gap-2 px-3 py-1 rounded-full text-xs font-bold border border-slate-700 bg-slate-900/70"
                style={{ color: accent }}
              >
                <Sparkles className="w-3.5 h-3.5" />
                Destination Management &amp; Group Travel Specialists
              </div>
              <h1 className="text-4xl sm:text-5xl font-black tracking-tight leading-tight text-white">
                Seamless group journeys crafted by <span style={{ color: accent }}>{config.brandName}</span>
              </h1>
              <p className="text-base sm:text-lg text-slate-300 leading-relaxed max-w-2xl">
                {config.tagline || 'Tailored multi-country itineraries, verified hotel contracting, real-time coach logistics, and transparent group pricing across Europe.'}
              </p>
              <div className="flex flex-wrap items-center gap-3.5 pt-2">
                <Link
                  href={visitor ? visitorLoginHref : ctaHref}
                  style={{ backgroundColor: primary }}
                  className="inline-flex items-center gap-2 px-6 py-3.5 rounded-xl text-sm font-bold text-white shadow-xl hover:brightness-110 transition-all"
                >
                  {visitor ? 'Try App as Visitor (Manager)' : ctaLabel} <ArrowRight className="w-4 h-4" />
                </Link>
                {videos.length > 0 && (
                  <a
                    href="#demo-videos"
                    className="inline-flex items-center gap-2 px-6 py-3.5 rounded-xl text-sm font-semibold border border-slate-700 bg-slate-900/60 hover:border-slate-500 text-slate-100 transition-colors"
                  >
                    <PlayCircle className="w-4 h-4" style={{ color: accent }} />
                    Watch EN / TR Videos
                  </a>
                )}
                <a
                  href="#capabilities"
                  className="inline-flex items-center gap-2 px-5 py-3.5 rounded-xl text-sm font-semibold border border-slate-800 hover:border-slate-600 text-slate-300 transition-colors"
                >
                  Explore Services
                </a>
              </div>
            </div>

            {visitor && (
              <aside
                data-testid="visitor-demo-login-card"
                className="lg:col-span-5 rounded-2xl border border-emerald-500/30 bg-slate-900/80 backdrop-blur-md p-6 shadow-2xl space-y-4"
              >
                <div className="flex items-start justify-between gap-3">
                  <div className="flex items-center gap-2.5">
                    <div
                      className="w-10 h-10 rounded-xl flex items-center justify-center border border-emerald-500/30 bg-emerald-500/10"
                      style={{ color: primary }}
                    >
                      <UserCheck className="w-5 h-5" />
                    </div>
                    <div>
                      <h2 className="text-base font-extrabold text-white">Visitor Demo Access</h2>
                      <p className="text-xs font-semibold text-emerald-400">
                        {visitor.roleLabel || 'Manager (Visitor Access)'}
                      </p>
                    </div>
                  </div>
                  <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold uppercase tracking-wider bg-slate-800 border border-slate-700 text-slate-300">
                    <Lock className="w-3 h-3" /> Protected
                  </span>
                </div>

                <div className="space-y-2.5">
                  <div className="flex items-center justify-between gap-2 rounded-xl bg-slate-950/80 border border-slate-800 px-3.5 py-2.5">
                    <div className="min-w-0">
                      <div className="text-[10px] uppercase tracking-wider text-slate-400 font-semibold">Email</div>
                      <div data-testid="visitor-email-value" className="text-sm font-mono font-bold text-slate-100 truncate">
                        {visitor.email}
                      </div>
                    </div>
                    <button
                      type="button"
                      onClick={() => handleCopy('email', visitor.email)}
                      className="shrink-0 inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-200 transition-colors cursor-pointer"
                    >
                      {copiedKey === 'email' ? <Check className="w-3.5 h-3.5 text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                      {copiedKey === 'email' ? 'Copied' : 'Copy'}
                    </button>
                  </div>

                  <div className="flex items-center justify-between gap-2 rounded-xl bg-slate-950/80 border border-slate-800 px-3.5 py-2.5">
                    <div className="min-w-0">
                      <div className="text-[10px] uppercase tracking-wider text-slate-400 font-semibold">Password</div>
                      <div data-testid="visitor-password-value" className="text-sm font-mono font-bold text-slate-100 truncate">
                        {visitor.password}
                      </div>
                    </div>
                    <button
                      type="button"
                      onClick={() => handleCopy('password', visitor.password)}
                      className="shrink-0 inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-200 transition-colors cursor-pointer"
                    >
                      {copiedKey === 'password' ? <Check className="w-3.5 h-3.5 text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                      {copiedKey === 'password' ? 'Copied' : 'Copy'}
                    </button>
                  </div>
                </div>

                {visitor.restrictionsNote && (
                  <p className="text-xs text-slate-300 leading-relaxed rounded-xl bg-slate-950/60 border border-slate-800/80 p-3">
                    {visitor.restrictionsNote}
                  </p>
                )}

                <div className="flex flex-wrap items-center gap-2.5 pt-1">
                  <Link
                    href={visitorLoginHref}
                    data-testid="visitor-demo-signin-cta"
                    style={{ background: `linear-gradient(135deg, ${primary}, ${accent})` }}
                    className="flex-1 inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-xl text-sm font-bold text-white shadow-lg hover:brightness-110 transition-all"
                  >
                    Sign In as Visitor <ArrowRight className="w-4 h-4" />
                  </Link>
                  <Link
                    href={ctaHref}
                    className="inline-flex items-center justify-center px-3.5 py-2.5 rounded-xl text-xs font-semibold border border-slate-700 text-slate-300 hover:text-white hover:border-slate-500 transition-colors"
                  >
                    Standard Login
                  </Link>
                </div>
              </aside>
            )}
          </div>
        </section>

        {/* Product Demo Videos Section (EN & TR) */}
        {videos.length > 0 && activeVideo && (
          <section
            id="demo-videos"
            data-testid="landing-demo-videos-section"
            className="max-w-6xl mx-auto px-6 py-12 w-full space-y-6"
          >
            <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 border-b border-slate-800 pb-4">
              <div className="space-y-1">
                <div className="inline-flex items-center gap-2 text-xs font-bold uppercase tracking-wider" style={{ color: accent }}>
                  <Video className="w-4 h-4" /> Product Walkthroughs &amp; Teasers
                </div>
                <h2 className="text-2xl sm:text-3xl font-extrabold text-white">
                  Watch Demo Videos (English &amp; Türkçe)
                </h2>
              </div>

              <div className="inline-flex items-center gap-1.5 bg-slate-900 border border-slate-800 rounded-xl p-1">
                <button
                  type="button"
                  data-testid="video-filter-all"
                  onClick={() => setLangFilter('all')}
                  className={`px-3 py-1.5 rounded-lg text-xs font-bold transition-colors cursor-pointer ${
                    langFilter === 'all' ? 'bg-slate-700 text-white' : 'text-slate-400 hover:text-slate-200'
                  }`}
                >
                  All ({videos.length})
                </button>
                {enCount > 0 && (
                  <button
                    type="button"
                    data-testid="video-filter-en"
                    onClick={() => setLangFilter('en')}
                    className={`px-3 py-1.5 rounded-lg text-xs font-bold transition-colors cursor-pointer ${
                      langFilter === 'en' ? 'bg-emerald-600 text-white' : 'text-slate-400 hover:text-slate-200'
                    }`}
                  >
                    English ({enCount})
                  </button>
                )}
                {trCount > 0 && (
                  <button
                    type="button"
                    data-testid="video-filter-tr"
                    onClick={() => setLangFilter('tr')}
                    className={`px-3 py-1.5 rounded-lg text-xs font-bold transition-colors cursor-pointer ${
                      langFilter === 'tr' ? 'bg-indigo-600 text-white' : 'text-slate-400 hover:text-slate-200'
                    }`}
                  >
                    Türkçe ({trCount})
                  </button>
                )}
              </div>
            </div>

            <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
              {/* Featured Inline Video Player */}
              <div className="lg:col-span-7 rounded-2xl border border-slate-800 bg-slate-900/70 overflow-hidden shadow-2xl">
                <div className="aspect-video bg-black relative">
                  <video
                    key={activeVideo.id}
                    data-testid="landing-video-player"
                    controls
                    playsInline
                    preload="metadata"
                    className="w-full h-full object-contain"
                    src={resolveMediaUrl(activeVideo.url)}
                  />
                </div>
                <div className="p-5 space-y-3">
                  <div className="flex flex-wrap items-center gap-2">
                    <span
                      className={`px-2 py-0.5 rounded-full text-[11px] font-bold uppercase tracking-wider ${
                        activeVideo.language?.toLowerCase() === 'tr'
                          ? 'bg-indigo-500/20 text-indigo-300 border border-indigo-500/30'
                          : 'bg-emerald-500/20 text-emerald-300 border border-emerald-500/30'
                      }`}
                    >
                      {activeVideo.languageLabel || activeVideo.language.toUpperCase()}
                    </span>
                    {activeVideo.category && (
                      <span className="px-2 py-0.5 rounded-full text-[11px] font-semibold bg-slate-800 text-slate-300 border border-slate-700">
                        {activeVideo.category}
                      </span>
                    )}
                    {activeVideo.duration && (
                      <span className="text-xs text-slate-400 font-medium">{activeVideo.duration}</span>
                    )}
                  </div>
                  <h3 className="text-lg font-extrabold text-white">{activeVideo.title}</h3>
                  {activeVideo.subtitle && (
                    <p className="text-sm text-slate-300 leading-relaxed">{activeVideo.subtitle}</p>
                  )}
                  <div className="flex flex-wrap items-center gap-3 pt-1">
                    <a
                      href={resolveMediaUrl(activeVideo.url)}
                      target="_blank"
                      rel="noopener noreferrer"
                      data-testid="active-video-direct-link"
                      style={{ backgroundColor: primary }}
                      className="inline-flex items-center gap-2 px-4 py-2 rounded-xl text-xs font-bold text-white hover:brightness-110 transition-all"
                    >
                      <ExternalLink className="w-3.5 h-3.5" /> Open Video Link
                    </a>
                    <button
                      type="button"
                      onClick={() => handleCopy(activeVideo.id, resolveMediaUrl(activeVideo.url))}
                      className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-semibold border border-slate-700 text-slate-200 hover:bg-slate-800 transition-colors cursor-pointer"
                    >
                      {copiedKey === activeVideo.id ? <Check className="w-3.5 h-3.5 text-emerald-400" /> : <Copy className="w-3.5 h-3.5" />}
                      {copiedKey === activeVideo.id ? 'Link Copied' : 'Copy Link'}
                    </button>
                  </div>
                </div>
              </div>

              {/* Clickable Playlist / Direct Links */}
              <div className="lg:col-span-5 space-y-3">
                {filteredVideos.map((v) => {
                  const isActive = activeVideo.id === v.id;
                  const fullUrl = resolveMediaUrl(v.url);
                  return (
                    <div
                      key={v.id}
                      data-testid={`video-card-${v.id}`}
                      className={`rounded-xl border p-4 transition-all ${
                        isActive
                          ? 'border-emerald-500/50 bg-slate-800/80 shadow-lg'
                          : 'border-slate-800 bg-slate-900/50 hover:border-slate-700'
                      }`}
                    >
                      <button
                        type="button"
                        onClick={() => setSelectedVideoId(v.id)}
                        className="w-full text-left flex items-start gap-3 cursor-pointer"
                      >
                        <PlayCircle
                          className="w-5 h-5 shrink-0 mt-0.5"
                          style={{ color: isActive ? primary : accent }}
                        />
                        <div className="min-w-0 flex-1 space-y-1">
                          <div className="flex flex-wrap items-center gap-1.5">
                            <span
                              className={`px-1.5 py-0.5 rounded text-[10px] font-bold uppercase ${
                                v.language?.toLowerCase() === 'tr'
                                  ? 'bg-indigo-500/20 text-indigo-300'
                                  : 'bg-emerald-500/20 text-emerald-300'
                              }`}
                            >
                              {v.language?.toUpperCase()}
                            </span>
                            {v.duration && <span className="text-[11px] text-slate-400">{v.duration}</span>}
                            {v.featured && (
                              <span className="text-[10px] font-bold text-amber-300">Featured</span>
                            )}
                          </div>
                          <div className="text-sm font-bold text-white leading-snug">{v.title}</div>
                          {v.subtitle && (
                            <p className="text-xs text-slate-400 line-clamp-2">{v.subtitle}</p>
                          )}
                        </div>
                      </button>
                      <div className="flex items-center gap-3 mt-3 pl-8">
                        <a
                          href={fullUrl}
                          target="_blank"
                          rel="noopener noreferrer"
                          className="inline-flex items-center gap-1 text-xs font-semibold hover:underline"
                          style={{ color: accent }}
                        >
                          <ExternalLink className="w-3 h-3" /> Direct Link
                        </a>
                        <button
                          type="button"
                          onClick={() => handleCopy(`list-${v.id}`, fullUrl)}
                          className="inline-flex items-center gap-1 text-xs font-semibold text-slate-400 hover:text-slate-200 cursor-pointer"
                        >
                          {copiedKey === `list-${v.id}` ? <Check className="w-3 h-3 text-emerald-400" /> : <Copy className="w-3 h-3" />}
                          {copiedKey === `list-${v.id}` ? 'Copied' : 'Copy'}
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          </section>
        )}

        {/* 3-Column Highlights */}
        <section id="capabilities" className="max-w-6xl mx-auto px-6 py-12 w-full">
          <div className="grid grid-cols-1 md:grid-cols-3 gap-5">
            <div className="p-6 rounded-2xl border border-slate-800 bg-slate-900/50 space-y-3">
              <Compass className="w-6 h-6" style={{ color: accent }} />
              <h3 className="font-bold text-base text-white">Curated Multi-City Itineraries</h3>
              <p className="text-sm text-slate-400">
                Optimized routing with regulatory driving-time compliance, seasonal hotel sourcing, and instant per-pax costing.
              </p>
            </div>
            <div className="p-6 rounded-2xl border border-slate-800 bg-slate-900/50 space-y-3">
              <Building2 className="w-6 h-6" style={{ color: accent }} />
              <h3 className="font-bold text-base text-white">Contracted Hotel Network</h3>
              <p className="text-sm text-slate-400">
                Direct B2B contracting paired with live market benchmarking across European capitals and alpine resorts.
              </p>
            </div>
            <div className="p-6 rounded-2xl border border-slate-800 bg-slate-900/50 space-y-3">
              <ShieldCheck className="w-6 h-6" style={{ color: accent }} />
              <h3 className="font-bold text-base text-white">Operational Precision</h3>
              <p className="text-sm text-slate-400">
                Dedicated guide portals, real-time rooming sync, automated vouchers, and transparent financial settlement.
              </p>
            </div>
          </div>
        </section>
      </main>

      {/* Footer */}
      <footer className="border-t border-slate-800/80 py-6 px-6 text-center text-xs text-slate-500 flex flex-wrap items-center justify-center gap-2">
        <Globe2 className="w-3.5 h-3.5" />
        <span>© {new Date().getFullYear()} {config.brandName}. Powered by DMSAgent.AI</span>
      </footer>
    </div>
  );
}
