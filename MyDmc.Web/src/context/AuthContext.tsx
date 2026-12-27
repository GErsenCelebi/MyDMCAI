"use client";

import React, { createContext, useContext, useState, useEffect, useCallback, ReactNode } from 'react';
import { useRouter, usePathname } from 'next/navigation';
import { 
  UserSession, 
  getCurrentUser, 
  getAuthHeaders,
  getSelectedTenantSlug,
  isLoginPath,
  getLoginRedirectUrl,
  authenticateUserAsync, 
  logoutUser, 
  syncActiveTabCookie,
  isAuthenticated as checkIsAuthenticated 
} from '@/lib/auth';

export interface AuthContextType {
  user: UserSession | null;
  isAuthenticated: boolean;
  isLoading: boolean;
  login: (email: string, pass: string, tenantSlug?: string, isPlatformLogin?: boolean) => Promise<{ success: boolean; user?: UserSession; error?: string }>;
  logout: () => void;
  hasRole: (...roles: string[]) => boolean;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

type UnoWindowWithAuth = Window & {
  __unoOriginalFetch?: typeof window.fetch;
  __unoAuthFetchInstalled?: boolean;
};

let lastAuthExpiredEventAt = 0;

/**
 * Installs the global window.fetch interceptor synchronously once per window.
 * Running synchronously before child components mount prevents child useEffect
 * hooks from firing unauthenticated /api/ calls on initial load or hard refresh.
 */
function ensureGlobalAuthFetchInstalled(): void {
  if (typeof window === 'undefined') return;
  const win = window as UnoWindowWithAuth;
  if (win.__unoAuthFetchInstalled) return;

  const originalFetch = win.__unoOriginalFetch || window.fetch.bind(window);
  win.__unoOriginalFetch = originalFetch;
  win.__unoAuthFetchInstalled = true;

  window.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
    const urlStr = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    const lowerUrl = (urlStr || '').toLowerCase();
    const isApiCall = Boolean(urlStr && (urlStr.includes('/api/') || urlStr.startsWith('/api')));
    const isProtectedApiRequest = Boolean(
      isApiCall &&
        !lowerUrl.includes('/api/auth/login') &&
        !lowerUrl.includes('/api/health') &&
        !lowerUrl.includes('/api/tenant/bootstrap') &&
        !lowerUrl.includes('/api/tenant/directory') &&
        !lowerUrl.includes('/api/tenant/logo')
    );

    if (
      isApiCall &&
      !lowerUrl.includes('/api/tenant/directory') &&
      !lowerUrl.includes('/api/tenant/bootstrap/by-slug/') &&
      !lowerUrl.includes('/api/health') &&
      !lowerUrl.includes('/api/tenant/logo')
    ) {
      try {
        const mergedHeaders = new Headers(init?.headers || (input instanceof Request ? input.headers : undefined));
        const isLoginCall = lowerUrl.includes('/api/auth/login');
        if (isProtectedApiRequest) {
          const authHeaders = getAuthHeaders();
          for (const [k, v] of Object.entries(authHeaders)) {
            if (!mergedHeaders.has(k)) {
              mergedHeaders.set(k, v);
            }
          }
        }
        const selectedSlug = getSelectedTenantSlug();
        if (!isLoginCall && selectedSlug && !mergedHeaders.has('X-Tenant-Slug')) {
          mergedHeaders.set('X-Tenant-Slug', selectedSlug);
        }
        init = { ...init, headers: mergedHeaders };
      } catch {
        // Proceed with standard fetch if header injection fails
      }
    }

    const response = await originalFetch(input, init);

    if (isProtectedApiRequest && response.status === 403 && !isLoginPath(window.location.pathname)) {
      try {
        const cloned = response.clone();
        const body = await cloned.json();
        if (body?.code === 'TenantBoundaryViolation') {
          window.dispatchEvent(
            new CustomEvent('mydmc-tenant-boundary-violation', {
              detail: { url: urlStr, status: 403, body }
            })
          );
        }
      } catch {
        // Ignore non-JSON 403 responses
      }
    }

    if (isProtectedApiRequest && response.status === 401 && !isLoginPath(window.location.pathname)) {
      const now = Date.now();
      if (now - lastAuthExpiredEventAt > 3000) {
        lastAuthExpiredEventAt = now;
        window.dispatchEvent(
          new CustomEvent('uno-erp-auth-expired', {
            detail: { url: urlStr, status: 401 }
          })
        );
      }
    }

    return response;
  };
}

if (typeof window !== 'undefined') {
  ensureGlobalAuthFetchInstalled();
}

