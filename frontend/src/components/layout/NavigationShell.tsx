import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { Link, NavLink, useLocation, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  AlertTriangle,
  Bell,
  Boxes,
  Building2,
  CheckCircle2,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  Cpu,
  FileBarChart,
  FileCheck2,
  FolderKanban,
  Globe,
  HardDrive,
  LayoutDashboard,
  Layers,
  LogOut,
  Menu,
  Monitor,
  Moon,
  Network,
  Search,
  Server,
  Settings,
  Shield,
  ShieldCheck,
  Sun,
  Terminal,
  User as UserIcon,
  Users,
  Wifi,
  WifiOff,
  X,
} from 'lucide-react';
import { useAuth } from '../../store/AuthContext';
import { useTheme } from '../../store/ThemeContext';
import { useWorkspaceFilter } from '../../store/WorkspaceFilterContext';
import { adminService } from '../../services/adminService';
import { monitoringService } from '../../services/monitoringService';
import { agentsService } from '../../services/agentsService';
import { BrandLogo } from '../common/BrandLogo';
import { Dropdown, RefreshControls, ResponsiveModal, SeverityBadge, StatusIndicator } from '../common/UiPrimitives';

export interface NavItem {
  to: string;
  label: string;
  icon: ReactNode;
  category: 'GENERAL' | 'SISTEMAS' | 'OPERACIONES' | 'ADMINISTRACIÓN';
  permission?: string;
}

export const NAV_ITEMS: NavItem[] = [
  // GENERAL
  { to: '/', label: 'Dashboard', icon: <LayoutDashboard className="h-4 w-4" />, category: 'GENERAL' },
  { to: '/infrastructure', label: 'Infraestructura', icon: <Layers className="h-4 w-4" />, category: 'GENERAL', permission: 'infrastructure.view' },
  { to: '/virtual-machines', label: 'Virtualizaciones', icon: <Cpu className="h-4 w-4" />, category: 'GENERAL', permission: 'virtualmachines.view' },

  // SISTEMAS
  { to: '/hosts', label: 'Servidores', icon: <Server className="h-4 w-4" />, category: 'SISTEMAS', permission: 'infrastructure.view' },
  { to: '/windows', label: 'Windows', icon: <Monitor className="h-4 w-4" />, category: 'SISTEMAS', permission: 'infrastructure.view' },
  { to: '/linux', label: 'Linux', icon: <Terminal className="h-4 w-4" />, category: 'SISTEMAS', permission: 'infrastructure.view' },
  { to: '/iis', label: 'IIS', icon: <Globe className="h-4 w-4" />, category: 'SISTEMAS', permission: 'iis.view' },
  { to: '/docker', label: 'Docker', icon: <Boxes className="h-4 w-4" />, category: 'SISTEMAS', permission: 'docker.view' },
  { to: '/storage', label: 'Almacenamiento', icon: <HardDrive className="h-4 w-4" />, category: 'SISTEMAS', permission: 'storage.view' },
  { to: '/networking', label: 'Redes', icon: <Network className="h-4 w-4" />, category: 'SISTEMAS', permission: 'infrastructure.view' },

  // OPERACIONES
  { to: '/monitoring', label: 'Monitoreo', icon: <Activity className="h-4 w-4" />, category: 'OPERACIONES', permission: 'infrastructure.view' },
  { to: '/agents', label: 'Agentes', icon: <ShieldCheck className="h-4 w-4" />, category: 'OPERACIONES', permission: 'agents.view' },
  { to: '/alerts', label: 'Alertas', icon: <Bell className="h-4 w-4" />, category: 'OPERACIONES', permission: 'alerts.view' },
  { to: '/incidents', label: 'Incidentes', icon: <AlertTriangle className="h-4 w-4" />, category: 'OPERACIONES', permission: 'alerts.view' },
  { to: '/operations', label: 'Operaciones', icon: <Terminal className="h-4 w-4" />, category: 'OPERACIONES' },

  // ADMINISTRACIÓN
  { to: '/reports', label: 'Reportes', icon: <FileBarChart className="h-4 w-4" />, category: 'ADMINISTRACIÓN', permission: 'reports.view' },
  { to: '/users', label: 'Usuarios', icon: <Users className="h-4 w-4" />, category: 'ADMINISTRACIÓN', permission: 'users.manage' },
  { to: '/roles', label: 'Roles y permisos', icon: <Shield className="h-4 w-4" />, category: 'ADMINISTRACIÓN', permission: 'roles.manage' },
  { to: '/audit', label: 'Auditoría', icon: <FileCheck2 className="h-4 w-4" />, category: 'ADMINISTRACIÓN', permission: 'audit.view' },
  { to: '/settings', label: 'Configuración', icon: <Settings className="h-4 w-4" />, category: 'ADMINISTRACIÓN' },
];

