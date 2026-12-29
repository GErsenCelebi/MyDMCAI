"use client";

import React, { useState } from 'react';
import {
  X, Download, Printer, Sparkles, MapPin, Check,
  Sun, Moon, Car, User, Building2
} from 'lucide-react';
import { formatDate } from '@/lib/utils';
import { useTenantBootstrap } from '@/context/TenantBootstrapContext';

interface DayFlight {
  type: 'arrival' | 'departure' | 'flight';
  flightNo: string;
  hour: string;
  airport: string;
}

interface DayHotel {
  hotelName: string;
  city: string;
  status: string;
  nights?: number;
  rooms?: any[];
  [key: string]: any;
}

interface DayExcursion {
  name: string;
  city: string;
  timeOfDay: 'Day' | 'Night';
  hour?: string;
  guideName?: string;
  pax?: number;
}

interface DayTransfer {
  description: string;
  company?: string;
  driver?: string;
}

export interface ItineraryDay {
  dayIndex: number;
  dateStr: string;
  dayOfWeek: string;
  formattedDate: string;
  fullFormattedDate: string;
  isArrivalDay: boolean;
  isDepartureDay: boolean;
  isTransitionDay?: boolean;
  city: string;
  dailyPlan?: {
    routeSegment?: string;
    programContent?: string;
    overnightCity?: string;
    matchMode?: string;
    isManuallyEdited?: boolean;
  } | null;
  flights: DayFlight[];
  hotels: DayHotel[];
  excursions: DayExcursion[];
  transfers: DayTransfer[];
}

interface TourPlanExportModalProps {
  isOpen: boolean;
  onClose: () => void;
  tour: {
    id: number;
    tourCode: string;
    destination: string;
    arrivalDate: string;
    endDate: string;
    pax: number;
    adults?: number;
    children?: number;
    infants?: number;
    tourStatus?: { name: string };
    [key: string]: any;
  };
  daysWithData: ItineraryDay[];
  projectName?: string;
}

