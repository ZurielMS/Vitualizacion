import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { ACCESS_TOKEN_KEY, REFRESH_TOKEN_KEY } from '../services/apiClient';
import { authService } from '../services/authService';
import type { AuthResponse, UserProfileDto } from '../types/api';

interface AuthContextValue {
  user: UserProfileDto | null;
  isLoading: boolean;
  signalrConnected: boolean;
  subscribeSignalR: <T = unknown>(eventName: string, handler: (payload: T) => void) => () => void;
  hasPermission: (permissionCode: string) => boolean;
  completeAuth: (response: AuthResponse) => void;
  refreshProfile: () => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfileDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [signalrConnected, setSignalrConnected] = useState(false);
  const hubRef = useRef<HubConnection | null>(null);
  const listenersRef = useRef<Map<string, Set<(payload: unknown) => void>>>(new Map());

  const refreshProfile = useCallback(async () => {
    const token = localStorage.getItem(ACCESS_TOKEN_KEY);
    if (!token) {
      setUser(null);
      setIsLoading(false);
      return;
    }
    try {
      const profile = await authService.me();
      setUser(profile);
    } catch {
      localStorage.removeItem(ACCESS_TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      setUser(null);
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    void refreshProfile();
  }, [refreshProfile]);

  useEffect(() => {
    const token = localStorage.getItem(ACCESS_TOKEN_KEY);
    if (!user || !token) {
      setSignalrConnected(false);
      return;
    }

    const baseUrl = import.meta.env.VITE_API_BASE_URL || '';
    const connection = new HubConnectionBuilder()
      .withUrl(`${baseUrl}/hubs/infrastructure`, {
        accessTokenFactory: () => localStorage.getItem(ACCESS_TOKEN_KEY) || '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    hubRef.current = connection;

    const dispatch = (eventName: string, payload: unknown) => {
      const set = listenersRef.current.get(eventName);
      if (set) set.forEach((cb) => cb(payload));
    };

    connection.on('DashboardUpdated', (p) => dispatch('DashboardUpdated', p));
    connection.on('AlertTriggered', (p) => dispatch('AlertTriggered', p));
    connection.on('IncidentUpdated', (p) => dispatch('IncidentUpdated', p));
    connection.on('AgentStatusChanged', (p) => dispatch('AgentStatusChanged', p));
    connection.on('OperationUpdated', (p) => dispatch('OperationUpdated', p));

    let cancelled = false;

    connection
      .start()
      .then(() => {
        if (!cancelled) {
          setSignalrConnected(connection.state === HubConnectionState.Connected);
          void connection.invoke('JoinOrganizationGroup', user.organizationId).catch(() => undefined);
        }
      })
      .catch(() => {
        if (!cancelled) setSignalrConnected(false);
      });

    connection.onreconnected(() => setSignalrConnected(true));
    connection.onclose(() => setSignalrConnected(false));

    return () => {
      cancelled = true;
      hubRef.current = null;
      void connection.stop();
    };
  }, [user]);

  const subscribeSignalR = useCallback(<T = unknown>(eventName: string, handler: (payload: T) => void) => {
    const existing = listenersRef.current.get(eventName) ?? new Set();
    const wrapped = handler as (payload: unknown) => void;
    existing.add(wrapped);
    listenersRef.current.set(eventName, existing);
    return () => {
      listenersRef.current.get(eventName)?.delete(wrapped);
    };
  }, []);

  const completeAuth = useCallback((response: AuthResponse) => {
    if (response.accessToken && response.refreshToken && response.user) {
      localStorage.setItem(ACCESS_TOKEN_KEY, response.accessToken);
      localStorage.setItem(REFRESH_TOKEN_KEY, response.refreshToken);
      setUser(response.user);
    }
  }, []);

  const logout = useCallback(async () => {
    const refresh = localStorage.getItem(REFRESH_TOKEN_KEY);
    try {
      await authService.logout(refresh);
    } catch {
      // Clear local session even if backend session already expired
    } finally {
      localStorage.removeItem(ACCESS_TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      setUser(null);
      setSignalrConnected(false);
    }
  }, []);

  const hasPermission = useCallback(
    (permissionCode: string) => {
      if (!user) return false;
      return user.permissions.includes(permissionCode);
    },
    [user],
  );

  const value = useMemo(
    () => ({
      user,
      isLoading,
      signalrConnected,
      subscribeSignalR,
      hasPermission,
      completeAuth,
      refreshProfile,
      logout,
    }),
    [user, isLoading, signalrConnected, subscribeSignalR, hasPermission, completeAuth, refreshProfile, logout],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth debe usarse dentro de AuthProvider');
  return ctx;
}