const CATEGORY_ORDER: NavItem['category'][] = ['GENERAL', 'SISTEMAS', 'OPERACIONES', 'ADMINISTRACIÓN'];

export function Breadcrumbs() {
  const { pathname } = useLocation();

  const crumbs = useMemo(() => {
    if (pathname === '/') {
      return [{ label: 'InfraControl', to: '/' }, { label: 'Dashboard' }];
    }

    const segments = pathname.split('/').filter(Boolean);
    const items: Array<{ label: string; to?: string }> = [{ label: 'Dashboard', to: '/' }];

    if (segments[0] === 'hosts' && segments[1]) {
      items.push({ label: 'Servidores', to: '/hosts' });
      items.push({ label: 'Ficha de servidor' });
      return items;
    }

    const matched = NAV_ITEMS.find((n) => n.to === `/${segments[0]}`);
    if (matched) {
      items.push({ label: matched.category.charAt(0) + matched.category.slice(1).toLowerCase() });
      items.push({ label: matched.label });
    } else {
      items.push({ label: segments.join(' / ') });
    }
    return items;
  }, [pathname]);

  return (
    <nav aria-label="Breadcrumb" className="flex items-center gap-1.5 text-xs text-[var(--ic-muted)] min-w-0">
      {crumbs.map((c, idx) => (
        <span key={`${c.label}-${idx}`} className="flex items-center gap-1.5 min-w-0">
          {idx > 0 && <ChevronRight className="h-3.5 w-3.5 shrink-0 opacity-60" />}
          {c.to && idx < crumbs.length - 1 ? (
            <Link to={c.to} className="truncate hover:text-[var(--ic-text)] transition-colors">
              {c.label}
            </Link>
          ) : (
            <span className={`truncate ${idx === crumbs.length - 1 ? 'font-semibold text-[var(--ic-text)]' : ''}`}>
              {c.label}
            </span>
          )}
        </span>
      ))}
    </nav>
  );
}

