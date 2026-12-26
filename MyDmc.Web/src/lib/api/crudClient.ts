import { getApiUrl } from '@/lib/apiConfig';
import { getAuthHeaders } from '@/lib/auth';

export interface Identifiable {
  id: number | string;
}

export interface ArchivedHeaderMeta {
  archivedCount: number;
  archivedCompletedCount: number;
  archivedCancelledCount: number;
  archiveCutoffDays: number;
  correlationId: string | null;
}

export interface CrudResponseWithHeaders<T> {
  data: T[];
  headers: Headers;
  archivedMeta: ArchivedHeaderMeta;
  correlationId: string | null;
}

export type QueryParams = Record<string, string | number | boolean | null | undefined>;

export class CrudApiError extends Error {
  public readonly status: number;
  public readonly statusText: string;
  public readonly body?: unknown;
  public readonly correlationId?: string | null;

  constructor(
    message: string,
    status: number,
    statusText: string,
    body?: unknown,
    correlationId?: string | null
  ) {
    super(message);
    this.name = 'CrudApiError';
    this.status = status;
    this.statusText = statusText;
    this.body = body;
    this.correlationId = correlationId;
  }
}

export function generateCorrelationId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  // RFC4122 v4 fallback for environments without crypto.randomUUID
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    const v = c === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

function parseIntHeader(headers: Headers, name: string, fallback: number): number {
  const raw = headers.get(name);
  if (raw === null || raw === undefined || raw.trim() === '') return fallback;
  const parsed = parseInt(raw, 10);
  return Number.isFinite(parsed) ? parsed : fallback;
}

export function extractArchivedHeaderMeta(headers: Headers): ArchivedHeaderMeta {
  return {
    archivedCount: parseIntHeader(headers, 'X-Archived-Count', 0),
    archivedCompletedCount: parseIntHeader(headers, 'X-Archived-Completed-Count', 0),
    archivedCancelledCount: parseIntHeader(headers, 'X-Archived-Cancelled-Count', 0),
    archiveCutoffDays: parseIntHeader(headers, 'X-Archive-Cutoff-Days', 30),
    correlationId: headers.get('X-Correlation-Id'),
  };
}

export const EMPTY_ARCHIVED_META: ArchivedHeaderMeta = {
  archivedCount: 0,
  archivedCompletedCount: 0,
  archivedCancelledCount: 0,
  archiveCutoffDays: 30,
  correlationId: null,
};

function buildQueryString(params?: QueryParams): string {
  if (!params) return '';
  const search = new URLSearchParams();
  Object.keys(params).forEach((key) => {
    const val = params[key];
    if (val !== undefined && val !== null && val !== '') {
      search.append(key, String(val));
    }
  });
  const qs = search.toString();
  return qs ? `?${qs}` : '';
}

function extractCollection<T>(payload: unknown): T[] {
  if (Array.isArray(payload)) return payload as T[];
  if (payload && typeof payload === 'object') {
    const obj = payload as Record<string, unknown>;
    const candidate = obj.items ?? obj.Items ?? obj.value ?? obj.$values ?? obj.data ?? obj.Data;
    if (Array.isArray(candidate)) return candidate as T[];
  }
  return [];
}

async function buildApiError(res: Response, fallbackMessage: string): Promise<CrudApiError> {
  const correlationId = res.headers.get('X-Correlation-Id');
  let body: unknown = undefined;
  let detail = '';

  try {
    const text = await res.text();
    if (text) {
      try {
        body = JSON.parse(text);
        if (body && typeof body === 'object') {
          const b = body as Record<string, unknown>;
          detail = String(b.error ?? b.message ?? b.title ?? b.detail ?? '');
        }
      } catch {
        body = text;
        detail = text;
      }
    }
  } catch {
    // Ignore body parse failure
  }

  const message = detail ? `${fallbackMessage}: ${detail}` : `${fallbackMessage} (${res.status} ${res.statusText})`;
  return new CrudApiError(message, res.status, res.statusText, body, correlationId);
}

