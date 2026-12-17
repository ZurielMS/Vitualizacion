import { useQuery } from '@tanstack/react-query';
import { Activity, Globe, Network } from 'lucide-react';
import { virtualizationService } from '../../services/virtualizationService';
import { DashboardCard, ErrorState, KpiCard, LoadingState, PageHeader, ResponsiveTable, StatusBadge } from '../../components/common';

export function NetworkingPage() {
  const query = useQuery({
    queryKey: ['virt', 'networks'],
    queryFn: virtualizationService.getNetworks,
  });

  if (query.isLoading) return <LoadingState message="Consultando redes virtuales e interfaces..." />;
  if (query.isError) return <ErrorState message="No se pudo obtener el inventario de red." onRetry={() => void query.refetch()} />;

  const items = query.data || [];
  const upCount = items.filter((n) => n.isUp).length;
  const virtualCount = items.filter((n) => Boolean(n.virtualNetworkName)).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Redes y Switches Virtuales"
        description="Interfaces de servidores, Azure VNets y Virtual Switches de Hyper-V"
        badges={<StatusBadge label={`${upCount}/${items.length} activas`} tone="success" />}
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Interfaces registradas" value={items.length} hint="NICs físicas y virtuales" icon={<Network className="h-4 w-4" />} tone="info" />
        <KpiCard title="Interfaces activas" value={upCount} hint="Enlace operativo Up" icon={<Activity className="h-4 w-4" />} tone="success" />
        <KpiCard title="Redes virtuales / vSwitch" value={virtualCount} hint="Segmentación Azure / Hyper-V" icon={<Globe className="h-4 w-4" />} tone="neutral" />
      </div>

      <DashboardCard title="Interfaces y Redes Virtuales" subtitle="Inventario consolidado de conectividad" actions={<Network className="h-4 w-4 text-emerald-400" />}>
        <ResponsiveTable
          data={items}
          keyExtractor={(n) => n.id}
          emptyTitle="Sin redes registradas"
          emptyDescription="Despliega agentes o sincroniza Azure/Hyper-V para visualizar interfaces y redes virtuales."
          columns={[
            { key: 'host', header: 'Host / Origen', render: (n) => <span className="font-semibold text-[var(--ic-text)]">{n.hostname}</span> },
            { key: 'name', header: 'Interfaz / Red', render: (n) => n.name },
            { key: 'vnet', header: 'Red Virtual / Switch', render: (n) => <span className="text-xs text-[var(--ic-muted)]">{n.virtualNetworkName || 'Física'}</span> },
            { key: 'ip', header: 'IP / Subred', render: (n) => <code className="text-xs">{n.ipAddress || n.subnetMask || '—'}</code> },
            { key: 'mac', header: 'MAC', render: (n) => <code className="text-xs">{n.macAddress || '—'}</code> },
            { key: 'up', header: 'Estado', render: (n) => <StatusBadge label={n.isUp ? 'Activa' : 'Inactiva'} tone={n.isUp ? 'success' : 'danger'} /> },
          ]}
        />
      </DashboardCard>
    </div>
  );
}
