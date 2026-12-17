import { apiClient } from './apiClient';
import type { PagedResult } from '../types/api';

export interface OperationItemDto {
  id: string;
  operationType: string;
  targetResourceType: string;
  targetResourceId?: string | null;
  idempotencyKey: string;
  status: string;
  requiresApproval: boolean;
  retryCount: number;
  timeoutSeconds: number;
  resultMessage?: string | null;
  requestedByUsername?: string | null;
  approvalStatus?: string | null;
  approvedByUsername?: string | null;
  createdAtUtc: string;
  startedAtUtc?: string | null;
  completedAtUtc?: string | null;
}

export interface ReportPreviewResponse {
  reportType: string;
  generatedAtUtc: string;
  columns: string[];
  rows: Record<string, string>[];
}

export const operationsAndReportsService = {
  getOperations: async (params: { search?: string; status?: number; page?: number; pageSize?: number }) =>
    (await apiClient.get<PagedResult<OperationItemDto>>('/api/v1/operations', { params })).data,

  enqueueOperation: async (payload: {
    operationType: string;
    targetResourceType: string;
    targetResourceId?: string | null;
    payloadJson: string;
    requiresApproval: boolean;
    timeoutSeconds: number;
  }) => (await apiClient.post<OperationItemDto>('/api/v1/operations', payload)).data,

  approveOperation: async (id: string, comments?: string) =>
    (await apiClient.post(`/api/v1/operations/${id}/approve`, { comments })).data,

  rejectOperation: async (id: string, comments?: string) =>
    (await apiClient.post(`/api/v1/operations/${id}/reject`, { comments })).data,

  retryOperation: async (id: string) =>
    (await apiClient.post(`/api/v1/operations/${id}/retry`)).data,

  cancelOperation: async (id: string) =>
    (await apiClient.post(`/api/v1/operations/${id}/cancel`)).data,

  deleteOperation: async (id: string) => {
    await apiClient.delete(`/api/v1/operations/${id}`);
  },

  previewReport: async (params: { type: string; dateFrom?: string; dateTo?: string; projectId?: string }) =>
    (await apiClient.get<ReportPreviewResponse>('/api/v1/reports/preview', { params })).data,

  downloadReport: async (params: {
    type: string;
    format: 'csv' | 'xlsx' | 'pdf';
    dateFrom?: string;
    dateTo?: string;
    projectId?: string;
  }) => {
    const res = await apiClient.get('/api/v1/reports/export', {
      params,
      responseType: 'blob',
    });
    const blob = new Blob([res.data], { type: String(res.headers['content-type'] || 'application/octet-stream') });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `icc-${params.type}.${params.format}`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  },
};