export function AuthProvider({ children }: { children: ReactNode }) {
  ensureGlobalAuthFetchInstalled();

  const [user, setUser] = useState<UserSession | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const router = useRouter();

  // Initialize per-tab session and event listeners on mount
  useEffect(() => {
    try {
      const activeUser = getCurrentUser();
      setUser(activeUser);
      if (activeUser?.token) {
        syncActiveTabCookie(activeUser.token);
      }
    } catch (err) {
      console.error('Failed to load user session:', err);
      setUser(null);
    } finally {
      setIsLoading(false);
    }

    // Keep the shared auth cookie aligned only with the currently focused tab (never hijack other tabs)
    const syncFocusedTabCookie = () => {
      if (typeof document !== 'undefined' && document.visibilityState === 'hidden') return;
      const active = getCurrentUser();
      if (active?.token) {
        syncActiveTabCookie(active.token);
      }
    };

    const handleAuthExpired = () => {
      const prior = getCurrentUser();
      const targetLogin = getLoginRedirectUrl(prior?.tenantSlug || getSelectedTenantSlug(), prior?.isPlatformLogin);
      logoutUser();
      if (!isLoginPath(window.location.pathname)) {
        const currentTarget = window.location.pathname + window.location.search;
        window.location.replace(`${targetLogin}?expired=1&redirect=${encodeURIComponent(currentTarget)}`);
      } else {
        setUser(null);
      }
    };

    const handleTenantMismatch = () => {
      const prior = getCurrentUser();
      const targetLogin = getLoginRedirectUrl(prior?.tenantSlug || getSelectedTenantSlug(), prior?.isPlatformLogin);
      logoutUser();
      if (!isLoginPath(window.location.pathname)) {
        window.location.replace(`${targetLogin}?tenantMismatch=1`);
      } else {
        setUser(null);
      }
    };

    window.addEventListener('focus', syncFocusedTabCookie);
    document.addEventListener('visibilitychange', syncFocusedTabCookie);
    window.addEventListener('uno-erp-auth-expired', handleAuthExpired);
    window.addEventListener('mydmc-tenant-boundary-violation', handleTenantMismatch);

    return () => {
      window.removeEventListener('focus', syncFocusedTabCookie);
      document.removeEventListener('visibilitychange', syncFocusedTabCookie);
      window.removeEventListener('uno-erp-auth-expired', handleAuthExpired);
      window.removeEventListener('mydmc-tenant-boundary-violation', handleTenantMismatch);
    };
  }, [router]);

  const login = useCallback(async (email: string, pass: string, tenantSlug?: string, isPlatformLogin?: boolean) => {
    const result = await authenticateUserAsync(email, pass, tenantSlug, isPlatformLogin);
    if (result.success && result.user) {
      setUser(result.user);
      if (typeof window !== 'undefined') {
        window.dispatchEvent(new CustomEvent('mydmc-auth-login', {
          detail: {
            tenantSlug: result.user.tenantSlug || tenantSlug || '',
            isPlatformLogin: Boolean(result.user.isPlatformLogin ?? isPlatformLogin)
          }
        }));
      }
      return result;
    }
    return result;
  }, []);

  const logout = useCallback(() => {
    const targetLogin = getLoginRedirectUrl(
      user?.tenantSlug || getSelectedTenantSlug(),
      Boolean(user?.isPlatformLogin)
    );
    if (typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent('uno-erp-logout'));
    }
    logoutUser();
    if (typeof window !== 'undefined') {
      window.location.replace(targetLogin);
    } else {
      setUser(null);
      router.replace(targetLogin);
    }
  }, [router, user]);

  const hasRole = useCallback((...roles: string[]) => {
    if (!user || !user.role) return false;
    return roles.map(r => r.toLowerCase()).includes(user.role.toLowerCase());
  }, [user]);

  const value: AuthContextType = {
    user,
    isAuthenticated: !!user,
    isLoading,
    login,
    logout,
    hasRole
  };

  return (
    <AuthContext.Provider value={value}>
      {children}
    </AuthContext.Provider>
  );
}

/**
 * Custom hook to inject Authentication service into any component or module
 */
export function useAuth(): AuthContextType {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider. Ensure module is wrapped in AuthProvider.');
  }
  return context;
}

/**
 * Dependency Injection Higher-Order Component (HOC) for module-level route protection
 * Enforces strict authentication and role-based access for any wrapped page or module.
 */
export function withAuth<P extends object>(
  WrappedComponent: React.ComponentType<P>,
  options?: { roles?: string[]; redirectTo?: string }
) {
  return function ProtectedRoute(props: P) {
    const { user, isAuthenticated, isLoading, hasRole } = useAuth();
    const router = useRouter();
    const pathname = usePathname();

    useEffect(() => {
      if (!isLoading) {
        if (!isAuthenticated) {
          const baseLogin = getLoginRedirectUrl(getSelectedTenantSlug(), false);
          const redirectUrl = pathname ? `${baseLogin}?redirect=${encodeURIComponent(pathname)}` : baseLogin;
          router.replace(redirectUrl);
        } else if (options?.roles && options.roles.length > 0 && !hasRole(...options.roles)) {
          // If guide tries to access non-tour pages, route to /tours
          if (user?.role === 'Guide') {
            router.replace('/tours');
          } else {
            router.replace(options.redirectTo || '/dashboard');
          }
        }
      }
    }, [isLoading, isAuthenticated, hasRole, router, pathname, user]);

    if (isLoading) {
      return (
        <div className="flex h-screen w-full items-center justify-center bg-[#0B0F19]">
          <div className="flex flex-col items-center gap-3">
            <div className="w-10 h-10 border-4 border-blue-500 border-t-transparent rounded-full animate-spin"></div>
            <p className="text-slate-400 text-sm font-medium animate-pulse">Verifying secure session...</p>
          </div>
        </div>
      );
    }

    if (!isAuthenticated) {
      return null;
    }

    if (options?.roles && options.roles.length > 0 && !hasRole(...options.roles)) {
      return null;
    }

    return <WrappedComponent {...props} />;
  };
}

/**
 * Declarative component for injecting authentication requirements into any part of a view
 */
export function RequireAuth({
  children,
  roles,
  fallback = null
}: {
  children: ReactNode;
  roles?: string[];
  fallback?: ReactNode;
}) {
  const { isAuthenticated, isLoading, hasRole } = useAuth();

  if (isLoading) {
    return (
      <div className="flex items-center justify-center p-8">
        <div className="w-6 h-6 border-2 border-blue-500 border-t-transparent rounded-full animate-spin"></div>
      </div>
    );
  }

  if (!isAuthenticated) {
    return <>{fallback}</>;
  }

  if (roles && roles.length > 0 && !hasRole(...roles)) {
    return <>{fallback}</>;
  }

  return <>{children}</>;
}
