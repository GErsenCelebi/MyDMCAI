export interface UserSession {
  email: string;
  name: string;
  role: string;
  guideId?: number | null;
  tenantId?: number;
  tenantSlug?: string;
  smartAgentName?: string;
  isPlatformLogin?: boolean;
  token?: string | null;
  loginTime: string;
}

export const ALLOWED_USERS = [
  {
    email: 'evren@uno-dmc.cz',
    password: 'FenerliDerya@1907',
    name: 'Evren',
    role: 'Administrator'
  },
  {
    email: 'gersencelebi@gmail.com',
    password: 'FenerliErsen@1907',
    name: 'G. Ersen Çelebi',
    role: 'Administrator'
  },
  {
    email: 'tuana@uno-dmc.cz',
    password: 'medCezir@1993',
    name: 'Tuana',
    role: 'TourAdmin'
  },
  {
    email: 'deniz.evren@uno-dmc.cz',
    password: 'FenerliDeniz@1907',
    name: 'Deniz Evren',
    role: 'Manager'
  },
  {
    email: 'guideersen@uno-dmc.cz',
    password: 'Guide123',
    name: 'Guide Ersen',
    role: 'Guide',
    guideId: 6022
  }
];

// RBAC Permissions System Helpers
export type UserRole = 'Administrator' | 'TourAdmin' | 'Manager' | 'Accountant' | 'Guide';

export function isGuide(role?: string): boolean {
  return role === 'Guide';
}

export function isAccountant(role?: string): boolean {
  return role === 'Accountant';
}

export function canEditProjects(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator' || role === 'Manager' || role === 'Accountant';
}

export function canEditTours(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator' || role === 'TourAdmin';
}

export function canEditMasterData(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator' || role === 'Accountant';
}

export function canViewAuditLogs(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator' || role === 'Manager' || role === 'Accountant';
}

export function canManageUsers(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator';
}

export function canDeleteProjects(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator';
}

export function canDeleteTours(role?: string): boolean {
  if (!role) return false;
  return role === 'Administrator';
}

export const SELECTED_TENANT_SLUG_KEY = 'mydmc_selected_tenant_slug';

export function isLoginPath(pathname?: string | null): boolean {
  if (!pathname) return false;
  const clean = pathname.split('?')[0].replace(/\/+$/, '') || '/';
  if (clean === '/login' || clean === '/platform/login') return true;
  return /^\/[a-zA-Z0-9\-_]+\/login$/.test(clean);
}

export function isPublicLandingPath(pathname?: string | null): boolean {
  if (!pathname) return false;
  const clean = pathname.split('?')[0].replace(/\/+$/, '') || '/';
  if (clean === '/') return true;
  return /^\/[a-zA-Z0-9\-_]+\/(welcome|landing)$/i.test(clean);
}

export function extractLandingSlug(pathname?: string | null): string | null {
  if (!pathname) return null;
  const clean = pathname.split('?')[0].replace(/\/+$/, '') || '/';
  const match = clean.match(/^\/([a-zA-Z0-9\-_]+)\/(welcome|landing)$/i);
  if (match && match[1]) return match[1].toLowerCase();
  return null;
}

export function extractLoginSlug(pathname?: string | null): { mode: 'platform' | 'tenant' | 'legacy'; slug: string | null } {
  if (!pathname) return { mode: 'legacy', slug: null };
  const clean = pathname.split('?')[0].replace(/\/+$/, '') || '/';
  if (clean === '/platform/login') return { mode: 'platform', slug: null };
  if (clean === '/login') return { mode: 'legacy', slug: null };
  const match = clean.match(/^\/([a-zA-Z0-9\-_]+)\/login$/);
  if (match && match[1]) return { mode: 'tenant', slug: match[1].toLowerCase() };
  return { mode: 'legacy', slug: null };
}

