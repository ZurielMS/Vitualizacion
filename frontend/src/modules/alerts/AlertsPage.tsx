import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, Bell, Check, CheckCheck, ShieldAlert, Trash2 } from 'lucide-react';
import { monitoringService } from '../../services/monitoringService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import type { AlertDto, AlertSeverity, AlertStatus } from '../../types/api';
import {
  ConfirmDialog,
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

const SEVERITY_LABEL = ['Informativa', 'Baja', 'Media', 'Alta', 'Crítica'];
const STATUS_LABEL = ['Activa', 'Reconocida', 'Resuelta'];

export function AlertsPage() {
  const { hasPermission, subscribeSignalR } = useAuth();
  const { pushToast } = useToast();
  const canAck = hasPermission('alerts.acknowledge');
  const qc = useQueryClient();

  const [search, setSearch] = useState('');
  const [severity, setSeverity] = useState<string>('');
  const [status, setStatus] = useState<string>('');
  const [page, setPage] = useState(1);
  const [deletingAlert, setDeletingAlert] = useState<AlertDto | null>(null);
  const [clearResolvedConfirm, setClearResolvedConfirm] = useState(false);

  const alertsQuery = useQuery({
    queryKey: ['alerts', search, severity, status, page],
    queryFn: () =>
      monitoringService.getAlerts({
        search: search || undefined,
        severity: severity === '' ? undefined : (Number(severity) as AlertSeverity),
        status: status === '' ? undefined : (Number(status) as AlertStatus),
        page,
        pageSize: 20,
      }),
  });

  useEffect(() => {
    return subscribeSignalR('AlertTriggered', () => {
      void qc.invalidateQueries({ queryKey: ['alerts'] });
    });
  }, [subscribeSignalR, qc]);

  const ackMut = useMutation({
    mutationFn: monitoringService.acknowledgeAlert,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['alerts'] }),
  });

  const resolveMut = useMutation({
    mutationFn: monitoringService.resolveAlert,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['alerts'] }),
  });

  const deleteMut = useMutation({
    mutationFn: monitoringService.deleteAlert,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['alerts'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setDeletingAlert(null);
      pushToast({ title: 'Alerta eliminada', tone: 'info' });
    },
    onError: () => {
      setDeletingAlert(null);
      pushToast({ title: 'Error al eliminar alerta', tone: 'critical' });
    },
  });

  const clearResolvedMut = useMutation({
    mutationFn: monitoringService.clearResolvedAlerts,
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['alerts'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      setClearResolvedConfirm(false);
      pushToast({ title: `Alertas resueltas depuradas (${res.deletedCount})`, tone: 'success' });
    },
    onError: () => {
      setClearResolvedConfirm(false);
      pushToast({ title: 'No se pudieron depurar alertas resueltas', tone: 'critical' });
    },
  });

  const items = alertsQuery.data?.items || [];
  const totalAlerts = alertsQuery.data?.totalCount ?? 0;
  const activeCount = items.filter((a) => a.status === 0).length;
  const criticalCount = items.filter((a) => a.severity >= 3 && a.status !== 2).length;
  const resolvedCount = items.filter((a) => a.status === 2).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Alertas"
        description="Alertas generadas por Zabbix, Prometheus, Watchdog y reglas 24/7 en tiempo real"
        badges={<StatusBadge label={`${activeCount} activas en página`} tone={activeCount > 0 ? 'danger' : 'success'} />}
        actions={
          canAck ? (
            <button type="button" onClick={() => setClearResolvedConfirm(true)} className="ic-btn-secondary">
              <Trash2 className="h-4 w-4 text-rose-400" />
              Limpiar resueltas
            </button>
          ) : undefined
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard title="Alertas filtradas" value={totalAlerts} hint={`Mostrando ${items.length} registros`} icon={<Bell className="h-4 w-4" />} tone="info" />
        <KpiCard title="Activas" value={activeCount} hint="Pendientes de reconocimiento" icon={<AlertTriangle className="h-4 w-4" />} tone={activeCount > 0 ? 'warning' : 'neutral'} />
        <KpiCard title="Altas / Críticas" value={criticalCount} hint="Atención prioritaria" icon={<ShieldAlert className="h-4 w-4" />} tone={criticalCount > 0 ? 'danger' : 'success'} />
        <KpiCard title="Resueltas" value={resolvedCount} hint="Listas para depurar si deseas" icon={<CheckCheck className="h-4 w-4" />} tone="success" />
      </div>

      <FilterPanel
        onReset={() => {
          setSearch('');
          setSeverity('');
          setStatus('');
          setPage(1);
          void alertsQuery.refetch();
        }}
      >
        <SearchBar value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Buscar alerta, regla o mensaje..." />
        <select value={severity} onChange={(e) => { setSeverity(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todas las severidades</option>
          {SEVERITY_LABEL.map((l, idx) => <option key={l} value={idx}>{l}</option>)}
        </select>
        <select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} className="ic-select">
          <option value="">Todos los estados</option>
          {STATUS_LABEL.map((l, idx) => <option key={l} value={idx}>{l}</option>)}
        </select>
      </FilterPanel>

      {alertsQuery.isLoading ? (
        <LoadingState />
      ) : alertsQuery.isError ? (
        <ErrorState message="No se pudo obtener el historial de alertas." onRetry={() => void alertsQuery.refetch()} />
      ) : (
        <DashboardCard
          title="Listado de alertas"
          subtitle="Reconocimiento, resolución y depuración auditados en backend"
          actions={
            canAck ? (
              <button
                type="button"
                onClick={() => setClearResolvedConfirm(true)}
                className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs"
              >
                <Trash2 className="h-3.5 w-3.5 text-rose-400" />
                Limpiar resueltas
              </button>
            ) : undefined
          }
        >
          <ResponsiveTable
            data={alertsQuery.data?.items || []}
            keyExtractor={(a) => a.id}
            emptyTitle="Sin alertas activas"
            emptyDescription="No hay alertas registradas con los filtros seleccionados."
            columns={[
              { key: 'sev', header: 'Severidad', render: (a) => <StatusBadge label={SEVERITY_LABEL[a.severity]} tone={a.severity >= 3 ? 'danger' : a.severity === 2 ? 'warning' : 'info'} /> },
              { key: 'rule', header: 'Regla / Origen', render: (a) => (<div><p className="font-semibold">{a.ruleName}</p><p className="text-xs text-[var(--ic-muted)]">{a.source} {a.hostname ? `· ${a.hostname}` : ''}</p></div>) },
              { key: 'msg', header: 'Mensaje', render: (a) => <span className="text-xs">{a.message}</span> },
              { key: 'status', header: 'Estado', render: (a) => <StatusBadge label={STATUS_LABEL[a.status]} tone={a.status === 2 ? 'success' : a.status === 1 ? 'info' : 'danger'} /> },
              { key: 'date', header: 'Fecha UTC', render: (a) => <span className="font-mono text-xs">{new Date(a.createdAtUtc).toISOString().slice(0, 19)}</span> },
              {
                key: 'actions',
                header: 'Acciones',
                render: (a) =>
                  canAck ? (
                    <div className="flex flex-wrap items-center gap-1.5">
                      {a.status === 0 && (
                        <button type="button" onClick={() => ackMut.mutate(a.id)} className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs">
                          <Check className="h-3.5 w-3.5" />
                          Reconocer
                        </button>
                      )}
                      {a.status !== 2 && (
                        <button type="button" onClick={() => resolveMut.mutate(a.id)} className="inline-flex min-h-[30px] items-center gap-1 rounded-lg bg-emerald-600 px-2.5 py-1 text-xs font-medium text-white hover:bg-emerald-500">
                          <CheckCheck className="h-3.5 w-3.5" />
                          Resolver
                        </button>
                      )}
                      <button
                        type="button"
                        onClick={() => setDeletingAlert(a)}
                        title="Eliminar alerta"
                        className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  ) : null,
              },
            ]}
          />
          {alertsQuery.data && (
            <div className="mt-4">
              <Pagination page={alertsQuery.data.page} totalPages={alertsQuery.data.totalPages} totalCount={alertsQuery.data.totalCount} onPageChange={setPage} />
            </div>
          )}
        </DashboardCard>
      )}

      <ConfirmDialog
        open={Boolean(deletingAlert)}
        title="Eliminar alerta"
        message={`¿Deseas eliminar la alerta "${deletingAlert?.ruleName || ''}" del historial operativo?`}
        confirmLabel="Eliminar"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingAlert && deleteMut.mutate(deletingAlert.id)}
        onCancel={() => setDeletingAlert(null)}
      />

      <ConfirmDialog
        open={clearResolvedConfirm}
        title="Limpiar alertas resueltas"
        message="Se eliminarán todas las alertas que ya fueron marcadas como resueltas. Esta acción queda registrada en auditoría."
        confirmLabel="Depurar resueltas"
        isPending={clearResolvedMut.isPending}
        onConfirm={() => clearResolvedMut.mutate()}
        onCancel={() => setClearResolvedConfirm(false)}
      />
    </div>
  );
}
