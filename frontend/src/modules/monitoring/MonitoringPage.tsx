import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  BellRing,
  Mail,
  Pencil,
  Plus,
  Power,
  RefreshCw,
  Send,
  Settings2,
  Sliders,
  Trash2,
} from 'lucide-react';
import { monitoringService } from '../../services/monitoringService';
import { useAuth } from '../../store/AuthContext';
import { useToast } from '../../store/ToastContext';
import type { AlertSeverity, MonitoringEngineStatusDto, MonitoringRuleDto } from '../../types/api';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  FilterPanel,
  LoadingSkeleton,
  PageHeader,
  Pagination,
  PasswordInput,
  ResponsiveDataGrid,
  ResponsiveModal,
  ResponsiveTable,
  SearchBar,
  SeverityBadge,
  StatusBadge,
  StatusIndicator,
  Tabs,
} from '../../components/common';

const METRIC_META: Record<string, { label: string; desc: string; unit: string }> = {
  cpu_usage: { label: 'cpu_usage', desc: 'Utilización sostenida de CPU', unit: '%' },
  ram_usage: { label: 'ram_usage', desc: 'Uso de memoria física RAM', unit: '%' },
  disk_usage: { label: 'disk_usage', desc: 'Ocupación de almacenamiento', unit: '%' },
  heartbeat_offline_minutes: { label: 'heartbeat_offline_minutes', desc: 'Minutos sin heartbeat del agente', unit: 'min' },
  ssl_expiry_days: { label: 'ssl_expiry_days', desc: 'Días restantes de certificado SSL', unit: 'días' },
  service_down: { label: 'service_down', desc: 'Servicios críticos detenidos', unit: 'srv' },
  docker_stopped: { label: 'docker_stopped', desc: 'Contenedores detenidos inesperadamente', unit: 'cont' },
  iis_down: { label: 'iis_down', desc: 'Sitios IIS no disponibles', unit: 'sitios' },
};

const OPERATOR_LABEL: Record<string, string> = {
  '>': 'Mayor que (>)',
  '>=': 'Mayor o igual (>=)',
  '<': 'Menor que (<)',
  '<=': 'Menor o igual (<=)',
  '==': 'Igual a (==)',
};

const PAGE_SIZE = 8;