export function getLoginRedirectUrl(fallbackSlug?: string | null, isPlatform?: boolean): string {
  if (isPlatform) return '/platform/login';
  const slug = (fallbackSlug || getSelectedTenantSlug() || '').trim().toLowerCase();
  if (slug && slug !== 'platform') return `/${slug}/login`;
  return '/platform/login';
}

export function getSelectedTenantSlug(): string | null {
  if (typeof window === 'undefined') return null;
  try {
    const val = sessionStorage.getItem(SELECTED_TENANT_SLUG_KEY);
    return val && val.trim().length > 0 ? val.trim().toLowerCase() : null;
  } catch {
    return null;
  }
}

export function setSelectedTenantSlug(slug: string | null): void {
  if (typeof window === 'undefined') return;
  try {
    if (slug && slug.trim().length > 0) {
      sessionStorage.setItem(SELECTED_TENANT_SLUG_KEY, slug.trim().toLowerCase());
    } else {
      sessionStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
    }
    // Remove any legacy shared localStorage value so other tabs are never polluted
    localStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
  } catch {
    // ignore storage errors
  }
}

export function syncActiveTabCookie(token?: string | null): void {
  if (typeof document === 'undefined' || !token) return;
  document.cookie = `mydmc_session=1; path=/; max-age=2592000; SameSite=Lax`;
  document.cookie = `mydmc_token=${token}; path=/; max-age=2592000; SameSite=Lax`;
}

export function getAuthHeaders(): Record<string, string> {
  const user = getCurrentUser();
  if (!user) return {};
  const safeName = user.name ? encodeURIComponent(user.name) : '';
  const headers: Record<string, string> = {
    'X-User-Role': user.role || '',
    'X-User-Name': safeName,
    'X-User-Email': user.email || ''
  };
  const activeSlug = user.tenantSlug || getSelectedTenantSlug();
  if (activeSlug) {
    headers['X-Tenant-Slug'] = activeSlug;
  }
  if (user.guideId) {
    headers['X-User-Guide-Id'] = user.guideId.toString();
  }
  if (user.token) {
    headers['Authorization'] = `Bearer ${user.token}`;
    headers['X-Auth-Token'] = user.token;
  }
  return headers;
}

export const AUTH_KEY = 'mydmc_user_session';

import { getApiUrl } from '@/lib/apiConfig';

