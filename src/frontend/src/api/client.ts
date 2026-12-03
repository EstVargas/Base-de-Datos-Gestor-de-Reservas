import type { AuthResult, TokenPair } from './types';

/** Error de la API en formato ProblemDetails: `code` es el título estable (por ejemplo "no_availability"). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly fieldErrors: Record<string, string[]>;

  constructor(status: number, code: string, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message);
    this.status = status;
    this.code = code;
    this.fieldErrors = fieldErrors;
  }
}

const REFRESH_KEY = 'gr.refreshToken';

let accessToken: string | null = null;
let refreshing: Promise<boolean> | null = null;
let onSessionLost: () => void = () => {};

function readRefresh(): string | null {
  try {
    return localStorage.getItem(REFRESH_KEY);
  } catch {
    return null;
  }
}

function writeRefresh(value: string | null) {
  try {
    if (value) localStorage.setItem(REFRESH_KEY, value);
    else localStorage.removeItem(REFRESH_KEY);
  } catch {
    // Sin almacenamiento (modo privado): la sesión dura hasta cerrar la pestaña.
  }
}

export const session = {
  setTokens(tokens: TokenPair) {
    accessToken = tokens.accessToken;
    writeRefresh(tokens.refreshToken);
  },
  clear() {
    accessToken = null;
    writeRefresh(null);
  },
  hasRefreshToken: () => readRefresh() !== null,
  onLost(handler: () => void) {
    onSessionLost = handler;
  },
};

async function toError(res: Response): Promise<ApiError> {
  let body: { title?: string; detail?: string; errors?: Record<string, string[]> } = {};
  try {
    body = await res.json();
  } catch {
    // Respuesta sin JSON (por ejemplo, un 502 del proxy).
  }
  const code = body.title ?? (res.status === 401 ? 'unauthorized' : res.status === 403 ? 'forbidden' : 'unexpected');
  return new ApiError(res.status, code, body.detail ?? res.statusText, body.errors ?? {});
}

/** Pide un par de tokens nuevo con el refresh token. Varias llamadas a la vez comparten la misma petición. */
export function refreshSession(): Promise<boolean> {
  const token = readRefresh();
  if (!token) return Promise.resolve(false);
  refreshing ??= (async () => {
    try {
      const res = await fetch('/api/auth/refresh', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: token }),
      });
      if (!res.ok) {
        session.clear();
        return false;
      }
      const result = (await res.json()) as AuthResult;
      session.setTokens(result.tokens);
      return true;
    } catch {
      return false;
    } finally {
      refreshing = null;
    }
  })();
  return refreshing;
}

type Query = Record<string, string | number | boolean | null | undefined>;

function buildUrl(path: string, query?: Query) {
  if (!query) return path;
  const params = new URLSearchParams();
  for (const [k, v] of Object.entries(query)) {
    if (v !== undefined && v !== null && v !== '') params.set(k, String(v));
  }
  const qs = params.toString();
  return qs ? `${path}?${qs}` : path;
}

async function request<T>(method: string, path: string, body?: unknown, query?: Query, retry = true): Promise<T> {
  const headers: Record<string, string> = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;

  let res: Response;
  try {
    res = await fetch(buildUrl(path, query), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(0, 'network', 'Network error');
  }

  if (res.status === 401 && retry && !path.startsWith('/api/auth/')) {
    if (await refreshSession()) return request<T>(method, path, body, query, false);
    session.clear();
    onSessionLost();
  }
  if (!res.ok) throw await toError(res);
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const api = {
  get: <T>(path: string, query?: Query) => request<T>('GET', path, undefined, query),
  post: <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {}),
  put: <T>(path: string, body: unknown) => request<T>('PUT', path, body),
  del: <T = void>(path: string) => request<T>('DELETE', path),
};
