import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Check,
  CheckSquare,
  Edit2,
  Eye,
  KeyRound,
  Layers,
  Minus,
  Plus,
  Shield,
  ShieldCheck,
  Trash2,
  Users,
} from 'lucide-react';
import { adminService } from '../../services/adminService';
import { useToast } from '../../store/ToastContext';
import type { PermissionDto, RoleDetailDto } from '../../types/api';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  Drawer,
  EmptyState,
  ErrorState,
  FilterPanel,
  KpiCard,
  LoadingSkeleton,
  PageHeader,
  ResponsiveModal,
  SearchBar,
  StatusBadge,
  Tabs,
} from '../../components/common';

export function RolesPage() {
  const qc = useQueryClient();
  const { pushToast } = useToast();
  const rolesQuery = useQuery({ queryKey: ['roles'], queryFn: adminService.getRoles, staleTime: 20_000 });
  const permsQuery = useQuery({ queryKey: ['permissions'], queryFn: adminService.getPermissions, staleTime: 60_000 });

  const [tab, setTab] = useState<'catalog' | 'matrix'>('catalog');
  const [search, setSearch] = useState('');
  const [roleTypeFilter, setRoleTypeFilter] = useState<'all' | 'system' | 'custom'>('all');
  const [moduleFilter, setModuleFilter] = useState('');

  const [inspectRole, setInspectRole] = useState<RoleDetailDto | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingRole, setEditingRole] = useState<RoleDetailDto | null>(null);
  const [deletingRole, setDeletingRole] = useState<RoleDetailDto | null>(null);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [selectedPerms, setSelectedPerms] = useState<string[]>([]);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const roles = rolesQuery.data || [];
  const allPerms = permsQuery.data || [];

  const permModuleLookup = useMemo(() => {
    const map = new Map<string, string>();
    for (const p of allPerms) {
      map.set(p.code, p.module);
    }
    return map;
  }, [allPerms]);

  const groupedPerms = useMemo(() => {
    const map = new Map<string, PermissionDto[]>();
    for (const p of allPerms) {
      const list = map.get(p.module) || [];
      list.push(p);
      map.set(p.module, list);
    }
    return Array.from(map.entries());
  }, [allPerms]);

  const filteredRoles = useMemo(() => {
    const q = search.trim().toLowerCase();
    return roles.filter((r) => {
      if (roleTypeFilter === 'system' && !r.isSystemRole) return false;
      if (roleTypeFilter === 'custom' && r.isSystemRole) return false;
      if (q && !r.name.toLowerCase().includes(q) && !r.code.toLowerCase().includes(q) && !(r.description || '').toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [roles, search, roleTypeFilter]);

  const filteredMatrixPerms = useMemo(() => {
    const q = search.trim().toLowerCase();
    return allPerms.filter((p) => {
      if (moduleFilter && p.module !== moduleFilter) return false;
      if (q && !p.code.toLowerCase().includes(q) && !p.description.toLowerCase().includes(q) && !p.module.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [allPerms, search, moduleFilter]);

  const totalAssignedAccounts = useMemo(
    () => roles.reduce((sum, r) => sum + r.assignedUsersCount, 0),
    [roles],
  );
  const customRolesCount = useMemo(() => roles.filter((r) => !r.isSystemRole).length, [roles]);

  const summarizeRoleModules = (permissionCodes: string[]) => {
    const counts = new Map<string, number>();
    for (const code of permissionCodes) {
      const mod = permModuleLookup.get(code) || code.split('.')[0];
      counts.set(mod, (counts.get(mod) || 0) + 1);
    }
    return Array.from(counts.entries()).sort((a, b) => b[1] - a[1]);
  };

  const saveMut = useMutation({
    mutationFn: async () => {
      if (editingRole) {
        return adminService.updateRole(editingRole.id, { name, description, permissionCodes: selectedPerms });
      }
      return adminService.createRole({ name, description, permissionCodes: selectedPerms });
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['roles'] });
      setModalOpen(false);
      pushToast({
        title: editingRole ? 'Rol actualizado' : 'Rol personalizado creado',
        message: `Matriz RBAC guardada con ${selectedPerms.length} permisos.`,
        tone: 'success',
      });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'Error al guardar rol.');
    },
  });

  const deleteMut = useMutation({
    mutationFn: adminService.deleteRole,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['roles'] });
      setDeletingRole(null);
      pushToast({ title: 'Rol eliminado', message: 'El rol personalizado fue eliminado.', tone: 'info' });
    },
  });

  const openCreate = () => {
    setErrorMsg(null);
    setEditingRole(null);
    setName('');
    setDescription('');
    setSelectedPerms([]);
    setModalOpen(true);
  };

  const openEdit = (role: RoleDetailDto) => {
    setErrorMsg(null);
    setEditingRole(role);
    setName(role.name);
    setDescription(role.description || '');
    setSelectedPerms(role.permissionCodes);
    setModalOpen(true);
  };

  const togglePerm = (code: string) => {
    setSelectedPerms((prev) =>
      prev.includes(code) ? prev.filter((c) => c !== code) : [...prev, code],
    );
  };

  const toggleModulePerms = (perms: PermissionDto[]) => {
    const codes = perms.map((p) => p.code);
    const allSelected = codes.every((c) => selectedPerms.includes(c));
    setSelectedPerms((prev) =>
      allSelected
        ? prev.filter((c) => !codes.includes(c))
        : Array.from(new Set([...prev, ...codes])),
    );
  };

  if (rolesQuery.isLoading || permsQuery.isLoading) {
    return <LoadingSkeleton rows={4} />;
  }

  if (rolesQuery.isError || permsQuery.isError) {
    return <ErrorState message="No se pudo cargar la configuración de roles." onRetry={() => void rolesQuery.refetch()} />;
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title="Roles y Permisos (RBAC)"
        description="Gobierno de acceso granular por rol y alcance de recurso validado en backend."
        actions={
          <button type="button" onClick={openCreate} className="ic-btn-primary">
            <Plus className="h-3.5 w-3.5" />
            Nuevo rol personalizado
          </button>
        }
      />

      {/* Resumen KPI RBAC */}
      <section className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <KpiCard
          title="Roles configurados"
          value={roles.length}
          hint={`${roles.length - customRolesCount} de sistema · ${customRolesCount} personalizados`}
          icon={<Shield className="h-5 w-5" />}
          tone="info"
        />
        <KpiCard
          title="Permisos granulares"
          value={allPerms.length}
          hint="Catálogo verificado en PostgreSQL"
          icon={<KeyRound className="h-5 w-5" />}
          tone="success"
        />
        <KpiCard
          title="Módulos protegidos"
          value={groupedPerms.length}
          hint="Control por organización, proyecto o host"
          icon={<Layers className="h-5 w-5" />}
          tone="info"
        />
        <KpiCard
          title="Asignaciones activas"
          value={totalAssignedAccounts}
          hint="Cuentas vinculadas a roles"
          icon={<Users className="h-5 w-5" />}
          tone="neutral"
        />
      </section>

      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <Tabs
          activeKey={tab}
          onChange={setTab}
          items={[
            { key: 'catalog', label: 'Catálogo de roles', icon: <ShieldCheck className="h-4 w-4" />, badge: filteredRoles.length },
            { key: 'matrix', label: 'Matriz comparativa RBAC', icon: <CheckSquare className="h-4 w-4" />, badge: allPerms.length },
          ]}
        />
      </div>

      <FilterPanel
        onReset={() => {
          setSearch('');
          setRoleTypeFilter('all');
          setModuleFilter('');
          void rolesQuery.refetch();
        }}
      >
        <SearchBar
          value={search}
          onChange={setSearch}
          placeholder={tab === 'catalog' ? 'Buscar rol o descripción...' : 'Buscar permiso o módulo...'}
        />

        {tab === 'catalog' ? (
          <select
            aria-label="Filtrar por tipo de rol"
            value={roleTypeFilter}
            onChange={(e) => setRoleTypeFilter(e.target.value as 'all' | 'system' | 'custom')}
            className="ic-select"
          >
            <option value="all">Todos los roles</option>
            <option value="system">Solo roles de sistema</option>
            <option value="custom">Solo personalizados</option>
          </select>
        ) : (
          <select
            aria-label="Filtrar por módulo"
            value={moduleFilter}
            onChange={(e) => setModuleFilter(e.target.value)}
            className="ic-select"
          >
            <option value="">Todos los módulos ({groupedPerms.length})</option>
            {groupedPerms.map(([mod]) => (
              <option key={mod} value={mod}>{mod}</option>
            ))}
          </select>
        )}
      </FilterPanel>

      {/* PESTAÑA 1: CATÁLOGO DE ROLES UNIFORME */}
      {tab === 'catalog' && (
        filteredRoles.length === 0 ? (
          <EmptyState title="Sin roles coincidentes" description="Ajusta la búsqueda o crea un rol personalizado." />
        ) : (
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
            {filteredRoles.map((role) => {
              const coveragePct = allPerms.length > 0 ? Math.round((role.permissionCodes.length / allPerms.length) * 100) : 0;
              const modSummary = summarizeRoleModules(role.permissionCodes);
              const isSuperAdmin = role.code === 'superadministrador';

              return (
                <article
                  key={role.id}
                  className="flex h-full flex-col justify-between rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-5 shadow-card transition hover:border-[#3B82F6]/50"
                >
                  <div>
                    {/* Cabecera del rol */}
                    <div className="flex items-start justify-between gap-3">
                      <div className="flex items-start gap-3 min-w-0">
                        <div
                          className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border ${
                            isSuperAdmin
                              ? 'border-[#10B981]/30 bg-[#10B981]/15 text-[#10B981]'
                              : role.isSystemRole
                                ? 'border-[#3B82F6]/30 bg-[#3B82F6]/15 text-[#60A5FA]'
                                : 'border-[#F59E0B]/30 bg-[#F59E0B]/15 text-[#F59E0B]'
                          }`}
                        >
                          {isSuperAdmin ? <ShieldCheck className="h-5 w-5" /> : <Shield className="h-5 w-5" />}
                        </div>
                        <div className="min-w-0">
                          <h3 className="truncate text-base font-semibold text-[var(--ic-text)]">{role.name}</h3>
                          <p className="truncate font-mono text-[11px] text-[var(--ic-muted)]">{role.code}</p>
                        </div>
                      </div>

                      <StatusBadge
                        label={role.isSystemRole ? 'Sistema' : 'Personalizado'}
                        tone={role.isSystemRole ? 'info' : 'success'}
                      />
                    </div>

                    {/* Descripción con altura fija alineada */}
                    <p className="mt-3 line-clamp-2 min-h-[2.35rem] text-xs leading-relaxed text-[var(--ic-muted)]">
                      {role.description || 'Rol configurado mediante matriz de permisos granulares.'}
                    </p>

                    {/* Barra de cobertura de permisos */}
                    <div className="mt-4 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-3">
                      <div className="flex items-center justify-between text-xs">
                        <span className="text-[var(--ic-muted)]">
                          Cobertura: <strong className="tabular-nums text-[var(--ic-text)]">{role.permissionCodes.length} / {allPerms.length}</strong> ({coveragePct}%)
                        </span>
                        <span className="inline-flex items-center gap-1 text-[var(--ic-muted)]">
                          <Users className="h-3.5 w-3.5 text-[#60A5FA]" />
                          <strong className="tabular-nums text-[var(--ic-text)]">{role.assignedUsersCount}</strong>
                        </span>
                      </div>
                      <div className="mt-2 h-1.5 w-full overflow-hidden rounded-full bg-[var(--ic-elevated)]">
                        <div
                          className={`h-full rounded-full transition-all ${
                            coveragePct === 100 ? 'bg-[#10B981]' : 'bg-[#3B82F6]'
                          }`}
                          style={{ width: `${coveragePct}%` }}
                        />
                      </div>
                    </div>

                    {/* Chips agrupados por módulo */}
                    <div className="mt-3.5 flex flex-wrap gap-1.5">
                      {modSummary.slice(0, 5).map(([mod, count]) => (
                        <span
                          key={mod}
                          className="inline-flex items-center gap-1 rounded-md border border-[var(--ic-border)] bg-[var(--ic-elevated)] px-2 py-0.5 text-[11px] font-medium text-[var(--ic-text)]"
                        >
                          <span>{mod}</span>
                          <span className="text-[10px] font-bold text-[#60A5FA]">{count}</span>
                        </span>
                      ))}
                      {modSummary.length > 5 && (
                        <span className="inline-flex items-center rounded-md px-1.5 py-0.5 text-[11px] font-medium text-[var(--ic-muted)]">
                          +{modSummary.length - 5} módulos
                        </span>
                      )}
                    </div>
                  </div>

                  {/* Pie alineado uniforme en todas las tarjetas */}
                  <div className="mt-5 flex items-center justify-between gap-2 border-t border-[var(--ic-border)]/70 pt-3.5">
                    <button
                      type="button"
                      onClick={() => setInspectRole(role)}
                      className="inline-flex items-center gap-1.5 text-xs font-medium text-[#60A5FA] hover:underline"
                    >
                      <Eye className="h-3.5 w-3.5" />
                      Ver detalle
                    </button>

                    <div className="flex items-center gap-2">
                      {!isSuperAdmin && (
                        <button
                          type="button"
                          onClick={() => openEdit(role)}
                          className="ic-btn-secondary min-h-[32px] px-3 py-1 text-xs"
                        >
                          <Edit2 className="h-3.5 w-3.5 text-[#60A5FA]" />
                          Editar matriz
                        </button>
                      )}
                      {!role.isSystemRole && (
                        <button
                          type="button"
                          onClick={() => setDeletingRole(role)}
                          aria-label={`Eliminar rol ${role.name}`}
                          className="inline-flex min-h-[32px] items-center gap-1 rounded-lg border border-[#EF4444]/35 bg-[#EF4444]/10 px-2.5 py-1 text-xs font-semibold text-[#EF4444] transition hover:bg-[#EF4444]/20"
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                          Eliminar
                        </button>
                      )}
                    </div>
                  </div>
                </article>
              );
            })}
          </div>
        )
      )}

      {/* PESTAÑA 2: MATRIZ COMPARATIVA RBAC */}
      {tab === 'matrix' && (
        <DashboardCard
          title="Matriz Comparativa de Permisos"
          subtitle="Vista cruzada de todos los roles frente a los permisos granulares del backend"
        >
          {filteredMatrixPerms.length === 0 ? (
            <EmptyState title="Sin permisos encontrados" description="Ajusta el filtro de módulo o término de búsqueda." />
          ) : (
            <div className="overflow-x-auto rounded-xl border border-[var(--ic-border)]">
              <table className="min-w-full divide-y divide-[var(--ic-border)] text-left text-xs">
                <thead className="bg-[var(--ic-surface)]">
                  <tr>
                    <th className="sticky left-0 z-10 bg-[var(--ic-surface)] px-4 py-3 font-semibold uppercase tracking-wider text-[var(--ic-muted)]">
                      Permiso / Módulo
                    </th>
                    {roles.map((r) => (
                      <th
                        key={r.id}
                        className="px-3 py-3 text-center font-semibold uppercase tracking-wider text-[var(--ic-text)] whitespace-nowrap"
                      >
                        {r.name}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--ic-border)]/70 bg-[var(--ic-card)]">
                  {filteredMatrixPerms.map((perm) => (
                    <tr key={perm.id} className="hover:bg-[var(--ic-elevated)]/60">
                      <td className="sticky left-0 bg-[var(--ic-card)] px-4 py-3">
                        <div className="flex items-center gap-2">
                          <span className="rounded bg-[var(--ic-elevated)] px-1.5 py-0.5 text-[10px] font-semibold uppercase text-[#60A5FA]">
                            {perm.module}
                          </span>
                          <code className="font-mono font-semibold text-[var(--ic-text)]">{perm.code}</code>
                        </div>
                        <p className="mt-0.5 text-[11px] text-[var(--ic-muted)]">{perm.description}</p>
                      </td>
                      {roles.map((r) => {
                        const granted = r.permissionCodes.includes(perm.code);
                        return (
                          <td key={`${perm.id}-${r.id}`} className="px-3 py-3 text-center">
                            {granted ? (
                              <span className="inline-flex h-6 w-6 items-center justify-center rounded-full bg-[#10B981]/15 text-[#10B981]">
                                <Check className="h-3.5 w-3.5" />
                              </span>
                            ) : (
                              <span className="inline-flex h-6 w-6 items-center justify-center text-[var(--ic-muted)]/40">
                                <Minus className="h-3.5 w-3.5" />
                              </span>
                            )}
                          </td>
                        );
                      })}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </DashboardCard>
      )}

      {/* Drawer de inspección rápida del rol */}
      <Drawer
        open={Boolean(inspectRole)}
        title={inspectRole?.name || 'Detalle del rol'}
        subtitle={inspectRole ? `${inspectRole.permissionCodes.length} permisos asignados · ${inspectRole.assignedUsersCount} usuarios` : undefined}
        onClose={() => setInspectRole(null)}
      >
        {inspectRole && (
          <div className="space-y-4">
            <p className="text-xs leading-relaxed text-[var(--ic-muted)]">
              {inspectRole.description || 'Rol RBAC administrado en Infrastructure Control Center.'}
            </p>
            <div className="space-y-3">
              {groupedPerms.map(([mod, perms]) => {
                const granted = perms.filter((p) => inspectRole.permissionCodes.includes(p.code));
                if (granted.length === 0) return null;
                return (
                  <div key={mod} className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-3.5">
                    <div className="mb-2 flex items-center justify-between">
                      <span className="text-xs font-bold text-[var(--ic-text)]">{mod}</span>
                      <span className="text-[11px] font-semibold text-[#10B981]">
                        {granted.length} / {perms.length}
                      </span>
                    </div>
                    <div className="space-y-1.5">
                      {granted.map((p) => (
                        <div key={p.code} className="flex items-start gap-2 text-xs">
                          <Check className="mt-0.5 h-3.5 w-3.5 shrink-0 text-[#10B981]" />
                          <div>
                            <code className="font-mono font-semibold text-[var(--ic-text)]">{p.code}</code>
                            <p className="text-[11px] text-[var(--ic-muted)]">{p.description}</p>
                          </div>
                        </div>
                      ))}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </Drawer>

      {/* Modal Crear / Editar Rol */}
      <ResponsiveModal
        open={modalOpen}
        title={editingRole ? `Editar rol: ${editingRole.name}` : 'Crear rol personalizado'}
        subtitle="Configura los permisos granulares agrupados por módulo"
        onClose={() => setModalOpen(false)}
        maxWidth="max-w-3xl"
      >
        {errorMsg && <div className="mb-3"><AlertCard title="Error" message={errorMsg} severity="critical" /></div>}
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Nombre del rol</label>
              <input value={name} onChange={(e) => setName(e.target.value)} className="ic-input" />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Descripción</label>
              <input value={description} onChange={(e) => setDescription(e.target.value)} className="ic-input" />
            </div>
          </div>

          <div className="space-y-3">
            <div className="flex items-center justify-between">
              <h4 className="flex items-center gap-1.5 text-xs font-semibold uppercase tracking-wider text-[var(--ic-muted)]">
                <Shield className="h-3.5 w-3.5 text-[#3B82F6]" />
                Matriz de permisos por módulo ({selectedPerms.length} seleccionados)
              </h4>
            </div>
            <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
              {groupedPerms.map(([mod, perms]) => {
                const allModuleChecked = perms.every((p) => selectedPerms.includes(p.code));
                return (
                  <div key={mod} className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)] p-3.5">
                    <div className="mb-2.5 flex items-center justify-between border-b border-[var(--ic-border)]/70 pb-2">
                      <p className="text-xs font-bold text-[var(--ic-text)]">{mod}</p>
                      <button
                        type="button"
                        onClick={() => toggleModulePerms(perms)}
                        className="text-[11px] font-semibold text-[#60A5FA] hover:underline"
                      >
                        {allModuleChecked ? 'Quitar todos' : 'Seleccionar todos'}
                      </button>
                    </div>
                    <div className="space-y-2">
                      {perms.map((p) => (
                        <label key={p.code} className="flex cursor-pointer items-start gap-2.5 text-xs">
                          <input
                            type="checkbox"
                            checked={selectedPerms.includes(p.code)}
                            onChange={() => togglePerm(p.code)}
                            className="mt-0.5 h-4 w-4 rounded accent-[#3B82F6]"
                          />
                          <span>
                            <code className="font-mono font-semibold text-[var(--ic-text)]">{p.code}</code>
                            <span className="block text-[11px] text-[var(--ic-muted)]">{p.description}</span>
                          </span>
                        </label>
                      ))}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          <div className="flex justify-end gap-2 pt-2">
            <button type="button" onClick={() => setModalOpen(false)} className="ic-btn-secondary">
              Cancelar
            </button>
            <button
              type="button"
              disabled={!name.trim() || saveMut.isPending}
              onClick={() => saveMut.mutate()}
              className="ic-btn-primary"
            >
              {saveMut.isPending ? 'Guardando...' : 'Guardar rol y permisos'}
            </button>
          </div>
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingRole)}
        title="Eliminar rol personalizado"
        message={`¿Confirmas eliminar el rol "${deletingRole?.name}"?`}
        confirmLabel="Eliminar"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingRole && deleteMut.mutate(deletingRole.id)}
        onCancel={() => setDeletingRole(null)}
      />
    </div>
  );
}
