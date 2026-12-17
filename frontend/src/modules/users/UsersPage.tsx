import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Edit2, Key, Plus, ShieldCheck, Trash2, Users } from 'lucide-react';
import { adminService } from '../../services/adminService';
import type { ResourceScopeType, ScopeAccessEffect, UserListItemDto } from '../../types/api';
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
  PasswordInput,
  ResponsiveModal,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
} from '../../components/common';

const createUserSchema = z.object({
  username: z.string().min(3, 'Mínimo 3 caracteres'),
  email: z.string().email('Correo inválido'),
  fullName: z.string().min(2, 'Nombre completo requerido'),
  department: z.string().optional(),
  password: z.string().min(10, 'Mínimo 10 caracteres'),
  isActive: z.boolean(),
  roleIds: z.array(z.string()).min(1, 'Selecciona al menos un rol'),
});

const updateUserSchema = createUserSchema.omit({ username: true, password: true });

const SCOPE_LABELS: Record<ResourceScopeType, string> = {
  0: 'Global',
  1: 'Organización',
  2: 'Proyecto',
  3: 'Entorno',
  4: 'Grupo',
  5: 'Host',
  6: 'Servidor',
  7: 'Máquina Virtual',
  8: 'Recurso',
  9: 'Módulo',
};

export function UsersPage() {
  const qc = useQueryClient();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);

  const [formOpen, setFormOpen] = useState(false);
  const [editingUser, setEditingUser] = useState<UserListItemDto | null>(null);
  const [deletingUser, setDeletingUser] = useState<UserListItemDto | null>(null);
  const [scopesUser, setScopesUser] = useState<UserListItemDto | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  // Scope form state
  const [scopeType, setScopeType] = useState<ResourceScopeType>(2);
  const [scopeResourceId, setScopeResourceId] = useState('');
  const [scopeKey, setScopeKey] = useState('');
  const [scopePerm, setScopePerm] = useState('');
  const [scopeEffect, setScopeEffect] = useState<ScopeAccessEffect>(0);

  const usersQuery = useQuery({
    queryKey: ['users', search, page],
    queryFn: () => adminService.getUsers(search, page, 12),
  });

  const rolesQuery = useQuery({
    queryKey: ['roles'],
    queryFn: adminService.getRoles,
  });

  const projectsQuery = useQuery({
    queryKey: ['infra', 'projects'],
    queryFn: adminService.getProjects,
  });

  const userScopesQuery = useQuery({
    queryKey: ['user-scopes', scopesUser?.id],
    queryFn: () => adminService.getUserScopes(scopesUser!.id),
    enabled: Boolean(scopesUser),
  });

  const createForm = useForm<z.infer<typeof createUserSchema>>({
    resolver: zodResolver(createUserSchema),
    defaultValues: { isActive: true, roleIds: [] },
  });

  const editForm = useForm<z.infer<typeof updateUserSchema>>({
    resolver: zodResolver(updateUserSchema),
    defaultValues: { isActive: true, roleIds: [] },
  });

  const createMut = useMutation({
    mutationFn: adminService.createUser,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['users'] });
      setFormOpen(false);
      createForm.reset({ isActive: true, roleIds: [] });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'Error al crear usuario.');
    },
  });

  const updateMut = useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: z.infer<typeof updateUserSchema> }) =>
      adminService.updateUser(id, payload),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['users'] });
      setFormOpen(false);
      setEditingUser(null);
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'Error al actualizar usuario.');
    },
  });

  const deleteMut = useMutation({
    mutationFn: adminService.deleteUser,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['users'] });
      setDeletingUser(null);
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setErrorMsg(e.response?.data?.message || 'No se pudo eliminar el usuario.');
      setDeletingUser(null);
    },
  });

  const addScopeMut = useMutation({
    mutationFn: () =>
      adminService.addUserScope(scopesUser!.id, {
        scopeType,
        scopeResourceId: scopeResourceId || null,
        scopeKey: scopeKey || null,
        permissionCode: scopePerm || null,
        effect: scopeEffect,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['user-scopes', scopesUser?.id] });
      void qc.invalidateQueries({ queryKey: ['users'] });
      setScopeResourceId('');
      setScopeKey('');
      setScopePerm('');
    },
  });

  const removeScopeMut = useMutation({
    mutationFn: (scopeId: string) => adminService.removeUserScope(scopesUser!.id, scopeId),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['user-scopes', scopesUser?.id] });
      void qc.invalidateQueries({ queryKey: ['users'] });
    },
  });

  const openCreateModal = () => {
    setErrorMsg(null);
    setEditingUser(null);
    createForm.reset({ isActive: true, roleIds: [] });
    setFormOpen(true);
  };

  const openEditModal = (u: UserListItemDto) => {
    setErrorMsg(null);
    setEditingUser(u);
    editForm.reset({
      email: u.email,
      fullName: u.fullName,
      department: u.department || '',
      isActive: u.isActive,
      roleIds: u.roles.map((r) => r.id),
    });
    setFormOpen(true);
  };

  const roles = rolesQuery.data || [];
  const userItems = usersQuery.data?.items || [];
  const totalUsers = usersQuery.data?.totalCount ?? 0;
  const activeUsersCount = userItems.filter((u) => u.isActive).length;
  const twoFactorCount = userItems.filter((u) => u.twoFactorEnabled).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Usuarios"
        description="Gestión de cuentas, roles asignados y alcances granulares por recurso"
        badges={<StatusBadge label={`${totalUsers} cuentas`} tone="info" />}
        actions={
          <button type="button" onClick={openCreateModal} className="ic-btn-primary">
            <Plus className="h-4 w-4" />
            Nuevo usuario
          </button>
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <KpiCard title="Usuarios registrados" value={totalUsers} hint={`Mostrando ${userItems.length} en página`} icon={<Users className="h-4 w-4" />} tone="info" />
        <KpiCard title="Cuentas activas" value={activeUsersCount} hint="Con acceso habilitado" icon={<ShieldCheck className="h-4 w-4" />} tone="success" />
        <KpiCard title="Con 2FA TOTP" value={twoFactorCount} hint="Doble factor configurado" icon={<Key className="h-4 w-4" />} tone="neutral" />
      </div>

      {errorMsg && <AlertCard title="Aviso" message={errorMsg} severity="critical" />}

      <FilterPanel
        onReset={() => {
          setSearch('');
          setPage(1);
        }}
      >
        <SearchBar
          value={search}
          onChange={(val) => {
            setSearch(val);
            setPage(1);
          }}
          placeholder="Buscar por usuario, correo o nombre..."
        />
      </FilterPanel>

      {usersQuery.isLoading ? (
        <LoadingState message="Cargando usuarios..." />
      ) : usersQuery.isError ? (
        <ErrorState message="No se pudo obtener el listado de usuarios." onRetry={() => void usersQuery.refetch()} />
      ) : (
        <DashboardCard title="Directorio de usuarios" subtitle="Cuentas registradas en la organización">
          <ResponsiveTable
            data={usersQuery.data?.items || []}
            keyExtractor={(u) => u.id}
            columns={[
              {
                key: 'user',
                header: 'Usuario',
                render: (u) => (
                  <div>
                    <p className="font-semibold text-[var(--ic-text)]">{u.fullName}</p>
                    <p className="text-xs text-[var(--ic-muted)]">@{u.username} · {u.email}</p>
                  </div>
                ),
              },
              {
                key: 'roles',
                header: 'Roles',
                render: (u) => (
                  <div className="flex flex-wrap gap-1">
                    {u.roles.map((r) => (
                      <StatusBadge key={r.id} label={r.name} tone="info" />
                    ))}
                  </div>
                ),
              },
              {
                key: '2fa',
                header: '2FA',
                render: (u) => (
                  <StatusBadge label={u.twoFactorEnabled ? 'Activo' : 'Opcional'} tone={u.twoFactorEnabled ? 'success' : 'neutral'} />
                ),
              },
              {
                key: 'scopes',
                header: 'Alcances',
                render: (u) => (
                  <button
                    type="button"
                    onClick={() => setScopesUser(u)}
                    className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                  >
                    <Key className="h-3 w-3 text-[#60A5FA]" />
                    {u.scopesCount} alcances
                  </button>
                ),
              },
              {
                key: 'status',
                header: 'Estado',
                render: (u) => (
                  <StatusBadge label={u.isActive ? 'Activo' : 'Bloqueado'} tone={u.isActive ? 'success' : 'danger'} />
                ),
              },
              {
                key: 'actions',
                header: 'Acciones',
                render: (u) => (
                  <div className="flex items-center justify-end gap-1.5">
                    <button
                      type="button"
                      onClick={() => openEditModal(u)}
                      aria-label={`Editar ${u.username}`}
                      className="rounded-lg p-2 text-[var(--ic-muted)] transition-colors hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
                    >
                      <Edit2 className="h-4 w-4" />
                    </button>
                    <button
                      type="button"
                      onClick={() => setDeletingUser(u)}
                      aria-label={`Eliminar ${u.username}`}
                      className="rounded-lg p-2 text-rose-600 hover:bg-rose-50 dark:hover:bg-rose-950/40"
                    >
                      <Trash2 className="h-4 w-4" />
                    </button>
                  </div>
                ),
              },
            ]}
          />
          {usersQuery.data && (
            <div className="mt-4">
              <Pagination
                page={usersQuery.data.page}
                totalPages={usersQuery.data.totalPages}
                totalCount={usersQuery.data.totalCount}
                onPageChange={setPage}
              />
            </div>
          )}
        </DashboardCard>
      )}

      {/* Modal Crear / Editar Usuario */}
      <ResponsiveModal
        open={formOpen}
        title={editingUser ? `Editar usuario: ${editingUser.username}` : 'Crear nuevo usuario'}
        onClose={() => setFormOpen(false)}
      >
        {errorMsg && <div className="mb-3"><AlertCard title="Error" message={errorMsg} severity="critical" /></div>}
        {!editingUser ? (
          <form onSubmit={createForm.handleSubmit((v) => createMut.mutate(v))} className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label className="mb-1 block text-xs font-medium">Usuario</label>
                <input {...createForm.register('username')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
                {createForm.formState.errors.username && <p className="mt-1 text-xs text-rose-500">{createForm.formState.errors.username.message}</p>}
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium">Correo</label>
                <input type="email" {...createForm.register('email')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
                {createForm.formState.errors.email && <p className="mt-1 text-xs text-rose-500">{createForm.formState.errors.email.message}</p>}
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium">Nombre completo</label>
                <input {...createForm.register('fullName')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium">Departamento</label>
                <input {...createForm.register('department')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              </div>
            </div>
            <div>
              <label className="mb-1 block text-xs font-medium">Contraseña (mín. 10 caracteres)</label>
              <PasswordInput {...createForm.register('password')} />
              {createForm.formState.errors.password && <p className="mt-1 text-xs text-rose-500">{createForm.formState.errors.password.message}</p>}
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium">Roles asignados</label>
              <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                {roles.map((role) => (
                  <label key={role.id} className="flex items-center gap-2 rounded-lg border p-2 text-xs border-[var(--ic-border)]">
                    <input type="checkbox" value={role.id} {...createForm.register('roleIds')} className="h-4 w-4 rounded" />
                    <span>{role.name}</span>
                  </label>
                ))}
              </div>
              {createForm.formState.errors.roleIds && <p className="mt-1 text-xs text-rose-500">{createForm.formState.errors.roleIds.message}</p>}
            </div>
            <label className="flex items-center gap-2 text-xs font-medium">
              <input type="checkbox" {...createForm.register('isActive')} className="h-4 w-4 rounded" />
              Cuenta activa
            </label>
            <button type="submit" disabled={createMut.isPending} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">
              {createMut.isPending ? 'Creando...' : 'Crear usuario'}
            </button>
          </form>
        ) : (
          <form
            onSubmit={editForm.handleSubmit((payload) => updateMut.mutate({ id: editingUser.id, payload }))}
            className="space-y-3"
          >
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label className="mb-1 block text-xs font-medium">Correo</label>
                <input type="email" {...editForm.register('email')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              </div>
              <div>
                <label className="mb-1 block text-xs font-medium">Nombre completo</label>
                <input {...editForm.register('fullName')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              </div>
            </div>
            <div>
              <label className="mb-1 block text-xs font-medium">Departamento</label>
              <input {...editForm.register('department')} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium">Roles asignados</label>
              <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                {roles.map((role) => (
                  <label key={role.id} className="flex items-center gap-2 rounded-lg border p-2 text-xs border-[var(--ic-border)]">
                    <input type="checkbox" value={role.id} {...editForm.register('roleIds')} className="h-4 w-4 rounded" />
                    <span>{role.name}</span>
                  </label>
                ))}
              </div>
            </div>
            <label className="flex items-center gap-2 text-xs font-medium">
              <input type="checkbox" {...editForm.register('isActive')} className="h-4 w-4 rounded" />
              Cuenta activa
            </label>
            <button type="submit" disabled={updateMut.isPending} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">
              {updateMut.isPending ? 'Guardando...' : 'Guardar cambios'}
            </button>
          </form>
        )}
      </ResponsiveModal>

      {/* Modal ResourceScopes */}
      <ResponsiveModal
        open={Boolean(scopesUser)}
        title={`Alcances por recurso — ${scopesUser?.username || ''}`}
        subtitle="Limita o concede acceso por organización, proyecto, entorno, grupo, host o módulo"
        onClose={() => setScopesUser(null)}
      >
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-2 rounded-xl border p-3 border-[var(--ic-border)] sm:grid-cols-2">
            <div>
              <label className="mb-1 block text-xs font-medium">Tipo de alcance</label>
              <select
                value={scopeType}
                onChange={(e) => setScopeType(Number(e.target.value) as ResourceScopeType)}
                className="min-h-[38px] w-full rounded-lg border bg-[var(--ic-surface)] px-2.5 text-xs border-[var(--ic-border)] text-[var(--ic-text)]"
              >
                {Object.entries(SCOPE_LABELS).map(([k, label]) => (
                  <option key={k} value={k}>{label}</option>
                ))}
              </select>
            </div>
            <div>
              <label className="mb-1 block text-xs font-medium">Efecto</label>
              <select
                value={scopeEffect}
                onChange={(e) => setScopeEffect(Number(e.target.value) as ScopeAccessEffect)}
                className="min-h-[38px] w-full rounded-lg border bg-[var(--ic-surface)] px-2.5 text-xs border-[var(--ic-border)] text-[var(--ic-text)]"
              >
                <option value={0}>Allow (Permitir)</option>
                <option value={1}>Deny (Denegar explícitamente)</option>
              </select>
            </div>
            {scopeType === 2 && (
              <div className="sm:col-span-2">
                <label className="mb-1 block text-xs font-medium">Proyecto específico</label>
                <select
                  value={scopeResourceId}
                  onChange={(e) => setScopeResourceId(e.target.value)}
                  className="min-h-[38px] w-full rounded-lg border bg-[var(--ic-surface)] px-2.5 text-xs border-[var(--ic-border)] text-[var(--ic-text)]"
                >
                  <option value="">Selecciona un proyecto...</option>
                  {(projectsQuery.data || []).map((p) => (
                    <option key={p.id} value={p.id}>{p.name} ({p.code})</option>
                  ))}
                </select>
              </div>
            )}
            <div>
              <label className="mb-1 block text-xs font-medium">Clave de recurso (opcional)</label>
              <input
                value={scopeKey}
                onChange={(e) => setScopeKey(e.target.value)}
                placeholder="DEV, PROD, iis..."
                className="min-h-[38px] w-full rounded-lg border px-2.5 text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-medium">Permiso específico (opcional)</label>
              <input
                value={scopePerm}
                onChange={(e) => setScopePerm(e.target.value)}
                placeholder="virtualmachines.restart"
                className="min-h-[38px] w-full rounded-lg border px-2.5 text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]"
              />
            </div>
            <button
              type="button"
              onClick={() => addScopeMut.mutate()}
              disabled={addScopeMut.isPending}
              className="min-h-[38px] rounded-lg bg-[#3B82F6] px-3 text-xs font-semibold text-white sm:col-span-2"
            >
              Agregar alcance
            </button>
          </div>

          <div className="space-y-2">
            {(userScopesQuery.data || []).length === 0 ? (
              <p className="text-xs text-[var(--ic-muted)]">Sin alcances específicos (aplica el rol a toda la organización).</p>
            ) : (
              (userScopesQuery.data || []).map((s) => (
                <div key={s.id} className="flex items-center justify-between rounded-lg border px-3 py-2 text-xs border-[var(--ic-border)]">
                  <div className="flex flex-wrap items-center gap-2">
                    <StatusBadge label={s.effect === 0 ? 'Allow' : 'Deny'} tone={s.effect === 0 ? 'success' : 'danger'} />
                    <span className="font-semibold">{SCOPE_LABELS[s.scopeType]}</span>
                    {s.scopeKey && <code className="rounded bg-[var(--ic-elevated)] px-1.5 py-0.5 bg-[var(--ic-elevated)]">{s.scopeKey}</code>}
                    {s.permissionCode && <code className="rounded bg-[var(--ic-elevated)] px-1.5 py-0.5 bg-[var(--ic-elevated)]">{s.permissionCode}</code>}
                  </div>
                  <button
                    type="button"
                    onClick={() => removeScopeMut.mutate(s.id)}
                    className="text-rose-500 hover:underline"
                  >
                    Quitar
                  </button>
                </div>
              ))
            )}
          </div>
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingUser)}
        title="Eliminar usuario"
        message={`¿Deseas desactivar y eliminar lógicamente al usuario "${deletingUser?.username}"? Todas sus sesiones activas serán revocadas inmediatamente.`}
        confirmLabel="Eliminar usuario"
        isPending={deleteMut.isPending}
        onConfirm={() => deletingUser && deleteMut.mutate(deletingUser.id)}
        onCancel={() => setDeletingUser(null)}
      />
    </div>
  );
}
