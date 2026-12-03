export class ApiError extends Error {
  status: number;
  errors?: Record<string, string[]> | null;
  constructor(status: number, message: string, errors?: Record<string, string[]> | null) { super(message); this.status = status; this.errors = errors; }
}
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
export interface Me { id: string; userName: string; fullName: string; email?: string; roleCode: string; roleName: string; mustChangePassword: boolean; studentId?: string; teacherId?: string; permissions: string[] }
interface Auth { accessToken: string; refreshToken: string; user: Me }

const KEY = 'bmp.refresh';
let access: string | null = null;
let refreshing: Promise<Me | null> | null = null;
let onSignedOut: () => void = () => {};
export const setSignedOutHandler = (f: () => void) => { onSignedOut = f; };

function store(a: Auth) { access = a.accessToken; localStorage.setItem(KEY, a.refreshToken); return a.user; }
function clear() { access = null; localStorage.removeItem(KEY); }

async function fail(r: Response): Promise<never> {
  let body: { message?: string; errors?: Record<string, string[]> } = {};
  try { body = await r.json(); } catch { /* not JSON */ }
  const fallback = r.status === 403 ? 'You do not have permission to do this.' : r.status === 429 ? 'Too many tries. Wait one minute.' : r.status >= 500 ? 'The server is not available. Please try again.' : 'The request failed.';
  throw new ApiError(r.status, body.message || fallback, body.errors);
}
const json = (b: unknown) => ({ method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(b) });

export async function login(userName: string, password: string): Promise<Me> {
  const r = await fetch('/api/auth/login', json({ userName, password }));
  return r.ok ? store(await r.json()) : fail(r);
}
/** One refresh at a time, across tabs too, because each refresh token works only once. */
export function refresh(): Promise<Me | null> {
  refreshing ??= (async () => {
    const run = async (): Promise<Me | null> => {
      const token = localStorage.getItem(KEY);
      if (!token) return null;
      const r = await fetch('/api/auth/refresh', json({ refreshToken: token }));
      if (r.ok) return store(await r.json());
      if (r.status === 401) { clear(); return null; }
      return fail(r);
    };
    return navigator.locks ? (navigator.locks.request('bmp-refresh', run) as Promise<Me | null>) : run();
  })().finally(() => { refreshing = null; });
  return refreshing;
}
export async function logout() {
  const token = localStorage.getItem(KEY);
  clear();
  if (token) await fetch('/api/auth/logout', json({ refreshToken: token })).catch(() => {});
}
async function send(url: string, init: RequestInit = {}, retry = true): Promise<Response> {
  const r = await fetch('/api' + url, { ...init, headers: { ...(init.headers as Record<string, string>), ...(access ? { Authorization: `Bearer ${access}` } : {}) } });
  if (r.status === 401 && retry) {
    if (await refresh()) return send(url, init, false);
    onSignedOut();
  }
  return r.ok ? r : fail(r);
}
async function body<T>(r: Response): Promise<T> {
  if (r.status === 204) return undefined as T;
  return r.headers.get('content-type')?.includes('json') ? r.json() : (undefined as T);
}
export const api = {
  get: async <T>(url: string) => body<T>(await send(url)),
  post: async <T = void>(url: string, b: unknown = {}) => body<T>(await send(url, json(b))),
  put: async <T = void>(url: string, b: unknown = {}) => body<T>(await send(url, { ...json(b), method: 'PUT' })),
  del: async (url: string) => body<void>(await send(url, { method: 'DELETE' })),
  upload: async <T = void>(url: string, field: string, files: File[]) => { const f = new FormData(); files.forEach((x) => f.append(field, x)); return body<T>(await send(url, { method: 'POST', body: f })); },
  blob: async (url: string) => { const r = await send(url); return { blob: await r.blob(), name: /filename="?([^";]+)/.exec(r.headers.get('content-disposition') ?? '')?.[1] }; },
};
export async function download(url: string, name?: string) {
  const { blob, name: n } = await api.blob(url);
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob); a.download = n ?? name ?? 'download'; a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 30_000);
}
/** Opens a PDF in a new tab for preview and printing. */
export async function preview(url: string) {
  const w = window.open('', '_blank');
  try {
    const { blob } = await api.blob(url);
    const u = URL.createObjectURL(blob);
    if (w) w.location.href = u; else window.open(u);
    setTimeout(() => URL.revokeObjectURL(u), 300_000);
  } catch (e) { w?.close(); throw e; }
}
export interface ListState { page: number; pageSize: number; search: string; sort: string; filters: Record<string, string> }
export function listQuery(s: Partial<ListState>): string {
  const p = new URLSearchParams();
  if (s.page) p.set('page', String(s.page));
  if (s.pageSize) p.set('pageSize', String(s.pageSize));
  if (s.search) p.set('search', s.search);
  if (s.sort) p.set('sort', s.sort);
  for (const [k, v] of Object.entries(s.filters ?? {})) if (v) p.set(`f_${k}`, v);
  return p.toString();
}
