import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Legend,
  Line,
  LineChart,
  Pie,
  PieChart,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import {
  Activity,
  AlertTriangle,
  ArrowUpRight,
  Bell,
  Boxes,
  CheckCircle2,
  Cpu,
  Globe,
  HardDrive,
  MemoryStick,
  Network,
  Server,
  ShieldAlert,
  Terminal,
} from 'lucide-react';
import { monitoringService } from '../../services/monitoringService';
import { adminService } from '../../services/adminService';
import { agentsService } from '../../services/agentsService';
import { operationsAndReportsService } from '../../services/operationsAndReportsService';
import { useAuth } from '../../store/AuthContext';
import { useWorkspaceFilter } from '../../store/WorkspaceFilterContext';
import type { DashboardSummaryDto } from '../../types/api';
import {
  AlertCard,
  ChartCard,
  DashboardCard,
  EmptyState,
  ErrorState,
  FilterPanel,
  IC_CHART_TOOLTIP_STYLE,
  KpiCard,
  LoadingSkeleton,
  NocStatusStrip,
  PageHeader,
  SeverityBadge,
  StatusBadge,
  StatusIndicator,
} from '../../components/common';

function formatBytes(bytes: number): string {
  if (!bytes) return '0 GB';
  const gb = bytes / (1024 * 1024 * 1024);
  if (gb >= 1024) return `${(gb / 1024).toFixed(2)} TB`;
  return `${gb.toFixed(1)} GB`;
}

function formatShortTime(iso: string): string {
  try {
    return new Date(iso).toISOString().slice(11, 16);
  } catch {
    return iso;
  }
}

const OP_STATUS_LABELS: Record<string, string> = {
  Pending: 'Pendiente',
  WaitingApproval: 'Esperando aprobación',
  Approved: 'Aprobada',
  Queued: 'En cola',
  Running: 'Ejecutando',
  Completed: 'Completada',
  Failed: 'Fallida',
  Rejected: 'Rechazada',
  Cancelled: 'Cancelada',
};
const HOST_STATUS_LABELS = ['Desconocido', 'En línea', 'Desconectado', 'Advertencia', 'Crítico', 'Mantenimiento'];

