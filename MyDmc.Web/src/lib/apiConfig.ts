export const GATEWAY_MODE_STORAGE_KEY = 'uno_erp_use_gateway';
export const GATEWAY_URL_STORAGE_KEY = 'uno_erp_gateway_url';

function normalizeApiBaseUrl(rawUrl: string): string {
  const trimmed = rawUrl.trim().replace(/\/+$/, '');
  if (!trimmed) return '';
  return trimmed.toLowerCase().endsWith('/api') ? trimmed : `${trimmed}/api`;
}

/**
 * Returns the configured YARP API Gateway base URL (normalized with `/api`),
 * reading first from runtime `localStorage['uno_erp_gateway_url']` and falling back
 * to `NEXT_PUBLIC_GATEWAY_URL`. Returns `null` when no gateway URL is configured.
 */
export const getGatewayUrl = (): string | null => {
  if (typeof window !== 'undefined') {
    try {
      const stored = window.localStorage.getItem(GATEWAY_URL_STORAGE_KEY);
      if (stored && stored.trim()) {
        return normalizeApiBaseUrl(stored);
      }
    } catch {
      // Ignore storage access errors in restricted contexts
    }
  }

  const envGateway = process.env.NEXT_PUBLIC_GATEWAY_URL;
  if (envGateway && envGateway.trim()) {
    return normalizeApiBaseUrl(envGateway);
  }

  return null;
};

/**
 * Returns `true` when runtime YARP Gateway routing has been explicitly activated
 * (`localStorage.getItem('uno_erp_use_gateway') === 'true'`) AND a gateway URL is configured.
 */
export const isGatewayModeActive = (): boolean => {
  if (typeof window === 'undefined') return false;
  try {
    if (window.localStorage.getItem(GATEWAY_MODE_STORAGE_KEY) !== 'true') {
      return false;
    }
    return Boolean(getGatewayUrl());
  } catch {
    return false;
  }
};

/**
 * Helper to toggle runtime YARP Gateway routing for client-side API calls.
 */
export const setGatewayMode = (enabled: boolean, gatewayUrl?: string): void => {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.setItem(GATEWAY_MODE_STORAGE_KEY, enabled ? 'true' : 'false');
    if (gatewayUrl !== undefined) {
      if (gatewayUrl.trim()) {
        window.localStorage.setItem(GATEWAY_URL_STORAGE_KEY, gatewayUrl.trim());
      } else {
        window.localStorage.removeItem(GATEWAY_URL_STORAGE_KEY);
      }
    }
  } catch {
    // Ignore storage access errors
  }
};

export const getApiUrl = (): string => {
  if (isGatewayModeActive()) {
    const gatewayUrl = getGatewayUrl();
    if (gatewayUrl) {
      return gatewayUrl;
    }
  }

  if (process.env.NEXT_PUBLIC_API_URL) {
    return process.env.NEXT_PUBLIC_API_URL;
  }
  if (typeof window !== 'undefined') {
    // Relative API endpoint for Production deployment behind IIS / reverse proxy
    const origin = window.location.origin;
    if (origin.includes('localhost:8000') || origin.includes('127.0.0.1:8000') || origin.includes('localhost:3000') || origin.includes('127.0.0.1:3000')) {
      return 'http://localhost:8001/api';
    }
    return `${origin}/api`;
  }
  return 'http://localhost:8001/api';
};

export const API_BASE_URL = getApiUrl();

