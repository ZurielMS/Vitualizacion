import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ChevronRight, Cpu, Layers, Server, Terminal, Trash2 } from 'lucide-react';
import { agentsService } from '../../services/agentsService';
import { workloadsService, type OsServerSummaryDto } from '../../services/workloadsService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import { ConfirmDialog, DashboardCard, ErrorState, KpiCard, LoadingState, PageHeader, ResponsiveTable, StatusBadge } from '../../components/common';

function OsFleetView({
  title,
  subtitle,
  queryKey,
  fetcher,
  isLinux,
}: {
  title: string;
  subtitle: string;
  queryKey: string;
  fetcher: () => Promise<OsServerSummaryDto[]>;
  isLinux?: boolean;
}) {
  const navigate = useNavigate();
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const canDelete = hasPermission('infrastructure.delete');
  const qc = useQueryClient();
  const [deletingHost, setDeletingHost] = useState<OsServerSummaryDto | null>(null);

  const query = useQuery({ queryKey: ['fleet', queryKey], queryFn: fetcher });

  const deleteMut = useMutation({
    mutationFn: agentsService.deleteHost,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['fleet'] });
      void qc.invalidateQueries({ queryKey: ['hosts'] });
      void qc.invalidateQueries({ queryKey: ['agents'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setDeletingHost(null);
      pushToast({ title: 'Servidor eliminado del inventario', tone: 'info' });
    },
    onError: () => {
      setDeletingHost(null);
      pushToast({ title: 'No se pudo eliminar el servidor', tone: 'critical' });
    },
  });

  if (query.isLoading) return <LoadingState message={`Cargando inventario de ${title}...`} />;
  if (query.isError) return <ErrorState message={`No se pudo consultar ${title}.`} onRetry={() => void query.refetch()} />;

  const rows = query.data || [];
  const totalVcpu = rows.reduce((sum, s) => sum + (s.cpuCores || 0), 0);
  const totalServices = rows.reduce((sum, s) => sum + s.servicesCount, 0);

  return (
    <div className="space-y-6">
      <PageHeader
        title={title}
        description={subtitle}
        badges={<StatusBadge label={`${rows.length} servidores`} tone="info" />}
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title={`Hosts ${title}`} value={rows.length} hint="Registrados vía agente" icon={<Server className="h-4 w-4" />} tone="info" />
        <KpiCard title="Capacidad CPU" value={`${totalVcpu} vCPU`} hint="Suma del parque detectado" icon={<Cpu className="h-4 w-4" />} tone="success" />
        <KpiCard title="Servicios detectados" value={totalServices} hint="Inventariados automáticamente" icon={<Layers className="h-4 w-4" />} tone="neutral" />
      </div>

      <DashboardCard
        title={`Servidores ${title} (${query.data?.length || 0})`}
        subtitle="Inventario actualizado mediante agentes nativos"
        actions={isLinux ? <Terminal className="h-4 w-4 text-emerald-500" /> : <Server className="h-4 w-4 text-sky-500" />}
      >
        <ResponsiveTable
          data={query.data || []}
          keyExtractor={(s) => s.hostId}
          emptyTitle={`Sin servidores ${title} registrados`}
          emptyDescription={`Despliega un agente ${title} desde el módulo Agentes para poblar este inventario.`}
          columns={[
            {
              key: 'host',
              header: 'Servidor',
              render: (s) => (
                <button type="button" onClick={() => navigate(`/hosts/${s.hostId}`)} className="text-left hover:underline">
                  <p className="font-semibold text-[#60A5FA]">{s.hostname}</p>
                  <p className="font-mono text-[11px] text-[var(--ic-muted)]">{s.ipAddress || '—'} · {s.groupName || 'DEFAULT'}</p>
                </button>
              ),
            },
            {
              key: 'os',
              header: isLinux ? 'Distribución / Kernel' : 'Edición / Build',
              render: (s) => (
                <div>
                  <p className="text-xs font-semibold">{s.distributionOrEdition} {s.version}</p>
                  <p className="font-mono text-[11px] text-[var(--ic-muted)]">{s.buildOrKernel || s.architecture}</p>
                </div>
              ),
            },
            {
              key: 'hw',
              header: 'Recursos',
              render: (s) => <span className="text-xs">{s.cpuCores || '—'} vCPU · {s.totalMemoryMb ? `${Math.round(s.totalMemoryMb / 1024)} GB` : '—'}</span>,
            },
            {
              key: 'inv',
              header: 'Servicios / Paquetes',
              render: (s) => <StatusBadge label={`${s.servicesCount} srv · ${s.packagesCount} pkg`} tone="info" />,
            },
            {
              key: 'open',
              header: 'Acciones',
              render: (s) => (
                <div className="flex flex-wrap items-center gap-2">
                  {isLinux && (
                    <button
                      type="button"
                      onClick={() => navigate(`/hosts/${s.hostId}?tab=services`)}
                      className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                    >
                      <Terminal className="h-3.5 w-3.5 text-emerald-400" />
                      systemctl status
                    </button>
                  )}
                  <button type="button" onClick={() => navigate(`/hosts/${s.hostId}`)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
                    Explorar
                    <ChevronRight className="h-3.5 w-3.5" />
                  </button>
                  {canDelete && (
                    <button
                      type="button"
                      onClick={() => setDeletingHost(s)}
                      title="Eliminar servidor"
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
      </DashboardCard>

      <ConfirmDialog
        open={Boolean(deletingHost)}
        title="Eliminar servidor"
        message={`¿Deseas eliminar "${deletingHost?.hostname || ''}" del inventario? Se revocará su agente vinculado y se limpiarán sus alertas abiertas.`}
        confirmLabel="Eliminar servidor"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingHost && deleteMut.mutate(deletingHost.hostId)}
        onCancel={() => setDeletingHost(null)}
      />
    </div>
  );
}

export function WindowsPage() {
  return (
    <OsFleetView
      title="Windows Server"
      subtitle="Inventario de Windows Server 2016, 2019, 2022 y 2025: edición, build, roles, software y servicios"
      queryKey="windows"
      fetcher={workloadsService.getWindowsServers}
    />
  );
}

export function LinuxPage() {
  return (
    <OsFleetView
      title="Servidores Linux"
      subtitle="Inventario de Ubuntu, Debian, Rocky Linux, AlmaLinux, CentOS Stream y RHEL"
      queryKey="linux"
      fetcher={workloadsService.getLinuxServers}
      isLinux
    />
  );
}
