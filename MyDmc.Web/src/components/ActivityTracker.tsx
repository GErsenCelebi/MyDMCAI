"use client";

import { useEffect, useRef } from 'react';
import { usePathname } from 'next/navigation';
import { useAuth } from '@/context/AuthContext';
import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';

const API = getApiUrl();
const IDLE_TIMEOUT_MS = 10 * 60 * 1000; // 10 minutes idle threshold (Boss confirmed)
const HEARTBEAT_INTERVAL_MS = 60 * 1000; // 60-second heartbeat
const INTERACTION_THROTTLE_MS = 5 * 1000;
const SESSION_KEY_STORAGE = 'uno_erp_activity_session_key';

function getOrCreateSessionKey(): string {
  if (typeof window === 'undefined') return 'ssr';
  try {
    let key = sessionStorage.getItem(SESSION_KEY_STORAGE);
    if (!key) {
      const rand =
        typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
          ? crypto.randomUUID()
          : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
      key = `web-${rand}`;
      sessionStorage.setItem(SESSION_KEY_STORAGE, key);
    }
    return key;
  } catch {
    return `web-${Date.now()}`;
  }
}

function detectDeviceType(): 'Mobile' | 'Tablet' | 'Desktop' {
  if (typeof window === 'undefined') return 'Desktop';
  const w = window.innerWidth;
  if (w < 768) return 'Mobile';
  if (w < 1024) return 'Tablet';
  return 'Desktop';
}

function getCurrentRouteWithTab(pathname: string | null): string {
  const base = pathname || '/';
  if (typeof window !== 'undefined' && window.location.search) {
    const sp = new URLSearchParams(window.location.search);
    const tab = sp.get('tab');
    if (tab) return `${base}?tab=${tab}`;
  }
  return base;
}

export default function ActivityTracker() {
  const { user, isAuthenticated } = useAuth();
  const pathname = usePathname();
  const lastInteractionRef = useRef<number>(Date.now());
  const lastThrottleUpdateRef = useRef<number>(0);
  const sessionKeyRef = useRef<string>('');
  const routeRef = useRef<string>('/');

  useEffect(() => {
    routeRef.current = getCurrentRouteWithTab(pathname);
  }, [pathname]);

  useEffect(() => {
    if (!isAuthenticated || !user?.email) return;

    sessionKeyRef.current = getOrCreateSessionKey();
    lastInteractionRef.current = Date.now();

    const sendHeartbeat = async () => {
      if (typeof document === 'undefined') return;
      if (document.visibilityState !== 'visible') return;
      if (Date.now() - lastInteractionRef.current > IDLE_TIMEOUT_MS) return;

      const authHeaders = getAuthHeaders();
      if (!authHeaders || Object.keys(authHeaders).length === 0) return;

      try {
        await fetch(`${API}/activity/heartbeat`, {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            ...authHeaders,
          },
          body: JSON.stringify({
            sessionKey: sessionKeyRef.current,
            routePath: getCurrentRouteWithTab(window.location.pathname),
            deviceType: detectDeviceType(),
            clientTimestampUtc: new Date().toISOString(),
          }),
          keepalive: true,
        });
      } catch {
        // Silent telemetry failure: never disturb operational UI
      }
    };

    const sendSessionEnd = () => {
      const authHeaders = getAuthHeaders();
      if (!authHeaders || Object.keys(authHeaders).length === 0) return;
      if (!sessionKeyRef.current) return;

      try {
        fetch(`${API}/activity/end`, {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            ...authHeaders,
          },
          body: JSON.stringify({ sessionKey: sessionKeyRef.current }),
          keepalive: true,
        }).catch(() => {});
      } catch {
        // Ignore on unload
      }
    };

    const markInteraction = () => {
      const now = Date.now();
      if (now - lastThrottleUpdateRef.current >= INTERACTION_THROTTLE_MS) {
        const wasIdle = now - lastInteractionRef.current > IDLE_TIMEOUT_MS;
        lastInteractionRef.current = now;
        lastThrottleUpdateRef.current = now;
        if (wasIdle) {
          sendHeartbeat();
        }
      }
    };

    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        lastInteractionRef.current = Date.now();
        sendHeartbeat();
      }
    };

    const handleExplicitLogout = () => {
      sendSessionEnd();
    };

    const events: (keyof WindowEventMap)[] = ['mousemove', 'mousedown', 'keydown', 'scroll', 'touchstart', 'click'];
    events.forEach(ev => window.addEventListener(ev, markInteraction, { passive: true }));
    document.addEventListener('visibilitychange', handleVisibilityChange);
    window.addEventListener('pagehide', sendSessionEnd);
    window.addEventListener('uno-erp-logout', handleExplicitLogout);

    // Initial heartbeat shortly after mount
    const initialTimer = window.setTimeout(() => {
      sendHeartbeat();
    }, 1500);

    const intervalId = window.setInterval(() => {
      sendHeartbeat();
    }, HEARTBEAT_INTERVAL_MS);

    return () => {
      window.clearTimeout(initialTimer);
      window.clearInterval(intervalId);
      events.forEach(ev => window.removeEventListener(ev, markInteraction));
      document.removeEventListener('visibilitychange', handleVisibilityChange);
      window.removeEventListener('pagehide', sendSessionEnd);
      window.removeEventListener('uno-erp-logout', handleExplicitLogout);
    };
  }, [isAuthenticated, user?.email]);

  // Also record route transition heartbeat when navigating to a new screen
  useEffect(() => {
    if (!isAuthenticated || !user?.email) return;
    lastInteractionRef.current = Date.now();
    const timer = window.setTimeout(() => {
      if (document.visibilityState !== 'visible') return;
      const authHeaders = getAuthHeaders();
      if (!authHeaders || Object.keys(authHeaders).length === 0) return;
      fetch(`${API}/activity/heartbeat`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...authHeaders },
        body: JSON.stringify({
          sessionKey: sessionKeyRef.current || getOrCreateSessionKey(),
          routePath: getCurrentRouteWithTab(pathname),
          deviceType: detectDeviceType(),
          clientTimestampUtc: new Date().toISOString(),
        }),
        keepalive: true,
      }).catch(() => {});
    }, 800);
    return () => window.clearTimeout(timer);
  }, [pathname, isAuthenticated, user?.email]);

  return null;
}
