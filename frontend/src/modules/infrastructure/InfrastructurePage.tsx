import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Building2, FolderGit2, Layers, Plus, Trash2 } from 'lucide-react';
import { adminService } from '../../services/adminService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  ErrorState,
  KpiCard,
  LoadingState,
  PageHeader,
  ResponsiveModal,
  ResponsiveTable,
  StatusBadge,
} from '../../components/common';

const projectSchema = z.object({
  name: z.string().min(2, 'Nombre obligatorio'),
  code: z.string().min(2, 'Código obligatorio').max(20),
  department: z.string().optional(),
  description: z.string().optional(),
});

const envSchema = z.object({
  projectId: z.string().uuid('Selecciona un proyecto'),
  name: z.string().min(2, 'Nombre obligatorio'),
  code: z.string().min(2, 'Código obligatorio').max(15),
  isProduction: z.boolean(),
});

export function InfrastructurePage() {
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const canCreate = hasPermission('infrastructure.create');
  const canDelete = hasPermission('infrastructure.delete');
  const qc = useQueryClient();

  const [projModal, setProjModal] = useState(false);
  const [envModal, setEnvModal] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [deletingTarget, setDeletingTarget] = useState<{ kind: 'project' | 'env'; id: string; name: string } | null>(null);

  const orgsQuery = useQuery({ queryKey: ['infra', 'orgs'], queryFn: adminService.getOrganizations });
  const projectsQuery = useQuery({ queryKey: ['infra', 'projects'], queryFn: adminService.getProjects });
  const envsQuery = useQuery({ queryKey: ['infra', 'envs'], queryFn: () => adminService.getEnvironments() });

  const projectForm = useForm<z.infer<typeof projectSchema>>({
    resolver: zodResolver(projectSchema),
  });
  const envForm = useForm<z.infer<typeof envSchema>>({
    resolver: zodResolver(envSchema),
    defaultValues: { isProduction: false },
  });

  const createProjectMut = useMutation({
    mutationFn: adminService.createProject,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['infra', 'projects'] });
      setProjModal(false);
      projectForm.reset();
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'Error al crear proyecto.');
    },
  });

  const createEnvMut = useMutation({
    mutationFn: adminService.createEnvironment,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['infra', 'envs'] });
      setEnvModal(false);
      envForm.reset({ isProduction: false });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'Error al crear entorno.');
    },
  });

  const deleteMut = useMutation({
    mutationFn: async (target: { kind: 'project' | 'env'; id: string }) => {
      if (target.kind === 'project') {
        await adminService.deleteProject(target.id);
      } else {
        await adminService.deleteEnvironment(target.id);
      }
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['infra', 'projects'] });
      void qc.invalidateQueries({ queryKey: ['infra', 'envs'] });
      setDeletingTarget(null);
      pushToast({ title: 'Registro eliminado', tone: 'info' });
    },
    onError: () => {
      setDeletingTarget(null);
      pushToast({ title: 'No se pudo eliminar el registro', tone: 'critical' });
    },
  });

  if (orgsQuery.isLoading || projectsQuery.isLoading || envsQuery.isLoading) {
    return <LoadingState message="Cargando estructura organizacional y proyectos..." />;
  }

  if (orgsQuery.isError || projectsQuery.isError || envsQuery.isError) {
    return (
      <ErrorState
        message="No se pudo cargar la estructura de infraestructura."
        onRetry={() => {
          void orgsQuery.refetch();
          void projectsQuery.refetch();
          void envsQuery.refetch();
        }}
      />
    );
  }

  const orgCount = orgsQuery.data?.length ?? 0;
  const projCount = projectsQuery.data?.length ?? 0;
  const envCount = envsQuery.data?.length ?? 0;
  const prodEnvCount = (envsQuery.data || []).filter((e) => e.isProduction).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Infraestructura Base"
        description="Organizaciones, proyectos y entornos reales en PostgreSQL (alcances para RBAC)"
        badges={<StatusBadge label={`${projCount} proyectos · ${envCount} entornos`} tone="info" />}
        actions={
          canCreate ? (
            <>
              <button
                type="button"
                onClick={() => {
                  setErrorMsg(null);
                  setProjModal(true);
                }}
                className="ic-btn-primary"
              >
                <Plus className="h-3.5 w-3.5" />
                Nuevo proyecto
              </button>
              <button
                type="button"
                onClick={() => {
                  setErrorMsg(null);
                  setEnvModal(true);
                }}
                className="ic-btn-secondary"
              >
                <Plus className="h-3.5 w-3.5 text-[#60A5FA]" />
                Nuevo entorno
              </button>
            </>
          ) : undefined
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Organizaciones" value={orgCount} hint="Tenants configurados" icon={<Building2 className="h-4 w-4" />} tone="info" />
        <KpiCard title="Proyectos visibles" value={projCount} hint="Filtrados por ResourceScopes" icon={<FolderGit2 className="h-4 w-4" />} tone="success" />
        <KpiCard title="Entornos registrados" value={envCount} hint={`${prodEnvCount} marcados como Producción`} icon={<Layers className="h-4 w-4" />} tone={prodEnvCount > 0 ? 'warning' : 'neutral'} />
      </div>

      <DashboardCard
        title="Proyectos visibles según tus alcances"
        subtitle="Filtrado automáticamente en backend por ResourceScopes"
        actions={<FolderGit2 className="h-4 w-4 text-brand-500" />}
      >
        <ResponsiveTable
          data={projectsQuery.data || []}
          keyExtractor={(p) => p.id}
          columns={[
            { key: 'code', header: 'Código', render: (p) => <span className="font-mono font-semibold">{p.code}</span> },
            { key: 'name', header: 'Proyecto', render: (p) => p.name },
            { key: 'dept', header: 'Departamento', render: (p) => p.department || '—' },
            {
              key: 'status',
              header: 'Estado',
              render: (p) => <StatusBadge label={p.isActive ? 'Activo' : 'Inactivo'} tone={p.isActive ? 'success' : 'neutral'} />,
            },
            ...(canDelete
              ? [
                  {
                    key: 'del',
                    header: 'Acciones',
                    render: (p: { id: string; name: string }) => (
                      <button
                        type="button"
                        onClick={() => setDeletingTarget({ kind: 'project', id: p.id, name: p.name })}
                        title="Eliminar proyecto"
                        className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    ),
                  },
                ]
              : []),
          ]}
        />
      </DashboardCard>

      <DashboardCard
        title="Entornos registrados"
        subtitle="Clasificación de producción vs entornos no productivos"
        actions={<Layers className="h-4 w-4 text-emerald-500" />}
      >
        <ResponsiveTable
          data={envsQuery.data || []}
          keyExtractor={(e) => e.id}
          columns={[
            { key: 'project', header: 'Proyecto', render: (e) => e.projectName },
            { key: 'code', header: 'Código', render: (e) => <span className="font-mono font-semibold">{e.code}</span> },
            { key: 'name', header: 'Entorno', render: (e) => e.name },
            {
              key: 'prod',
              header: 'Tipo',
              render: (e) => (
                <StatusBadge label={e.isProduction ? 'Producción' : 'No productivo'} tone={e.isProduction ? 'danger' : 'info'} />
              ),
            },
            ...(canDelete
              ? [
                  {
                    key: 'del',
                    header: 'Acciones',
                    render: (e: { id: string; name: string }) => (
                      <button
                        type="button"
                        onClick={() => setDeletingTarget({ kind: 'env', id: e.id, name: e.name })}
                        title="Eliminar entorno"
                        className="ic-btn-danger min-h-[30px] px-2 py-1 text-xs"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    ),
                  },
                ]
              : []),
          ]}
        />
      </DashboardCard>

      <ResponsiveModal open={projModal} title="Crear proyecto" onClose={() => setProjModal(false)} maxWidth="max-w-md">
        {errorMsg && <div className="mb-3"><AlertCard title="Error" message={errorMsg} severity="critical" /></div>}
        <form onSubmit={projectForm.handleSubmit((v) => createProjectMut.mutate(v))} className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Nombre</label>
            <input {...projectForm.register('name')} className="ic-input" />
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Código (ej. FIN, ERP)</label>
            <input {...projectForm.register('code')} className="ic-input font-mono uppercase" />
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Departamento</label>
            <input {...projectForm.register('department')} className="ic-input" />
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Descripción</label>
            <textarea {...projectForm.register('description')} rows={2} className="ic-input min-h-[70px] py-2" />
          </div>
          <button type="submit" disabled={createProjectMut.isPending} className="ic-btn-primary w-full">
            {createProjectMut.isPending ? 'Guardando...' : 'Crear proyecto'}
          </button>
        </form>
      </ResponsiveModal>

      <ResponsiveModal open={envModal} title="Crear entorno" onClose={() => setEnvModal(false)} maxWidth="max-w-md">
        {errorMsg && <div className="mb-3"><AlertCard title="Error" message={errorMsg} severity="critical" /></div>}
        <form onSubmit={envForm.handleSubmit((v) => createEnvMut.mutate(v))} className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Proyecto</label>
            <select {...envForm.register('projectId')} className="ic-select w-full">
              <option value="">Selecciona...</option>
              {(projectsQuery.data || []).map((p) => (
                <option key={p.id} value={p.id}>{p.name} ({p.code})</option>
              ))}
            </select>
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Nombre (ej. QA)</label>
            <input {...envForm.register('name')} className="ic-input" />
          </div>
          <div>
            <label className="mb-1 block text-xs font-medium text-[var(--ic-muted)]">Código (ej. QA)</label>
            <input {...envForm.register('code')} className="ic-input font-mono uppercase" />
          </div>
          <label className="flex items-center gap-2 text-xs font-medium">
            <input type="checkbox" {...envForm.register('isProduction')} className="h-4 w-4 rounded" />
            Entorno de Producción (requiere controles reforzados)
          </label>
          <button type="submit" disabled={createEnvMut.isPending} className="ic-btn-primary w-full">
            {createEnvMut.isPending ? 'Guardando...' : 'Crear entorno'}
          </button>
        </form>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingTarget)}
        title={deletingTarget?.kind === 'project' ? 'Eliminar proyecto' : 'Eliminar entorno'}
        message={
          deletingTarget?.kind === 'project'
            ? `¿Deseas eliminar el proyecto "${deletingTarget.name}"? También se desactivarán sus entornos asociados.`
            : `¿Deseas eliminar el entorno "${deletingTarget?.name || ''}"?`
        }
        confirmLabel="Eliminar"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingTarget && deleteMut.mutate(deletingTarget)}
        onCancel={() => setDeletingTarget(null)}
      />
    </div>
  );
}
