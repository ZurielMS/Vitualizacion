import { createContext, useContext, useState, type ReactNode } from 'react';

interface WorkspaceFilterContextValue {
  selectedProjectId: string;
  setSelectedProjectId: (projectId: string) => void;
}

const WorkspaceFilterContext = createContext<WorkspaceFilterContextValue | undefined>(undefined);

export function WorkspaceFilterProvider({ children }: { children: ReactNode }) {
  const [selectedProjectId, setSelectedProjectId] = useState('');

  return (
    <WorkspaceFilterContext.Provider value={{ selectedProjectId, setSelectedProjectId }}>
      {children}
    </WorkspaceFilterContext.Provider>
  );
}

export function useWorkspaceFilter() {
  const ctx = useContext(WorkspaceFilterContext);
  if (!ctx) {
    return {
      selectedProjectId: '',
      setSelectedProjectId: () => {},
    };
  }
  return ctx;
}
