import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useIsFetching, useQueryClient } from '@tanstack/react-query';

export type AutoRefreshIntervalMs = 0 | 10000 | 30000 | 60000 | 300000;

export const AUTO_REFRESH_OPTIONS: { value: AutoRefreshIntervalMs; label: string; shortLabel: string }[] = [
  { value: 0, label: 'Auto: Pausado', shortLabel: 'Off' },
  { value: 10000, label: 'Auto: 10 seg', shortLabel: '10s' },
  { value: 30000, label: 'Auto: 30 seg', shortLabel: '30s' },
  { value: 60000, label: 'Auto: 1 min', shortLabel: '1m' },
  { value: 300000, label: 'Auto: 5 min', shortLabel: '5m' },
];

interface AutoRefreshContextValue {
  intervalMs: AutoRefreshIntervalMs;
  setIntervalMs: (ms: AutoRefreshIntervalMs) => void;
  lastUpdatedAt: Date;
  isRefreshing: boolean;
  justUpdated: boolean;
  triggerRefresh: () => Promise<void>;
  nowTick: number;
}

const STORAGE_KEY = 'icc_auto_refresh_ms';

function loadSavedInterval(): AutoRefreshIntervalMs {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    const num = Number(raw);
    if (num === 0 || num === 10000 || num === 30000 || num === 60000 || num === 300000) {
      return num;
    }
  } catch {
    // Ignore storage errors
  }
  return 30000;
}

const AutoRefreshContext = createContext<AutoRefreshContextValue>({
  intervalMs: 30000,
  setIntervalMs: () => undefined,
  lastUpdatedAt: new Date(),
  isRefreshing: false,
  justUpdated: false,
  triggerRefresh: async () => undefined,
  nowTick: Date.now(),
});

export function AutoRefreshProvider({ children }: { children: ReactNode }) {
  const qc = useQueryClient();
  const fetchingCount = useIsFetching();
  const [intervalMs, setIntervalState] = useState<AutoRefreshIntervalMs>(loadSavedInterval);
  const [lastUpdatedAt, setLastUpdatedAt] = useState<Date>(() => new Date());
  const [manualSpinning, setManualSpinning] = useState(false);
  const [justUpdated, setJustUpdated] = useState(false);
  const [nowTick, setNowTick] = useState<number>(() => Date.now());
  const justUpdatedTimerRef = useRef<number | null>(null);

  const setIntervalMs = useCallback((ms: AutoRefreshIntervalMs) => {
    setIntervalState(ms);
    try {
      localStorage.setItem(STORAGE_KEY, String(ms));
    } catch {
      // Ignore storage errors
    }
  }, []);

  const flashUpdated = useCallback(() => {
    setJustUpdated(true);
    if (justUpdatedTimerRef.current !== null) {
      window.clearTimeout(justUpdatedTimerRef.current);
    }
    justUpdatedTimerRef.current = window.setTimeout(() => {
      setJustUpdated(false);
      justUpdatedTimerRef.current = null;
    }, 1800);
  }, []);

  const triggerRefresh = useCallback(async () => {
    setManualSpinning(true);
    try {
      await qc.refetchQueries({ type: 'active' }, { cancelRefetch: true });
      await qc.invalidateQueries({ refetchType: 'none' });
      const now = new Date();
      setLastUpdatedAt(now);
      setNowTick(now.getTime());
      flashUpdated();
    } finally {
      setManualSpinning(false);
    }
  }, [qc, flashUpdated]);

  // Update relative time labels ("hace X seg / min") smoothly
  useEffect(() => {
    const timer = window.setInterval(() => setNowTick(Date.now()), 5000);
    return () => {
      window.clearInterval(timer);
      if (justUpdatedTimerRef.current !== null) {
        window.clearTimeout(justUpdatedTimerRef.current);
      }
    };
  }, []);

  // Mark updated when background React Query fetches finish
  useEffect(() => {
    if (fetchingCount === 0) {
      setLastUpdatedAt(new Date());
    }
  }, [fetchingCount]);

  // Global auto-refresh timer
  useEffect(() => {
    if (intervalMs <= 0) return;
    const timer = window.setInterval(() => {
      void qc.refetchQueries({ type: 'active' }).then(() => {
        const now = new Date();
        setLastUpdatedAt(now);
        setNowTick(now.getTime());
      });
    }, intervalMs);
    return () => window.clearInterval(timer);
  }, [intervalMs, qc]);

  const value = useMemo<AutoRefreshContextValue>(
    () => ({
      intervalMs,
      setIntervalMs,
      lastUpdatedAt,
      isRefreshing: manualSpinning || fetchingCount > 0,
      justUpdated,
      triggerRefresh,
      nowTick,
    }),
    [intervalMs, setIntervalMs, lastUpdatedAt, manualSpinning, fetchingCount, justUpdated, triggerRefresh, nowTick],
  );

  return <AutoRefreshContext.Provider value={value}>{children}</AutoRefreshContext.Provider>;
}

export function useAutoRefresh() {
  return useContext(AutoRefreshContext);
}

export function formatRelativeTimeEs(isoOrDate?: string | Date | null, nowMs: number = Date.now()): string {
  if (!isoOrDate) return 'Sin sondeo';
  const ts = typeof isoOrDate === 'string' ? new Date(isoOrDate).getTime() : isoOrDate.getTime();
  if (!Number.isFinite(ts)) return '—';
  const diffSec = Math.max(0, Math.floor((nowMs - ts) / 1000));
  if (diffSec < 10) return 'hace unos segundos';
  if (diffSec < 60) return `hace ${diffSec} s`;
  const diffMin = Math.floor(diffSec / 60);
  if (diffMin < 60) return diffMin === 1 ? 'hace 1 minuto' : `hace ${diffMin} minutos`;
  const diffHr = Math.floor(diffMin / 60);
  if (diffHr < 24) return diffHr === 1 ? 'hace 1 hora' : `hace ${diffHr} horas`;
  const diffDays = Math.floor(diffHr / 24);
  return diffDays === 1 ? 'hace 1 día' : `hace ${diffDays} días`;
}