export function DashboardPage() {
  const { subscribeSignalR, signalrConnected, hasPermission } = useAuth();
  const { selectedProjectId, setSelectedProjectId } = useWorkspaceFilter();
  const qc = useQueryClient();

  const [environmentId, setEnvironmentId] = useState('');
  const [provider, setProvider] = useState('');
  const [group, setGroup] = useState('');
  const [hours, setHours] = useState(24);

  const projectsQuery = useQuery({ queryKey: ['infra', 'projects'], queryFn: adminService.getProjects });
  const envsQuery = useQuery({
    queryKey: ['infra', 'envs', selectedProjectId],
    queryFn: () => adminService.getEnvironments(selectedProjectId || undefined),
  });

  const summaryQuery = useQuery({
    queryKey: ['dashboard', 'summary', selectedProjectId, environmentId, provider, group],
    queryFn: () =>
      monitoringService.getDashboardSummary({
        projectId: selectedProjectId || undefined,
        environmentId: environmentId || undefined,
        provider: provider || undefined,
        group: group || undefined,
      }),
    placeholderData: keepPreviousData,
    staleTime: 20_000,
    refetchInterval: 30_000,
  });

  const chartsQuery = useQuery({
    queryKey: ['dashboard', 'charts', hours],
    queryFn: () => monitoringService.getDashboardCharts(hours),
    placeholderData: keepPreviousData,
    staleTime: 20_000,
    refetchInterval: 60_000,
  });

  const recentAlertsQuery = useQuery({
    queryKey: ['dashboard', 'recent-alerts'],
    queryFn: () => monitoringService.getAlerts({ page: 1, pageSize: 5 }),
    enabled: hasPermission('alerts.view'),
  });

  const activeIncidentsQuery = useQuery({
    queryKey: ['dashboard', 'active-incidents'],
    queryFn: () => monitoringService.getIncidents({ page: 1, pageSize: 5 }),
    enabled: hasPermission('alerts.view'),
  });

  const hostsQuery = useQuery({
    queryKey: ['dashboard', 'hosts-fleet'],
    queryFn: () => agentsService.getHosts({ page: 1, pageSize: 100 }),
    enabled: hasPermission('infrastructure.view'),
  });

  const recentOpsQuery = useQuery({
    queryKey: ['dashboard', 'recent-ops'],
    queryFn: () => operationsAndReportsService.getOperations({ page: 1, pageSize: 5 }),
  });

  useEffect(() => {
    const unsubDash = subscribeSignalR<DashboardSummaryDto>('DashboardUpdated', (payload) => {
      if (!selectedProjectId && !environmentId && !provider && !group) {
        qc.setQueryData(['dashboard', 'summary', '', '', '', ''], payload);
      } else {
        void qc.invalidateQueries({ queryKey: ['dashboard', 'summary'] });
      }
    });
    const unsubAlert = subscribeSignalR('AlertTriggered', () => {
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
    });
    const unsubOp = subscribeSignalR('OperationUpdated', () => {
      void qc.invalidateQueries({ queryKey: ['dashboard', 'recent-ops'] });
    });
    return () => {
      unsubDash();
      unsubAlert();
      unsubOp();
    };
  }, [subscribeSignalR, qc, selectedProjectId, environmentId, provider, group]);

  const s = summaryQuery.data;
  const charts = chartsQuery.data;

  const hosts = hostsQuery.data?.items || [];

  const troubledHosts = useMemo(
    () => hosts.filter((h) => h.status === 2 || h.status === 3 || h.status === 4).slice(0, 5),
    [hosts],
  );

  const osDistribution = useMemo(() => {
    if (!s) return [];
    const win = s.windowsServers;
    const lin = s.linuxServers;
    const other = Math.max(0, s.totalServers - win - lin);
    const items = [
      { name: 'Windows', value: win, color: '#3B82F6' },
      { name: 'Linux', value: lin, color: '#10B981' },
    ];
    if (other > 0) items.push({ name: 'Otro / Pendiente', value: other, color: '#94A3B8' });
    return items.filter((d) => d.value > 0);
  }, [s]);

  const infraPowerState = useMemo(() => {
    if (!s) return [];
    const items = [
      { name: 'Encendidas', value: s.runningMachines, color: '#10B981' },
      { name: 'Apagadas', value: s.stoppedMachines, color: '#F59E0B' },
      { name: 'Desconectados', value: s.disconnectedServers, color: '#EF4444' },
    ];
    return items.filter((d) => d.value > 0);
  }, [s]);

  const providerDistribution = useMemo(() => {
    const counts = new Map<string, number>();
    hosts.forEach((h) => {
      const key = h.hostType || 'Agente / Físico';
      counts.set(key, (counts.get(key) || 0) + 1);
    });
    return Array.from(counts.entries()).map(([name, count]) => ({ name, count }));
  }, [hosts]);

  if (summaryQuery.isLoading) {
    return <LoadingSkeleton rows={5} />;
  }

  if (summaryQuery.isError || !s) {
    return (
      <ErrorState
        message="No se pudo obtener el resumen ejecutivo desde el backend."
        onRetry={() => void summaryQuery.refetch()}
      />
    );
  }

  const availableServers = Math.max(0, s.totalServers - s.disconnectedServers);
  const storagePercent =
    s.totalStorageBytes > 0 ? Math.round((s.usedStorageBytes / s.totalStorageBytes) * 100) : null;

  const timeRangeSelector = (
    <div className="inline-flex rounded-lg border border-[var(--ic-border)] bg-[var(--ic-surface)] p-0.5 text-[11px]">
      {[
        { h: 1, label: '1h' },
        { h: 6, label: '6h' },
        { h: 24, label: '24h' },
        { h: 72, label: '72h' },
      ].map((opt) => (
        <button
          key={opt.h}
          type="button"
          onClick={() => setHours(opt.h)}
          className={`rounded-md px-2 py-1 font-semibold transition ${
            hours === opt.h
              ? 'bg-[#3B82F6] text-white'
              : 'text-[var(--ic-muted)] hover:text-[var(--ic-text)]'
          }`}
        >
          {opt.label}
        </button>
      ))}
    </div>
  );

  return (
    <div className="space-y-6">
      {/* Encabezado Ejecutivo */}
      <PageHeader
        title="Observabilidad Empresarial 24/7"
        description={`Telemetría consolidada en UTC: ${new Date(s.generatedAtUtc).toISOString().replace('T', ' ').slice(0, 19)}`}
        badges={
          <>
            <StatusIndicator
              label={s.prometheusConnected ? 'Prometheus OK' : 'Prometheus pendiente'}
              tone={s.prometheusConnected ? 'success' : 'warning'}
            />
            <StatusIndicator
              label={s.zabbixConnected ? 'Zabbix OK' : 'Zabbix pendiente'}
              tone={s.zabbixConnected ? 'success' : 'warning'}
            />
            <StatusIndicator
              label={signalrConnected ? 'SignalR en vivo' : 'SignalR reconectando'}
              tone={signalrConnected ? 'info' : 'neutral'}
              pulse={signalrConnected}
            />
          </>
        }
        actions={timeRangeSelector}
      />

      {s.monitoringNote && (
        <AlertCard title="Estado de motores de monitoreo" message={s.monitoringNote} severity="info" />
      )}

      {/* Franja NOC de Estado del Monitor (estilo Site24x7) */}
      <NocStatusStrip
        totalMonitors={s.totalServers}
        downCount={s.disconnectedServers}
        criticalCount={s.criticalServers}
        warningCount={hosts.filter((h) => h.status === 3).length}
        upCount={hosts.length > 0 ? hosts.filter((h) => h.status === 1).length : availableServers}
        anomaliesCount={s.activeAlerts}
        maintenanceCount={hosts.filter((h) => h.status === 5).length}
        pendingCount={hosts.filter((h) => h.status === 0).length}
        vmsCount={s.totalVirtualMachines}
        workloadsCount={s.dockerContainers + s.iisSites}
        availabilityPercent={s.availabilityPercent}
        storagePercent={storagePercent}
        prometheusConnected={s.prometheusConnected}
        zabbixConnected={s.zabbixConnected}
      />

      {/* Filtros transversales */}
      <FilterPanel
        onReset={() => {
          setSelectedProjectId('');
          setEnvironmentId('');
          setProvider('');
          setGroup('');
          setHours(24);
          void summaryQuery.refetch();
          void chartsQuery.refetch();
        }}
      >
        <select
          value={selectedProjectId}
          onChange={(e) => {
            setSelectedProjectId(e.target.value);
            setEnvironmentId('');
          }}
          className="ic-select"
        >
          <option value="">Todos los proyectos</option>
          {(projectsQuery.data || []).map((p) => (
            <option key={p.id} value={p.id}>
              {p.name} ({p.code})
            </option>
          ))}
        </select>

        <select
          value={environmentId}
          onChange={(e) => setEnvironmentId(e.target.value)}
          className="ic-select"
        >
          <option value="">Todos los entornos</option>
          {(envsQuery.data || []).map((env) => (
            <option key={env.id} value={env.id}>
              {env.name}
            </option>
          ))}
        </select>

        <select
          value={provider}
          onChange={(e) => setProvider(e.target.value)}
          className="ic-select"
        >
          <option value="">Todos los proveedores</option>
          <option value="azure">Microsoft Azure</option>
          <option value="aws">Amazon Web Services (EC2)</option>
          <option value="hyperv">Microsoft Hyper-V</option>
          <option value="vmware">VMware vSphere</option>
          <option value="proxmox">Proxmox VE</option>
          <option value="kvm">KVM / QEMU</option>
          <option value="windows">Windows Server</option>
          <option value="linux">Linux</option>
          <option value="docker">Docker</option>
        </select>

        <input
          type="text"
          value={group}
          onChange={(e) => setGroup(e.target.value)}
          placeholder="Filtrar por grupo (ej. PRODUCCION)"
          className="ic-input sm:w-56"
        />
      </FilterPanel>

      {/* PRIMERA SECCIÓN: INDICADORES KPI */}
      <section aria-label="Indicadores KPI" className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <KpiCard
          title="Servidores totales"
          value={s.totalServers}
          hint={`${s.windowsServers} Win · ${s.linuxServers} Linux`}
          icon={<Server className="h-5 w-5" />}
          tone="info"
        />
        <KpiCard
          title="Servidores disponibles"
          value={`${availableServers} / ${s.totalServers}`}
          hint={`${s.availabilityPercent}% disponibilidad`}
          icon={<Activity className="h-5 w-5" />}
          tone={s.disconnectedServers > 0 ? 'warning' : 'success'}
          progressPercent={s.totalServers > 0 ? (availableServers / s.totalServers) * 100 : null}
        />
        <KpiCard
          title="Máquinas virtuales"
          value={s.totalVirtualMachines}
          hint={`${s.runningMachines} encendidas · ${s.stoppedMachines} apagadas`}
          icon={<Cpu className="h-5 w-5" />}
          tone="info"
        />
        <KpiCard
          title="Alertas críticas"
          value={s.activeAlerts}
          hint={`${s.criticalIncidents} incidentes críticos`}
          icon={<ShieldAlert className="h-5 w-5" />}
          tone={s.activeAlerts > 0 || s.criticalIncidents > 0 ? 'danger' : 'success'}
        />
        <KpiCard
          title="CPU global"
          value={s.globalCpuPercent != null ? `${s.globalCpuPercent}%` : 'Sin datos'}
          hint={s.prometheusConnected ? 'Prometheus PromQL' : s.globalCpuPercent != null ? 'Agentes InfraControl en vivo' : 'Conectar Prometheus o agente'}
          icon={<Cpu className="h-5 w-5" />}
          tone={s.globalCpuPercent != null && s.globalCpuPercent > 85 ? 'danger' : 'info'}
          progressPercent={s.globalCpuPercent}
        />
        <KpiCard
          title="RAM global"
          value={s.globalRamPercent != null ? `${s.globalRamPercent}%` : 'Sin datos'}
          hint={s.prometheusConnected ? 'Prometheus PromQL' : s.globalRamPercent != null ? 'Agentes InfraControl en vivo' : 'Conectar Prometheus o agente'}
          icon={<MemoryStick className="h-5 w-5" />}
          tone={s.globalRamPercent != null && s.globalRamPercent > 90 ? 'danger' : 'success'}
          progressPercent={s.globalRamPercent}
        />
        <KpiCard
          title="Almacenamiento"
          value={storagePercent != null ? `${storagePercent}%` : formatBytes(s.usedStorageBytes)}
          hint={`${formatBytes(s.usedStorageBytes)} / ${formatBytes(s.totalStorageBytes)}`}
          icon={<HardDrive className="h-5 w-5" />}
          tone={storagePercent != null && storagePercent > 85 ? 'warning' : 'neutral'}
          progressPercent={storagePercent}
        />
      </section>

      {/* SEGUNDA SECCIÓN: GRÁFICAS DE OBSERVABILIDAD */}
      <section aria-label="Gráficas históricas" className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        <ChartCard
          title="Consumo histórico de CPU (%)"
          subtitle={`Fuente: ${charts?.source || 'Prometheus'} · Ventana ${hours}h`}
          actions={timeRangeSelector}
        >
          {charts && charts.cpuHistory.length > 0 ? (
            <AreaChart data={charts.cpuHistory}>
              <defs>
                <linearGradient id="icCpuGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="5%" stopColor="#3B82F6" stopOpacity={0.38} />
                  <stop offset="95%" stopColor="#3B82F6" stopOpacity={0.02} />
                </linearGradient>
              </defs>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="timestampUtc" tickFormatter={formatShortTime} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis domain={[0, 100]} unit="%" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} formatter={(val: number) => [`${val}%`, 'CPU']} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
              <Area type="monotone" dataKey="value" name="CPU (%)" stroke="#3B82F6" strokeWidth={2} fill="url(#icCpuGrad)" />
            </AreaChart>
          ) : (
            <EmptyState
              title="Sin serie temporal de CPU"
              description="Activa Prometheus y los exporters (Node / Windows Exporter) para visualizar el consumo histórico."
            />
          )}
        </ChartCard>

        <ChartCard
          title="Consumo histórico de Memoria RAM (%)"
          subtitle={`Fuente: ${charts?.source || 'Prometheus'} · Ventana ${hours}h`}
        >
          {charts && charts.ramHistory.length > 0 ? (
            <AreaChart data={charts.ramHistory}>
              <defs>
                <linearGradient id="icRamGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="5%" stopColor="#10B981" stopOpacity={0.35} />
                  <stop offset="95%" stopColor="#10B981" stopOpacity={0.02} />
                </linearGradient>
              </defs>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="timestampUtc" tickFormatter={formatShortTime} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis domain={[0, 100]} unit="%" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} formatter={(val: number) => [`${val}%`, 'RAM']} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
              <Area type="monotone" dataKey="value" name="Memoria RAM (%)" stroke="#10B981" strokeWidth={2} fill="url(#icRamGrad)" />
            </AreaChart>
          ) : (
            <EmptyState
              title="Sin serie temporal de RAM"
              description="Conecta Prometheus para graficar la evolución real de memoria."
            />
          )}
        </ChartCard>

        <ChartCard
          title="Tráfico de red agregado (Mbps)"
          subtitle={s.networkTrafficMbps != null ? `Actual: ${s.networkTrafficMbps} Mbps` : 'Telemetría de interfaces'}
        >
          {charts && charts.networkHistory.length > 0 ? (
            <LineChart data={charts.networkHistory}>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="timestampUtc" tickFormatter={formatShortTime} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis unit=" Mbps" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} formatter={(val: number) => [`${val} Mbps`, 'Tráfico']} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
              <Line type="monotone" dataKey="value" name="Tráfico (Mbps)" stroke="#60A5FA" dot={false} strokeWidth={2.2} />
            </LineChart>
          ) : (
            <EmptyState
              title="Sin histórico de tráfico de red"
              description="Los exporters reportarán las métricas de red al habilitar el perfil de monitoreo."
            />
          )}
        </ChartCard>

        <ChartCard
          title="Disponibilidad SLA (%) e Incidentes"
          subtitle={`Disponibilidad actual: ${s.availabilityPercent}%`}
        >
          {charts && charts.availabilityHistory.length > 0 ? (
            <LineChart data={charts.availabilityHistory}>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="timestampUtc" tickFormatter={formatShortTime} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis domain={[0, 100]} unit="%" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} formatter={(val: number) => [`${val}%`, 'Disponibilidad']} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
              <Line type="monotone" dataKey="value" name="Disponibilidad (%)" stroke="#10B981" dot={false} strokeWidth={2.2} />
            </LineChart>
          ) : (charts?.incidentsBySeverity.length || 0) > 0 ? (
            <BarChart data={charts?.incidentsBySeverity || []}>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="severity" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis allowDecimals={false} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
              <Bar dataKey="count" name="Incidentes reales (PostgreSQL)" fill="#EF4444" radius={[6, 6, 0, 0]} />
            </BarChart>
          ) : (
            <EmptyState
              title="Sin histórico de disponibilidad"
              description="Se mostrará la curva de disponibilidad cuando Prometheus o los heartbeats acumulen muestras."
            />
          )}
        </ChartCard>
      </section>

      {/* TERCERA SECCIÓN: ALERTAS, INCIDENTES, SERVIDORES CON PROBLEMAS Y ÚLTIMAS OPERACIONES */}
      <section aria-label="Actividad operativa en tiempo real" className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        <DashboardCard
          title="Alertas recientes"
          subtitle="Eventos activos o recientes evaluados por el motor 24/7"
          actions={
            <Link to="/alerts" className="inline-flex items-center gap-1 text-xs font-semibold text-[#60A5FA] hover:underline">
              Ver alertas <ArrowUpRight className="h-3.5 w-3.5" />
            </Link>
          }
        >
          {(recentAlertsQuery.data?.items.length || 0) === 0 ? (
            <EmptyState title="Sin alertas recientes" description="No existen alertas registradas actualmente." />
          ) : (
            <div className="space-y-2.5">
              {recentAlertsQuery.data!.items.map((a) => (
                <div key={a.id} className="flex items-start justify-between gap-3 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-3">
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <Bell className="h-3.5 w-3.5 shrink-0 text-[#F59E0B]" />
                      <p className="truncate text-xs font-semibold text-[var(--ic-text)]">{a.ruleName}</p>
                    </div>
                    <p className="mt-1 truncate text-xs text-[var(--ic-muted)]">
                      {a.hostname || a.source} · {a.message}
                    </p>
                  </div>
                  <SeverityBadge severity={a.severity} />
                </div>
              ))}
            </div>
          )}
        </DashboardCard>

        <DashboardCard
          title="Incidentes activos"
          subtitle="Seguimiento de incidentes con severidad y responsable"
          actions={
            <Link to="/incidents" className="inline-flex items-center gap-1 text-xs font-semibold text-[#60A5FA] hover:underline">
              Ver incidentes <ArrowUpRight className="h-3.5 w-3.5" />
            </Link>
          }
        >
          {(activeIncidentsQuery.data?.items.length || 0) === 0 ? (
            <EmptyState title="Sin incidentes abiertos" description="La infraestructura opera sin incidentes escalados." />
          ) : (
            <div className="space-y-2.5">
              {activeIncidentsQuery.data!.items.map((inc) => (
                <div key={inc.id} className="flex items-start justify-between gap-3 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-3">
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <AlertTriangle className="h-3.5 w-3.5 shrink-0 text-[#EF4444]" />
                      <p className="truncate text-xs font-semibold text-[var(--ic-text)]">{inc.title}</p>
                    </div>
                    <p className="mt-1 truncate text-xs text-[var(--ic-muted)]">
                      Estado: {inc.status} · Responsable: {inc.assignedToUsername || 'Sin asignar'}
                    </p>
                  </div>
                  <SeverityBadge severity={inc.severity} />
                </div>
              ))}
            </div>
          )}
        </DashboardCard>

        <DashboardCard
          title="Servidores con problemas"
          subtitle="Hosts desconectados, en advertencia o en estado crítico"
          actions={
            <Link to="/hosts" className="inline-flex items-center gap-1 text-xs font-semibold text-[#60A5FA] hover:underline">
              Ver flota <ArrowUpRight className="h-3.5 w-3.5" />
            </Link>
          }
        >
          {troubledHosts.length === 0 ? (
            <div className="flex items-center gap-3 rounded-xl border border-[#10B981]/30 bg-[#10B981]/10 p-4 text-xs text-[var(--ic-text)]">
              <CheckCircle2 className="h-5 w-5 shrink-0 text-[#10B981]" />
              <span>Todos los servidores registrados ({s.totalServers}) reportan estado saludable o en espera inicial.</span>
            </div>
          ) : (
            <div className="space-y-2.5">
              {troubledHosts.map((h) => (
                <Link
                  key={h.id}
                  to={`/hosts/${h.id}`}
                  className="flex items-center justify-between gap-3 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-3 transition hover:border-[#3B82F6]/60"
                >
                  <div className="min-w-0">
                    <p className="truncate text-xs font-semibold text-[var(--ic-text)]">{h.hostname}</p>
                    <p className="mt-0.5 truncate font-mono text-[11px] text-[var(--ic-muted)]">
                      {h.ipAddress || 'Sin IP'} · {h.osFamily}
                    </p>
                  </div>
                  <StatusBadge
                    label={HOST_STATUS_LABELS[h.status] || 'Alerta'}
                    tone={h.status === 3 ? 'warning' : 'danger'}
                  />
                </Link>
              ))}
            </div>
          )}
        </DashboardCard>

        <DashboardCard
          title="Últimas operaciones"
          subtitle="Ejecuciones remotas recientes en RabbitMQ y Workers"
          actions={
            <Link to="/operations" className="inline-flex items-center gap-1 text-xs font-semibold text-[#60A5FA] hover:underline">
              Command Center <ArrowUpRight className="h-3.5 w-3.5" />
            </Link>
          }
        >
          {(recentOpsQuery.data?.items.length || 0) === 0 ? (
            <EmptyState title="Sin operaciones encoladas" description="Las acciones ejecutadas desde Command Center aparecerán aquí." />
          ) : (
            <div className="space-y-2.5">
              {recentOpsQuery.data!.items.map((op) => (
                <div key={op.id} className="flex items-center justify-between gap-3 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-3">
                  <div className="min-w-0">
                    <div className="flex items-center gap-2">
                      <Terminal className="h-3.5 w-3.5 shrink-0 text-[#3B82F6]" />
                      <p className="truncate font-mono text-xs font-semibold text-[var(--ic-text)]">{op.operationType}</p>
                    </div>
                    <p className="mt-0.5 truncate text-xs text-[var(--ic-muted)]">
                      {op.targetResourceType} · Solicitó {op.requestedByUsername || 'Sistema'}
                    </p>
                  </div>
                  <StatusBadge
                    label={OP_STATUS_LABELS[op.status] || op.status}
                    tone={
                      op.status === 'Completed'
                        ? 'success'
                        : op.status === 'Failed' || op.status === 'Rejected'
                          ? 'danger'
                          : op.status === 'WaitingApproval'
                            ? 'warning'
                            : 'info'
                    }
                  />
                </div>
              ))}
            </div>
          )}
        </DashboardCard>
      </section>

      {/* CUARTA SECCIÓN: ESTADO DE INFRAESTRUCTURA Y DISTRIBUCIONES REALES */}
      <section aria-label="Distribuciones de infraestructura" className="grid grid-cols-1 gap-5 lg:grid-cols-3">
        <ChartCard
          title="Estado de infraestructura"
          subtitle={`Workloads activos: ${s.dockerContainers} Docker · ${s.iisSites} sitios IIS`}
          height={220}
          footer={
            <div className="flex items-center justify-between">
              <span className="inline-flex items-center gap-1.5">
                <Boxes className="h-3.5 w-3.5 text-[#3B82F6]" /> Contenedores: <strong>{s.dockerContainers}</strong>
              </span>
              <span className="inline-flex items-center gap-1.5">
                <Globe className="h-3.5 w-3.5 text-[#10B981]" /> Sitios IIS: <strong>{s.iisSites}</strong>
              </span>
              <span className="inline-flex items-center gap-1.5">
                <Network className="h-3.5 w-3.5 text-[#60A5FA]" /> Hosts: <strong>{s.virtualizationHosts}</strong>
              </span>
            </div>
          }
        >
          {infraPowerState.length > 0 ? (
            <PieChart>
              <Pie data={infraPowerState} dataKey="value" nameKey="name" innerRadius={50} outerRadius={78} paddingAngle={3}>
                {infraPowerState.map((entry) => (
                  <Cell key={entry.name} fill={entry.color} />
                ))}
              </Pie>
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
            </PieChart>
          ) : (
            <EmptyState title="Sin recursos registrados" description="Registra hosts o hipervisores para ver su distribución de energía." />
          )}
        </ChartCard>

        <ChartCard
          title="Distribución por sistema operativo"
          subtitle={`Total servidores inventariados: ${s.totalServers}`}
          height={220}
        >
          {osDistribution.length > 0 ? (
            <PieChart>
              <Pie data={osDistribution} dataKey="value" nameKey="name" innerRadius={50} outerRadius={78} paddingAngle={3}>
                {osDistribution.map((entry) => (
                  <Cell key={entry.name} fill={entry.color} />
                ))}
              </Pie>
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} />
              <Legend wrapperStyle={{ fontSize: '12px' }} />
            </PieChart>
          ) : (
            <EmptyState title="Sin servidores inventariados" description="Despliega el agente Linux o Windows para poblar la distribución por SO." />
          )}
        </ChartCard>

        <ChartCard
          title="Distribución por proveedor"
          subtitle="Basado en inventario real de hosts y conectores"
          height={220}
        >
          {providerDistribution.length > 0 ? (
            <BarChart data={providerDistribution}>
              <CartesianGrid stroke="var(--ic-border)" strokeDasharray="3 3" opacity={0.45} />
              <XAxis dataKey="name" tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <YAxis allowDecimals={false} tick={{ fontSize: 11, fill: '#94A3B8' }} />
              <Tooltip contentStyle={IC_CHART_TOOLTIP_STYLE} />
              <Bar dataKey="count" name="Recursos" fill="#3B82F6" radius={[6, 6, 0, 0]} />
            </BarChart>
          ) : (
            <EmptyState title="Sin proveedores asignados" description="Registra servidores o conecta Azure, Hyper-V, VMware o Proxmox." />
          )}
        </ChartCard>
      </section>
    </div>
  );
}
