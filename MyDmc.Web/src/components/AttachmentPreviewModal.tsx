"use client";

import React, { useEffect, useMemo, useState } from 'react';
import * as XLSX from 'xlsx';
import {
  X,
  Download,
  ExternalLink,
  Search,
  Loader2,
  AlertCircle,
  FileSpreadsheet,
  FileText,
  Image as ImageIcon,
  File as FileIcon,
  ZoomIn,
  ZoomOut,
  RotateCcw,
  Copy,
  Check,
} from 'lucide-react';
import { getAuthHeaders } from '@/lib/auth';

export interface TourAttachmentItem {
  id: number;
  tourId?: number;
  fileName: string;
  filePath?: string;
  fileType?: string | null;
  fileSize: number;
  description?: string | null;
  uploadedAt: string;
}

export type AttachmentCategory = 'pdf' | 'spreadsheet' | 'image' | 'text' | 'unsupported';

export interface AttachmentBadgeInfo {
  label: string;
  category: AttachmentCategory;
  bgClass: string;
  extension: string;
}

const SPREADSHEET_EXTS = new Set(['xlsx', 'xls', 'xlsm', 'ods', 'csv']);
const IMAGE_EXTS = new Set(['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp', 'svg']);
const TEXT_EXTS = new Set(['txt', 'json', 'xml', 'md', 'log', 'eml']);

const INITIAL_ROW_LIMIT = 500;
const ROW_STEP = 500;
const MAX_COLS = 100;
const MAX_TEXT_CHARS = 500_000;

export function getAttachmentBadge(fileName: string, fileType?: string | null): AttachmentBadgeInfo {
  const safeName = (fileName || '').trim();
  const dotIdx = safeName.lastIndexOf('.');
  const ext = dotIdx >= 0 && dotIdx < safeName.length - 1
    ? safeName.slice(dotIdx + 1).toLowerCase()
    : '';
  const mime = (fileType || '').toLowerCase();

  if (ext === 'pdf' || mime === 'application/pdf') {
    return {
      label: 'PDF',
      category: 'pdf',
      bgClass: 'bg-red-50 text-red-600 dark:bg-red-950/50 dark:text-red-400',
      extension: ext || 'pdf',
    };
  }

  if (
    SPREADSHEET_EXTS.has(ext) ||
    mime.includes('spreadsheetml') ||
    mime.includes('ms-excel') ||
    mime === 'text/csv' ||
    mime === 'application/vnd.oasis.opendocument.spreadsheet'
  ) {
    return {
      label: ext === 'csv' || mime === 'text/csv' ? 'CSV' : 'XLS',
      category: 'spreadsheet',
      bgClass: 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/50 dark:text-emerald-400',
      extension: ext || 'xlsx',
    };
  }

  if (IMAGE_EXTS.has(ext) || mime.startsWith('image/')) {
    return {
      label: 'IMG',
      category: 'image',
      bgClass: 'bg-purple-50 text-purple-700 dark:bg-purple-950/50 dark:text-purple-400',
      extension: ext || 'img',
    };
  }

  if (
    TEXT_EXTS.has(ext) ||
    mime.startsWith('text/plain') ||
    mime === 'text/markdown' ||
    mime === 'application/json' ||
    mime === 'application/xml' ||
    mime === 'text/xml' ||
    mime === 'message/rfc822'
  ) {
    return {
      label: 'TXT',
      category: 'text',
      bgClass: 'bg-amber-50 text-amber-700 dark:bg-amber-950/50 dark:text-amber-400',
      extension: ext || 'txt',
    };
  }

  const label = ext ? ext.toUpperCase().slice(0, 4) : 'FILE';
  return {
    label,
    category: 'unsupported',
    bgClass: 'bg-slate-100 text-slate-700 dark:bg-slate-800 dark:text-slate-300',
    extension: ext,
  };
}

function getColumnLetter(colIndex: number): string {
  let n = colIndex + 1;
  let result = '';
  while (n > 0) {
    const rem = (n - 1) % 26;
    result = String.fromCharCode(65 + rem) + result;
    n = Math.floor((n - 1) / 26);
  }
  return result;
}