export function Sidebar({
  collapsed,
  onToggleCollapse,
  activeAlertCount = 0,
}: {
  collapsed: boolean;
  onToggleCollapse: () => void;
  activeAlertCount?: number;
}) {
  const { hasPermission } = useAuth();

  const visibleItems = NAV_ITEMS.filter((item) => !item.permission || hasPermission(item.permission));

  return (
    <aside
      className={`relative hidden md:sticky md:top-0 md:z-20 md:flex md:h-screen md:shrink-0 md:flex-col md:border-r md:border-[var(--ic-border)] md:bg-[var(--ic-surface)] transition-all duration-200 ${
        collapsed ? 'md:w-[76px]' : 'md:w-[260px]'
      }`}
    >
      <button
        type="button"
        onClick={onToggleCollapse}
        aria-label={collapsed ? 'Expandir menú lateral' : 'Contraer menú lateral'}
        title={collapsed ? 'Expandir menú' : 'Contraer menú'}
        className="absolute -right-3.5 top-5 z-40 flex h-7 w-7 items-center justify-center rounded-full border border-[var(--ic-border)] bg-[var(--ic-card)] text-[var(--ic-text)] shadow-card transition hover:border-[#3B82F6] hover:bg-[var(--ic-elevated)] hover:text-[#60A5FA]"
      >
        {collapsed ? <ChevronRight className="h-4 w-4" /> : <ChevronLeft className="h-4 w-4" />}
      </button>

      <div
        className={`flex h-16 items-center border-b border-[var(--ic-border)] ${
          collapsed ? 'justify-center px-2' : 'justify-start px-4'
        }`}
      >
        <Link to="/" className="min-w-0">
          <BrandLogo compact={collapsed} />
        </Link>
      </div>

      <nav aria-label="Menú principal" className="flex-1 space-y-4 overflow-y-auto overflow-x-visible px-2.5 py-4">
        {CATEGORY_ORDER.map((category, catIdx) => {
          const items = visibleItems.filter((i) => i.category === category);
          if (items.length === 0) return null;

          return (
            <div key={category} className={catIdx > 0 ? 'border-t border-[var(--ic-border)]/60 pt-3' : ''}>
              {!collapsed ? (
                <p className="mb-1.5 px-3 text-[10px] font-semibold uppercase tracking-widest text-[var(--ic-muted)]/80">
                  {category}
                </p>
              ) : (
                <div className="mx-auto mb-1.5 h-px w-6 bg-[var(--ic-border)]" />
              )}

              <div className="space-y-0.5">
                {items.map((item) => (
                  <div key={item.to} className="group relative">
                    <NavLink
                      to={item.to}
                      end={item.to === '/'}
                      className={({ isActive }) =>
                        `relative flex items-center justify-between gap-2.5 rounded-xl px-3 py-2 text-[13px] font-medium transition-all focus:outline-none focus-visible:ring-2 focus-visible:ring-[#3B82F6]/60 ${
                          isActive
                            ? 'bg-[#3B82F6]/15 font-semibold text-[#2563EB] dark:text-[#60A5FA] before:absolute before:left-0 before:top-1.5 before:bottom-1.5 before:w-[3px] before:rounded-r-full before:bg-[#3B82F6]'
                            : 'text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]'
                        }`
                      }
                    >
                      <span className={`flex items-center gap-2.5 truncate ${collapsed ? 'mx-auto' : ''}`}>
                        <span className="shrink-0">{item.icon}</span>
                        {!collapsed && <span className="truncate">{item.label}</span>}
                      </span>
                      {!collapsed && item.to === '/alerts' && activeAlertCount > 0 && (
                        <span className="rounded-full bg-[#EF4444]/20 px-1.5 py-0.5 text-[10px] font-bold tabular-nums text-[#EF4444]">
                          {activeAlertCount}
                        </span>
                      )}
                    </NavLink>

                    {/* Tooltip cuando el menú está contraído */}
                    {collapsed && (
                      <div className="pointer-events-none fixed z-50 ml-16 -mt-8 hidden whitespace-nowrap rounded-lg border border-[var(--ic-border)] bg-[var(--ic-card)] px-2.5 py-1 text-xs font-medium text-[var(--ic-text)] shadow-card group-hover:block">
                        {item.label}
                        {item.to === '/alerts' && activeAlertCount > 0 ? ` (${activeAlertCount})` : ''}
                      </div>
                    )}
                  </div>
                ))}
              </div>
            </div>
          );
        })}
      </nav>
    </aside>
  );
}

export function MobileNavigation({
  open,
  onClose,
  activeAlertCount = 0,
}: {
  open: boolean;
  onClose: () => void;
  activeAlertCount?: number;
}) {
  const { hasPermission } = useAuth();
  if (!open) return null;

  const visibleItems = NAV_ITEMS.filter((item) => !item.permission || hasPermission(item.permission));

  return (
    <div className="fixed inset-0 z-50 flex md:hidden" role="dialog" aria-modal="true">
      <div className="fixed inset-0 bg-[#080D18]/75 backdrop-blur-sm" onClick={onClose} />
      <aside className="relative z-10 flex h-full w-72 max-w-[86vw] flex-col border-r border-[var(--ic-border)] bg-[var(--ic-surface)] shadow-2xl">
        <div className="flex h-16 items-center justify-between border-b border-[var(--ic-border)] px-4">
          <BrandLogo />
          <button
            type="button"
            onClick={onClose}
            aria-label="Cerrar menú móvil"
            className="rounded-lg p-1.5 text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <nav className="flex-1 space-y-4 overflow-y-auto p-3.5">
          {CATEGORY_ORDER.map((category, idx) => {
            const items = visibleItems.filter((i) => i.category === category);
            if (items.length === 0) return null;

            return (
              <div key={category} className={idx > 0 ? 'border-t border-[var(--ic-border)]/60 pt-3' : ''}>
                <p className="mb-1.5 px-3 text-[10px] font-semibold uppercase tracking-widest text-[var(--ic-muted)]/80">
                  {category}
                </p>
                <div className="space-y-1">
                  {items.map((item) => (
                    <NavLink
                      key={item.to}
                      to={item.to}
                      end={item.to === '/'}
                      onClick={onClose}
                      className={({ isActive }) =>
                        `flex min-h-[42px] items-center justify-between rounded-xl px-3 py-2 text-sm font-medium transition ${
                          isActive
                            ? 'bg-[#3B82F6]/15 text-[#3B82F6] dark:text-[#60A5FA]'
                            : 'text-[var(--ic-muted)] hover:bg-[var(--ic-elevated)] hover:text-[var(--ic-text)]'
                        }`
                      }
                    >
                      <span className="flex items-center gap-3">
                        {item.icon}
                        <span>{item.label}</span>
                      </span>
                      {item.to === '/alerts' && activeAlertCount > 0 && (
                        <span className="rounded-full bg-[#EF4444]/20 px-2 py-0.5 text-[11px] font-bold text-[#EF4444]">
                          {activeAlertCount}
                        </span>
                      )}
                    </NavLink>
                  ))}
                </div>
              </div>
            );
          })}
        </nav>
      </aside>
    </div>
  );
}

