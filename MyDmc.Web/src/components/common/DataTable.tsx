"use client";

import React, { useState, useMemo, useEffect } from 'react';
import {
  Search,
  ArrowUpDown,
  ArrowUp,
  ArrowDown,
  Download,
  Loader2,
  X,
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  Database,
} from 'lucide-react';
import { formatDate } from '@/lib/utils';

export type DataTableColumnFormat = 'currency' | 'date' | 'badge' | 'text';
export type DataTableColumnAlign = 'left' | 'center' | 'right';

export interface ColumnDef<T> {
  key: keyof T | string;
  header: string;
  sortable?: boolean;
  render?: (row: T) => React.ReactNode;
  format?: DataTableColumnFormat;
  align?: DataTableColumnAlign;
  currencySymbol?: string;
  exportValue?: (row: T) => string | number | null | undefined;
  className?: string;
}

export interface DataTableProps<T extends Record<string, any>> {
  data: T[];
  columns: ColumnDef<T>[];
  loading?: boolean;
  searchPlaceholder?: string;
  onRowClick?: (row: T) => void;
  exportFileName?: string;
  actionButton?: React.ReactNode;
  headerMeta?: React.ReactNode;
  emptyTitle?: string;
  emptyDescription?: string;
  paginated?: boolean;
  initialPageSize?: number;
  pageSizeOptions?: number[];
  compact?: boolean;
  testId?: string;
  rowKey?: (row: T, index: number) => string | number;
}

function getBadgeStyle(rawValue: string): string {
  const normalized = rawValue.trim().toLowerCase();
  if (
    normalized === 'settled' ||
    normalized === 'paid' ||
    normalized === 'matchedclean' ||
    normalized === 'matched clean' ||
    normalized === 'resolved' ||
    normalized === 'inflow' ||
    normalized === 'yes' ||
    normalized === 'active' ||
    normalized === 'completed' ||
    normalized === 'true'
  ) {
    return 'bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-300 border-emerald-200 dark:border-emerald-800';
  }
  if (
    normalized === 'pending' ||
    normalized === 'open' ||
    normalized === 'warning' ||
    normalized === 'draft'
  ) {
    return 'bg-amber-50 dark:bg-amber-950/60 text-amber-700 dark:text-amber-300 border-amber-200 dark:border-amber-800';
  }
  if (
    normalized === 'discrepancyundergrace' ||
    normalized === 'under grace (<1%)' ||
    normalized === 'grace'
  ) {
    return 'bg-sky-50 dark:bg-sky-950/60 text-sky-700 dark:text-sky-300 border-sky-200 dark:border-sky-800';
  }
  if (
    normalized === 'outflow' ||
    normalized === 'discrepancyflagged' ||
    normalized === 'flagged' ||
    normalized === 'cancelled' ||
    normalized === 'canceled' ||
    normalized === 'overdue' ||
    normalized === 'no' ||
    normalized === 'false'
  ) {
    return 'bg-rose-50 dark:bg-rose-950/60 text-rose-700 dark:text-rose-300 border-rose-200 dark:border-rose-800';
  }
  return 'bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-300 border-slate-200 dark:border-slate-700';
}

function formatCellValue<T extends Record<string, any>>(row: T, col: ColumnDef<T>): React.ReactNode {
  if (col.render) {
    return col.render(row);
  }

  const raw = row[col.key as string];
  if (raw === null || raw === undefined || raw === '') {
    return <span className="text-slate-400 dark:text-slate-500">—</span>;
  }

  if (col.format === 'currency') {
    const num = Number(raw);
    const symbol = col.currencySymbol ?? '€';
    if (!Number.isFinite(num)) return String(raw);
    return (
      <span className="font-semibold tabular-nums text-slate-900 dark:text-slate-100">
        {num < 0 ? '-' : ''}
        {symbol}
        {Math.abs(num).toLocaleString(undefined, {
          minimumFractionDigits: 2,
          maximumFractionDigits: 2,
        })}
      </span>
    );
  }

  if (col.format === 'date') {
    return <span className="tabular-nums">{formatDate(raw)}</span>;
  }

  if (col.format === 'badge') {
    const label = typeof raw === 'boolean' ? (raw ? 'Yes' : 'No') : String(raw);
    return (
      <span
        className={`inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-bold border ${getBadgeStyle(
          label
        )}`}
      >
        {label}
      </span>
    );
  }

  if (typeof raw === 'boolean') {
    return raw ? 'Yes' : 'No';
  }

  return String(raw);
}

