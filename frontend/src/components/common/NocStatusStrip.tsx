import type { HostStatus } from '../../types/api';

interface NocStatusStripProps {
  totalMonitors: number;
  downCount: number;
  criticalCount: number;
  warningCount: number;
  upCount: number;
  anomaliesCount: number;
  maintenanceCount?: number;
  pendingCount?: number;
  vmsCount?: number;
  workloadsCount?: number;
  availabilityPercent?: number;
  storagePercent?: number | null;
  prometheusConnected?: boolean;
  zabbixConnected?: boolean;
  activeFilter?: HostStatus | '';
  onSelectStatus?: (status: HostStatus | '') => void;
}

export function NocStatusStrip({
  totalMonitors,
  downCount,
  criticalCount,
  warningCount,
  upCount,
  anomaliesCount,
  maintenanceCount = 0,
  pendingCount = 0,
  vmsCount = 0,
  workloadsCount = 0,
  availabilityPercent = 100,
  storagePercent = null,
  prometheusConnected,
  zabbixConnected,
  activeFilter,
  onSelectStatus,
}: NocStatusStripProps) {
  const circles: {
    key: string;
    label: string;
    count: number;
    filterValue?: HostStatus;
    circleClass: string;
    textClass: string;
  }[] = [
    {
      key: 'down',
      label: 'Abajo',
      count: downCount,
      filterValue: 2,
      circleClass:
        downCount > 0
          ? 'bg-[#EF4444] border-2 border-[#EF4444] shadow-lg shadow-[#EF4444]/25'
          : 'border-2 border-[#EF4444]/75 bg-transparent',
      textClass: downCount > 0 ? 'text-white' : 'text-[var(--ic-text)]',
    },
    {
      key: 'critical',
      label: 'Crítico',
      count: criticalCount,
      filterValue: 4,
      circleClass:
        criticalCount > 0
          ? 'bg-orange-500 border-2 border-orange-500 shadow-lg shadow-orange-500/25'
          : 'border-2 border-orange-500/75 bg-transparent',
      textClass: criticalCount > 0 ? 'text-white' : 'text-[var(--ic-text)]',
    },
    {
      key: 'warning',
      label: 'Problema',
      count: warningCount,
      filterValue: 3,
      circleClass:
        warningCount > 0
          ? 'bg-[#EAB308] border-2 border-[#EAB308] shadow-lg shadow-[#EAB308]/20'
          : 'border-2 border-[#EAB308]/75 bg-transparent',
      textClass: warningCount > 0 ? 'text-slate-950' : 'text-[var(--ic-text)]',
    },
    {
      key: 'up',
      label: 'Arriba',
      count: upCount,
      filterValue: 1,
      circleClass:
        upCount > 0
          ? 'bg-[#10B981] border-2 border-[#10B981] shadow-lg shadow-[#10B981]/25'
          : 'border-2 border-[#10B981]/75 bg-transparent',
      textClass: upCount > 0 ? 'text-white' : 'text-[var(--ic-text)]',
    },
  ];

  return (
    <section
      aria-label="Estado general del monitoreo"
      className="grid grid-cols-1 gap-3 xl:grid-cols-12"
    >
      {/* Bloque 1: Círculos NOC estilo Site24x7 (Abajo / Crítico / Problema / Arriba) */}
      <div className="rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card xl:col-span-5">
        <div className="grid grid-cols-4 gap-2 sm:gap-4">
          {circles.map((c) => {
            const isSelected = activeFilter !== '' && activeFilter === c.filterValue;
            const clickable = Boolean(onSelectStatus && c.filterValue !== undefined);
            return (
              <button
                key={c.key}
                type="button"
                disabled={!clickable}
                onClick={() =>
                  clickable && c.filterValue !== undefined
                    ? onSelectStatus?.(isSelected ? '' : c.filterValue)
                    : undefined
                }
                className={`group flex flex-col items-center justify-center rounded-xl py-1 transition ${
                  clickable ? 'cursor-pointer hover:bg-[var(--ic-elevated)]/60' : 'cursor-default'
                } ${isSelected ? 'ring-2 ring-[#3B82F6] bg-[#3B82F6]/10' : ''}`}
              >
                <div
                  className={`flex h-16 w-16 items-center justify-center rounded-full text-2xl font-bold tabular-nums transition-transform group-hover:scale-105 sm:h-[72px] sm:w-[72px] ${c.circleClass} ${c.textClass}`}
                >
                  {c.count}
                </div>
                <span className="mt-2 text-xs font-medium text-[var(--ic-muted)] group-hover:text-[var(--ic-text)]">
                  {c.label}
                </span>
              </button>
            );
          })}
        </div>
      </div>

      {/* Bloque 2: Alertas / Anomalías activas */}
      <div className="flex flex-col items-center justify-center rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card xl:col-span-2">
        <div
          className={`flex h-16 w-16 items-center justify-center rounded-full text-2xl font-bold tabular-nums sm:h-[72px] sm:w-[72px] ${
            anomaliesCount > 0
              ? 'bg-rose-400/90 text-slate-950 shadow-lg shadow-rose-500/20'
              : 'border-2 border-[var(--ic-border)] bg-[var(--ic-elevated)] text-[var(--ic-muted)]'
          }`}
        >
          {anomaliesCount}
        </div>
        <span className="mt-2 text-center text-xs font-medium text-[var(--ic-muted)]">
          Alertas activas
        </span>
      </div>

      {/* Bloque 3: Resumen de monitores totales */}
      <div className="flex flex-col justify-between rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card xl:col-span-3">
        <div className="mb-2 flex items-center justify-between border-b border-[var(--ic-border)]/70 pb-2">
          <span className="text-xs font-semibold text-[var(--ic-text)]">
            Monitores totales: <strong className="tabular-nums text-[#60A5FA]">{totalMonitors}</strong>
          </span>
          {onSelectStatus && activeFilter !== '' && (
            <button
              type="button"
              onClick={() => onSelectStatus('')}
              className="text-[11px] font-medium text-[#60A5FA] hover:underline"
            >
              Ver todos
            </button>
          )}
        </div>
        <div className="grid grid-cols-2 gap-x-4 gap-y-2.5 text-center">
          <button
            type="button"
            disabled={!onSelectStatus}
            onClick={() => onSelectStatus?.(activeFilter === 5 ? '' : 5)}
            className={`rounded-lg px-2 py-1 transition ${onSelectStatus ? 'hover:bg-[var(--ic-elevated)]' : ''}`}
          >
            <p className="text-base font-bold tabular-nums text-[var(--ic-text)]">{maintenanceCount}</p>
            <p className="text-[11px] text-[var(--ic-muted)]">Mantenimiento</p>
          </button>
          <div className="rounded-lg px-2 py-1">
            <p className="text-base font-bold tabular-nums text-[var(--ic-text)]">{pendingCount}</p>
            <p className="text-[11px] text-[var(--ic-muted)]">Pendientes / Reg.</p>
          </div>
          <div className="rounded-lg px-2 py-1">
            <p className="text-base font-bold tabular-nums text-[var(--ic-text)]">{vmsCount}</p>
            <p className="text-[11px] text-[var(--ic-muted)]">Máquinas virtuales</p>
          </div>
          <div className="rounded-lg px-2 py-1">
            <p className="text-base font-bold tabular-nums text-[var(--ic-text)]">{workloadsCount}</p>
            <p className="text-[11px] text-[var(--ic-muted)]">Docker / IIS</p>
          </div>
        </div>
      </div>

      {/* Bloque 4: Capacidad / Motores 24x7 */}
      <div className="flex flex-col justify-between rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-4 shadow-card xl:col-span-2">
        <div className="space-y-3">
          <div>
            <div className="mb-1 flex items-center justify-between text-[11px]">
              <span className="font-medium text-[var(--ic-muted)]">Disponibilidad 24/7</span>
              <span className="font-mono font-semibold text-[var(--ic-text)]">{availabilityPercent}%</span>
            </div>
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--ic-elevated)]">
              <div
                className={`h-full rounded-full ${availabilityPercent >= 95 ? 'bg-[#10B981]' : availabilityPercent >= 80 ? 'bg-[#F59E0B]' : 'bg-[#EF4444]'}`}
                style={{ width: `${Math.min(100, Math.max(0, availabilityPercent))}%` }}
              />
            </div>
          </div>

          <div>
            <div className="mb-1 flex items-center justify-between text-[11px]">
              <span className="font-medium text-[var(--ic-muted)]">Almacenamiento</span>
              <span className="font-mono font-semibold text-[var(--ic-text)]">
                {storagePercent !== null ? `${storagePercent}%` : '—'}
              </span>
            </div>
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--ic-elevated)]">
              <div
                className={`h-full rounded-full ${(storagePercent ?? 0) >= 85 ? 'bg-[#EF4444]' : (storagePercent ?? 0) >= 70 ? 'bg-[#F59E0B]' : 'bg-[#3B82F6]'}`}
                style={{ width: `${Math.min(100, Math.max(0, storagePercent ?? 0))}%` }}
              />
            </div>
          </div>
        </div>

        {(prometheusConnected !== undefined || zabbixConnected !== undefined) && (
          <div className="mt-3 flex flex-wrap items-center gap-1.5 border-t border-[var(--ic-border)]/70 pt-2.5 text-[10px]">
            <span className={`rounded-md px-1.5 py-0.5 font-semibold ${prometheusConnected ? 'bg-[#10B981]/15 text-[#10B981]' : 'bg-[var(--ic-elevated)] text-[var(--ic-muted)]'}`}>
              Prom: {prometheusConnected ? 'OK' : 'Pend.'}
            </span>
            <span className={`rounded-md px-1.5 py-0.5 font-semibold ${zabbixConnected ? 'bg-[#10B981]/15 text-[#10B981]' : 'bg-[var(--ic-elevated)] text-[var(--ic-muted)]'}`}>
              Zbx: {zabbixConnected ? 'OK' : 'Pend.'}
            </span>
          </div>
        )}
      </div>
    </section>
  );
}
