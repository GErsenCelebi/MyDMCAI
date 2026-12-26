"use client";

import { useState, useEffect, useCallback, useMemo, useRef } from 'react';
import {
  CrudClient,
  Identifiable,
  ArchivedHeaderMeta,
  EMPTY_ARCHIVED_META,
  QueryParams,
} from '@/lib/api/crudClient';

export interface UseGenericCrudOptions<T> {
  endpoint: string;
  autoFetch?: boolean;
  initialParams?: QueryParams;
  onSuccess?: (action: 'create' | 'update' | 'delete', item?: T) => void;
  onError?: (err: Error) => void;
}

export interface UseGenericCrudResult<
  T extends Identifiable,
  TCreate = Partial<T>,
  TUpdate = Partial<T>
> {
  items: T[];
  loading: boolean;
  saving: boolean;
  error: string | null;
  headers: Headers | null;
  archivedMeta: ArchivedHeaderMeta;
  refresh: (params?: QueryParams) => Promise<T[]>;
  createItem: (payload: TCreate) => Promise<T | null>;
  updateItem: (id: number | string, payload: TUpdate) => Promise<T | null>;
  deleteItem: (id: number | string) => Promise<boolean>;
  setItems: React.Dispatch<React.SetStateAction<T[]>>;
}

/**
 * Standardized Generic CRUD Hook (`#118` / `GAP-08`).
 *
 * Wraps `CrudClient<T>` with reactive loading/saving/error state, header metadata
 * (`X-Archived-*` & `X-Correlation-Id`), and safe state updates.
 */
export function useGenericCrud<
  T extends Identifiable,
  TCreate = Partial<T>,
  TUpdate = Partial<T>
>(
  options: UseGenericCrudOptions<T>
): UseGenericCrudResult<T, TCreate, TUpdate> {
  const { endpoint, autoFetch = true, initialParams } = options;

  const client = useMemo(
    () => new CrudClient<T, TCreate, TUpdate>(endpoint),
    [endpoint]
  );

  const [items, setItems] = useState<T[]>([]);
  const [loading, setLoading] = useState<boolean>(autoFetch && Boolean(endpoint));
  const [saving, setSaving] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [headers, setHeaders] = useState<Headers | null>(null);
  const [archivedMeta, setArchivedMeta] = useState<ArchivedHeaderMeta>(EMPTY_ARCHIVED_META);

  const onSuccessRef = useRef(options.onSuccess);
  const onErrorRef = useRef(options.onError);
  onSuccessRef.current = options.onSuccess;
  onErrorRef.current = options.onError;

  const serializedInitialParams = useMemo(
    () => (initialParams ? JSON.stringify(initialParams) : ''),
    [initialParams]
  );

  const stableInitialParams = useMemo<QueryParams | undefined>(() => {
    if (!serializedInitialParams) return undefined;
    try {
      return JSON.parse(serializedInitialParams) as QueryParams;
    } catch {
      return undefined;
    }
  }, [serializedInitialParams]);

  const refresh = useCallback(
    async (params?: QueryParams): Promise<T[]> => {
      if (!endpoint) {
        setItems([]);
        setLoading(false);
        return [];
      }

      setLoading(true);
      setError(null);
      try {
        const res = await client.getAllWithHeaders(params ?? stableInitialParams);
        setItems(res.data);
        setHeaders(res.headers);
        setArchivedMeta(res.archivedMeta);
        return res.data;
      } catch (err: unknown) {
        const errorObj = err instanceof Error ? err : new Error('Error fetching data');
        setError(errorObj.message);
        onErrorRef.current?.(errorObj);
        return [];
      } finally {
        setLoading(false);
      }
    },
    [client, endpoint, stableInitialParams]
  );

  useEffect(() => {
    if (autoFetch && endpoint) {
      void refresh();
    }
  }, [autoFetch, endpoint, refresh]);

  const createItem = useCallback(
    async (payload: TCreate): Promise<T | null> => {
      setSaving(true);
      setError(null);
      try {
        const created = await client.create(payload);
        setItems((prev) => [created, ...prev]);
        onSuccessRef.current?.('create', created);
        return created;
      } catch (err: unknown) {
        const errorObj = err instanceof Error ? err : new Error('Failed to create record');
        setError(errorObj.message);
        onErrorRef.current?.(errorObj);
        return null;
      } finally {
        setSaving(false);
      }
    },
    [client]
  );

  const updateItem = useCallback(
    async (id: number | string, payload: TUpdate): Promise<T | null> => {
      setSaving(true);
      setError(null);
      try {
        const updated = await client.update(id, payload);
        setItems((prev) =>
          prev.map((item) => (String(item.id) === String(id) ? { ...item, ...updated } : item))
        );
        onSuccessRef.current?.('update', updated);
        return updated;
      } catch (err: unknown) {
        const errorObj = err instanceof Error ? err : new Error('Failed to update record');
        setError(errorObj.message);
        onErrorRef.current?.(errorObj);
        return null;
      } finally {
        setSaving(false);
      }
    },
    [client]
  );

  const deleteItem = useCallback(
    async (id: number | string): Promise<boolean> => {
      setSaving(true);
      setError(null);
      try {
        await client.delete(id);
        setItems((prev) => prev.filter((item) => String(item.id) !== String(id)));
        onSuccessRef.current?.('delete');
        return true;
      } catch (err: unknown) {
        const errorObj = err instanceof Error ? err : new Error('Failed to delete record');
        setError(errorObj.message);
        onErrorRef.current?.(errorObj);
        return false;
      } finally {
        setSaving(false);
      }
    },
    [client]
  );

  return {
    items,
    loading,
    saving,
    error,
    headers,
    archivedMeta,
    refresh,
    createItem,
    updateItem,
    deleteItem,
    setItems,
  };
}
