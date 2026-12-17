import { apiClient } from './apiClient';
import type {
  AgentInstallationDto,
  AgentStatus,
  AgentTokenCreatedDto,
  AgentTokenDto,
  HostDetailDto,
  HostListItemDto,
  HostStatus,
  PagedResult,
} from '../types/api';

export const agentsService = {
  getAgents: async (params: { search?: string; status?: AgentStatus; page?: number; pageSize?: number }) => {
    const { data } = await apiClient.get<PagedResult<AgentInstallationDto>>('/api/v1/agents', { params });
    return data;
  },

  getTokens: async () => {
    const { data } = await apiClient.get<AgentTokenDto[]>('/api/v1/agents/tokens');
    return data;
  },

  createToken: async (payload: {
    projectId?: string | null;
    environmentId?: string | null;
    groupName?: string | null;
    targetPlatform: 'linux' | 'windows';
    expiresInMinutes: number;
  }) => {
    const { data } = await apiClient.post<AgentTokenCreatedDto>('/api/v1/agents/tokens', payload);
    return data;
  },

  revokeToken: async (id: string) => {
    await apiClient.delete(`/api/v1/agents/tokens/${id}`);
  },

  renewToken: async (id: string) => {
    const { data } = await apiClient.post<AgentTokenCreatedDto>(`/api/v1/agents/tokens/${id}/renew`);
    return data;
  },

  deleteToken: async (id: string) => {
    await apiClient.delete(`/api/v1/agents/tokens/${id}/purge`);
  },

  revokeAgent: async (id: string) => {
    await apiClient.post(`/api/v1/agents/${id}/revoke`);
  },

  requestUpdate: async (id: string) => {
    await apiClient.post(`/api/v1/agents/${id}/update`);
  },

  deleteAgent: async (id: string) => {
    await apiClient.delete(`/api/v1/agents/${id}`);
  },

  getHosts: async (params: { search?: string; osFamily?: string; status?: HostStatus; page?: number; pageSize?: number }) => {
    const { data } = await apiClient.get<PagedResult<HostListItemDto>>('/api/v1/hosts', { params });
    return data;
  },

  getHostDetail: async (id: string) => {
    const { data } = await apiClient.get<HostDetailDto>(`/api/v1/hosts/${id}`);
    return data;
  },

  setHostEnabled: async (id: string, enabled: boolean) => {
    const { data } = await apiClient.patch<{ id: string; status: HostStatus; enabled: boolean }>(`/api/v1/hosts/${id}/status`, { enabled });
    return data;
  },

  deleteHost: async (id: string) => {
    await apiClient.delete(`/api/v1/hosts/${id}`);
  },
};