function escapeHtml(raw: string): string {
  return String(raw ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

function wrapCanvasText(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string[] {
  const result: string[] = [];
  if (!text) return result;
  const paragraphs = String(text).split(/\r?\n/);
  for (const para of paragraphs) {
    const trimmed = para.trim();
    if (!trimmed) continue;
    const words = trimmed.split(/\s+/);
    let line = '';
    for (const word of words) {
      const candidate = line ? `${line} ${word}` : word;
      if (ctx.measureText(candidate).width <= maxWidth) {
        line = candidate;
      } else {
        if (line) result.push(line);
        if (ctx.measureText(word).width <= maxWidth) {
          line = word;
        } else {
          let chunk = '';
          for (const ch of word) {
            if (ctx.measureText(chunk + ch).width <= maxWidth) {
              chunk += ch;
            } else {
              if (chunk) result.push(chunk);
              chunk = ch;
            }
          }
          line = chunk;
        }
      }
    }
    if (line) result.push(line);
  }
  return result;
}

function truncateCanvasText(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string {
  const str = String(text ?? '').trim();
  if (!str) return '';
  if (ctx.measureText(str).width <= maxWidth) return str;
  const ellipsis = '…';
  let out = str;
  while (out.length > 1 && ctx.measureText(out + ellipsis).width > maxWidth) {
    out = out.slice(0, -1);
  }
  return out.trimEnd() + ellipsis;
}

export default function TourPlanExportModal({
  isOpen,
  onClose,
  tour,
  daysWithData,
}: TourPlanExportModalProps) {
  const { tenant: tenantConfig } = useTenantBootstrap();
  const isUnoClassic = Boolean(
    tenantConfig?.isUnoClassic ||
      tenantConfig?.branding?.isUnoClassic ||
      tenantConfig?.slug === 'uno-dmc'
  );
  const brandName = isUnoClassic
    ? 'UNO DMC'
    : (tenantConfig?.branding?.brandName || tenantConfig?.displayName || 'Workspace');
  const brandBadge = isUnoClassic
    ? 'Central Europe DMC'
    : (tenantConfig?.branding?.subtitle || 'Destination Management');
  const brandSubtitleLine = isUnoClassic
    ? 'DESTINATION MANAGEMENT COMPANY • PRAGUE • VIENNA • BUDAPEST'
    : `${(tenantConfig?.legalName || brandName).toUpperCase()} • ${brandBadge.toUpperCase()}`;
  const footerLeftText = isUnoClassic
    ? 'UNO DMC s.r.o. • Klimentská 1207/10, 110 00 Praha 1, Czech Republic • operations@uno-dmc.cz • Emergency 24/7 Hotline'
    : `${tenantConfig?.legalName || brandName} • ${brandBadge}`;
  const primaryAccent = tenantConfig?.branding?.primaryColor || '#2563EB';

  const [clientTitle, setClientTitle] = useState(`${tour.tourCode} — ${tour.destination || 'Central Europe Tour'}`);
  const [documentNote, setDocumentNote] = useState('Official operating schedule including flights, hotel roomings, and sightseeing activities.');
  const [viewMode, setViewMode] = useState<'cards' | 'table'>('cards');
  const [isGeneratingImage, setIsGeneratingImage] = useState(false);
  const [imageDownloaded, setImageDownloaded] = useState(false);

  const totalDays = daysWithData.length;
  const totalNights = Math.max(1, totalDays - 1);
  const totalExcursions = daysWithData.reduce((acc, d) => acc + d.excursions.length, 0);
  const totalDailyPlans = daysWithData.filter(
    (d) => d.dailyPlan && (d.dailyPlan.programContent?.trim() || d.dailyPlan.routeSegment?.trim())
  ).length;

  const operatingProgramSummary =
    totalExcursions > 0 && totalDailyPlans > 0
      ? `${totalDailyPlans} Planned Days • ${totalExcursions} Excursions`
      : totalDailyPlans > 0
      ? `${totalDailyPlans} / ${totalDays} Daily Plans`
      : `${totalExcursions} Excursions Scheduled`;

  if (!isOpen) return null;

  // ──── CLEAN MULTI-PAGE VECTOR PDF HTML BUILDER ────
  const buildPrintableHtml = (): string => {
    const safeTitle = escapeHtml(clientTitle);
    const safeNote = escapeHtml(documentNote);
    const safeTourCode = escapeHtml(tour.tourCode);
    const safeStatus = escapeHtml((tour.tourStatus?.name || 'Confirmed').toUpperCase());
    const safeBrandName = escapeHtml(brandName);
    const safeBrandBadge = escapeHtml(brandBadge);
    const safeFooterLeft = escapeHtml(footerLeftText);
    const safeAccent = escapeHtml(primaryAccent);
    const dateRange = `${escapeHtml(formatDate(tour.arrivalDate))} → ${escapeHtml(formatDate(tour.endDate))}`;
    const paxLine = `${tour.pax} Guests (${tour.adults ?? tour.pax}A, ${tour.children ?? 0}C)`;

    const renderRoomsText = (rooms?: any[]) =>
      (rooms || []).map((r: any) => (typeof r === 'string' ? r : `${r.count}x ${r.type}`));

    const cardsHtml = daysWithData
      .map((day) => {
        const hasDailyPlan = Boolean(
          day.dailyPlan && (day.dailyPlan.routeSegment?.trim() || day.dailyPlan.programContent?.trim())
        );
        const isEmpty =
          !hasDailyPlan &&
          day.flights.length === 0 &&
          day.hotels.length === 0 &&
          day.excursions.length === 0 &&
          day.transfers.length === 0;

        const borderCol = day.isArrivalDay ? '#10B981' : day.isDepartureDay ? '#F43F5E' : '#CBD5E1';
        const badgeBg = day.isArrivalDay ? '#059669' : day.isDepartureDay ? '#E11D48' : '#4F46E5';

        const statusBadge = day.isArrivalDay
          ? `<span class="tag tag-arrival">Arrival</span>`
          : day.isDepartureDay
          ? `<span class="tag tag-departure">Departure</span>`
          : '';

        const transitBadge = day.isTransitionDay ? `<span class="tag tag-transit">Transit Day</span>` : '';

        const dailyPlanHtml =
          hasDailyPlan && day.dailyPlan
            ? `<div class="block block-plan">
                <div class="block-label plan-label">🗺️ ${escapeHtml(day.dailyPlan.routeSegment || day.city)}</div>
                ${day.dailyPlan.programContent ? `<div class="plan-body">${escapeHtml(day.dailyPlan.programContent).replace(/\r?\n/g, '<br/>')}</div>` : ''}
                ${
                  day.dailyPlan.overnightCity &&
                  day.dailyPlan.overnightCity.trim().toLowerCase() !== (day.city || '').trim().toLowerCase()
                    ? `<div class="plan-overnight">🌙 Overnight: ${escapeHtml(day.dailyPlan.overnightCity)}</div>`
                    : ''
                }
              </div>`
            : '';

        const flightsHtml = day.flights
          .map(
            (f) => `<div class="block block-flight">
              <div class="row-between">
                <span class="block-label flight-label">✈️ ${escapeHtml(f.type.toUpperCase())} FLIGHT</span>
                ${f.hour ? `<span class="meta-time">⏰ ${escapeHtml(f.hour)}</span>` : ''}
              </div>
              <div class="block-title">${escapeHtml(f.flightNo)}</div>
              <div class="block-sub">${escapeHtml(f.airport)}</div>
            </div>`
          )
          .join('');

        const hotelsHtml = day.hotels
          .map((h) => {
            const roomTags = renderRoomsText(h.rooms)
              .map((rt) => `<span class="room-pill">${escapeHtml(rt)}</span>`)
              .join('');
            const statusClass =
              h.status === 'Check-in' ? 'h-in' : h.status === 'Check-out' ? 'h-out' : 'h-stay';
            return `<div class="block block-hotel">
              <div class="row-between">
                <span class="block-sub strong">🏨 ${escapeHtml(h.city)}${h.nights ? ` (${h.nights} Nights)` : ''}</span>
                <span class="tag ${statusClass}">${escapeHtml(h.status)}</span>
              </div>
              <div class="block-title">${escapeHtml(h.hotelName)}</div>
              ${roomTags ? `<div class="rooms-wrap">${roomTags}</div>` : ''}
            </div>`;
          })
          .join('');

        const excursionsHtml = day.excursions
          .map((e) => {
            const isNight = e.timeOfDay === 'Night';
            return `<div class="block ${isNight ? 'block-night' : 'block-day'}">
              <div class="row-between">
                <span class="block-label ${isNight ? 'night-label' : 'day-label'}">${isNight ? '🌙 NIGHT TOUR' : '☀️ DAY TOUR'}</span>
                ${e.hour ? `<span class="meta-time">⏰ ${escapeHtml(e.hour)}</span>` : ''}
              </div>
              <div class="block-title">${escapeHtml(e.name)}</div>
              ${e.guideName ? `<div class="block-sub">👤 Guide: ${escapeHtml(e.guideName)}</div>` : ''}
            </div>`;
          })
          .join('');

        const transfersHtml = day.transfers
          .map(
            (t) => `<div class="block block-transfer">
              🚌 ${escapeHtml(t.description)}${t.driver ? ` • Driver: ${escapeHtml(t.driver)}` : ''}
            </div>`
          )
          .join('');

        const emptyHtml = isEmpty
          ? `<div class="block block-empty">Leisure Day in ${escapeHtml(day.city)}</div>`
          : '';

        return `<article class="day-card" style="border-color:${borderCol};">
          <div class="day-head">
            <div class="day-head-left">
              <span class="day-badge" style="background:${badgeBg};">Day ${day.dayIndex}</span>
              <span class="day-date">${escapeHtml(day.dayOfWeek)}, ${escapeHtml(day.formattedDate)}</span>
            </div>
            ${statusBadge}
          </div>
          <div class="city-strip">
            <span class="city-name">📍 ${escapeHtml(day.city)}</span>
            ${transitBadge}
          </div>
          <div class="day-body">
            ${dailyPlanHtml}${flightsHtml}${hotelsHtml}${excursionsHtml}${transfersHtml}${emptyHtml}
          </div>
        </article>`;
      })
      .join('');

    const tableRowsHtml = daysWithData
      .map((d) => {
        const badgeBg = d.isArrivalDay ? '#059669' : d.isDepartureDay ? '#E11D48' : '#4F46E5';
        const hasPlan = Boolean(d.dailyPlan && (d.dailyPlan.routeSegment?.trim() || d.dailyPlan.programContent?.trim()));
        const isEmpty =
          !hasPlan && d.flights.length === 0 && d.hotels.length === 0 && d.excursions.length === 0 && d.transfers.length === 0;
        return `<tr>
          <td class="col-day">
            <div><span class="day-badge-sm" style="background:${badgeBg};">Day ${d.dayIndex}</span> <strong>${escapeHtml(d.formattedDate)}</strong></div>
            <div class="muted-sm">${escapeHtml(d.dayOfWeek)}</div>
          </td>
          <td class="col-route">
            <div class="city-txt">${escapeHtml(d.city)}${d.isTransitionDay ? ' <span class="tag tag-transit">Transit</span>' : ''}</div>
            ${
              hasPlan && d.dailyPlan
                ? `<div class="tbl-plan"><strong>${escapeHtml(d.dailyPlan.routeSegment || d.city)}:</strong> ${escapeHtml(d.dailyPlan.programContent || '').replace(/\r?\n/g, '<br/>')}${
                    d.dailyPlan.overnightCity && d.dailyPlan.overnightCity.trim().toLowerCase() !== (d.city || '').trim().toLowerCase()
                      ? `<div class="plan-overnight">🌙 Overnight: ${escapeHtml(d.dailyPlan.overnightCity)}</div>`
                      : ''
                  }</div>`
                : ''
            }
            ${isEmpty ? `<div class="muted-sm">Leisure Day in ${escapeHtml(d.city)}</div>` : ''}
          </td>
          <td class="col-cell">
            ${d.flights.map((f) => `<div class="tbl-item"><strong>✈️ ${escapeHtml(f.flightNo)}</strong> (${escapeHtml(f.airport)})${f.hour ? ` • ${escapeHtml(f.hour)}` : ''}</div>`).join('')}
            ${d.transfers.map((t) => `<div class="tbl-item muted-sm">🚌 ${escapeHtml(t.description)}</div>`).join('')}
          </td>
          <td class="col-cell">
            ${d.hotels
              .map((h) => {
                const rs = renderRoomsText(h.rooms).join(', ');
                return `<div class="tbl-item"><strong>🏨 ${escapeHtml(h.hotelName)}</strong> <span class="tag h-stay">${escapeHtml(h.status)}</span>${rs ? `<div class="muted-sm">${escapeHtml(rs)}</div>` : ''}</div>`;
              })
              .join('')}
          </td>
          <td class="col-cell">
            ${d.excursions
              .map(
                (e) => `<div class="tbl-item">${e.timeOfDay === 'Night' ? '🌙' : '☀️'} <strong>${escapeHtml(e.name)}</strong>${e.guideName ? `<div class="muted-sm">Guide: ${escapeHtml(e.guideName)}</div>` : ''}</div>`
              )
              .join('')}
          </td>
        </tr>`;
      })
      .join('');

    return `<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <title>${safeTourCode} — Client Tour Plan</title>
  <style>
    @page { size: A4 portrait; margin: 12mm; }
    * { box-sizing: border-box; -webkit-print-color-adjust: exact !important; print-color-adjust: exact !important; }
    body {
      margin: 0;
      padding: 0;
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
      color: #0F172A;
      background: #FFFFFF;
      font-size: 11px;
      line-height: 1.4;
    }
    .doc-wrap { width: 100%; }
    .doc-header {
      border: 1.5px solid #CBD5E1;
      border-top: 4px solid ${safeAccent};
      border-radius: 10px;
      padding: 14px 16px;
      margin-bottom: 12px;
      background: #F8FAFC;
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 16px;
      break-inside: avoid;
      page-break-inside: avoid;
    }
    .brand-row { display: flex; align-items: center; gap: 8px; }
    .brand-name { font-size: 19px; font-weight: 900; letter-spacing: -0.02em; color: #0F172A; }
    .brand-badge { font-size: 9px; font-weight: 800; padding: 2px 7px; border-radius: 4px; background: #DBEAFE; color: #1E40AF; border: 1px solid #93C5FD; text-transform: uppercase; letter-spacing: 0.04em; }
    .doc-title { margin: 5px 0 3px; font-size: 15px; font-weight: 800; color: #1D4ED8; }
    .doc-note { margin: 0; font-size: 10.5px; color: #475569; }
    .doc-meta-right { text-align: right; flex-shrink: 0; }
    .tour-code-line { font-size: 10px; font-weight: 800; color: #0F172A; margin-bottom: 6px; letter-spacing: 0.02em; }
    .kpi-row { display: flex; gap: 6px; justify-content: flex-end; flex-wrap: wrap; }
    .kpi-box { background: #FFFFFF; border: 1px solid #CBD5E1; border-radius: 7px; padding: 5px 9px; text-align: center; min-width: 82px; }
    .kpi-lbl { font-size: 8.5px; font-weight: 800; color: #64748B; text-transform: uppercase; letter-spacing: 0.04em; }
    .kpi-val { font-size: 10.5px; font-weight: 800; color: #0F172A; margin-top: 1px; white-space: nowrap; }
    .sub-strip {
      display: flex;
      gap: 12px;
      margin-bottom: 12px;
      padding: 6px 12px;
      border-radius: 6px;
      background: #EFF6FF;
      border: 1px solid #BFDBFE;
      font-size: 9.5px;
      color: #1E3A8A;
      font-weight: 600;
      justify-content: space-between;
      break-inside: avoid;
      page-break-inside: avoid;
    }
    .cards-grid {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 12px;
      align-items: stretch;
    }
    .day-card {
      border: 1.5px solid #CBD5E1;
      border-radius: 9px;
      background: #FFFFFF;
      overflow: hidden;
      display: flex;
      flex-direction: column;
      break-inside: avoid;
      page-break-inside: avoid;
    }
    .day-head {
      padding: 7px 10px;
      background: #F1F5F9;
      border-bottom: 1px solid #E2E8F0;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 6px;
    }
    .day-head-left { display: flex; align-items: center; gap: 7px; }
    .day-badge { color: #FFFFFF; font-weight: 800; font-size: 10px; padding: 2px 7px; border-radius: 4px; }
    .day-badge-sm { color: #FFFFFF; font-weight: 800; font-size: 9px; padding: 1.5px 5px; border-radius: 3px; display: inline-block; }
    .day-date { font-weight: 700; font-size: 10.5px; color: #0F172A; }
    .city-strip {
      padding: 5px 10px;
      background: #F5F3FF;
      border-bottom: 1px solid #DDD6FE;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 6px;
    }
    .city-name { font-weight: 700; font-size: 10.5px; color: #5B21B6; }
    .day-body { padding: 9px 10px; display: flex; flex-direction: column; gap: 7px; flex: 1; }
    .block { border-radius: 6px; padding: 7px 8px; border: 1px solid #E2E8F0; background: #F8FAFC; }
    .block-plan { background: #EEF2FF; border-color: #C7D2FE; }
    .block-flight { background: #F0F9FF; border-color: #BAE6FD; }
    .block-hotel { background: #F8FAFC; border-color: #CBD5E1; }
    .block-day { background: #FFFBEB; border-color: #FDE68A; }
    .block-night { background: #FAF5FF; border-color: #E9D5FF; }
    .block-transfer { background: #F1F5F9; border-color: #CBD5E1; font-size: 10px; color: #334155; }
    .block-empty { background: #F8FAFC; border-style: dashed; border-color: #CBD5E1; color: #64748B; text-align: center; font-style: italic; font-size: 10px; }
    .block-label { font-size: 9.5px; font-weight: 800; letter-spacing: 0.01em; }
    .plan-label { color: #3730A3; margin-bottom: 3px; }
    .flight-label { color: #0369A1; }
    .day-label { color: #B45309; }
    .night-label { color: #7E22CE; }
    .plan-body { font-size: 10.5px; color: #1E293B; line-height: 1.45; }
    .plan-overnight { margin-top: 4px; font-size: 9.5px; font-weight: 700; color: #4338CA; }
    .block-title { font-size: 11px; font-weight: 800; color: #0F172A; margin-top: 2px; }
    .block-sub { font-size: 9.5px; color: #475569; margin-top: 1px; }
    .block-sub.strong { font-weight: 700; color: #334155; }
    .row-between { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .meta-time { font-size: 9.5px; font-weight: 700; color: #475569; }
    .rooms-wrap { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 4px; }
    .room-pill { font-size: 9px; font-weight: 600; background: #FFFFFF; border: 1px solid #CBD5E1; color: #334155; padding: 1px 5px; border-radius: 3px; }
    .tag { font-size: 8.5px; font-weight: 800; padding: 1.5px 5px; border-radius: 3px; white-space: nowrap; }
    .tag-arrival { background: #D1FAE5; color: #065F46; border: 1px solid #6EE7B7; }
    .tag-departure { background: #FFE4E6; color: #9F1239; border: 1px solid #FDA4AF; }
    .tag-transit { background: #EDE9FE; color: #5B21B6; border: 1px solid #C4B5FD; }
    .h-in { background: #D1FAE5; color: #065F46; border: 1px solid #6EE7B7; }
    .h-out { background: #FFE4E6; color: #9F1239; border: 1px solid #FDA4AF; }
    .h-stay { background: #E0E7FF; color: #3730A3; border: 1px solid #A5B4FC; }
    table.sched-table { width: 100%; border-collapse: collapse; font-size: 10px; border: 1px solid #CBD5E1; }
    table.sched-table thead { display: table-header-group; }
    table.sched-table th { background: #F1F5F9; color: #334155; text-align: left; font-size: 9px; font-weight: 800; text-transform: uppercase; letter-spacing: 0.03em; padding: 7px 8px; border-bottom: 1.5px solid #CBD5E1; }
    table.sched-table td { padding: 7px 8px; border-bottom: 1px solid #E2E8F0; vertical-align: top; }
    table.sched-table tr { break-inside: avoid; page-break-inside: avoid; }
    .col-day { width: 14%; white-space: nowrap; }
    .col-route { width: 32%; }
    .col-cell { width: 18%; }
    .city-txt { font-weight: 700; color: #5B21B6; margin-bottom: 2px; }
    .tbl-plan { font-size: 10px; color: #1E293B; line-height: 1.4; }
    .tbl-item { margin-bottom: 4px; }
    .muted-sm { font-size: 9px; color: #64748B; }
    .doc-footer {
      margin-top: 14px;
      padding: 8px 12px;
      border-top: 1.5px solid #CBD5E1;
      display: flex;
      justify-content: space-between;
      align-items: center;
      font-size: 9px;
      color: #475569;
      break-inside: avoid;
      page-break-inside: avoid;
    }
    .doc-footer-right { color: #1D4ED8; font-weight: 800; letter-spacing: 0.03em; }
  </style>
</head>
<body>
  <div class="doc-wrap">
    <header class="doc-header">
      <div>
        <div class="brand-row">
          <span class="brand-name">${safeBrandName}</span>
          <span class="brand-badge">${safeBrandBadge}</span>
        </div>
        <h1 class="doc-title">${safeTitle}</h1>
        <p class="doc-note">${safeNote}</p>
      </div>
      <div class="doc-meta-right">
        <div class="tour-code-line">TOUR CODE: ${safeTourCode} • ${safeStatus}</div>
        <div class="kpi-row">
          <div class="kpi-box">
            <div class="kpi-lbl">Duration</div>
            <div class="kpi-val">${totalDays} Days / ${totalNights} Nights</div>
          </div>
          <div class="kpi-box">
            <div class="kpi-lbl">Travelers</div>
            <div class="kpi-val">${escapeHtml(paxLine)}</div>
          </div>
          <div class="kpi-box">
            <div class="kpi-lbl">Dates</div>
            <div class="kpi-val">${dateRange}</div>
          </div>
        </div>
      </div>
    </header>

    <div class="sub-strip">
      <span>DESTINATION: ${escapeHtml(tour.destination || 'Central Europe')}</span>
      <span>PROGRAM: ${escapeHtml(operatingProgramSummary)}</span>
      <span>STATUS: ${safeStatus}</span>
    </div>

    ${
      viewMode === 'table'
        ? `<table class="sched-table">
            <thead>
              <tr>
                <th>Day / Date</th>
                <th>City &amp; Daily Program</th>
                <th>Flights &amp; Transfers</th>
                <th>Hotel Stay &amp; Rooms</th>
                <th>Excursions &amp; Guide</th>
              </tr>
            </thead>
            <tbody>${tableRowsHtml}</tbody>
          </table>`
        : `<section class="cards-grid">${cardsHtml}</section>`
    }

    <footer class="doc-footer">
      <span>${safeFooterLeft}</span>
      <span class="doc-footer-right">CONFIDENTIAL CLIENT OPERATING PLAN</span>
    </footer>
  </div>
</body>
</html>`;
  };

  // ──── VECTOR PDF EXPORT (Clean Hidden Print Iframe) ────
  const handleExportPdf = () => {
    const html = buildPrintableHtml();
    const existing = document.getElementById('mydmc-tour-plan-print-iframe');
    if (existing) existing.remove();

    const iframe = document.createElement('iframe');
    iframe.id = 'mydmc-tour-plan-print-iframe';
    iframe.setAttribute('data-testid', 'tour-plan-print-iframe');
    iframe.setAttribute('title', `${tour.tourCode} Printable Tour Plan`);
    iframe.style.position = 'fixed';
    iframe.style.right = '0';
    iframe.style.bottom = '0';
    iframe.style.width = '0';
    iframe.style.height = '0';
    iframe.style.border = '0';
    iframe.style.visibility = 'hidden';
    document.body.appendChild(iframe);

    const iframeWin = iframe.contentWindow;
    const iframeDoc = iframeWin?.document;
    if (!iframeWin || !iframeDoc) {
      iframe.remove();
      window.print();
      return;
    }

    iframeDoc.open();
    iframeDoc.write(html);
    iframeDoc.close();

    const cleanup = () => {
      setTimeout(() => {
        if (iframe.parentNode) iframe.parentNode.removeChild(iframe);
      }, 300);
    };

    iframeWin.addEventListener('afterprint', cleanup, { once: true });
    setTimeout(() => {
      try {
        iframeWin.focus();
        iframeWin.print();
      } catch (err) {
        console.error('Failed to trigger iframe print:', err);
      } finally {
        setTimeout(() => {
          if (iframe.parentNode) iframe.parentNode.removeChild(iframe);
        }, 60000);
      }
    }, 150);
  };

  // ──── HIGH-RES PNG IMAGE EXPORT (2800px Canvas, Dynamic Height, Cards & Table) ────
  const handleExportImage = async () => {
    setIsGeneratingImage(true);
    setImageDownloaded(false);

    try {
      const canvas = document.createElement('canvas');
      const ctx = canvas.getContext('2d');
      if (!ctx) {
        setIsGeneratingImage(false);
        return;
      }

      const scale = 2; // 2x High-DPI => 2800px wide
      const baseWidth = 1400;
      const sidePad = 40;
      const innerWidth = baseWidth - sidePad * 2;
      const fontFamily = 'system-ui, -apple-system, "Segoe UI", Roboto, sans-serif';

      // Pre-measure adaptive header text
      ctx.font = `bold 21px ${fontFamily}`;
      const titleLines = wrapCanvasText(ctx, clientTitle, baseWidth - 460).slice(0, 3);
      ctx.font = `12px ${fontFamily}`;
      const noteLines = wrapCanvasText(ctx, documentNote, baseWidth - 460).slice(0, 2);
      const headerHeight = Math.max(152, 92 + titleLines.length * 26 + noteLines.length * 18 + 16);

      const pillY = headerHeight + 18;
      const pillHeight = 56;
      const contentStartY = pillY + pillHeight + 22;

      type MeasuredCard = {
        day: ItineraryDay;
        planLines: string[];
        hasDailyPlan: boolean;
        hasOvernight: boolean;
        transferLines: string[][];
        isEmpty: boolean;
        contentHeight: number;
      };

      type MeasuredTableRow = {
        day: ItineraryDay;
        routeLines: string[];
        flightLines: string[];
        hotelLines: string[];
        excursionLines: string[];
        height: number;
      };

      let measuredCards: MeasuredCard[] = [];
      const rowHeights: number[] = [];
      let measuredRows: MeasuredTableRow[] = [];
      let bodyHeight = 0;

      const cardsPerRow = 2;
      const cardGap = 20;
      const cardWidth = (innerWidth - cardGap) / cardsPerRow;
      const blockPadX = 12;
      const blockInnerW = cardWidth - 20 - blockPadX * 2;

      if (viewMode === 'cards') {
        measuredCards = daysWithData.map((day) => {
          const hasDailyPlan = Boolean(
            day.dailyPlan && (day.dailyPlan.routeSegment?.trim() || day.dailyPlan.programContent?.trim())
          );
          const hasOvernight = Boolean(
            day.dailyPlan?.overnightCity &&
              day.dailyPlan.overnightCity.trim().toLowerCase() !== (day.city || '').trim().toLowerCase()
          );

          ctx.font = `12px ${fontFamily}`;
          const planLines =
            hasDailyPlan && day.dailyPlan?.programContent
              ? wrapCanvasText(ctx, day.dailyPlan.programContent, blockInnerW)
              : [];

          ctx.font = `11px ${fontFamily}`;
          const transferLines = day.transfers.map((t) =>
            wrapCanvasText(ctx, `🚌 ${t.description}${t.driver ? ` (Driver: ${t.driver})` : ''}`, blockInnerW)
          );

          const isEmpty =
            !hasDailyPlan &&
            day.flights.length === 0 &&
            day.hotels.length === 0 &&
            day.excursions.length === 0 &&
            day.transfers.length === 0;

          let h = 42 + 28 + 12 + 12;
          if (hasDailyPlan) {
            const planH = 30 + planLines.length * 18 + (hasOvernight ? 20 : 0) + 10;
            h += planH + 8;
          }
          day.flights.forEach(() => { h += 52 + 8; });
          day.hotels.forEach((ht) => { h += (ht.rooms && ht.rooms.length > 0 ? 70 : 54) + 8; });
          day.excursions.forEach(() => { h += 56 + 8; });
          transferLines.forEach((tl) => { h += (16 + tl.length * 16) + 8; });
          if (isEmpty) { h += 46 + 8; }
          return { day, planLines, hasDailyPlan, hasOvernight, transferLines, isEmpty, contentHeight: h };
        });

        const rowCount = Math.ceil(measuredCards.length / cardsPerRow);
        for (let r = 0; r < rowCount; r++) {
          const slice = measuredCards.slice(r * cardsPerRow, r * cardsPerRow + cardsPerRow);
          const maxH = Math.max(210, ...slice.map((c) => c.contentHeight));
          rowHeights.push(maxH);
          bodyHeight += maxH + cardGap;
        }
      } else {
        const colWidths = [150, 410, 240, 260, 260];
        ctx.font = `11px ${fontFamily}`;
        measuredRows = daysWithData.map((d) => {
          const hasPlan = Boolean(d.dailyPlan && (d.dailyPlan.routeSegment?.trim() || d.dailyPlan.programContent?.trim()));
          const routeRaw =
            hasPlan && d.dailyPlan
              ? `${d.city}\n${d.dailyPlan.routeSegment ? `${d.dailyPlan.routeSegment}: ` : ''}${d.dailyPlan.programContent || ''}${
                  d.dailyPlan.overnightCity && d.dailyPlan.overnightCity.trim().toLowerCase() !== (d.city || '').trim().toLowerCase()
                    ? `\nOvernight: ${d.dailyPlan.overnightCity}`
                    : ''
                }`
              : d.flights.length === 0 && d.hotels.length === 0 && d.excursions.length === 0 && d.transfers.length === 0
              ? `${d.city}\nLeisure Day in ${d.city}`
              : d.city;
          const routeLines = wrapCanvasText(ctx, routeRaw, colWidths[1] - 20);
          const flightLines = d.flights
            .flatMap((f) => wrapCanvasText(ctx, `✈️ ${f.flightNo} (${f.airport})${f.hour ? ` • ${f.hour}` : ''}`, colWidths[2] - 20))
            .concat(d.transfers.flatMap((t) => wrapCanvasText(ctx, `🚌 ${t.description}`, colWidths[2] - 20)));
          const hotelLines = d.hotels.flatMap((h) => {
            const rs = (h.rooms || []).map((rm: any) => (typeof rm === 'string' ? rm : `${rm.count}x ${rm.type}`)).join(', ');
            return wrapCanvasText(ctx, `🏨 ${h.hotelName} [${h.status}]${rs ? `\n${rs}` : ''}`, colWidths[3] - 20);
          });
          const excursionLines = d.excursions.flatMap((e) =>
            wrapCanvasText(ctx, `${e.timeOfDay === 'Night' ? '🌙' : '☀️'} ${e.name}${e.guideName ? ` (Guide: ${e.guideName})` : ''}`, colWidths[4] - 20)
          );
          const maxLines = Math.max(2, routeLines.length, flightLines.length, hotelLines.length, excursionLines.length);
          return { day: d, routeLines, flightLines, hotelLines, excursionLines, height: Math.max(54, maxLines * 17 + 22) };
        });
        bodyHeight = 40 + measuredRows.reduce((s, r) => s + r.height, 0) + 20;
      }

      const footerHeight = 60;
      const baseHeight = contentStartY + bodyHeight + 24 + footerHeight;

      canvas.width = baseWidth * scale;
      canvas.height = baseHeight * scale;
      ctx.scale(scale, scale);

      // Background
      ctx.fillStyle = '#0B0F19';
      ctx.fillRect(0, 0, baseWidth, baseHeight);

      // ──── HEADER ────
      ctx.fillStyle = '#0F172A';
      ctx.fillRect(0, 0, baseWidth, headerHeight);
      ctx.fillStyle = primaryAccent;
      ctx.fillRect(0, headerHeight - 3, baseWidth, 3);

      ctx.fillStyle = '#FFFFFF';
      ctx.font = `bold 30px ${fontFamily}`;
      ctx.fillText(brandName, sidePad, 46);

      ctx.fillStyle = '#94A3B8';
      ctx.font = `12px ${fontFamily}`;
      ctx.fillText(brandSubtitleLine, sidePad, 68);

      ctx.fillStyle = '#60A5FA';
      ctx.font = `bold 21px ${fontFamily}`;
      titleLines.forEach((ln, i) => {
        ctx.fillText(ln, sidePad, 98 + i * 26);
      });

      const noteStartY = 98 + titleLines.length * 26;
      ctx.fillStyle = '#CBD5E1';
      ctx.font = `12px ${fontFamily}`;
      noteLines.forEach((ln, i) => {
        ctx.fillText(ln, sidePad, noteStartY + i * 18);
      });

      // Header Meta (Right)
      ctx.textAlign = 'right';
      ctx.fillStyle = '#FFFFFF';
      ctx.font = `bold 13px ${fontFamily}`;
      ctx.fillText(`TOUR CODE: ${tour.tourCode}`, baseWidth - sidePad, 44);
      ctx.fillStyle = '#94A3B8';
      ctx.font = `12px ${fontFamily}`;
      ctx.fillText(`${formatDate(tour.arrivalDate)} → ${formatDate(tour.endDate)} (${totalDays} Days / ${totalNights} Nights)`, baseWidth - sidePad, 68);
      ctx.fillText(`TOTAL PAX: ${tour.pax} Guests (${tour.adults ?? tour.pax} Adults, ${tour.children ?? 0} Children)`, baseWidth - sidePad, 90);
      ctx.fillText(`STATUS: ${(tour.tourStatus?.name || 'Confirmed').toUpperCase()}`, baseWidth - sidePad, 112);
      ctx.textAlign = 'left';

      // ──── KPI PILLS STRIP ────
      const pillGap = 15;
      const pillWidth = (innerWidth - pillGap * 3) / 4;
      const kpis = [
        { label: 'OPERATING DURATION', val: `${totalDays} Days / ${totalNights} Nights`, col: primaryAccent },
        { label: 'DESTINATION ROUTE', val: tour.destination || 'Central Europe', col: '#7C3AED' },
        { label: 'TRAVELERS', val: `${tour.pax} Guests (${tour.adults ?? tour.pax}A, ${tour.children ?? 0}C)`, col: '#D97706' },
        { label: 'OPERATING PROGRAM', val: operatingProgramSummary, col: '#059669' },
      ];
      kpis.forEach((kpi, idx) => {
        const px = sidePad + idx * (pillWidth + pillGap);
        ctx.fillStyle = '#1E293B';
        ctx.beginPath();
        ctx.roundRect(px, pillY, pillWidth, pillHeight, 8);
        ctx.fill();

        ctx.fillStyle = kpi.col;
        ctx.fillRect(px, pillY, 4, pillHeight);

        ctx.fillStyle = '#94A3B8';
        ctx.font = `bold 10px ${fontFamily}`;
        ctx.fillText(kpi.label, px + 14, pillY + 21);

        ctx.fillStyle = '#F8FAFC';
        ctx.font = `bold 13px ${fontFamily}`;
        ctx.fillText(truncateCanvasText(ctx, kpi.val, pillWidth - 26), px + 14, pillY + 43);
      });

      if (viewMode === 'cards') {
        let currentRowY = contentStartY;
        const rowCount = Math.ceil(measuredCards.length / cardsPerRow);

        for (let r = 0; r < rowCount; r++) {
          const rowH = rowHeights[r];
          const slice = measuredCards.slice(r * cardsPerRow, r * cardsPerRow + cardsPerRow);

          slice.forEach((mc, col) => {
            const { day, planLines, hasDailyPlan, hasOvernight, transferLines, isEmpty } = mc;
            const cardX = sidePad + col * (cardWidth + cardGap);
            const cardY = currentRowY;

            // Card Container
            ctx.fillStyle = '#111827';
            ctx.beginPath();
            ctx.roundRect(cardX, cardY, cardWidth, rowH, 12);
            ctx.fill();
            ctx.strokeStyle = day.isArrivalDay ? '#059669' : day.isDepartureDay ? '#E11D48' : '#334155';
            ctx.lineWidth = 1.5;
            ctx.stroke();

            // Card Header
            ctx.fillStyle = '#1F2937';
            ctx.beginPath();
            ctx.roundRect(cardX, cardY, cardWidth, 42, [12, 12, 0, 0]);
            ctx.fill();

            // Day Number Badge
            ctx.fillStyle = day.isArrivalDay ? '#059669' : day.isDepartureDay ? '#E11D48' : '#4F46E5';
            ctx.beginPath();
            ctx.roundRect(cardX + 10, cardY + 8, 66, 26, 6);
            ctx.fill();
            ctx.fillStyle = '#FFFFFF';
            ctx.font = `bold 12px ${fontFamily}`;
            ctx.fillText(`Day ${day.dayIndex}`, cardX + 20, cardY + 25);

            // Date
            ctx.fillStyle = '#F3F4F6';
            ctx.font = `bold 13px ${fontFamily}`;
            ctx.fillText(`${day.dayOfWeek}, ${day.formattedDate}`, cardX + 86, cardY + 25);

            // Arrival / Departure Badge
            if (day.isArrivalDay || day.isDepartureDay) {
              ctx.fillStyle = day.isArrivalDay ? '#065F46' : '#9F1239';
              ctx.beginPath();
              ctx.roundRect(cardX + cardWidth - 98, cardY + 9, 88, 24, 6);
              ctx.fill();
              ctx.fillStyle = '#FFFFFF';
              ctx.font = `bold 11px ${fontFamily}`;
              ctx.fillText(day.isArrivalDay ? '🛬 Arrival' : '🛫 Departure', cardX + cardWidth - 88, cardY + 25);
            }

            // City Banner
            ctx.fillStyle = '#1E1B4B';
            ctx.fillRect(cardX + 1, cardY + 42, cardWidth - 2, 28);
            ctx.fillStyle = '#C4B5FD';
            ctx.font = `bold 12px ${fontFamily}`;
            ctx.fillText(
              truncateCanvasText(ctx, `📍 ${day.city}${day.isTransitionDay ? ' (Transit Day)' : ''}`, cardWidth - 26),
              cardX + 12,
              cardY + 60
            );

            let itemY = cardY + 82;

            // 0. Operating Daily Plan (Route Segment + Program Content)
            if (hasDailyPlan && day.dailyPlan) {
              const planH = 30 + planLines.length * 18 + (hasOvernight ? 20 : 0) + 10;
              ctx.fillStyle = '#17203B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, planH, 8);
              ctx.fill();
              ctx.strokeStyle = '#4338CA';
              ctx.lineWidth = 1;
              ctx.stroke();

              ctx.fillStyle = '#A5B4FC';
              ctx.font = `bold 12px ${fontFamily}`;
              ctx.fillText(
                truncateCanvasText(ctx, `🗺️ ${day.dailyPlan.routeSegment || day.city}`, blockInnerW),
                cardX + 10 + blockPadX,
                itemY + 20
              );

              ctx.fillStyle = '#E2E8F0';
              ctx.font = `12px ${fontFamily}`;
              planLines.forEach((ln, li) => {
                ctx.fillText(ln, cardX + 10 + blockPadX, itemY + 40 + li * 18);
              });

              if (hasOvernight && day.dailyPlan.overnightCity) {
                const ovY = itemY + 40 + planLines.length * 18 + 2;
                ctx.fillStyle = '#818CF8';
                ctx.font = `bold 11px ${fontFamily}`;
                ctx.fillText(`🌙 Overnight: ${day.dailyPlan.overnightCity}`, cardX + 10 + blockPadX, ovY);
              }
              itemY += planH + 8;
            }

            // 1. Flights
            day.flights.forEach((f) => {
              ctx.fillStyle = '#1E293B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 52, 7);
              ctx.fill();
              ctx.fillStyle = '#38BDF8';
              ctx.font = `bold 11px ${fontFamily}`;
              ctx.fillText(`✈️ ${f.type.toUpperCase()} FLIGHT • ${f.airport}`, cardX + 10 + blockPadX, itemY + 19);
              ctx.fillStyle = '#FFFFFF';
              ctx.font = `bold 13px ${fontFamily}`;
              ctx.fillText(f.flightNo, cardX + 10 + blockPadX, itemY + 39);
              if (f.hour) {
                ctx.textAlign = 'right';
                ctx.fillStyle = '#CBD5E1';
                ctx.font = `11px ${fontFamily}`;
                ctx.fillText(`⏰ ${f.hour}`, cardX + cardWidth - 22, itemY + 39);
                ctx.textAlign = 'left';
              }
              itemY += 52 + 8;
            });

            // 2. Hotels
            day.hotels.forEach((h) => {
              const hasRooms = Boolean(h.rooms && h.rooms.length > 0);
              const hBox = hasRooms ? 70 : 54;
              ctx.fillStyle = '#1E293B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, hBox, 7);
              ctx.fill();
              ctx.fillStyle = h.status === 'Check-in' ? '#34D399' : h.status === 'Check-out' ? '#FB7185' : '#C084FC';
              ctx.font = `bold 11px ${fontFamily}`;
              ctx.fillText(`🏨 ${h.status.toUpperCase()} • ${h.city}${h.nights ? ` (${h.nights} Nights)` : ''}`, cardX + 10 + blockPadX, itemY + 19);
              ctx.fillStyle = '#F8FAFC';
              ctx.font = `bold 12px ${fontFamily}`;
              ctx.fillText(truncateCanvasText(ctx, h.hotelName, blockInnerW), cardX + 10 + blockPadX, itemY + 38);
              if (hasRooms && h.rooms) {
                const roomStr = h.rooms.map((rm: any) => (typeof rm === 'string' ? rm : `${rm.count}x ${rm.type}`)).join(', ');
                ctx.fillStyle = '#94A3B8';
                ctx.font = `10.5px ${fontFamily}`;
                ctx.fillText(truncateCanvasText(ctx, `Rooms: ${roomStr}`, blockInnerW), cardX + 10 + blockPadX, itemY + 57);
              }
              itemY += hBox + 8;
            });

            // 3. Excursions
            day.excursions.forEach((e) => {
              ctx.fillStyle = '#1E293B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 56, 7);
              ctx.fill();
              const isNight = e.timeOfDay === 'Night';
              ctx.fillStyle = isNight ? '#C084FC' : '#FBBF24';
              ctx.font = `bold 11px ${fontFamily}`;
              ctx.fillText(`${isNight ? '🌙 NIGHT TOUR' : '☀️ DAY TOUR'} • ${e.city}`, cardX + 10 + blockPadX, itemY + 19);
              ctx.fillStyle = '#FFFFFF';
              ctx.font = `bold 12.5px ${fontFamily}`;
              ctx.fillText(truncateCanvasText(ctx, e.name, e.guideName ? blockInnerW - 150 : blockInnerW), cardX + 10 + blockPadX, itemY + 40);
              if (e.guideName) {
                ctx.textAlign = 'right';
                ctx.fillStyle = '#94A3B8';
                ctx.font = `11px ${fontFamily}`;
                ctx.fillText(truncateCanvasText(ctx, `👤 Guide: ${e.guideName}`, 160), cardX + cardWidth - 22, itemY + 40);
                ctx.textAlign = 'left';
              }
              itemY += 56 + 8;
            });

            // 4. Transfers
            transferLines.forEach((tl) => {
              const tBox = 16 + tl.length * 16;
              ctx.fillStyle = '#1E293B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, tBox, 7);
              ctx.fill();
              ctx.fillStyle = '#38BDF8';
              ctx.font = `11px ${fontFamily}`;
              tl.forEach((ln, li) => {
                ctx.fillText(ln, cardX + 10 + blockPadX, itemY + 19 + li * 16);
              });
              itemY += tBox + 8;
            });

            // 5. Empty day fallback
            if (isEmpty) {
              ctx.fillStyle = '#1E293B';
              ctx.beginPath();
              ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 46, 7);
              ctx.fill();
              ctx.fillStyle = '#94A3B8';
              ctx.font = `italic 12px ${fontFamily}`;
              ctx.fillText(`Leisure Day in ${day.city}`, cardX + 10 + blockPadX, itemY + 28);
            }
          });

          currentRowY += rowH + cardGap;
        }
      } else {
        // ──── SCHEDULE TABLE RENDER ────
        const colWidths = [150, 410, 240, 260, 260];
        const headers = ['DAY / DATE', 'CITY & DAILY PROGRAM', 'FLIGHTS & TRANSFERS', 'HOTEL STAY & ROOMS', 'EXCURSIONS & GUIDE'];
        let ty = contentStartY;

        ctx.fillStyle = '#1E293B';
        ctx.beginPath();
        ctx.roundRect(sidePad, ty, innerWidth, 38, [8, 8, 0, 0]);
        ctx.fill();
        let tx = sidePad;
        headers.forEach((hd, i) => {
          ctx.fillStyle = '#94A3B8';
          ctx.font = `bold 10.5px ${fontFamily}`;
          ctx.fillText(hd, tx + 10, ty + 23);
          tx += colWidths[i];
        });
        ty += 38;

        measuredRows.forEach((mr, rIdx) => {
          ctx.fillStyle = rIdx % 2 === 0 ? '#111827' : '#0F172A';
          ctx.fillRect(sidePad, ty, innerWidth, mr.height);
          ctx.strokeStyle = '#334155';
          ctx.lineWidth = 1;
          ctx.strokeRect(sidePad, ty, innerWidth, mr.height);

          const badgeCol = mr.day.isArrivalDay ? '#059669' : mr.day.isDepartureDay ? '#E11D48' : '#4F46E5';
          ctx.fillStyle = badgeCol;
          ctx.beginPath();
          ctx.roundRect(sidePad + 10, ty + 10, 52, 20, 4);
          ctx.fill();
          ctx.fillStyle = '#FFFFFF';
          ctx.font = `bold 10px ${fontFamily}`;
          ctx.fillText(`Day ${mr.day.dayIndex}`, sidePad + 17, ty + 24);
          ctx.fillStyle = '#E2E8F0';
          ctx.font = `bold 11px ${fontFamily}`;
          ctx.fillText(mr.day.formattedDate, sidePad + 68, ty + 24);
          ctx.fillStyle = '#94A3B8';
          ctx.font = `10px ${fontFamily}`;
          ctx.fillText(mr.day.dayOfWeek, sidePad + 10, ty + 43);

          let cx = sidePad + colWidths[0];
          mr.routeLines.forEach((ln, i) => {
            ctx.fillStyle = i === 0 ? '#C4B5FD' : '#E2E8F0';
            ctx.font = i === 0 ? `bold 11px ${fontFamily}` : `11px ${fontFamily}`;
            ctx.fillText(ln, cx + 10, ty + 22 + i * 17);
          });

          cx += colWidths[1];
          ctx.fillStyle = '#7DD3FC';
          ctx.font = `11px ${fontFamily}`;
          mr.flightLines.forEach((ln, i) => ctx.fillText(ln, cx + 10, ty + 22 + i * 17));

          cx += colWidths[2];
          ctx.fillStyle = '#F8FAFC';
          ctx.font = `11px ${fontFamily}`;
          mr.hotelLines.forEach((ln, i) => ctx.fillText(ln, cx + 10, ty + 22 + i * 17));

          cx += colWidths[3];
          ctx.fillStyle = '#FCD34D';
          ctx.font = `11px ${fontFamily}`;
          mr.excursionLines.forEach((ln, i) => ctx.fillText(ln, cx + 10, ty + 22 + i * 17));

          ty += mr.height;
        });
      }

      // ──── FOOTER ────
      const footerY = baseHeight - footerHeight;
      ctx.fillStyle = '#0F172A';
      ctx.fillRect(0, footerY, baseWidth, footerHeight);

      ctx.fillStyle = '#94A3B8';
      ctx.font = `11px ${fontFamily}`;
      ctx.fillText(footerLeftText, sidePad, footerY + 35);

      ctx.textAlign = 'right';
      ctx.fillStyle = '#60A5FA';
      ctx.font = `bold 11px ${fontFamily}`;
      ctx.fillText('OFFICIAL OPERATING TOUR PLAN • CONFIDENTIAL', baseWidth - sidePad, footerY + 35);
      ctx.textAlign = 'left';

      // Trigger automatic PNG download
      canvas.toBlob((blob) => {
        if (!blob) {
          setIsGeneratingImage(false);
          return;
        }
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `${tour.tourCode}_Client_Tour_Plan.png`;
        document.body.appendChild(a);
        a.click();
        setTimeout(() => {
          if (a.parentNode) a.parentNode.removeChild(a);
          URL.revokeObjectURL(url);
        }, 2000);
        setIsGeneratingImage(false);
        setImageDownloaded(true);
      }, 'image/png');
    } catch (err) {
      console.error('Failed to generate high-res image', err);
      setIsGeneratingImage(false);
    }
  };

  return (
    <div
      data-testid="tour-plan-export-modal"
      className="fixed inset-0 z-50 flex items-center justify-center p-3 sm:p-5 bg-black/80 backdrop-blur-sm animate-in fade-in duration-200 print:static print:inset-auto print:bg-white print:p-0 print:block"
    >
      <div className="bg-slate-900 border border-slate-700/80 rounded-2xl w-full max-w-5xl h-[92vh] flex flex-col shadow-2xl overflow-hidden text-slate-100 print:h-auto print:max-w-none print:border-0 print:shadow-none print:overflow-visible print:bg-white print:text-slate-900">

        {/* ──── TOP ACTION MODAL BAR ──── */}
        <div className="print:hidden px-6 py-4 border-b border-slate-800 bg-slate-950/70 flex items-center justify-between gap-4 shrink-0">
          <div>
            <h2 className="text-base font-bold text-white flex items-center gap-2">
              <Sparkles className="w-4 h-4 text-cyan-400" />
              <span>Extract Client Tour Plan &amp; Itinerary</span>
            </h2>
            <p className="text-xs text-slate-400 mt-0.5">
              Tour <span className="font-bold text-white">{tour.tourCode}</span> • {tour.destination} ({totalDays} Operating Days)
            </p>
          </div>

          <div className="flex items-center gap-2.5">
            {/* View Mode Toggle */}
            <div className="flex items-center bg-slate-800 p-0.5 rounded-lg border border-slate-700 text-xs">
              <button
                type="button"
                data-testid="export-mode-cards"
                onClick={() => setViewMode('cards')}
                className={`px-3 py-1 rounded-md font-semibold transition-all cursor-pointer ${
                  viewMode === 'cards' ? 'bg-blue-600 text-white shadow-xs' : 'text-slate-400 hover:text-white'
                }`}
              >
                Itinerary Cards
              </button>
              <button
                type="button"
                data-testid="export-mode-table"
                onClick={() => setViewMode('table')}
                className={`px-3 py-1 rounded-md font-semibold transition-all cursor-pointer ${
                  viewMode === 'table' ? 'bg-blue-600 text-white shadow-xs' : 'text-slate-400 hover:text-white'
                }`}
              >
                Schedule Table
              </button>
            </div>

            {/* Export as PDF */}
            <button
              type="button"
              data-testid="export-pdf-btn"
              onClick={handleExportPdf}
              className="px-3.5 py-1.5 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded-lg text-xs font-bold border border-slate-600 transition-all flex items-center gap-1.5 cursor-pointer shadow-xs"
            >
              <Printer className="w-3.5 h-3.5 text-cyan-400" />
              <span>Export as PDF</span>
            </button>

            {/* Export as High-Res Image (PNG) */}
            <button
              type="button"
              data-testid="export-png-btn"
              onClick={handleExportImage}
              disabled={isGeneratingImage}
              className="px-4 py-1.5 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white rounded-lg text-xs font-bold transition-all flex items-center gap-1.5 cursor-pointer shadow-md disabled:opacity-50"
            >
              <Download className="w-3.5 h-3.5" />
              <span>{isGeneratingImage ? 'Generating 2800px Image...' : 'Export as High-Res Image (PNG)'}</span>
            </button>

            <button
              type="button"
              onClick={onClose}
              className="p-1.5 text-slate-400 hover:text-white hover:bg-slate-800 rounded-lg transition-colors ml-1 cursor-pointer"
            >
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* ──── CUSTOMIZATION INPUTS ──── */}
        <div className="print:hidden px-6 py-3 bg-slate-900 border-b border-slate-800 grid grid-cols-1 md:grid-cols-2 gap-3 shrink-0 text-xs">
          <div>
            <label className="block text-[11px] font-bold text-slate-400 uppercase tracking-wider mb-1">
              Client / Group Display Title
            </label>
            <input
              type="text"
              value={clientTitle}
              onChange={(e) => setClientTitle(e.target.value)}
              placeholder="e.g. VIP Group Budapest - Vienna - Prague"
              className="w-full bg-slate-950 border border-slate-700 rounded-lg px-3 py-1.5 text-white placeholder-slate-500 focus:outline-none focus:ring-1 focus:ring-blue-500"
            />
          </div>
          <div>
            <label className="block text-[11px] font-bold text-slate-400 uppercase tracking-wider mb-1">
              Custom Document Note / Instructions
            </label>
            <input
              type="text"
              value={documentNote}
              onChange={(e) => setDocumentNote(e.target.value)}
              placeholder="e.g. Meeting point at Airport Terminal 2..."
              className="w-full bg-slate-950 border border-slate-700 rounded-lg px-3 py-1.5 text-white placeholder-slate-500 focus:outline-none focus:ring-1 focus:ring-blue-500"
            />
          </div>
        </div>

        {imageDownloaded && (
          <div className="print:hidden mx-6 mt-3 px-3 py-2 bg-emerald-950/80 border border-emerald-700/80 rounded-lg text-xs text-emerald-300 flex items-center justify-between">
            <span className="flex items-center gap-1.5 font-semibold" data-testid="export-png-success">
              <Check className="w-4 h-4 text-emerald-400" />
              High-Resolution Client Tour Plan Image (2800px) downloaded successfully!
            </span>
            <button type="button" onClick={() => setImageDownloaded(false)} className="text-emerald-400 hover:underline text-[11px] cursor-pointer">Dismiss</button>
          </div>
        )}

        {/* ──── PRINTABLE / PREVIEW ITINERARY CONTAINER ──── */}
        <div className="flex-1 overflow-y-auto p-6 space-y-6 print:overflow-visible print:p-0" id="printable-tour-itinerary">

          {/* Executive Document Header */}
          <div className="bg-slate-950 border border-slate-800 rounded-xl p-5 shadow-lg flex flex-col md:flex-row md:items-center justify-between gap-4">
            <div>
              <div className="flex items-center gap-2">
                <span className="text-xl font-black text-white tracking-tight">{brandName}</span>
                <span className="text-[10px] font-bold px-2 py-0.5 rounded bg-blue-900/60 text-blue-300 border border-blue-700/60 uppercase">
                  {brandBadge}
                </span>
              </div>
              <h1 className="text-lg font-bold text-cyan-400 mt-1">{clientTitle}</h1>
              <p className="text-xs text-slate-400 mt-0.5">{documentNote}</p>
            </div>

            <div className="flex items-center gap-2.5 flex-wrap shrink-0">
              <div className="bg-slate-900 border border-slate-800 px-3 py-1.5 rounded-lg text-center min-w-[90px]">
                <p className="text-[10px] text-slate-400 font-bold uppercase">Duration</p>
                <p className="text-xs font-bold text-white">{totalDays} Days / {totalNights} Nights</p>
              </div>
              <div className="bg-slate-900 border border-slate-800 px-3 py-1.5 rounded-lg text-center min-w-[90px]">
                <p className="text-[10px] text-slate-400 font-bold uppercase">Travelers</p>
                <p className="text-xs font-bold text-white">{tour.pax} Guests</p>
              </div>
              <div className="bg-slate-900 border border-slate-800 px-3 py-1.5 rounded-lg text-center min-w-[90px]">
                <p className="text-[10px] text-slate-400 font-bold uppercase">Dates</p>
                <p className="text-xs font-bold text-white">{formatDate(tour.arrivalDate)} → {formatDate(tour.endDate)}</p>
              </div>
            </div>
          </div>

          {/* ──── VIEW MODE: CARDS ──── */}
          {viewMode === 'cards' && (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
              {daysWithData.map((day) => (
                <div
                  key={day.dayIndex}
                  className={`bg-slate-950 rounded-xl border flex flex-col overflow-hidden shadow-sm ${
                    day.isArrivalDay
                      ? 'border-emerald-500/70'
                      : day.isDepartureDay
                      ? 'border-rose-500/70'
                      : 'border-slate-800'
                  }`}
                >
                  {/* Day Header */}
                  <div className="px-3.5 py-2.5 bg-slate-900 border-b border-slate-800 flex items-center justify-between">
                    <div className="flex items-center gap-2">
                      <span className={`px-2 py-0.5 rounded text-xs font-black ${
                        day.isArrivalDay ? 'bg-emerald-600 text-white' : day.isDepartureDay ? 'bg-rose-600 text-white' : 'bg-indigo-600 text-white'
                      }`}>
                        Day {day.dayIndex}
                      </span>
                      <span className="text-xs font-bold text-white">
                        {day.dayOfWeek}, {day.formattedDate}
                      </span>
                    </div>

                    {day.isArrivalDay && (
                      <span className="text-[10px] font-bold px-1.5 py-0.5 bg-emerald-950 text-emerald-300 border border-emerald-700/60 rounded">
                        Arrival
                      </span>
                    )}
                    {day.isDepartureDay && (
                      <span className="text-[10px] font-bold px-1.5 py-0.5 bg-rose-950 text-rose-300 border border-rose-700/60 rounded">
                        Departure
                      </span>
                    )}
                  </div>

                  {/* City Strip */}
                  <div className="px-3.5 py-1.5 bg-purple-950/40 border-b border-purple-900/40 flex items-center justify-between text-xs">
                    <div className="flex items-center gap-1.5 font-bold text-purple-300">
                      <MapPin className="w-3.5 h-3.5 text-purple-400" />
                      <span>{day.city}</span>
                    </div>
                    {day.isTransitionDay && (
                      <span className="text-[9px] font-bold bg-purple-900/60 text-purple-200 px-1.5 py-0.5 rounded">
                        Transit Day
                      </span>
                    )}
                  </div>

                  {/* Day Content */}
                  <div className="p-3 space-y-2.5 flex-1 text-xs">
                    {day.dailyPlan && (
                      <div className="p-2.5 rounded-lg bg-indigo-950/50 border border-indigo-700/60 space-y-1">
                        <div className="text-[11px] font-bold text-indigo-300">
                          🗺️ {day.dailyPlan.routeSegment || day.city}
                        </div>
                        <div className="text-[11px] text-slate-200 leading-relaxed">
                          {day.dailyPlan.programContent}
                        </div>
                      </div>
                    )}
                    {/* Flights */}
                    {day.flights.map((f, idx) => (
                      <div key={idx} className="p-2.5 rounded-lg bg-blue-950/40 border border-blue-900/60 space-y-1">
                        <div className="flex items-center justify-between text-[11px] text-blue-300 font-bold">
                          <span>{f.type.toUpperCase()} FLIGHT</span>
                          {f.hour && <span>⏰ {f.hour}</span>}
                        </div>
                        <div className="text-sm font-bold text-white">{f.flightNo}</div>
                        <div className="text-[10px] text-slate-400">{f.airport}</div>
                      </div>
                    ))}

                    {/* Hotels */}
                    {day.hotels.map((h, idx) => (
                      <div key={idx} className="p-2.5 rounded-lg bg-slate-900 border border-slate-800 space-y-1.5">
                        <div className="flex items-center justify-between">
                          <span className="text-[10px] font-bold text-slate-400 flex items-center gap-1">
                            <Building2 className="w-3 h-3 text-cyan-400" />
                            {h.city} {h.nights ? `(${h.nights} Nights)` : ''}
                          </span>
                          <span className={`text-[10px] font-bold px-1.5 py-0.5 rounded ${
                            h.status === 'Check-in' ? 'bg-emerald-950 text-emerald-300 border border-emerald-800' :
                            h.status === 'Check-out' ? 'bg-rose-950 text-rose-300 border border-rose-800' :
                            'bg-indigo-950 text-indigo-300 border border-indigo-800'
                          }`}>
                            {h.status}
                          </span>
                        </div>
                        <div className="text-xs font-bold text-white">{h.hotelName}</div>
                        {h.rooms && h.rooms.length > 0 && (
                          <div className="flex flex-wrap gap-1 pt-1">
                            {h.rooms.map((r: any, rIdx: number) => (
                              <span key={rIdx} className="px-1.5 py-0.5 bg-slate-800 rounded text-[10px] font-medium text-slate-300">
                                {typeof r === 'string' ? r : `${r.count}x ${r.type}`}
                              </span>
                            ))}
                          </div>
                        )}
                      </div>
                    ))}

                    {/* Excursions */}
                    {day.excursions.map((e, idx) => (
                      <div key={idx} className="p-2.5 rounded-lg bg-amber-950/20 border border-amber-900/40 space-y-1">
                        <div className="flex items-center justify-between text-[10px] font-bold">
                          <span className={e.timeOfDay === 'Night' ? 'text-purple-300 flex items-center gap-1' : 'text-amber-300 flex items-center gap-1'}>
                            {e.timeOfDay === 'Night' ? <Moon className="w-3 h-3" /> : <Sun className="w-3 h-3" />}
                            {e.timeOfDay.toUpperCase()} TOUR
                          </span>
                          {e.hour && <span className="text-slate-400">⏰ {e.hour}</span>}
                        </div>
                        <div className="text-xs font-bold text-white">{e.name}</div>
                        {e.guideName && (
                          <div className="text-[10px] text-slate-400 flex items-center gap-1">
                            <User className="w-3 h-3 text-slate-500" />
                            Guide: {e.guideName}
                          </div>
                        )}
                      </div>
                    ))}

                    {/* Transfers */}
                    {day.transfers.map((t, idx) => (
                      <div key={idx} className="p-2 rounded-lg bg-slate-900/60 border border-slate-800 text-[11px] text-slate-300 flex items-center gap-1.5">
                        <Car className="w-3.5 h-3.5 text-cyan-400 shrink-0" />
                        <span>{t.description}{t.driver ? ` • Driver: ${t.driver}` : ''}</span>
                      </div>
                    ))}
                  </div>
                </div>
              ))}
            </div>
          )}

          {/* ──── VIEW MODE: SCHEDULE TABLE ──── */}
          {viewMode === 'table' && (
            <div className="bg-slate-950 rounded-xl border border-slate-800 overflow-hidden shadow-sm">
              <table className="w-full text-left text-xs">
                <thead className="bg-slate-900 border-b border-slate-800 text-slate-400 font-bold uppercase text-[10px]">
                  <tr>
                    <th className="px-4 py-3">Day / Date</th>
                    <th className="px-4 py-3">City &amp; Route</th>
                    <th className="px-4 py-3">Flights &amp; Transportation</th>
                    <th className="px-4 py-3">Hotel Stay &amp; Rooms</th>
                    <th className="px-4 py-3">Scheduled Excursions &amp; Guide</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800 text-slate-200">
                  {daysWithData.map((d) => (
                    <tr key={d.dayIndex} className="hover:bg-slate-900/50">
                      <td className="px-4 py-3 align-top whitespace-nowrap font-bold">
                        <div className="flex items-center gap-1.5">
                          <span className={`px-1.5 py-0.5 rounded text-[10px] ${
                            d.isArrivalDay ? 'bg-emerald-600 text-white' : d.isDepartureDay ? 'bg-rose-600 text-white' : 'bg-indigo-600 text-white'
                          }`}>
                            Day {d.dayIndex}
                          </span>
                          <span>{d.formattedDate}</span>
                        </div>
                        <div className="text-[10px] text-slate-400 mt-0.5">{d.dayOfWeek}</div>
                      </td>

                      <td className="px-4 py-3 align-top font-semibold text-purple-300">
                        <div>{d.city}</div>
                        {d.dailyPlan && (
                          <div className="text-[10px] font-normal text-slate-300 mt-1">
                            <span className="font-bold text-indigo-300">{d.dailyPlan.routeSegment}:</span> {d.dailyPlan.programContent}
                          </div>
                        )}
                      </td>

                      <td className="px-4 py-3 align-top space-y-1">
                        {d.flights.map((f, i) => (
                          <div key={i} className="text-cyan-400 font-bold">
                            ✈️ {f.flightNo} ({f.airport}) {f.hour ? `• ${f.hour}` : ''}
                          </div>
                        ))}
                        {d.transfers.map((t, i) => (
                          <div key={i} className="text-slate-400 text-[11px]">
                            🚌 {t.description}
                          </div>
                        ))}
                      </td>

                      <td className="px-4 py-3 align-top space-y-1">
                        {d.hotels.map((h, i) => (
                          <div key={i}>
                            <div className="font-bold text-white flex items-center gap-1.5">
                              <span>🏨 {h.hotelName}</span>
                              <span className="text-[9px] px-1 rounded bg-slate-800 text-slate-300">
                                {h.status}
                              </span>
                            </div>
                            {h.rooms && (
                              <div className="text-[10px] text-slate-400">
                                {h.rooms.map((r: any) => typeof r === 'string' ? r : `${r.count}x ${r.type}`).join(', ')}
                              </div>
                            )}
                          </div>
                        ))}
                      </td>

                      <td className="px-4 py-3 align-top space-y-1">
                        {d.excursions.map((e, i) => (
                          <div key={i} className="flex items-center gap-1.5">
                            <span className={e.timeOfDay === 'Night' ? 'text-purple-400' : 'text-amber-400'}>
                              {e.timeOfDay === 'Night' ? '🌙' : '☀️'} {e.name}
                            </span>
                            {e.guideName && <span className="text-slate-500 text-[10px]">(Guide: {e.guideName})</span>}
                          </div>
                        ))}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {/* Footer Note */}
          <div className="p-3 bg-slate-950 border border-slate-800 rounded-lg text-[11px] text-slate-400 flex items-center justify-between">
            <span>{footerLeftText}</span>
            <span className="text-cyan-400 font-bold">CONFIDENTIAL CLIENT OPERATING PLAN</span>
          </div>
        </div>

      </div>
    </div>
  );
}
