import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, Edit2, Flame, Search, ShieldAlert, Trash2 } from 'lucide-react';
import { monitoringService } from '../../services/monitoringService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import type { AlertSeverity, IncidentDto } from '../../types/api';
import {
  ConfirmDialog,
  DashboardCard,
  ErrorState,
  FilterPanel,
  KpiCard,
  LoadingState,
  PageHeader,
  Pagination,
  ResponsiveModal,
  ResponsiveTable,
  StatusBadge,
} from '../../components/common';

const SEVERITY_LABEL = ['Informativa', 'Baja', 'Media', 'Alta', 'Crítica'];

export function IncidentsPage() {
  const { hasPermission, subscribeSignalR } = useAuth();
  const { pushToast } = useToast();
  const canAck = hasPermission('alerts.acknowledge');
  const qc = useQueryClient();

  const [statusFilter, setStatusFilter] = useState('');
  const [severityFilter, setSeverityFilter] = useState('');
  const [page, setPage] = useState(1);

  const [editing, setEditing] = useState<IncidentDto | null>(null);
  const [deletingIncident, setDeletingIncident] = useState<IncidentDto | null>(null);
  const [clearResolvedConfirm, setClearResolvedConfirm] = useState(false);
  const [nextStatus, setNextStatus] = useState('Investigating');
  const [notes, setNotes] = useState('');

  const query = useQuery({
    queryKey: ['incidents', statusFilter, severityFilter, page],
    queryFn: () =>
      monitoringService.getIncidents({
        status: statusFilter || undefined,
        severity: severityFilter === '' ? undefined : (Number(severityFilter) as AlertSeverity),
        page,
        pageSize: 20,
      }),
  });

  useEffect(() => {
    return subscribeSignalR('IncidentUpdated', () => {
      void qc.invalidateQueries({ queryKey: ['incidents'] });
    });
  }, [subscribeSignalR, qc]);

  const updateMut = useMutation({
    mutationFn: () =>
      monitoringService.updateIncident(editing!.id, {
        status: nextStatus,
        resolutionNotes: notes || null,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['incidents'] });
      setEditing(null);
      pushToast({ title: 'Incidente actualizado', tone: 'success' });
    },
  });

  const deleteMut = useMutation({
    mutationFn: monitoringService.deleteIncident,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['incidents'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setDeletingIncident(null);
      pushToast({ title: 'Incidente eliminado', tone: 'info' });
    },
    onError: () => {
      setDeletingIncident(null);
      pushToast({ title: 'No se pudo eliminar el incidente', tone: 'critical' });
    },
  });

  const clearResolvedMut = useMutation({
    mutationFn: monitoringService.clearResolvedIncidents,
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['incidents'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setClearResolvedConfirm(false);
      pushToast({ title: `Incidentes resueltos depurados (${res.deletedCount})`, tone: 'success' });
    },
    onError: () => {
      setClearResolvedConfirm(false);
      pushToast({ title: 'No se pudieron depurar incidentes resueltos', tone: 'critical' });
    },
  });

  const openEdit = (inc: IncidentDto) => {
    setEditing(inc);
    setNextStatus(inc.status);
    setNotes(inc.resolutionNotes || '');
  };

  const items = query.data?.items || [];
  const totalIncidents = query.data?.totalCount ?? 0;
  const openCount = items.filter((i) => i.status === 'Open').length;
  const inProgressCount = items.filter((i) => i.status === 'Investigating' || i.status === 'Mitigated').length;
  const resolvedCount = items.filter((i) => i.status === 'Resolved').length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Incidentes"
        description="Seguimiento de incidentes críticos escalados automáticamente o por operación 24/7"
        badges={<StatusBadge label={`${openCount} abiertos`} tone={openCount > 0 ? 'danger' : 'success'} />}
        actions={
          canAck ? (
            <button type="button" onClick={() => setClearResolvedConfirm(true)} className="ic-btn-secondary">
              <Trash2 className="h-4 w-4 text-rose-400" />
              Limpiar resueltos
            </button>
          ) : undefined
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard title="Total incidentes" value={totalIncidents} hint={`Mostrando ${items.length} registros`} icon={<ShieldAlert className="h-4 w-4" />} tone="info" />
        <KpiCard title="Abiertos" value={openCount} hint="Sin diagnóstico asignado" icon={<Flame className="h-4 w-4" />} tone={openCount > 0 ? 'danger' : 'neutral'} />
        <KpiCard title="En curso" value={inProgressCount} hint="Investigando / Mitigados" icon={<Search className="h-4 w-4" />} tone="warning" />
        <KpiCard title="Resueltos" value={resolvedCount} hint="Cerrados con trazabilidad" icon={<CheckCircle2 className="h-4 w-4" />} tone="success" />
      </div>

      <FilterPanel onReset={() => { setStatusFilter(''); setSeverityFilter(''); setPage(1); void query.refetch(); }}>
        <select value={statusFilter} onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todos los estados</option>
          <option value="Open">Abierto</option>
          <option value="Investigating">Investigando</option>
          <option value="Mitigated">Mitigado</option>
          <option value="Resolved">Resuelto</option>
        </select>
        <select value={severityFilter} onChange={(e) => { setSeverityFilter(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todas las severidades</option>
          {SEVERITY_LABEL.map((l, idx) => <option key={l} value={idx}>{l}</option>)}
        </select>
      </FilterPanel>

      {query.isLoading ? (
        <LoadingState />
      ) : query.isError ? (
        <ErrorState message="No se pudo obtener la lista de incidentes." onRetry={() => void query.refetch()} />
      ) : (
        <DashboardCard
          title="Bitácora de incidentes"
          subtitle="Sincronizada en tiempo real vía SignalR"
          actions={
            canAck ? (
              <button
                type="button"
                onClick={() => setClearResolvedConfirm(true)}
                className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs"
              >
                <Trash2 className="h-3.5 w-3.5 text-rose-400" />
                Limpiar resueltos
              </button>
            ) : undefined
          }
        >
          <ResponsiveTable
            data={query.data?.items || []}
            keyExtractor={(i) => i.id}
            emptyTitle="Sin incidentes registrados"
            emptyDescription="No hay incidentes abiertos con los filtros seleccionados."
            columns={[
              { key: 'sev', header: 'Severidad', render: (i) => <StatusBadge label={SEVERITY_LABEL[i.severity]} tone={i.severity >= 3 ? 'danger' : 'warning'} /> },
              { key: 'title', header: 'Incidente', render: (i) => (<div><p className="font-semibold">{i.title}</p><p className="text-xs text-[var(--ic-muted)]">{i.description}</p></div>) },
              { key: 'status', header: 'Estado', render: (i) => <StatusBadge label={i.status} tone={i.status === 'Resolved' ? 'success' : 'danger'} /> },
              { key: 'resp', header: 'Responsable', render: (i) => i.assignedToUsername || 'Sin asignar' },
              { key: 'date', header: 'Creado UTC', render: (i) => <span className="font-mono text-xs">{new Date(i.createdAtUtc).toISOString().slice(0, 19)}</span> },
              {
                key: 'act',
                header: 'Gestionar',
                render: (i) =>
                  canAck ? (
                    <div className="flex flex-wrap items-center gap-1.5">
                      <button type="button" onClick={() => openEdit(i)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
                        <Edit2 className="h-3.5 w-3.5" />
                        Actualizar
                      </button>
                      <button
                        type="button"
                        onClick={() => setDeletingIncident(i)}
                        title="Eliminar incidente"
                        className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  ) : null,
              },
            ]}
          />
          {query.data && (
            <div className="mt-4">
              <Pagination page={query.data.page} totalPages={query.data.totalPages} totalCount={query.data.totalCount} onPageChange={setPage} />
            </div>
          )}
        </DashboardCard>
      )}

      <ResponsiveModal open={Boolean(editing)} title={`Gestionar incidente`} onClose={() => setEditing(null)} maxWidth="max-w-md">
        <div className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Estado</label>
            <select value={nextStatus} onChange={(e) => setNextStatus(e.target.value)} className="ic-select w-full">
              <option value="Open">Abierto</option>
              <option value="Investigating">Investigando</option>
              <option value="Mitigated">Mitigado</option>
              <option value="Resolved">Resuelto</option>
            </select>
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Notas de diagnóstico / resolución</label>
            <textarea rows={3} value={notes} onChange={(e) => setNotes(e.target.value)} className="ic-input min-h-[84px] py-2" />
          </div>
          <button type="button" onClick={() => updateMut.mutate()} disabled={updateMut.isPending} className="ic-btn-primary w-full">
            Guardar cambios
          </button>
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingIncident)}
        title="Eliminar incidente"
        message={`¿Deseas eliminar el incidente "${deletingIncident?.title || ''}"? Esta acción quedará registrada en auditoría.`}
        confirmLabel="Eliminar"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingIncident && deleteMut.mutate(deletingIncident.id)}
        onCancel={() => setDeletingIncident(null)}
      />

      <ConfirmDialog
        open={clearResolvedConfirm}
        title="Limpiar incidentes resueltos"
        message="Se eliminarán los incidentes marcados como Resuelto. Esta operación quedará registrada en la bitácora."
        confirmLabel="Depurar resueltos"
        isPending={clearResolvedMut.isPending}
        onConfirm={() => clearResolvedMut.mutate()}
        onCancel={() => setClearResolvedConfirm(false)}
      />
    </div>
  );
}
