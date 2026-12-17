import { describe, expect, it } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ThemeProvider } from '../store/ThemeContext';
import { AuthProvider } from '../store/AuthContext';
import { ToastProvider } from '../store/ToastContext';
import { LoginPage } from '../modules/auth/LoginPage';
import { NAV_ITEMS } from '../components/layout/NavigationShell';
import {
  AlertCard,
  BrandLogo,
  KpiCard,
  MetricCard,
  ResponsiveTable,
  SeverityBadge,
  StatusBadge,
  Tabs,
} from '../components/common';

describe('UI Kit InfraControl y Login Responsive', () => {
  it('renderiza LoginPage con identidad InfraControl, campos obligatorios y toggle de tema', () => {
    render(
      <ThemeProvider>
        <ToastProvider>
          <AuthProvider>
            <MemoryRouter>
              <LoginPage />
            </MemoryRouter>
          </AuthProvider>
        </ToastProvider>
      </ThemeProvider>,
    );

    expect(screen.getByText('InfraControl')).toBeInTheDocument();
    expect(screen.getByText('Infrastructure Control Center')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Iniciar sesión/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Cambiar tema/i })).toBeInTheDocument();

    const togglePwdBtn = screen.getByRole('button', { name: /Mostrar contraseña/i });
    const pwdInput = screen.getByPlaceholderText('••••••••••••') as HTMLInputElement;
    expect(pwdInput.type).toBe('password');
    fireEvent.click(togglePwdBtn);
    expect(pwdInput.type).toBe('text');
  });

  it('renderiza componentes del sistema de diseño (KpiCard, Tabs, SeverityBadge, ResponsiveTable)', () => {
    const rows = [
      { id: '1', name: 'PROD-CORE', status: 'Activo' },
      { id: '2', name: 'DEV-APP', status: 'Pendiente' },
    ];

    render(
      <div>
        <BrandLogo />
        <KpiCard title="CPU Global" value="42%" hint="PromQL" progressPercent={42} />
        <MetricCard title="Servidores" value={12} hint="PostgreSQL" />
        <AlertCard title="Aviso" message="Sistema operativo 24/7" severity="info" />
        <StatusBadge label="Operativo" tone="success" />
        <SeverityBadge severity={4} />
        <Tabs
          activeKey="engines"
          onChange={() => {}}
          items={[
            { key: 'engines', label: 'Motores', badge: 3 },
            { key: 'rules', label: 'Umbrales y reglas', badge: 5 },
          ]}
        />
        <ResponsiveTable
          data={rows}
          keyExtractor={(r) => r.id}
          columns={[
            { key: 'name', header: 'Nombre', render: (r) => r.name },
            { key: 'status', header: 'Estado', render: (r) => r.status },
          ]}
        />
      </div>,
    );

    expect(screen.getByText('CPU Global')).toBeInTheDocument();
    expect(screen.getByText('Servidores')).toBeInTheDocument();
    expect(screen.getByText('Operativo')).toBeInTheDocument();
    expect(screen.getByText('Crítica')).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Motores/i })).toBeInTheDocument();
    expect(screen.getAllByText('PROD-CORE').length).toBeGreaterThan(0);
  });

  it('mantiene las 4 categorías solicitadas en el Sidebar', () => {
    const categories = new Set(NAV_ITEMS.map((i) => i.category));
    expect(categories).toEqual(new Set(['GENERAL', 'SISTEMAS', 'OPERACIONES', 'ADMINISTRACIÓN']));
    expect(NAV_ITEMS.length).toBe(20);
  });
});
