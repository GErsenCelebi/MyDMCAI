"use client";

import { useState, useEffect, useCallback, useMemo } from 'react';
import { useAuth } from '@/context/AuthContext';
import {
  getAuthHeaders,
  canEditProjects as checkCanEditProjects,
  canEditTours as checkCanEditTours,
  canEditMasterData as checkCanEditMasterData,
  canViewAuditLogs as checkCanViewAuditLogs,
  canManageUsers as checkCanManageUsers,
  canDeleteProjects as checkCanDeleteProjects,
  canDeleteTours as checkCanDeleteTours,
} from '@/lib/auth';
import { getApiUrl } from '@/lib/apiConfig';

export interface RolePermissionRecord {
  id?: number;
  roleName: string;
  screenKey: string;
  canView: boolean;
  canEntry: boolean;
  canUpdate: boolean;
  canDelete: boolean;
}

export type ScreenPermissionAction = 'view' | 'entry' | 'update' | 'delete';

export interface IdentityContextValue {
  userId: number | null;
  email: string | null;
  name: string | null;
  role: string;
  guideId: number | null;
  tenantId: string;
  isAuthenticated: boolean;
  isLoading: boolean;
  isAdmin: boolean;
  isManager: boolean;
  isTourAdmin: boolean;
  isAccountant: boolean;
  isGuide: boolean;
  canAccessReports: boolean;
  canEditProjects: boolean;
  canEditTours: boolean;
  canEditFinances: boolean;
  canEditMasterData: boolean;
  canViewAuditLogs: boolean;
  canManageUsers: boolean;
  canDeleteProjects: boolean;
  canDeleteTours: boolean;
  canManageFeatureFlags: boolean;
  permissions: RolePermissionRecord[];
  hasScreenAccess: (screenKey: string, action?: ScreenPermissionAction) => boolean;
  refreshPermissions: () => Promise<void>;
}

interface DecodedTokenClaims {
  userId: number | null;
  tenantId: string | null;
}

function decodeBase64UrlPayload(token?: string | null): DecodedTokenClaims {
  if (!token || token.startsWith('local-session-')) {
    return { userId: null, tenantId: null };
  }
  try {
    const parts = token.split('.');
    // Support both 2-part HMAC-SHA256 tokens (payload.sig) and 3-part JWTs (header.payload.sig)
    const payloadSegment = parts.length === 3 ? parts[1] : parts.length === 2 ? parts[0] : null;
    if (!payloadSegment) return { userId: null, tenantId: null };

    const base64 = payloadSegment.replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4);
    const jsonStr = typeof atob === 'function' ? atob(padded) : '';
    if (!jsonStr) return { userId: null, tenantId: null };

    const claims = JSON.parse(jsonStr) as Record<string, unknown>;
    const rawId = claims.uid ?? claims.userId ?? claims.UserId ?? claims.sub ?? claims.nameid;
    const parsedId = rawId !== undefined && rawId !== null ? Number(rawId) : NaN;
    const rawTenant = claims.tenantId ?? claims.TenantId ?? claims.tid;

    return {
      userId: Number.isFinite(parsedId) ? parsedId : null,
      tenantId: typeof rawTenant === 'string' && rawTenant.trim() ? rawTenant.trim() : null,
    };
  } catch {
    return { userId: null, tenantId: null };
  }
}

function normalizePermission(raw: Record<string, unknown>): RolePermissionRecord | null {
  const roleName = String(raw.roleName ?? raw.RoleName ?? '').trim();
  const screenKey = String(raw.screenKey ?? raw.ScreenKey ?? '').trim();
  if (!roleName || !screenKey) return null;

  return {
    id: typeof raw.id === 'number' ? raw.id : typeof raw.Id === 'number' ? raw.Id : undefined,
    roleName,
    screenKey,
    canView: Boolean(raw.canView ?? raw.CanView ?? false),
    canEntry: Boolean(raw.canEntry ?? raw.CanEntry ?? false),
    canUpdate: Boolean(raw.canUpdate ?? raw.CanUpdate ?? false),
    canDelete: Boolean(raw.canDelete ?? raw.CanDelete ?? false),
  };
}

// Module-level lazy cache shared across components; invalidated on logout
let cachedPermissions: RolePermissionRecord[] | null = null;
let cachedForEmail: string | null = null;
let inFlightPermissionsPromise: Promise<RolePermissionRecord[]> | null = null;

async function fetchRolePermissionsCached(email: string, forceRefresh: boolean = false): Promise<RolePermissionRecord[]> {
  if (!forceRefresh && cachedPermissions !== null && cachedForEmail === email) {
    return cachedPermissions;
  }
  if (!forceRefresh && inFlightPermissionsPromise && cachedForEmail === email) {
    return inFlightPermissionsPromise;
  }

  cachedForEmail = email;
  inFlightPermissionsPromise = (async () => {
    try {
      const res = await fetch(`${getApiUrl()}/rolepermissions`, {
        method: 'GET',
        headers: getAuthHeaders(),
        cache: 'no-store',
      });
      if (!res.ok) {
        return cachedPermissions ?? [];
      }
      const raw = await res.json().catch(() => []);
      const arr = Array.isArray(raw) ? raw : (raw?.value ?? raw?.$values ?? []);
      const normalized: RolePermissionRecord[] = [];
      if (Array.isArray(arr)) {
        arr.forEach((entry) => {
          if (entry && typeof entry === 'object') {
            const parsed = normalizePermission(entry as Record<string, unknown>);
            if (parsed) normalized.push(parsed);
          }
        });
      }
      cachedPermissions = normalized;
      return normalized;
    } catch {
      return cachedPermissions ?? [];
    } finally {
      inFlightPermissionsPromise = null;
    }
  })();

  return inFlightPermissionsPromise;
}

