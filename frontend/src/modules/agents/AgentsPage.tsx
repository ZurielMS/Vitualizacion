import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  Ban,
  Check,
  Clock,
  Copy,
  Download,
  Eye,
  KeyRound,
  Monitor,
  PackageCheck,
  Plus,
  RefreshCw,
  Server,
  ShieldCheck,
  Terminal,
  Trash2,
} from 'lucide-react';
import { agentsService } from '../../services/agentsService';
import { adminService } from '../../services/adminService';
import { apiClient } from '../../services/apiClient';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import type { AgentStatus, AgentTokenCreatedDto, AgentTokenDto } from '../../types/api';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  ErrorState,
  FilterPanel,
  KpiCard,
  LoadingSkeleton,
  PageHeader,
  Pagination,
  ResponsiveModal,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
  StatusIndicator,
  Tabs,
} from '../../components/common';

const AGENT_STATUS_LABELS = ['Pendiente', 'Instalando', 'Activo', 'Desconectado', 'Error', 'Revocado', 'Actualizando'];
const TOKEN_CACHE_KEY = 'icc_agent_tokens_cache';

function loadCachedTokens(): Record<string, AgentTokenCreatedDto> {
  try {
    const raw = sessionStorage.getItem(TOKEN_CACHE_KEY);
    return raw ? (JSON.parse(raw) as Record<string, AgentTokenCreatedDto>) : {};
  } catch {
    return {};
  }
}

function saveCachedToken(dto: AgentTokenCreatedDto) {
  try {
    const map = loadCachedTokens();
    map[dto.id] = dto;
    sessionStorage.setItem(TOKEN_CACHE_KEY, JSON.stringify(map));
  } catch {
    // Ignore storage quota errors
  }
}

function removeCachedToken(id: string) {
  try {
    const map = loadCachedTokens();
    delete map[id];
    sessionStorage.setItem(TOKEN_CACHE_KEY, JSON.stringify(map));
  } catch {
    // Ignore storage errors
  }
}

type TokenDerivedState = 'available' | 'used' | 'expired' | 'revoked';

function getTokenState(t: AgentTokenDto): TokenDerivedState {
  if (t.isRevoked) return 'revoked';
  if (t.usedAtUtc) return 'used';
  if (new Date(t.expiresAtUtc).getTime() <= Date.now()) return 'expired';
  return 'available';
}

function formatRemaining(expiresAtUtc: string): string {
  const diffMs = new Date(expiresAtUtc).getTime() - Date.now();
  if (diffMs <= 0) return 'Expirado';
  const mins = Math.ceil(diffMs / 60000);
  if (mins >= 60) {
    const hrs = Math.floor(mins / 60);
    const rem = mins % 60;
    return `${hrs}h ${rem}m restantes`;
  }
  return `${mins} min restantes`;
}

