import { apiClient } from './apiClient';
import type {
  HyperVConnectionCreatedDto,
  ProviderConnectionDto,
  VirtualizationOperationDto,
  VirtualMachineListItemDto,
  VirtualNetworkItemDto,
  VirtualStorageItemDto,
} from '../types/api';

export const virtualizationService = {
  getConnections: async () => {
    const { data } = await apiClient.get<ProviderConnectionDto[]>('/api/v1/virtualization/connections');
    return data;
  },

  createAzureConnection: async (payload: {
    name: string;
    tenantId: string;
    clientId: string;
    clientSecret: string;
    subscriptionId: string;
    regionOrLabel?: string;
  }) => {
    const { data } = await apiClient.post<ProviderConnectionDto>('/api/v1/virtualization/connections/azure', payload);
    return data;
  },

  createAwsConnection: async (payload: {
    name: string;
    accessKeyId: string;
    secretAccessKey: string;
    region: string;
    customEndpoint?: string;
  }) => {
    const { data } = await apiClient.post<ProviderConnectionDto>('/api/v1/virtualization/connections/aws', payload);
    return data;
  },

  createHyperVConnection: async (payload: { name: string; datacenterOrLocation?: string }) => {
    const { data } = await apiClient.post<HyperVConnectionCreatedDto>('/api/v1/virtualization/connections/hyperv', payload);
    return data;
  },

  createVMwareConnection: async (payload: {
    name: string;
    endpoint: string;
    username: string;
    password: string;
    ignoreTlsErrors?: boolean;
    datacenterOrLabel?: string;
  }) => {
    const { data } = await apiClient.post<ProviderConnectionDto>('/api/v1/virtualization/connections/vmware', payload);
    return data;
  },

  createProxmoxConnection: async (payload: {
    name: string;
    endpoint: string;
    apiTokenId?: string;
    apiTokenSecret?: string;
    username?: string;
    password?: string;
    ignoreTlsErrors?: boolean;
    datacenterOrLabel?: string;
  }) => {
    const { data } = await apiClient.post<ProviderConnectionDto>('/api/v1/virtualization/connections/proxmox', payload);
    return data;
  },

  createKvmConnection: async (payload: { name: string; datacenterOrLocation?: string }) => {
    const { data } = await apiClient.post<HyperVConnectionCreatedDto>('/api/v1/virtualization/connections/kvm', payload);
    return data;
  },

  testConnection: async (id: string) => {
    const { data } = await apiClient.post<{ success: boolean; message: string }>(`/api/v1/virtualization/connections/${id}/test`);
    return data;
  },

  syncConnection: async (id: string) => {
    const { data } = await apiClient.post<{ hosts: number; vms: number }>(`/api/v1/virtualization/connections/${id}/sync`);
    return data;
  },

  deleteConnection: async (id: string) => {
    await apiClient.delete(`/api/v1/virtualization/connections/${id}`);
  },

  getVms: async (params?: { provider?: string; search?: string }) => {
    const { data } = await apiClient.get<VirtualMachineListItemDto[]>('/api/v1/virtualization/vms', { params });
    return data;
  },

  createHyperVVm: async (payload: {
    connectionId: string;
    name: string;
    cpuCores: number;
    memoryMb: number;
    diskSizeGb: number;
    virtualNetworkName?: string;
  }) => {
    const { data } = await apiClient.post<VirtualizationOperationDto>('/api/v1/virtualization/vms', payload);
    return data;
  },

  vmAction: async (id: string, action: 'start' | 'stop' | 'restart') => {
    const { data } = await apiClient.post<VirtualizationOperationDto>(`/api/v1/virtualization/vms/${id}/${action}`);
    return data;
  },

  resizeVm: async (id: string, payload: { cpuCores: number; memoryMb: number; targetSku?: string }) => {
    const { data } = await apiClient.post<VirtualizationOperationDto>(`/api/v1/virtualization/vms/${id}/resize`, payload);
    return data;
  },

  deleteVm: async (id: string) => {
    const { data } = await apiClient.delete<VirtualizationOperationDto>(`/api/v1/virtualization/vms/${id}`);
    return data;
  },

  createSnapshot: async (id: string, name: string) => {
    const { data } = await apiClient.post<VirtualizationOperationDto>(`/api/v1/virtualization/vms/${id}/snapshots`, { name });
    return data;
  },

  getNetworks: async () => {
    const { data } = await apiClient.get<VirtualNetworkItemDto[]>('/api/v1/virtualization/networks');
    return data;
  },

  getStorage: async () => {
    const { data } = await apiClient.get<VirtualStorageItemDto[]>('/api/v1/virtualization/storage');
    return data;
  },

  getHistory: async () => {
    const { data } = await apiClient.get<VirtualizationOperationDto[]>('/api/v1/virtualization/history');
    return data;
  },
};