/**
 * Strongly-typed Generic CRUD API Client (`#118` / `GAP-08`).
 *
 * Dynamically resolves `getApiUrl()` per request so runtime YARP Gateway toggles
 * take effect immediately, injects `getAuthHeaders()` + `X-Correlation-Id`, and
 * exposes response headers (`X-Archived-*`, `X-Correlation-Id`) via `getAllWithHeaders()`.
 */
export class CrudClient<
  T extends Identifiable,
  TCreate = Partial<T>,
  TUpdate = Partial<T>
> {
  private readonly normalizedPath: string;

  constructor(private readonly resourcePath: string) {
    this.normalizedPath = resourcePath.startsWith('/') ? resourcePath : `/${resourcePath}`;
  }

  private resolveUrl(suffix: string = ''): string {
    const base = getApiUrl().replace(/\/+$/, '');
    return `${base}${this.normalizedPath}${suffix}`;
  }

  private buildHeaders(includeJsonContentType: boolean = false): Record<string, string> {
    const headers: Record<string, string> = {
      ...getAuthHeaders(),
      'X-Correlation-Id': generateCorrelationId(),
    };
    if (includeJsonContentType) {
      headers['Content-Type'] = 'application/json';
    }
    return headers;
  }

  async getAllWithHeaders(params?: QueryParams): Promise<CrudResponseWithHeaders<T>> {
    const query = buildQueryString(params);
    const requestHeaders = this.buildHeaders(false);
    const res = await fetch(`${this.resolveUrl()}${query}`, {
      method: 'GET',
      headers: requestHeaders,
      cache: 'no-store',
    });

    if (!res.ok) {
      throw await buildApiError(res, `Failed to fetch ${this.resourcePath}`);
    }

    const raw = await res.json().catch(() => []);
    const data = extractCollection<T>(raw);
    const archivedMeta = extractArchivedHeaderMeta(res.headers);
    const correlationId = res.headers.get('X-Correlation-Id') || requestHeaders['X-Correlation-Id'];

    return {
      data,
      headers: res.headers,
      archivedMeta: {
        ...archivedMeta,
        correlationId,
      },
      correlationId,
    };
  }

  async getAll(params?: QueryParams): Promise<T[]> {
    const result = await this.getAllWithHeaders(params);
    return result.data;
  }

  async getById(id: number | string): Promise<T> {
    const res = await fetch(this.resolveUrl(`/${encodeURIComponent(String(id))}`), {
      method: 'GET',
      headers: this.buildHeaders(false),
      cache: 'no-store',
    });

    if (!res.ok) {
      throw await buildApiError(res, `Failed to fetch ${this.resourcePath}/${id}`);
    }

    return res.json();
  }

  async create(payload: TCreate): Promise<T> {
    const res = await fetch(this.resolveUrl(), {
      method: 'POST',
      headers: this.buildHeaders(true),
      body: JSON.stringify(payload),
    });

    if (!res.ok) {
      throw await buildApiError(res, `Failed to create ${this.resourcePath}`);
    }

    if (res.status === 204) {
      return payload as unknown as T;
    }

    const text = await res.text();
    if (!text) {
      return payload as unknown as T;
    }
    return JSON.parse(text) as T;
  }

  async update(id: number | string, payload: TUpdate): Promise<T> {
    const res = await fetch(this.resolveUrl(`/${encodeURIComponent(String(id))}`), {
      method: 'PUT',
      headers: this.buildHeaders(true),
      body: JSON.stringify(payload),
    });

    if (!res.ok) {
      throw await buildApiError(res, `Failed to update ${this.resourcePath}/${id}`);
    }

    if (res.status === 204) {
      return { ...(payload as Record<string, unknown>), id } as unknown as T;
    }

    const text = await res.text();
    if (!text) {
      return { ...(payload as Record<string, unknown>), id } as unknown as T;
    }
    return JSON.parse(text) as T;
  }

  async delete(id: number | string): Promise<void> {
    const res = await fetch(this.resolveUrl(`/${encodeURIComponent(String(id))}`), {
      method: 'DELETE',
      headers: this.buildHeaders(false),
    });

    if (!res.ok) {
      throw await buildApiError(res, `Failed to delete ${this.resourcePath}/${id}`);
    }
  }
}
