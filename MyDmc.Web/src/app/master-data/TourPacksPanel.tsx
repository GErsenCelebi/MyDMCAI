"use client"
import React, { useEffect, useState, useMemo } from 'react';
import { Package, Plus, Trash2, Edit2, Search, X, CheckCircle2, AlertCircle, Layers, DollarSign, ArrowRight, Percent, Calendar, Sparkles } from 'lucide-react';
import { getApiUrl } from '@/lib/apiConfig';
import NumericInput from '@/components/ui/NumericInput';

const API = getApiUrl();

interface PackageItem {
  id?: number;
  excursionId: number;
  excursionName?: string;
  defaultDayNumber?: number | null;
  displayOrder: number;
  revenueAllocationPercentage: number;
  supplierCost?: number;
}

interface ExcursionPackage {
  id: number;
  name: string;
  code: string;
  description?: string;
  salePrice: number;
  currency: string;
  destination?: string;
  isActive: boolean;
  itemCount: number;
  totalSupplierCost: number;
  marginAmount?: number;
  marginPercentage?: number;
  items: PackageItem[];
}

interface MasterExcursion {
  id: number;
  name: string;
  price: number;
  salePrice?: number;
  tourCode?: string;
}

export default function TourPacksPanel() {
  const [packages, setPackages] = useState<ExcursionPackage[]>([]);
  const [masterExcursions, setMasterExcursions] = useState<MasterExcursion[]>([]);
  const [loading, setLoading] = useState(true);
  const [searchQuery, setSearchQuery] = useState('');

  // Modal State
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [editingPackage, setEditingPackage] = useState<ExcursionPackage | null>(null);

  // Form State
  const [name, setName] = useState('');
  const [code, setCode] = useState('');
  const [destination, setDestination] = useState('Central Europe');
  const [salePrice, setSalePrice] = useState<number>(150);
  const [description, setDescription] = useState('');
  const [items, setItems] = useState<PackageItem[]>([]);
  const [selectedExcursionToAdd, setSelectedExcursionToAdd] = useState<number | ''>('');
  const [saving, setSaving] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');

  // Fetch Packages & Master Excursions
  const loadData = async () => {
    setLoading(true);
    try {
      const [pkgRes, excRes] = await Promise.all([
        fetch(`${API}/excursion-packages`),
        fetch(`${API}/Excursions`)
      ]);

      if (pkgRes.ok) {
        const pkgData = await pkgRes.json();
        setPackages(Array.isArray(pkgData) ? pkgData : []);
      }
      if (excRes.ok) {
        const excData = await excRes.json();
        setMasterExcursions(Array.isArray(excData) ? excData : excData.value || []);
      }
    } catch (err) {
      console.error('Failed to load packages:', err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const openCreateModal = () => {
    setEditingPackage(null);
    setName('');
    setCode('');
    setDestination('Central Europe');
    setSalePrice(150);
    setDescription('');
    setItems([]);
    setErrorMsg('');
    setIsModalOpen(true);
  };

  const openEditModal = (pkg: ExcursionPackage) => {
    setEditingPackage(pkg);
    setName(pkg.name);
    setCode(pkg.code);
    setDestination(pkg.destination || 'Central Europe');
    setSalePrice(pkg.salePrice);
    setDescription(pkg.description || '');
    setItems(
      pkg.items.map(it => ({
        id: it.id,
        excursionId: it.excursionId,
        excursionName: it.excursionName,
        defaultDayNumber: it.defaultDayNumber,
        displayOrder: it.displayOrder || 1,
        revenueAllocationPercentage: it.revenueAllocationPercentage || 0,
        supplierCost: it.supplierCost || 0
      }))
    );
    setErrorMsg('');
    setIsModalOpen(true);
  };

  const handleAddExcursion = () => {
    if (!selectedExcursionToAdd) return;
    const exc = masterExcursions.find(e => e.id === Number(selectedExcursionToAdd));
    if (!exc) return;

    if (items.some(it => it.excursionId === exc.id)) {
      alert('This excursion is already added to the package.');
      return;
    }

    const nextOrder = items.length + 1;
    const newItemsCount = items.length + 1;
    const equalPct = Math.round((100 / newItemsCount) * 100) / 100;

    const updated = [
      ...items.map(it => ({ ...it, revenueAllocationPercentage: equalPct })),
      {
        excursionId: exc.id,
        excursionName: exc.name,
        defaultDayNumber: nextOrder + 1,
        displayOrder: nextOrder,
        revenueAllocationPercentage: equalPct,
        supplierCost: exc.price || 0
      }
    ];

    setItems(updated);
    setSelectedExcursionToAdd('');
  };

  const handleRemoveExcursion = (index: number) => {
    const updated = items.filter((_, i) => i !== index);
    if (updated.length > 0) {
      const equalPct = Math.round((100 / updated.length) * 100) / 100;
      setItems(updated.map((it, i) => ({ ...it, displayOrder: i + 1, revenueAllocationPercentage: equalPct })));
    } else {
      setItems([]);
    }
  };

  const handleItemChange = (index: number, field: keyof PackageItem, value: any) => {
    setItems(prev => {
      const copy = [...prev];
      copy[index] = { ...copy[index], [field]: value };
      return copy;
    });
  };

  // Calculations inside modal
  const totalAllocationPct = useMemo(() => {
    return items.reduce((acc, it) => acc + (Number(it.revenueAllocationPercentage) || 0), 0);
  }, [items]);

  const modalTotalSupplierCost = useMemo(() => {
    return items.reduce((acc, it) => {
      const exc = masterExcursions.find(e => e.id === it.excursionId);
      return acc + (it.supplierCost || exc?.price || 0);
    }, 0);
  }, [items, masterExcursions]);

  const modalMargin = Number(salePrice || 0) - modalTotalSupplierCost;
  const modalMarginPct = Number(salePrice || 0) > 0 ? (modalMargin / Number(salePrice)) * 100 : 0;

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) {
      setErrorMsg('Package Name is required.');
      return;
    }
    if (items.length === 0) {
      setErrorMsg('At least one component excursion must be included in the bundle.');
      return;
    }

    setSaving(true);
    setErrorMsg('');

    const payload = {
      name: name.trim(),
      code: code.trim() || `PACK-${name.slice(0, 3).toUpperCase()}-${salePrice}`,
      destination: destination.trim(),
      salePrice: Number(salePrice),
      currency: 'EUR',
      description: description.trim(),
      isActive: true,
      items: items.map(it => ({
        excursionId: it.excursionId,
        revenueAllocationPercentage: Number(it.revenueAllocationPercentage) || 0,
        defaultDayNumber: it.defaultDayNumber ? Number(it.defaultDayNumber) : null,
        displayOrder: Number(it.displayOrder) || 1
      }))
    };

    try {
      const url = editingPackage ? `${API}/excursion-packages/${editingPackage.id}` : `${API}/excursion-packages`;
      const method = editingPackage ? 'PUT' : 'POST';

      const res = await fetch(url, {
        method,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload)
      });

      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err.error || `HTTP ${res.status}`);
      }

      setIsModalOpen(false);
      await loadData();
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to save package.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (pkg: ExcursionPackage) => {
    if (!confirm(`Are you sure you want to delete or deactivate Tour Pack "${pkg.name}"?`)) return;

    try {
      const res = await fetch(`${API}/excursion-packages/${pkg.id}`, { method: 'DELETE' });
      if (!res.ok) {
        const err = await res.json().catch(() => ({}));
        throw new Error(err.error || `HTTP ${res.status}`);
      }
      await loadData();
    } catch (err: any) {
      alert(`Delete failed: ${err.message}`);
    }
  };

  // Filtered packages
  const filteredPackages = useMemo(() => {
    if (!searchQuery.trim()) return packages;
    const q = searchQuery.toLowerCase();
    return packages.filter(
      p =>
        p.name.toLowerCase().includes(q) ||
        p.code.toLowerCase().includes(q) ||
        (p.destination && p.destination.toLowerCase().includes(q))
    );
  }, [packages, searchQuery]);

  // Aggregate KPI stats
  const totalPacks = packages.length;
  const avgSalePrice = totalPacks > 0 ? packages.reduce((acc, p) => acc + p.salePrice, 0) / totalPacks : 0;
  const avgSupplierCost = totalPacks > 0 ? packages.reduce((acc, p) => acc + p.totalSupplierCost, 0) / totalPacks : 0;
  const avgMargin = avgSalePrice - avgSupplierCost;
  const avgMarginPct = avgSalePrice > 0 ? (avgMargin / avgSalePrice) * 100 : 0;

  return (
    <div className="bg-slate-50 dark:bg-[#1E293B] rounded-2xl border border-slate-200 dark:border-slate-800 overflow-hidden flex-1 flex flex-col p-6 space-y-6">
      {/* Top Header & Metrics */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 border-b border-slate-200 dark:border-slate-800 pb-5">
        <div>
          <div className="flex items-center gap-2">
            <div className="p-2 bg-gradient-to-br from-indigo-500 to-purple-600 rounded-xl text-white shadow-sm">
              <Package className="w-5 h-5" />
            </div>
            <div>
              <h2 className="text-xl font-bold text-slate-900 dark:text-white">Tour Packs & Excursion Bundles</h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Package multiple excursions with commercial bundled AR pricing and automated itemized AP supplier expense explosion.
              </p>
            </div>
          </div>
        </div>
        <button
          onClick={openCreateModal}
          className="flex items-center gap-2 px-4 py-2.5 bg-gradient-to-r from-indigo-600 to-purple-600 hover:from-indigo-700 hover:to-purple-700 text-white font-semibold rounded-xl text-xs shadow-md transition-all cursor-pointer self-start sm:self-auto"
        >
          <Plus className="w-4 h-4" /> Create Tour Pack
        </button>
      </div>

      {/* KPI Stats Cards */}
      <div className="grid grid-cols-2 md:grid-cols-4 gap-4">
        <div className="bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 shadow-xs">
          <span className="text-xs text-slate-500 font-medium">Total Tour Packs</span>
          <p className="text-2xl font-extrabold text-slate-900 dark:text-white mt-1">{totalPacks}</p>
        </div>
        <div className="bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 shadow-xs">
          <span className="text-xs text-slate-500 font-medium">Avg Selling Price</span>
          <p className="text-2xl font-extrabold text-indigo-600 dark:text-indigo-400 mt-1">€{avgSalePrice.toFixed(2)}</p>
        </div>
        <div className="bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 shadow-xs">
          <span className="text-xs text-slate-500 font-medium">Avg Supplier AP Cost</span>
          <p className="text-2xl font-extrabold text-rose-600 dark:text-rose-400 mt-1">€{avgSupplierCost.toFixed(2)}</p>
        </div>
        <div className="bg-white dark:bg-slate-900 p-4 rounded-xl border border-slate-200 dark:border-slate-800 shadow-xs">
          <span className="text-xs text-slate-500 font-medium">Avg Gross Margin</span>
          <p className="text-2xl font-extrabold text-emerald-600 dark:text-emerald-400 mt-1">
            €{avgMargin.toFixed(2)} <span className="text-xs font-semibold">({avgMarginPct.toFixed(1)}%)</span>
          </p>
        </div>
      </div>

      {/* Search Bar */}
      <div className="relative max-w-md">
        <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
        <input
          type="text"
          placeholder="Search tour packs by code, name, or destination..."
          value={searchQuery}
          onChange={e => setSearchQuery(e.target.value)}
          className="w-full pl-9 pr-8 py-2 text-xs border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-900 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-indigo-500"
        />
        {searchQuery && (
          <button onClick={() => setSearchQuery('')} className="absolute right-3 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600">
            <X className="w-3.5 h-3.5" />
          </button>
        )}
      </div>

      {/* Packages Table / Grid */}
      {loading ? (
        <div className="flex justify-center items-center py-20">
          <div className="animate-spin rounded-full h-10 w-10 border-b-2 border-indigo-600"></div>
        </div>
      ) : filteredPackages.length === 0 ? (
        <div className="flex flex-col items-center justify-center py-16 text-center bg-white dark:bg-slate-900 rounded-2xl border border-dashed border-slate-300 dark:border-slate-800 p-8">
          <Package className="w-12 h-12 text-slate-300 mb-3" />
          <h3 className="text-base font-bold text-slate-700 dark:text-slate-200">No Tour Packs Found</h3>
          <p className="text-xs text-slate-400 max-w-sm mt-1">
            {searchQuery ? `No packages matched "${searchQuery}".` : 'Create your first bundled tour pack to get started.'}
          </p>
          <button
            onClick={openCreateModal}
            className="mt-4 px-4 py-2 bg-indigo-600 hover:bg-indigo-700 text-white font-semibold rounded-xl text-xs shadow-sm"
          >
            Create Tour Pack
          </button>
        </div>
      ) : (
        <div className="bg-white dark:bg-slate-900 rounded-2xl border border-slate-200 dark:border-slate-800 overflow-hidden shadow-xs">
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-200 dark:divide-slate-800">
              <thead className="bg-slate-50/80 dark:bg-slate-800/50">
                <tr>
                  <th className="px-5 py-3.5 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Pack Info
                  </th>
                  <th className="px-5 py-3.5 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Commercial Price
                  </th>
                  <th className="px-5 py-3.5 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Included Components
                  </th>
                  <th className="px-5 py-3.5 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Supplier Cost (AP)
                  </th>
                  <th className="px-5 py-3.5 text-left text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Gross Margin
                  </th>
                  <th className="px-5 py-3.5 text-right text-xs font-semibold text-slate-500 dark:text-slate-400 uppercase tracking-wider">
                    Actions
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-200 dark:divide-slate-800 text-xs">
                {filteredPackages.map(pkg => {
                  const marginVal = pkg.salePrice - pkg.totalSupplierCost;
                  const marginPct = pkg.salePrice > 0 ? (marginVal / pkg.salePrice) * 100 : 0;

                  return (
                    <tr key={pkg.id} className="hover:bg-slate-50 dark:hover:bg-slate-800/40 transition-colors">
                      <td className="px-5 py-4">
                        <div className="flex items-center gap-3">
                          <span className="px-2.5 py-1 bg-indigo-50 dark:bg-indigo-950/60 text-indigo-700 dark:text-indigo-400 font-mono font-bold rounded-lg border border-indigo-200 dark:border-indigo-800 text-[11px]">
                            {pkg.code}
                          </span>
                          <div>
                            <div className="font-bold text-slate-900 dark:text-white text-sm">{pkg.name}</div>
                            <div className="text-[11px] text-slate-500">{pkg.destination || 'Central Europe'}</div>
                          </div>
                        </div>
                      </td>
                      <td className="px-5 py-4 whitespace-nowrap">
                        <span className="text-sm font-extrabold text-slate-900 dark:text-white">€{pkg.salePrice.toFixed(2)}</span>
                        <span className="text-[11px] text-slate-400 ml-1">/ pax</span>
                      </td>
                      <td className="px-5 py-4">
                        <div className="flex flex-wrap gap-1.5 max-w-md">
                          {pkg.items && pkg.items.length > 0 ? (
                            pkg.items.map((it, idx) => (
                              <span
                                key={idx}
                                className="inline-flex items-center gap-1 px-2.5 py-1 bg-slate-100 dark:bg-slate-800 text-slate-700 dark:text-slate-200 rounded-md text-[11px] border border-slate-200 dark:border-slate-700 font-medium"
                              >
                                {it.defaultDayNumber && (
                                  <span className="font-bold text-indigo-600 dark:text-indigo-400">D{it.defaultDayNumber}:</span>
                                )}
                                {it.excursionName || `Exc #${it.excursionId}`}
                                {it.revenueAllocationPercentage > 0 && (
                                  <span className="text-[10px] text-slate-400">({it.revenueAllocationPercentage}%)</span>
                                )}
                              </span>
                            ))
                          ) : (
                            <span className="text-slate-400 italic">No component items</span>
                          )}
                        </div>
                      </td>
                      <td className="px-5 py-4 whitespace-nowrap">
                        <span className="text-sm font-bold text-rose-600 dark:text-rose-400">€{pkg.totalSupplierCost.toFixed(2)}</span>
                        <div className="text-[10px] text-slate-400">{pkg.items?.length || 0} component supplier(s)</div>
                      </td>
                      <td className="px-5 py-4 whitespace-nowrap">
                        <span className="inline-flex items-center gap-1 px-2.5 py-1 bg-emerald-50 dark:bg-emerald-950/60 text-emerald-700 dark:text-emerald-400 font-bold rounded-lg border border-emerald-200 dark:border-emerald-800 text-[11px]">
                          +€{marginVal.toFixed(2)} ({marginPct.toFixed(1)}%)
                        </span>
                      </td>
                      <td className="px-5 py-4 whitespace-nowrap text-right">
                        <div className="flex items-center justify-end gap-2">
                          <button
                            onClick={() => openEditModal(pkg)}
                            className="p-1.5 text-slate-500 hover:text-indigo-600 hover:bg-indigo-50 dark:hover:bg-indigo-950/50 rounded-lg transition-colors"
                            title="Edit Pack"
                          >
                            <Edit2 className="w-4 h-4" />
                          </button>
                          <button
                            onClick={() => handleDelete(pkg)}
                            className="p-1.5 text-slate-500 hover:text-rose-600 hover:bg-rose-50 dark:hover:bg-rose-950/50 rounded-lg transition-colors"
                            title="Delete Pack"
                          >
                            <Trash2 className="w-4 h-4" />
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* CREATE / EDIT MODAL */}
      {isModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-2xl max-w-2xl w-full max-h-[90vh] flex flex-col shadow-2xl border border-slate-200 dark:border-slate-800 overflow-hidden animate-in fade-in zoom-in-95 duration-150">
            {/* Modal Header */}
            <div className="px-6 py-4 border-b border-slate-200 dark:border-slate-800 flex items-center justify-between bg-slate-50 dark:bg-slate-800/60">
              <div className="flex items-center gap-2">
                <div className="p-2 bg-indigo-500 text-white rounded-xl shadow-xs">
                  <Package className="w-4 h-4" />
                </div>
                <div>
                  <h3 className="text-base font-bold text-slate-900 dark:text-white">
                    {editingPackage ? 'Edit Tour Pack' : 'Create New Tour Pack'}
                  </h3>
                  <p className="text-xs text-slate-500">Configure bundle sale price, component items, and supplier AP costs</p>
                </div>
              </div>
              <button
                onClick={() => setIsModalOpen(false)}
                className="text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 p-1 rounded-lg"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            {/* Modal Body */}
            <form onSubmit={handleSave} className="overflow-y-auto p-6 space-y-5 flex-1 text-xs">
              {errorMsg && (
                <div className="p-3 bg-rose-50 border border-rose-200 text-rose-700 rounded-xl flex items-center gap-2">
                  <AlertCircle className="w-4 h-4 shrink-0" />
                  <span>{errorMsg}</span>
                </div>
              )}

              {/* Basic Fields */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <label className="block font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    Pack Name <span className="text-rose-500">*</span>
                  </label>
                  <input
                    type="text"
                    required
                    placeholder="e.g. Evening Tours Pack"
                    value={name}
                    onChange={e => {
                      setName(e.target.value);
                      if (!editingPackage && !code) {
                        setCode(`PACK-${e.target.value.replace(/\s+/g, '-').slice(0, 8).toUpperCase()}-${salePrice}`);
                      }
                    }}
                    className="w-full px-3.5 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-indigo-500"
                  />
                </div>
                <div>
                  <label className="block font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    Pack Code <span className="text-rose-500">*</span>
                  </label>
                  <input
                    type="text"
                    required
                    placeholder="e.g. PACK-EVE-150"
                    value={code}
                    onChange={e => setCode(e.target.value.toUpperCase())}
                    className="w-full px-3.5 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100 font-mono focus:outline-none focus:ring-2 focus:ring-indigo-500"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <label className="block font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    Commercial Sale Price (€) <span className="text-rose-500">*</span>
                  </label>
                  <div className="relative">
                    <span className="absolute left-3.5 top-1/2 -translate-y-1/2 font-bold text-slate-400">€</span>
                    <NumericInput
                      allowDecimal
                      required
                      min={0}
                      value={salePrice}
                      onValueChange={v => setSalePrice(v)}
                      className="w-full pl-8 pr-3.5 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100 font-bold focus:outline-none focus:ring-2 focus:ring-indigo-500"
                    />
                  </div>
                </div>
                <div>
                  <label className="block font-semibold text-slate-700 dark:text-slate-300 mb-1">Destination Region</label>
                  <input
                    type="text"
                    placeholder="e.g. Prague / Central Europe"
                    value={destination}
                    onChange={e => setDestination(e.target.value)}
                    className="w-full px-3.5 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-indigo-500"
                  />
                </div>
              </div>

              <div>
                <label className="block font-semibold text-slate-700 dark:text-slate-300 mb-1">Description</label>
                <textarea
                  rows={2}
                  placeholder="Optional brief notes or inclusion details..."
                  value={description}
                  onChange={e => setDescription(e.target.value)}
                  className="w-full px-3.5 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100 focus:outline-none focus:ring-2 focus:ring-indigo-500"
                />
              </div>

              {/* Component Excursions Builder */}
              <div className="border border-slate-200 dark:border-slate-700 rounded-2xl p-4 bg-slate-50/50 dark:bg-slate-800/40 space-y-3">
                <div className="flex items-center justify-between">
                  <div className="flex items-center gap-1.5">
                    <Layers className="w-4 h-4 text-indigo-600 dark:text-indigo-400" />
                    <span className="font-bold text-slate-800 dark:text-slate-200">Component Excursions ({items.length})</span>
                  </div>
                  <span className="text-[11px] text-slate-400">Total Alloc: {totalAllocationPct.toFixed(0)}%</span>
                </div>

                {/* Add Dropdown */}
                <div className="flex gap-2">
                  <select
                    value={selectedExcursionToAdd}
                    onChange={e => setSelectedExcursionToAdd(e.target.value ? Number(e.target.value) : '')}
                    className="flex-1 px-3 py-2 border border-slate-200 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-800 dark:text-slate-100"
                  >
                    <option value="">Select Master Excursion to Add...</option>
                    {masterExcursions.map(exc => (
                      <option key={exc.id} value={exc.id}>
                        {exc.name} (Cost: €{(exc.price || 0).toFixed(2)})
                      </option>
                    ))}
                  </select>
                  <button
                    type="button"
                    onClick={handleAddExcursion}
                    disabled={!selectedExcursionToAdd}
                    className="px-3 py-2 bg-indigo-600 hover:bg-indigo-700 disabled:opacity-50 text-white font-semibold rounded-xl flex items-center gap-1 shadow-xs cursor-pointer"
                  >
                    <Plus className="w-3.5 h-3.5" /> Add
                  </button>
                </div>

                {/* List of Components */}
                {items.length === 0 ? (
                  <div className="text-center py-5 text-slate-400 italic bg-white dark:bg-slate-900 rounded-xl border border-dashed border-slate-200 dark:border-slate-700">
                    No component excursions added. Select from the dropdown above.
                  </div>
                ) : (
                  <div className="space-y-2 mt-2">
                    {items.map((it, idx) => (
                      <div
                        key={idx}
                        className="flex items-center justify-between gap-3 p-3 bg-white dark:bg-slate-900 rounded-xl border border-slate-200 dark:border-slate-700"
                      >
                        <div className="flex-1 min-w-0">
                          <span className="font-bold text-slate-800 dark:text-white block truncate">
                            {it.excursionName || `Excursion #${it.excursionId}`}
                          </span>
                          <span className="text-[10px] text-slate-400">Supplier AP Cost: €{(it.supplierCost || 0).toFixed(2)}</span>
                        </div>

                        {/* Default Day */}
                        <div className="flex items-center gap-1">
                          <span className="text-[10px] text-slate-400 font-medium">Day:</span>
                          <NumericInput
                            min={1}
                            max={14}
                            value={it.defaultDayNumber || ''}
                            onValueChange={(v, raw) => handleItemChange(idx, 'defaultDayNumber', raw ? v : null)}
                            placeholder="Day"
                            className="w-14 px-2 py-1 border border-slate-200 dark:border-slate-700 rounded-lg text-center bg-slate-50 dark:bg-slate-800 text-xs"
                          />
                        </div>

                        {/* Revenue Allocation % */}
                        <div className="flex items-center gap-1">
                          <span className="text-[10px] text-slate-400 font-medium">Alloc:</span>
                          <div className="relative">
                            <NumericInput
                              min={0}
                              max={100}
                              value={it.revenueAllocationPercentage}
                              onValueChange={v => handleItemChange(idx, 'revenueAllocationPercentage', v)}
                              className="w-16 px-2 py-1 pr-4 border border-slate-200 dark:border-slate-700 rounded-lg text-center bg-slate-50 dark:bg-slate-800 text-xs font-semibold"
                            />
                            <span className="absolute right-1.5 top-1/2 -translate-y-1/2 text-[10px] text-slate-400">%</span>
                          </div>
                        </div>

                        <button
                          type="button"
                          onClick={() => handleRemoveExcursion(idx)}
                          className="p-1 text-slate-400 hover:text-rose-500 rounded-lg"
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              {/* Live Profitability Banner */}
              <div className="bg-gradient-to-r from-indigo-50 via-purple-50 to-emerald-50 dark:from-indigo-950/40 dark:via-purple-950/40 dark:to-emerald-950/40 p-4 rounded-xl border border-indigo-200/60 dark:border-indigo-900/40 flex items-center justify-between">
                <div>
                  <span className="text-[10px] uppercase font-bold text-indigo-700 dark:text-indigo-400 tracking-wider">
                    Commercial Profitability Projection
                  </span>
                  <div className="flex items-center gap-4 mt-1">
                    <div>
                      <span className="text-[10px] text-slate-400 block">Bundle Price</span>
                      <span className="font-extrabold text-slate-800 dark:text-white">€{Number(salePrice || 0).toFixed(2)}</span>
                    </div>
                    <div className="text-slate-300">-</div>
                    <div>
                      <span className="text-[10px] text-slate-400 block">Total AP Cost</span>
                      <span className="font-extrabold text-rose-600 dark:text-rose-400">€{modalTotalSupplierCost.toFixed(2)}</span>
                    </div>
                    <div className="text-slate-300">=</div>
                    <div>
                      <span className="text-[10px] text-slate-400 block">Net Margin</span>
                      <span className="font-extrabold text-emerald-600 dark:text-emerald-400">
                        +€{modalMargin.toFixed(2)} ({modalMarginPct.toFixed(1)}%)
                      </span>
                    </div>
                  </div>
                </div>
                {totalAllocationPct !== 100 && (
                  <span className="text-[10px] bg-amber-100 text-amber-800 dark:bg-amber-950/80 dark:text-amber-300 px-2.5 py-1 rounded-full font-bold border border-amber-300">
                    Alloc total: {totalAllocationPct}% (Recommended: 100%)
                  </span>
                )}
              </div>

              {/* Action Buttons */}
              <div className="flex items-center justify-end gap-3 pt-3 border-t border-slate-200 dark:border-slate-800">
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="px-4 py-2 border border-slate-200 dark:border-slate-700 text-slate-700 dark:text-slate-300 font-semibold rounded-xl text-xs hover:bg-slate-100 dark:hover:bg-slate-800 cursor-pointer"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={saving}
                  className="px-5 py-2 bg-gradient-to-r from-indigo-600 to-purple-600 hover:from-indigo-700 hover:to-purple-700 disabled:opacity-50 text-white font-semibold rounded-xl text-xs shadow-md cursor-pointer"
                >
                  {saving ? 'Saving...' : editingPackage ? 'Update Tour Pack' : 'Create Tour Pack'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
