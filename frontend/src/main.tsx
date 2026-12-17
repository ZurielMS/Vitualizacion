import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ThemeProvider } from './store/ThemeContext';
import { AuthProvider } from './store/AuthContext';
import { ToastProvider } from './store/ToastContext';
import { AutoRefreshProvider } from './store/AutoRefreshContext';
import { WorkspaceFilterProvider } from './store/WorkspaceFilterContext';
import { AppRouter } from './routes/AppRouter';
import './styles/index.css';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      staleTime: 15_000,
    },
  },
});

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ThemeProvider>
      <QueryClientProvider client={queryClient}>
        <AutoRefreshProvider>
          <ToastProvider>
            <WorkspaceFilterProvider>
              <AuthProvider>
                <AppRouter />
              </AuthProvider>
            </WorkspaceFilterProvider>
          </ToastProvider>
        </AutoRefreshProvider>
      </QueryClientProvider>
    </ThemeProvider>
  </StrictMode>,
);
