"use client";

import React from 'react';
import Link from 'next/link';
import { ArrowRight, Globe2, ShieldCheck, Sparkles, Compass, Building2 } from 'lucide-react';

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
}

interface PublicWebsiteHomepageProps {
  config: PublicLandingConfig;
  isAuthenticated?: boolean;
}

export default function PublicWebsiteHomepage({ config, isAuthenticated = false }: PublicWebsiteHomepageProps) {
  const primary = config.primaryColor || '#2563EB';
  const accent = config.accentColor || '#0EA5E9';
  const ctaHref = isAuthenticated ? '/dashboard' : (config.loginPath || '/login');
  const ctaLabel = isAuthenticated ? 'Open Workspace' : 'ERP Login';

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
          <Link
            href={ctaHref}
            data-testid="public-landing-erp-login-btn"
            style={{ backgroundColor: primary }}
            className="inline-flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-bold text-white shadow-lg hover:brightness-110 transition-all shrink-0"
          >
            {ctaLabel} <ArrowRight className="w-4 h-4" />
          </Link>
        </div>
      </header>

      {/* Hero Section */}
      <main className="flex-1 flex flex-col justify-center">
        <section className="relative max-w-6xl mx-auto px-6 py-20 lg:py-28 w-full">
          <div
            className="absolute -top-10 right-0 w-96 h-96 rounded-full blur-3xl opacity-20 pointer-events-none"
            style={{ background: `radial-gradient(circle, ${accent}, transparent 70%)` }}
          />
          <div className="max-w-3xl space-y-6 relative z-10">
            <div
              className="inline-flex items-center gap-2 px-3 py-1 rounded-full text-xs font-bold border border-slate-700 bg-slate-900/70"
              style={{ color: accent }}
            >
              <Sparkles className="w-3.5 h-3.5" />
              Destination Management &amp; Group Travel Specialists
            </div>
            <h1 className="text-4xl sm:text-5xl lg:text-6xl font-black tracking-tight leading-tight text-white">
              Seamless group journeys crafted by <span style={{ color: accent }}>{config.brandName}</span>
            </h1>
            <p className="text-lg text-slate-300 leading-relaxed max-w-2xl">
              {config.tagline || 'Tailored multi-country itineraries, verified hotel contracting, real-time coach logistics, and transparent group pricing across Europe.'}
            </p>
            <div className="flex flex-wrap items-center gap-4 pt-2">
              <Link
                href={ctaHref}
                style={{ backgroundColor: primary }}
                className="inline-flex items-center gap-2 px-6 py-3.5 rounded-xl text-sm font-bold text-white shadow-xl hover:brightness-110 transition-all"
              >
                {ctaLabel} <ArrowRight className="w-4 h-4" />
              </Link>
              <a
                href="#capabilities"
                className="inline-flex items-center gap-2 px-6 py-3.5 rounded-xl text-sm font-semibold border border-slate-700 hover:border-slate-500 text-slate-200 transition-colors"
              >
                Explore Services
              </a>
            </div>
          </div>

          {/* 3-Column Highlights */}
          <div id="capabilities" className="grid grid-cols-1 md:grid-cols-3 gap-5 mt-16">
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