export function Header({
  onOpenMobileMenu,
  activeAlertCount = 0,
}: {
  onOpenMobileMenu: () => void;
  activeAlertCount?: number;
}) {
  const { user, signalrConnected, hasPermission, logout } = useAuth();
  const { theme, toggleTheme } = useTheme();
  const { selectedProjectId, setSelectedProjectId } = useWorkspaceFilter();
  const navigate = useNavigate();

  const [searchOpen, setSearchOpen] = useState(false);
  const [globalQuery, setGlobalQuery] = useState('');

  const projectsQuery = useQuery({
    queryKey: ['infra', 'projects'],
    queryFn: adminService.getProjects,
    enabled: Boolean(user),
  });

  const recentAlertsQuery = useQuery({
    queryKey: ['header', 'alerts-preview'],
    queryFn: () => monitoringService.getAlerts({ status: 0, page: 1, pageSize: 5 }),
    enabled: Boolean(user) && hasPermission('alerts.view'),
    refetchInterval: 45_000,
  });

  const hostsSearchQuery = useQuery({
    queryKey: ['header', 'hosts-search', globalQuery],
    queryFn: () => agentsService.getHosts({ search: globalQuery || undefined, page: 1, pageSize: 6 }),
    enabled: searchOpen && hasPermission('infrastructure.view'),
  });

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setSearchOpen((prev) => !prev);
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const filteredModules = useMemo(() => {
    const q = globalQuery.trim().toLowerCase();
    return NAV_ITEMS.filter((item) => (!item.permission || hasPermission(item.permission))).filter(
      (item) => !q || item.label.toLowerCase().includes(q) || item.category.toLowerCase().includes(q),
    );
  }, [globalQuery, hasPermission]);

  const handleLogout = async () => {
    await logout();
    navigate('/login');
  };

  const initials = useMemo(() => {
    const name = user?.fullName || user?.username || 'IC';
    return name
      .split(' ')
      .slice(0, 2)
      .map((s) => s[0]?.toUpperCase() || '')
      .join('');
  }, [user]);

  return (
    <>
      <header className="sticky top-0 z-30 flex h-16 items-center justify-between gap-3 border-b border-[var(--ic-border)] bg-[var(--ic-surface)]/95 px-3 backdrop-blur-md sm:px-6">
        {/* Izquierda: Menú móvil + Breadcrumbs + Org & Proyecto */}
        <div className="flex items-center gap-3 min-w-0 flex-1">
          <button
            type="button"
            onClick={onOpenMobileMenu}
            aria-label="Abrir menú"
            className="inline-flex min-h-[40px] min-w-[40px] shrink-0 items-center justify-center rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] text-[var(--ic-text)] hover:bg-[var(--ic-elevated)] md:hidden"
          >
            <Menu className="h-5 w-5" />
          </button>

          <div className="min-w-0 space-y-0.5">
            <div className="flex items-center gap-2 text-[11px] text-[var(--ic-muted)]">
              <span className="hidden items-center gap-1 font-medium sm:inline-flex">
                <Building2 className="h-3 w-3 text-[#3B82F6]" />
                {user?.organizationName || 'InfraControl Org'}
              </span>
              <span className="hidden sm:inline opacity-40">·</span>
              <Breadcrumbs />
            </div>
          </div>
        </div>

        {/* Derecha: Selector de proyecto, Buscador global, SignalR, Notificaciones, Tema, Cuenta */}
        <div className="flex items-center gap-2 shrink-0">
          {/* Selector de proyecto global */}
          {(projectsQuery.data?.length || 0) > 0 && (
            <div className="hidden xl:flex items-center gap-1.5 rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] px-2.5 py-1">
              <FolderKanban className="h-3.5 w-3.5 text-[#3B82F6]" />
              <select
                aria-label="Selector de proyecto"
                value={selectedProjectId}
                onChange={(e) => setSelectedProjectId(e.target.value)}
                className="bg-transparent text-xs font-medium text-[var(--ic-text)] focus:outline-none"
              >
                <option value="" className="bg-[var(--ic-surface)]">Todos los proyectos</option>
                {(projectsQuery.data || []).map((p) => (
                  <option key={p.id} value={p.id} className="bg-[var(--ic-surface)]">
                    {p.name}
                  </option>
                ))}
              </select>
            </div>
          )}

          {/* Buscador global */}
          <button
            type="button"
            onClick={() => setSearchOpen(true)}
            aria-label="Buscador global"
            className="inline-flex min-h-[38px] items-center gap-2 rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] px-2.5 text-xs text-[var(--ic-muted)] transition hover:border-[#3B82F6]/60 hover:text-[var(--ic-text)] sm:px-3"
          >
            <Search className="h-3.5 w-3.5" />
            <span className="hidden md:inline">Buscar...</span>
            <kbd className="hidden rounded border border-[var(--ic-border)] bg-[var(--ic-surface)] px-1.5 py-0.5 font-mono text-[10px] lg:inline">
              Ctrl K
            </kbd>
          </button>

          {/* Auto-refresco y recarga manual 24/7 */}
          <div className="hidden lg:inline-flex">
            <RefreshControls compact />
          </div>

          {/* Indicador de conexión SignalR */}
          <span
            title={signalrConnected ? 'Canal en tiempo real SignalR conectado' : 'SignalR reconectando'}
            className="hidden sm:inline-flex"
          >
            <StatusIndicator
              label={signalrConnected ? 'En vivo' : 'Reconectando'}
              tone={signalrConnected ? 'success' : 'warning'}
              pulse={signalrConnected}
            />
          </span>
          <span className="sm:hidden" title={signalrConnected ? 'En vivo' : 'Reconectando'}>
            {signalrConnected ? (
              <Wifi className="h-4 w-4 text-[#10B981]" />
            ) : (
              <WifiOff className="h-4 w-4 text-[#F59E0B]" />
            )}
          </span>

          {/* Centro de notificaciones */}
          {hasPermission('alerts.view') && (
            <Dropdown
              trigger={
                <button
                  type="button"
                  aria-label="Centro de notificaciones"
                  className="relative inline-flex min-h-[38px] min-w-[38px] items-center justify-center rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] text-[var(--ic-muted)] transition hover:border-[#3B82F6]/60 hover:text-[var(--ic-text)]"
                >
                  <Bell className="h-4 w-4" />
                  {activeAlertCount > 0 && (
                    <span className="absolute -right-1 -top-1 flex h-4 min-w-[16px] items-center justify-center rounded-full bg-[#EF4444] px-1 text-[10px] font-bold text-white">
                      {activeAlertCount > 99 ? '99+' : activeAlertCount}
                    </span>
                  )}
                </button>
              }
            >
              {(close) => (
                <div className="w-72 space-y-2 p-1">
                  <div className="flex items-center justify-between border-b border-[var(--ic-border)] pb-2">
                    <span className="text-xs font-semibold text-[var(--ic-text)]">Alertas activas</span>
                    <button
                      type="button"
                      onClick={() => {
                        close();
                        navigate('/alerts');
                      }}
                      className="text-[11px] font-medium text-[#3B82F6] hover:underline"
                    >
                      Ver todas
                    </button>
                  </div>
                  {(recentAlertsQuery.data?.items?.length || 0) === 0 ? (
                    <div className="flex items-center gap-2 py-4 text-xs text-[var(--ic-muted)]">
                      <CheckCircle2 className="h-4 w-4 text-[#10B981]" />
                      <span>Sin alertas activas en este momento.</span>
                    </div>
                  ) : (
                    <div className="max-h-64 space-y-1.5 overflow-y-auto">
                      {recentAlertsQuery.data!.items.map((a) => (
                        <button
                          key={a.id}
                          type="button"
                          onClick={() => {
                            close();
                            navigate('/alerts');
                          }}
                          className="w-full rounded-lg border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] p-2 text-left transition hover:border-[#3B82F6]/50"
                        >
                          <div className="flex items-center justify-between gap-2">
                            <span className="truncate text-xs font-semibold text-[var(--ic-text)]">{a.ruleName}</span>
                            <SeverityBadge severity={a.severity} />
                          </div>
                          <p className="mt-1 truncate text-[11px] text-[var(--ic-muted)]">
                            {a.hostname || a.source} · {a.message}
                          </p>
                        </button>
                      ))}
                    </div>
                  )}
                </div>
              )}
            </Dropdown>
          )}

          {/* Selector de tema */}
          <button
            type="button"
            onClick={toggleTheme}
            aria-label="Cambiar tema claro u oscuro"
            title={theme === 'dark' ? 'Cambiar a tema claro' : 'Cambiar a tema oscuro'}
            className="inline-flex min-h-[38px] min-w-[38px] items-center justify-center rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] text-[var(--ic-muted)] transition hover:border-[#3B82F6]/60 hover:text-[var(--ic-text)]"
          >
            {theme === 'dark' ? <Sun className="h-4 w-4 text-[#F59E0B]" /> : <Moon className="h-4 w-4 text-[#3B82F6]" />}
          </button>

          {/* Perfil de usuario y Menú de cuenta */}
          {user && (
            <Dropdown
              trigger={
                <button
                  type="button"
                  className="inline-flex min-h-[38px] items-center gap-2 rounded-xl border border-[var(--ic-border)] bg-[var(--ic-card)] px-2 py-1 text-left transition hover:border-[#3B82F6]/60"
                >
                  <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-[#3B82F6]/20 text-xs font-bold text-[#60A5FA]">
                    {initials}
                  </span>
                  <span className="hidden max-w-[130px] leading-tight lg:block">
                    <span className="block truncate text-xs font-semibold text-[var(--ic-text)]">{user.fullName}</span>
                    <span className="block truncate text-[10px] text-[var(--ic-muted)]">{user.roles[0] || 'Operador'}</span>
                  </span>
                  <ChevronDown className="hidden h-3.5 w-3.5 text-[var(--ic-muted)] sm:block" />
                </button>
              }
            >
              {(close) => (
                <div className="w-60 space-y-1 p-1">
                  <div className="border-b border-[var(--ic-border)] px-2.5 py-2">
                    <p className="truncate text-xs font-semibold text-[var(--ic-text)]">{user.fullName}</p>
                    <p className="truncate text-[11px] text-[var(--ic-muted)]">{user.email}</p>
                    <p className="mt-1 truncate text-[10px] font-medium text-[#60A5FA]">{user.roles.join(' · ')}</p>
                  </div>

                  <button
                    type="button"
                    onClick={() => {
                      close();
                      navigate('/settings');
                    }}
                    className="flex w-full items-center gap-2 rounded-lg px-2.5 py-2 text-xs font-medium text-[var(--ic-text)] hover:bg-[var(--ic-elevated)]"
                  >
                    <UserIcon className="h-4 w-4 text-[var(--ic-muted)]" />
                    Perfil, 2FA y sesiones
                  </button>

                  <button
                    type="button"
                    onClick={() => {
                      close();
                      void handleLogout();
                    }}
                    className="flex w-full items-center gap-2 rounded-lg px-2.5 py-2 text-xs font-medium text-[#EF4444] hover:bg-[#EF4444]/10"
                  >
                    <LogOut className="h-4 w-4" />
                    Cerrar sesión
                  </button>
                </div>
              )}
            </Dropdown>
          )}
        </div>
      </header>

      {/* Modal de Buscador Global (Ctrl+K) */}
      <ResponsiveModal
        open={searchOpen}
        title="Búsqueda global en InfraControl"
        subtitle="Navega a cualquier módulo o ficha de servidor registrada"
        onClose={() => setSearchOpen(false)}
        maxWidth="max-w-xl"
      >
        <div className="space-y-4">
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--ic-muted)]" />
            <input
              autoFocus
              type="search"
              value={globalQuery}
              onChange={(e) => setGlobalQuery(e.target.value)}
              placeholder="Buscar módulo, servidor, hostname o IP..."
              className="ic-input pl-9"
            />
          </div>

          {(hostsSearchQuery.data?.items?.length || 0) > 0 && (
            <div>
              <p className="mb-2 text-[11px] font-semibold uppercase tracking-wider text-[var(--ic-muted)]">
                Servidores encontrados
              </p>
              <div className="space-y-1.5">
                {hostsSearchQuery.data!.items.map((h) => (
                  <button
                    key={h.id}
                    type="button"
                    onClick={() => {
                      setSearchOpen(false);
                      setGlobalQuery('');
                      navigate(`/hosts/${h.id}`);
                    }}
                    className="flex w-full items-center justify-between rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)] px-3 py-2 text-left text-xs hover:border-[#3B82F6]"
                  >
                    <span className="flex items-center gap-2.5 font-medium text-[var(--ic-text)]">
                      <Server className="h-4 w-4 text-[#3B82F6]" />
                      {h.hostname}
                    </span>
                    <span className="font-mono text-[11px] text-[var(--ic-muted)]">{h.ipAddress || h.osFamily}</span>
                  </button>
                ))}
              </div>
            </div>
          )}

          <div>
            <p className="mb-2 text-[11px] font-semibold uppercase tracking-wider text-[var(--ic-muted)]">
              Módulos de plataforma
            </p>
            <div className="grid max-h-64 grid-cols-1 gap-1.5 overflow-y-auto sm:grid-cols-2">
              {filteredModules.slice(0, 12).map((m) => (
                <button
                  key={m.to}
                  type="button"
                  onClick={() => {
                    setSearchOpen(false);
                    setGlobalQuery('');
                    navigate(m.to);
                  }}
                  className="flex items-center gap-2.5 rounded-xl border border-[var(--ic-border)]/70 bg-[var(--ic-surface)] px-3 py-2 text-left text-xs font-medium text-[var(--ic-text)] hover:border-[#3B82F6] hover:bg-[var(--ic-elevated)]"
                >
                  <span className="text-[#60A5FA]">{m.icon}</span>
                  <span className="truncate">{m.label}</span>
                </button>
              ))}
            </div>
          </div>
        </div>
      </ResponsiveModal>
    </>
  );
}

