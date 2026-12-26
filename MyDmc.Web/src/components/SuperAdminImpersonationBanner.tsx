"use client";

import React, { useEffect, useState } from 'react';
import { ShieldAlert, LogOut, Clock } from 'lucide-react';

interface ImpersonationMeta {
  impersonationSessionId: string;
  tenantId: number;
  tenantSlug: string;
  tenantDisplayName: string;
  reason: string;
  expiresAtUtc: string;
  originalSessionJson?: string;
}

export default function SuperAdminImpersonationBanner() {
  const [meta, setMeta] = useState<ImpersonationMeta | null>(null);
  const [remaining, setRemaining] = useState<string>('');

  useEffect(() => {
    const load = () => {
      try {
        const raw = sessionStorage.getItem('mydmc_impersonation');
        if (!raw) {
          setMeta(null);
          return;
        }
        const parsed = JSON.parse(raw) as ImpersonationMeta;
        setMeta(parsed);
      } catch {
        setMeta(null);
      }
    };
    load();
    window.addEventListener('mydmc-impersonation-changed', load);
    return () => window.removeEventListener('mydmc-impersonation-changed', load);
  }, []);

  useEffect(() => {
    if (!meta?.expiresAtUtc) return;
    const tick = () => {
      const diffMs = Math.max(0, new Date(meta.expiresAtUtc).getTime() - Date.now());
      const mins = Math.floor(diffMs / 60000);
      const secs = Math.floor((diffMs % 60000) / 1000);
      setRemaining(`${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`);
    };
    tick();
    const id = window.setInterval(tick, 1000);
    return () => window.clearInterval(id);
  }, [meta]);

  if (!meta) return null;

  const exitImpersonation = () => {
    if (meta.originalSessionJson) {
      localStorage.setItem('uno_erp_user_session', meta.originalSessionJson);
    }
    sessionStorage.removeItem('mydmc_impersonation');
    window.dispatchEvent(new CustomEvent('mydmc-impersonation-changed'));
    window.location.href = '/platform/tenants';
  };

  return (
    <div
      data-testid="superadmin-impersonation-banner"
      className="sticky top-0 z-[70] w-full bg-rose-600 text-white px-4 py-2 text-xs font-semibold flex flex-wrap items-center justify-between gap-2 shadow-md"
    >
      <div className="flex items-center gap-2 min-w-0">
        <ShieldAlert className="w-4 h-4 shrink-0" />
        <span className="truncate">
          IMPERSONATING: <strong>{meta.tenantDisplayName}</strong> ({meta.tenantSlug}) — Ticket/Reason: {meta.reason}
        </span>
      </div>
      <div className="flex items-center gap-3 shrink-0">
        <span className="inline-flex items-center gap-1 bg-rose-700/80 px-2 py-0.5 rounded-full font-mono">
          <Clock className="w-3 h-3" /> {remaining || '30:00'}
        </span>
        <button
          type="button"
          onClick={exitImpersonation}
          className="inline-flex items-center gap-1 bg-white text-rose-700 hover:bg-rose-50 px-2.5 py-1 rounded-lg font-bold transition-colors cursor-pointer"
        >
          <LogOut className="w-3 h-3" /> Exit Impersonation
        </button>
      </div>
    </div>
  );
}
