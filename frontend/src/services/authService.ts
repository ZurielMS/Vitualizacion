import { apiClient } from './apiClient';
import type {
  AuthResponse,
  SessionDto,
  TwoFactorSetupDto,
  UserProfileDto,
} from '../types/api';

export const authService = {
  login: async (identifier: string, password: string) => {
    const { data } = await apiClient.post<AuthResponse>('/api/v1/auth/login', {
      identifier,
      password,
    });
    return data;
  },

  verifyTwoFactor: async (twoFactorToken: string, code: string) => {
    const { data } = await apiClient.post<AuthResponse>('/api/v1/auth/verify-2fa', {
      twoFactorToken,
      code,
    });
    return data;
  },

  logout: async (refreshToken?: string | null) => {
    await apiClient.post('/api/v1/auth/logout', { refreshToken: refreshToken || null });
  },

  me: async () => {
    const { data } = await apiClient.get<UserProfileDto>('/api/v1/auth/me');
    return data;
  },

  changePassword: async (currentPassword: string, newPassword: string) => {
    await apiClient.post('/api/v1/auth/change-password', { currentPassword, newPassword });
  },

  forgotPassword: async (email: string) => {
    const { data } = await apiClient.post<{ message: string; developmentResetToken?: string }>(
      '/api/v1/auth/forgot-password',
      { email },
    );
    return data;
  },

  resetPassword: async (token: string, newPassword: string) => {
    await apiClient.post('/api/v1/auth/reset-password', { token, newPassword });
  },

  getSessions: async () => {
    const { data } = await apiClient.get<SessionDto[]>('/api/v1/auth/sessions');
    return data;
  },

  revokeSession: async (sessionId: string) => {
    await apiClient.delete(`/api/v1/auth/sessions/${sessionId}`);
  },

  setupTwoFactor: async () => {
    const { data } = await apiClient.post<TwoFactorSetupDto>('/api/v1/auth/2fa/setup');
    return data;
  },

  enableTwoFactor: async (code: string) => {
    await apiClient.post('/api/v1/auth/2fa/enable', { code });
  },

  disableTwoFactor: async (code: string) => {
    await apiClient.post('/api/v1/auth/2fa/disable', { code });
  },
};