function formatFileSize(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 KB';
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${kb.toFixed(1)} KB`;
  return `${(kb / 1024).toFixed(2)} MB`;
}

interface ParsedSheetData {
  name: string;
  rows: string[][];
  rawRowCount: number;
  trimmedRowCount: number;
  colCount: number;
  merges: XLSX.Range[];
}

function parseSpreadsheetBuffer(buffer: ArrayBuffer, extension: string, fileType?: string | null): ParsedSheetData[] {
  const isCsv = extension === 'csv' || (fileType || '').toLowerCase() === 'text/csv';
  const workbook = isCsv
    ? XLSX.read(new TextDecoder('utf-8').decode(buffer), { type: 'string', cellDates: true, cellNF: true })
    : XLSX.read(buffer, { type: 'array', cellDates: true, cellNF: true });

  return workbook.SheetNames.map((sheetName) => {
    const ws = workbook.Sheets[sheetName];
    if (!ws) {
      return {
        name: sheetName,
        rows: [],
        rawRowCount: 0,
        trimmedRowCount: 0,
        colCount: 0,
        merges: [],
      };
    }

    const rawMatrix = XLSX.utils.sheet_to_json<unknown[]>(ws, {
      header: 1,
      raw: false,
      defval: '',
    });

    const rawRowCount = rawMatrix.length;
    let lastNonEmptyRow = -1;
    let maxColIndex = -1;

    for (let r = rawRowCount - 1; r >= 0; r--) {
      const row = Array.isArray(rawMatrix[r]) ? rawMatrix[r] : [];
      const limit = Math.min(row.length, MAX_COLS);
      let rowHasContent = false;
      for (let c = limit - 1; c >= 0; c--) {
        const val = row[c] == null ? '' : String(row[c]).trim();
        if (val.length > 0) {
          rowHasContent = true;
          if (c > maxColIndex) maxColIndex = c;
        }
      }
      if (rowHasContent) {
        if (lastNonEmptyRow === -1) lastNonEmptyRow = r;
      }
    }

    if (lastNonEmptyRow === -1) {
      return {
        name: sheetName,
        rows: [],
        rawRowCount,
        trimmedRowCount: 0,
        colCount: 0,
        merges: [],
      };
    }

    const trimmedRowCount = lastNonEmptyRow + 1;
    const colCount = Math.min(Math.max(maxColIndex + 1, 1), MAX_COLS);
    const rows: string[][] = new Array(trimmedRowCount);

    for (let r = 0; r < trimmedRowCount; r++) {
      const src = Array.isArray(rawMatrix[r]) ? rawMatrix[r] : [];
      const normalizedRow: string[] = new Array(colCount);
      for (let c = 0; c < colCount; c++) {
        const cell = src[c];
        normalizedRow[c] = cell == null ? '' : String(cell);
      }
      rows[r] = normalizedRow;
    }

    const merges = (ws['!merges'] || []).filter(
      (m) => m.s.r < trimmedRowCount && m.s.c < colCount
    );

    return {
      name: sheetName,
      rows,
      rawRowCount,
      trimmedRowCount,
      colCount,
      merges,
    };
  });
}

interface AttachmentPreviewModalProps {
  attachment: TourAttachmentItem;
  viewUrl: string;
  downloadUrl: string;
  onClose: () => void;
}

export default function AttachmentPreviewModal({
  attachment,
  viewUrl,
  downloadUrl,
  onClose,
}: AttachmentPreviewModalProps) {
  const badge = useMemo(
    () => getAttachmentBadge(attachment.fileName, attachment.fileType),
    [attachment.fileName, attachment.fileType]
  );

  const [loading, setLoading] = useState<boolean>(badge.category !== 'unsupported');
  const [error, setError] = useState<string | null>(null);
  const [blobUrl, setBlobUrl] = useState<string | null>(null);
  const [sheets, setSheets] = useState<ParsedSheetData[]>([]);
  const [activeSheetIdx, setActiveSheetIdx] = useState<number>(0);
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [rowLimit, setRowLimit] = useState<number>(INITIAL_ROW_LIMIT);
  const [imageZoom, setImageZoom] = useState<number>(100);
  const [textContent, setTextContent] = useState<string>('');
  const [textTruncated, setTextTruncated] = useState<boolean>(false);
  const [copiedText, setCopiedText] = useState<boolean>(false);

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [onClose]);

  useEffect(() => {
    setError(null);
    setSheets([]);
    setActiveSheetIdx(0);
    setSearchQuery('');
    setRowLimit(INITIAL_ROW_LIMIT);
    setImageZoom(100);
    setTextContent('');
    setTextTruncated(false);
    setCopiedText(false);

    if (badge.category === 'unsupported') {
      setLoading(false);
      setBlobUrl(null);
      return;
    }

    const controller = new AbortController();
    let activeObjectUrl: string | null = null;
    let cancelled = false;

    const loadPreview = async () => {
      setLoading(true);
      try {
        const res = await fetch(viewUrl, {
          headers: getAuthHeaders(),
          signal: controller.signal,
        });

        if (!res.ok) {
          throw new Error(`Failed to load preview (HTTP ${res.status})`);
        }

        const buffer = await res.arrayBuffer();
        if (cancelled) return;

        if (badge.category === 'spreadsheet') {
          const parsed = parseSpreadsheetBuffer(buffer, badge.extension, attachment.fileType);
          setSheets(parsed);
        } else if (badge.category === 'pdf') {
          const blob = new Blob([buffer], { type: 'application/pdf' });
          activeObjectUrl = URL.createObjectURL(blob);
          setBlobUrl(activeObjectUrl);
        } else if (badge.category === 'image') {
          const headerMime = res.headers.get('Content-Type') || '';
          const fallbackMime = attachment.fileType && attachment.fileType.startsWith('image/')
            ? attachment.fileType
            : 'image/*';
          const mime = headerMime.startsWith('image/') ? headerMime : fallbackMime;
          const blob = new Blob([buffer], { type: mime });
          activeObjectUrl = URL.createObjectURL(blob);
          setBlobUrl(activeObjectUrl);
        } else if (badge.category === 'text') {
          let decoded = new TextDecoder('utf-8').decode(buffer);
          if (badge.extension === 'json' || (attachment.fileType || '').toLowerCase().includes('json')) {
            try {
              decoded = JSON.stringify(JSON.parse(decoded), null, 2);
            } catch {
              // Keep raw text if JSON is malformed
            }
          }
          if (decoded.length > MAX_TEXT_CHARS) {
            setTextContent(decoded.slice(0, MAX_TEXT_CHARS));
            setTextTruncated(true);
          } else {
            setTextContent(decoded);
          }
        }
      } catch (err: unknown) {
        if (cancelled) return;
        if (err instanceof DOMException && err.name === 'AbortError') return;
        const message = err instanceof Error ? err.message : 'Unable to preview attachment.';
        setError(message);
      } finally {
        if (!cancelled) setLoading(false);
      }
    };

    loadPreview();

    return () => {
      cancelled = true;
      controller.abort();
      if (activeObjectUrl) {
        URL.revokeObjectURL(activeObjectUrl);
      }
    };
  }, [attachment.id, attachment.fileName, attachment.fileType, badge.category, badge.extension, viewUrl]);

  const activeSheet = sheets[activeSheetIdx] || null;
  const trimmedSearch = searchQuery.trim().toLowerCase();

  const filteredSheetRows = useMemo(() => {
    if (!activeSheet) return [];
    const indexed = activeSheet.rows.map((cells, idx) => ({ rowNumber: idx + 1, cells }));
    if (!trimmedSearch) return indexed;
    return indexed.filter((entry) =>
      entry.cells.some((c) => c.toLowerCase().includes(trimmedSearch))
    );
  }, [activeSheet, trimmedSearch]);

  const visibleSheetRows = useMemo(
    () => filteredSheetRows.slice(0, rowLimit),
    [filteredSheetRows, rowLimit]
  );

  const mergeLookup = useMemo(() => {
    const anchors = new Map<string, { rowSpan: number; colSpan: number }>();
    const covered = new Set<string>();
    if (!activeSheet || trimmedSearch) return { anchors, covered };

    const maxVisibleRowIdx = Math.min(visibleSheetRows.length, activeSheet.rows.length) - 1;
    for (const m of activeSheet.merges) {
      if (m.s.r > maxVisibleRowIdx) continue;
      const clampedEndRow = Math.min(m.e.r, maxVisibleRowIdx);
      const clampedEndCol = Math.min(m.e.c, activeSheet.colCount - 1);
      const rowSpan = clampedEndRow - m.s.r + 1;
      const colSpan = clampedEndCol - m.s.c + 1;
      if (rowSpan <= 1 && colSpan <= 1) continue;

      anchors.set(`${m.s.r}:${m.s.c}`, { rowSpan, colSpan });
      for (let r = m.s.r; r <= clampedEndRow; r++) {
        for (let c = m.s.c; c <= clampedEndCol; c++) {
          if (r === m.s.r && c === m.s.c) continue;
          covered.add(`${r}:${c}`);
        }
      }
    }
    return { anchors, covered };
  }, [activeSheet, trimmedSearch, visibleSheetRows.length]);

  const canOpenNewTab = badge.category === 'pdf' || badge.category === 'image' || badge.category === 'text';

  const handleCopyText = async () => {
    if (!textContent) return;
    try {
      await navigator.clipboard.writeText(textContent);
      setCopiedText(true);
      setTimeout(() => setCopiedText(false), 1800);
    } catch {
      // Clipboard write unavailable
    }
  };

  return (
    <div
      data-testid="attachment-preview-modal"
      role="dialog"
      aria-modal="true"
      aria-label={`Preview ${attachment.fileName}`}
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
      className="fixed inset-0 z-50 bg-slate-950/65 backdrop-blur-xs flex items-center justify-center p-3 sm:p-6"
    >
      <div className="bg-white dark:bg-slate-900 rounded-2xl w-full max-w-6xl h-[88vh] shadow-2xl border border-slate-200 dark:border-slate-800 flex flex-col overflow-hidden">
        {/* Modal Header */}
        <div className="px-4 sm:px-6 py-3.5 border-b border-slate-200 dark:border-slate-800 bg-slate-50/80 dark:bg-slate-900/90 flex flex-wrap items-center justify-between gap-3 shrink-0">
          <div className="flex items-center gap-3 min-w-0">
            <div className={`w-10 h-10 rounded-xl flex items-center justify-center font-bold text-xs shrink-0 ${badge.bgClass}`}>
              {badge.label}
            </div>
            <div className="min-w-0">
              <h3 className="text-sm sm:text-base font-bold text-slate-900 dark:text-slate-100 truncate">
                {attachment.fileName}
              </h3>
              <p className="text-xs text-slate-500 dark:text-slate-400 truncate">
                {formatFileSize(attachment.fileSize)}
                {attachment.description ? ` • ${attachment.description}` : ''}
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            {canOpenNewTab && (
              <a
                href={viewUrl}
                target="_blank"
                rel="noopener noreferrer"
                data-testid="attachment-preview-open-tab"
                className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-blue-50 dark:bg-blue-950/60 text-blue-700 dark:text-blue-300 hover:bg-blue-100 dark:hover:bg-blue-900/60 rounded-lg text-xs font-semibold transition-colors border border-blue-200/70 dark:border-blue-800/70"
              >
                <ExternalLink className="w-3.5 h-3.5" /> Open in New Tab
              </a>
            )}
            <a
              href={downloadUrl}
              download={attachment.fileName}
              data-testid="attachment-preview-download"
              className="inline-flex items-center gap-1.5 px-3 py-1.5 bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 hover:bg-slate-200 dark:hover:bg-slate-700 rounded-lg text-xs font-semibold transition-colors border border-slate-200 dark:border-slate-700"
            >
              <Download className="w-3.5 h-3.5" /> Download
            </a>
            <button
              type="button"
              onClick={onClose}
              data-testid="attachment-preview-close"
              aria-label="Close preview"
              className="p-1.5 text-slate-500 dark:text-slate-400 hover:text-slate-800 dark:hover:text-slate-100 hover:bg-slate-200/70 dark:hover:bg-slate-800 rounded-lg transition-colors"
            >
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* Modal Body */}
        <div className="flex-1 min-h-0 flex flex-col bg-slate-50 dark:bg-slate-950/60 overflow-hidden">
          {loading ? (
            <div className="flex-1 flex flex-col items-center justify-center gap-3 text-slate-500 dark:text-slate-400 p-8">
              <Loader2 className="w-8 h-8 animate-spin text-blue-600 dark:text-blue-400" />
              <p className="text-sm font-medium">Loading preview...</p>
            </div>
          ) : error ? (
            <div className="flex-1 flex flex-col items-center justify-center gap-4 p-8 text-center">
              <div className="w-12 h-12 rounded-2xl bg-red-50 dark:bg-red-950/50 text-red-600 dark:text-red-400 flex items-center justify-center">
                <AlertCircle className="w-6 h-6" />
              </div>
              <div className="max-w-md space-y-1">
                <h4 className="text-sm font-bold text-slate-900 dark:text-slate-100">Unable to preview file</h4>
                <p className="text-xs text-slate-500 dark:text-slate-400">{error}</p>
              </div>
              <a
                href={downloadUrl}
                download={attachment.fileName}
                className="inline-flex items-center gap-1.5 px-4 py-2 bg-blue-600 hover:bg-blue-700 text-white rounded-xl text-xs font-semibold transition-colors shadow-xs"
              >
                <Download className="w-4 h-4" /> Download Original File
              </a>
            </div>
          ) : badge.category === 'unsupported' ? (
            <div
              data-testid="unsupported-preview-fallback"
              className="flex-1 flex flex-col items-center justify-center gap-4 p-8 text-center"
            >
              <div className="w-14 h-14 rounded-2xl bg-slate-200/70 dark:bg-slate-800 text-slate-600 dark:text-slate-300 flex items-center justify-center">
                <FileIcon className="w-7 h-7" />
              </div>
              <div className="max-w-md space-y-1.5">
                <h4 className="text-base font-bold text-slate-900 dark:text-slate-100">
                  Inline preview is not supported for {badge.extension ? `.${badge.extension}` : 'this'} files
                </h4>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Download the file to open it in its native application on your device.
                </p>
              </div>
              <a
                href={downloadUrl}
                download={attachment.fileName}
                data-testid="unsupported-download-btn"
                className="inline-flex items-center gap-2 px-5 py-2.5 bg-blue-600 hover:bg-blue-700 text-white rounded-xl text-sm font-semibold transition-colors shadow-sm"
              >
                <Download className="w-4 h-4" /> Download File
              </a>
            </div>
          ) : badge.category === 'spreadsheet' ? (
            <div className="flex-1 min-h-0 flex flex-col">
              {/* Spreadsheet Toolbar */}
              <div className="px-4 py-2.5 bg-white dark:bg-slate-900 border-b border-slate-200 dark:border-slate-800 flex flex-wrap items-center justify-between gap-2.5 shrink-0">
                {/* Worksheet Tabs */}
                <div className="flex items-center gap-1.5 overflow-x-auto max-w-full">
                  <FileSpreadsheet className="w-4 h-4 text-emerald-600 dark:text-emerald-400 shrink-0 mr-1" />
                  {sheets.map((sheet, idx) => {
                    const isActive = idx === activeSheetIdx;
                    return (
                      <button
                        key={sheet.name}
                        type="button"
                        data-testid="excel-sheet-tab"
                        onClick={() => {
                          setActiveSheetIdx(idx);
                          setRowLimit(INITIAL_ROW_LIMIT);
                        }}
                        className={`px-3 py-1 rounded-lg text-xs font-semibold whitespace-nowrap transition-colors ${
                          isActive
                            ? 'bg-emerald-600 text-white shadow-2xs'
                            : 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300 hover:bg-slate-200 dark:hover:bg-slate-700'
                        }`}
                      >
                        {sheet.name}
                      </button>
                    );
                  })}
                </div>

                {/* Search + Metrics */}
                <div className="flex items-center gap-2.5 flex-wrap">
                  {activeSheet && (
                    <span className="text-[11px] font-medium text-slate-500 dark:text-slate-400 bg-slate-100 dark:bg-slate-800 px-2.5 py-1 rounded-md">
                      {trimmedSearch
                        ? `${filteredSheetRows.length} / ${activeSheet.trimmedRowCount} rows`
                        : `${activeSheet.trimmedRowCount} rows × ${activeSheet.colCount} cols`}
                      {activeSheet.rawRowCount > activeSheet.trimmedRowCount
                        ? ` (trimmed ${activeSheet.rawRowCount - activeSheet.trimmedRowCount} blank)`
                        : ''}
                    </span>
                  )}
                  <div className="relative">
                    <Search className="w-3.5 h-3.5 text-slate-400 absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                    <input
                      type="text"
                      value={searchQuery}
                      onChange={(e) => {
                        setSearchQuery(e.target.value);
                        setRowLimit(INITIAL_ROW_LIMIT);
                      }}
                      placeholder="Filter rows..."
                      data-testid="excel-search-input"
                      className="pl-8 pr-3 py-1.5 text-xs bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded-lg text-slate-800 dark:text-slate-100 placeholder-slate-400 focus:outline-none focus:ring-2 focus:ring-emerald-500 w-44 sm:w-56"
                    />
                  </div>
                </div>
              </div>

              {/* Spreadsheet Grid */}
              <div className="flex-1 min-h-0 overflow-auto bg-white dark:bg-slate-900">
                {!activeSheet || activeSheet.rows.length === 0 ? (
                  <div className="h-full flex items-center justify-center p-8 text-xs text-slate-500 dark:text-slate-400">
                    This worksheet has no populated cells.
                  </div>
                ) : visibleSheetRows.length === 0 ? (
                  <div className="h-full flex items-center justify-center p-8 text-xs text-slate-500 dark:text-slate-400">
                    No rows match &ldquo;{searchQuery}&rdquo;.
                  </div>
                ) : (
                  <>
                    <table
                      data-testid="excel-preview-table"
                      className="border-collapse text-xs w-max min-w-full text-slate-800 dark:text-slate-200"
                    >
                      <thead className="sticky top-0 z-10 bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-300">
                        <tr>
                          <th className="sticky left-0 z-20 bg-slate-100 dark:bg-slate-800 border-b border-r border-slate-200 dark:border-slate-700 px-2.5 py-1.5 text-center font-semibold w-12 select-none">
                            #
                          </th>
                          {Array.from({ length: activeSheet.colCount }).map((_, cIdx) => (
                            <th
                              key={cIdx}
                              className="border-b border-r border-slate-200 dark:border-slate-700 px-3 py-1.5 text-center font-semibold min-w-[90px] select-none"
                            >
                              {getColumnLetter(cIdx)}
                            </th>
                          ))}
                        </tr>
                      </thead>
                      <tbody>
                        {visibleSheetRows.map((entry, visibleIdx) => {
                          const isHeaderRow = entry.rowNumber === 1;
                          return (
                            <tr
                              key={entry.rowNumber}
                              className={
                                isHeaderRow
                                  ? 'bg-emerald-50/70 dark:bg-emerald-950/30 font-semibold'
                                  : visibleIdx % 2 === 0
                                    ? 'bg-white dark:bg-slate-900 hover:bg-blue-50/40 dark:hover:bg-slate-800/60'
                                    : 'bg-slate-50/60 dark:bg-slate-900/60 hover:bg-blue-50/40 dark:hover:bg-slate-800/60'
                              }
                            >
                              <td className="sticky left-0 z-10 bg-slate-100/90 dark:bg-slate-800/95 border-b border-r border-slate-200 dark:border-slate-700 px-2.5 py-1.5 text-center text-[11px] font-medium text-slate-500 dark:text-slate-400 select-none">
                                {entry.rowNumber}
                              </td>
                              {entry.cells.map((cell, cIdx) => {
                                const rowIdx0 = entry.rowNumber - 1;
                                const key = `${rowIdx0}:${cIdx}`;
                                if (!trimmedSearch && mergeLookup.covered.has(key)) {
                                  return null;
                                }
                                const span = !trimmedSearch ? mergeLookup.anchors.get(key) : undefined;
                                return (
                                  <td
                                    key={cIdx}
                                    rowSpan={span?.rowSpan}
                                    colSpan={span?.colSpan}
                                    className="border-b border-r border-slate-200 dark:border-slate-800 px-3 py-1.5 align-top whitespace-pre-wrap max-w-[320px] wrap-break-word"
                                  >
                                    {cell}
                                  </td>
                                );
                              })}
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>

                    {filteredSheetRows.length > visibleSheetRows.length && (
                      <div className="p-3 bg-slate-50 dark:bg-slate-900 border-t border-slate-200 dark:border-slate-800 flex items-center justify-center gap-3">
                        <span className="text-xs text-slate-500 dark:text-slate-400">
                          Showing {visibleSheetRows.length} of {filteredSheetRows.length} rows
                        </span>
                        <button
                          type="button"
                          onClick={() => setRowLimit((prev) => prev + ROW_STEP)}
                          className="px-3 py-1.5 bg-emerald-600 hover:bg-emerald-700 text-white rounded-lg text-xs font-semibold transition-colors"
                        >
                          Show {Math.min(ROW_STEP, filteredSheetRows.length - visibleSheetRows.length)} more rows
                        </button>
                      </div>
                    )}
                  </>
                )}
              </div>
            </div>
          ) : badge.category === 'pdf' ? (
            <div className="flex-1 min-h-0 flex flex-col">
              {blobUrl ? (
                <iframe
                  data-testid="pdf-preview-frame"
                  src={blobUrl}
                  title={attachment.fileName}
                  className="w-full h-full border-0 bg-white"
                />
              ) : null}
            </div>
          ) : badge.category === 'image' ? (
            <div className="flex-1 min-h-0 flex flex-col">
              <div className="px-4 py-2 bg-white dark:bg-slate-900 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between shrink-0">
                <div className="flex items-center gap-2 text-xs text-slate-500 dark:text-slate-400">
                  <ImageIcon className="w-4 h-4 text-purple-600 dark:text-purple-400" />
                  <span>Image Preview</span>
                </div>
                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    data-testid="image-zoom-out"
                    onClick={() => setImageZoom((z) => Math.max(50, z - 25))}
                    disabled={imageZoom <= 50}
                    className="p-1.5 rounded-lg bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200 disabled:opacity-40 transition-colors"
                    title="Zoom Out"
                  >
                    <ZoomOut className="w-3.5 h-3.5" />
                  </button>
                  <span data-testid="image-zoom-label" className="text-xs font-semibold text-slate-700 dark:text-slate-200 w-12 text-center">
                    {imageZoom}%
                  </span>
                  <button
                    type="button"
                    data-testid="image-zoom-in"
                    onClick={() => setImageZoom((z) => Math.min(300, z + 25))}
                    disabled={imageZoom >= 300}
                    className="p-1.5 rounded-lg bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200 disabled:opacity-40 transition-colors"
                    title="Zoom In"
                  >
                    <ZoomIn className="w-3.5 h-3.5" />
                  </button>
                  <button
                    type="button"
                    data-testid="image-zoom-reset"
                    onClick={() => setImageZoom(100)}
                    className="p-1.5 rounded-lg bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200 transition-colors"
                    title="Reset Zoom"
                  >
                    <RotateCcw className="w-3.5 h-3.5" />
                  </button>
                </div>
              </div>
              <div className="flex-1 min-h-0 overflow-auto p-6 flex items-center justify-center bg-slate-100/70 dark:bg-slate-950">
                {blobUrl ? (
                  <img
                    data-testid="image-preview-img"
                    src={blobUrl}
                    alt={attachment.fileName}
                    style={{
                      transform: `scale(${imageZoom / 100})`,
                      transformOrigin: 'center center',
                    }}
                    className="max-w-full max-h-full object-contain rounded-lg shadow-md transition-transform duration-150"
                  />
                ) : null}
              </div>
            </div>
          ) : (
            <div className="flex-1 min-h-0 flex flex-col">
              <div className="px-4 py-2 bg-white dark:bg-slate-900 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between shrink-0">
                <div className="flex items-center gap-2 text-xs text-slate-500 dark:text-slate-400">
                  <FileText className="w-4 h-4 text-amber-600 dark:text-amber-400" />
                  <span>Text Preview{textTruncated ? ` (first ${MAX_TEXT_CHARS.toLocaleString()} characters)` : ''}</span>
                </div>
                <button
                  type="button"
                  onClick={handleCopyText}
                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-slate-100 dark:bg-slate-800 hover:bg-slate-200 dark:hover:bg-slate-700 text-slate-700 dark:text-slate-200 text-xs font-semibold transition-colors"
                >
                  {copiedText ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
                  {copiedText ? 'Copied' : 'Copy'}
                </button>
              </div>
              <div className="flex-1 min-h-0 overflow-auto p-4 sm:p-6 bg-white dark:bg-slate-950">
                <pre
                  data-testid="text-preview-pre"
                  className="text-xs font-mono text-slate-800 dark:text-slate-200 whitespace-pre-wrap break-words leading-relaxed"
                >
                  {textContent || '(Empty file)'}
                </pre>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
