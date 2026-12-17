import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Activity, Globe, Layers, Play, RotateCw, Square } from 'lucide-react';
import { workloadsService } from '../../services/workloadsService';
import { useAuth } from '../../store/AuthContext';
import {
  AlertCard,
  DashboardCard,
  ErrorState,
  KpiCard,
  LoadingState,
  PageHeader,
  ResponsiveTable,
  StatusBadge,
  Tabs,
} from '../../components/common';

export function IisPage() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission('iis.manage');
  const [tab, setTab] = useState<'sites' | 'pools'>('sites');
  const [feedback, setFeedback] = useState<string | null>(null);

  const sitesQuery = useQuery({ queryKey: ['iis', 'sites'], queryFn: workloadsService.getIisSites });
  const poolsQuery = useQuery({ queryKey: ['iis', 'pools'], queryFn: workloadsService.getIisPools });

  const siteMut = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'start' | 'stop' | 'restart' }) =>
      workloadsService.controlIisSite(id, action),
    onSuccess: (res) => setFeedback(res.message),
  });

  const poolMut = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'start' | 'stop' | 'recycle' }) =>
      workloadsService.controlIisPool(id, action),
    onSuccess: (res) => setFeedback(res.message),
  });

  if (sitesQuery.isLoading || poolsQuery.isLoading) return <LoadingState message="Cargando sitios y Application Pools IIS..." />;
  if (sitesQuery.isError || poolsQuery.isError) return <ErrorState message="No se pudo cargar la información de IIS." onRetry={() => void sitesQuery.refetch()} />;

  const sites = sitesQuery.data || [];
  const pools = poolsQuery.data || [];
  const startedSites = sites.filter((s) => s.state === 'Started').length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Administrador IIS"
        description="Sitios web, bindings, Application Pools, versiones .NET y certificados SSL"
        badges={<StatusBadge label={`${startedSites}/${sites.length} activos`} tone={startedSites === sites.length ? 'success' : 'warning'} />}
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Sitios Web IIS" value={sites.length} hint="Sincronizados desde Windows" icon={<Globe className="h-4 w-4" />} tone="info" />
        <KpiCard title="Sitios Iniciados" value={startedSites} hint="Sirviendo tráfico HTTP/HTTPS" icon={<Activity className="h-4 w-4" />} tone="success" />
        <KpiCard title="Application Pools" value={pools.length} hint="Aislamiento .NET / CLR" icon={<Layers className="h-4 w-4" />} tone="neutral" />
      </div>

      {feedback && <AlertCard title="Operación IIS encolada" message={feedback} severity="info" />}

      <Tabs
        activeKey={tab}
        onChange={setTab}
        items={[
          { key: 'sites', label: `Sitios Web (${sites.length})`, icon: <Globe className="h-4 w-4" /> },
          { key: 'pools', label: `Application Pools (${pools.length})`, icon: <Layers className="h-4 w-4" /> },
        ]}
      />

      {tab === 'sites' ? (
        <DashboardCard title="Sitios IIS" actions={<Globe className="h-4 w-4 text-sky-500" />}>
          <ResponsiveTable
            data={sitesQuery.data || []}
            keyExtractor={(s) => s.id}
            emptyTitle="Sin sitios IIS detectados"
            emptyDescription="Los sitios se sincronizan automáticamente desde servidores Windows Server con el agente instalado."
            columns={[
              { key: 'host', header: 'Servidor', render: (s) => s.hostname },
              { key: 'name', header: 'Sitio', render: (s) => <div><p className="font-semibold">{s.siteName}</p><p className="text-[11px] text-[var(--ic-muted)]">{s.physicalPath}</p></div> },
              { key: 'pool', header: 'App Pool', render: (s) => s.appPoolName || '—' },
              { key: 'state', header: 'Estado', render: (s) => <StatusBadge label={s.state} tone={s.state === 'Started' ? 'success' : 'danger'} /> },
              {
                key: 'ssl',
                header: 'SSL Expira',
                render: (s) => s.sslExpiresAtUtc ? <span className="font-mono text-xs">{new Date(s.sslExpiresAtUtc).toISOString().slice(0, 10)}</span> : <span className="text-xs text-slate-400">HTTP / N/A</span>,
              },
              {
                key: 'act',
                header: 'Control',
                render: (s) => canManage && (
                  <div className="flex gap-1">
                    <button type="button" onClick={() => siteMut.mutate({ id: s.id, action: 'start' })} title="Iniciar" className="rounded border border-emerald-500/40 p-1.5 text-emerald-600"><Play className="h-3.5 w-3.5" /></button>
                    <button type="button" onClick={() => siteMut.mutate({ id: s.id, action: 'stop' })} title="Detener" className="rounded border border-rose-500/40 p-1.5 text-rose-600"><Square className="h-3.5 w-3.5" /></button>
                    <button type="button" onClick={() => siteMut.mutate({ id: s.id, action: 'restart' })} title="Reiniciar" className="rounded border border-sky-500/40 p-1.5 text-sky-600"><RotateCw className="h-3.5 w-3.5" /></button>
                  </div>
                ),
              },
            ]}
          />
        </DashboardCard>
      ) : (
        <DashboardCard title="Application Pools IIS">
          <ResponsiveTable
            data={poolsQuery.data || []}
            keyExtractor={(p) => p.id}
            emptyTitle="Sin Application Pools detectados"
            columns={[
              { key: 'host', header: 'Servidor', render: (p) => p.hostname },
              { key: 'name', header: 'Pool', render: (p) => <span className="font-semibold">{p.poolName}</span> },
              { key: 'rt', header: '.NET Runtime', render: (p) => p.managedRuntimeVersion || 'No Managed Code' },
              { key: 'st', header: 'Estado', render: (p) => <StatusBadge label={p.state} tone={p.state === 'Started' ? 'success' : 'warning'} /> },
              {
                key: 'act',
                header: 'Control',
                render: (p) => canManage && (
                  <div className="flex gap-1">
                    <button type="button" onClick={() => poolMut.mutate({ id: p.id, action: 'start' })} title="Iniciar" className="rounded border border-emerald-500/40 p-1.5 text-emerald-600"><Play className="h-3.5 w-3.5" /></button>
                    <button type="button" onClick={() => poolMut.mutate({ id: p.id, action: 'stop' })} title="Detener" className="rounded border border-rose-500/40 p-1.5 text-rose-600"><Square className="h-3.5 w-3.5" /></button>
                    <button type="button" onClick={() => poolMut.mutate({ id: p.id, action: 'recycle' })} title="Reciclar Pool" className="rounded border border-sky-500/40 p-1.5 text-sky-600"><RotateCw className="h-3.5 w-3.5" /></button>
                  </div>
                ),
              },
            ]}
          />
        </DashboardCard>
      )}
    </div>
  );
}
