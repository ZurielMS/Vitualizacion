import { createContext, useCallback, useContext, useState, type ReactNode } from 'react';
import { AlertTriangle, CheckCircle2, Info, ShieldAlert, X } from 'lucide-react';

export type ToastTone = 'info' | 'success' | 'warning' | 'critical';

export interface ToastItem {
  id: string;
  title: string;
  message?: string;
  tone: ToastTone;
}

interface ToastContextValue {
  pushToast: (toast: Omit<ToastItem, 'id'>) => void;
  dismissToast: (id: string) => void;
}

const ToastContext = createContext<ToastContextValue | undefined>(undefined);

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([]);

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((t) => t.id !== id));
  }, []);

  const pushToast = useCallback(
    (toast: Omit<ToastItem, 'id'>) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      setToasts((prev) => [...prev.slice(-3), { ...toast, id }]);
      setTimeout(() => {
        setToasts((prev) => prev.filter((t) => t.id !== id));
      }, 4800);
    },
    [],
  );

  const toneStyles: Record<ToastTone, string> = {
    info: 'border-[#3B82F6]/40 bg-[var(--ic-card)] text-[var(--ic-text)]',
    success: 'border-[#10B981]/40 bg-[var(--ic-card)] text-[var(--ic-text)]',
    warning: 'border-[#F59E0B]/40 bg-[var(--ic-card)] text-[var(--ic-text)]',
    critical: 'border-[#EF4444]/50 bg-[var(--ic-card)] text-[var(--ic-text)]',
  };

  const iconMap: Record<ToastTone, ReactNode> = {
    info: <Info className="h-4 w-4 text-[#3B82F6]" />,
    success: <CheckCircle2 className="h-4 w-4 text-[#10B981]" />,
    warning: <AlertTriangle className="h-4 w-4 text-[#F59E0B]" />,
    critical: <ShieldAlert className="h-4 w-4 text-[#EF4444]" />,
  };

  return (
    <ToastContext.Provider value={{ pushToast, dismissToast }}>
      {children}
      <div
        aria-live="polite"
        className="pointer-events-none fixed bottom-4 right-4 z-[60] flex w-full max-w-sm flex-col gap-2.5 px-4 sm:px-0"
      >
        {toasts.map((t) => (
          <div
            key={t.id}
            role="status"
            className={`pointer-events-auto flex items-start gap-3 rounded-xl border p-3.5 shadow-card backdrop-blur-md transition-all ${toneStyles[t.tone]}`}
          >
            <div className="mt-0.5 shrink-0">{iconMap[t.tone]}</div>
            <div className="min-w-0 flex-1">
              <p className="text-xs font-semibold">{t.title}</p>
              {t.message && <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{t.message}</p>}
            </div>
            <button
              type="button"
              onClick={() => dismissToast(t.id)}
              aria-label="Cerrar notificación"
              className="rounded-md p-1 text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
            >
              <X className="h-3.5 w-3.5" />
            </button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export function useToast() {
  const ctx = useContext(ToastContext);
  if (!ctx) {
    return {
      pushToast: () => {},
      dismissToast: () => {},
    };
  }
  return ctx;
}
