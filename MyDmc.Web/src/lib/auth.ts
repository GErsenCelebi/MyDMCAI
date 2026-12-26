export interface UserSession {
  email: string;
  name: string;
  role: string;
  guideId?: number | null;
  tenantId?: number;
  tenantSlug?: string;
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

export function getSelectedTenantSlug(): string | null {
  if (typeof window === 'undefined') return null;
  try {
    const val = localStorage.getItem(SELECTED_TENANT_SLUG_KEY);
    return val && val.trim().length > 0 ? val.trim().toLowerCase() : null;
  } catch {
    return null;
  }
}

export function setSelectedTenantSlug(slug: string | null): void {
  if (typeof window === 'undefined') return;
  try {
    if (slug && slug.trim().length > 0) {
      localStorage.setItem(SELECTED_TENANT_SLUG_KEY, slug.trim().toLowerCase());
    } else {
      localStorage.removeItem(SELECTED_TENANT_SLUG_KEY);
    }
  } catch {
    // ignore storage errors
  }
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

const AUTH_KEY = 'uno_erp_user_session';

import { getApiUrl } from '@/lib/apiConfig';

export async function authenticateUserAsync(emailInput: string, passwordInput: string, tenantSlug?: string): Promise<{ success: boolean; user?: UserSession; error?: string }> {
  try {
    const resolvedSlug = (tenantSlug || getSelectedTenantSlug() || '').trim().toLowerCase();
    const reqHeaders: Record<string, string> = { 'Content-Type': 'application/json' };
    if (resolvedSlug) {
      reqHeaders['X-Tenant-Slug'] = resolvedSlug;
    }
    const res = await fetch(`${getApiUrl()}/auth/login`, {
      method: 'POST',
      headers: reqHeaders,
      body: JSON.stringify({ email: emailInput, password: passwordInput })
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
          token: token,
          loginTime: data.user.loginTime || new Date().toISOString()
        };
        if (typeof window !== 'undefined') {
          localStorage.setItem(AUTH_KEY, JSON.stringify(session));
          if (sessionSlug) {
            setSelectedTenantSlug(sessionSlug);
          }
          document.cookie = `uno_session=1; path=/; max-age=2592000; SameSite=Lax`;
          if (token) {
            document.cookie = `uno_token=${token}; path=/; max-age=2592000; SameSite=Lax`;
          }
        }
        return { success: true, user: session };
      }
    } else if (res.status === 401 || res.status === 400) {
      const errData = await res.json().catch(() => null);
      return {
        success: false,
        error: errData?.error || 'Invalid username or password. Please check your credentials.'
      };
    }
  } catch (err) {
    console.warn('Backend DB auth offline, falling back to local user store:', err);
  }

  // Fallback to local store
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
    localStorage.setItem(AUTH_KEY, JSON.stringify(session));
    document.cookie = `uno_session=1; path=/; max-age=2592000; SameSite=Lax`;
    if (fallbackToken) {
      document.cookie = `uno_token=${fallbackToken}; path=/; max-age=2592000; SameSite=Lax`;
    }
  }

  return { success: true, user: session };
}

export function getCurrentUser(): UserSession | null {
  if (typeof window === 'undefined') return null;
  const stored = localStorage.getItem(AUTH_KEY);
  if (!stored) return null;
  try {
    const parsed = JSON.parse(stored) as UserSession;
    if (!parsed || !parsed.email) return null;
    if (!parsed.token) {
      const isLocalhost = window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1';
      if (isLocalhost) {
        parsed.token = `local-session-${btoa(parsed.email)}`;
        localStorage.setItem(AUTH_KEY, JSON.stringify(parsed));
      } else {
        localStorage.removeItem(AUTH_KEY);
        document.cookie = `uno_session=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
        document.cookie = `uno_token=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
        return null;
      }
    }
    if (typeof document !== 'undefined' && !document.cookie.includes('uno_token=')) {
      document.cookie = `uno_token=${parsed.token}; path=/; max-age=2592000; SameSite=Lax`;
    }
    return parsed;
  } catch {
    return null;
  }
}

export function logoutUser(): void {
  if (typeof window !== 'undefined') {
    localStorage.removeItem(AUTH_KEY);
    document.cookie = `uno_session=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
    document.cookie = `uno_token=; path=/; expires=Thu, 01 Jan 1970 00:00:00 GMT`;
  }
}

export function isAuthenticated(): boolean {
  return getCurrentUser() !== null;
}
