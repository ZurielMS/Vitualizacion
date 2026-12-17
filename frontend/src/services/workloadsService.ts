import { apiClient } from './apiClient';

export interface OsServerSummaryDto {
  hostId: string;
  hostname: string;
  ipAddress?: string | null;
  groupName?: string | null;
  distributionOrEdition: string;
  version: string;
  buildOrKernel?: string | null;
  architecture: string;
  domainOrWorkgroup?: string | null;
  cpuCores?: number | null;
  totalMemoryMb?: number | null;
  servicesCount: number;
  packagesCount: number;
  lastCommunicationAtUtc?: string | null;
}

export interface IisSiteItemDto {
  id: string;
  hostId: string;
  hostname: string;
  siteName: string;
  state: string;
  physicalPath: string;
  bindingsJson: string;
  appPoolName?: string | null;
  sslExpiresAtUtc?: string | null;
}

export interface IisPoolItemDto {
  id: string;
  hostId: string;
  hostname: string;
  poolName: string;
  state: string;
  managedRuntimeVersion?: string | null;
  pipelineMode?: string | null;
}

export interface DockerConnectionDto {
  id: string;
  name: string;
  endpoint: string;
  isEnabled: boolean;
  lastSyncAtUtc?: string | null;
  lastError?: string | null;
}

export interface DockerContainerSummary {
  id: string;
  name: string;
  image: string;
  state: string;
  status: string;
  ports: string;
  createdAtUtc: string;
}

export interface DockerImageSummary {
  id: string;
  repoTag: string;
  sizeBytes: number;
  createdAtUtc: string;
}

export interface DockerNetworkSummary {
  id: string;
  name: string;
  driver: string;
  scope: string;
}

export interface DockerVolumeSummary {
  name: string;
  driver: string;
  mountpoint: string;
}

export interface StorageSummaryItemDto {
  id: string;
  hostId?: string | null;
  hostname?: string | null;
  name: string;
  mountPoint?: string | null;
  fileSystem?: string | null;
  diskType: string;
  capacityBytes: number;
  usedBytes: number;
  usedPercent: number;
}

export const workloadsService = {
  getWindowsServers: async () => (await apiClient.get<OsServerSummaryDto[]>('/api/v1/windows')).data,
  getLinuxServers: async () => (await apiClient.get<OsServerSummaryDto[]>('/api/v1/linux')).data,

  restartService: async (hostId: string, serviceName: string) =>
    (await apiClient.post<{ operationId: string; message: string }>(`/api/v1/services/${hostId}/${encodeURIComponent(serviceName)}/restart`)).data,

  getIisSites: async () => (await apiClient.get<IisSiteItemDto[]>('/api/v1/iis/sites')).data,
  getIisPools: async () => (await apiClient.get<IisPoolItemDto[]>('/api/v1/iis/pools')).data,
  controlIisSite: async (id: string, action: 'start' | 'stop' | 'restart') =>
    (await apiClient.post<{ operationId: string; message: string }>(`/api/v1/iis/sites/${id}/${action}`)).data,
  controlIisPool: async (id: string, action: 'start' | 'stop' | 'recycle') =>
    (await apiClient.post<{ operationId: string; message: string }>(`/api/v1/iis/pools/${id}/${action}`)).data,

  getDockerConnections: async () => (await apiClient.get<DockerConnectionDto[]>('/api/v1/docker/connections')).data,
  createDockerConnection: async (name: string, endpoint: string) =>
    (await apiClient.post<DockerConnectionDto>('/api/v1/docker/connections', { name, endpoint })).data,
  deleteDockerConnection: async (id: string) => {
    await apiClient.delete(`/api/v1/docker/connections/${id}`);
  },
  getDockerContainers: async (connId: string) =>
    (await apiClient.get<DockerContainerSummary[]>(`/api/v1/docker/connections/${connId}/containers`)).data,
  getDockerImages: async (connId: string) =>
    (await apiClient.get<DockerImageSummary[]>(`/api/v1/docker/connections/${connId}/images`)).data,
  getDockerNetworks: async (connId: string) =>
    (await apiClient.get<DockerNetworkSummary[]>(`/api/v1/docker/connections/${connId}/networks`)).data,
  getDockerVolumes: async (connId: string) =>
    (await apiClient.get<DockerVolumeSummary[]>(`/api/v1/docker/connections/${connId}/volumes`)).data,
  getDockerLogs: async (connId: string, containerId: string) =>
    (await apiClient.get<{ logs: string }>(`/api/v1/docker/connections/${connId}/containers/${encodeURIComponent(containerId)}/logs`)).data,
  controlDockerContainer: async (connId: string, containerId: string, action: 'start' | 'stop' | 'restart') =>
    (await apiClient.post<{ succeeded: boolean; message: string }>(`/api/v1/docker/connections/${connId}/containers/${encodeURIComponent(containerId)}/${action}`)).data,

  getStorage: async () => (await apiClient.get<StorageSummaryItemDto[]>('/api/v1/storage')).data,

  getAllowedFileRoots: async (hostId: string) =>
    (await apiClient.get<string[]>(`/api/v1/hosts/${hostId}/files/allowed-roots`)).data,
  requestDirectoryList: async (hostId: string, path: string) =>
    (await apiClient.post<{ operationId: string; status: string; message?: string }>(`/api/v1/hosts/${hostId}/files/list`, { path })).data,
  requestFileDownload: async (hostId: string, path: string) =>
    (await apiClient.post<{ operationId: string; status: string; message?: string }>(`/api/v1/hosts/${hostId}/files/download`, { path })).data,
};
