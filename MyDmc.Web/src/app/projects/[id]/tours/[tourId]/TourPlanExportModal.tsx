"use client";

import React, { useState, useRef } from 'react';
import { 
  X, Download, Printer, Share2, Check, Sparkles, MapPin, 
  PlaneLanding, PlaneTakeoff, Hotel, Calendar, Users, Clock, 
  Sun, Moon, Car, User, Info, Building2
} from 'lucide-react';
import { formatDate } from '@/lib/utils';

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

export default function TourPlanExportModal({
  isOpen,
  onClose,
  tour,
  daysWithData,
  projectName
}: TourPlanExportModalProps) {
  const [clientTitle, setClientTitle] = useState(`${tour.tourCode} — ${tour.destination || 'Central Europe Tour'}`);
  const [documentNote, setDocumentNote] = useState('Official operating schedule including flights, hotel roomings, and sightseeing activities.');
  const [viewMode, setViewMode] = useState<'cards' | 'table'>('cards');
  const [isGeneratingImage, setIsGeneratingImage] = useState(false);
  const [imageDownloaded, setImageDownloaded] = useState(false);

  const totalDays = daysWithData.length;
  const totalNights = Math.max(1, totalDays - 1);
  const totalExcursions = daysWithData.reduce((acc, d) => acc + d.excursions.length, 0);

  if (!isOpen) return null;

  // ──── VECTOR PDF EXPORT ────
  const handleExportPdf = () => {
    window.print();
  };

  // ──── HIGH-RES PNG IMAGE EXPORT (2400px Canvas) ────
  const handleExportImage = async () => {
    setIsGeneratingImage(true);
    setImageDownloaded(false);

    try {
      const canvas = document.createElement('canvas');
      const ctx = canvas.getContext('2d');
      if (!ctx) return;

      const scale = 2; // High-DPI 2x
      const baseWidth = 1400;
      
      // Calculate dynamic height based on number of days and view
      const cardsPerRow = 2;
      const rowCount = Math.ceil(daysWithData.length / cardsPerRow);
      const estCardHeight = 420;
      const baseHeight = 360 + (rowCount * estCardHeight) + 120;

      canvas.width = baseWidth * scale;
      canvas.height = baseHeight * scale;
      ctx.scale(scale, scale);

      // Background
      ctx.fillStyle = '#0B0F19'; // Luxury dark navy
      ctx.fillRect(0, 0, baseWidth, baseHeight);

      // ──── HEADER ────
      ctx.fillStyle = '#0F172A';
      ctx.fillRect(0, 0, baseWidth, 140);
      ctx.fillStyle = '#2563EB'; // Royal blue accent line
      ctx.fillRect(0, 137, baseWidth, 3);

      // Logo & Brand
      ctx.fillStyle = '#FFFFFF';
      ctx.font = 'bold 30px system-ui, -apple-system, sans-serif';
      ctx.fillText('UNO DMC', 40, 50);

      ctx.fillStyle = '#94A3B8';
      ctx.font = '12px system-ui, -apple-system, sans-serif';
      ctx.fillText('DESTINATION MANAGEMENT COMPANY • PRAGUE • VIENNA • BUDAPEST', 40, 72);

      // Tour Title
      ctx.fillStyle = '#60A5FA';
      ctx.font = 'bold 22px system-ui, -apple-system, sans-serif';
      ctx.fillText(clientTitle, 40, 110);

      // Header Meta (Right)
      ctx.textAlign = 'right';
      ctx.fillStyle = '#FFFFFF';
      ctx.font = 'bold 13px system-ui, -apple-system, sans-serif';
      ctx.fillText(`TOUR CODE: ${tour.tourCode}`, baseWidth - 40, 45);
      ctx.fillStyle = '#94A3B8';
      ctx.font = '12px system-ui, -apple-system, sans-serif';
      ctx.fillText(`${formatDate(tour.arrivalDate)} → ${formatDate(tour.endDate)} (${totalDays} Days / ${totalNights} Nights)`, baseWidth - 40, 68);
      ctx.fillText(`TOTAL PAX: ${tour.pax} Guests (${tour.adults || tour.pax} Adults, ${tour.children || 0} Children)`, baseWidth - 40, 90);
      ctx.fillText(`STATUS: ${(tour.tourStatus?.name || 'Confirmed').toUpperCase()}`, baseWidth - 40, 112);
      ctx.textAlign = 'left';

      // ──── KPI PILLS STRIP ────
      const pillY = 160;
      const kpis = [
        { label: 'OPERATING DURATION', val: `${totalDays} Days / ${totalNights} Nights`, col: '#2563EB' },
        { label: 'DESTINATION ROUTE', val: tour.destination || 'Central Europe', col: '#7C3AED' },
        { label: 'TOTAL SERVICES', val: `${totalExcursions} Excursions Scheduled`, col: '#059669' },
        { label: 'DOCUMENT NOTE', val: documentNote.length > 35 ? documentNote.substring(0, 32) + '...' : documentNote, col: '#D97706' },
      ];
      const pillWidth = (baseWidth - 80 - 45) / 4;
      kpis.forEach((kpi, idx) => {
        const px = 40 + idx * (pillWidth + 15);
        ctx.fillStyle = '#1E293B';
        ctx.beginPath();
        ctx.roundRect(px, pillY, pillWidth, 54, 8);
        ctx.fill();

        ctx.fillStyle = kpi.col;
        ctx.fillRect(px, pillY, 4, 54);

        ctx.fillStyle = '#94A3B8';
        ctx.font = 'bold 10px system-ui, -apple-system, sans-serif';
        ctx.fillText(kpi.label, px + 14, pillY + 20);

        ctx.fillStyle = '#F8FAFC';
        ctx.font = 'bold 13px system-ui, -apple-system, sans-serif';
        ctx.fillText(kpi.val, px + 14, pillY + 42);
      });

      // ──── DAY CARDS GRID ────
      const gridStartY = 240;
      const cardWidth = (baseWidth - 80 - 20) / cardsPerRow;

      daysWithData.forEach((day, index) => {
        const col = index % cardsPerRow;
        const row = Math.floor(index / cardsPerRow);
        const cardX = 40 + col * (cardWidth + 20);
        const cardY = gridStartY + row * estCardHeight;
        const cardH = estCardHeight - 20;

        // Card Container
        ctx.fillStyle = '#111827';
        ctx.beginPath();
        ctx.roundRect(cardX, cardY, cardWidth, cardH, 12);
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
        ctx.roundRect(cardX + 10, cardY + 8, 64, 26, 6);
        ctx.fill();

        ctx.fillStyle = '#FFFFFF';
        ctx.font = 'bold 12px system-ui, -apple-system, sans-serif';
        ctx.fillText(`Day ${day.dayIndex}`, cardX + 18, cardY + 25);

        // Date
        ctx.fillStyle = '#F3F4F6';
        ctx.font = 'bold 13px system-ui, -apple-system, sans-serif';
        ctx.fillText(`${day.dayOfWeek}, ${day.formattedDate}`, cardX + 85, cardY + 25);

        // Arrival / Departure Badge
        if (day.isArrivalDay || day.isDepartureDay) {
          ctx.fillStyle = day.isArrivalDay ? '#065F46' : '#9F1239';
          ctx.beginPath();
          ctx.roundRect(cardX + cardWidth - 95, cardY + 9, 85, 24, 6);
          ctx.fill();

          ctx.fillStyle = '#FFFFFF';
          ctx.font = 'bold 11px system-ui, -apple-system, sans-serif';
          ctx.fillText(day.isArrivalDay ? '🛬 Arrival' : '🛫 Departure', cardX + cardWidth - 85, cardY + 25);
        }

        // City Banner
        ctx.fillStyle = '#1E1B4B'; // Deep violet
        ctx.fillRect(cardX, cardY + 42, cardWidth, 28);
        ctx.fillStyle = '#A78BFA';
        ctx.font = 'bold 12px system-ui, -apple-system, sans-serif';
        ctx.fillText(`📍 ${day.city}${day.isTransitionDay ? ' (Transit Day)' : ''}`, cardX + 12, cardY + 61);

        // Content Area inside Card
        let itemY = cardY + 80;

        // 1. Flights
        day.flights.forEach(f => {
          ctx.fillStyle = '#1E293B';
          ctx.beginPath();
          ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 48, 6);
          ctx.fill();

          ctx.fillStyle = '#38BDF8';
          ctx.font = 'bold 11px system-ui, -apple-system, sans-serif';
          ctx.fillText(`✈️ ${f.type.toUpperCase()} FLIGHT • ${f.airport}`, cardX + 20, itemY + 18);

          ctx.fillStyle = '#FFFFFF';
          ctx.font = 'bold 14px system-ui, -apple-system, sans-serif';
          ctx.fillText(f.flightNo, cardX + 20, itemY + 38);

          if (f.hour) {
            ctx.fillStyle = '#94A3B8';
            ctx.font = '11px system-ui, -apple-system, sans-serif';
            ctx.fillText(`⏰ ${f.hour}`, cardX + cardWidth - 90, itemY + 38);
          }
          itemY += 56;
        });

        // 2. Hotels
        day.hotels.forEach(h => {
          ctx.fillStyle = '#1E293B';
          ctx.beginPath();
          ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 68, 6);
          ctx.fill();

          ctx.fillStyle = h.status === 'Check-in' ? '#34D399' : h.status === 'Check-out' ? '#FB7185' : '#C084FC';
          ctx.font = 'bold 11px system-ui, -apple-system, sans-serif';
          ctx.fillText(`🏨 ${h.status.toUpperCase()} • ${h.city}${h.nights ? ` (${h.nights} Nights)` : ''}`, cardX + 20, itemY + 18);

          ctx.fillStyle = '#F8FAFC';
          ctx.font = 'bold 12px system-ui, -apple-system, sans-serif';
          ctx.fillText(h.hotelName, cardX + 20, itemY + 36);

          // Rooming breakdown pills
          if (h.rooms && h.rooms.length > 0) {
            const roomStr = h.rooms.map((r: any) => typeof r === 'string' ? r : `${r.count}x ${r.type}`).join(', ');
            ctx.fillStyle = '#94A3B8';
            ctx.font = '10px system-ui, -apple-system, sans-serif';
            ctx.fillText(`Rooms: ${roomStr.length > 48 ? roomStr.substring(0, 45) + '...' : roomStr}`, cardX + 20, itemY + 54);
          }
          itemY += 76;
        });

        // 3. Excursions
        day.excursions.forEach(e => {
          ctx.fillStyle = '#1E293B';
          ctx.beginPath();
          ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 52, 6);
          ctx.fill();

          const isNight = e.timeOfDay === 'Night';
          ctx.fillStyle = isNight ? '#C084FC' : '#FBBF24';
          ctx.font = 'bold 11px system-ui, -apple-system, sans-serif';
          ctx.fillText(`${isNight ? '🌙 NIGHT TOUR' : '☀️ DAY TOUR'} • ${e.city}`, cardX + 20, itemY + 18);

          ctx.fillStyle = '#FFFFFF';
          ctx.font = 'bold 13px system-ui, -apple-system, sans-serif';
          ctx.fillText(e.name, cardX + 20, itemY + 38);

          if (e.guideName) {
            ctx.fillStyle = '#94A3B8';
            ctx.font = '11px system-ui, -apple-system, sans-serif';
            ctx.fillText(`👤 Guide: ${e.guideName}`, cardX + cardWidth - 160, itemY + 38);
          }
          itemY += 60;
        });

        // 4. Transfers
        day.transfers.forEach(t => {
          ctx.fillStyle = '#1E293B';
          ctx.beginPath();
          ctx.roundRect(cardX + 10, itemY, cardWidth - 20, 36, 6);
          ctx.fill();

          ctx.fillStyle = '#38BDF8';
          ctx.font = '11px system-ui, -apple-system, sans-serif';
          ctx.fillText(`🚌 ${t.description}${t.driver ? ` (Driver: ${t.driver})` : ''}`, cardX + 20, itemY + 23);
          itemY += 44;
        });
      });

      // ──── FOOTER ────
      const footerY = baseHeight - 60;
      ctx.fillStyle = '#0F172A';
      ctx.fillRect(0, footerY, baseWidth, 60);

      ctx.fillStyle = '#94A3B8';
      ctx.font = '11px system-ui, -apple-system, sans-serif';
      ctx.fillText('UNO DMC s.r.o. • Klimentská 1207/10, 110 00 Praha 1, Czech Republic • operations@uno-dmc.cz', 40, footerY + 35);

      ctx.textAlign = 'right';
      ctx.fillStyle = '#60A5FA';
      ctx.font = 'bold 11px system-ui, -apple-system, sans-serif';
      ctx.fillText('OFFICIAL OPERATING TOUR PLAN • CONFIDENTIAL', baseWidth - 40, footerY + 35);

      // Trigger automatic PNG download
      canvas.toBlob((blob) => {
        if (!blob) return;
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `${tour.tourCode}_Client_Tour_Plan.png`;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
        setIsGeneratingImage(false);
        setImageDownloaded(true);
      }, 'image/png');

    } catch (err) {
      console.error('Failed to generate high-res image', err);
      setIsGeneratingImage(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-3 sm:p-5 bg-black/80 backdrop-blur-sm animate-in fade-in duration-200">
      <div className="bg-slate-900 border border-slate-700/80 rounded-2xl w-full max-w-5xl h-[92vh] flex flex-col shadow-2xl overflow-hidden text-slate-100">
        
        {/* ──── TOP ACTION MODAL BAR ──── */}
        <div className="px-6 py-4 border-b border-slate-800 bg-slate-950/70 flex items-center justify-between gap-4 shrink-0">
          <div>
            <h2 className="text-base font-bold text-white flex items-center gap-2">
              <Sparkles className="w-4 h-4 text-cyan-400" />
              <span>Extract Client Tour Plan & Itinerary</span>
            </h2>
            <p className="text-xs text-slate-400 mt-0.5">
              Tour <span className="font-bold text-white">{tour.tourCode}</span> • {tour.destination} ({totalDays} Operating Days)
            </p>
          </div>

          <div className="flex items-center gap-2.5">
            {/* View Mode Toggle */}
            <div className="flex items-center bg-slate-800 p-0.5 rounded-lg border border-slate-700 text-xs">
              <button
                onClick={() => setViewMode('cards')}
                className={`px-3 py-1 rounded-md font-semibold transition-all ${
                  viewMode === 'cards' ? 'bg-blue-600 text-white shadow-xs' : 'text-slate-400 hover:text-white'
                }`}
              >
                Itinerary Cards
              </button>
              <button
                onClick={() => setViewMode('table')}
                className={`px-3 py-1 rounded-md font-semibold transition-all ${
                  viewMode === 'table' ? 'bg-blue-600 text-white shadow-xs' : 'text-slate-400 hover:text-white'
                }`}
              >
                Schedule Table
              </button>
            </div>

            {/* Export as PDF */}
            <button
              onClick={handleExportPdf}
              className="px-3.5 py-1.5 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded-lg text-xs font-bold border border-slate-600 transition-all flex items-center gap-1.5 cursor-pointer shadow-xs"
            >
              <Printer className="w-3.5 h-3.5 text-cyan-400" />
              <span>Export as PDF</span>
            </button>

            {/* Export as High-Res Image (PNG) */}
            <button
              onClick={handleExportImage}
              disabled={isGeneratingImage}
              className="px-4 py-1.5 bg-gradient-to-r from-blue-600 to-indigo-600 hover:from-blue-700 hover:to-indigo-700 text-white rounded-lg text-xs font-bold transition-all flex items-center gap-1.5 cursor-pointer shadow-md disabled:opacity-50"
            >
              <Download className="w-3.5 h-3.5" />
              <span>{isGeneratingImage ? 'Generating 2400px Image...' : 'Export as High-Res Image (PNG)'}</span>
            </button>

            <button
              onClick={onClose}
              className="p-1.5 text-slate-400 hover:text-white hover:bg-slate-800 rounded-lg transition-colors ml-1 cursor-pointer"
            >
              <X className="w-5 h-5" />
            </button>
          </div>
        </div>

        {/* ──── CUSTOMIZATION INPUTS ──── */}
        <div className="px-6 py-3 bg-slate-900 border-b border-slate-800 grid grid-cols-1 md:grid-cols-2 gap-3 shrink-0 text-xs">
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
          <div className="mx-6 mt-3 px-3 py-2 bg-emerald-950/80 border border-emerald-700/80 rounded-lg text-xs text-emerald-300 flex items-center justify-between">
            <span className="flex items-center gap-1.5 font-semibold">
              <Check className="w-4 h-4 text-emerald-400" />
              High-Resolution Client Tour Plan Image (2400px) downloaded successfully!
            </span>
            <button onClick={() => setImageDownloaded(false)} className="text-emerald-400 hover:underline text-[11px]">Dismiss</button>
          </div>
        )}

        {/* ──── PRINTABLE / PREVIEW ITINERARY CONTAINER ──── */}
        <div className="flex-1 overflow-y-auto p-6 space-y-6" id="printable-tour-itinerary">
          
          {/* Executive Document Header */}
          <div className="bg-slate-950 border border-slate-800 rounded-xl p-5 shadow-lg flex flex-col md:flex-row md:items-center justify-between gap-4">
            <div>
              <div className="flex items-center gap-2">
                <span className="text-xl font-black text-white tracking-tight">UNO DMC</span>
                <span className="text-[10px] font-bold px-2 py-0.5 rounded bg-blue-900/60 text-blue-300 border border-blue-700/60 uppercase">
                  Central Europe DMC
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

          {/* ──── VIEW MODE: CARDS (Matching Calendar UI) ──── */}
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
                    <th className="px-4 py-3">City & Route</th>
                    <th className="px-4 py-3">Flights & Transportation</th>
                    <th className="px-4 py-3">Hotel Stay & Rooms</th>
                    <th className="px-4 py-3">Scheduled Excursions & Guide</th>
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
            <span>UNO DMC s.r.o. • Klimentská 1207/10, Praha 1 • operations@uno-dmc.cz • Emergency 24/7 Hotline</span>
            <span className="text-cyan-400 font-bold">CONFIDENTIAL CLIENT OPERATING PLAN</span>
          </div>
        </div>

      </div>
    </div>
  );
}
