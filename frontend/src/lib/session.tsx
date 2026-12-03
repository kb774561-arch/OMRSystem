import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { login as doLogin, logout as doLogout, refresh, setSignedOutHandler, type Me } from './api';

interface Session { me: Me | null; ready: boolean; offline: boolean; can: (...p: string[]) => boolean; signIn: (u: string, p: string) => Promise<Me>; signOut: () => Promise<void>; dark: boolean; toggleDark: () => void }
const Ctx = createContext<Session>(null!);
export const useSession = () => useContext(Ctx);

export function SessionProvider({ children }: { children: ReactNode }) {
  const qc = useQueryClient();
  const [me, setMe] = useState<Me | null>(null);
  const [ready, setReady] = useState(false);
  const [offline, setOffline] = useState(false);
  const [dark, setDark] = useState(() => { const v = localStorage.getItem('bmp.theme'); return v ? v === 'dark' : matchMedia('(prefers-color-scheme: dark)').matches; });
  useEffect(() => { document.documentElement.classList.toggle('dark', dark); }, [dark]);
  useEffect(() => {
    setSignedOutHandler(() => { setMe(null); qc.clear(); });
    refresh().then((m) => setMe(m)).catch(() => setOffline(true)).finally(() => setReady(true));
  }, [qc]);
  const signIn = useCallback(async (u: string, p: string) => { qc.clear(); const m = await doLogin(u, p); setMe(m); setOffline(false); return m; }, [qc]);
  const signOut = useCallback(async () => { await doLogout(); setMe(null); qc.clear(); }, [qc]);
  const value = useMemo<Session>(() => ({
    me, ready, offline, signIn, signOut, dark,
    can: (...p) => !!me && p.some((x) => me.permissions.includes(x)),
    toggleDark: () => setDark((d) => { localStorage.setItem('bmp.theme', d ? 'light' : 'dark'); return !d; }),
  }), [me, ready, offline, dark, signIn, signOut]);
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}
