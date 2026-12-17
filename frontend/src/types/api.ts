export type ResourceScopeType =
  | 0 // Global
  | 1 // Organization
  | 2 // Project
  | 3 // Environment
  | 4 // Group
  | 5 // Host
  | 6 // Server
  | 7 // VirtualMachine
  | 8 // Resource
  | 9; // Module

export type ScopeAccessEffect = 0 | 1; // 0 = Allow, 1 = Deny

export interface ResourceScopeDto {
  id: string;
  scopeType: ResourceScopeType;
  scopeResourceId?: string | null;
  scopeKey?: string | null;
  permissionCode?: string | null;
  effect: ScopeAccessEffect;
}

export interface UserProfileDto {
  id: string;
  organizationId: string;
  organizationName: string;
  username: string;
  email: string;
  fullName: string;
  department?: string | null;
  twoFactorEnabled: boolean;
  roles: string[];
  permissions: string[];
  scopes: ResourceScopeDto[];
}

export interface AuthResponse {
  requiresTwoFactor: boolean;
  twoFactorToken?: string | null;
  accessToken?: string | null;
  refreshToken?: string | null;
  expiresAtUtc?: string | null;
  user?: UserProfileDto | null;
}

export interface SessionDto {
  id: string;
  ipAddress?: string | null;
  userAgent?: string | null;
  createdAtUtc: string;
  expiresAtUtc: string;
  isCurrent: boolean;
}

export interface TwoFactorSetupDto {
  secretKey: string;
  otpAuthUri: string;
}

export interface RoleSummaryDto {
  id: string;
  name: string;
  code: string;
  isSystemRole: boolean;
}

export interface UserListItemDto {
  id: string;
  username: string;
  email: string;
  fullName: string;
  department?: string | null;
  isActive: boolean;
  twoFactorEnabled: boolean;
  lastLoginAtUtc?: string | null;
  createdAtUtc: string;
  roles: RoleSummaryDto[];
  scopesCount: number;
}

export interface RoleDetailDto {
  id: string;
  name: string;
  code: string;
  description?: string | null;
  isSystemRole: boolean;
  permissionCodes: string[];
  assignedUsersCount: number;
}

export interface PermissionDto {
  id: string;
  code: string;
  module: string;
  description: string;
}

