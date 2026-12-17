import { apiClient } from './apiClient';
import type {
  AlertDto,
  AlertSeverity,
  AlertStatus,
  DashboardChartsDto,
  DashboardSummaryDto,
  IncidentDto,
  MonitoringEngineStatusDto,
  MonitoringRuleDto,
  NotificationChannelDto,
  NotificationHistoryDto,
  PagedResult,
  PrometheusTargetDto,
  ZabbixHostSummaryDto,
} from '../types/api';

export const monitoringService = {
  getDashboardSummary: async (filters?: {
    projectId?: string;
    environmentId?: string;
    provider?: string;
    group?: string;
  }) => {
    const { data } = await apiClient.get<DashboardSummaryDto>('/api/v1/monitoring/dashboard/summary', {
      params: filters,
    });
    return data;
  },

  getDashboardCharts: async (hours = 24) => {
    const { data } = await apiClient.get<DashboardChartsDto>('/api/v1/monitoring/dashboard/charts', {
      params: { hours },
    });
    return data;
  },

  getEnginesStatus: async () => {
    const { data } = await apiClient.get<MonitoringEngineStatusDto[]>('/api/v1/monitoring/engines');
    return data;
  },

  saveEngineConfig: async (payload: {
    engine: string;
    endpoint: string;
    username?: string;
    secretOrToken?: string;
  }) => {
    const { data } = await apiClient.post<MonitoringEngineStatusDto>('/api/v1/monitoring/engines', payload);
    return data;
  },

  getPrometheusTargets: async () => {
    const { data } = await apiClient.get<PrometheusTargetDto[]>('/api/v1/monitoring/prometheus/targets');
    return data;
  },

  getZabbixHosts: async () => {
    const { data } = await apiClient.get<ZabbixHostSummaryDto[]>('/api/v1/monitoring/zabbix/hosts');
    return data;
  },

  evaluateNow: async () => {
    await apiClient.post('/api/v1/monitoring/evaluate-now');
  },

  getRules: async () => {
    const { data } = await apiClient.get<MonitoringRuleDto[]>('/api/v1/monitoring/rules');
    return data;
  },

  createRule: async (payload: Omit<MonitoringRuleDto, 'id'>) => {
    const { data } = await apiClient.post<MonitoringRuleDto>('/api/v1/monitoring/rules', payload);
    return data;
  },

  updateRule: async (id: string, payload: Omit<MonitoringRuleDto, 'id'>) => {
    const { data } = await apiClient.put<MonitoringRuleDto>(`/api/v1/monitoring/rules/${id}`, payload);
    return data;
  },

  deleteRule: async (id: string) => {
    await apiClient.delete(`/api/v1/monitoring/rules/${id}`);
  },

  getAlerts: async (params: {
    search?: string;
    severity?: AlertSeverity;
    status?: AlertStatus;
    page?: number;
    pageSize?: number;
  }) => {
    const { data } = await apiClient.get<PagedResult<AlertDto>>('/api/v1/alerts', { params });
    return data;
  },

  acknowledgeAlert: async (id: string) => {
    const { data } = await apiClient.post<AlertDto>(`/api/v1/alerts/${id}/acknowledge`);
    return data;
  },

  resolveAlert: async (id: string) => {
    const { data } = await apiClient.post<AlertDto>(`/api/v1/alerts/${id}/resolve`);
    return data;
  },

  getIncidents: async (params: {
    status?: string;
    severity?: AlertSeverity;
    page?: number;
    pageSize?: number;
  }) => {
    const { data } = await apiClient.get<PagedResult<IncidentDto>>('/api/v1/incidents', { params });
    return data;
  },

  updateIncident: async (
    id: string,
    payload: { status: string; assignedToUserId?: string | null; resolutionNotes?: string | null },
  ) => {
    const { data } = await apiClient.put<IncidentDto>(`/api/v1/incidents/${id}`, payload);
    return data;
  },

  getNotificationChannels: async () => {
    const { data } = await apiClient.get<NotificationChannelDto[]>('/api/v1/notifications/channels');
    return data;
  },

  createNotificationChannel: async (payload: {
    name: string;
    channelType: 'Email' | 'Telegram';
    isEnabled: boolean;
    smtpHost?: string;
    smtpPort?: number;
    smtpUseSsl?: boolean;
    smtpUsername?: string;
    smtpPassword?: string;
    fromEmail?: string;
    toEmail?: string;
    telegramBotToken?: string;
    telegramChatId?: string;
  }) => {
    const { data } = await apiClient.post<NotificationChannelDto>('/api/v1/notifications/channels', payload);
    return data;
  },

  testNotificationChannel: async (id: string, recipient?: string) => {
    const { data } = await apiClient.post<{ succeeded: boolean; message: string }>(
      `/api/v1/notifications/channels/${id}/test`,
      recipient ? { recipient } : {},
    );
    return data;
  },

  deleteNotificationChannel: async (id: string) => {
    await apiClient.delete(`/api/v1/notifications/channels/${id}`);
  },

  deleteAlert: async (id: string) => {
    await apiClient.delete(`/api/v1/alerts/${id}`);
  },

  clearResolvedAlerts: async () => {
    const { data } = await apiClient.delete<{ deletedCount: number }>('/api/v1/alerts/resolved');
    return data;
  },

  deleteIncident: async (id: string) => {
    await apiClient.delete(`/api/v1/incidents/${id}`);
  },

  clearResolvedIncidents: async () => {
    const { data } = await apiClient.delete<{ deletedCount: number }>('/api/v1/incidents/resolved');
    return data;
  },

  getNotificationHistory: async () => {
    const { data } = await apiClient.get<NotificationHistoryDto[]>('/api/v1/notifications/history');
    return data;
  },
};
