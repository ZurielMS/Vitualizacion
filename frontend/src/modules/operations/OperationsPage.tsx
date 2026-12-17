import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check, CheckCircle2, Plus, RefreshCw, ShieldAlert, Terminal, Trash2, XCircle } from 'lucide-react';
import { operationsAndReportsService, type OperationItemDto } from '../../services/operationsAndReportsService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import {
  AlertCard,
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
  SearchBar,
  StatusBadge,
} from '../../components/common';

export function OperationsPage() {
  const { hasPermission, subscribeSignalR } = useAuth();
  const { pushToast } = useToast();
  const canExecute = hasPermission('services.restart');
  const canApprove = hasPermission('settings.manage');
  const canDelete = hasPermission('infrastructure.delete');
  const qc = useQueryClient();

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);

  const [newOpen, setNewOpen] = useState(false);
  const [deletingOp, setDeletingOp] = useState<OperationItemDto | null>(null);
  const [opType, setOpType] = useState('system.healthcheck');
  const [requiresApproval, setRequiresApproval] = useState(false);
  const [timeoutSec, setTimeoutSec] = useState(120);
  const [feedback, setFeedback] = useState<{ tone: 'info' | 'critical'; msg: string } | null>(null);

  const query = useQuery({
    queryKey: ['operations', search, statusFilter, page],
    queryFn: () =>
      operationsAndReportsService.getOperations({
        search: search || undefined,
        status: statusFilter === '' ? undefined : Number(statusFilter),
        page,
        pageSize: 20,
      }),
  });

  useEffect(() => {
    return subscribeSignalR('OperationUpdated', () => {
      void qc.invalidateQueries({ queryKey: ['operations'] });
    });
  }, [subscribeSignalR, qc]);

  const enqueueMut = useMutation({
    mutationFn: () =>
      operationsAndReportsService.enqueueOperation({
        operationType: opType,
        targetResourceType: 'Platform',
        payloadJson: '{}',
        requiresApproval,
        timeoutSeconds: timeoutSec,
      }),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['operations'] });
      setNewOpen(false);
      setFeedback({ tone: 'info', msg: res.resultMessage || 'Operación encolada en RabbitMQ.' });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setFeedback({ tone: 'critical', msg: e.response?.data?.message || 'Error al encolar operación.' });
    },
  });

  const approveMut = useMutation({
    mutationFn: (id: string) => operationsAndReportsService.approveOperation(id, 'Aprobado desde Command Center'),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['operations'] }),
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setFeedback({ tone: 'critical', msg: e.response?.data?.message || 'No se pudo aprobar la operación.' });
    },
  });

  const rejectMut = useMutation({
    mutationFn: (id: string) => operationsAndReportsService.rejectOperation(id, 'Rechazado por operador'),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['operations'] }),
  });

  const retryMut = useMutation({
    mutationFn: operationsAndReportsService.retryOperation,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['operations'] }),
  });

  const cancelMut = useMutation({
    mutationFn: operationsAndReportsService.cancelOperation,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['operations'] }),
  });

  const deleteMut = useMutation({
    mutationFn: operationsAndReportsService.deleteOperation,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['operations'] });
      setDeletingOp(null);
      pushToast({ title: 'Operación eliminada del historial', tone: 'info' });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setDeletingOp(null);
      pushToast({ title: e.response?.data?.message || 'No se pudo eliminar la operación', tone: 'critical' });
    },
  });

  const items = query.data?.items || [];
  const totalOps = query.data?.totalCount ?? 0;
  const pendingCount = items.filter((o) => o.status === 'PendingApproval').length;
  const succeededCount = items.filter((o) => o.status === 'Succeeded').length;
  const failedCount = items.filter((o) => o.status === 'Failed' || o.status === 'TimedOut' || o.status === 'Rejected').length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Infrastructure Command Center"
        description="Cola asíncrona RabbitMQ, Workers con reintentos/timeouts, idempotencia y aprobaciones críticas"
        badges={<StatusBadge label={`${totalOps} operaciones`} tone="info" />}
        actions={
          canExecute ? (
            <button type="button" onClick={() => setNewOpen(true)} className="ic-btn-primary">
              <Plus className="h-4 w-4" />
              Encolar operación
            </button>
          ) : undefined
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard title="Operaciones totales" value={totalOps} hint={`Mostrando ${items.length} registros`} icon={<Terminal className="h-4 w-4" />} tone="info" />
        <KpiCard title="Pend. Aprobación" value={pendingCount} hint="Requieren autorización dual" icon={<ShieldAlert className="h-4 w-4" />} tone={pendingCount > 0 ? 'warning' : 'neutral'} />
        <KpiCard title="Completadas" value={succeededCount} hint="Ejecutadas con éxito" icon={<CheckCircle2 className="h-4 w-4" />} tone="success" />
        <KpiCard title="Fallidas / Timeout" value={failedCount} hint="Aptas para reintento" icon={<XCircle className="h-4 w-4" />} tone={failedCount > 0 ? 'danger' : 'neutral'} />
      </div>

      {feedback && <AlertCard title="Centro de Operaciones" message={feedback.msg} severity={feedback.tone} />}

      <FilterPanel onReset={() => { setSearch(''); setStatusFilter(''); setPage(1); void query.refetch(); }}>
        <SearchBar value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Buscar operación o mensaje..." />
        <select value={statusFilter} onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todos los estados</option>
          <option value="0">Pendiente Aprobación</option>
          <option value="1">En Cola</option>
          <option value="2">Ejecutando</option>
          <option value="3">Completada</option>
          <option value="4">Fallida</option>
          <option value="5">Timeout</option>
          <option value="6">Cancelada</option>
          <option value="7">Rechazada</option>
        </select>
      </FilterPanel>

      {query.isLoading ? (
        <LoadingState />
      ) : query.isError ? (
        <ErrorState message="No se pudo obtener la cola de operaciones." onRetry={() => void query.refetch()} />
      ) : (
        <DashboardCard title="Cola de Operaciones Remotas" actions={<Terminal className="h-4 w-4 text-brand-500" />}>
          <ResponsiveTable
            data={query.data?.items || []}
            keyExtractor={(o) => o.id}
            emptyTitle="Sin operaciones en cola"
            columns={[
              {
                key: 'type',
                header: 'Operación',
                render: (o) => (
                  <div>
                    <code className="text-xs font-semibold">{o.operationType}</code>
                    <p className="text-[11px] text-[var(--ic-muted)]">Solicitó: {o.requestedByUsername || '—'} · Timeout {o.timeoutSeconds}s</p>
                  </div>
                ),
              },
              {
                key: 'status',
                header: 'Estado',
                render: (o) => (
                  <div className="flex flex-wrap items-center gap-1.5">
                    <StatusBadge
                      label={o.status}
                      tone={o.status === 'Succeeded' ? 'success' : o.status === 'Failed' || o.status === 'Rejected' || o.status === 'TimedOut' ? 'danger' : o.status === 'PendingApproval' ? 'warning' : 'info'}
                    />
                    {o.requiresApproval && <ShieldAlert className="h-3.5 w-3.5 text-amber-500" />}
                  </div>
                ),
              },
              { key: 'msg', header: 'Resultado / Detalle', render: (o) => <span className="text-xs">{o.resultMessage || '—'}</span> },
              { key: 'dt', header: 'Fecha UTC', render: (o) => <span className="font-mono text-xs">{new Date(o.createdAtUtc).toISOString().slice(0, 19)}</span> },
              {
                key: 'act',
                header: 'Control',
                render: (o) => (
                  <div className="flex flex-wrap gap-1">
                    {canApprove && o.status === 'PendingApproval' && (
                      <>
                        <button type="button" onClick={() => approveMut.mutate(o.id)} title="Aprobar" className="rounded bg-emerald-600 px-2 py-1 text-xs font-semibold text-white">
                          <Check className="h-3.5 w-3.5" />
                        </button>
                        <button type="button" onClick={() => rejectMut.mutate(o.id)} title="Rechazar" className="rounded bg-rose-600 px-2 py-1 text-xs font-semibold text-white">
                          <XCircle className="h-3.5 w-3.5" />
                        </button>
                      </>
                    )}
                    {canExecute && (o.status === 'Failed' || o.status === 'TimedOut') && (
                      <button type="button" onClick={() => retryMut.mutate(o.id)} title="Reintentar" className="ic-btn-secondary min-h-[30px] px-2 py-1 text-xs">
                        <RefreshCw className="h-3.5 w-3.5" />
                      </button>
                    )}
                    {canExecute && (o.status === 'Queued' || o.status === 'PendingApproval') && (
                      <button type="button" onClick={() => cancelMut.mutate(o.id)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs text-rose-400">
                        Cancelar
                      </button>
                    )}
                    {canDelete && o.status !== 'Running' && (
                      <button type="button" onClick={() => setDeletingOp(o)} title="Eliminar operación" className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs">
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    )}
                  </div>
                ),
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

      <ResponsiveModal open={newOpen} title="Encolar operación controlada" subtitle="Solo acciones tipadas permitidas" onClose={() => setNewOpen(false)} maxWidth="max-w-md">
        <div className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Acción predefinida</label>
            <select value={opType} onChange={(e) => setOpType(e.target.value)} className="ic-select w-full">
              <option value="system.healthcheck">Verificación de salud del sistema y Worker</option>
              <option value="monitoring.evaluate">Ejecutar ciclo de evaluación Zabbix / Watchdog</option>
            </select>
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Timeout (segundos)</label>
            <input type="number" value={timeoutSec} onChange={(e) => setTimeoutSec(Number(e.target.value))} className="ic-input" />
          </div>
          <label className="flex items-center gap-2 text-xs">
            <input type="checkbox" checked={requiresApproval} onChange={(e) => setRequiresApproval(e.target.checked)} className="h-4 w-4 rounded" />
            Requerir aprobación dual de segundo administrador
          </label>
          <button type="button" onClick={() => enqueueMut.mutate()} disabled={enqueueMut.isPending} className="ic-btn-primary w-full">
            Enviar a RabbitMQ
          </button>
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingOp)}
        title="Eliminar operación"
        message={`¿Deseas eliminar el registro de operación "${deletingOp?.operationType || ''}"? Esta acción quedará auditada.`}
        confirmLabel="Eliminar"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingOp && deleteMut.mutate(deletingOp.id)}
        onCancel={() => setDeletingOp(null)}
      />
    </div>
  );
}
