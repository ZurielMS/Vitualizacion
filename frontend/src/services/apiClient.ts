import axios from 'axios';
import type { AuthResponse } from '../types/api';

const baseURL = import.meta.env.VITE_API_BASE_URL || '';

export const ACCESS_TOKEN_KEY = 'icc_access_token';
export const REFRESH_TOKEN_KEY = 'icc_refresh_token';

export const apiClient = axios.create({
  baseURL,
  timeout: 25_000,
  headers: {
    'Content-Type': 'application/json',
  },
});

apiClient.interceptors.request.use((config) => {
  const token = localStorage.getItem(ACCESS_TOKEN_KEY);
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  const refresh = localStorage.getItem(REFRESH_TOKEN_KEY);
  if (refresh) {
    config.headers['X-Refresh-Token'] = refresh;
  }
  return config;
});

let refreshPromise: Promise<string | null> | null = null;

apiClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const originalRequest = error.config;
    if (
      error.response?.status === 401 &&
      !originalRequest?._retry &&
      !originalRequest?.url?.includes('/auth/login') &&
      !originalRequest?.url?.includes('/auth/refresh')
    ) {
      originalRequest._retry = true;
      const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);

      if (refreshToken) {
        if (!refreshPromise) {
          refreshPromise = axios
            .post<AuthResponse>(`${baseURL}/api/v1/auth/refresh`, { refreshToken })
            .then((res) => {
              if (res.data.accessToken && res.data.refreshToken) {
                localStorage.setItem(ACCESS_TOKEN_KEY, res.data.accessToken);
                localStorage.setItem(REFRESH_TOKEN_KEY, res.data.refreshToken);
                return res.data.accessToken;
              }
              return null;
            })
            .catch(() => {
              localStorage.removeItem(ACCESS_TOKEN_KEY);
              localStorage.removeItem(REFRESH_TOKEN_KEY);
              return null;
            })
            .finally(() => {
              refreshPromise = null;
            });
        }

        const newToken = await refreshPromise;
        if (newToken) {
          originalRequest.headers.Authorization = `Bearer ${newToken}`;
          return apiClient(originalRequest);
        }
      }
    }

    return Promise.reject(error);
  },
);
