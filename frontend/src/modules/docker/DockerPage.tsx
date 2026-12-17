import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Activity, Boxes, FileText, HardDrive, Layers, Network, Play, Plus, RotateCw, Server, Square, Trash2 } from 'lucide-react';
import { workloadsService, type DockerContainerSummary } from '../../services/workloadsService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  KpiCard,
  LoadingState,
  PageHeader,
  ResponsiveModal,
  ResponsiveTable,
  StatusBadge,
  Tabs,
} from '../../components/common';

export function DockerPage() {
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const canCreate = hasPermission('infrastructure.create');
  const canManage = hasPermission('docker.manage');
  const qc = useQueryClient();

  const [selectedConnId, setSelectedConnId] = useState('');
  const [subTab, setSubTab] = useState<'containers' | 'images' | 'networks' | 'volumes'>('containers');
  const [connModal, setConnModal] = useState(false);
  const [connName, setConnName] = useState('');
  const [connEndpoint, setConnEndpoint] = useState('http://host.docker.internal:2375');
  const [logsModal, setLogsModal] = useState<{ name: string; logs: string } | null>(null);
  const [confirmAction, setConfirmAction] = useState<{ container: DockerContainerSummary; action: 'stop' | 'restart' } | null>(null);
  const [confirmDeleteConn, setConfirmDeleteConn] = useState(false);
  const [feedback, setFeedback] = useState<{ tone: 'success' | 'critical'; msg: string } | null>(null);

  const connsQuery = useQuery({ queryKey: ['docker', 'conns'], queryFn: workloadsService.getDockerConnections });
  const activeConnId = selectedConnId || connsQuery.data?.[0]?.id || '';

  const containersQuery = useQuery({
    queryKey: ['docker', 'containers', activeConnId],
    queryFn: () => workloadsService.getDockerContainers(activeConnId),
    enabled: Boolean(activeConnId),
  });
  const imagesQuery = useQuery({
    queryKey: ['docker', 'images', activeConnId],
    queryFn: () => workloadsService.getDockerImages(activeConnId),
    enabled: Boolean(activeConnId) && subTab === 'images',
  });
  const netsQuery = useQuery({
    queryKey: ['docker', 'networks', activeConnId],
    queryFn: () => workloadsService.getDockerNetworks(activeConnId),
    enabled: Boolean(activeConnId) && subTab === 'networks',
  });
  const volsQuery = useQuery({
    queryKey: ['docker', 'volumes', activeConnId],
    queryFn: () => workloadsService.getDockerVolumes(activeConnId),
    enabled: Boolean(activeConnId) && subTab === 'volumes',
  });

  const createConnMut = useMutation({
    mutationFn: () => workloadsService.createDockerConnection(connName, connEndpoint),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['docker', 'conns'] });
      setSelectedConnId(res.id);
      setConnModal(false);
      setFeedback({ tone: res.lastError ? 'critical' : 'success', msg: res.lastError || `Motor Docker '${res.name}' conectado.` });
    },
  });

  const actionMut = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'start' | 'stop' | 'restart' }) =>
      workloadsService.controlDockerContainer(activeConnId, id, action),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['docker', 'containers', activeConnId] });
      setConfirmAction(null);
      setFeedback({ tone: 'success', msg: res.message });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setConfirmAction(null);
      setFeedback({ tone: 'critical', msg: e.response?.data?.message || 'Error ejecutando acción Docker.' });
    },
  });

  const deleteConnMut = useMutation({
    mutationFn: workloadsService.deleteDockerConnection,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['docker', 'conns'] });
      setSelectedConnId('');
      setConfirmDeleteConn(false);
      pushToast({ title: 'Conexión Docker eliminada', tone: 'info' });
    },
    onError: () => {
      setConfirmDeleteConn(false);
      pushToast({ title: 'No se pudo eliminar la conexión Docker', tone: 'critical' });
    },
  });

  const openLogs = async (c: DockerContainerSummary) => {
    const res = await workloadsService.getDockerLogs(activeConnId, c.id);
    setLogsModal({ name: c.name, logs: res.logs || '(Sin logs)' });
  };

  const containers = containersQuery.data || [];
  const runningCount = containers.filter((c) => c.state === 'running').length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Docker Engine"
        description="Contenedores, imágenes, redes, volúmenes y logs reales desde Docker Engine API"
        badges={activeConnId ? <StatusBadge label={`${runningCount}/${containers.length} activos`} tone="success" /> : undefined}
        actions={
          <>
            {(connsQuery.data || []).length > 0 && (
              <select value={activeConnId} onChange={(e) => setSelectedConnId(e.target.value)} className="ic-select">
                {(connsQuery.data || []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </select>
            )}
            {canManage && activeConnId && (
              <button
                type="button"
                onClick={() => setConfirmDeleteConn(true)}
                title="Eliminar conexión Docker seleccionada"
                className="ic-btn-danger"
              >
                <Trash2 className="h-4 w-4" />
                Eliminar host
              </button>
            )}
            {canCreate && (
              <button type="button" onClick={() => setConnModal(true)} className="ic-btn-primary">
                <Plus className="h-4 w-4" />
                Conectar Docker Host
              </button>
            )}
          </>
        }
      />

      {activeConnId && (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
          <KpiCard title="Hosts Docker" value={connsQuery.data?.length || 0} hint="Motores registrados" icon={<Server className="h-4 w-4" />} tone="info" />
          <KpiCard title="Contenedores" value={containers.length} hint="En el motor seleccionado" icon={<Boxes className="h-4 w-4" />} tone="neutral" />
          <KpiCard title="En ejecución" value={runningCount} hint="Estado running" icon={<Activity className="h-4 w-4" />} tone="success" />
          <KpiCard title="Detenidos" value={containers.length - runningCount} hint="Requieren inicio o revisión" icon={<Square className="h-4 w-4" />} tone={containers.length - runningCount > 0 ? 'warning' : 'neutral'} />
        </div>
      )}

      {feedback && <AlertCard title="Docker Engine" message={feedback.msg} severity={feedback.tone} />}

      {!activeConnId ? (
        <AlertCard
          title="Sin motores Docker registrados"
          message="Registra un endpoint Docker Engine API (por socket o red privada/TLS) para consultar y administrar contenedores."
          severity="info"
        />
      ) : (
        <>
          <Tabs
            activeKey={subTab}
            onChange={setSubTab}
            items={[
              { key: 'containers', label: `Contenedores (${containers.length})`, icon: <Boxes className="h-4 w-4" /> },
              { key: 'images', label: 'Imágenes', icon: <Layers className="h-4 w-4" /> },
              { key: 'networks', label: 'Redes', icon: <Network className="h-4 w-4" /> },
              { key: 'volumes', label: 'Volúmenes', icon: <HardDrive className="h-4 w-4" /> },
            ]}
          />

          {subTab === 'containers' && (
            containersQuery.isLoading ? <LoadingState /> : (
              <DashboardCard title="Contenedores" actions={<Boxes className="h-4 w-4 text-sky-500" />}>
                <ResponsiveTable
                  data={containersQuery.data || []}
                  keyExtractor={(c) => c.id}
                  columns={[
                    { key: 'name', header: 'Contenedor', render: (c) => <div><p className="font-semibold">{c.name}</p><p className="font-mono text-[11px] text-[var(--ic-muted)]">{c.image}</p></div> },
                    { key: 'ports', header: 'Puertos', render: (c) => <code className="text-xs">{c.ports || '—'}</code> },
                    { key: 'st', header: 'Estado', render: (c) => <StatusBadge label={c.state} tone={c.state === 'running' ? 'success' : 'warning'} /> },
                    {
                      key: 'act',
                      header: 'Acciones',
                      render: (c) => (
                        <div className="flex gap-1">
                          <button type="button" onClick={() => void openLogs(c)} title="Ver Logs" className="ic-btn-secondary min-h-[30px] px-2 py-1 text-xs"><FileText className="h-3.5 w-3.5" /></button>
                          {canManage && c.state !== 'running' && (
                            <button type="button" onClick={() => actionMut.mutate({ id: c.id, action: 'start' })} title="Iniciar" className="rounded border border-emerald-500/40 p-1.5 text-emerald-600"><Play className="h-3.5 w-3.5" /></button>
                          )}
                          {canManage && c.state === 'running' && (
                            <>
                              <button type="button" onClick={() => setConfirmAction({ container: c, action: 'stop' })} title="Detener" className="rounded border border-rose-500/40 p-1.5 text-rose-600"><Square className="h-3.5 w-3.5" /></button>
                              <button type="button" onClick={() => setConfirmAction({ container: c, action: 'restart' })} title="Reiniciar" className="rounded border border-sky-500/40 p-1.5 text-sky-600"><RotateCw className="h-3.5 w-3.5" /></button>
                            </>
                          )}
                        </div>
                      ),
                    },
                  ]}
                />
              </DashboardCard>
            )
          )}

          {subTab === 'images' && (
            <DashboardCard title="Imágenes Docker">
              <ResponsiveTable
                data={imagesQuery.data || []}
                keyExtractor={(i) => i.id}
                columns={[
                  { key: 'tag', header: 'Repositorio / Tag', render: (i) => <span className="font-mono text-xs font-semibold">{i.repoTag}</span> },
                  { key: 'size', header: 'Tamaño', render: (i) => `${(i.sizeBytes / 1048576).toFixed(1)} MB` },
                ]}
              />
            </DashboardCard>
          )}

          {subTab === 'networks' && (
            <DashboardCard title="Redes Docker">
              <ResponsiveTable
                data={netsQuery.data || []}
                keyExtractor={(n) => n.id}
                columns={[
                  { key: 'name', header: 'Nombre', render: (n) => <span className="font-semibold">{n.name}</span> },
                  { key: 'drv', header: 'Driver', render: (n) => n.driver },
                  { key: 'scp', header: 'Scope', render: (n) => n.scope },
                ]}
              />
            </DashboardCard>
          )}

          {subTab === 'volumes' && (
            <DashboardCard title="Volúmenes Docker">
              <ResponsiveTable
                data={volsQuery.data || []}
                keyExtractor={(v) => v.name}
                columns={[
                  { key: 'name', header: 'Volumen', render: (v) => <span className="font-mono text-xs font-semibold">{v.name}</span> },
                  { key: 'drv', header: 'Driver', render: (v) => v.driver },
                  { key: 'mp', header: 'Punto de montaje', render: (v) => <code className="text-xs">{v.mountpoint}</code> },
                ]}
              />
            </DashboardCard>
          )}
        </>
      )}

      <ResponsiveModal open={connModal} title="Conectar Docker Engine" onClose={() => setConnModal(false)} maxWidth="max-w-md">
        <div className="space-y-3">
          <input value={connName} onChange={(e) => setConnName(e.target.value)} placeholder="Nombre (ej. Docker Host Local)" className="ic-input" />
          <input value={connEndpoint} onChange={(e) => setConnEndpoint(e.target.value)} placeholder="unix:///var/run/docker.sock o http://host:2375" className="ic-input font-mono text-xs" />
          <button type="button" onClick={() => createConnMut.mutate()} disabled={!connName || !connEndpoint} className="ic-btn-primary w-full">Conectar</button>
        </div>
      </ResponsiveModal>

      <ResponsiveModal open={Boolean(logsModal)} title={`Logs — ${logsModal?.name || ''}`} onClose={() => setLogsModal(null)} maxWidth="max-w-3xl">
        <pre className="max-h-96 overflow-auto rounded-lg bg-slate-950 p-3 font-mono text-xs text-slate-200">{logsModal?.logs}</pre>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(confirmAction)}
        title={`Confirmar acción Docker (${confirmAction?.action})`}
        message={`¿Deseas ${confirmAction?.action === 'stop' ? 'detener' : 'reiniciar'} el contenedor "${confirmAction?.container.name}"?`}
        confirmLabel="Confirmar"
        isPending={actionMut.isPending}
        onConfirm={() => confirmAction && actionMut.mutate({ id: confirmAction.container.id, action: confirmAction.action })}
        onCancel={() => setConfirmAction(null)}
      />

      <ConfirmDialog
        open={confirmDeleteConn}
        title="Eliminar conexión Docker"
        message={`¿Deseas desconectar y eliminar "${connsQuery.data?.find((c) => c.id === activeConnId)?.name || 'este host Docker'}" del inventario?`}
        confirmLabel="Eliminar conexión"
        isPending={deleteConnMut.isPending}
        onConfirm={() => activeConnId && deleteConnMut.mutate(activeConnId)}
        onCancel={() => setConfirmDeleteConn(false)}
      />
    </div>
  );
}
