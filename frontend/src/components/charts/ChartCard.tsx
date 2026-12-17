import type { ReactNode } from 'react';
import { ResponsiveContainer } from 'recharts';

export const IC_CHART_TOOLTIP_STYLE = {
  backgroundColor: 'var(--ic-surface)',
  borderColor: 'var(--ic-border)',
  borderRadius: '0.75rem',
  color: 'var(--ic-text)',
  fontSize: '12px',
  boxShadow: '0 10px 25px -8px rgba(2, 6, 23, 0.5)',
};

export function ChartCard({
  title,
  subtitle,
  height = 250,
  actions,
  children,
  footer,
}: {
  title: string;
  subtitle?: string;
  height?: number;
  actions?: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
}) {
  return (
    <section className="rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card sm:p-5">
      <div className="mb-4 flex flex-col gap-2 border-b border-[var(--ic-border)]/70 pb-3 sm:flex-row sm:items-center sm:justify-between">
        <div className="min-w-0">
          <h3 className="truncate text-sm font-semibold text-[var(--ic-text)]">{title}</h3>
          {subtitle && <p className="mt-0.5 text-xs text-[var(--ic-muted)]">{subtitle}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
      <div style={{ width: '100%', height }}>
        <ResponsiveContainer width="100%" height="100%">
          {children as React.ReactElement}
        </ResponsiveContainer>
      </div>
      {footer && (
        <div className="mt-3 border-t border-[var(--ic-border)]/70 pt-2.5 text-xs text-[var(--ic-muted)]">
          {footer}
        </div>
      )}
    </section>
  );
}