function getAlignClass(align?: DataTableColumnAlign, format?: DataTableColumnFormat): string {
  const resolved = align ?? (format === 'currency' ? 'right' : 'left');
  if (resolved === 'right') return 'text-right';
  if (resolved === 'center') return 'text-center';
  return 'text-left';
}

function getFlexJustifyClass(align?: DataTableColumnAlign, format?: DataTableColumnFormat): string {
  const resolved = align ?? (format === 'currency' ? 'right' : 'left');
  if (resolved === 'right') return 'justify-end';
  if (resolved === 'center') return 'justify-center';
  return 'justify-start';
}

/**
 * Enterprise Strongly-Typed DataTable Component (`#118`).
 *
 * Features instant client-side search, multi-type sorting, currency/date/badge
 * formatters, UTF-8 BOM CSV export, optional pagination, and full dark/light parity.
 */
export function DataTable<T extends Record<string, any>>({
  data,
  columns,
  loading = false,
  searchPlaceholder = 'Search records...',
  onRowClick,
  exportFileName,
  actionButton,
  headerMeta,
  emptyTitle = 'No matching records found',
  emptyDescription,
  paginated = false,
  initialPageSize = 25,
  pageSizeOptions = [25, 50, 100],
  compact = false,
  testId = 'modular-data-table',
  rowKey,
}: DataTableProps<T>) {
  const [searchTerm, setSearchTerm] = useState('');
  const [sortKey, setSortKey] = useState<string | null>(null);
  const [sortAsc, setSortAsc] = useState(true);
  const [pageSize, setPageSize] = useState<number>(initialPageSize);
  const [currentPage, setCurrentPage] = useState<number>(1);

  useEffect(() => {
    setCurrentPage(1);
  }, [searchTerm, data.length, pageSize]);

  const filteredData = useMemo(() => {
    let result = Array.isArray(data) ? [...data] : [];

    if (searchTerm.trim()) {
      const term = searchTerm.trim().toLowerCase();
      result = result.filter((row) => {
        const matchesColumn = columns.some((col) => {
          if (col.exportValue) {
            const exported = col.exportValue(row);
            if (exported !== null && exported !== undefined && String(exported).toLowerCase().includes(term)) {
              return true;
            }
          }
          const raw = row[col.key as string];
          if (raw !== null && raw !== undefined && String(raw).toLowerCase().includes(term)) {
            return true;
          }
          return false;
        });
        if (matchesColumn) return true;
        return Object.values(row).some(
          (val) =>
            val !== null &&
            val !== undefined &&
            typeof val !== 'object' &&
            String(val).toLowerCase().includes(term)
        );
      });
    }

    if (sortKey) {
      const activeCol = columns.find((c) => String(c.key) === sortKey);
      result.sort((a, b) => {
        const rawA = activeCol?.exportValue ? activeCol.exportValue(a) : a[sortKey];
        const rawB = activeCol?.exportValue ? activeCol.exportValue(b) : b[sortKey];

        if (rawA === rawB) return 0;
        if (rawA === null || rawA === undefined || rawA === '') return 1;
        if (rawB === null || rawB === undefined || rawB === '') return -1;

        const numA = Number(rawA);
        const numB = Number(rawB);
        if (
          typeof rawA !== 'boolean' &&
          typeof rawB !== 'boolean' &&
          Number.isFinite(numA) &&
          Number.isFinite(numB) &&
          activeCol?.format !== 'date'
        ) {
          return sortAsc ? numA - numB : numB - numA;
        }

        const strA = String(rawA).toLowerCase();
        const strB = String(rawB).toLowerCase();
        const cmp = strA.localeCompare(strB);
        return sortAsc ? cmp : -cmp;
      });
    }

    return result;
  }, [data, columns, searchTerm, sortKey, sortAsc]);

  const totalRecords = filteredData.length;
  const totalPages = paginated ? Math.max(1, Math.ceil(totalRecords / pageSize)) : 1;
  const safePage = Math.min(currentPage, totalPages);
  const startIndex = paginated ? (safePage - 1) * pageSize : 0;
  const endIndex = paginated ? Math.min(startIndex + pageSize, totalRecords) : totalRecords;
  const visibleRows = paginated ? filteredData.slice(startIndex, endIndex) : filteredData;

  const handleSort = (col: ColumnDef<T>) => {
    if (col.sortable === false) return;
    const keyStr = String(col.key);
    if (sortKey === keyStr) {
      setSortAsc(!sortAsc);
    } else {
      setSortKey(keyStr);
      setSortAsc(true);
    }
  };

  const handleExportCsv = () => {
    if (!filteredData.length) return;
    const exportCols = columns.filter((c) => c.header.toLowerCase() !== 'actions');
    const headers = exportCols
      .map((c) => `"${String(c.header).replace(/"/g, '""')}"`)
      .join(',');
    const rows = filteredData.map((row) =>
      exportCols
        .map((c) => {
          const val = c.exportValue ? c.exportValue(row) : row[c.key as string];
          const text = val === null || val === undefined ? '' : String(val);
          return `"${text.replace(/"/g, '""')}"`;
        })
        .join(',')
    );
    const csvBody = '\uFEFF' + [headers, ...rows].join('\r\n');
    const blob = new Blob([csvBody], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `${exportFileName || 'uno_erp_export'}_${new Date().toISOString().slice(0, 10)}.csv`;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
  };

  const cellPadding = compact ? 'px-3.5 py-2.5' : 'px-5 py-3.5';
  const headPadding = compact ? 'px-3.5 py-2.5' : 'px-5 py-3.5';

  return (
    <div
      data-testid={testId}
      className="bg-white dark:bg-[#1E293B] rounded-2xl shadow-sm border border-slate-200 dark:border-slate-800 overflow-hidden flex flex-col flex-1"
    >
      {/* Toolbar */}
      <div className="px-5 py-3.5 bg-slate-50/70 dark:bg-slate-900/60 border-b border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3 flex-1 min-w-[220px]">
          <div className="relative flex-1 max-w-md">
            <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              data-testid="data-table-search"
              placeholder={searchPlaceholder}
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              className="w-full pl-9 pr-8 py-2 text-xs border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-900 focus:outline-none focus:ring-2 focus:ring-blue-500 shadow-2xs transition-all text-slate-800 dark:text-slate-100 placeholder:text-slate-400"
            />
            {searchTerm && (
              <button
                type="button"
                aria-label="Clear search"
                onClick={() => setSearchTerm('')}
                className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </div>
          {headerMeta}
        </div>

        <div className="flex items-center gap-2 shrink-0">
          {exportFileName && (
            <button
              type="button"
              data-testid="data-table-export-csv"
              onClick={handleExportCsv}
              disabled={filteredData.length === 0}
              className="inline-flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-slate-700 dark:text-slate-200 bg-white dark:bg-slate-800 hover:bg-slate-100 dark:hover:bg-slate-700 border border-slate-200 dark:border-slate-700 rounded-xl shadow-2xs transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
            >
              <Download className="w-3.5 h-3.5" />
              Export CSV
            </button>
          )}
          {actionButton}
        </div>
      </div>

      {/* Table */}
      <div className="overflow-x-auto flex-1">
        <table className="min-w-full divide-y divide-slate-200 dark:divide-slate-800">
          <thead className="bg-slate-50/90 dark:bg-slate-900/70">
            <tr>
              {columns.map((col) => {
                const isSortable = col.sortable !== false;
                const isActiveSort = sortKey === String(col.key);
                return (
                  <th
                    key={String(col.key)}
                    onClick={() => handleSort(col)}
                    className={`${headPadding} ${getAlignClass(col.align, col.format)} text-[11px] font-bold text-slate-500 dark:text-slate-400 uppercase tracking-wider select-none whitespace-nowrap ${
                      isSortable
                        ? 'cursor-pointer hover:text-blue-600 dark:hover:text-cyan-400 transition-colors'
                        : ''
                    } ${col.className || ''}`}
                  >
                    <div
                      className={`inline-flex items-center gap-1.5 ${getFlexJustifyClass(
                        col.align,
                        col.format
                      )}`}
                    >
                      <span>{col.header}</span>
                      {isSortable &&
                        (isActiveSort ? (
                          sortAsc ? (
                            <ArrowUp className="w-3.5 h-3.5 text-blue-600 dark:text-cyan-400" />
                          ) : (
                            <ArrowDown className="w-3.5 h-3.5 text-blue-600 dark:text-cyan-400" />
                          )
                        ) : (
                          <ArrowUpDown className="w-3 h-3 text-slate-400 opacity-70" />
                        ))}
                    </div>
                  </th>
                );
              })}
            </tr>
          </thead>

          <tbody className="bg-white dark:bg-[#1E293B] divide-y divide-slate-100 dark:divide-slate-800">
            {loading ? (
              <tr>
                <td colSpan={columns.length} className="py-12 text-center">
                  <div className="flex flex-col items-center gap-2 text-slate-500 dark:text-slate-400">
                    <Loader2 className="w-6 h-6 animate-spin text-blue-600 dark:text-cyan-400" />
                    <span className="text-xs font-medium">Loading records...</span>
                  </div>
                </td>
              </tr>
            ) : visibleRows.length === 0 ? (
              <tr>
                <td colSpan={columns.length} className="py-12 px-4 text-center">
                  <div className="flex flex-col items-center justify-center text-slate-500 dark:text-slate-400">
                    <Database className="w-10 h-10 text-slate-300 dark:text-slate-600 mb-2.5" />
                    <p className="text-sm font-bold text-slate-700 dark:text-slate-200">{emptyTitle}</p>
                    <p className="text-xs text-slate-500 dark:text-slate-400 mt-1 max-w-md">
                      {emptyDescription ||
                        (searchTerm
                          ? `No records matched "${searchTerm}". Try clearing your search filter.`
                          : 'There are currently no records to display.')}
                    </p>
                  </div>
                </td>
              </tr>
            ) : (
              visibleRows.map((row, idx) => (
                <tr
                  key={rowKey ? rowKey(row, idx) : (row.id ?? idx)}
                  onClick={onRowClick ? () => onRowClick(row) : undefined}
                  className={`transition-colors ${
                    onRowClick
                      ? 'cursor-pointer hover:bg-blue-50/50 dark:hover:bg-blue-950/20'
                      : 'hover:bg-slate-50/80 dark:hover:bg-slate-800/40'
                  }`}
                >
                  {columns.map((col) => (
                    <td
                      key={String(col.key)}
                      className={`${cellPadding} ${getAlignClass(
                        col.align,
                        col.format
                      )} text-xs text-slate-800 dark:text-slate-200 whitespace-nowrap ${
                        col.className || ''
                      }`}
                    >
                      {formatCellValue(row, col)}
                    </td>
                  ))}
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      {/* Optional Pagination Footer */}
      {paginated && !loading && totalRecords > 0 && (
        <div className="px-5 py-3 bg-slate-50/90 dark:bg-slate-900/60 border-t border-slate-200 dark:border-slate-800 flex flex-col sm:flex-row items-center justify-between gap-3 shrink-0">
          <div className="text-xs text-slate-500 dark:text-slate-400 font-medium">
            Showing{' '}
            <span className="font-bold text-slate-800 dark:text-slate-200">
              {totalRecords > 0 ? startIndex + 1 : 0}
            </span>{' '}
            to{' '}
            <span className="font-bold text-slate-800 dark:text-slate-200">{endIndex}</span> of{' '}
            <span className="font-bold text-slate-800 dark:text-slate-200">{totalRecords}</span>{' '}
            records
          </div>

          <div className="flex items-center gap-4">
            <div className="flex items-center gap-2">
              <span className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                Rows per page:
              </span>
              <select
                value={pageSize}
                onChange={(e) => {
                  setPageSize(Number(e.target.value));
                  setCurrentPage(1);
                }}
                className="px-2.5 py-1 text-xs bg-white dark:bg-slate-800 border border-slate-300 dark:border-slate-700 rounded-lg font-bold text-slate-700 dark:text-slate-200 focus:ring-2 focus:ring-blue-500 focus:outline-none cursor-pointer"
              >
                {pageSizeOptions.map((opt) => (
                  <option key={opt} value={opt}>
                    {opt}
                  </option>
                ))}
              </select>
            </div>

            <div className="flex items-center gap-1">
              <button
                type="button"
                onClick={() => setCurrentPage(1)}
                disabled={safePage === 1}
                className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                title="First Page"
              >
                <ChevronsLeft className="w-4 h-4" />
              </button>
              <button
                type="button"
                onClick={() => setCurrentPage((prev) => Math.max(prev - 1, 1))}
                disabled={safePage === 1}
                className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                title="Previous Page"
              >
                <ChevronLeft className="w-4 h-4" />
              </button>
              <span className="px-3 py-1 text-xs font-bold text-slate-700 dark:text-slate-200 bg-white dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg">
                Page {safePage} of {totalPages}
              </span>
              <button
                type="button"
                onClick={() => setCurrentPage((prev) => Math.min(prev + 1, totalPages))}
                disabled={safePage >= totalPages}
                className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                title="Next Page"
              >
                <ChevronRight className="w-4 h-4" />
              </button>
              <button
                type="button"
                onClick={() => setCurrentPage(totalPages)}
                disabled={safePage >= totalPages}
                className="p-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-800 disabled:opacity-30 disabled:cursor-not-allowed transition-all"
                title="Last Page"
              >
                <ChevronsRight className="w-4 h-4" />
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

export default DataTable;
