import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertTriangle,
  ArrowDown,
  ArrowUp,
  ChevronRight,
  Clock,
  Copy,
  Pause,
  PauseCircle,
  Play,
  Server,
  ShieldOff,
  Terminal,
  Trash2,
} from 'lucide-react';
import { agentsService } from '../../services/agentsService';
import { formatRelativeTimeEs, useAutoRefresh } from '../../store/AutoRefreshContext';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import type { HostListItemDto, HostStatus } from '../../types/api';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  ErrorState,
  FilterPanel,
  LoadingState,
  NocStatusStrip,
  PageHeader,
  Pagination,
  ResponsiveModal,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
} from '../../components/common';

const HOST_STATUS_LABEL = ['Desconocido', 'En línea', 'Desconectado', 'Advertencia', 'Crítico', 'Deshabilitado'];

const LINUX_UNINSTALL_CMD =
  'sudo systemctl stop infracontrol-agent 2>/dev/null || true; sudo systemctl disable infracontrol-agent 2>/dev/null || true; sudo rm -f /etc/systemd/system/infracontrol-agent.service /usr/local/bin/infracontrol-agent; sudo rm -rf /etc/infracontrol /var/log/infracontrol; sudo systemctl daemon-reload 2>/dev/null || true';

const WINDOWS_UNINSTALL_CMD =
  'Stop-Service InfrastructureControlAgent -Force -ErrorAction SilentlyContinue; sc.exe delete InfrastructureControlAgent; Remove-Item -Recurse -Force "$env:ProgramFiles\\InfraControlAgent", "C:\\ProgramData\\InfraControl" -ErrorAction SilentlyContinue';

function MetricBarCell({ value, warnAt = 75, critAt = 88 }: { value?: number | null; warnAt?: number; critAt?: number }) {
  if (value === null || value === undefined) {
    return <span className="font-mono text-xs text-[var(--ic-muted)]">—</span>;
  }
  const pct = Math.min(100, Math.max(0, value));
  const barColor = pct >= critAt ? 'bg-[#EF4444]' : pct >= warnAt ? 'bg-[#F59E0B]' : 'bg-[#3B82F6]';
  return (
    <div className="min-w-[104px] space-y-1">
      <div className="flex items-center justify-between font-mono text-[11px] tabular-nums">
        <span className="font-semibold text-[var(--ic-text)]">{pct.toFixed(1)}%</span>
      </div>
      <div className="h-2 w-full overflow-hidden rounded-sm bg-[var(--ic-elevated)]">
        <div className={`h-full transition-all duration-300 ${barColor}`} style={{ width: `${pct}%` }} />
      </div>
    </div>
  );
}