export interface AuditLogDto {
  id: string;
  actorUserId?: string | null;
  actorUsername?: string | null;
  sourceIpAddress?: string | null;
  action: string;
  entityType: string;
  entityId?: string | null;
  projectId?: string | null;
  succeeded: boolean;
  detailsJson?: string | null;
  createdAtUtc: string;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface OrganizationDto {
  id: string;
  name: string;
  slug: string;
  description?: string | null;
  isActive: boolean;
}

export interface ProjectDto {
  id: string;
  organizationId: string;
  name: string;
  code: string;
  department?: string | null;
  description?: string | null;
  isActive: boolean;
}

export interface EnvironmentDto {
  id: string;
  projectId: string;
  projectName: string;
  name: string;
  code: string;
  isProduction: boolean;
}

export interface ModuleStatusDto {
  key: string;
  name: string;
  phase: number;
  status: 'Active' | 'Pending';
  requiredPermission: string;
  description: string;
  dependencies: string[];
}

export interface SystemModulesStatusResponse {
  currentPhase: number;
  phaseName: string;
  summary: {
    organizations: number;
    projects: number;
    environments: number;
    users: number;
    roles: number;
    permissions: number;
    auditLogs: number;
    providers: number;
  };
  modules: ModuleStatusDto[];
}

export type AlertSeverity = 0 | 1 | 2 | 3 | 4; // 0=Info, 1=Low, 2=Medium, 3=High, 4=Critical
export type AlertStatus = 0 | 1 | 2; // 0=Active, 1=Acknowledged, 2=Resolved

export interface DashboardSummaryDto {
  totalServers: number;
  totalVirtualMachines: number;
  virtualizationHosts: number;
  runningMachines: number;
  stoppedMachines: number;
  disconnectedServers: number;
  criticalServers: number;
  windowsServers: number;
  linuxServers: number;
  dockerContainers: number;
  iisSites: number;
  globalCpuPercent?: number | null;
  globalRamPercent?: number | null;
  totalStorageBytes: number;
  usedStorageBytes: number;
  networkTrafficMbps?: number | null;
  availabilityPercent: number;
  activeAlerts: number;
  criticalIncidents: number;
  prometheusConnected: boolean;
  zabbixConnected: boolean;
  monitoringNote?: string | null;
  generatedAtUtc: string;
}

export interface TimeSeriesPointDto {
  timestampUtc: string;
  value: number;
}

export interface SeverityCountDto {
  severity: string;
  count: number;
}

export interface DashboardChartsDto {
  hasLiveMetrics: boolean;
  source: string;
  cpuHistory: TimeSeriesPointDto[];
  ramHistory: TimeSeriesPointDto[];
  diskHistory: TimeSeriesPointDto[];
  networkHistory: TimeSeriesPointDto[];
  availabilityHistory: TimeSeriesPointDto[];
  incidentsBySeverity: SeverityCountDto[];
}

export interface MonitoringEngineStatusDto {
  engine: string;
  configured: boolean;
  connected: boolean;
  endpoint: string;
  message: string;
  discoveredTargetsOrHosts: number;
  checkedAtUtc: string;
}

export interface PrometheusTargetDto {
  job: string;
  instance: string;
  health: string;
  lastError?: string | null;
}

export interface ZabbixHostSummaryDto {
  hostId: string;
  host: string;
  name: string;
  status: string;
  available: string;
}

export interface MonitoringRuleDto {
  id: string;
  projectId?: string | null;
  environmentId?: string | null;
  hostId?: string | null;
  groupName?: string | null;
  name: string;
  metricKey: string;
  operator: string;
  thresholdValue: number;
  severity: AlertSeverity;
  isEnabled: boolean;
}

export interface AlertDto {
  id: string;
  hostId?: string | null;
  hostname?: string | null;
  source: string;
  ruleName: string;
  message: string;
  severity: AlertSeverity;
  status: AlertStatus;
  createdAtUtc: string;
  acknowledgedAtUtc?: string | null;
  resolvedAtUtc?: string | null;
}

export interface IncidentDto {
  id: string;
  alertId?: string | null;
  title: string;
  description: string;
  severity: AlertSeverity;
  status: string;
  assignedToUserId?: string | null;
  assignedToUsername?: string | null;
  resolutionNotes?: string | null;
  createdAtUtc: string;
  resolvedAtUtc?: string | null;
}

export interface NotificationChannelDto {
  id: string;
  name: string;
  channelType: string;
  isEnabled: boolean;
  maskedConfig: string;
  createdAtUtc: string;
}

export interface NotificationHistoryDto {
  id: string;
  notificationChannelId: string;
  channelName: string;
  alertId?: string | null;
  recipient: string;
  subject: string;
  succeeded: boolean;
  errorMessage?: string | null;
  sentAtUtc: string;
}

export type HostStatus = 0 | 1 | 2 | 3 | 4 | 5; // 0=Unknown,1=Online,2=Offline,3=Warning,4=Critical,5=Maintenance
export type AgentStatus = 0 | 1 | 2 | 3 | 4 | 5 | 6; // Pending,Installing,Active,Disconnected,Error,Revoked,Updating

export interface AgentTokenCreatedDto {
  id: string;
  rawToken: string;
  targetPlatform: string;
  groupName?: string | null;
  expiresAtUtc: string;
  linuxCommand: string;
  windowsPowerShellCommand: string;
  windowsMsiCommand: string;
}

export interface AgentTokenDto {
  id: string;
  projectId?: string | null;
  environmentId?: string | null;
  groupName?: string | null;
  targetPlatform: string;
  expiresAtUtc: string;
  isSingleUse: boolean;
  isRevoked: boolean;
  usedAtUtc?: string | null;
  createdAtUtc: string;
}

export interface AgentInstallationDto {
  id: string;
  hostId: string;
  hostname: string;
  ipAddress?: string | null;
  groupName?: string | null;
  agentIdentifier: string;
  platform: string;
  architecture: string;
  installedVersion: string;
  status: AgentStatus;
  heartbeatIntervalSeconds: number;
  metricsIntervalSeconds: number;
  lastHeartbeatAtUtc?: string | null;
  lastErrorMessage?: string | null;
  createdAtUtc: string;
}

export interface HostListItemDto {
  id: string;
  hostname: string;
  displayName: string;
  hostType: string;
  ipAddress?: string | null;
  groupName?: string | null;
  projectName?: string | null;
  environmentName?: string | null;
  osFamily?: string | null;
  osName?: string | null;
  cpuModel?: string | null;
  cpuCores?: number | null;
  totalMemoryMb?: number | null;
  status: HostStatus;
  agentStatus?: AgentStatus | null;
  agentVersion?: string | null;
  lastCommunicationAtUtc?: string | null;
  cpuUsagePercent?: number | null;
  ramUsagePercent?: number | null;
  diskUsagePercent?: number | null;
  uptimeSeconds?: number | null;
}

export interface HostDetailDto {
  id: string;
  hostname: string;
  displayName: string;
  hostType: string;
  ipAddress?: string | null;
  groupName?: string | null;
  location?: string | null;
  projectName?: string | null;
  environmentName?: string | null;
  cpuModel?: string | null;
  cpuCores?: number | null;
  cpuThreads?: number | null;
  totalMemoryMb?: number | null;
  status: HostStatus;
  lastCommunicationAtUtc?: string | null;
  operatingSystem?: {
    family: string;
    distributionOrEdition: string;
    version: string;
    buildOrKernel?: string | null;
    architecture: string;
    domainOrWorkgroup?: string | null;
  } | null;
  agent?: AgentInstallationDto | null;
  disks: { name: string; mountPoint?: string | null; fileSystem?: string | null; diskType: string; capacityBytes: number; usedBytes: number }[];
  networkInterfaces: { name: string; ipAddress?: string | null; subnetMask?: string | null; gateway?: string | null; macAddress?: string | null; speedMbps?: number | null; isUp: boolean }[];
  services: { serviceName: string; displayName: string; status: string; startupType: string }[];
  packages: { name: string; version: string; publisherOrManager?: string | null }[];
  applications: { name: string; version?: string | null; category: string; status?: string | null }[];
  dockerContainers: { containerId: string; name: string; image: string; state: string; restartCount: number }[];
  iisSites: { siteName: string; state: string; physicalPath: string; bindingsJson: string; appPoolName?: string | null; sslExpiresAtUtc?: string | null }[];
  iisPools: { poolName: string; state: string; managedRuntimeVersion?: string | null }[];
  snapshots: { id: string; capturedAtUtc: string; checksumSha256: string }[];
  systemctlStatusOutput?: string | null;
}

export type VmPowerState = 0 | 1 | 2 | 3 | 4 | 5; // Unknown, Running, Stopped, Paused, Suspended, Deallocated
export type OperationStatus = 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7;

export interface ProviderConnectionDto {
  id: string;
  providerCode: string;
  providerName: string;
  name: string;
  endpoint: string;
  regionOrDatacenter?: string | null;
  isEnabled: boolean;
  lastSyncAtUtc?: string | null;
  lastError?: string | null;
  discoveredHostsCount: number;
  discoveredVmsCount: number;
}

export interface HyperVConnectionCreatedDto {
  connection: ProviderConnectionDto;
  gatewayIdentifier: string;
  rawToken: string;
  launchCommand: string;
}

export interface VirtualMachineListItemDto {
  id: string;
  hostId: string;
  hostname: string;
  connectionId?: string | null;
  externalId: string;
  name: string;
  providerCode: string;
  powerState: VmPowerState;
  cpuCores: number;
  memoryMb: number;
  osName?: string | null;
  ipAddress?: string | null;
  resourceGroup?: string | null;
}

export interface VirtualNetworkItemDto {
  id: string;
  hostId: string;
  hostname: string;
  name: string;
  ipAddress?: string | null;
  subnetMask?: string | null;
  gateway?: string | null;
  macAddress?: string | null;
  virtualNetworkName?: string | null;
  vlanId?: number | null;
  isUp: boolean;
}

export interface VirtualStorageItemDto {
  id: string;
  hostId?: string | null;
  hostname?: string | null;
  virtualMachineId?: string | null;
  virtualMachineName?: string | null;
  name: string;
  mountPoint?: string | null;
  fileSystem?: string | null;
  diskType: string;
  capacityBytes: number;
  usedBytes: number;
}

export interface VirtualizationOperationDto {
  id: string;
  operationType: string;
  targetResourceType: string;
  targetResourceId?: string | null;
  status: OperationStatus;
  resultMessage?: string | null;
  createdAtUtc: string;
  completedAtUtc?: string | null;
}