export function AppLayout({ children }: { children: ReactNode }) {
  const { user, hasPermission } = useAuth();
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  const summaryBadgeQuery = useQuery({
    queryKey: ['dashboard', 'summary', '', '', '', ''],
    queryFn: () => monitoringService.getDashboardSummary({}),
    enabled: Boolean(user) && hasPermission('infrastructure.view'),
    staleTime: 25_000,
    refetchInterval: 45_000,
  });

  const activeAlertCount = summaryBadgeQuery.data?.activeAlerts || 0;

  return (
    <div className="flex min-h-screen w-full bg-[var(--ic-bg)] text-[var(--ic-text)]">
      <Sidebar
        collapsed={sidebarCollapsed}
        onToggleCollapse={() => setSidebarCollapsed((c) => !c)}
        activeAlertCount={activeAlertCount}
      />
      <MobileNavigation
        open={mobileMenuOpen}
        onClose={() => setMobileMenuOpen(false)}
        activeAlertCount={activeAlertCount}
      />

      <div className="flex min-w-0 flex-1 flex-col">
        <Header onOpenMobileMenu={() => setMobileMenuOpen(true)} activeAlertCount={activeAlertCount} />
        <main className="mx-auto w-full max-w-[1640px] flex-1 p-3 sm:p-5 lg:p-6">{children}</main>
      </div>
    </div>
  );
}
