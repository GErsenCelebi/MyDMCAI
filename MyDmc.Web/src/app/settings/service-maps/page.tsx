"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { Layers, Compass, RotateCcw, Save, Plus, Trash2, Loader2 } from 'lucide-react';

export default function ServiceMapsStudioPage() {
  const [tab, setTab] = useState<'services' | 'itinerary' | 'versions'>('services');
  const [serviceMap, setServiceMap] = useState<any>({ categories: [] });
  const [itinerary, setItinerary] = useState<any>({ corridors: [], roomMix: { dblPct: 70, sglPct: 15, tplPct: 15 }, freeTourLeaderRatio: 25, marginFloorsByStar: { '3': 16, '4': 18, '5': 22 }, sourcingWaterfall: [] });
  const [versions, setVersions] = useState<any[]>([]);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const [smRes, itRes] = await Promise.all([
        fetch(`${getApiUrl()}/tenant/configurations/ServiceMap`),
        fetch(`${getApiUrl()}/tenant/configurations/Itinerary`),
      ]);
      if (smRes.ok) {
        const d = await smRes.json();
        setServiceMap(d.effective || { categories: [] });
        setVersions(d.versions || []);
      }
      if (itRes.ok) {
        const d = await itRes.json();
        setItinerary(d.effective || {});
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const publishConfig = async (domain: string, payloadObj: any) => {
    setNotice(null);
    const draftRes = await fetch(`${getApiUrl()}/tenant/configurations/${domain}/draft`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ patchJson: JSON.stringify(payloadObj) })
    });
    if (!draftRes.ok) { setNotice('Validation failed.'); return; }
    const draft = await draftRes.json();
    await fetch(`${getApiUrl()}/tenant/configurations/${domain}/publish/${draft.version}`, { method: 'POST' });
    setNotice(`Published ${domain} v${draft.version} live.`);
    await load();
  };

  const rollback = async (version: number) => {
    await fetch(`${getApiUrl()}/tenant/configurations/ServiceMap/rollback/${version}`, { method: 'POST' });
    setNotice(`Rolled back ServiceMap to v${version}.`);
    await load();
  };

  const addCategory = () => {
    setServiceMap((prev: any) => ({
      ...prev,
      categories: [...(prev.categories || []), { code: 'NEW_CAT', label: 'New Category', catalog: 'Vendors', pricingFormula: 'PER_PAX', includeGuideRoom: false, includeDriverRoom: false, vatBucket: 'STANDARD', glAccount: '518900', voucherTemplate: 'none' }]
    }));
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Service Map Studio...</div>;

  return (
    <div className="p-4 sm:p-6 max-w-7xl mx-auto w-full space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><Layers className="w-6 h-6 text-blue-600" /> Service Map &amp; Itinerary Rules Studio</h1>
          <p className="text-sm text-slate-500">Zero-redeploy JSON formulas, VAT/GL mappings, staff room policies, and itinerary costing defaults.</p>
        </div>
        <button onClick={() => publishConfig(tab === 'itinerary' ? 'Itinerary' : 'ServiceMap', tab === 'itinerary' ? itinerary : serviceMap)} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold cursor-pointer">
          <Save className="w-4 h-4" /> Save &amp; Publish Live
        </button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      <div className="flex gap-2 border-b border-slate-200 dark:border-slate-800 pb-2">
        <button onClick={() => setTab('services')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'services' ? 'bg-blue-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><Layers className="w-3.5 h-3.5 inline mr-1" /> Service Map</button>
        <button onClick={() => setTab('itinerary')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'itinerary' ? 'bg-blue-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><Compass className="w-3.5 h-3.5 inline mr-1" /> Itinerary Rules</button>
        <button onClick={() => setTab('versions')} className={`px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer ${tab === 'versions' ? 'bg-blue-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}><RotateCcw className="w-3.5 h-3.5 inline mr-1" /> Versions ({versions.length})</button>
      </div>

      {tab === 'services' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl overflow-x-auto">
          <div className="p-3 border-b border-slate-100 dark:border-slate-800 flex justify-end">
            <button onClick={addCategory} className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-blue-600 text-white text-xs font-semibold cursor-pointer"><Plus className="w-3.5 h-3.5" /> Add Category</button>
          </div>
          <table className="w-full text-xs text-left">
            <thead className="bg-slate-50 dark:bg-slate-800/70 uppercase text-slate-500">
              <tr>
                <th className="px-3 py-2.5">Code</th>
                <th className="px-3 py-2.5">Label</th>
                <th className="px-3 py-2.5">Formula</th>
                <th className="px-3 py-2.5">VAT</th>
                <th className="px-3 py-2.5">GL</th>
                <th className="px-3 py-2.5">Guide Rm</th>
                <th className="px-3 py-2.5"></th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {(serviceMap.categories || []).map((c: any, idx: number) => (
                <tr key={idx}>
                  <td className="px-2 py-2"><input value={c.code} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, code: e.target.value }; setServiceMap({ ...serviceMap, categories: cats }); }} className="w-32 px-2 py-1 rounded border border-slate-300 dark:border-slate-700 bg-transparent font-mono" /></td>
                  <td className="px-2 py-2"><input value={c.label} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, label: e.target.value }; setServiceMap({ ...serviceMap, categories: cats }); }} className="w-36 px-2 py-1 rounded border border-slate-300 dark:border-slate-700 bg-transparent" /></td>
                  <td className="px-2 py-2">
                    <select value={c.pricingFormula} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, pricingFormula: e.target.value }; setServiceMap({ ...serviceMap, categories: cats }); }} className="px-2 py-1 rounded border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900">
                      <option value="PER_ROOM_NIGHT">PER_ROOM_NIGHT</option>
                      <option value="PER_PAX">PER_PAX</option>
                      <option value="PER_PAX_NIGHT">PER_PAX_NIGHT</option>
                      <option value="PER_DAY">PER_DAY</option>
                      <option value="FLAT_GROUP">FLAT_GROUP</option>
                    </select>
                  </td>
                  <td className="px-2 py-2"><input value={c.vatBucket} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, vatBucket: e.target.value }; setServiceMap({ ...serviceMap, categories: cats }); }} className="w-24 px-2 py-1 rounded border border-slate-300 dark:border-slate-700 bg-transparent" /></td>
                  <td className="px-2 py-2"><input value={c.glAccount} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, glAccount: e.target.value }; setServiceMap({ ...serviceMap, categories: cats }); }} className="w-20 px-2 py-1 rounded border border-slate-300 dark:border-slate-700 bg-transparent font-mono" /></td>
                  <td className="px-2 py-2 text-center"><input type="checkbox" checked={!!c.includeGuideRoom} onChange={e => { const cats = [...serviceMap.categories]; cats[idx] = { ...c, includeGuideRoom: e.target.checked }; setServiceMap({ ...serviceMap, categories: cats }); }} /></td>
                  <td className="px-2 py-2 text-right"><button onClick={() => setServiceMap({ ...serviceMap, categories: serviceMap.categories.filter((_: any, i: number) => i !== idx) })} className="text-rose-500 cursor-pointer"><Trash2 className="w-3.5 h-3.5" /></button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {tab === 'itinerary' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 grid grid-cols-1 md:grid-cols-2 gap-4 text-sm">
          <label className="font-semibold">DBL % <input type="number" value={itinerary.roomMix?.dblPct ?? 70} onChange={e => setItinerary({ ...itinerary, roomMix: { ...itinerary.roomMix, dblPct: Number(e.target.value) } })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent" /></label>
          <label className="font-semibold">SGL % <input type="number" value={itinerary.roomMix?.sglPct ?? 15} onChange={e => setItinerary({ ...itinerary, roomMix: { ...itinerary.roomMix, sglPct: Number(e.target.value) } })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent" /></label>
          <label className="font-semibold">TPL % <input type="number" value={itinerary.roomMix?.tplPct ?? 15} onChange={e => setItinerary({ ...itinerary, roomMix: { ...itinerary.roomMix, tplPct: Number(e.target.value) } })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent" /></label>
          <label className="font-semibold">Free Tour Leader Ratio (1 per N pax) <input type="number" value={itinerary.freeTourLeaderRatio ?? 25} onChange={e => setItinerary({ ...itinerary, freeTourLeaderRatio: Number(e.target.value) })} className="mt-1 w-full px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent" /></label>
        </div>
      )}

      {tab === 'versions' && (
        <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl divide-y divide-slate-100 dark:divide-slate-800">
          {versions.length === 0 ? <div className="p-6 text-sm text-slate-400">Using immutable PlatformDefaults v0 (no custom tenant overrides published yet).</div> : versions.map(v => (
            <div key={v.id} className="p-4 flex items-center justify-between text-xs">
              <div><span className="font-bold">v{v.version}</span> · <span className="px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800">{v.status}</span> · {v.publishedBy}</div>
              <button onClick={() => rollback(v.version)} className="px-3 py-1 rounded-lg border border-blue-500/30 text-blue-600 font-semibold cursor-pointer">Rollback to v{v.version}</button>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
