import { useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  ArrowLeft,
  Copy,
  Cpu,
  FolderLock,
  HardDrive,
  Network,
  Package,
  PauseCircle,
  Play,
  RotateCw,
  Server,
  ShieldCheck,
  Terminal,
  Trash2,
} from 'lucide-react';
import { agentsService } from '../../services/agentsService';
import { workloadsService } from '../../services/workloadsService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  ErrorState,
  LoadingState,
  MetricCard,
  PageHeader,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
  Tabs,
} from '../../components/common';

const TABS = [
  { key: 'summary', label: 'Resumen' },
  { key: 'storage', label: 'Almacenamiento' },
  { key: 'network', label: 'Red' },
  { key: 'services', label: 'Servicios' },
  { key: 'software', label: 'Software' },
  { key: 'files', label: 'Archivos' },
  { key: 'iis', label: 'IIS' },
  { key: 'docker', label: 'Docker' },
  { key: 'agent', label: 'Agente y Snapshots' },
] as const;

type TabKey = (typeof TABS)[number]['key'];

export function HostDetailPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams, setSearchParams] = useSearchParams();
  const navigate = useNavigate();
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const qc = useQueryClient();
  const canRestartSvc = hasPermission('services.restart');
  const canUpdate = hasPermission('infrastructure.update');
  const canDelete = hasPermission('infrastructure.delete');
  const initialTab = searchParams.get('tab');
  const validInitialTab = TABS.some((t) => t.key === initialTab) ? (initialTab as TabKey) : 'summary';
  const [tab, setTab] = useState<TabKey>(validInitialTab);
  const [svcSearch, setSvcSearch] = useState('');
  const [svcFilter, setSvcFilter] = useState<'all' | 'active' | 'failed' | 'inactive'>('all');
  const [filePath, setFilePath] = useState('/var/log');
  const [fileFeedback, setFileFeedback] = useState<{ tone: 'info' | 'critical'; msg: string } | null>(null);
  const [confirmToggle, setConfirmToggle] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const query = useQuery({
    queryKey: ['host', id],
    queryFn: () => agentsService.getHostDetail(id!),
    enabled: Boolean(id),
  });

  const allowedRootsQuery = useQuery({
    queryKey: ['host-file-roots', id],
    queryFn: () => workloadsService.getAllowedFileRoots(id!),
    enabled: Boolean(id) && tab === 'files',
  });

  const restartSvcMut = useMutation({
    mutationFn: (serviceName: string) => workloadsService.restartService(id!, serviceName),
    onSuccess: (res) => setFileFeedback({ tone: 'info', msg: res.message }),
  });

  const listFilesMut = useMutation({
    mutationFn: () => workloadsService.requestDirectoryList(id!, filePath),
    onSuccess: (res) => setFileFeedback({ tone: 'info', msg: `${res.message} (ID: ${res.operationId})` }),
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setFileFeedback({ tone: 'critical', msg: e.response?.data?.message || 'Ruta bloqueada por política de seguridad.' });
    },
  });

  const toggleHostMut = useMutation({
    mutationFn: (enabled: boolean) => agentsService.setHostEnabled(id!, enabled),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['host', id] });
      void qc.invalidateQueries({ queryKey: ['hosts'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setConfirmToggle(false);
      pushToast({
        title: res.enabled ? 'Servidor habilitado' : 'Servidor deshabilitado (mantenimiento)',
        tone: res.enabled ? 'success' : 'info',
      });
    },
  });

  const deleteHostMut = useMutation({
    mutationFn: () => agentsService.deleteHost(id!),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['hosts'] });
      void qc.invalidateQueries({ queryKey: ['agents'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setConfirmDelete(false);
      pushToast({ title: 'Servidor retirado del inventario', tone: 'info' });
      navigate('/hosts');
    },
  });

  if (query.isLoading) return <LoadingState message="Cargando ficha del servidor..." />;
  if (query.isError || !query.data) return <ErrorState message="No se pudo cargar la ficha del servidor." onRetry={() => void query.refetch()} />;

  const h = query.data;
  const isDisabled = h.status === 5;
  const statusLabel = ['Desconocido', 'En línea', 'Desconectado', 'Advertencia', 'Crítico', 'Deshabilitado'][h.status] ?? 'Desconocido';
  const statusTone = h.status === 1 ? 'success' : h.status === 3 || h.status === 5 ? 'warning' : h.status === 2 || h.status === 4 ? 'danger' : 'neutral';

  const copyText = async (txt: string, title = 'Copiado al portapapeles') => {
    await navigator.clipboard.writeText(txt);
    pushToast({ title, tone: 'success' });
  };

  return (
    <div className="space-y-6">
      <div className="space-y-2">
        <Link to="/hosts" className="inline-flex items-center gap-1.5 text-xs font-medium text-[#60A5FA] hover:underline">
          <ArrowLeft className="h-3.5 w-3.5" />
          Volver a servidores
        </Link>
        <PageHeader
          title={h.hostname}
          description={`${h.ipAddress || 'Sin IP'} · ${h.operatingSystem?.distributionOrEdition || 'SO pendiente'} · Grupo ${h.groupName || 'DEFAULT'}`}
          badges={<StatusBadge label={statusLabel} tone={statusTone} />}
          actions={
            <>
              {canUpdate && (
                <button type="button" onClick={() => setConfirmToggle(true)} className="ic-btn-secondary">
                  {isDisabled ? <Play className="h-4 w-4 text-emerald-400" /> : <PauseCircle className="h-4 w-4 text-amber-400" />}
                  {isDisabled ? 'Habilitar servidor' : 'Deshabilitar'}
                </button>
              )}
              {canDelete && (
                <button type="button" onClick={() => setConfirmDelete(true)} className="ic-btn-danger">
                  <Trash2 className="h-4 w-4" />
                  Quitar servidor
                </button>
              )}
            </>
          }
        />
      </div>

      {isDisabled && (
        <AlertCard
          severity="warning"
          title="Servidor deshabilitado (modo mantenimiento)"
          message="Las alertas de desconexión y umbrales están pausadas para este equipo. Usa 'Habilitar servidor' para reanudar el monitoreo activo."
        />
      )}

      <Tabs
        activeKey={tab}
        onChange={(nextTab) => {
          setTab(nextTab);
          setSearchParams(nextTab === 'summary' ? {} : { tab: nextTab }, { replace: true });
        }}
        items={TABS.map((t) => ({ key: t.key, label: t.label }))}
      />

      {tab === 'summary' && (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <MetricCard title="Procesador" value={h.cpuCores ? `${h.cpuCores} núcleos` : '—'} hint={h.cpuModel || 'Pendiente'} icon={<Cpu className="h-5 w-5" />} />
            <MetricCard title="Memoria RAM" value={h.totalMemoryMb ? `${(h.totalMemoryMb / 1024).toFixed(1)} GB` : '—'} hint={`${h.totalMemoryMb || 0} MB totales`} icon={<Server className="h-5 w-5" />} />
            <MetricCard title="Discos / NICs" value={`${h.disks.length} / ${h.networkInterfaces.length}`} hint="Unidades e interfaces" icon={<HardDrive className="h-5 w-5" />} />
            <MetricCard title="Servicios / Paquetes" value={`${h.services.length} / ${h.packages.length}`} hint="Inventario recolectado" icon={<Package className="h-5 w-5" />} />
          </div>

          <DashboardCard title="Sistema Operativo" subtitle="Datos recolectados por el agente">
            {h.operatingSystem ? (
              <dl className="grid grid-cols-1 gap-3 text-xs sm:grid-cols-3">
                <div><dt className="text-[var(--ic-muted)]">Familia</dt><dd className="font-semibold">{h.operatingSystem.family}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Edición / Distro</dt><dd className="font-semibold">{h.operatingSystem.distributionOrEdition}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Versión</dt><dd className="font-semibold">{h.operatingSystem.version}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Kernel / Build</dt><dd className="font-mono">{h.operatingSystem.buildOrKernel || '—'}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Arquitectura</dt><dd className="font-semibold uppercase">{h.operatingSystem.architecture}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Dominio</dt><dd className="font-semibold">{h.operatingSystem.domainOrWorkgroup || '—'}</dd></div>
              </dl>
            ) : (
              <p className="text-xs text-[var(--ic-muted)]">Aún no se recibe el inventario inicial del SO.</p>
            )}
          </DashboardCard>
        </div>
      )}

      {tab === 'storage' && (
        <DashboardCard title="Discos y Particiones" actions={<HardDrive className="h-4 w-4 text-sky-500" />}>
          <ResponsiveTable
            data={h.disks}
            keyExtractor={(d) => `${d.name}-${d.mountPoint}`}
            columns={[
              { key: 'name', header: 'Unidad', render: (d) => <span className="font-semibold">{d.name}</span> },
              { key: 'mount', header: 'Montaje', render: (d) => <code className="text-xs">{d.mountPoint || '—'}</code> },
              { key: 'fs', header: 'Sistema Archivos', render: (d) => d.fileSystem || '—' },
              { key: 'used', header: 'Usado', render: (d) => `${(d.usedBytes / 1073741824).toFixed(1)} GB` },
              { key: 'cap', header: 'Capacidad', render: (d) => `${(d.capacityBytes / 1073741824).toFixed(1)} GB` },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'network' && (
        <DashboardCard title="Interfaces de Red" actions={<Network className="h-4 w-4 text-emerald-500" />}>
          <ResponsiveTable
            data={h.networkInterfaces}
            keyExtractor={(n) => `${n.name}-${n.macAddress}`}
            columns={[
              { key: 'name', header: 'Interfaz', render: (n) => <span className="font-semibold">{n.name}</span> },
              { key: 'ip', header: 'IP', render: (n) => <code className="text-xs">{n.ipAddress || '—'}</code> },
              { key: 'mac', header: 'MAC', render: (n) => <code className="text-xs">{n.macAddress || '—'}</code> },
              { key: 'gw', header: 'Gateway', render: (n) => <code className="text-xs">{n.gateway || '—'}</code> },
              { key: 'up', header: 'Estado', render: (n) => <StatusBadge label={n.isUp ? 'Activa' : 'Caída'} tone={n.isUp ? 'success' : 'danger'} /> },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'services' && (() => {
        const isLinuxHost =
          h.operatingSystem?.family?.toLowerCase() === 'linux' ||
          h.agent?.platform?.toLowerCase() === 'linux' ||
          Boolean(h.systemctlStatusOutput);

        const activeCount = h.services.filter((s) => {
          const st = s.status.toLowerCase();
          return st.includes('run') || st.includes('active') || st.includes('exited');
        }).length;
        const failedCount = h.services.filter((s) => s.status.toLowerCase().includes('fail')).length;

        const stateMatch = h.systemctlStatusOutput?.match(/^\s*State:\s*(.+)$/m)?.[1]?.trim();
        const jobsMatch = h.systemctlStatusOutput?.match(/^\s*Jobs:\s*(.+)$/m)?.[1]?.trim();
        const failedMatch = h.systemctlStatusOutput?.match(/^\s*Failed:\s*(.+)$/m)?.[1]?.trim();

        const q = svcSearch.trim().toLowerCase();
        const filteredServices = h.services.filter((s) => {
          const st = s.status.toLowerCase();
          if (svcFilter === 'active' && !st.includes('run') && !st.includes('active')) return false;
          if (svcFilter === 'failed' && !st.includes('fail')) return false;
          if (svcFilter === 'inactive' && (st.includes('run') || st.includes('active') || st.includes('fail'))) return false;
          if (q && !s.serviceName.toLowerCase().includes(q) && !s.displayName.toLowerCase().includes(q)) return false;
          return true;
        });

        return (
          <div className="space-y-4">
            {isLinuxHost && (
              <DashboardCard
                title="Salida en vivo: sudo systemctl status"
                subtitle={
                  h.snapshots[0]?.capturedAtUtc
                    ? `Último snapshot systemd UTC: ${new Date(h.snapshots[0].capturedAtUtc).toISOString().replace('T', ' ').slice(0, 19)}`
                    : 'Recolección automática vía agente Linux cada 5 minutos'
                }
                actions={
                  <div className="flex flex-wrap items-center gap-2">
                    {stateMatch && (
                      <StatusBadge
                        label={`State: ${stateMatch}`}
                        tone={stateMatch.toLowerCase().includes('running') ? 'success' : stateMatch.toLowerCase().includes('degraded') ? 'warning' : 'info'}
                      />
                    )}
                    {h.systemctlStatusOutput && (
                      <button
                        type="button"
                        onClick={() => void copyText(h.systemctlStatusOutput!, 'Salida systemctl status copiada')}
                        className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                      >
                        <Copy className="h-3.5 w-3.5" />
                        Copiar salida
                      </button>
                    )}
                  </div>
                }
              >
                <div className="mb-3 grid grid-cols-1 gap-2.5 text-xs sm:grid-cols-3">
                  <div className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)]/70 px-3 py-2">
                    <span className="text-[var(--ic-muted)]">Estado systemd: </span>
                    <strong className="font-mono text-[var(--ic-text)]">{stateMatch || (failedCount > 0 ? 'degraded' : 'sin captura raw')}</strong>
                  </div>
                  <div className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)]/70 px-3 py-2">
                    <span className="text-[var(--ic-muted)]">Unidades activas / fallidas: </span>
                    <strong className="tabular-nums text-emerald-400">{activeCount}</strong>
                    <span className="text-[var(--ic-muted)]"> / </span>
                    <strong className={failedCount > 0 ? 'tabular-nums text-rose-400' : 'tabular-nums text-[var(--ic-text)]'}>
                      {failedMatch || `${failedCount} units`}
                    </strong>
                  </div>
                  <div className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)]/70 px-3 py-2">
                    <span className="text-[var(--ic-muted)]">Cola de trabajos (Jobs): </span>
                    <strong className="font-mono text-[var(--ic-text)]">{jobsMatch || '0 queued'}</strong>
                  </div>
                </div>

                {h.systemctlStatusOutput ? (
                  <pre className="max-h-[420px] overflow-auto rounded-xl border border-[var(--ic-border)] bg-[#080D18] p-3.5 font-mono text-[11px] leading-relaxed text-emerald-200 whitespace-pre">
                    {h.systemctlStatusOutput}
                  </pre>
                ) : (
                  <AlertCard
                    severity="info"
                    title="Snapshot raw de 'systemctl status' pendiente"
                    message="Este servidor reportó la lista de unidades systemd (abajo), pero aún no envía la salida completa de 'systemctl status' (requiere el agente actualizado o el próximo ciclo de inventario)."
                  />
                )}
              </DashboardCard>
            )}

            <DashboardCard title={`Servicios y Unidades (${filteredServices.length} de ${h.services.length})`}>
              {fileFeedback && <div className="mb-3"><AlertCard title="Servicios" message={fileFeedback.msg} severity={fileFeedback.tone} /></div>}
              <div className="mb-4 flex flex-col gap-2 sm:flex-row sm:items-center">
                <div className="flex-1">
                  <SearchBar value={svcSearch} onChange={setSvcSearch} placeholder="Buscar unidad o descripción (ej. infracontrol-agent, nginx, ssh)..." />
                </div>
                <select
                  aria-label="Filtrar estado de servicios"
                  value={svcFilter}
                  onChange={(e) => setSvcFilter(e.target.value as 'all' | 'active' | 'failed' | 'inactive')}
                  className="ic-select sm:w-48"
                >
                  <option value="all">Todos los estados</option>
                  <option value="active">Activos / Running</option>
                  <option value="failed">Con fallo (Failed)</option>
                  <option value="inactive">Inactivos / Otros</option>
                </select>
              </div>
              <ResponsiveTable
                data={filteredServices}
                keyExtractor={(s) => s.serviceName}
                columns={[
                  { key: 'name', header: 'Servicio', render: (s) => <span className="font-mono text-xs font-semibold">{s.serviceName}</span> },
                  { key: 'disp', header: 'Descripción', render: (s) => s.displayName },
                  { key: 'start', header: 'Carga / Inicio', render: (s) => s.startupType },
                  {
                    key: 'st',
                    header: 'Estado',
                    render: (s) => {
                      const st = s.status.toLowerCase();
                      const tone = st.includes('run') || st.includes('active') ? 'success' : st.includes('fail') ? 'danger' : 'neutral';
                      return <StatusBadge label={s.status} tone={tone} />;
                    },
                  },
                  {
                    key: 'act',
                    header: 'Control',
                    render: (s) => canRestartSvc && (
                      <button type="button" onClick={() => restartSvcMut.mutate(s.serviceName)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
                        <RotateCw className="h-3 w-3" />
                        Reiniciar
                      </button>
                    ),
                  },
                ]}
              />
            </DashboardCard>
          </div>
        );
      })()}

      {tab === 'files' && (
        <DashboardCard
          title="Explorador de Archivos Controlado"
          subtitle="Restringido por política de rutas seguras; bloquea contraseñas, llaves privadas y secretos"
          actions={<FolderLock className="h-4 w-4 text-emerald-500" />}
        >
          {fileFeedback && <div className="mb-3"><AlertCard title="Política de archivos" message={fileFeedback.msg} severity={fileFeedback.tone} /></div>}
          <div className="mb-3 flex flex-wrap gap-1.5 text-xs">
            <span className="text-[var(--ic-muted)]">Raíces autorizadas:</span>
            {(allowedRootsQuery.data || []).map((root) => (
              <button key={root} type="button" onClick={() => setFilePath(root)} className="rounded bg-[var(--ic-elevated)] px-2 py-0.5 font-mono text-[11px] hover:bg-brand-500/20 bg-[var(--ic-elevated)]">
                {root}
              </button>
            ))}
          </div>
          <div className="flex flex-col gap-2 sm:flex-row">
            <input value={filePath} onChange={(e) => setFilePath(e.target.value)} className="ic-input flex-1 font-mono text-xs" />
            <button type="button" onClick={() => listFilesMut.mutate()} disabled={listFilesMut.isPending} className="ic-btn-primary">
              Solicitar directorio
            </button>
          </div>
        </DashboardCard>
      )}

      {tab === 'software' && (
        <DashboardCard title={`Software y Paquetes (${h.packages.length})`}>
          <ResponsiveTable
            data={h.packages}
            keyExtractor={(p) => `${p.name}-${p.version}-${p.publisherOrManager || ''}`}
            columns={[
              { key: 'name', header: 'Paquete / Programa', render: (p) => <span className="font-semibold">{p.name}</span> },
              { key: 'ver', header: 'Versión', render: (p) => <code className="text-xs">{p.version}</code> },
              { key: 'pub', header: 'Origen / Gestor', render: (p) => p.publisherOrManager || '—' },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'iis' && (
        <DashboardCard title="Sitios y Application Pools IIS">
          <ResponsiveTable
            data={h.iisSites}
            keyExtractor={(s) => s.siteName}
            emptyTitle="Sin sitios IIS reportados"
            columns={[
              { key: 'name', header: 'Sitio', render: (s) => <span className="font-semibold">{s.siteName}</span> },
              { key: 'state', header: 'Estado', render: (s) => <StatusBadge label={s.state} tone={s.state === 'Started' ? 'success' : 'warning'} /> },
              { key: 'pool', header: 'App Pool', render: (s) => s.appPoolName || '—' },
              { key: 'path', header: 'Ruta física', render: (s) => <code className="text-xs">{s.physicalPath}</code> },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'docker' && (
        <DashboardCard title="Contenedores Docker">
          <ResponsiveTable
            data={h.dockerContainers}
            keyExtractor={(c) => c.containerId}
            emptyTitle="Sin contenedores Docker reportados"
            columns={[
              { key: 'name', header: 'Contenedor', render: (c) => <span className="font-semibold">{c.name}</span> },
              { key: 'img', header: 'Imagen', render: (c) => <code className="text-xs">{c.image}</code> },
              { key: 'state', header: 'Estado', render: (c) => <StatusBadge label={c.state} tone={c.state === 'running' ? 'success' : 'warning'} /> },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'agent' && (
        <div className="space-y-4">
          <DashboardCard title="Agente vinculado" actions={<ShieldCheck className="h-4 w-4 text-emerald-500" />}>
            {h.agent ? (
              <dl className="grid grid-cols-1 gap-3 text-xs sm:grid-cols-3">
                <div><dt className="text-[var(--ic-muted)]">ID Agente</dt><dd className="font-mono font-semibold">{h.agent.agentIdentifier}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Versión</dt><dd className="font-semibold">{h.agent.installedVersion}</dd></div>
                <div><dt className="text-[var(--ic-muted)]">Intervalo Heartbeat / Métricas</dt><dd className="font-semibold">{h.agent.heartbeatIntervalSeconds}s / {h.agent.metricsIntervalSeconds}s</dd></div>
              </dl>
            ) : (
              <p className="text-xs text-[var(--ic-muted)]">Sin agente asignado.</p>
            )}
          </DashboardCard>

          <DashboardCard title="Snapshots de Inventario">
            <ResponsiveTable
              data={h.snapshots}
              keyExtractor={(s) => s.id}
              columns={[
                { key: 'date', header: 'Fecha UTC', render: (s) => <span className="font-mono text-xs">{new Date(s.capturedAtUtc).toISOString().replace('T', ' ').slice(0, 19)}</span> },
                { key: 'sha', header: 'SHA-256', render: (s) => <code className="text-xs">{s.checksumSha256}</code> },
              ]}
            />
          </DashboardCard>

          <DashboardCard
            title="Deshabilitar o desinstalar agente del servidor"
            subtitle="Pasos para detener el monitoreo o retirar el servicio localmente en esta máquina"
            actions={<Terminal className="h-4 w-4 text-amber-400" />}
          >
            <div className="space-y-3 text-xs">
              <p className="text-[var(--ic-muted)]">
                Si quieres retirar este equipo de forma limpia: primero usa <strong>Deshabilitar</strong> o <strong>Quitar servidor</strong> arriba, y después ejecuta en la consola de <strong>{h.hostname}</strong>:
              </p>
              <div className="space-y-1.5">
                <div className="flex items-center justify-between font-semibold">
                  <span>Linux (systemd / WSL)</span>
                  <button
                    type="button"
                    onClick={() => void copyText('sudo systemctl stop infracontrol-agent 2>/dev/null || true; sudo systemctl disable infracontrol-agent 2>/dev/null || true; sudo rm -f /etc/systemd/system/infracontrol-agent.service /usr/local/bin/infracontrol-agent; sudo rm -rf /etc/infracontrol /var/log/infracontrol', 'Comando de desinstalación copiado')}
                    className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline"
                  >
                    <Copy className="h-3.5 w-3.5" />
                    Copiar
                  </button>
                </div>
                <pre className="overflow-x-auto rounded-lg border border-[var(--ic-border)] bg-[#080D18] p-2.5 font-mono text-[11px] text-slate-200">
                  sudo systemctl stop infracontrol-agent 2&gt;/dev/null || true; sudo systemctl disable infracontrol-agent 2&gt;/dev/null || true; sudo rm -f /etc/systemd/system/infracontrol-agent.service /usr/local/bin/infracontrol-agent; sudo rm -rf /etc/infracontrol /var/log/infracontrol
                </pre>
              </div>
              <div className="space-y-1.5">
                <div className="flex items-center justify-between font-semibold">
                  <span>Windows Server (PowerShell Administrador)</span>
                  <button
                    type="button"
                    onClick={() => void copyText('Stop-Service InfrastructureControlAgent -Force -ErrorAction SilentlyContinue; sc.exe delete InfrastructureControlAgent', 'Comando de desinstalación copiado')}
                    className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline"
                  >
                    <Copy className="h-3.5 w-3.5" />
                    Copiar
                  </button>
                </div>
                <pre className="overflow-x-auto rounded-lg border border-[var(--ic-border)] bg-[#080D18] p-2.5 font-mono text-[11px] text-slate-200">
                  Stop-Service InfrastructureControlAgent -Force -ErrorAction SilentlyContinue; sc.exe delete InfrastructureControlAgent
                </pre>
              </div>
            </div>
          </DashboardCard>
        </div>
      )}

      <ConfirmDialog
        open={confirmToggle}
        title={isDisabled ? 'Habilitar servidor' : 'Deshabilitar servidor'}
        message={
          isDisabled
            ? `¿Deseas volver a habilitar "${h.hostname}" para monitoreo 24/7?`
            : `¿Deseas poner "${h.hostname}" en modo deshabilitado/mantenimiento? Se pausarán nuevas alertas.`
        }
        confirmLabel={isDisabled ? 'Habilitar' : 'Deshabilitar'}
        tone={isDisabled ? 'primary' : 'danger'}
        isPending={toggleHostMut.isPending}
        onConfirm={() => toggleHostMut.mutate(isDisabled)}
        onCancel={() => setConfirmToggle(false)}
      />

      <ConfirmDialog
        open={confirmDelete}
        title="Quitar servidor del inventario"
        message={`¿Deseas quitar definitivamente "${h.hostname}"? Se revocará su agente vinculado y volverás al listado de servidores.`}
        confirmLabel="Quitar servidor"
        isPending={deleteHostMut.isPending}
        onConfirm={() => deleteHostMut.mutate()}
        onCancel={() => setConfirmDelete(false)}
      />
    </div>
  );
}
