import { forwardRef, useEffect, useRef, useState, type InputHTMLAttributes, type ReactNode } from 'react';
import {
  AlertTriangle,
  Check,
  CheckCircle2,
  ChevronDown,
  Clock,
  Eye,
  EyeOff,
  Inbox,
  Loader2,
  RefreshCw,
  ShieldAlert,
  X,
} from 'lucide-react';
import {
  AUTO_REFRESH_OPTIONS,
  formatRelativeTimeEs,
  useAutoRefresh,
  type AutoRefreshIntervalMs,
} from '../../store/AutoRefreshContext';
import type { AlertSeverity } from '../../types/api';

export type BadgeTone = 'success' | 'warning' | 'danger' | 'info' | 'neutral';

export function StatusIndicator({
  label,
  tone = 'neutral',
  pulse = false,
}: {
  label: string;
  tone?: BadgeTone;
  pulse?: boolean;
}) {
  const styles: Record<BadgeTone, string> = {
    success: 'border-[#10B981]/30 bg-[#10B981]/12 text-[#10B981]',
    warning: 'border-[#F59E0B]/35 bg-[#F59E0B]/12 text-[#F59E0B]',
    danger: 'border-[#EF4444]/35 bg-[#EF4444]/12 text-[#EF4444]',
    info: 'border-[#3B82F6]/35 bg-[#3B82F6]/12 text-[#60A5FA]',
    neutral: 'border-[var(--ic-border)] bg-[var(--ic-elevated)] text-[var(--ic-muted)]',
  };

  const lightReadable: Record<BadgeTone, string> = {
    success: 'text-emerald-700 dark:text-[#34D399]',
    warning: 'text-amber-700 dark:text-[#FBBF24]',
    danger: 'text-rose-700 dark:text-[#F87171]',
    info: 'text-blue-700 dark:text-[#60A5FA]',
    neutral: 'text-slate-600 dark:text-[#94A3B8]',
  };

  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium whitespace-nowrap ${styles[tone]} ${lightReadable[tone]}`}
    >
      <span className="relative flex h-2 w-2">
        {pulse && (
          <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-current opacity-60" />
        )}
        <span className="relative inline-flex h-2 w-2 rounded-full bg-current" />
      </span>
      {label}
    </span>
  );
}

export function StatusBadge({ label, tone = 'neutral' }: { label: string; tone?: BadgeTone }) {
  return <StatusIndicator label={label} tone={tone} pulse={tone === 'danger'} />;
}

const SEVERITY_META: Record<AlertSeverity, { label: string; tone: BadgeTone }> = {
  0: { label: 'Informativa', tone: 'info' },
  1: { label: 'Baja', tone: 'neutral' },
  2: { label: 'Media', tone: 'warning' },
  3: { label: 'Alta', tone: 'warning' },
  4: { label: 'Crítica', tone: 'danger' },
};

export function SeverityBadge({ severity }: { severity: AlertSeverity }) {
  const meta = SEVERITY_META[severity] ?? SEVERITY_META[0];
  return <StatusIndicator label={meta.label} tone={meta.tone} pulse={severity === 4} />;
}

export function RefreshControls({ compact = false }: { compact?: boolean }) {
  const { intervalMs, setIntervalMs, lastUpdatedAt, isRefreshing, justUpdated, triggerRefresh, nowTick } = useAutoRefresh();
  const relLabel = formatRelativeTimeEs(lastUpdatedAt, nowTick);
  const clockLabel = lastUpdatedAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false });

  return (
    <div className="inline-flex flex-wrap items-center gap-1.5">
      <button
        type="button"
        onClick={() => void triggerRefresh()}
        disabled={isRefreshing}
        title={`Actualizar ahora (última: ${clockLabel} · ${relLabel})`}
        aria-label="Actualizar datos ahora"
        className={`inline-flex min-h-[32px] items-center gap-1.5 rounded-lg border px-2.5 py-1 text-xs font-medium transition active:scale-[0.98] disabled:opacity-75 ${
          justUpdated
            ? 'border-[#10B981]/60 bg-[#10B981]/12 text-[#10B981]'
            : 'border-[var(--ic-border)] bg-[var(--ic-card)] text-[var(--ic-text)] hover:border-[#3B82F6]/60 hover:bg-[var(--ic-elevated)]'
        }`}
      >
        {justUpdated && !isRefreshing ? (
          <Check className="h-3.5 w-3.5 text-[#10B981]" />
        ) : (
          <RefreshCw className={`h-3.5 w-3.5 text-[#60A5FA] ${isRefreshing ? 'animate-spin' : ''}`} />
        )}
        <span>{isRefreshing ? 'Actualizando...' : justUpdated ? 'Actualizado' : 'Actualizar'}</span>
      </button>

      {!compact && (
        <span className="hidden text-[11px] text-[var(--ic-muted)] sm:inline" title={`Hora exacta: ${clockLabel}`}>
          Última actualización <strong className="font-mono font-medium text-[var(--ic-text)]">{clockLabel}</strong>{' '}
          <span>({relLabel})</span>
        </span>
      )}

      <select
        aria-label="Intervalo de auto-refresco"
        value={intervalMs}
        onChange={(e) => setIntervalMs(Number(e.target.value) as AutoRefreshIntervalMs)}
        className="min-h-[32px] rounded-lg border border-[var(--ic-border)] bg-[var(--ic-card)] px-2 py-1 text-[11px] font-medium text-[var(--ic-muted)] transition hover:border-[#3B82F6]/60 hover:text-[var(--ic-text)] focus:border-[#3B82F6] focus:outline-none"
      >
        {AUTO_REFRESH_OPTIONS.map((opt) => (
          <option key={opt.value} value={opt.value} className="bg-[var(--ic-surface)] text-[var(--ic-text)]">
            {compact ? opt.shortLabel : opt.label}
          </option>
        ))}
      </select>
    </div>
  );
}

