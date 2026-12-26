"use client";

import React, { useState, useEffect, useRef } from 'react';
import { sanitizeNumericInput, parseSafeNumber } from '@/lib/numericInput';

export interface NumericInputProps
  extends Omit<React.InputHTMLAttributes<HTMLInputElement>, 'type' | 'value' | 'onChange' | 'defaultValue'> {
  value: number | string | null | undefined;
  onValueChange: (nextNumber: number, rawString: string) => void;
  allowDecimal?: boolean;
  emptyFallback?: number;
  maxDecimals?: number;
}

/**
 * Reusable numeric input component (Issue #82).
 * Fixes sticky leading zeros ("05" when typing "5" after "0"),
 * preserves partial decimal states ("12." / ".5") while focused,
 * and normalizes cleanly on blur.
 */
export function NumericInput({
  value,
  onValueChange,
  allowDecimal = false,
  emptyFallback = 0,
  min,
  max,
  onFocus,
  onBlur,
  ...rest
}: NumericInputProps) {
  const formatProp = (v: number | string | null | undefined): string => {
    if (v === null || v === undefined || v === '') return '';
    return String(v);
  };

  const [display, setDisplay] = useState<string>(() => formatProp(value));
  const isFocusedRef = useRef(false);

  useEffect(() => {
    if (!isFocusedRef.current) {
      setDisplay(formatProp(value));
    }
  }, [value]);

  const clamp = (n: number): number => {
    let res = n;
    if (min !== undefined && min !== '' && Number.isFinite(Number(min))) {
      res = Math.max(Number(min), res);
    }
    if (max !== undefined && max !== '' && Number.isFinite(Number(max))) {
      res = Math.min(Number(max), res);
    }
    return res;
  };

  return (
    <input
      {...rest}
      type="text"
      inputMode={allowDecimal ? 'decimal' : 'numeric'}
      value={display}
      onFocus={(e) => {
        isFocusedRef.current = true;
        // UX convenience (#82): auto-select solitary "0" so typing digits replaces it instead of producing "05"
        if (display === '0' || display === '0.00') {
          const el = e.currentTarget;
          requestAnimationFrame(() => el.select());
        }
        onFocus?.(e);
      }}
      onChange={(e) => {
        const sanitized = sanitizeNumericInput(e.target.value, allowDecimal);
        setDisplay(sanitized);
        if (sanitized === '' || sanitized === '.') {
          onValueChange(clamp(emptyFallback), sanitized);
          return;
        }
        const parsed = parseSafeNumber(sanitized, emptyFallback);
        onValueChange(clamp(parsed), sanitized);
      }}
      onBlur={(e) => {
        isFocusedRef.current = false;
        const parsed = clamp(parseSafeNumber(display, emptyFallback));
        setDisplay(display.trim() === '' ? '' : String(parsed));
        onValueChange(parsed, display.trim() === '' ? '' : String(parsed));
        onBlur?.(e);
      }}
    />
  );
}

export default NumericInput;