function MonitorStatusGlyph({ status }: { status: HostStatus }) {
  if (status === 1) {
    return (
      <span title="Arriba / En línea" className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-[#10B981] text-white shadow-sm">
        <ArrowUp className="h-3.5 w-3.5 stroke-[2.5]" />
      </span>
    );
  }
  if (status === 3) {
    return (
      <span title="Problema / Advertencia" className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-[#EAB308] text-slate-950 shadow-sm">
        <AlertTriangle className="h-3.5 w-3.5" />
      </span>
    );
  }
  if (status === 5) {
    return (
      <span title="Deshabilitado / Mantenimiento" className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-slate-500/30 text-[var(--ic-muted)] border border-[var(--ic-border)]">
        <Pause className="h-3 w-3" />
      </span>
    );
  }
  if (status === 2 || status === 4) {
    return (
      <span title={status === 4 ? 'Crítico' : 'Abajo / Desconectado'} className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-[#EF4444] text-white shadow-sm">
        <ArrowDown className="h-3.5 w-3.5 stroke-[2.5]" />
      </span>
    );
  }
  return (
    <span title="Pendiente" className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-[var(--ic-elevated)] text-[var(--ic-muted)] border border-[var(--ic-border)]">
      <Clock className="h-3 w-3" />
    </span>
  );
}

export function HostsPage() {
  const navigate = useNavigate();
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const { nowTick } = useAutoRefresh();
  const canUpdate = hasPermission('infrastructure.update');
  const canDelete = hasPermission('infrastructure.delete');
  const qc = useQueryClient();

  const [search, setSearch] = useState('');
  const [osFamily, setOsFamily] = useState('');
  const [status, setStatus] = useState<HostStatus | ''>('');
  const [page, setPage] = useState(1);
  const [deletingHost, setDeletingHost] = useState<HostListItemDto | null>(null);
  const [togglingHost, setTogglingHost] = useState<HostListItemDto | null>(null);
  const [guideOpen, setGuideOpen] = useState(false);

  const hostsQuery = useQuery({
    queryKey: ['hosts', search, osFamily, status, page],
    queryFn: () =>
      agentsService.getHosts({
        search: search || undefined,
        osFamily: osFamily || undefined,
        status: status === '' ? undefined : status,
        page,
        pageSize: 20,
      }),
  });

  // Unfiltered count snapshot for accurate NOC status circle counts
  const nocSummaryQuery = useQuery({
    queryKey: ['hosts', 'noc-summary'],
    queryFn: () => agentsService.getHosts({ page: 1, pageSize: 100 }),
    staleTime: 15_000,
  });

  const toggleHostMut = useMutation({
    mutationFn: ({ id, enabled }: { id: string; enabled: boolean }) => agentsService.setHostEnabled(id, enabled),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['hosts'] });
      void qc.invalidateQueries({ queryKey: ['agents'] });
      void qc.invalidateQueries({ queryKey: ['fleet'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setTogglingHost(null);
      pushToast({
        title: res.enabled ? 'Servidor habilitado nuevamente' : 'Servidor deshabilitado (modo mantenimiento)',
        message: res.enabled
          ? 'El monitoreo y las reglas de alerta volverán a evaluarse.'
          : 'Se detuvieron las alertas de desconexión para este servidor conservando su historial.',
        tone: res.enabled ? 'success' : 'info',
      });
    },
    onError: () => {
      setTogglingHost(null);
      pushToast({ title: 'No se pudo cambiar el estado del servidor', tone: 'critical' });
    },
  });

  const deleteHostMut = useMutation({
    mutationFn: agentsService.deleteHost,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['hosts'] });
      void qc.invalidateQueries({ queryKey: ['agents'] });
      void qc.invalidateQueries({ queryKey: ['fleet'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setDeletingHost(null);
      pushToast({ title: 'Servidor quitado del inventario', tone: 'info' });
    },
    onError: () => {
      setDeletingHost(null);
      pushToast({ title: 'No se pudo quitar el servidor', tone: 'critical' });
    },
  });

  const items = hostsQuery.data?.items || [];
  const allSnapshot = nocSummaryQuery.data?.items || items;
  const totalCount = nocSummaryQuery.data?.totalCount ?? hostsQuery.data?.totalCount ?? 0;

  const onlineCount = allSnapshot.filter((h) => h.status === 1).length;
  const downCount = allSnapshot.filter((h) => h.status === 2).length;
  const warningCount = allSnapshot.filter((h) => h.status === 3).length;
  const criticalCount = allSnapshot.filter((h) => h.status === 4).length;
  const disabledCount = allSnapshot.filter((h) => h.status === 5).length;
  const pendingCount = allSnapshot.filter((h) => h.status === 0).length;
  const avgAvailability = totalCount > 0 ? Math.round(((totalCount - downCount - criticalCount) / totalCount) * 100) : 100;

  const copyText = async (label: string, text: string) => {
    await navigator.clipboard.writeText(text);
    pushToast({ title: `${label} copiado`, tone: 'success' });
  };

  return (
    <div className="space-y-6">
      <PageHeader
        title="Estado del monitor · Servidores"
        description="Supervisión 24/7 con telemetría en vivo de CPU, Memoria, Disco, último sondeo y control de baja"
        badges={<StatusBadge label={`${totalCount} monitores`} tone="info" />}
        actions={
          <button type="button" onClick={() => setGuideOpen(true)} className="ic-btn-secondary">
            <ShieldOff className="h-4 w-4 text-amber-400" />
            Cómo quitar o deshabilitar
          </button>
        }
      />

      {/* Franja NOC estilo Site24x7 con filtros interactivos por clic */}
      <NocStatusStrip
        totalMonitors={totalCount}
        downCount={downCount}
        criticalCount={criticalCount}
        warningCount={warningCount}
        upCount={onlineCount}
        anomaliesCount={criticalCount + warningCount}
        maintenanceCount={disabledCount}
        pendingCount={pendingCount}
        availabilityPercent={avgAvailability}
        activeFilter={status}
        onSelectStatus={(next) => {
          setStatus(next);
          setPage(1);
        }}
      />

      <FilterPanel
        onReset={() => {
          setSearch('');
          setOsFamily('');
          setStatus('');
          setPage(1);
          void hostsQuery.refetch();
        }}
      >
        <SearchBar value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Buscar nombre del monitor, IP o grupo..." />
        <select value={osFamily} onChange={(e) => { setOsFamily(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todos los SO</option>
          <option value="Windows">Windows</option>
          <option value="Linux">Linux</option>
        </select>
        <select
          value={status === '' ? '' : String(status)}
          onChange={(e) => {
            setStatus(e.target.value === '' ? '' : (Number(e.target.value) as HostStatus));
            setPage(1);
          }}
          className="ic-select"
        >
          <option value="">Todos los estados</option>
          {HOST_STATUS_LABEL.map((l, i) => <option key={l} value={i}>{l}</option>)}
        </select>
      </FilterPanel>

      {hostsQuery.isLoading ? (
        <LoadingState message="Cargando estado de monitores..." />
      ) : hostsQuery.isError ? (
        <ErrorState message="No se pudo cargar el listado de servidores." onRetry={() => void hostsQuery.refetch()} />
      ) : (
        <DashboardCard
          title="Monitores de Servidor"
          subtitle="Haz clic en un servidor para ver su ficha completa o administra su estado"
          actions={<Server className="h-4 w-4 text-[#60A5FA]" />}
        >
          <ResponsiveTable
            data={items}
            keyExtractor={(h) => h.id}
            emptyTitle="Sin servidores registrados"
            emptyDescription="Despliega el agente Linux o Windows desde el módulo Agentes para monitorear servidores en tiempo real."
            columns={[
              {
                key: 'name',
                header: 'Nombre del monitor',
                render: (h) => (
                  <div className="flex items-start gap-3">
                    <div className="mt-0.5">
                      <MonitorStatusGlyph status={h.status} />
                    </div>
                    <div className="min-w-0">
                      <button
                        type="button"
                        onClick={() => navigate(`/hosts/${h.id}`)}
                        className="text-left font-semibold text-[#60A5FA] hover:underline"
                      >
                        {h.hostname}
                      </button>
                      <div className="mt-1 flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--ic-muted)]">
                        <span>{h.osName || h.osFamily || 'Pendiente'}</span>
                        <span className="opacity-40">|</span>
                        <span className="font-mono">{h.ipAddress || '—'}</span>
                        <span className="opacity-40">|</span>
                        <span>{h.cpuCores ? `${h.cpuCores} vCPU` : '—'}</span>
                        <span className="rounded border border-[var(--ic-border)] bg-[var(--ic-elevated)] px-1.5 py-0 text-[10px] font-medium text-[var(--ic-text)]">
                          {h.groupName || 'DEFAULT'}
                        </span>
                      </div>
                    </div>
                  </div>
                ),
              },
              {
                key: 'cpu',
                header: 'CPU (%)',
                render: (h) => <MetricBarCell value={h.cpuUsagePercent} warnAt={70} critAt={85} />,
              },
              {
                key: 'ram',
                header: 'Memoria (%)',
                render: (h) => <MetricBarCell value={h.ramUsagePercent} warnAt={75} critAt={90} />,
              },
              {
                key: 'disk',
                header: 'Disk (%)',
                render: (h) => <MetricBarCell value={h.diskUsagePercent} warnAt={75} critAt={85} />,
              },
              {
                key: 'poll',
                header: 'Último sondeo',
                render: (h) => (
                  <div title={h.lastCommunicationAtUtc ? new Date(h.lastCommunicationAtUtc).toISOString() : 'Sin reporte'}>
                    <p className="text-xs font-medium text-[var(--ic-text)]">
                      {formatRelativeTimeEs(h.lastCommunicationAtUtc, nowTick)}
                    </p>
                    <p className="font-mono text-[10px] text-[var(--ic-muted)]">
                      {h.status === 5 ? 'Mantenimiento' : h.agentVersion ? `v${h.agentVersion}` : HOST_STATUS_LABEL[h.status]}
                    </p>
                  </div>
                ),
              },
              {
                key: 'open',
                header: 'Acciones',
                render: (h) => (
                  <div className="flex flex-wrap items-center gap-1.5">
                    <button type="button" onClick={() => navigate(`/hosts/${h.id}`)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
                      Ver ficha
                      <ChevronRight className="h-3.5 w-3.5" />
                    </button>
                    {canUpdate && (
                      <button
                        type="button"
                        onClick={() => setTogglingHost(h)}
                        title={h.status === 5 ? 'Habilitar servidor' : 'Deshabilitar servidor temporalmente'}
                        className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                      >
                        {h.status === 5 ? (
                          <>
                            <Play className="h-3.5 w-3.5 text-emerald-400" />
                            Habilitar
                          </>
                        ) : (
                          <>
                            <PauseCircle className="h-3.5 w-3.5 text-amber-400" />
                            Deshabilitar
                          </>
                        )}
                      </button>
                    )}
                    {canDelete && (
                      <button
                        type="button"
                        onClick={() => setDeletingHost(h)}
                        title="Quitar servidor del inventario"
                        className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    )}
                  </div>
                ),
              },
            ]}
          />
          {hostsQuery.data && (
            <div className="mt-4">
              <Pagination page={hostsQuery.data.page} totalPages={hostsQuery.data.totalPages} totalCount={hostsQuery.data.totalCount} onPageChange={setPage} />
            </div>
          )}
        </DashboardCard>
      )}

      <ConfirmDialog
        open={Boolean(togglingHost)}
        title={togglingHost?.status === 5 ? 'Habilitar servidor' : 'Deshabilitar servidor'}
        message={
          togglingHost?.status === 5
            ? `¿Deseas volver a habilitar "${togglingHost.hostname}" para reanudar su monitoreo y reglas de alerta?`
            : `¿Deseas deshabilitar "${togglingHost?.hostname || ''}" (modo mantenimiento)? Se suprimirán nuevas alertas y se resolverán alertas abiertas sin borrar su historial.`
        }
        confirmLabel={togglingHost?.status === 5 ? 'Habilitar' : 'Deshabilitar'}
        tone={togglingHost?.status === 5 ? 'primary' : 'danger'}
        isPending={toggleHostMut.isPending}
        onConfirm={() => togglingHost && toggleHostMut.mutate({ id: togglingHost.id, enabled: togglingHost.status === 5 })}
        onCancel={() => setTogglingHost(null)}
      />

      <ConfirmDialog
        open={Boolean(deletingHost)}
        title="Quitar servidor del inventario"
        message={`¿Deseas quitar definitivamente "${deletingHost?.hostname || ''}" del inventario? Se revocará su agente vinculado y se cerrarán sus alertas. Si el agente sigue corriendo en esa VM, ejecuta también los comandos de desinstalación de la guía.`}
        confirmLabel="Quitar servidor"
        isPending={deleteHostMut.isPending}
        onConfirm={() => deletingHost && deleteHostMut.mutate(deletingHost.id)}
        onCancel={() => setDeletingHost(null)}
      />

      <ResponsiveModal
        open={guideOpen}
        title="Baja, deshabilitación y desinstalación de servidores"
        subtitle="Elige entre pausar el monitoreo temporalmente o retirar por completo un servidor y su agente"
        onClose={() => setGuideOpen(false)}
        maxWidth="max-w-2xl"
      >
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/8 p-3.5 space-y-1.5">
              <div className="flex items-center gap-2 text-xs font-semibold text-amber-300">
                <PauseCircle className="h-4 w-4" />
                Opción A: Deshabilitar (Mantenimiento)
              </div>
              <p className="text-xs text-[var(--ic-muted)]">
                Úsalo cuando apagarás una VM temporalmente o realizarás mantenimiento. Detiene alertas de desconexión, consumo y conserva todo el historial. Puedes reactivarlo con un clic desde <strong>Habilitar</strong>.
              </p>
            </div>
            <div className="rounded-xl border border-rose-500/30 bg-rose-500/8 p-3.5 space-y-1.5">
              <div className="flex items-center gap-2 text-xs font-semibold text-rose-300">
                <Trash2 className="h-4 w-4" />
                Opción B: Quitar servidor definitivamente
              </div>
              <p className="text-xs text-[var(--ic-muted)]">
                Usa el botón de papelera en esta tabla (o <strong>Quitar servidor</strong> dentro de su ficha). Revoca las credenciales del agente en el backend para que no vuelva a reportar.
              </p>
            </div>
          </div>

          <AlertCard
            severity="info"
            title="Paso final en la VM: Desinstalar el servicio local del agente"
            message="Para liberar disco y detener el servicio en segundo plano dentro del propio servidor retirado, ejecuta el comando correspondiente a su sistema operativo."
          />

          <div className="space-y-1.5">
            <div className="flex items-center justify-between text-xs font-semibold">
              <span className="inline-flex items-center gap-1.5"><Terminal className="h-3.5 w-3.5 text-emerald-400" /> Desinstalar agente en Linux</span>
              <button type="button" onClick={() => void copyText('Comando Linux', LINUX_UNINSTALL_CMD)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                <Copy className="h-3.5 w-3.5" />
                Copiar
              </button>
            </div>
            <pre className="overflow-x-auto rounded-lg border border-[var(--ic-border)] bg-[#080D18] p-2.5 font-mono text-[11px] text-slate-200">{LINUX_UNINSTALL_CMD}</pre>
          </div>

          <div className="space-y-1.5">
            <div className="flex items-center justify-between text-xs font-semibold">
              <span className="inline-flex items-center gap-1.5"><Terminal className="h-3.5 w-3.5 text-sky-400" /> Desinstalar agente en Windows PowerShell (Administrador)</span>
              <button type="button" onClick={() => void copyText('Comando Windows', WINDOWS_UNINSTALL_CMD)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                <Copy className="h-3.5 w-3.5" />
                Copiar
              </button>
            </div>
            <pre className="overflow-x-auto rounded-lg border border-[var(--ic-border)] bg-[#080D18] p-2.5 font-mono text-[11px] text-slate-200">{WINDOWS_UNINSTALL_CMD}</pre>
          </div>
        </div>
      </ResponsiveModal>
    </div>
  );
}
