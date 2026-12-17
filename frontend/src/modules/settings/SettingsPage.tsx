import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { KeyRound, Laptop, ShieldCheck, Trash2 } from 'lucide-react';
import { authService } from '../../services/authService';
import { adminService } from '../../services/adminService';
import { useAuth } from '../../store/AuthContext';
import type { TwoFactorSetupDto } from '../../types/api';
import {
  AlertCard,
  DashboardCard,
  LoadingState,
  PageHeader,
  PasswordInput,
  ResponsiveTable,
  StatusBadge,
} from '../../components/common';

const pwdSchema = z.object({
  currentPassword: z.string().min(6, 'Ingresa tu contraseña actual'),
  newPassword: z.string().min(10, 'Mínimo 10 caracteres'),
});

export function SettingsPage() {
  const { user, refreshProfile } = useAuth();
  const qc = useQueryClient();

  const [pwdFeedback, setPwdFeedback] = useState<{ type: 'success' | 'critical'; msg: string } | null>(null);
  const [twoFactorSetup, setTwoFactorSetup] = useState<TwoFactorSetupDto | null>(null);
  const [totpCode, setTotpCode] = useState('');
  const [twoFactorMsg, setTwoFactorMsg] = useState<{ type: 'success' | 'critical'; msg: string } | null>(null);

  const sessionsQuery = useQuery({ queryKey: ['auth', 'sessions'], queryFn: authService.getSessions });
  const modulesQuery = useQuery({ queryKey: ['system', 'modules-status'], queryFn: adminService.getModulesStatus });

  const pwdForm = useForm<z.infer<typeof pwdSchema>>({ resolver: zodResolver(pwdSchema) });

  const changePwdMut = useMutation({
    mutationFn: (v: z.infer<typeof pwdSchema>) => authService.changePassword(v.currentPassword, v.newPassword),
    onSuccess: () => {
      setPwdFeedback({ type: 'success', msg: 'Contraseña actualizada correctamente.' });
      pwdForm.reset();
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setPwdFeedback({ type: 'critical', msg: e.response?.data?.message || 'Error al cambiar contraseña.' });
    },
  });

  const revokeSessionMut = useMutation({
    mutationFn: authService.revokeSession,
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['auth', 'sessions'] }),
  });

  const handleStart2Fa = async () => {
    setTwoFactorMsg(null);
    const data = await authService.setupTwoFactor();
    setTwoFactorSetup(data);
  };

  const handleEnable2Fa = async () => {
    setTwoFactorMsg(null);
    try {
      await authService.enableTwoFactor(totpCode);
      setTwoFactorSetup(null);
      setTotpCode('');
      setTwoFactorMsg({ type: 'success', msg: 'Autenticación de dos factores habilitada.' });
      await refreshProfile();
    } catch (err: unknown) {
      const e = err as { response?: { data?: { message?: string } } };
      setTwoFactorMsg({ type: 'critical', msg: e.response?.data?.message || 'Código TOTP inválido.' });
    }
  };

  const handleDisable2Fa = async () => {
    setTwoFactorMsg(null);
    try {
      await authService.disableTwoFactor(totpCode);
      setTotpCode('');
      setTwoFactorMsg({ type: 'success', msg: 'Autenticación de dos factores deshabilitada.' });
      await refreshProfile();
    } catch (err: unknown) {
      const e = err as { response?: { data?: { message?: string } } };
      setTwoFactorMsg({ type: 'critical', msg: e.response?.data?.message || 'Código TOTP inválido.' });
    }
  };

  return (
    <div className="space-y-6">
      <PageHeader
        title="Configuración y Seguridad de Cuenta"
        description="Perfil, cambio de contraseña, 2FA TOTP, sesiones activas y estado de la plataforma"
        badges={<StatusBadge label={user?.twoFactorEnabled ? '2FA Activo' : '2FA Opcional'} tone={user?.twoFactorEnabled ? 'success' : 'info'} />}
      />

      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        <DashboardCard
          title="Cambiar contraseña"
          subtitle="Almacenamiento cifrado con Argon2id"
          actions={<KeyRound className="h-4 w-4 text-brand-500" />}
        >
          {pwdFeedback && (
            <div className="mb-3">
              <AlertCard title="Seguridad" message={pwdFeedback.msg} severity={pwdFeedback.type} />
            </div>
          )}
          <form onSubmit={pwdForm.handleSubmit((v) => changePwdMut.mutate(v))} className="space-y-3">
            <div>
              <label className="mb-1 block text-xs font-medium">Contraseña actual</label>
              <PasswordInput {...pwdForm.register('currentPassword')} />
            </div>
            <div>
              <label className="mb-1 block text-xs font-medium">Nueva contraseña (mín. 10 caracteres)</label>
              <PasswordInput {...pwdForm.register('newPassword')} />
            </div>
            <button type="submit" disabled={changePwdMut.isPending} className="ic-btn-primary">
              Actualizar contraseña
            </button>
          </form>
        </DashboardCard>

        <DashboardCard
          title="Autenticación de dos factores (2FA TOTP)"
          subtitle="Compatible con Google Authenticator, Authy o Microsoft Authenticator"
          actions={<ShieldCheck className="h-4 w-4 text-emerald-500" />}
        >
          {twoFactorMsg && (
            <div className="mb-3">
              <AlertCard title="2FA" message={twoFactorMsg.msg} severity={twoFactorMsg.type} />
            </div>
          )}

          <div className="mb-3 flex items-center justify-between">
            <span className="text-xs font-medium">Estado actual:</span>
            <StatusBadge
              label={user?.twoFactorEnabled ? 'Habilitado' : 'Deshabilitado'}
              tone={user?.twoFactorEnabled ? 'success' : 'warning'}
            />
          </div>

          {!user?.twoFactorEnabled && !twoFactorSetup && (
            <button
              type="button"
              onClick={() => void handleStart2Fa()}
              className="ic-btn-primary"
            >
              Configurar 2FA
            </button>
          )}

          {twoFactorSetup && (
            <div className="space-y-3 rounded-lg border p-3 border-[var(--ic-border)]">
              <p className="text-xs">
                Agrega esta clave secreta en tu app autenticadora e ingresa el código de 6 dígitos:
              </p>
              <code className="block break-all rounded bg-[var(--ic-elevated)] p-2 font-mono text-xs bg-[var(--ic-elevated)]">
                {twoFactorSetup.secretKey}
              </code>
              <input
                type="text"
                maxLength={6}
                value={totpCode}
                onChange={(e) => setTotpCode(e.target.value)}
                placeholder="Código de 6 dígitos"
                className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]"
              />
              <button
                type="button"
                onClick={() => void handleEnable2Fa()}
                className="min-h-[40px] w-full rounded-lg bg-emerald-600 text-xs font-semibold text-white"
              >
                Activar 2FA
              </button>
            </div>
          )}

          {user?.twoFactorEnabled && (
            <div className="space-y-2">
              <input
                type="text"
                maxLength={6}
                value={totpCode}
                onChange={(e) => setTotpCode(e.target.value)}
                placeholder="Ingresa código 2FA para desactivar"
                className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]"
              />
              <button
                type="button"
                onClick={() => void handleDisable2Fa()}
                className="min-h-[40px] rounded-lg border border-rose-500/40 px-4 text-xs font-semibold text-rose-600"
              >
                Desactivar 2FA
              </button>
            </div>
          )}
        </DashboardCard>
      </div>

      <DashboardCard
        title="Sesiones activas"
        subtitle="Control de expiración y revocación remota"
        actions={<Laptop className="h-4 w-4 text-sky-500" />}
      >
        {sessionsQuery.isLoading ? (
          <LoadingState />
        ) : (
          <ResponsiveTable
            data={sessionsQuery.data || []}
            keyExtractor={(s) => s.id}
            columns={[
              { key: 'ip', header: 'IP', render: (s) => <span className="font-mono text-xs">{s.ipAddress || '—'}</span> },
              {
                key: 'ua',
                header: 'Dispositivo / Navegador',
                render: (s) => <span className="line-clamp-1 max-w-xs text-xs">{s.userAgent || 'Desconocido'}</span>,
              },
              {
                key: 'exp',
                header: 'Expira UTC',
                render: (s) => <span className="font-mono text-xs">{new Date(s.expiresAtUtc).toISOString().slice(0, 16)}</span>,
              },
              {
                key: 'curr',
                header: 'Sesión',
                render: (s) => (
                  <StatusBadge label={s.isCurrent ? 'Sesión actual' : 'Activa'} tone={s.isCurrent ? 'success' : 'info'} />
                ),
              },
              {
                key: 'rev',
                header: 'Revocar',
                render: (s) => (
                  <button
                    type="button"
                    onClick={() => revokeSessionMut.mutate(s.id)}
                    className="inline-flex items-center gap-1 text-xs text-rose-600 hover:underline"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                    Cerrar
                  </button>
                ),
              },
            ]}
          />
        )}
      </DashboardCard>

      {modulesQuery.data && (
        <DashboardCard title="Estado completo de módulos (Fases 1–8)" subtitle="Transparencia de implementación">
          <ResponsiveTable
            data={modulesQuery.data.modules}
            keyExtractor={(m) => m.key}
            columns={[
              { key: 'name', header: 'Módulo', render: (m) => <span className="font-semibold">{m.name}</span> },
              { key: 'phase', header: 'Fase', render: (m) => `Fase ${m.phase}` },
              {
                key: 'status',
                header: 'Estado',
                render: (m) => (
                  <StatusBadge label={m.status === 'Active' ? 'Activo' : 'Pendiente'} tone={m.status === 'Active' ? 'success' : 'warning'} />
                ),
              },
              { key: 'desc', header: 'Descripción', render: (m) => <span className="text-xs">{m.description}</span> },
            ]}
          />
        </DashboardCard>
      )}
    </div>
  );
}
