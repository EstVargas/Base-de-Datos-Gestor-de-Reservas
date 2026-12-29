import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, refreshSession, session } from '../api/client';
import type { AuthResult, UserProfile } from '../api/types';
import { P } from './permissions';

interface AuthState {
  user: UserProfile | null;
  /** true mientras se intenta recuperar la sesión guardada al abrir la app. */
  loading: boolean;
  login: (email: string, password: string) => Promise<void>;
  logout: () => void;
  reload: () => Promise<void>;
  /** El menú y los botones se muestran según permisos, no según el rol. El servidor igual valida cada llamada. */
  can: (permission: string) => boolean;
  isSuperAdmin: boolean;
}

/**
 * El rol de administrador de empresa es el mismo en operadoras y reservantes, pero solo la operadora confirma o rechaza.
 * El servidor lo valida por reserva; aquí se evita mostrar botones y avisos que a una reservante no le sirven.
 */
const OPERATOR_ONLY = new Set<string>([P.reservationConfirm, P.reservationReject]);

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const queryClient = useQueryClient();

  const logout = useCallback(() => {
    session.clear();
    setUser(null);
    queryClient.clear();
  }, [queryClient]);

  const reload = useCallback(async () => {
    setUser(await api.get<UserProfile>('/api/me'));
  }, []);

  useEffect(() => {
    session.onLost(() => {
      setUser(null);
      queryClient.clear();
    });
    (async () => {
      try {
        if (session.hasRefreshToken() && (await refreshSession())) await reload();
      } catch {
        session.clear();
      } finally {
        setLoading(false);
      }
    })();
  }, [queryClient, reload]);

  const login = useCallback(async (email: string, password: string) => {
    const result = await api.post<AuthResult>('/api/auth/login', { email, password });
    session.setTokens(result.tokens);
    queryClient.clear();
    setUser(result.user);
  }, [queryClient]);

  const value = useMemo<AuthState>(() => {
    const perms = new Set(user?.permissions ?? []);
    return {
      user,
      loading,
      login,
      logout,
      reload,
      can: (p) => perms.has(p) && !(user?.companyType === 'RESERVANT' && OPERATOR_ONLY.has(p)),
      isSuperAdmin: user?.role === 'SUPER_ADMIN',
    };
  }, [user, loading, login, logout, reload]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
