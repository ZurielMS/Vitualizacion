import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { ArrowLeft, KeyRound } from 'lucide-react';
import { authService } from '../../services/authService';
import { AlertCard, BrandLogo, PasswordInput } from '../../components/common';

const forgotSchema = z.object({
  email: z.string().email('Ingresa un correo válido'),
});

const resetSchema = z.object({
  token: z.string().min(8, 'Token inválido'),
  newPassword: z.string().min(10, 'Mínimo 10 caracteres'),
});

export function ForgotPasswordPage() {
  const [result, setResult] = useState<{ message: string; devToken?: string } | null>(null);
  const [error, setError] = useState<string | null>(null);

  const form = useForm<z.infer<typeof forgotSchema>>({
    resolver: zodResolver(forgotSchema),
  });

  const onSubmit = async (values: z.infer<typeof forgotSchema>) => {
    setError(null);
    try {
      const res = await authService.forgotPassword(values.email);
      setResult({ message: res.message, devToken: res.developmentResetToken });
    } catch {
      setError('No se pudo procesar la solicitud.');
    }
  };

  return (
    <div className="flex min-h-screen items-center justify-center bg-[var(--ic-bg)] p-4">
      <div className="w-full max-w-md rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-6 shadow-card sm:p-8">
        <div className="mb-5 flex items-center justify-between border-b border-[var(--ic-border)] pb-4">
          <BrandLogo />
          <Link to="/login" className="inline-flex items-center gap-1 text-xs font-medium text-[#60A5FA] hover:underline">
            <ArrowLeft className="h-3.5 w-3.5" />
            Login
          </Link>
        </div>

        <h1 className="text-lg font-bold text-[var(--ic-text)]">Recuperar contraseña</h1>
        <p className="mt-1 text-xs text-[var(--ic-muted)]">
          Genera un token temporal de restablecimiento (vigencia 30 minutos).
        </p>

        {error && <div className="mt-4"><AlertCard title="Error" message={error} severity="critical" /></div>}
        {result && (
          <div className="mt-4 space-y-2">
            <AlertCard title="Solicitud procesada" message={result.message} severity="success" />
            {result.devToken && (
              <div className="rounded-xl border border-[#F59E0B]/35 bg-[#F59E0B]/10 p-3 text-xs">
                <p className="font-semibold text-[#F59E0B]">
                  Entorno Development (sin SMTP configurado aún):
                </p>
                <p className="mt-1 break-all font-mono text-[11px] text-[var(--ic-text)]">{result.devToken}</p>
                <Link
                  to={`/reset-password?token=${encodeURIComponent(result.devToken)}`}
                  className="mt-2 inline-block font-semibold text-[#60A5FA] hover:underline"
                >
                  Ir a restablecer contraseña
                </Link>
              </div>
            )}
          </div>
        )}

        <form onSubmit={form.handleSubmit(onSubmit)} className="mt-5 space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">
              Correo electrónico registrado
            </label>
            <input type="email" {...form.register('email')} className="ic-input" />
            {form.formState.errors.email && (
              <p className="mt-1 text-xs text-[#EF4444]">{form.formState.errors.email.message}</p>
            )}
          </div>
          <button type="submit" disabled={form.formState.isSubmitting} className="ic-btn-primary w-full">
            Solicitar recuperación
          </button>
        </form>
      </div>
    </div>
  );
}

export function ResetPasswordPage() {
  const params = new URLSearchParams(window.location.search);
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const form = useForm<z.infer<typeof resetSchema>>({
    resolver: zodResolver(resetSchema),
    defaultValues: { token: params.get('token') || '', newPassword: '' },
  });

  const onSubmit = async (values: z.infer<typeof resetSchema>) => {
    setError(null);
    try {
      await authService.resetPassword(values.token, values.newPassword);
      setDone(true);
    } catch (err: unknown) {
      const axiosErr = err as { response?: { data?: { message?: string } } };
      setError(axiosErr.response?.data?.message || 'Token inválido o expirado.');
    }
  };

  return (
    <div className="flex min-h-screen items-center justify-center bg-[var(--ic-bg)] p-4">
      <div className="w-full max-w-md rounded-2xl border border-[var(--ic-border)] bg-[var(--ic-card)] p-6 shadow-card sm:p-8">
        <div className="mb-5 border-b border-[var(--ic-border)] pb-4">
          <BrandLogo />
        </div>
        <h1 className="flex items-center gap-2 text-lg font-bold text-[var(--ic-text)]">
          <KeyRound className="h-5 w-5 text-[#3B82F6]" />
          Restablecer contraseña
        </h1>
        {error && <div className="mt-4"><AlertCard title="Error" message={error} severity="critical" /></div>}
        {done ? (
          <div className="mt-4 space-y-3">
            <AlertCard title="Contraseña actualizada" message="Ya puedes iniciar sesión con tu nueva contraseña." severity="success" />
            <Link to="/login" className="ic-btn-primary w-full text-center">
              Ir al login
            </Link>
          </div>
        ) : (
          <form onSubmit={form.handleSubmit(onSubmit)} className="mt-5 space-y-4">
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Token de recuperación</label>
              <input type="text" {...form.register('token')} className="ic-input font-mono text-xs" />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">
                Nueva contraseña (mín. 10 caracteres)
              </label>
              <PasswordInput {...form.register('newPassword')} />
              {form.formState.errors.newPassword && (
                <p className="mt-1 text-xs text-[#EF4444]">{form.formState.errors.newPassword.message}</p>
              )}
            </div>
            <button type="submit" disabled={form.formState.isSubmitting} className="ic-btn-primary w-full">
              Guardar nueva contraseña
            </button>
          </form>
        )}
      </div>
    </div>
  );
}
