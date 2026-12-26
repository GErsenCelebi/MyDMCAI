"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';
import { Database, Plus, Save, Trash2, Loader2 } from 'lucide-react';

const ENTITIES = ['Hotel', 'Guide', 'Driver', 'TransportCompany', 'Excursion', 'Vendor', 'Project', 'Tour', 'TourService'];

export default function DynamicMetadataStudioPage() {
  const [schema, setSchema] = useState<any>({ customFields: {}, excelImportHeaderAliases: {} });
  const [selectedEntity, setSelectedEntity] = useState('Hotel');
  const [catalogs, setCatalogs] = useState<any[]>([]);
  const [newCat, setNewCat] = useState({ catalogKey: 'DietaryTier', itemCode: '', label: '' });
  const [notice, setNotice] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const load = async () => {
    setLoading(true);
    try {
      const [sRes, cRes] = await Promise.all([
        fetch(`${getApiUrl()}/metadata/schema`),
        fetch(`${getApiUrl()}/metadata/catalogs`)
      ]);
      if (sRes.ok) setSchema(await sRes.json());
      if (cRes.ok) setCatalogs(await cRes.json());
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, []);

  const addField = () => {
    const existing = schema.customFields?.[selectedEntity] || [];
    setSchema({
      ...schema,
      customFields: {
        ...schema.customFields,
        [selectedEntity]: [...existing, { key: `field_${existing.length + 1}`, label: 'New Field', dataType: 'string', required: false }]
      }
    });
  };

  const publishSchema = async () => {
    const dRes = await fetch(`${getApiUrl()}/tenant/configurations/Metadata/draft`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ patchJson: JSON.stringify(schema) })
    });
    if (dRes.ok) {
      const draft = await dRes.json();
      await fetch(`${getApiUrl()}/tenant/configurations/Metadata/publish/${draft.version}`, { method: 'POST' });
      setNotice(`Published Metadata schema v${draft.version} live.`);
    }
  };

  const addCatalogItem = async () => {
    if (!newCat.itemCode || !newCat.label) return;
    await fetch(`${getApiUrl()}/metadata/catalogs`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(newCat)
    });
    setNewCat({ ...newCat, itemCode: '', label: '' });
    await load();
  };

  const deleteCatalog = async (id: number) => {
    await fetch(`${getApiUrl()}/metadata/catalogs/${id}`, { method: 'DELETE' });
    await load();
  };

  if (loading) return <div className="p-8 text-slate-400"><Loader2 className="w-5 h-5 animate-spin inline mr-2" /> Loading Dynamic Metadata Builder...</div>;

  const fields = schema.customFields?.[selectedEntity] || [];

  return (
    <div className="p-4 sm:p-6 max-w-6xl mx-auto w-full space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900 dark:text-white flex items-center gap-2"><Database className="w-6 h-6 text-indigo-600" /> Dynamic Metadata &amp; Custom Fields Builder</h1>
          <p className="text-sm text-slate-500">Define tenant-specific fields (`CustomFieldsJson`) and custom lookup catalogs without SQL migrations.</p>
        </div>
        <button onClick={publishSchema} className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-blue-600 text-white text-sm font-semibold cursor-pointer"><Save className="w-4 h-4" /> Publish Schema</button>
      </div>

      {notice && <div className="px-4 py-2 rounded-xl bg-emerald-500/10 border border-emerald-500/30 text-emerald-700 dark:text-emerald-300 text-sm">{notice}</div>}

      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap gap-1.5">
            {ENTITIES.map(ent => (
              <button key={ent} onClick={() => setSelectedEntity(ent)} className={`px-2.5 py-1 rounded-lg text-xs font-semibold cursor-pointer ${selectedEntity === ent ? 'bg-indigo-600 text-white' : 'bg-slate-100 dark:bg-slate-800'}`}>{ent}</button>
            ))}
          </div>
          <button onClick={addField} className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-slate-900 dark:bg-indigo-600 text-white text-xs font-semibold cursor-pointer"><Plus className="w-3.5 h-3.5" /> Add Field</button>
        </div>

        <div className="space-y-2">
          {fields.length === 0 ? <div className="text-xs text-slate-400">No custom fields defined for {selectedEntity}.</div> : fields.map((f: any, idx: number) => (
            <div key={idx} className="grid grid-cols-1 sm:grid-cols-5 gap-2 items-center text-xs">
              <input value={f.key} onChange={e => { const next = [...fields]; next[idx] = { ...f, key: e.target.value }; setSchema({ ...schema, customFields: { ...schema.customFields, [selectedEntity]: next } }); }} placeholder="fieldKey" className="px-2.5 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-transparent font-mono" />
              <input value={f.label} onChange={e => { const next = [...fields]; next[idx] = { ...f, label: e.target.value }; setSchema({ ...schema, customFields: { ...schema.customFields, [selectedEntity]: next } }); }} placeholder="Label" className="px-2.5 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-transparent" />
              <select value={f.dataType} onChange={e => { const next = [...fields]; next[idx] = { ...f, dataType: e.target.value }; setSchema({ ...schema, customFields: { ...schema.customFields, [selectedEntity]: next } }); }} className="px-2.5 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-white dark:bg-slate-900">
                <option value="string">string</option>
                <option value="number">number</option>
                <option value="boolean">boolean</option>
                <option value="date">date</option>
              </select>
              <label className="flex items-center gap-1.5"><input type="checkbox" checked={!!f.required} onChange={e => { const next = [...fields]; next[idx] = { ...f, required: e.target.checked }; setSchema({ ...schema, customFields: { ...schema.customFields, [selectedEntity]: next } }); }} /> Required</label>
              <button onClick={() => setSchema({ ...schema, customFields: { ...schema.customFields, [selectedEntity]: fields.filter((_: any, i: number) => i !== idx) } })} className="text-rose-500 justify-self-end cursor-pointer"><Trash2 className="w-3.5 h-3.5" /></button>
            </div>
          ))}
        </div>
      </div>

      {/* Custom Lookup Catalogs */}
      <div className="bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-2xl p-5 space-y-3">
        <h2 className="font-bold text-sm uppercase text-slate-500">Custom Lookup Catalogs (`TenantCatalogItems`)</h2>
        <div className="grid grid-cols-1 sm:grid-cols-4 gap-2">
          <input value={newCat.catalogKey} onChange={e => setNewCat({ ...newCat, catalogKey: e.target.value })} placeholder="CatalogKey" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-xs" />
          <input value={newCat.itemCode} onChange={e => setNewCat({ ...newCat, itemCode: e.target.value })} placeholder="ItemCode" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-xs font-mono" />
          <input value={newCat.label} onChange={e => setNewCat({ ...newCat, label: e.target.value })} placeholder="Label" className="px-3 py-2 rounded-xl border border-slate-300 dark:border-slate-700 bg-transparent text-xs" />
          <button onClick={addCatalogItem} className="px-3 py-2 rounded-xl bg-indigo-600 text-white text-xs font-semibold cursor-pointer">Add Item</button>
        </div>
        <div className="divide-y divide-slate-100 dark:divide-slate-800 text-xs">
          {catalogs.map(c => (
            <div key={c.id} className="py-2 flex items-center justify-between">
              <div><span className="font-semibold text-indigo-500">{c.catalogKey}</span> · <span className="font-mono">{c.itemCode}</span> — {c.label}</div>
              <button onClick={() => deleteCatalog(c.id)} className="text-rose-500 cursor-pointer"><Trash2 className="w-3.5 h-3.5" /></button>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
