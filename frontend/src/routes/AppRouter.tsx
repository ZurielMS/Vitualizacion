import type { ReactNode } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { useAuth } from '../store/AuthContext';
import { AppLayout, LoadingState } from '../components/common';
import { LoginPage } from '../modules/auth/LoginPage';
import { ForgotPasswordPage, ResetPasswordPage } from '../modules/auth/ForgotResetPasswordPages';
import { DashboardPage } from '../modules/dashboard/DashboardPage';
import { InfrastructurePage } from '../modules/infrastructure/InfrastructurePage';
import { UsersPage } from '../modules/users/UsersPage';
import { RolesPage } from '../modules/roles/RolesPage';
import { AuditPage } from '../modules/audit/AuditPage';
import { SettingsPage } from '../modules/settings/SettingsPage';
import { MonitoringPage } from '../modules/monitoring/MonitoringPage';
import { AlertsPage } from '../modules/alerts/AlertsPage';
import { IncidentsPage } from '../modules/incidents/IncidentsPage';
import { AgentsPage } from '../modules/agents/AgentsPage';
import { HostsPage } from '../modules/hosts/HostsPage';
import { HostDetailPage } from '../modules/hosts/HostDetailPage';
import { VirtualizationsPage } from '../modules/virtual-machines/VirtualizationsPage';
import { NetworkingPage } from '../modules/networking/NetworkingPage';
import { LinuxPage, WindowsPage } from '../modules/workloads/OsFleetPages';
import { IisPage } from '../modules/iis/IisPage';
import { DockerPage } from '../modules/docker/DockerPage';
import { StoragePage } from '../modules/storage/StoragePage';
import { OperationsPage } from '../modules/operations/OperationsPage';
import { ReportsPage } from '../modules/reports/ReportsPage';

function ProtectedRoute({
  children,
  permission,
}: {
  children: ReactNode;
  permission?: string;
}) {
  const { user, isLoading, hasPermission } = useAuth();

  if (isLoading) {
    return (
      <div className="flex min-h-screen items-center justify-center p-4">
        <LoadingState message="Validando sesión..." />
      </div>
    );
  }

  if (!user) return <Navigate to="/login" replace />;
  if (permission && !hasPermission(permission)) return <Navigate to="/" replace />;

  return <AppLayout>{children}</AppLayout>;
}

export function AppRouter() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="/reset-password" element={<ResetPasswordPage />} />

        <Route path="/" element={<ProtectedRoute><DashboardPage /></ProtectedRoute>} />
        <Route path="/infrastructure" element={<ProtectedRoute permission="infrastructure.view"><InfrastructurePage /></ProtectedRoute>} />
        <Route path="/virtual-machines" element={<ProtectedRoute permission="virtualmachines.view"><VirtualizationsPage /></ProtectedRoute>} />
        <Route path="/hosts" element={<ProtectedRoute permission="infrastructure.view"><HostsPage /></ProtectedRoute>} />
        <Route path="/hosts/:id" element={<ProtectedRoute permission="infrastructure.view"><HostDetailPage /></ProtectedRoute>} />
        <Route path="/windows" element={<ProtectedRoute permission="infrastructure.view"><WindowsPage /></ProtectedRoute>} />
        <Route path="/linux" element={<ProtectedRoute permission="infrastructure.view"><LinuxPage /></ProtectedRoute>} />
        <Route path="/iis" element={<ProtectedRoute permission="iis.view"><IisPage /></ProtectedRoute>} />
        <Route path="/docker" element={<ProtectedRoute permission="docker.view"><DockerPage /></ProtectedRoute>} />
        <Route path="/storage" element={<ProtectedRoute permission="storage.view"><StoragePage /></ProtectedRoute>} />
        <Route path="/networking" element={<ProtectedRoute permission="infrastructure.view"><NetworkingPage /></ProtectedRoute>} />
        <Route path="/monitoring" element={<ProtectedRoute permission="infrastructure.view"><MonitoringPage /></ProtectedRoute>} />
        <Route path="/agents" element={<ProtectedRoute permission="agents.view"><AgentsPage /></ProtectedRoute>} />
        <Route path="/alerts" element={<ProtectedRoute permission="alerts.view"><AlertsPage /></ProtectedRoute>} />
        <Route path="/incidents" element={<ProtectedRoute permission="alerts.view"><IncidentsPage /></ProtectedRoute>} />
        <Route path="/operations" element={<ProtectedRoute><OperationsPage /></ProtectedRoute>} />
        <Route path="/reports" element={<ProtectedRoute permission="reports.view"><ReportsPage /></ProtectedRoute>} />
        <Route path="/users" element={<ProtectedRoute permission="users.manage"><UsersPage /></ProtectedRoute>} />
        <Route path="/roles" element={<ProtectedRoute permission="roles.manage"><RolesPage /></ProtectedRoute>} />
        <Route path="/audit" element={<ProtectedRoute permission="audit.view"><AuditPage /></ProtectedRoute>} />
        <Route path="/settings" element={<ProtectedRoute><SettingsPage /></ProtectedRoute>} />

        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  );
}
