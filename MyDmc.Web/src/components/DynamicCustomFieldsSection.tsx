"use client";

import React, { useEffect, useState } from 'react';
import { getApiUrl } from '@/lib/apiConfig';

interface CustomFieldDef {
  key: string;
  label: string;
  dataType: 'string' | 'number' | 'boolean' | 'date' | 'select';
  required?: boolean;
  options?: string[];
}

export default function DynamicCustomFieldsSection({
  entityType,
  valueJson,
  onChangeJson,
}: {
  entityType: string;
  valueJson?: string | null;
  onChangeJson: (nextJson: string) => void;
}) {
  const [fields, setFields] = useState<CustomFieldDef[]>([]);

  useEffect(() => {
    fetch(`${getApiUrl()}/metadata/schema`)
      .then((r) => (r.ok ? r.json() : null))
      .then((schema) => {
        const list = schema?.customFields?.[entityType];
        if (Array.isArray(list)) setFields(list);
      })
      .catch(() => {});
  }, [entityType]);

  if (fields.length === 0) return null;

  let current: Record<string, any> = {};
  try {
    if (valueJson) current = JSON.parse(valueJson);
  } catch {
    current = {};
  }

  const update = (key: string, val: any) => {
    const next = { ...current, [key]: val };
    onChangeJson(JSON.stringify(next));
  };

  return (
    <div className="border-t border-slate-200 dark:border-slate-800 pt-3 mt-3 space-y-2.5">
      <div className="text-[11px] font-bold uppercase tracking-wider text-slate-500">Custom Fields ({entityType})</div>
      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
        {fields.map((f) => (
          <label key={f.key} className="text-xs font-medium text-slate-700 dark:text-slate-300 block">
            {f.label || f.key} {f.required && <span className="text-rose-500">*</span>}
            {f.dataType === 'boolean' ? (
              <input
                type="checkbox"
                checked={Boolean(current[f.key])}
                onChange={(e) => update(f.key, e.target.checked)}
                className="ml-2"
              />
            ) : f.dataType === 'select' && f.options ? (
              <select
                value={current[f.key] ?? ''}
                onChange={(e) => update(f.key, e.target.value)}
                className="mt-1 w-full px-3 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-transparent text-xs"
              >
                <option value="">Select...</option>
                {f.options.map((opt) => <option key={opt} value={opt}>{opt}</option>)}
              </select>
            ) : (
              <input
                type={f.dataType === 'number' ? 'number' : f.dataType === 'date' ? 'date' : 'text'}
                value={current[f.key] ?? ''}
                onChange={(e) => update(f.key, f.dataType === 'number' ? (e.target.value === '' ? null : Number(e.target.value)) : e.target.value)}
                className="mt-1 w-full px-3 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 bg-transparent text-xs"
              />
            )}
          </label>
        ))}
      </div>
    </div>
  );
}