export function MonitoringPage() {
  const { hasPermission } = useAuth();
  const { pushToast } = useToast();
  const canManage = hasPermission('settings.manage');
  const qc = useQueryClient();

  const [tab, setTab] = useState<'engines' | 'rules' | 'channels'>('engines');
  const [lastEvalAtUtc, setLastEvalAtUtc] = useState<string | null>(null);

  // Motores
  const [configEngine, setConfigEngine] = useState<MonitoringEngineStatusDto | null>(null);
  const [endpoint, setEndpoint] = useState('');
  const [username, setUsername] = useState('');
  const [secret, setSecret] = useState('');

  // Filtros y paginación de Reglas
  const [ruleSearch, setRuleSearch] = useState('');
  const [ruleSeverityFilter, setRuleSeverityFilter] = useState('');
  const [ruleStatusFilter, setRuleStatusFilter] = useState('');
  const [ruleMetricFilter, setRuleMetricFilter] = useState('');
  const [rulePage, setRulePage] = useState(1);

  // Modal Crear / Editar Regla
  const [ruleModalOpen, setRuleModalOpen] = useState(false);
  const [editingRule, setEditingRule] = useState<MonitoringRuleDto | null>(null);
  const [ruleName, setRuleName] = useState('');
  const [ruleGroupName, setRuleGroupName] = useState('');
  const [metricKey, setMetricKey] = useState('cpu_usage');
  const [operator, setOperator] = useState('>');
  const [thresholdValue, setThresholdValue] = useState(85);
  const [ruleSeverity, setRuleSeverity] = useState<AlertSeverity>(3);
  const [ruleEnabled, setRuleEnabled] = useState(true);
  const [ruleToDelete, setRuleToDelete] = useState<MonitoringRuleDto | null>(null);

  // Canales
  const [channelModal, setChannelModal] = useState(false);
  const [channelToDelete, setChannelToDelete] = useState<string | null>(null);
  const [channelName, setChannelName] = useState('');
  const [channelType, setChannelType] = useState<'Email' | 'Telegram'>('Email');
  const [smtpHost, setSmtpHost] = useState('');
  const [smtpPort, setSmtpPort] = useState(587);
  const [smtpUser, setSmtpUser] = useState('');
  const [smtpPass, setSmtpPass] = useState('');
  const [fromEmail, setFromEmail] = useState('');
  const [toEmail, setToEmail] = useState('');
  const [tgToken, setTgToken] = useState('');
  const [tgChatId, setTgChatId] = useState('');

  const [feedback, setFeedback] = useState<{ tone: 'success' | 'critical'; msg: string } | null>(null);

  const enginesQuery = useQuery({
    queryKey: ['monitoring', 'engines'],
    queryFn: monitoringService.getEnginesStatus,
    staleTime: 20_000,
  });
  const promConnected = Boolean(enginesQuery.data?.some((e) => e.engine === 'Prometheus' && e.connected));
  const zbxConnected = Boolean(enginesQuery.data?.some((e) => e.engine === 'Zabbix' && e.connected));

  const targetsQuery = useQuery({
    queryKey: ['monitoring', 'prom-targets'],
    queryFn: monitoringService.getPrometheusTargets,
    enabled: tab === 'engines' && promConnected,
    staleTime: 20_000,
  });
  const zabbixHostsQuery = useQuery({
    queryKey: ['monitoring', 'zbx-hosts'],
    queryFn: monitoringService.getZabbixHosts,
    enabled: tab === 'engines' && zbxConnected,
    staleTime: 20_000,
  });
  const rulesQuery = useQuery({ queryKey: ['monitoring', 'rules'], queryFn: monitoringService.getRules, staleTime: 20_000 });
  const channelsQuery = useQuery({
    queryKey: ['monitoring', 'channels'],
    queryFn: monitoringService.getNotificationChannels,
    enabled: canManage,
    staleTime: 20_000,
  });
  const historyQuery = useQuery({
    queryKey: ['monitoring', 'notif-history'],
    queryFn: monitoringService.getNotificationHistory,
    enabled: tab === 'channels',
    staleTime: 20_000,
  });

  const saveEngineMut = useMutation({
    mutationFn: () =>
      monitoringService.saveEngineConfig({
        engine: configEngine!.engine.toLowerCase(),
        endpoint,
        username: username || undefined,
        secretOrToken: secret || undefined,
      }),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['monitoring'] });
      setConfigEngine(null);
      setFeedback({ tone: res.connected ? 'success' : 'critical', msg: `${res.engine}: ${res.message}` });
      pushToast({
        title: `Motor ${res.engine}`,
        message: res.message,
        tone: res.connected ? 'success' : 'warning',
      });
    },
  });

  const evaluateMut = useMutation({
    mutationFn: monitoringService.evaluateNow,
    onSuccess: () => {
      setLastEvalAtUtc(new Date().toISOString());
      void qc.invalidateQueries({ queryKey: ['alerts'] });
      void qc.invalidateQueries({ queryKey: ['incidents'] });
      void qc.invalidateQueries({ queryKey: ['monitoring', 'engines'] });
      setFeedback({ tone: 'success', msg: 'Ciclo de evaluación 24/7 ejecutado correctamente.' });
      pushToast({ title: 'Evaluación ejecutada', message: 'Se evaluaron las reglas activas en segundo plano.', tone: 'success' });
    },
  });

  const saveRuleMut = useMutation({
    mutationFn: async () => {
      const payload = {
        name: ruleName.trim(),
        groupName: ruleGroupName.trim() || null,
        metricKey,
        operator,
        thresholdValue,
        severity: ruleSeverity,
        isEnabled: ruleEnabled,
      };
      if (editingRule) {
        return monitoringService.updateRule(editingRule.id, {
          ...editingRule,
          ...payload,
        });
      }
      return monitoringService.createRule(payload);
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'rules'] });
      setRuleModalOpen(false);
      pushToast({
        title: editingRule ? 'Regla actualizada' : 'Regla creada',
        message: `La regla "${ruleName}" se guardó en PostgreSQL.`,
        tone: 'success',
      });
      setEditingRule(null);
      setRuleName('');
      setRuleGroupName('');
    },
  });

  const toggleRuleMut = useMutation({
    mutationFn: (r: MonitoringRuleDto) =>
      monitoringService.updateRule(r.id, {
        ...r,
        isEnabled: !r.isEnabled,
      }),
    onSuccess: (updated) => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'rules'] });
      pushToast({
        title: updated.isEnabled ? 'Regla activada' : 'Regla pausada',
        message: updated.name,
        tone: 'info',
      });
    },
  });

  const deleteRuleMut = useMutation({
    mutationFn: monitoringService.deleteRule,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'rules'] });
      setRuleToDelete(null);
      pushToast({ title: 'Regla eliminada', message: 'El umbral fue eliminado correctamente.', tone: 'info' });
    },
  });

  const createChannelMut = useMutation({
    mutationFn: () =>
      monitoringService.createNotificationChannel({
        name: channelName,
        channelType,
        isEnabled: true,
        smtpHost,
        smtpPort,
        smtpUseSsl: true,
        smtpUsername: smtpUser,
        smtpPassword: smtpPass,
        fromEmail,
        toEmail,
        telegramBotToken: tgToken,
        telegramChatId: tgChatId,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'channels'] });
      setChannelModal(false);
      setChannelName('');
      pushToast({ title: 'Canal cifrado guardado', message: 'Credenciales almacenadas con AES-256-GCM.', tone: 'success' });
    },
  });

  const deleteChannelMut = useMutation({
    mutationFn: monitoringService.deleteNotificationChannel,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'channels'] });
      setChannelToDelete(null);
      pushToast({ title: 'Canal eliminado', tone: 'info' });
    },
  });

  const testChannelMut = useMutation({
    mutationFn: (id: string) => monitoringService.testNotificationChannel(id),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['monitoring', 'notif-history'] });
      setFeedback({ tone: res.succeeded ? 'success' : 'critical', msg: res.message });
      pushToast({
        title: res.succeeded ? 'Prueba enviada' : 'Fallo en envío',
        message: res.message,
        tone: res.succeeded ? 'success' : 'critical',
      });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      void qc.invalidateQueries({ queryKey: ['monitoring', 'notif-history'] });
      const msg = e.response?.data?.message || 'Falló la prueba del canal.';
      setFeedback({ tone: 'critical', msg });
      pushToast({ title: 'Error de notificación', message: msg, tone: 'critical' });
    },
  });

  const openEngineModal = (eng: MonitoringEngineStatusDto) => {
    setConfigEngine(eng);
    setEndpoint(eng.endpoint);
    setUsername('');
    setSecret('');
  };

  const openCreateRuleModal = () => {
    setEditingRule(null);
    setRuleName('');
    setRuleGroupName('');
    setMetricKey('cpu_usage');
    setOperator('>');
    setThresholdValue(85);
    setRuleSeverity(3);
    setRuleEnabled(true);
    setRuleModalOpen(true);
  };

  const openEditRuleModal = (r: MonitoringRuleDto) => {
    setEditingRule(r);
    setRuleName(r.name);
    setRuleGroupName(r.groupName || '');
    setMetricKey(r.metricKey);
    setOperator(r.operator);
    setThresholdValue(r.thresholdValue);
    setRuleSeverity(r.severity);
    setRuleEnabled(r.isEnabled);
    setRuleModalOpen(true);
  };

  const filteredRules = useMemo(() => {
    const q = ruleSearch.trim().toLowerCase();
    return (rulesQuery.data || []).filter((r) => {
      if (q && !r.name.toLowerCase().includes(q) && !r.metricKey.toLowerCase().includes(q) && !(r.groupName || '').toLowerCase().includes(q)) {
        return false;
      }
      if (ruleSeverityFilter !== '' && r.severity !== Number(ruleSeverityFilter)) return false;
      if (ruleStatusFilter === 'active' && !r.isEnabled) return false;
      if (ruleStatusFilter === 'paused' && r.isEnabled) return false;
      if (ruleMetricFilter && r.metricKey !== ruleMetricFilter) return false;
      return true;
    });
  }, [rulesQuery.data, ruleSearch, ruleSeverityFilter, ruleStatusFilter, ruleMetricFilter]);

  const totalRulePages = Math.max(1, Math.ceil(filteredRules.length / PAGE_SIZE));
  const safeRulePage = Math.min(rulePage, totalRulePages);
  const pagedRules = filteredRules.slice((safeRulePage - 1) * PAGE_SIZE, safeRulePage * PAGE_SIZE);

  const engineLastCheck = lastEvalAtUtc || enginesQuery.data?.[0]?.checkedAtUtc || null;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Monitoreo 24/7 y Reglas"
        description="Motores Zabbix, Prometheus y Grafana OSS, reglas de umbral evaluadas en background y canales cifrados Email/Telegram."
        actions={
          canManage && (
            <button
              type="button"
              onClick={() => evaluateMut.mutate()}
              disabled={evaluateMut.isPending}
              className="ic-btn-primary"
            >
              <RefreshCw className={`h-4 w-4 ${evaluateMut.isPending ? 'animate-spin' : ''}`} />
              Evaluar reglas ahora
            </button>
          )
        }
      />

      {feedback && <AlertCard title="Resultado de operación" message={feedback.msg} severity={feedback.tone} />}

      <Tabs
        activeKey={tab}
        onChange={setTab}
        items={[
          { key: 'engines', label: 'Motores', icon: <Activity className="h-4 w-4" />, badge: enginesQuery.data?.length || 0 },
          { key: 'rules', label: 'Umbrales y reglas', icon: <Sliders className="h-4 w-4" />, badge: rulesQuery.data?.length || 0 },
          { key: 'channels', label: 'Notificaciones', icon: <BellRing className="h-4 w-4" />, badge: channelsQuery.data?.length || 0 },
        ]}
      />

      {/* PESTAÑA 1: MOTORES */}
      {tab === 'engines' && (
        enginesQuery.isLoading ? (
          <LoadingSkeleton rows={2} />
        ) : (
        <div className="space-y-5">
          <ResponsiveDataGrid
            items={enginesQuery.data || []}
            keyExtractor={(e) => e.engine}
            renderItem={(eng) => (
              <DashboardCard
                title={eng.engine}
                subtitle={eng.endpoint || 'Sin endpoint configurado'}
                actions={
                  <StatusIndicator
                    label={eng.connected ? 'Conectado' : 'Desconectado'}
                    tone={eng.connected ? 'success' : 'danger'}
                    pulse={eng.connected}
                  />
                }
              >
                <p className="text-xs leading-relaxed text-[var(--ic-muted)]">{eng.message}</p>
                <div className="mt-4 flex items-center justify-between border-t border-[var(--ic-border)]/60 pt-3 text-xs">
                  <span className="text-[var(--ic-muted)]">
                    Objetos detectados: <strong className="tabular-nums text-[var(--ic-text)]">{eng.discoveredTargetsOrHosts}</strong>
                  </span>
                  {canManage && (
                    <button type="button" onClick={() => openEngineModal(eng)} className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs">
                      <Settings2 className="h-3.5 w-3.5" />
                      Configurar
                    </button>
                  )}
                </div>
              </DashboardCard>
            )}
          />

          <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
            <DashboardCard title="Targets en Prometheus" subtitle="Endpoints scrapeados en tiempo real">
              <ResponsiveTable
                data={targetsQuery.data || []}
                keyExtractor={(t) => `${t.job}-${t.instance}`}
                emptyTitle="Sin targets de Prometheus"
                emptyDescription="Levanta el perfil '--profile monitoring' o configura la URL de Prometheus."
                columns={[
                  { key: 'job', header: 'Job', render: (t) => <span className="font-semibold">{t.job}</span> },
                  { key: 'instance', header: 'Instancia', render: (t) => <code className="font-mono text-xs">{t.instance}</code> },
                  { key: 'health', header: 'Salud', render: (t) => <StatusBadge label={t.health} tone={t.health === 'up' ? 'success' : 'danger'} /> },
                ]}
              />
            </DashboardCard>

            <DashboardCard title="Hosts en Zabbix" subtitle="Hosts consultados mediante Zabbix JSON-RPC">
              <ResponsiveTable
                data={zabbixHostsQuery.data || []}
                keyExtractor={(h) => h.hostId}
                emptyTitle="Sin hosts de Zabbix"
                emptyDescription="Configura el endpoint y credenciales/token de Zabbix Server para sincronizar hosts."
                columns={[
                  { key: 'name', header: 'Host', render: (h) => <span className="font-semibold">{h.name}</span> },
                  { key: 'status', header: 'Estado', render: (h) => <StatusBadge label={h.status} tone={h.status === 'Monitored' ? 'success' : 'neutral'} /> },
                  { key: 'avail', header: 'Disponible', render: (h) => h.available === '1' ? 'Sí' : 'Pendiente' },
                ]}
              />
            </DashboardCard>
          </div>
        </div>
        )
      )}

      {/* PESTAÑA 2: UMBRALES Y REGLAS */}
      {tab === 'rules' && (
        <div className="space-y-4">
          <FilterPanel
            onReset={() => {
              setRuleSearch('');
              setRuleSeverityFilter('');
              setRuleStatusFilter('');
              setRuleMetricFilter('');
              setRulePage(1);
            }}
          >
            <SearchBar
              value={ruleSearch}
              onChange={(v) => {
                setRuleSearch(v);
                setRulePage(1);
              }}
              placeholder="Buscar regla, métrica o grupo..."
            />

            <select
              aria-label="Filtrar por métrica"
              value={ruleMetricFilter}
              onChange={(e) => {
                setRuleMetricFilter(e.target.value);
                setRulePage(1);
              }}
              className="ic-select"
            >
              <option value="">Todas las métricas</option>
              {Object.values(METRIC_META).map((m) => (
                <option key={m.label} value={m.label}>{m.label}</option>
              ))}
            </select>

            <select
              aria-label="Filtrar por severidad"
              value={ruleSeverityFilter}
              onChange={(e) => {
                setRuleSeverityFilter(e.target.value);
                setRulePage(1);
              }}
              className="ic-select"
            >
              <option value="">Todas las severidades</option>
              <option value="4">Crítica</option>
              <option value="3">Alta</option>
              <option value="2">Media</option>
              <option value="1">Baja</option>
              <option value="0">Informativa</option>
            </select>

            <select
              aria-label="Filtrar por estado"
              value={ruleStatusFilter}
              onChange={(e) => {
                setRuleStatusFilter(e.target.value);
                setRulePage(1);
              }}
              className="ic-select"
            >
              <option value="">Todos los estados</option>
              <option value="active">Activas</option>
              <option value="paused">Pausadas</option>
            </select>
          </FilterPanel>

          <DashboardCard
            title="Reglas de Umbral 24/7"
            subtitle="Evaluación continua en segundo plano por el watchdog de monitoreo"
            actions={
              canManage && (
                <button type="button" onClick={openCreateRuleModal} className="ic-btn-primary">
                  <Plus className="h-4 w-4" />
                  Crear regla
                </button>
              )
            }
          >
            <ResponsiveTable
              data={pagedRules}
              keyExtractor={(r) => r.id}
              emptyTitle="Sin reglas que coincidan"
              emptyDescription="Ajusta los filtros o crea una nueva regla de umbral para monitoreo 24/7."
              columns={[
                {
                  key: 'name',
                  header: 'Nombre',
                  render: (r) => (
                    <div className="min-w-0">
                      <p className="font-semibold text-[var(--ic-text)]">{r.name}</p>
                      <p className="text-[11px] text-[var(--ic-muted)]">
                        Alcance: {r.groupName ? `Grupo ${r.groupName}` : 'Toda la organización'}
                      </p>
                    </div>
                  ),
                },
                {
                  key: 'desc',
                  header: 'Descripción',
                  render: (r) => (
                    <span className="text-xs text-[var(--ic-muted)]">
                      {METRIC_META[r.metricKey]?.desc || `Monitoreo de ${r.metricKey}`}
                    </span>
                  ),
                },
                {
                  key: 'metric',
                  header: 'Métrica',
                  render: (r) => (
                    <code className="rounded-md border border-[var(--ic-border)] bg-[var(--ic-surface)] px-2 py-0.5 font-mono text-xs text-[#60A5FA]">
                      {r.metricKey}
                    </code>
                  ),
                },
                {
                  key: 'cond',
                  header: 'Condición',
                  render: (r) => <span className="text-xs">{OPERATOR_LABEL[r.operator] || r.operator}</span>,
                },
                {
                  key: 'threshold',
                  header: 'Umbral',
                  render: (r) => (
                    <span className="font-mono text-xs font-semibold tabular-nums text-[var(--ic-text)]">
                      {r.thresholdValue} {METRIC_META[r.metricKey]?.unit || ''}
                    </span>
                  ),
                },
                {
                  key: 'sev',
                  header: 'Severidad',
                  render: (r) => <SeverityBadge severity={r.severity} />,
                },
                {
                  key: 'enabled',
                  header: 'Estado',
                  render: (r) => (
                    <StatusIndicator
                      label={r.isEnabled ? 'Activa' : 'Pausada'}
                      tone={r.isEnabled ? 'success' : 'neutral'}
                      pulse={r.isEnabled}
                    />
                  ),
                },
                {
                  key: 'eval',
                  header: 'Última evaluación',
                  render: (r) => (
                    <span className="font-mono text-[11px] text-[var(--ic-muted)]">
                      {!r.isEnabled
                        ? 'Pausada'
                        : engineLastCheck
                          ? new Date(engineLastCheck).toISOString().replace('T', ' ').slice(0, 19)
                          : 'Ciclo 60s activo'}
                    </span>
                  ),
                },
                {
                  key: 'actions',
                  header: 'Acciones',
                  render: (r) =>
                    canManage ? (
                      <div className="flex items-center justify-end gap-1.5">
                        <button
                          type="button"
                          onClick={() => toggleRuleMut.mutate(r)}
                          title={r.isEnabled ? 'Desactivar regla' : 'Activar regla'}
                          aria-label={r.isEnabled ? `Desactivar ${r.name}` : `Activar ${r.name}`}
                          className="rounded-lg border border-[var(--ic-border)] p-1.5 text-[var(--ic-muted)] transition hover:border-[#3B82F6] hover:text-[var(--ic-text)]"
                        >
                          <Power className={`h-3.5 w-3.5 ${r.isEnabled ? 'text-[#10B981]' : ''}`} />
                        </button>
                        <button
                          type="button"
                          onClick={() => openEditRuleModal(r)}
                          title="Editar regla"
                          aria-label={`Editar ${r.name}`}
                          className="rounded-lg border border-[var(--ic-border)] p-1.5 text-[var(--ic-muted)] transition hover:border-[#3B82F6] hover:text-[#60A5FA]"
                        >
                          <Pencil className="h-3.5 w-3.5" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setRuleToDelete(r)}
                          title="Eliminar regla"
                          aria-label={`Eliminar ${r.name}`}
                          className="rounded-lg border border-[var(--ic-border)] p-1.5 text-[var(--ic-muted)] transition hover:border-[#EF4444] hover:text-[#EF4444]"
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                        </button>
                      </div>
                    ) : (
                      <span className="text-xs text-[var(--ic-muted)]">Solo lectura</span>
                    ),
                },
              ]}
            />

            <div className="mt-4">
              <Pagination
                page={safeRulePage}
                totalPages={totalRulePages}
                totalCount={filteredRules.length}
                onPageChange={setRulePage}
              />
            </div>
          </DashboardCard>
        </div>
      )}

      {/* PESTAÑA 3: NOTIFICACIONES */}
      {tab === 'channels' && (
        <div className="space-y-5">
          {canManage && (
            <DashboardCard
              title="Canales de Notificación"
              subtitle="Credenciales SMTP y Telegram cifradas en PostgreSQL con AES-256-GCM"
              actions={
                <button type="button" onClick={() => setChannelModal(true)} className="ic-btn-primary">
                  <Plus className="h-4 w-4" />
                  Agregar canal
                </button>
              }
            >
              <ResponsiveTable
                data={channelsQuery.data || []}
                keyExtractor={(c) => c.id}
                emptyTitle="Sin canales configurados"
                emptyDescription="Agrega un servidor SMTP o un Bot de Telegram para recibir alertas críticas."
                columns={[
                  { key: 'name', header: 'Nombre', render: (c) => <span className="font-semibold">{c.name}</span> },
                  { key: 'type', header: 'Tipo', render: (c) => <StatusBadge label={c.channelType} tone="info" /> },
                  { key: 'cfg', header: 'Seguridad', render: (c) => <span className="text-xs text-[var(--ic-muted)]">{c.maskedConfig}</span> },
                  {
                    key: 'act',
                    header: 'Acciones',
                    render: (c) => (
                      <div className="flex items-center gap-2">
                        <button
                          type="button"
                          onClick={() => testChannelMut.mutate(c.id)}
                          disabled={testChannelMut.isPending}
                          className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs"
                        >
                          <Send className="h-3.5 w-3.5" />
                          Probar
                        </button>
                        <button
                          type="button"
                          onClick={() => setChannelToDelete(c.id)}
                          aria-label={`Eliminar canal ${c.name}`}
                          className="rounded-lg border border-[var(--ic-border)] p-1.5 text-[var(--ic-muted)] hover:border-[#EF4444] hover:text-[#EF4444]"
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                        </button>
                      </div>
                    ),
                  },
                ]}
              />
            </DashboardCard>
          )}

          <DashboardCard
            title="Historial de Notificaciones"
            subtitle="Registro real de envíos ejecutados y fallos registrados"
            actions={<Mail className="h-4 w-4 text-[#60A5FA]" />}
          >
            <ResponsiveTable
              data={historyQuery.data || []}
              keyExtractor={(h) => h.id}
              emptyTitle="Sin envíos registrados"
              columns={[
                { key: 'date', header: 'Fecha UTC', render: (h) => <span className="font-mono text-xs">{new Date(h.sentAtUtc).toISOString().replace('T', ' ').slice(0, 19)}</span> },
                { key: 'ch', header: 'Canal', render: (h) => h.channelName },
                { key: 'rec', header: 'Destinatario', render: (h) => h.recipient },
                { key: 'ok', header: 'Estado', render: (h) => <StatusBadge label={h.succeeded ? 'Enviado' : 'Fallido'} tone={h.succeeded ? 'success' : 'danger'} /> },
                { key: 'err', header: 'Detalle', render: (h) => <span className="text-xs text-[var(--ic-muted)]">{h.errorMessage || h.subject}</span> },
              ]}
            />
          </DashboardCard>
        </div>
      )}

      {/* Modal Motor */}
      <ResponsiveModal
        open={Boolean(configEngine)}
        title={`Configurar ${configEngine?.engine || ''}`}
        subtitle="Conecta tu instancia real para recolectar métricas y hosts"
        onClose={() => setConfigEngine(null)}
        maxWidth="max-w-md"
      >
        <div className="space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Endpoint URL</label>
            <input
              value={endpoint}
              onChange={(e) => setEndpoint(e.target.value)}
              placeholder="http://prometheus:9090"
              className="ic-input"
            />
          </div>
          {configEngine?.engine === 'Zabbix' && (
            <>
              <div>
                <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">
                  Usuario Zabbix (vacío si usas API Token)
                </label>
                <input value={username} onChange={(e) => setUsername(e.target.value)} className="ic-input" />
              </div>
              <div>
                <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Contraseña o API Token</label>
                <PasswordInput value={secret} onChange={(e) => setSecret(e.target.value)} />
              </div>
            </>
          )}
          <button
            type="button"
            onClick={() => saveEngineMut.mutate()}
            disabled={saveEngineMut.isPending}
            className="ic-btn-primary w-full"
          >
            {saveEngineMut.isPending ? 'Probando conexión...' : 'Guardar y probar conexión'}
          </button>
        </div>
      </ResponsiveModal>

      {/* Modal Crear / Editar Regla */}
      <ResponsiveModal
        open={ruleModalOpen}
        title={editingRule ? 'Editar regla de monitoreo' : 'Nueva regla de monitoreo'}
        subtitle="Define umbrales reales evaluados automáticamente cada 60 segundos"
        onClose={() => setRuleModalOpen(false)}
        maxWidth="max-w-lg"
      >
        <div className="space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Nombre de la regla</label>
            <input
              value={ruleName}
              onChange={(e) => setRuleName(e.target.value)}
              placeholder="Ej. CPU crítica en servidores Linux"
              className="ic-input"
            />
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Grupo objetivo (opcional)</label>
            <input
              value={ruleGroupName}
              onChange={(e) => setRuleGroupName(e.target.value)}
              placeholder="Ej. PRODUCCION (vacío = toda la organización)"
              className="ic-input"
            />
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
            <div className="sm:col-span-2">
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Métrica</label>
              <select value={metricKey} onChange={(e) => setMetricKey(e.target.value)} className="ic-select w-full">
                {Object.values(METRIC_META).map((m) => (
                  <option key={m.label} value={m.label}>
                    {m.label} ({m.unit})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Umbral</label>
              <input
                type="number"
                value={thresholdValue}
                onChange={(e) => setThresholdValue(Number(e.target.value))}
                className="ic-input"
              />
            </div>
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Condición</label>
              <select value={operator} onChange={(e) => setOperator(e.target.value)} className="ic-select w-full">
                <option value=">">&gt; Mayor que</option>
                <option value=">=">&gt;= Mayor o igual</option>
                <option value="<">&lt; Menor que</option>
                <option value="==">== Igual a</option>
              </select>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-medium text-[var(--ic-muted)]">Severidad</label>
              <select
                value={ruleSeverity}
                onChange={(e) => setRuleSeverity(Number(e.target.value) as AlertSeverity)}
                className="ic-select w-full"
              >
                <option value={4}>Crítica</option>
                <option value={3}>Alta</option>
                <option value={2}>Media</option>
                <option value={1}>Baja</option>
                <option value={0}>Informativa</option>
              </select>
            </div>
          </div>

          <label className="flex items-center gap-2.5 text-xs font-medium text-[var(--ic-text)]">
            <input
              type="checkbox"
              checked={ruleEnabled}
              onChange={(e) => setRuleEnabled(e.target.checked)}
              className="h-4 w-4 rounded border-[var(--ic-border)] accent-[#3B82F6]"
            />
            Regla activa inmediatamente después de guardar
          </label>

          <div className="flex justify-end gap-2 pt-2">
            <button type="button" onClick={() => setRuleModalOpen(false)} className="ic-btn-secondary">
              Cancelar
            </button>
            <button
              type="button"
              onClick={() => saveRuleMut.mutate()}
              disabled={!ruleName.trim() || saveRuleMut.isPending}
              className="ic-btn-primary"
            >
              {saveRuleMut.isPending ? 'Guardando...' : editingRule ? 'Actualizar regla' : 'Crear regla'}
            </button>
          </div>
        </div>
      </ResponsiveModal>

      {/* Confirmación de eliminación de regla */}
      <ConfirmDialog
        open={Boolean(ruleToDelete)}
        title="Eliminar regla de monitoreo"
        message={`¿Confirmas eliminar la regla "${ruleToDelete?.name || ''}"? Esta acción detendrá las alertas automáticas asociadas a este umbral.`}
        confirmLabel="Eliminar regla"
        tone="danger"
        isPending={deleteRuleMut.isPending}
        onConfirm={() => ruleToDelete && deleteRuleMut.mutate(ruleToDelete.id)}
        onCancel={() => setRuleToDelete(null)}
      />

      {/* Confirmación de eliminación de canal */}
      <ConfirmDialog
        open={Boolean(channelToDelete)}
        title="Eliminar canal de notificación"
        message="¿Confirmas eliminar este canal cifrado? Dejarán de enviarse alertas hacia ese destino."
        confirmLabel="Eliminar canal"
        tone="danger"
        isPending={deleteChannelMut.isPending}
        onConfirm={() => channelToDelete && deleteChannelMut.mutate(channelToDelete)}
        onCancel={() => setChannelToDelete(null)}
      />

      {/* Modal Canal */}
      <ResponsiveModal
        open={channelModal}
        title="Agregar canal de notificación"
        subtitle="Las contraseñas y tokens se cifran en backend con AES-256-GCM"
        onClose={() => setChannelModal(false)}
        maxWidth="max-w-md"
      >
        <div className="space-y-3">
          <input
            value={channelName}
            onChange={(e) => setChannelName(e.target.value)}
            placeholder="Nombre del canal"
            className="ic-input"
          />
          <select
            value={channelType}
            onChange={(e) => setChannelType(e.target.value as 'Email' | 'Telegram')}
            className="ic-select w-full"
          >
            <option value="Email">Correo electrónico (SMTP)</option>
            <option value="Telegram">Telegram Bot</option>
          </select>
          {channelType === 'Email' ? (
            <>
              <div className="grid grid-cols-3 gap-2">
                <input
                  value={smtpHost}
                  onChange={(e) => setSmtpHost(e.target.value)}
                  placeholder="smtp.gmail.com"
                  className="ic-input col-span-2"
                />
                <input
                  type="number"
                  value={smtpPort}
                  onChange={(e) => setSmtpPort(Number(e.target.value))}
                  className="ic-input"
                />
              </div>
              <input value={smtpUser} onChange={(e) => setSmtpUser(e.target.value)} placeholder="Usuario SMTP" className="ic-input" />
              <PasswordInput value={smtpPass} onChange={(e) => setSmtpPass(e.target.value)} placeholder="Contraseña / App Password" />
              <input value={fromEmail} onChange={(e) => setFromEmail(e.target.value)} placeholder="Remitente (alertas@dominio.com)" className="ic-input" />
              <input value={toEmail} onChange={(e) => setToEmail(e.target.value)} placeholder="Destinatario (noc@dominio.com)" className="ic-input" />
            </>
          ) : (
            <>
              <PasswordInput value={tgToken} onChange={(e) => setTgToken(e.target.value)} placeholder="Bot Token (123456:ABC...)" />
              <input value={tgChatId} onChange={(e) => setTgChatId(e.target.value)} placeholder="Chat ID (-100...)" className="ic-input" />
            </>
          )}
          <button
            type="button"
            onClick={() => createChannelMut.mutate()}
            disabled={!channelName.trim() || createChannelMut.isPending}
            className="ic-btn-primary w-full"
          >
            Guardar canal cifrado
          </button>
        </div>
      </ResponsiveModal>
    </div>
  );
}
