import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Activity, Lock, Moon, ShieldCheck, Sun } from 'lucide-react';
import { authService } from '../../services/authService';
import { useAuth } from '../../store/AuthContext';
import { useTheme } from '../../store/ThemeContext';
import { AlertCard, BrandLogo, PasswordInput } from '../../components/common';

const loginSchema = z.object({
  identifier: z.string().min(2, 'Ingresa tu usuario o correo electrónico'),
  password: z.string().min(6, 'Ingresa tu contraseña'),
});

const twoFactorSchema = z.object({
  code: z.string().regex(/^\d{6}$/, 'El código TOTP debe tener 6 dígitos'),
});

type LoginFormValues = z.infer<typeof loginSchema>;
type TwoFactorValues = z.infer<typeof twoFactorSchema>;

export function LoginPage() {
  const navigate = useNavigate();
  const { completeAuth } = useAuth();
  const { theme, toggleTheme } = useTheme();
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [twoFactorToken, setTwoFactorToken] = useState<string | null>(null);

  const loginForm = useForm<LoginFormValues>({
    resolver: zodResolver(loginSchema),
    defaultValues: { identifier: '', password: '' },
  });

  const twoFactorForm = useForm<TwoFactorValues>({
    resolver: zodResolver(twoFactorSchema),
    defaultValues: { code: '' },
  });

  const onLoginSubmit = async (values: LoginFormValues) => {
    setErrorMsg(null);
    try {
      const res = await authService.login(values.identifier, values.password);
      if (res.requiresTwoFactor && res.twoFactorToken) {
        setTwoFactorToken(res.twoFactorToken);
        return;
      }
      completeAuth(res);
      navigate('/');
    } catch (err: unknown) {
      const axiosErr = err as { response?: { data?: { message?: string } } };
      setErrorMsg(axiosErr.response?.data?.message || 'No fue posible iniciar sesión.');
    }
  };

  const onTwoFactorSubmit = async (values: TwoFactorValues) => {
    if (!twoFactorToken) return;
    setErrorMsg(null);
    try {
      const res = await authService.verifyTwoFactor(twoFactorToken, values.code);
      completeAuth(res);
      navigate('/');
    } catch (err: unknown) {
      const axiosErr = err as { response?: { data?: { message?: string } } };
      setErrorMsg(axiosErr.response?.data?.message || 'Código 2FA inválido o expirado.');
    }
  };

  return (
    <div className="relative flex min-h-screen flex-col justify-center overflow-hidden bg-[var(--ic-bg)] px-4 py-8">
      {/* Fondo sutil estilo consola empresarial */}
      <div
        aria-hidden="true"
        className="pointer-events-none absolute inset-0 bg-[radial-gradient(ellipse_at_top,_rgba(59,130,246,0.14),_transparent_60%)]"
      />

      <div className="relative z-10 mx-auto w-full max-w-md">
        <div className="mb-4 flex items-center justify-between">
          <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[var(--ic-muted)]">
            <Activity className="h-3.5 w-3.5 text-[#10B981]" />
            Plataforma de Observabilidad 24/7
          </span>

          <button
            type="button"
            onClick={toggleTheme}
            aria-label="Cambiar tema"
            className="ic-btn-secondary min-h-[36px] px-3 py-1 text-xs"
          >
            {theme === 'dark' ? <Sun className="h-3.5 w-3.5 text-[#F59E0B]" /> : <Moon className="h-3.5 w-3.5 text-[#3B82F6]" />}
            <span>{theme === 'dark' ? 'Tema claro' : 'Tema oscuro'}</span>
          </button>
        </div>

        <div className="rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-6 shadow-card sm:p-8">
          <div className="mb-6 border-b border-[var(--ic-border)] pb-5">
            <BrandLogo />
            <h1 className="sr-only">Acceso a InfraControl</h1>
            <p className="mt-3 text-xs text-[var(--ic-muted)]">
              Control total de tu infraestructura, desde un solo lugar.
            </p>
          </div>

          {errorMsg && (
            <div className="mb-4">
              <AlertCard title="Error de autenticación" message={errorMsg} severity="critical" />
            </div>
          )}

          {!twoFactorToken ? (
            <form onSubmit={loginForm.handleSubmit(onLoginSubmit)} className="space-y-4">
              <div>
                <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">
                  Usuario o correo electrónico
                </label>
                <input
                  type="text"
                  autoComplete="username"
                  {...loginForm.register('identifier')}
                  placeholder="superadmin o admin@infracontrol.local"
                  className="ic-input"
                />
                {loginForm.formState.errors.identifier && (
                  <p className="mt-1 text-xs text-[#EF4444]">
                    {loginForm.formState.errors.identifier.message}
                  </p>
                )}
              </div>

              <div>
                <div className="mb-1.5 flex items-center justify-between">
                  <label className="text-xs font-medium text-[var(--ic-muted)]">
                    Contraseña
                  </label>
                  <Link
                    to="/forgot-password"
                    className="text-xs font-medium text-[#60A5FA] hover:underline"
                  >
                    ¿Olvidaste tu contraseña?
                  </Link>
                </div>
                <PasswordInput
                  autoComplete="current-password"
                  {...loginForm.register('password')}
                  placeholder="••••••••••••"
                />
                {loginForm.formState.errors.password && (
                  <p className="mt-1 text-xs text-[#EF4444]">
                    {loginForm.formState.errors.password.message}
                  </p>
                )}
              </div>

              <button
                type="submit"
                disabled={loginForm.formState.isSubmitting}
                className="ic-btn-primary mt-2 min-h-[44px] w-full text-sm"
              >
                <Lock className="h-4 w-4" />
                {loginForm.formState.isSubmitting ? 'Verificando...' : 'Iniciar sesión'}
              </button>
            </form>
          ) : (
            <form onSubmit={twoFactorForm.handleSubmit(onTwoFactorSubmit)} className="space-y-4">
              <div className="rounded-xl border border-[#3B82F6]/35 bg-[#3B82F6]/10 p-3.5 text-xs text-[var(--ic-text)]">
                <p className="flex items-center gap-2 font-semibold">
                  <ShieldCheck className="h-4 w-4 text-[#60A5FA]" />
                  Verificación en dos pasos requerida
                </p>
                <p className="mt-1 text-[var(--ic-muted)]">
                  Ingresa el código de 6 dígitos generado por tu aplicación autenticadora.
                </p>
              </div>

              <div>
                <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">
                  Código TOTP (6 dígitos)
                </label>
                <input
                  type="text"
                  inputMode="numeric"
                  maxLength={6}
                  {...twoFactorForm.register('code')}
                  placeholder="123456"
                  className="ic-input text-center font-mono text-lg tracking-widest"
                />
                {twoFactorForm.formState.errors.code && (
                  <p className="mt-1 text-xs text-[#EF4444]">{twoFactorForm.formState.errors.code.message}</p>
                )}
              </div>

              <div className="flex gap-2.5">
                <button
                  type="button"
                  onClick={() => setTwoFactorToken(null)}
                  className="ic-btn-secondary flex-1"
                >
                  Volver
                </button>
                <button
                  type="submit"
                  disabled={twoFactorForm.formState.isSubmitting}
                  className="ic-btn-primary flex-1"
                >
                  Verificar código
                </button>
              </div>
            </form>
          )}
        </div>
      </div>
    </div>
  );
}