/**
 * Reactive Identity & RBAC Hook (`#119` / `GAP-14`).
 *
 * Layered over `useAuth()` from `AuthContext` (preserving global token DI,
 * cross-tab sync, and 2-part HMAC-SHA256 sessions) plus lazy-cached
 * `GET /api/rolepermissions` DB matrix hydration when authenticated.
 */
export function useIdentity(): IdentityContextValue {
  const { user, isAuthenticated, isLoading } = useAuth();
  const [allPermissions, setAllPermissions] = useState<RolePermissionRecord[]>(
    () => (user?.email && cachedForEmail === user.email && cachedPermissions ? cachedPermissions : [])
  );

  // Clear module cache on logout events
  useEffect(() => {
    if (typeof window === 'undefined') return;
    const handleLogout = () => {
      cachedPermissions = null;
      cachedForEmail = null;
      inFlightPermissionsPromise = null;
      setAllPermissions([]);
    };
    window.addEventListener('uno-erp-logout', handleLogout);
    return () => window.removeEventListener('uno-erp-logout', handleLogout);
  }, []);

  const refreshPermissions = useCallback(async () => {
    if (!isAuthenticated || !user?.email) {
      setAllPermissions([]);
      return;
    }
    const list = await fetchRolePermissionsCached(user.email, true);
    setAllPermissions(list);
  }, [isAuthenticated, user?.email]);

  useEffect(() => {
    if (isLoading || !isAuthenticated || !user?.email) {
      if (!isAuthenticated) {
        setAllPermissions([]);
      }
      return;
    }

    let cancelled = false;
    void fetchRolePermissionsCached(user.email, false).then((list) => {
      if (!cancelled) {
        setAllPermissions(list);
      }
    });

    return () => {
      cancelled = true;
    };
  }, [isLoading, isAuthenticated, user?.email]);

  const tokenClaims = useMemo(() => decodeBase64UrlPayload(user?.token), [user?.token]);

  const role = user?.role || 'Guest';
  const normalizedRole = role.toLowerCase();

  const isAdmin = normalizedRole === 'administrator' || normalizedRole === 'admin';
  const isManager = isAdmin || normalizedRole === 'manager';
  const isTourAdmin = isAdmin || normalizedRole === 'touradmin';
  const isAccountant = normalizedRole === 'accountant';
  const isGuide = normalizedRole === 'guide';

  const rolePermissions = useMemo(() => {
    if (!user?.role) return [];
    return allPermissions.filter(
      (p) => p.roleName.toLowerCase() === user.role.toLowerCase()
    );
  }, [allPermissions, user?.role]);

  const hasScreenAccess = useCallback(
    (screenKey: string, action: ScreenPermissionAction = 'view'): boolean => {
      if (!isAuthenticated) return false;
      if (isAdmin) return true;

      const normalizedKey = screenKey.trim().toLowerCase();
      const match = rolePermissions.find(
        (p) => p.screenKey.trim().toLowerCase() === normalizedKey
      );

      if (match) {
        if (action === 'entry') return match.canEntry;
        if (action === 'update') return match.canUpdate;
        if (action === 'delete') return match.canDelete;
        return match.canView;
      }

      // Canonical fallback when DB matrix hasn't seeded a specific screen key
      if (isGuide) {
        return (
          normalizedKey === 'tours' ||
          normalizedKey === 'guide-sales' ||
          normalizedKey === 'guide_portal'
        );
      }
      if (normalizedKey === 'reports' || normalizedKey === 'audit-logs' || normalizedKey === 'auditlogs') {
        return isAdmin || isManager || isAccountant;
      }
      if (normalizedKey === 'master-data' || normalizedKey === 'masterdata' || normalizedKey === 'settings' || normalizedKey === 'feature-flags') {
        return isAdmin || (isAccountant && (normalizedKey === 'master-data' || normalizedKey === 'masterdata'));
      }
      return action === 'delete' ? isAdmin : isManager || isTourAdmin || isAccountant;
    },
    [isAuthenticated, isAdmin, isAccountant, isGuide, isManager, isTourAdmin, rolePermissions]
  );

  const canEditFinances = useMemo(() => {
    if (!isAuthenticated) return false;
    if (isAdmin || isAccountant) return true;
    const financePerm = rolePermissions.find((p) => {
      const k = p.screenKey.toLowerCase();
      return k === 'finance' || k === 'finance & treasury' || k === 'invoices';
    });
    if (financePerm) {
      return financePerm.canUpdate || financePerm.canEntry;
    }
    return isManager || isTourAdmin;
  }, [isAuthenticated, isAdmin, isAccountant, isManager, isTourAdmin, rolePermissions]);

  return {
    userId: tokenClaims.userId,
    email: user?.email ?? null,
    name: user?.name ?? null,
    role,
    guideId: user?.guideId ?? null,
    tenantId: tokenClaims.tenantId || 'UNO-CENTRAL-01',
    isAuthenticated,
    isLoading,
    isAdmin,
    isManager,
    isTourAdmin,
    isAccountant,
    isGuide,
    canAccessReports: isAuthenticated && (isAdmin || isManager || isAccountant),
    canEditProjects: checkCanEditProjects(user?.role),
    canEditTours: checkCanEditTours(user?.role),
    canEditFinances,
    canEditMasterData: checkCanEditMasterData(user?.role),
    canViewAuditLogs: checkCanViewAuditLogs(user?.role),
    canManageUsers: checkCanManageUsers(user?.role),
    canDeleteProjects: checkCanDeleteProjects(user?.role),
    canDeleteTours: checkCanDeleteTours(user?.role),
    canManageFeatureFlags: isAuthenticated && isAdmin,
    permissions: rolePermissions,
    hasScreenAccess,
    refreshPermissions,
  };
}