export function PageHeader({
  title,
  description,
  badges,
  actions,
  hideRefresh = false,
}: {
  title: string;
  description?: string;
  badges?: ReactNode;
  actions?: ReactNode;
  hideRefresh?: boolean;
}) {
  return (
    <div className="flex flex-col gap-3 border-b border-[var(--ic-border)] pb-4 lg:flex-row lg:items-center lg:justify-between">
      <div className="min-w-0 space-y-1">
        <div className="flex flex-wrap items-center gap-2.5">
          <h1 className="text-xl font-bold tracking-tight text-[var(--ic-text)] sm:text-2xl">
            {title}
          </h1>
          {badges && <div className="flex flex-wrap items-center gap-2">{badges}</div>}
          {!hideRefresh && <RefreshControls />}
        </div>
        {description && <p className="text-sm text-[var(--ic-muted)]">{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2.5">{actions}</div>}
    </div>
  );
}

export function DashboardCard({
  title,
  subtitle,
  actions,
  children,
  className = '',
}: {
  title: string;
  subtitle?: string;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
}) {
  return (
    <section
      className={`rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card transition-colors sm:p-5 ${className}`}
    >
      <div className="mb-4 flex flex-col gap-2.5 border-b border-[var(--ic-border)]/70 pb-3.5 sm:flex-row sm:items-center sm:justify-between">
        <div className="min-w-0">
          <h2 className="truncate text-base font-semibold tracking-tight text-[var(--ic-text)]">{title}</h2>
          {subtitle && <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{subtitle}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
      {children}
    </section>
  );
}

export function KpiCard({
  title,
  value,
  hint,
  icon,
  tone = 'info',
  progressPercent,
  onClick,
}: {
  title: string;
  value: string | number;
  hint?: string;
  icon?: ReactNode;
  tone?: BadgeTone;
  progressPercent?: number | null;
  onClick?: () => void;
}) {
  const iconBox: Record<BadgeTone, string> = {
    success: 'bg-[#10B981]/15 text-[#10B981] ring-1 ring-[#10B981]/25',
    warning: 'bg-[#F59E0B]/15 text-[#F59E0B] ring-1 ring-[#F59E0B]/25',
    danger: 'bg-[#EF4444]/15 text-[#EF4444] ring-1 ring-[#EF4444]/25',
    info: 'bg-[#3B82F6]/15 text-[#60A5FA] ring-1 ring-[#3B82F6]/25',
    neutral: 'bg-[var(--ic-elevated)] text-[var(--ic-muted)] ring-1 ring-[var(--ic-border)]',
  };

  const accentTop: Record<BadgeTone, string> = {
    success: 'before:bg-[#10B981]',
    warning: 'before:bg-[#F59E0B]',
    danger: 'before:bg-[#EF4444]',
    info: 'before:bg-[#3B82F6]',
    neutral: 'before:bg-[#64748B]',
  };

  const barColor: Record<BadgeTone, string> = {
    success: 'bg-[#10B981]',
    warning: 'bg-[#F59E0B]',
    danger: 'bg-[#EF4444]',
    info: 'bg-[#3B82F6]',
    neutral: 'bg-slate-400',
  };

  const clickableClass = onClick
    ? 'cursor-pointer hover:border-[#3B82F6]/60 hover:bg-[var(--ic-elevated)]/60'
    : 'hover:border-[#3B82F6]/40';

  const clampedPct =
    progressPercent != null && Number.isFinite(progressPercent)
      ? Math.max(0, Math.min(100, progressPercent))
      : null;

  return (
    <div
      onClick={onClick}
      role={onClick ? 'button' : undefined}
      tabIndex={onClick ? 0 : undefined}
      onKeyDown={
        onClick
          ? (e) => {
              if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                onClick();
              }
            }
          : undefined
      }
      className={`relative overflow-hidden rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card transition-all before:absolute before:inset-x-0 before:top-0 before:h-[2px] ${accentTop[tone]} ${clickableClass}`}
    >
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0 flex-1">
          <p className="truncate text-[11px] font-semibold uppercase tracking-wider text-[var(--ic-muted)]">
            {title}
          </p>
          <p className="mt-2 truncate text-2xl font-bold tracking-tight tabular-nums text-[var(--ic-text)]">
            {value}
          </p>
          {hint && <p className="mt-1 truncate text-xs text-[var(--ic-muted)]">{hint}</p>}
        </div>
        {icon && <div className={`shrink-0 rounded-xl p-2.5 ${iconBox[tone]}`}>{icon}</div>}
      </div>

      {clampedPct !== null && (
        <div className="mt-3 h-1.5 w-full overflow-hidden rounded-full bg-[var(--ic-elevated)]">
          <div
            className={`h-full rounded-full transition-all duration-500 ${barColor[tone]}`}
            style={{ width: `${clampedPct}%` }}
          />
        </div>
      )}
    </div>
  );
}

export const MetricCard = KpiCard;

export function AlertCard({
  title,
  message,
  severity = 'info',
  action,
}: {
  title: string;
  message: string;
  severity?: 'info' | 'warning' | 'critical' | 'success';
  action?: ReactNode;
}) {
  const styles = {
    info: 'border-[#3B82F6]/35 bg-[#3B82F6]/10 text-[var(--ic-text)]',
    warning: 'border-[#F59E0B]/40 bg-[#F59E0B]/10 text-[var(--ic-text)]',
    critical: 'border-[#EF4444]/45 bg-[#EF4444]/10 text-[var(--ic-text)]',
    success: 'border-[#10B981]/40 bg-[#10B981]/10 text-[var(--ic-text)]',
  };

  const iconTone = {
    info: 'text-[#3B82F6]',
    warning: 'text-[#F59E0B]',
    critical: 'text-[#EF4444]',
    success: 'text-[#10B981]',
  };

  const Icon =
    severity === 'critical'
      ? ShieldAlert
      : severity === 'warning'
        ? AlertTriangle
        : severity === 'success'
          ? CheckCircle2
          : Clock;

  return (
    <div
      className={`flex flex-col gap-3 rounded-xl border p-4 sm:flex-row sm:items-center sm:justify-between ${styles[severity]}`}
    >
      <div className="flex items-start gap-3 min-w-0">
        <Icon className={`mt-0.5 h-5 w-5 shrink-0 ${iconTone[severity]}`} />
        <div className="min-w-0">
          <h3 className="text-sm font-semibold">{title}</h3>
          <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{message}</p>
        </div>
      </div>
      {action && <div className="shrink-0">{action}</div>}
    </div>
  );
}

export interface TabItem<T extends string = string> {
  key: T;
  label: string;
  icon?: ReactNode;
  badge?: string | number;
}

export function Tabs<T extends string = string>({
  items,
  activeKey,
  onChange,
}: {
  items: TabItem<T>[];
  activeKey: T;
  onChange: (key: T) => void;
}) {
  return (
    <div
      role="tablist"
      className="inline-flex w-full flex-wrap gap-1.5 rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)] p-1.5 sm:w-auto"
    >
      {items.map((item) => {
        const active = item.key === activeKey;
        return (
          <button
            key={item.key}
            role="tab"
            type="button"
            aria-selected={active}
            onClick={() => onChange(item.key)}
            className={`inline-flex min-h-[38px] items-center gap-2 rounded-lg px-3.5 py-1.5 text-xs font-semibold transition-all ${
              active
                ? 'bg-[#3B82F6] text-white shadow-sm'
                : 'text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]'
            }`}
          >
            {item.icon}
            <span>{item.label}</span>
            {item.badge !== undefined && (
              <span
                className={`rounded-full px-1.5 py-0.5 text-[10px] font-bold tabular-nums ${
                  active
                    ? 'bg-white/20 text-white'
                    : 'bg-[var(--ic-elevated)] text-[var(--ic-muted)]'
                }`}
              >
                {item.badge}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}

export function Dropdown({
  trigger,
  children,
  align = 'right',
}: {
  trigger: ReactNode;
  children: (close: () => void) => ReactNode;
  align?: 'left' | 'right';
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const onDocClick = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onDocClick);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocClick);
      document.removeEventListener('keydown', onKey);
    };
  }, []);

  return (
    <div ref={ref} className="relative inline-block">
      <div onClick={() => setOpen((o) => !o)} className="cursor-pointer">
        {trigger}
      </div>
      {open && (
        <div
          className={`absolute top-full z-50 mt-2 min-w-[240px] rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-2 shadow-card ${
            align === 'right' ? 'right-0' : 'left-0'
          }`}
        >
          {children(() => setOpen(false))}
        </div>
      )}
    </div>
  );
}

export function DropdownTriggerButton({
  label,
  icon,
}: {
  label: string;
  icon?: ReactNode;
}) {
  return (
    <button type="button" className="ic-btn-secondary">
      {icon}
      <span>{label}</span>
      <ChevronDown className="h-3.5 w-3.5 text-[var(--ic-muted)]" />
    </button>
  );
}

export function Drawer({
  open,
  title,
  subtitle,
  onClose,
  children,
  side = 'right',
}: {
  open: boolean;
  title: string;
  subtitle?: string;
  onClose: () => void;
  children: ReactNode;
  side?: 'left' | 'right';
}) {
  if (!open) return null;

  return (
    <div className="fixed inset-0 z-50 flex" role="dialog" aria-modal="true">
      <div className="fixed inset-0 bg-[#080D18]/70 backdrop-blur-sm" onClick={onClose} />
      <div
        className={`relative z-10 flex h-full w-full max-w-md flex-col border-[var(--ic-border)] bg-[var(--ic-surface)] shadow-2xl ${
          side === 'right' ? 'ml-auto border-l' : 'mr-auto border-r'
        }`}
      >
        <div className="flex items-start justify-between gap-3 border-b border-[var(--ic-border)] px-5 py-4">
          <div className="min-w-0">
            <h3 className="truncate text-base font-semibold text-[var(--ic-text)]">{title}</h3>
            {subtitle && <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{subtitle}</p>}
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Cerrar panel"
            className="rounded-lg p-1.5 text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
          >
            <X className="h-5 w-5" />
          </button>
        </div>
        <div className="flex-1 overflow-y-auto p-5">{children}</div>
      </div>
    </div>
  );
}

export function LoadingSkeleton({ rows = 4 }: { rows?: number }) {
  return (
    <div className="space-y-4">
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {[1, 2, 3, 4].map((k) => (
          <div
            key={k}
            className="h-24 animate-pulse rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4"
          >
            <div className="h-3 w-24 rounded bg-[var(--ic-elevated)]" />
            <div className="mt-3 h-6 w-16 rounded bg-[var(--ic-elevated)]" />
          </div>
        ))}
      </div>
      <div className="rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-5 space-y-3">
        {Array.from({ length: rows }).map((_, i) => (
          <div key={i} className="h-10 animate-pulse rounded-lg bg-[var(--ic-elevated)]" />
        ))}
      </div>
    </div>
  );
}

export function LoadingState({ message = 'Cargando información...' }: { message?: string }) {
  return (
    <div className="flex flex-col items-center justify-center gap-3 rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-10 text-center">
      <Loader2 className="h-7 w-7 animate-spin text-[#3B82F6]" />
      <p className="text-sm font-medium text-[var(--ic-muted)]">{message}</p>
      <div className="mt-1 grid w-full max-w-md grid-cols-3 gap-2">
        <div className="h-2 animate-pulse rounded-full bg-[var(--ic-elevated)]" />
        <div className="h-2 animate-pulse rounded-full bg-[var(--ic-elevated)]" />
        <div className="h-2 animate-pulse rounded-full bg-[var(--ic-elevated)]" />
      </div>
    </div>
  );
}

export function EmptyState({
  title = 'Sin registros',
  description = 'No hay datos disponibles con los criterios actuales.',
  action,
}: {
  title?: string;
  description?: string;
  action?: ReactNode;
}) {
  return (
    <div className="flex flex-col items-center justify-center gap-2.5 rounded-xl border border-dashed border-[var(--ic-border)] bg-[var(--ic-surface)]/60 p-8 text-center">
      <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-[var(--ic-elevated)] text-[var(--ic-muted)]">
        <Inbox className="h-5 w-5" />
      </div>
      <h3 className="text-sm font-semibold text-[var(--ic-text)]">{title}</h3>
      <p className="max-w-md text-xs leading-relaxed text-[var(--ic-muted)]">{description}</p>
      {action && <div className="mt-2">{action}</div>}
    </div>
  );
}

export function ErrorState({
  title = 'Error al cargar los datos',
  message,
  onRetry,
}: {
  title?: string;
  message: string;
  onRetry?: () => void;
}) {
  return (
    <div className="flex flex-col items-center justify-center gap-3 rounded-2xl border border-[#EF4444]/35 bg-[#EF4444]/10 p-6 text-center">
      <AlertTriangle className="h-7 w-7 text-[#EF4444]" />
      <div>
        <h3 className="text-sm font-semibold text-[var(--ic-text)]">{title}</h3>
        <p className="mt-1 text-xs text-[var(--ic-muted)]">{message}</p>
      </div>
      {onRetry && (
        <button type="button" onClick={onRetry} className="ic-btn-danger">
          Reintentar
        </button>
      )}
    </div>
  );
}

export function ResponsiveModal({
  open,
  title,
  subtitle,
  onClose,
  children,
  maxWidth = 'max-w-2xl',
}: {
  open: boolean;
  title: string;
  subtitle?: string;
  onClose: () => void;
  children: ReactNode;
  maxWidth?: string;
}) {
  if (!open) return null;

  return (
    <div
      className="fixed inset-0 z-50 flex items-end justify-center bg-[#080D18]/75 p-0 backdrop-blur-sm sm:items-center sm:p-4"
      role="dialog"
      aria-modal="true"
    >
      <div
        className={`flex max-h-[92vh] w-full flex-col rounded-t-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] shadow-2xl sm:rounded-2xl ${maxWidth}`}
      >
        <div className="flex items-start justify-between gap-3 border-b border-[var(--ic-border)] px-5 py-4 sm:px-6">
          <div className="min-w-0">
            <h3 className="truncate text-base font-semibold text-[var(--ic-text)]">{title}</h3>
            {subtitle && <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{subtitle}</p>}
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Cerrar modal"
            className="rounded-lg p-1.5 text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
          >
            <X className="h-5 w-5" />
          </button>
        </div>
        <div className="overflow-y-auto p-5 sm:p-6">{children}</div>
      </div>
    </div>
  );
}

export function ConfirmDialog({
  open,
  title,
  message,
  confirmLabel = 'Confirmar',
  tone = 'danger',
  isPending = false,
  onConfirm,
  onCancel,
}: {
  open: boolean;
  title: string;
  message: string;
  confirmLabel?: string;
  tone?: 'danger' | 'primary';
  isPending?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  return (
    <ResponsiveModal open={open} title={title} onClose={onCancel} maxWidth="max-w-md">
      <p className="text-sm leading-relaxed text-[var(--ic-muted)]">{message}</p>
      <div className="mt-6 flex flex-col-reverse gap-2.5 sm:flex-row sm:justify-end">
        <button type="button" onClick={onCancel} className="ic-btn-secondary">
          Cancelar
        </button>
        <button
          type="button"
          disabled={isPending}
          onClick={onConfirm}
          className={tone === 'danger' ? 'ic-btn-danger' : 'ic-btn-primary'}
        >
          {isPending ? 'Procesando...' : confirmLabel}
        </button>
      </div>
    </ResponsiveModal>
  );
}

export const PasswordInput = forwardRef<
  HTMLInputElement,
  Omit<InputHTMLAttributes<HTMLInputElement>, 'type'>
>(function PasswordInput({ className = '', ...props }, ref) {
  const [visible, setVisible] = useState(false);

  return (
    <div className="relative">
      <input
        ref={ref}
        type={visible ? 'text' : 'password'}
        {...props}
        className={`ic-input pr-10 ${className}`.trim()}
      />
      <button
        type="button"
        onClick={() => setVisible((prev) => !prev)}
        aria-label={visible ? 'Ocultar contraseña' : 'Mostrar contraseña'}
        title={visible ? 'Ocultar contraseña' : 'Mostrar contraseña'}
        className="absolute right-2 top-1/2 -translate-y-1/2 rounded-lg p-1.5 text-[var(--ic-muted)] transition hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
      >
        {visible ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
      </button>
    </div>
  );
});
