import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { CheckCircle2, FileCheck2, ShieldAlert } from 'lucide-react';
import { adminService } from '../../services/adminService';
import {
  DashboardCard,
  ErrorState,
  FilterPanel,
  KpiCard,
  LoadingState,
  PageHeader,
  Pagination,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
} from '../../components/common';

export function AuditPage() {
  const [search, setSearch] = useState('');
  const [outcomeFilter, setOutcomeFilter] = useState<'all' | 'true' | 'false'>('all');
  const [page, setPage] = useState(1);

  const auditQuery = useQuery({
    queryKey: ['audit', search, outcomeFilter, page],
    queryFn: () =>
      adminService.getAuditLogs({
        search: search || undefined,
        succeeded: outcomeFilter === 'all' ? undefined : outcomeFilter === 'true',
        page,
        pageSize: 20,
      }),
  });

  const auditItems = auditQuery.data?.items || [];
  const totalEvents = auditQuery.data?.totalCount ?? 0;
  const okEvents = auditItems.filter((a) => a.succeeded).length;
  const failEvents = auditItems.filter((a) => !a.succeeded).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Auditoría Inmutable"
        description="Registro cronológico UTC de accesos, cambios de permisos, sesiones y operaciones de seguridad"
        badges={<StatusBadge label="Solo lectura · UTC" tone="info" />}
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Eventos registrados" value={totalEvents} hint={`Mostrando ${auditItems.length} en página`} icon={<FileCheck2 className="h-4 w-4" />} tone="info" />
        <KpiCard title="Exitosos (pág.)" value={okEvents} hint="Operaciones autorizadas" icon={<CheckCircle2 className="h-4 w-4" />} tone="success" />
        <KpiCard title="Fallidos / Bloqueados" value={failEvents} hint="Intentos rechazados" icon={<ShieldAlert className="h-4 w-4" />} tone={failEvents > 0 ? 'danger' : 'neutral'} />
      </div>

      <FilterPanel
        onReset={() => {
          setSearch('');
          setOutcomeFilter('all');
          setPage(1);
          void auditQuery.refetch();
        }}
      >
        <SearchBar
          value={search}
          onChange={(v) => {
            setSearch(v);
            setPage(1);
          }}
          placeholder="Buscar usuario, acción, IP o entidad..."
        />
        <select
          value={outcomeFilter}
          onChange={(e) => {
            setOutcomeFilter(e.target.value as 'all' | 'true' | 'false');
            setPage(1);
          }}
          className="ic-select"
        >
          <option value="all">Todos los resultados</option>
          <option value="true">Solo exitosos</option>
          <option value="false">Solo fallidos / bloqueados</option>
        </select>
      </FilterPanel>

      {auditQuery.isLoading ? (
        <LoadingState message="Consultando registros de auditoría..." />
      ) : auditQuery.isError ? (
        <ErrorState message="No se pudo obtener la bitácora de auditoría." onRetry={() => void auditQuery.refetch()} />
      ) : (
        <DashboardCard title="Bitácora de eventos" subtitle="Protegida contra modificación o borrado">
          <ResponsiveTable
            data={auditQuery.data?.items || []}
            keyExtractor={(a) => a.id}
            columns={[
              {
                key: 'utc',
                header: 'Fecha UTC',
                render: (a) => (
                  <span className="whitespace-nowrap font-mono text-xs">
                    {new Date(a.createdAtUtc).toISOString().replace('T', ' ').slice(0, 19)}
                  </span>
                ),
              },
              {
                key: 'actor',
                header: 'Usuario',
                render: (a) => a.actorUsername || 'Sistema / Anónimo',
              },
              {
                key: 'action',
                header: 'Acción',
                render: (a) => <code className="rounded bg-[var(--ic-elevated)] px-1.5 py-0.5 text-xs bg-[var(--ic-elevated)]">{a.action}</code>,
              },
              {
                key: 'entity',
                header: 'Recurso',
                render: (a) => (
                  <span className="text-xs">
                    {a.entityType}
                    {a.entityId ? ` (${a.entityId.slice(0, 8)}…)` : ''}
                  </span>
                ),
              },
              {
                key: 'ip',
                header: 'IP Origen',
                render: (a) => <span className="font-mono text-xs">{a.sourceIpAddress || '—'}</span>,
              },
              {
                key: 'result',
                header: 'Resultado',
                render: (a) => (
                  <StatusBadge label={a.succeeded ? 'Exitoso' : 'Fallido'} tone={a.succeeded ? 'success' : 'danger'} />
                ),
              },
            ]}
          />
          {auditQuery.data && (
            <div className="mt-4">
              <Pagination
                page={auditQuery.data.page}
                totalPages={auditQuery.data.totalPages}
                totalCount={auditQuery.data.totalCount}
                onPageChange={setPage}
              />
            </div>
          )}
        </DashboardCard>
      )}
    </div>
  );
}
