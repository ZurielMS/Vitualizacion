import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Download, FileBarChart } from 'lucide-react';
import { operationsAndReportsService } from '../../services/operationsAndReportsService';
import { adminService } from '../../services/adminService';
import { useAuth } from '../../store/AuthContext';
import {
  DashboardCard,
  ErrorState,
  FilterPanel,
  KpiCard,
  LoadingState,
  PageHeader,
  ResponsiveTable,
  StatusBadge,
} from '../../components/common';

const REPORT_TYPES = [
  { value: 'inventory', label: 'Inventario de Servidores' },
  { value: 'availability', label: 'Disponibilidad' },
  { value: 'virtual-machines', label: 'Máquinas Virtuales' },
  { value: 'alerts', label: 'Alertas' },
  { value: 'incidents', label: 'Incidentes' },
  { value: 'agents', label: 'Agentes' },
  { value: 'operations', label: 'Operaciones Remotas' },
  { value: 'audit', label: 'Auditoría' },
];

export function ReportsPage() {
  const { hasPermission } = useAuth();
  const canExport = hasPermission('reports.export');

  const [reportType, setReportType] = useState('inventory');
  const [projectId, setProjectId] = useState('');
  const [dateFrom, setDateFrom] = useState('');
  const [dateTo, setDateTo] = useState('');
  const [exporting, setExporting] = useState<string | null>(null);

  const projectsQuery = useQuery({ queryKey: ['infra', 'projects'], queryFn: adminService.getProjects });

  const previewQuery = useQuery({
    queryKey: ['reports', 'preview', reportType, projectId, dateFrom, dateTo],
    queryFn: () =>
      operationsAndReportsService.previewReport({
        type: reportType,
        projectId: projectId || undefined,
        dateFrom: dateFrom || undefined,
        dateTo: dateTo || undefined,
      }),
  });

  const handleExport = async (format: 'csv' | 'xlsx' | 'pdf') => {
    setExporting(format);
    try {
      await operationsAndReportsService.downloadReport({
        type: reportType,
        format,
        projectId: projectId || undefined,
        dateFrom: dateFrom || undefined,
        dateTo: dateTo || undefined,
      });
    } finally {
      setExporting(null);
    }
  };

  const columns = (previewQuery.data?.columns || []).map((col) => ({
    key: col,
    header: col,
    render: (row: Record<string, string>) => <span className="text-xs">{row[col] ?? '—'}</span>,
  }));

  const rowsCount = previewQuery.data?.rows.length || 0;
  const colsCount = columns.length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Reportes"
        description="Consultas en vivo y exportación real en PDF, Excel (.xlsx) y CSV"
        badges={<StatusBadge label={`${rowsCount} registros`} tone="info" />}
        actions={
          canExport ? (
            <>
              {(['pdf', 'xlsx', 'csv'] as const).map((fmt, idx) => (
                <button
                  key={fmt}
                  type="button"
                  disabled={Boolean(exporting)}
                  onClick={() => void handleExport(fmt)}
                  className={idx === 0 ? 'ic-btn-primary uppercase' : 'ic-btn-secondary uppercase'}
                >
                  <Download className={`h-3.5 w-3.5 ${idx === 0 ? '' : 'text-[#60A5FA]'}`} />
                  {exporting === fmt ? 'Generando...' : `Exportar ${fmt}`}
                </button>
              ))}
            </>
          ) : undefined
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Reporte seleccionado" value={REPORT_TYPES.find((r) => r.value === reportType)?.label || reportType} hint="Consulta directa a PostgreSQL" icon={<FileBarChart className="h-4 w-4" />} tone="info" />
        <KpiCard title="Filas en vista previa" value={rowsCount} hint="Coincidentes con el filtro" icon={<FileBarChart className="h-4 w-4" />} tone="success" />
        <KpiCard title="Columnas exportables" value={colsCount} hint="PDF / XLSX / CSV disponibles" icon={<Download className="h-4 w-4" />} tone="neutral" />
      </div>

      <FilterPanel onReset={() => { setProjectId(''); setDateFrom(''); setDateTo(''); void previewQuery.refetch(); }}>
        <select value={reportType} onChange={(e) => setReportType(e.target.value)} className="ic-select">
          {REPORT_TYPES.map((r) => <option key={r.value} value={r.value}>{r.label}</option>)}
        </select>

        <select value={projectId} onChange={(e) => setProjectId(e.target.value)} className="ic-select">
          <option value="">Todos los proyectos</option>
          {(projectsQuery.data || []).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
        </select>

        <input type="date" value={dateFrom} onChange={(e) => setDateFrom(e.target.value)} className="ic-input w-auto text-xs" />
        <input type="date" value={dateTo} onChange={(e) => setDateTo(e.target.value)} className="ic-input w-auto text-xs" />
      </FilterPanel>

      {previewQuery.isLoading ? (
        <LoadingState message="Generando vista previa del reporte..." />
      ) : previewQuery.isError ? (
        <ErrorState message="No se pudo generar el reporte." onRetry={() => void previewQuery.refetch()} />
      ) : (
        <DashboardCard
          title={previewQuery.data?.reportType || 'Vista previa'}
          subtitle={`Total de registros: ${previewQuery.data?.rows.length || 0}`}
          actions={<FileBarChart className="h-4 w-4 text-brand-500" />}
        >
          <ResponsiveTable
            data={previewQuery.data?.rows || []}
            keyExtractor={(row, idx) => `${idx}-${Object.values(row)[0] || ''}`}
            columns={columns}
          />
        </DashboardCard>
      )}
    </div>
  );
}