export function AgentsPage() {
  const { hasPermission, subscribeSignalR } = useAuth();
  const { pushToast } = useToast();
  const canInstall = hasPermission('agents.install');
  const canUpdate = hasPermission('agents.update');
  const canRevoke = hasPermission('agents.revoke');
  const qc = useQueryClient();

  const [tab, setTab] = useState<'agents' | 'tokens'>('agents');
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);

  const [tokenSearch, setTokenSearch] = useState('');
  const [tokenStateFilter, setTokenStateFilter] = useState('');

  const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL || '').replace(/\/+$/, '');
  const defaultServerUrl = apiBaseUrl || (typeof window !== 'undefined' ? window.location.origin : 'http://localhost');

  const [wizardOpen, setWizardOpen] = useState(false);
  const [platform, setPlatform] = useState<'linux' | 'windows'>('linux');
  const [serverUrl, setServerUrl] = useState(() => {
    if (typeof window === 'undefined') return 'http://localhost';
    const saved = localStorage.getItem('icc_agent_server_url');
    if (saved && !(apiBaseUrl && saved.replace(/\/+$/, '') === window.location.origin && apiBaseUrl !== window.location.origin)) {
      return saved;
    }
    return defaultServerUrl;
  });
  const [projectId, setProjectId] = useState('');
  const [environmentId, setEnvironmentId] = useState('');
  const [groupName, setGroupName] = useState('PRODUCCION');
  const [expiresInMinutes, setExpiresInMinutes] = useState(60);
  const [generated, setGenerated] = useState<AgentTokenCreatedDto | null>(null);
  const [downloadingSh, setDownloadingSh] = useState(false);
  const [cachedTokens, setCachedTokens] = useState<Record<string, AgentTokenCreatedDto>>(() => loadCachedTokens());
  const [copiedKey, setCopiedKey] = useState<string | null>(null);

  const [revokingAgentId, setRevokingAgentId] = useState<string | null>(null);
  const [deletingAgentId, setDeletingAgentId] = useState<string | null>(null);
  const [revokingTokenId, setRevokingTokenId] = useState<string | null>(null);
  const [deletingTokenId, setDeletingTokenId] = useState<string | null>(null);

  const agentsQuery = useQuery({
    queryKey: ['agents', search, statusFilter, page],
    queryFn: () =>
      agentsService.getAgents({
        search: search || undefined,
        status: statusFilter === '' ? undefined : (Number(statusFilter) as AgentStatus),
        page,
        pageSize: 20,
      }),
    staleTime: 15_000,
  });

  const tokensQuery = useQuery({
    queryKey: ['agent-tokens'],
    queryFn: agentsService.getTokens,
    enabled: canInstall,
    staleTime: 15_000,
  });

  const projectsQuery = useQuery({ queryKey: ['infra', 'projects'], queryFn: adminService.getProjects, staleTime: 60_000 });
  const envsQuery = useQuery({
    queryKey: ['infra', 'envs', projectId],
    queryFn: () => adminService.getEnvironments(projectId || undefined),
    staleTime: 60_000,
  });

  useEffect(() => {
    return subscribeSignalR('AgentStatusChanged', () => {
      void qc.invalidateQueries({ queryKey: ['agents'] });
    });
  }, [subscribeSignalR, qc]);

  const createTokenMut = useMutation({
    mutationFn: () =>
      agentsService.createToken({
        projectId: projectId || null,
        environmentId: environmentId || null,
        groupName: groupName || null,
        targetPlatform: platform,
        expiresInMinutes,
      }),
    onSuccess: (res) => {
      saveCachedToken(res);
      setCachedTokens(loadCachedTokens());
      setGenerated(res);
      void qc.invalidateQueries({ queryKey: ['agent-tokens'] });
      pushToast({
        title: 'Token de registro emitido',
        message: 'Copia y ejecuta el comando de instalación antes de cerrar.',
        tone: 'success',
      });
    },
  });

  const renewTokenMut = useMutation({
    mutationFn: agentsService.renewToken,
    onSuccess: (res, oldId) => {
      removeCachedToken(oldId);
      saveCachedToken(res);
      setCachedTokens(loadCachedTokens());
      setPlatform(res.targetPlatform === 'windows' ? 'windows' : 'linux');
      setGenerated(res);
      setWizardOpen(true);
      void qc.invalidateQueries({ queryKey: ['agent-tokens'] });
      pushToast({
        title: 'Token renovado',
        message: 'Se emitió un nuevo token de un solo uso con vigencia de 60 minutos.',
        tone: 'success',
      });
    },
  });

  const revokeTokenMut = useMutation({
    mutationFn: agentsService.revokeToken,
    onSuccess: (_, id) => {
      removeCachedToken(id);
      setCachedTokens(loadCachedTokens());
      setRevokingTokenId(null);
      void qc.invalidateQueries({ queryKey: ['agent-tokens'] });
      pushToast({ title: 'Token revocado', message: 'El token ya no puede utilizarse para registrar hosts.', tone: 'warning' });
    },
  });

  const deleteTokenMut = useMutation({
    mutationFn: agentsService.deleteToken,
    onSuccess: (_, id) => {
      removeCachedToken(id);
      setCachedTokens(loadCachedTokens());
      setDeletingTokenId(null);
      void qc.invalidateQueries({ queryKey: ['agent-tokens'] });
      pushToast({ title: 'Token eliminado del historial', tone: 'info' });
    },
  });

  const revokeAgentMut = useMutation({
    mutationFn: agentsService.revokeAgent,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['agents'] });
      setRevokingAgentId(null);
      pushToast({ title: 'Credenciales de agente revocadas', tone: 'warning' });
    },
  });

  const updateAgentMut = useMutation({
    mutationFn: agentsService.requestUpdate,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['agents'] });
      pushToast({ title: 'Actualización solicitada', message: 'El agente aplicará la actualización en el próximo ciclo.', tone: 'info' });
    },
  });

  const deleteAgentMut = useMutation({
    mutationFn: agentsService.deleteAgent,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['agents'] });
      setDeletingAgentId(null);
      pushToast({ title: 'Agente eliminado', tone: 'info' });
    },
  });

  const copyCommand = async (key: string, text: string) => {
    await navigator.clipboard.writeText(text);
    setCopiedKey(key);
    pushToast({ title: 'Comando copiado', message: 'Listo para pegar en la consola del servidor.', tone: 'success' });
    setTimeout(() => setCopiedKey(null), 2000);
  };

  const rawServerUrl = (serverUrl.trim() || defaultServerUrl).replace(/\/+$/, '');
  const effectiveServerUrl = /^https?:\/\//i.test(rawServerUrl) ? rawServerUrl : `http://${rawServerUrl}`;
  const isFrontendOriginMismatch =
    Boolean(apiBaseUrl) &&
    typeof window !== 'undefined' &&
    effectiveServerUrl.replace(/\/+$/, '') === window.location.origin &&
    apiBaseUrl !== window.location.origin;

  const downloadPrefilledLinuxScript = async (dto: AgentTokenCreatedDto) => {
    setDownloadingSh(true);
    try {
      const { data: rawTemplate } = await apiClient.get<string>('/install/linux.sh', { responseType: 'text' });
      const grp = (dto.groupName || 'DEFAULT').replace(/[^a-zA-Z0-9_-]/g, '_');
      const scriptText = rawTemplate
        .replace(/\r\n/g, '\n')
        .replace(/^SERVER_URL=""$/m, `SERVER_URL="${effectiveServerUrl}"`)
        .replace(/^TOKEN=""$/m, `TOKEN="${dto.rawToken}"`)
        .replace(/^GROUP_NAME="DEFAULT"$/m, `GROUP_NAME="${dto.groupName || 'DEFAULT'}"`);

      const blob = new Blob([scriptText], { type: 'text/x-shellscript;charset=utf-8' });
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `install-infracontrol-${grp.toLowerCase()}.sh`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);

      pushToast({
        title: 'Script .sh descargado',
        message: 'Muévelo a tu carpeta ~ (Home) y ejecútalo con sudo bash.',
        tone: 'success',
      });
    } catch {
      pushToast({
        title: 'No se pudo descargar el script .sh',
        message: 'Verifica que el backend esté en línea en /install/linux.sh.',
        tone: 'critical',
      });
    } finally {
      setDownloadingSh(false);
    }
  };

  const agents = agentsQuery.data?.items || [];
  const tokens = tokensQuery.data || [];

  const activeAgentsCount = useMemo(() => agents.filter((a) => a.status === 2).length, [agents]);
  const offlineAgentsCount = useMemo(() => agents.filter((a) => a.status === 3 || a.status === 4).length, [agents]);
  const linuxAgentsCount = useMemo(() => agents.filter((a) => a.platform.toLowerCase().includes('linux')).length, [agents]);
  const windowsAgentsCount = useMemo(() => agents.filter((a) => a.platform.toLowerCase().includes('win')).length, [agents]);

  const availableTokensCount = useMemo(() => tokens.filter((t) => getTokenState(t) === 'available').length, [tokens]);
  const revokedOrExpiredCount = useMemo(
    () => tokens.filter((t) => { const st = getTokenState(t); return st === 'revoked' || st === 'expired'; }).length,
    [tokens],
  );

  const filteredTokens = useMemo(() => {
    const q = tokenSearch.trim().toLowerCase();
    return tokens.filter((t) => {
      const state = getTokenState(t);
      if (tokenStateFilter && state !== tokenStateFilter) return false;
      if (q && !t.targetPlatform.toLowerCase().includes(q) && !(t.groupName || '').toLowerCase().includes(q)) return false;
      return true;
    });
  }, [tokens, tokenSearch, tokenStateFilter]);

  const openCachedTokenCommands = (dto: AgentTokenCreatedDto) => {
    setPlatform(dto.targetPlatform === 'windows' ? 'windows' : 'linux');
    setGenerated(dto);
    setWizardOpen(true);
  };

  return (
    <div className="space-y-6">
      <PageHeader
        title="Gestión Centralizada de Agentes"
        description="Instaladores propios Linux y Windows, tokens temporales de un solo uso con renovación segura y telemetría 24/7."
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <a href={`${apiBaseUrl}/install/linux.sh`} download="linux.sh" className="ic-btn-secondary">
              <Download className="h-3.5 w-3.5 text-[#60A5FA]" />
              linux.sh
            </a>
            <a href={`${apiBaseUrl}/install/windows.ps1`} download="windows.ps1" className="ic-btn-secondary">
              <Download className="h-3.5 w-3.5 text-[#60A5FA]" />
              windows.ps1
            </a>
            {canInstall && (
              <button
                type="button"
                onClick={() => {
                  setGenerated(null);
                  setWizardOpen(true);
                }}
                className="ic-btn-primary"
              >
                <Plus className="h-3.5 w-3.5" />
                Instalar nuevo agente
              </button>
            )}
          </div>
        }
      />

      {/* Resumen KPI */}
      <section className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <KpiCard
          title="Agentes instalados"
          value={agentsQuery.data?.totalCount ?? agents.length}
          hint={`${linuxAgentsCount} Linux · ${windowsAgentsCount} Windows`}
          icon={<ShieldCheck className="h-5 w-5" />}
          tone="info"
        />
        <KpiCard
          title="Agentes activos"
          value={activeAgentsCount}
          hint={offlineAgentsCount > 0 ? `${offlineAgentsCount} con desconexión o error` : 'Sin desconexiones detectadas'}
          icon={<Activity className="h-5 w-5" />}
          tone={offlineAgentsCount > 0 ? 'warning' : 'success'}
        />
        <KpiCard
          title="Tokens disponibles"
          value={availableTokensCount}
          hint={`${revokedOrExpiredCount} revocados/expirados · ${tokens.length} total`}
          icon={<KeyRound className="h-5 w-5" />}
          tone={availableTokensCount > 0 ? 'success' : 'neutral'}
        />
        <KpiCard
          title="Instaladores propios"
          value="Bash · PS1 · MSI"
          hint="infracontrol-agent · InfrastructureControlAgent"
          icon={<PackageCheck className="h-5 w-5" />}
          tone="info"
        />
      </section>

      <Tabs
        activeKey={tab}
        onChange={setTab}
        items={[
          { key: 'agents', label: 'Agentes instalados', icon: <Terminal className="h-4 w-4" />, badge: agentsQuery.data?.totalCount ?? agents.length },
          ...(canInstall
            ? [{ key: 'tokens' as const, label: 'Tokens de registro', icon: <KeyRound className="h-4 w-4" />, badge: tokens.length }]
            : []),
        ]}
      />

      {/* PESTAÑA 1: AGENTES INSTALADOS */}
      {tab === 'agents' && (
        <div className="space-y-4">
          <FilterPanel
            onReset={() => {
              setSearch('');
              setStatusFilter('');
              setPage(1);
              void agentsQuery.refetch();
            }}
          >
            <SearchBar value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="Buscar hostname, IP o ID de agente..." />
            <select
              aria-label="Filtrar por estado del agente"
              value={statusFilter}
              onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }}
              className="ic-select"
            >
              <option value="">Todos los estados</option>
              {AGENT_STATUS_LABELS.map((l, idx) => <option key={l} value={idx}>{l}</option>)}
            </select>
          </FilterPanel>

          {agentsQuery.isLoading ? (
            <LoadingSkeleton rows={4} />
          ) : agentsQuery.isError ? (
            <ErrorState message="No se pudo obtener la lista de agentes." onRetry={() => void agentsQuery.refetch()} />
          ) : (
            <DashboardCard
              title="Flota de Agentes Conectados"
              subtitle="Autenticación individual por credencial hash y comunicación saliente HTTPS"
            >
              <ResponsiveTable
                data={agents}
                keyExtractor={(a) => a.id}
                emptyTitle="Sin agentes registrados"
                emptyDescription="Haz clic en 'Instalar nuevo agente' para generar un token único y el comando listo para tu servidor."
                columns={[
                  {
                    key: 'host',
                    header: 'Servidor',
                    render: (a) => (
                      <div>
                        <p className="font-semibold text-[var(--ic-text)]">{a.hostname}</p>
                        <p className="font-mono text-[11px] text-[var(--ic-muted)]">
                          {a.ipAddress || 'IP pendiente'} · {a.agentIdentifier}
                        </p>
                      </div>
                    ),
                  },
                  {
                    key: 'plat',
                    header: 'Plataforma',
                    render: (a) => (
                      <span className="inline-flex items-center gap-1.5 text-xs font-medium uppercase text-[var(--ic-text)]">
                        {a.platform.toLowerCase().includes('win') ? (
                          <Monitor className="h-3.5 w-3.5 text-[#60A5FA]" />
                        ) : (
                          <Server className="h-3.5 w-3.5 text-[#10B981]" />
                        )}
                        {a.platform} / {a.architecture}
                      </span>
                    ),
                  },
                  {
                    key: 'ver',
                    header: 'Versión',
                    render: (a) => (
                      <code className="rounded-md border border-[var(--ic-border)] bg-[var(--ic-elevated)] px-2 py-0.5 font-mono text-xs text-[#60A5FA]">
                        {a.installedVersion}
                      </code>
                    ),
                  },
                  {
                    key: 'status',
                    header: 'Estado',
                    render: (a) => (
                      <StatusIndicator
                        label={AGENT_STATUS_LABELS[a.status]}
                        tone={a.status === 2 ? 'success' : a.status === 3 || a.status === 4 || a.status === 5 ? 'danger' : 'warning'}
                        pulse={a.status === 2 || a.status === 4}
                      />
                    ),
                  },
                  {
                    key: 'hb',
                    header: 'Último Heartbeat UTC',
                    render: (a) => (
                      <span className="font-mono text-xs text-[var(--ic-muted)]">
                        {a.lastHeartbeatAtUtc ? new Date(a.lastHeartbeatAtUtc).toISOString().replace('T', ' ').slice(0, 19) : '—'}
                      </span>
                    ),
                  },
                  {
                    key: 'act',
                    header: 'Acciones',
                    render: (a) => (
                      <div className="flex flex-wrap items-center justify-end gap-1.5">
                        {canUpdate && a.status !== 5 && (
                          <button
                            type="button"
                            onClick={() => updateAgentMut.mutate(a.id)}
                            title="Solicitar actualización"
                            aria-label={`Actualizar ${a.hostname}`}
                            className="rounded-lg border border-[var(--ic-border)] bg-[var(--ic-surface)] p-1.5 text-[var(--ic-muted)] transition hover:border-[#3B82F6] hover:text-[#60A5FA]"
                          >
                            <RefreshCw className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canRevoke && a.status !== 5 && (
                          <button
                            type="button"
                            onClick={() => setRevokingAgentId(a.id)}
                            title="Revocar credenciales"
                            aria-label={`Revocar ${a.hostname}`}
                            className="rounded-lg border border-[#F59E0B]/40 bg-[#F59E0B]/10 p-1.5 text-[#F59E0B] transition hover:bg-[#F59E0B]/20"
                          >
                            <Ban className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canRevoke && (
                          <button
                            type="button"
                            onClick={() => setDeletingAgentId(a.id)}
                            title="Desinstalar / eliminar"
                            aria-label={`Eliminar ${a.hostname}`}
                            className="rounded-lg border border-[#EF4444]/40 bg-[#EF4444]/10 p-1.5 text-[#EF4444] transition hover:bg-[#EF4444]/20"
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                        )}
                      </div>
                    ),
                  },
                ]}
              />
              {agentsQuery.data && (
                <div className="mt-4">
                  <Pagination page={agentsQuery.data.page} totalPages={agentsQuery.data.totalPages} totalCount={agentsQuery.data.totalCount} onPageChange={setPage} />
                </div>
              )}
            </DashboardCard>
          )}
        </div>
      )}

      {/* PESTAÑA 2: TOKENS DE REGISTRO */}
      {tab === 'tokens' && canInstall && (
        <div className="space-y-4">
          <AlertCard
            title="Tokens cifrados con SHA-256"
            message="Por seguridad, el secreto completo solo se muestra al emitirse (o en esta misma sesión mientras siga vigente con 'Ver comandos'). Si no lo guardaste, usa 'Renovar' para emitir uno nuevo al instante."
            severity="info"
          />

          <FilterPanel
            onReset={() => {
              setTokenSearch('');
              setTokenStateFilter('');
              void tokensQuery.refetch();
            }}
          >
            <SearchBar value={tokenSearch} onChange={setTokenSearch} placeholder="Buscar por SO o grupo..." />
            <select
              aria-label="Filtrar por estado de token"
              value={tokenStateFilter}
              onChange={(e) => setTokenStateFilter(e.target.value)}
              className="ic-select"
            >
              <option value="">Todos los estados</option>
              <option value="available">Vigentes / Disponibles</option>
              <option value="used">Usados</option>
              <option value="expired">Expirados</option>
              <option value="revoked">Revocados</option>
            </select>
          </FilterPanel>

          <DashboardCard
            title="Historial de Tokens de Registro"
            subtitle="Tokens temporales de un solo uso con renovación, consulta en sesión y eliminación"
            actions={
              <button
                type="button"
                onClick={() => {
                  setGenerated(null);
                  setWizardOpen(true);
                }}
                className="ic-btn-primary"
              >
                <Plus className="h-3.5 w-3.5" />
                Generar token
              </button>
            }
          >
            <ResponsiveTable
              data={filteredTokens}
              keyExtractor={(t) => t.id}
              emptyTitle="Sin tokens registrados"
              emptyDescription="Genera un token de instalación para desplegar agentes en Linux o Windows."
              columns={[
                {
                  key: 'plat',
                  header: 'SO Objetivo',
                  render: (t) => (
                    <span className="inline-flex items-center gap-2 font-semibold uppercase text-[var(--ic-text)]">
                      {t.targetPlatform.toLowerCase() === 'windows' ? (
                        <Monitor className="h-4 w-4 text-[#60A5FA]" />
                      ) : (
                        <Terminal className="h-4 w-4 text-[#10B981]" />
                      )}
                      {t.targetPlatform}
                    </span>
                  ),
                },
                {
                  key: 'grp',
                  header: 'Grupo / Alcance',
                  render: (t) => (
                    <div>
                      <span className="font-medium text-[var(--ic-text)]">{t.groupName || 'DEFAULT'}</span>
                      <p className="text-[11px] text-[var(--ic-muted)]">Uso único · Alcance limitado</p>
                    </div>
                  ),
                },
                {
                  key: 'state',
                  header: 'Estado',
                  render: (t) => {
                    const state = getTokenState(t);
                    if (state === 'revoked') return <StatusBadge label="Revocado" tone="danger" />;
                    if (state === 'used') return <StatusBadge label="Usado" tone="success" />;
                    if (state === 'expired') return <StatusBadge label="Expirado" tone="neutral" />;
                    return <StatusIndicator label="Disponible" tone="info" pulse />;
                  },
                },
                {
                  key: 'exp',
                  header: 'Vigencia / Expira UTC',
                  render: (t) => {
                    const state = getTokenState(t);
                    return (
                      <div>
                        <span className="font-mono text-xs text-[var(--ic-text)]">
                          {new Date(t.expiresAtUtc).toISOString().replace('T', ' ').slice(0, 19)}
                        </span>
                        <p className="mt-0.5 flex items-center gap-1 text-[11px] text-[var(--ic-muted)]">
                          <Clock className="h-3 w-3" />
                          {state === 'available' ? formatRemaining(t.expiresAtUtc) : state === 'used' ? 'Consumido' : state === 'revoked' ? 'Invalidado' : 'Vencido'}
                        </p>
                      </div>
                    );
                  },
                },
                {
                  key: 'act',
                  header: 'Acciones',
                  render: (t) => {
                    const state = getTokenState(t);
                    const cached = cachedTokens[t.id];
                    return (
                      <div className="flex flex-wrap items-center justify-end gap-1.5">
                        {state === 'available' && cached && (
                          <button
                            type="button"
                            onClick={() => openCachedTokenCommands(cached)}
                            title="Ver comando generado en esta sesión"
                            className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                          >
                            <Eye className="h-3.5 w-3.5 text-[#60A5FA]" />
                            Ver comandos
                          </button>
                        )}
                        <button
                          type="button"
                          onClick={() => renewTokenMut.mutate(t.id)}
                          disabled={renewTokenMut.isPending}
                          title="Emitir nuevo token con la misma configuración"
                          className="ic-btn-secondary min-h-[30px] px-2.5 py-1 text-xs"
                        >
                          <RefreshCw className="h-3.5 w-3.5 text-[#10B981]" />
                          Renovar
                        </button>
                        {state === 'available' && canRevoke && (
                          <button
                            type="button"
                            onClick={() => setRevokingTokenId(t.id)}
                            title="Revocar token"
                            className="inline-flex min-h-[30px] items-center gap-1 rounded-lg border border-[#F59E0B]/40 bg-[#F59E0B]/10 px-2.5 py-1 text-xs font-semibold text-[#F59E0B] hover:bg-[#F59E0B]/20"
                          >
                            <Ban className="h-3.5 w-3.5" />
                            Revocar
                          </button>
                        )}
                        {canRevoke && (
                          <button
                            type="button"
                            onClick={() => setDeletingTokenId(t.id)}
                            title="Eliminar del historial"
                            aria-label="Eliminar token"
                            className="inline-flex min-h-[30px] items-center gap-1 rounded-lg border border-[#EF4444]/40 bg-[#EF4444]/10 px-2.5 py-1 text-xs font-semibold text-[#EF4444] hover:bg-[#EF4444]/20"
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                            Eliminar
                          </button>
                        )}
                      </div>
                    );
                  },
                },
              ]}
            />
          </DashboardCard>
        </div>
      )}

      {/* Modal Asistente de Instalación */}
      <ResponsiveModal
        open={wizardOpen}
        title="Asistente de Instalación de Agente"
        subtitle="Genera un token único temporal y ejecuta el comando en tu servidor"
        onClose={() => setWizardOpen(false)}
        maxWidth="max-w-2xl"
      >
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Sistema Operativo</label>
              <select value={platform} onChange={(e) => setPlatform(e.target.value as 'linux' | 'windows')} className="ic-select w-full">
                <option value="linux">Linux (Ubuntu, Debian, Rocky, Alma, RHEL)</option>
                <option value="windows">Windows Server (2016, 2019, 2022, 2025)</option>
              </select>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Expiración del token</label>
              <select value={expiresInMinutes} onChange={(e) => setExpiresInMinutes(Number(e.target.value))} className="ic-select w-full">
                <option value={15}>15 minutos</option>
                <option value={60}>60 minutos</option>
                <option value={240}>4 horas</option>
                <option value={1440}>24 horas</option>
              </select>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Proyecto</label>
              <select value={projectId} onChange={(e) => { setProjectId(e.target.value); setEnvironmentId(''); }} className="ic-select w-full">
                <option value="">Proyecto predeterminado</option>
                {(projectsQuery.data || []).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </select>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Entorno</label>
              <select value={environmentId} onChange={(e) => setEnvironmentId(e.target.value)} className="ic-select w-full">
                <option value="">Sin entorno específico</option>
                {(envsQuery.data || []).map((e) => <option key={e.id} value={e.id}>{e.name}</option>)}
              </select>
            </div>
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Grupo de servidores</label>
              <input value={groupName} onChange={(e) => setGroupName(e.target.value)} placeholder="PRODUCCION" className="ic-input" />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">IP o URL del servidor InfraControl</label>
              <input
                value={serverUrl}
                onChange={(e) => {
                  const val = e.target.value;
                  setServerUrl(val);
                  try {
                    localStorage.setItem('icc_agent_server_url', val);
                  } catch {
                    // Ignore storage errors
                  }
                }}
                placeholder="192.168.100.14 o 100.65.129.63 o https://monitor.tudominio.com"
                className="ic-input font-mono text-xs"
              />
              {serverUrl.trim() && !/^https?:\/\//i.test(serverUrl.trim()) && (
                <p className="mt-1 font-mono text-[10px] text-[#60A5FA]">Se usará automáticamente: {effectiveServerUrl}</p>
              )}
            </div>
          </div>
          <div className="rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)]/70 p-2.5 text-[11px] text-[var(--ic-muted)] space-y-1">
            <p className="font-semibold text-[var(--ic-text)]">Puedes escribir pura IP (sin http://) o un dominio:</p>
            <p>• <strong>No escribas la IP de la VM destino.</strong> Siempre va la IP o dominio donde corre <strong>InfraControl</strong>.</p>
            <p>• <strong>VM en red local / Hyper-V:</strong> escribe la IP local de esta PC (ej. <code className="text-[#60A5FA]">192.168.100.14</code> o <code className="text-[#60A5FA]">172.18.16.1</code>).</p>
            <p>• <strong>VM en Azure / Nube:</strong> escribe la IP pública de tu servidor InfraControl (con puerto <code className="text-[#60A5FA]">80</code> reenviado en tu router si es residencial), la IP VPN NetBird (ej. <code className="text-[#60A5FA]">100.65.129.63</code>) o tu dominio/túnel.</p>
          </div>

          {isFrontendOriginMismatch ? (
            <AlertCard
              severity="warning"
              title="Estás usando la URL del Frontend en lugar del Backend API"
              message={`El sitio estático (${window.location.origin}) no entrega el binario del agente y devolvería HTML. Cambia este campo a la URL de tu backend (${apiBaseUrl}).`}
            />
          ) : /\/\/(localhost|127\.0\.0\.1)(:|\/|$)/i.test(effectiveServerUrl) ? (
            <AlertCard
              severity="warning"
              title="URL configurada con localhost"
              message="localhost solo funciona en esta misma PC. Si vas a instalar el agente en una VM externa (como Hyper-V, VirtualBox o Linux remoto), escribe aquí la IP real del servidor anfitrión (por ejemplo http://192.168.100.14) ANTES de descargar el .sh o copiar el comando."
            />
          ) : (
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/8 p-3 text-xs space-y-1.5">
              <p className="font-semibold text-amber-300">Si tu VM muestra timeout en el puerto 80 (curl: (28))</p>
              <p className="text-[11px] text-[var(--ic-muted)]">
                El Firewall de Windows bloquea las conexiones entrantes al puerto 80 desde VMs en perfiles Públicos o Default Switch. Ejecuta en <strong>PowerShell (Administrador)</strong> en tu equipo anfitrión:
              </p>
              <div className="flex items-center justify-between gap-2 rounded-lg bg-[#080D18] px-2.5 py-1.5 font-mono text-[11px] text-slate-200 border border-[var(--ic-border)]">
                <code className="overflow-x-auto">New-NetFirewallRule -DisplayName &quot;InfraControl HTTP 80&quot; -Direction Inbound -Protocol TCP -LocalPort 80 -Action Allow -Profile Any</code>
                <button
                  type="button"
                  onClick={() => void copyCommand('fw-rule', 'New-NetFirewallRule -DisplayName "InfraControl HTTP 80" -Direction Inbound -Protocol TCP -LocalPort 80 -Action Allow -Profile Any')}
                  className="shrink-0 text-[#60A5FA] hover:underline"
                >
                  {copiedKey === 'fw-rule' ? 'Copiado' : 'Copiar'}
                </button>
              </div>
            </div>
          )}

          <button
            type="button"
            onClick={() => createTokenMut.mutate()}
            disabled={createTokenMut.isPending}
            className="ic-btn-primary w-full"
          >
            {createTokenMut.isPending ? 'Generando token...' : 'Generar instalador y comandos'}
          </button>

          {generated && (() => {
            const grp = generated.groupName || 'DEFAULT';
            const fileNameSlug = grp.replace(/[^a-zA-Z0-9_-]/g, '_').toLowerCase();
            const prefilledFileName = `install-infracontrol-${fileNameSlug}.sh`;
            const prefilledHomeCmd = `sudo bash ~/${prefilledFileName}`;
            const homeLinuxCmd = `sudo bash ~/linux.sh --server ${effectiveServerUrl} --token ${generated.rawToken} --name $(hostname) --group ${grp} --interval 60`;
            const wgetHomeCmd = `wget -qO ~/linux.sh ${effectiveServerUrl}/install/linux.sh && ${homeLinuxCmd}`;
            const winPsCmd = `powershell.exe -ExecutionPolicy Bypass -File "$HOME\\Downloads\\windows.ps1" -Server "${effectiveServerUrl}" -Token "${generated.rawToken}" -Name $env:COMPUTERNAME`;
            const winMsiCmd = `msiexec.exe /i InfrastructureControlAgent.msi SERVER="${effectiveServerUrl}" TOKEN="${generated.rawToken}" /qn /norestart`;

            return (
              <div className="space-y-4 border-t border-[var(--ic-border)] pt-4">
                <AlertCard
                  title="Token generado (uso único)"
                  message={`Expira UTC: ${new Date(generated.expiresAtUtc).toISOString().replace('T', ' ').slice(0, 19)} · También disponible con 'Ver comandos' durante esta sesión.`}
                  severity="success"
                />

                {platform === 'linux' ? (
                  <div className="space-y-3.5">
                    <div className="rounded-xl border border-[#3B82F6]/30 bg-[#3B82F6]/8 p-3.5 space-y-3">
                      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
                        <div>
                          <p className="text-xs font-semibold text-[var(--ic-text)]">
                            Opción 1 (Recomendada): Descargar documento .sh y ejecutar desde Home (~)
                          </p>
                          <p className="text-[11px] text-[var(--ic-muted)]">
                            No requiere usar wget. El archivo preconfigurado ya incluye tu URL, token y grupo.
                          </p>
                        </div>
                        <div className="flex flex-wrap gap-2">
                          <button
                            type="button"
                            disabled={downloadingSh}
                            onClick={() => void downloadPrefilledLinuxScript(generated)}
                            className="ic-btn-primary min-h-[34px] px-3 py-1 text-xs"
                          >
                            <Download className="h-3.5 w-3.5" />
                            {downloadingSh ? 'Preparando...' : `Descargar ${prefilledFileName}`}
                          </button>
                          <a href={`${apiBaseUrl}/install/linux.sh`} download="linux.sh" className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs">
                            <Download className="h-3.5 w-3.5 text-[#60A5FA]" />
                            linux.sh base
                          </a>
                        </div>
                      </div>

                      <div className="space-y-1.5">
                        <div className="flex items-center justify-between text-xs font-semibold">
                          <span>Comando desde Home (~) con script preconfigurado</span>
                          <button type="button" onClick={() => void copyCommand('home-pre', prefilledHomeCmd)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                            {copiedKey === 'home-pre' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                            {copiedKey === 'home-pre' ? 'Copiado' : 'Copiar'}
                          </button>
                        </div>
                        <pre className="overflow-x-auto rounded-xl border border-[var(--ic-border)] bg-slate-950 p-3 font-mono text-xs text-emerald-300">{prefilledHomeCmd}</pre>
                      </div>

                      <div className="space-y-1.5">
                        <div className="flex items-center justify-between text-xs font-semibold">
                          <span>O si descargaste linux.sh base en ~/linux.sh</span>
                          <button type="button" onClick={() => void copyCommand('home-std', homeLinuxCmd)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                            {copiedKey === 'home-std' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                            {copiedKey === 'home-std' ? 'Copiado' : 'Copiar'}
                          </button>
                        </div>
                        <pre className="overflow-x-auto rounded-xl border border-[var(--ic-border)] bg-slate-950 p-3 font-mono text-xs text-sky-300">{homeLinuxCmd}</pre>
                      </div>
                    </div>

                    <div className="space-y-1.5">
                      <div className="flex items-center justify-between text-xs font-semibold text-[var(--ic-muted)]">
                        <span>Opción 2: Descarga directa vía wget en servidor remoto</span>
                        <button type="button" onClick={() => void copyCommand('linux', wgetHomeCmd)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                          {copiedKey === 'linux' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                          {copiedKey === 'linux' ? 'Copiado' : 'Copiar'}
                        </button>
                      </div>
                      <pre className="overflow-x-auto rounded-xl border border-[var(--ic-border)] bg-slate-950 p-3 font-mono text-xs text-slate-300">{wgetHomeCmd}</pre>
                    </div>
                  </div>
                ) : (
                  <>
                    <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-[var(--ic-border)] bg-[var(--ic-surface)] p-3">
                      <span className="text-xs text-[var(--ic-muted)]">Descarga directa del instalador oficial:</span>
                      <a href={`${apiBaseUrl}/install/windows.ps1`} download="windows.ps1" className="ic-btn-secondary min-h-[32px] px-3 py-1 text-xs">
                        <Download className="h-3.5 w-3.5 text-[#60A5FA]" />
                        Descargar windows.ps1
                      </a>
                    </div>
                    <div className="space-y-1.5">
                      <div className="flex items-center justify-between text-xs font-semibold">
                        <span>PowerShell (Windows Server 2016–2025)</span>
                        <button type="button" onClick={() => void copyCommand('winps', winPsCmd)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                          {copiedKey === 'winps' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                          {copiedKey === 'winps' ? 'Copiado' : 'Copiar'}
                        </button>
                      </div>
                      <pre className="overflow-x-auto rounded-xl border border-[var(--ic-border)] bg-slate-950 p-3.5 font-mono text-xs text-sky-300">{winPsCmd}</pre>
                    </div>
                    <div className="space-y-1.5">
                      <div className="flex items-center justify-between text-xs font-semibold">
                        <span>Instalación silenciosa MSI</span>
                        <button type="button" onClick={() => void copyCommand('msi', winMsiCmd)} className="inline-flex items-center gap-1 text-[#60A5FA] hover:underline">
                          {copiedKey === 'msi' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                          {copiedKey === 'msi' ? 'Copiado' : 'Copiar'}
                        </button>
                      </div>
                      <pre className="overflow-x-auto rounded-xl border border-[var(--ic-border)] bg-slate-950 p-3.5 font-mono text-xs text-amber-300">{winMsiCmd}</pre>
                    </div>
                  </>
                )}
              </div>
            );
          })()}
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(revokingAgentId)}
        title="Revocar agente"
        message="El agente dejará de autenticar su heartbeat y métricas inmediatamente."
        confirmLabel="Revocar credenciales"
        isPending={revokeAgentMut.isPending}
        onConfirm={() => revokingAgentId && revokeAgentMut.mutate(revokingAgentId)}
        onCancel={() => setRevokingAgentId(null)}
      />

      <ConfirmDialog
        open={Boolean(deletingAgentId)}
        title="Eliminar agente instalado"
        message="¿Confirmas eliminar este registro de agente? Tendrás que volver a registrarlo con un token nuevo si deseas monitorearlo nuevamente."
        confirmLabel="Eliminar agente"
        isPending={deleteAgentMut.isPending}
        onConfirm={() => deletingAgentId && deleteAgentMut.mutate(deletingAgentId)}
        onCancel={() => setDeletingAgentId(null)}
      />

      <ConfirmDialog
        open={Boolean(revokingTokenId)}
        title="Revocar token de registro"
        message="¿Confirmas invalidar este token temporal? Ya no podrá usarse para registrar ningún servidor."
        confirmLabel="Revocar token"
        isPending={revokeTokenMut.isPending}
        onConfirm={() => revokingTokenId && revokeTokenMut.mutate(revokingTokenId)}
        onCancel={() => setRevokingTokenId(null)}
      />

      <ConfirmDialog
        open={Boolean(deletingTokenId)}
        title="Eliminar token del historial"
        message="¿Confirmas eliminar permanentemente este token del historial de registro?"
        confirmLabel="Eliminar token"
        isPending={deleteTokenMut.isPending}
        onConfirm={() => deletingTokenId && deleteTokenMut.mutate(deletingTokenId)}
        onCancel={() => setDeletingTokenId(null)}
      />
    </div>
  );
}
