import { useQuery } from '@tanstack/react-query';
import { AlertTriangle, Database, HardDrive } from 'lucide-react';
import { workloadsService } from '../../services/workloadsService';
import { DashboardCard, ErrorState, KpiCard, LoadingState, PageHeader, ResponsiveTable, StatusBadge } from '../../components/common';

export function StoragePage() {
  const query = useQuery({ queryKey: ['storage', 'all'], queryFn: workloadsService.getStorage });

  if (query.isLoading) return <LoadingState message="Consultando unidades, particiones y discos..." />;
  if (query.isError) return <ErrorState message="No se pudo obtener el almacenamiento." onRetry={() => void query.refetch()} />;

  const items = query.data || [];
  const totalGb = items.reduce((s, d) => s + d.capacityBytes / 1073741824, 0);
  const usedGb = items.reduce((s, d) => s + d.usedBytes / 1073741824, 0);
  const criticalCount = items.filter((d) => d.usedPercent >= 85).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Almacenamiento"
        description="Discos físicos, particiones, discos virtuales VHD/VHDX y Azure Managed Disks"
        badges={<StatusBadge label={`${items.length} volúmenes`} tone={criticalCount > 0 ? 'warning' : 'success'} />}
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard title="Discos y volúmenes" value={items.length} hint="Inventario consolidado" icon={<HardDrive className="h-4 w-4" />} tone="info" />
        <KpiCard title="Capacidad total" value={`${totalGb.toFixed(1)} GB`} hint="Asignada en nodos" icon={<Database className="h-4 w-4" />} tone="neutral" />
        <KpiCard title="Espacio utilizado" value={`${usedGb.toFixed(1)} GB`} hint={totalGb > 0 ? `${Math.round((usedGb / totalGb) * 100)}% ocupación global` : 'Sin datos'} icon={<HardDrive className="h-4 w-4" />} tone="success" />
        <KpiCard title="Umbral crítico (>85%)" value={criticalCount} hint="Volúmenes con poco espacio" icon={<AlertTriangle className="h-4 w-4" />} tone={criticalCount > 0 ? 'danger' : 'success'} />
      </div>

      <DashboardCard title="Inventario de Almacenamiento" subtitle="Actualizado desde agentes e hipervisores" actions={<HardDrive className="h-4 w-4 text-[#60A5FA]" />}>
        <ResponsiveTable
          data={items}
          keyExtractor={(d) => d.id}
          emptyTitle="Sin discos registrados"
          emptyDescription="Despliega agentes o sincroniza Azure/Hyper-V para visualizar la capacidad y uso de discos."
          columns={[
            { key: 'host', header: 'Servidor / Host', render: (d) => <span className="font-semibold text-[var(--ic-text)]">{d.hostname || '—'}</span> },
            { key: 'name', header: 'Unidad / Disco', render: (d) => <div><p className="font-semibold">{d.name}</p><p className="font-mono text-[11px] text-[var(--ic-muted)]">{d.mountPoint || '—'} · {d.fileSystem || d.diskType}</p></div> },
            { key: 'cap', header: 'Capacidad', render: (d) => <span className="font-mono text-xs">{(d.capacityBytes / 1073741824).toFixed(1)} GB</span> },
            {
              key: 'use',
              header: 'Uso',
              render: (d) => (
                <div className="w-40 space-y-1">
                  <div className="flex justify-between font-mono text-[11px]">
                    <span>{d.usedPercent}%</span>
                    <span className="text-[var(--ic-muted)]">{(d.usedBytes / 1073741824).toFixed(1)} GB</span>
                  </div>
                  <div className="h-2 w-full overflow-hidden rounded-full bg-[var(--ic-elevated)]">
                    <div className={`h-full rounded-full ${d.usedPercent >= 85 ? 'bg-rose-500' : d.usedPercent >= 70 ? 'bg-amber-500' : 'bg-emerald-500'}`} style={{ width: `${Math.min(100, d.usedPercent)}%` }} />
                  </div>
                </div>
              ),
            },
            {
              key: 'alert',
              header: 'Estado',
              render: (d) => <StatusBadge label={d.usedPercent >= 85 ? 'Crítico (>85%)' : 'Saludable'} tone={d.usedPercent >= 85 ? 'danger' : 'success'} />,
            },
          ]}
        />
      </DashboardCard>
    </div>
  );
}
