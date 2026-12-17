import { useState, type ReactNode } from 'react';
import { Check, ChevronLeft, ChevronRight, Filter, RotateCcw, Search, X } from 'lucide-react';
import { useToast } from '../../store/ToastContext';
import { EmptyState } from '../common/UiPrimitives';

export interface ColumnDef<T> {
  key: string;
  header: string;
  render: (item: T) => ReactNode;
  hideOnMobileCard?: boolean;
  className?: string;
}

export function ResponsiveTable<T>({
  data,
  columns,
  keyExtractor,
  emptyTitle,
  emptyDescription,
}: {
  data: T[];
  columns: ColumnDef<T>[];
  keyExtractor: (item: T, index: number) => string;
  emptyTitle?: string;
  emptyDescription?: string;
}) {
  if (data.length === 0) {
    return <EmptyState title={emptyTitle} description={emptyDescription} />;
  }

  return (
    <>
      {/* Vista móvil (< 768px): tarjetas apiladas con jerarquía clara y cero overflow */}
      <div className="space-y-3 md:hidden">
        {data.map((item, idx) => (
          <div
            key={keyExtractor(item, idx)}
            className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)] p-4 shadow-sm"
          >
            <dl className="space-y-2.5">
              {columns
                .filter((col) => !col.hideOnMobileCard)
                .map((col) => (
                  <div
                    key={col.key}
                    className="flex flex-wrap items-start justify-between gap-2 border-b border-[var(--ic-border)]/40 pb-2 text-xs last:border-b-0 last:pb-0"
                  >
                    <dt className="font-medium text-[var(--ic-muted)]">{col.header}</dt>
                    <dd className="text-right font-medium text-[var(--ic-text)]">{col.render(item)}</dd>
                  </div>
                ))}
            </dl>
          </div>
        ))}
      </div>

      {/* Vista tablet y escritorio */}
      <div className="hidden overflow-x-auto rounded-xl border border-[var(--ic-border)] md:block">
        <table className="min-w-full divide-y divide-[var(--ic-border)] text-left text-sm">
          <thead className="bg-[var(--ic-surface)]">
            <tr>
              {columns.map((col) => (
                <th
                  key={col.key}
                  scope="col"
                  className={`px-4 py-3.5 text-[11px] font-semibold uppercase tracking-wider text-[var(--ic-muted)] ${col.className || ''}`}
                >
                  {col.header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-[var(--ic-border)]/70 bg-[var(--ic-card)]">
            {data.map((item, idx) => (
              <tr
                key={keyExtractor(item, idx)}
                className="transition-colors hover:bg-[var(--ic-elevated)]/65"
              >
                {columns.map((col) => (
                  <td
                    key={col.key}
                    className={`px-4 py-3.5 text-sm text-[var(--ic-text)] ${col.className || ''}`}
                  >
                    {col.render(item)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

export function ResponsiveDataGrid<T>({
  items,
  renderItem,
  keyExtractor,
  columnsClass = 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3',
  emptyTitle,
  emptyDescription,
}: {
  items: T[];
  renderItem: (item: T) => ReactNode;
  keyExtractor: (item: T) => string;
  columnsClass?: string;
  emptyTitle?: string;
  emptyDescription?: string;
}) {
  if (items.length === 0) {
    return <EmptyState title={emptyTitle} description={emptyDescription} />;
  }

  return (
    <div className={`grid gap-4 ${columnsClass}`}>
      {items.map((item) => (
        <div key={keyExtractor(item)}>{renderItem(item)}</div>
      ))}
    </div>
  );
}

export function SearchBar({
  value,
  onChange,
  placeholder = 'Buscar...',
}: {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
}) {
  return (
    <div className="relative w-full sm:max-w-xs">
      <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--ic-muted)]" />
      <input
        type="search"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        className="ic-input pl-9 pr-8"
      />
      {value && (
        <button
          type="button"
          onClick={() => onChange('')}
          aria-label="Limpiar búsqueda"
          className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--ic-muted)] hover:text-[var(--ic-text)]"
        >
          <X className="h-4 w-4" />
        </button>
      )}
    </div>
  );
}

export function FilterPanel({
  children,
  onReset,
}: {
  children: ReactNode;
  onReset?: () => void;
}) {
  const [mobileOpen, setMobileOpen] = useState(false);
  const [justReset, setJustReset] = useState(false);
  const { pushToast } = useToast();

  const handleResetClick = () => {
    if (!onReset) return;
    onReset();
    setJustReset(true);
    pushToast({
      title: 'Filtros restablecidos',
      message: 'Mostrando vista sin filtros aplicados.',
      tone: 'info',
    });
    setTimeout(() => setJustReset(false), 1200);
  };

  return (
    <div className="rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-3.5 shadow-card">
      <div className="flex items-center justify-between md:hidden">
        <button
          type="button"
          onClick={() => setMobileOpen((prev) => !prev)}
          className="inline-flex min-h-[38px] items-center gap-2 text-xs font-semibold text-[var(--ic-text)]"
        >
          <Filter className="h-4 w-4 text-[#3B82F6]" />
          {mobileOpen ? 'Ocultar filtros' : 'Mostrar filtros'}
        </button>
        {onReset && (
          <button
            type="button"
            onClick={handleResetClick}
            className="ic-btn-secondary min-h-[32px] px-2.5 py-1 text-xs"
          >
            {justReset ? <Check className="h-3.5 w-3.5 text-[#10B981]" /> : <RotateCcw className="h-3.5 w-3.5 text-[#60A5FA]" />}
            {justReset ? 'Restablecido' : 'Restablecer'}
          </button>
        )}
      </div>

      <div
        className={`${
          mobileOpen ? 'mt-3 flex' : 'hidden'
        } flex-col gap-3 md:flex md:flex-row md:flex-wrap md:items-center md:justify-between`}
      >
        <div className="flex flex-1 flex-col gap-2.5 sm:flex-row sm:flex-wrap sm:items-center">
          {children}
        </div>
        {onReset && (
          <button
            type="button"
            onClick={handleResetClick}
            className="ic-btn-secondary hidden min-h-[34px] px-3 py-1 text-xs md:inline-flex"
          >
            {justReset ? <Check className="h-3.5 w-3.5 text-[#10B981]" /> : <RotateCcw className="h-3.5 w-3.5 text-[#60A5FA]" />}
            {justReset ? 'Restablecido' : 'Restablecer'}
          </button>
        )}
      </div>
    </div>
  );
}

export function Pagination({
  page,
  totalPages,
  totalCount,
  onPageChange,
}: {
  page: number;
  totalPages: number;
  totalCount: number;
  onPageChange: (nextPage: number) => void;
}) {
  const safeTotalPages = Math.max(1, totalPages);

  return (
    <div className="flex flex-col items-center justify-between gap-2 border-t border-[var(--ic-border)] pt-3.5 text-xs text-[var(--ic-muted)] sm:flex-row">
      <span>
        Página <strong className="text-[var(--ic-text)]">{page}</strong> de{' '}
        <strong className="text-[var(--ic-text)]">{safeTotalPages}</strong> ·{' '}
        <strong className="tabular-nums text-[var(--ic-text)]">{totalCount}</strong> registros
      </span>

      <div className="flex items-center gap-2">
        <button
          type="button"
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
          className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs disabled:opacity-40"
        >
          <ChevronLeft className="h-4 w-4" />
          Anterior
        </button>
        <button
          type="button"
          disabled={page >= safeTotalPages}
          onClick={() => onPageChange(page + 1)}
          className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs disabled:opacity-40"
        >
          Siguiente
          <ChevronRight className="h-4 w-4" />
        </button>
      </div>
    </div>
  );
}
