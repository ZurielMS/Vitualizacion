import { apiClient } from './apiClient';
import type {
  AuditLogDto,
  EnvironmentDto,
  OrganizationDto,
  PagedResult,
  PermissionDto,
  ProjectDto,
  ResourceScopeDto,
  ResourceScopeType,
  RoleDetailDto,
  ScopeAccessEffect,
  SystemModulesStatusResponse,
  UserListItemDto,
} from '../types/api';

export const adminService = {
  getModulesStatus: async () => {
    const { data } = await apiClient.get<SystemModulesStatusResponse>('/api/v1/system/modules-status');
    return data;
  },

  getUsers: async (search = '', page = 1, pageSize = 15) => {
    const { data } = await apiClient.get<PagedResult<UserListItemDto>>('/api/v1/users', {
      params: { search, page, pageSize },
    });
    return data;
  },

  createUser: async (payload: {
    username: string;
    email: string;
    fullName: string;
    department?: string;
    password: string;
    isActive: boolean;
    roleIds: string[];
  }) => {
    const { data } = await apiClient.post<UserListItemDto>('/api/v1/users', payload);
    return data;
  },

  updateUser: async (
    id: string,
    payload: {
      email: string;
      fullName: string;
      department?: string;
      isActive: boolean;
      roleIds: string[];
    },
  ) => {
    const { data } = await apiClient.put<UserListItemDto>(`/api/v1/users/${id}`, payload);
    return data;
  },

  deleteUser: async (id: string) => {
    await apiClient.delete(`/api/v1/users/${id}`);
  },

  getUserScopes: async (userId: string) => {
    const { data } = await apiClient.get<ResourceScopeDto[]>(`/api/v1/users/${userId}/scopes`);
    return data;
  },

  addUserScope: async (
    userId: string,
    payload: {
      scopeType: ResourceScopeType;
      scopeResourceId?: string | null;
      scopeKey?: string | null;
      permissionCode?: string | null;
      effect: ScopeAccessEffect;
    },
  ) => {
    const { data } = await apiClient.post<ResourceScopeDto>(`/api/v1/users/${userId}/scopes`, payload);
    return data;
  },

  removeUserScope: async (userId: string, scopeId: string) => {
    await apiClient.delete(`/api/v1/users/${userId}/scopes/${scopeId}`);
  },

  getRoles: async () => {
    const { data } = await apiClient.get<RoleDetailDto[]>('/api/v1/roles');
    return data;
  },

  getPermissions: async () => {
    const { data } = await apiClient.get<PermissionDto[]>('/api/v1/permissions');
    return data;
  },

  createRole: async (payload: { name: string; description?: string; permissionCodes: string[] }) => {
    const { data } = await apiClient.post<RoleDetailDto>('/api/v1/roles', payload);
    return data;
  },

  updateRole: async (id: string, payload: { name: string; description?: string; permissionCodes: string[] }) => {
    const { data } = await apiClient.put<RoleDetailDto>(`/api/v1/roles/${id}`, payload);
    return data;
  },

  deleteRole: async (id: string) => {
    await apiClient.delete(`/api/v1/roles/${id}`);
  },

  getAuditLogs: async (params: {
    search?: string;
    action?: string;
    succeeded?: boolean;
    page?: number;
    pageSize?: number;
  }) => {
    const { data } = await apiClient.get<PagedResult<AuditLogDto>>('/api/v1/audit', { params });
    return data;
  },

  getOrganizations: async () => {
    const { data } = await apiClient.get<OrganizationDto[]>('/api/v1/infrastructure/organizations');
    return data;
  },

  getProjects: async () => {
    const { data } = await apiClient.get<ProjectDto[]>('/api/v1/infrastructure/projects');
    return data;
  },

  createProject: async (payload: {
    name: string;
    code: string;
    department?: string;
    description?: string;
  }) => {
    const { data } = await apiClient.post<ProjectDto>('/api/v1/infrastructure/projects', payload);
    return data;
  },

  getEnvironments: async (projectId?: string) => {
    const { data } = await apiClient.get<EnvironmentDto[]>('/api/v1/infrastructure/environments', {
      params: projectId ? { projectId } : undefined,
    });
    return data;
  },

  createEnvironment: async (payload: {
    projectId: string;
    name: string;
    code: string;
    isProduction: boolean;
  }) => {
    const { data } = await apiClient.post<EnvironmentDto>('/api/v1/infrastructure/environments', payload);
    return data;
  },

  deleteProject: async (id: string) => {
    await apiClient.delete(`/api/v1/infrastructure/projects/${id}`);
  },

  deleteEnvironment: async (id: string) => {
    await apiClient.delete(`/api/v1/infrastructure/environments/${id}`);
  },
};
