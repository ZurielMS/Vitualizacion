import { useQuery } from '@tanstack/react-query';
import { Clock, Layers } from 'lucide-react';
import { adminService } from '../../services/adminService';
import { AlertCard, DashboardCard, LoadingState, StatusBadge } from '../../components/common';

export function PendingPhasePage({ moduleKey, fallbackTitle }: { moduleKey: string; fallbackTitle: string }) {
  const { data, isLoading } = useQuery({
    queryKey: ['system', 'modules-status'],
    queryFn: adminService.getModulesStatus,
  });

  if (isLoading) return <LoadingState />;

  const mod = data?.modules.find((m) => m.key === moduleKey);

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h1 className="text-xl font-bold text-[var(--ic-text)] sm:text-2xl">
            {mod?.name || fallbackTitle}
          </h1>
          <p className="text-xs text-[var(--ic-muted)]">
            Estado real del módulo en el plan de implementación
          </p>
        </div>
        <StatusBadge label={`Pendiente — Fase ${mod?.phase ?? '?'}`} tone="warning" />
      </div>

      <AlertCard
        title="Módulo pendiente de conexión e implementación"
        message={`Este módulo pertenece a la Fase ${mod?.phase ?? 'posterior'} del plan maestro. Siguiendo las reglas del proyecto, no se muestran datos ficticios ni botones simulados antes de implementar su conector o agente real.`}
        severity="warning"
      />

      <DashboardCard
        title="Especificación del módulo"
        subtitle="Requisitos y dependencias técnicas registradas en el backend"
        actions={<Clock className="h-4 w-4 text-amber-500" />}
      >
        <div className="space-y-3 text-sm">
          <p className="text-[var(--ic-text)]">
            {mod?.description || 'Módulo programado para fases posteriores.'}
          </p>
          <div className="flex flex-wrap items-center gap-2 text-xs">
            <span className="font-semibold text-[var(--ic-muted)]">Permiso requerido:</span>
            <code className="rounded bg-[var(--ic-elevated)] px-2 py-0.5 font-mono bg-[var(--ic-elevated)]">
              {mod?.requiredPermission || 'infrastructure.view'}
            </code>
          </div>
          {mod && mod.dependencies.length > 0 && (
            <div className="flex flex-wrap items-center gap-2 text-xs">
              <span className="flex items-center gap-1 font-semibold text-[var(--ic-muted)]">
                <Layers className="h-3.5 w-3.5" />
                Dependencias:
              </span>
              {mod.dependencies.map((dep) => (
                <StatusBadge key={dep} label={dep} tone="info" />
              ))}
            </div>
          )}
        </div>
      </DashboardCard>
    </div>
  );
}