export async function authenticateUserAsync(
  emailInput: string,
  passwordInput: string,
  tenantSlug?: string,
  isPlatformLogin?: boolean
): Promise<{ success: boolean; user?: UserSession; error?: string }> {
  try {
    const resolvedSlug = isPlatformLogin ? '' : (tenantSlug || '').trim().toLowerCase();
    const reqHeaders: Record<string, string> = { 'Content-Type': 'application/json' };
    if (resolvedSlug) {
      reqHeaders['X-Tenant-Slug'] = resolvedSlug;
    }
    const res = await fetch(`${getApiUrl()}/auth/login`, {
      method: 'POST',
      headers: reqHeaders,
      body: JSON.stringify({
        email: emailInput,
        password: passwordInput,
        tenantSlug: resolvedSlug || undefined,
        isPlatformLogin: Boolean(isPlatformLogin)
      })
    });
    if (res.ok) {
      const data = await res.json();
      if (data.success && data.user) {
        const isLocalhost = typeof window !== 'undefined' && (window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1');
        const token = data.token || data.user.token || (isLocalhost ? `local-session-${btoa(data.user.email)}` : null);
        const sessionSlug = data.user.tenantSlug || resolvedSlug || undefined;
        const session: UserSession = {
          email: data.user.email,
          name: data.user.name,
          role: data.user.role,
          guideId: data.user.guideId || null,
          tenantId: data.user.tenantId || 1,
          tenantSlug: sessionSlug,
          smartAgentName: data.user.smartAgentName || undefined,
          isPlatformLogin: Boolean(data.user.isPlatformLogin ?? isPlatformLogin),
          token: token,
          loginTime: data.user.loginTime || new Date().toISOString()
        };
        if (typeof window !== 'undefined') {
          sessionStorage.setItem(AUTH_KEY, JSON.stringify(session));
          try {
            localStorage.removeItem(AUTH_KEY);
            localStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
          } catch {}
          if (sessionSlug) {
            setSelectedTenantSlug(sessionSlug);
          } else if (isPlatformLogin) {
            setSelectedTenantSlug(null);
          }
          syncActiveTabCookie(token);
        }
        return { success: true, user: session };
      }
    } else if (res.status === 401 || res.status === 400 || res.status === 403 || res.status === 404) {
      const errData = await res.json().catch(() => null);
      return {
        success: false,
        error: errData?.error || 'Invalid username or password. Please check your credentials.'
      };
    }
  } catch (err) {
    console.warn('Backend DB auth offline, falling back to local user store:', err);
  }

  // Only allow offline fallback for legacy login without explicit tenant/platform lock
  if (isPlatformLogin || tenantSlug) {
    return {
      success: false,
      error: 'Authentication server is unreachable. Please try again.'
    };
  }
  return authenticateUser(emailInput, passwordInput);
}

export function authenticateUser(emailInput: string, passwordInput: string): { success: boolean; user?: UserSession; error?: string } {
  const emailClean = emailInput.trim().toLowerCase();
  const passClean = passwordInput.trim();

  const found = ALLOWED_USERS.find(
    u => (u.email.toLowerCase() === emailClean || u.email.split('@')[0].toLowerCase() === emailClean) && u.password === passClean
  );

  if (!found) {
    return {
      success: false,
      error: 'Invalid username or password. Please check your credentials.'
    };
  }

  const isLocalhost = typeof window !== 'undefined' && (window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1');
  const fallbackToken = isLocalhost ? `local-session-${btoa(found.email)}` : null;

  const session: UserSession = {
    email: found.email,
    name: found.name,
    role: found.role,
    guideId: (found as any).guideId || null,
    token: fallbackToken,
    loginTime: new Date().toISOString()
  };

  if (typeof window !== 'undefined') {
    sessionStorage.setItem(AUTH_KEY, JSON.stringify(session));
    try {
      localStorage.removeItem(AUTH_KEY);
      localStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
    } catch {}
    syncActiveTabCookie(fallbackToken);
  }

  return { success: true, user: session };
}

export function getCurrentUser(): UserSession | null {
  if (typeof window === 'undefined') return null;
  const stored = sessionStorage.getItem(AUTH_KEY);
  if (!stored) return null;
  try {
    const parsed = JSON.parse(stored) as UserSession;
    if (!parsed || !parsed.email) return null;
    if (!parsed.token) {
      const isLocalhost = window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1';
      if (isLocalhost) {
        parsed.token = `local-session-${btoa(parsed.email)}`;
        sessionStorage.setItem(AUTH_KEY, JSON.stringify(parsed));
      } else {
        sessionStorage.removeItem(AUTH_KEY);
        return null;
      }
    }
    return parsed;
  } catch {
    return null;
  }
}

export function logoutUser(): void {
  if (typeof window !== 'undefined') {
    let tabToken: string | null = null;
    try {
      const raw = sessionStorage.getItem(AUTH_KEY);
      if (raw) {
        const parsed = JSON.parse(raw) as UserSession;
        tabToken = parsed?.token || null;
      }
    } catch {}

    sessionStorage.removeItem(AUTH_KEY);
    sessionStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
    try {
      localStorage.removeItem(AUTH_KEY);
      localStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
    } catch {}

    const cookieStr = typeof document !== 'undefined' ? document.cookie : '';
    const hasNoTokenCookie = !cookieStr.includes('mydmc_token=');
    const cookieMatchesThisTab = Boolean(tabToken && cookieStr.includes(`mydmc_token=${tabToken}`));
    if (hasNoTokenCookie || cookieMatchesThisTab) {
      document.cookie = `mydmc_session=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
      document.cookie = `mydmc_token=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
    }
  }
}

export function isAuthenticated(): boolean {
  return getCurrentUser() !== null;
}
