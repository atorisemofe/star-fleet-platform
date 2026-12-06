import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { UserManager, WebStorageStateStore, type User } from 'oidc-client-ts';
import { setAccessTokenProvider } from '../api/client';

type AuthContextValue = {
  configured: boolean;
  ready: boolean;
  user: User | null;
  signIn: () => Promise<void>;
  signUp: () => void;
  signOut: () => Promise<void>;
};

const AuthContext = createContext<AuthContextValue | null>(null);
const authority = import.meta.env.VITE_OIDC_AUTHORITY as string | undefined;
const clientId = import.meta.env.VITE_OIDC_CLIENT_ID as string | undefined;
const configured = Boolean(authority && clientId);

class MemoryStorage implements Storage {
  private values = new Map<string, string>();
  get length() { return this.values.size; }
  clear() { this.values.clear(); }
  getItem(key: string) { return this.values.get(key) ?? null; }
  key(index: number) { return [...this.values.keys()][index] ?? null; }
  removeItem(key: string) { this.values.delete(key); }
  setItem(key: string, value: string) { this.values.set(key, String(value)); }
}

const callbackUri = `${window.location.origin}/auth/callback`;
const manager = configured ? new UserManager({
  authority: authority!,
  client_id: clientId!,
  redirect_uri: import.meta.env.VITE_OIDC_REDIRECT_URI || callbackUri,
  post_logout_redirect_uri: import.meta.env.VITE_OIDC_LOGOUT_REDIRECT_URI || window.location.origin,
  response_type: 'code',
  scope: import.meta.env.VITE_OIDC_SCOPE || 'openid profile email',
  userStore: new WebStorageStateStore({ store: new MemoryStorage() }),
  automaticSilentRenew: false,
  loadUserInfo: true
}) : null;

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [ready, setReady] = useState(!configured);

  useEffect(() => {
    if (!manager) {
      setAccessTokenProvider(async () => null);
      return;
    }
    let alive = true;
    const update = (next: User | null) => {
      if (!alive) return;
      setUser(next && !next.expired ? next : null);
      setReady(true);
    };
    const onUserLoaded = (next: User) => update(next);
    const onUserUnloaded = () => update(null);
    manager.events.addUserLoaded(onUserLoaded);
    manager.events.addUserUnloaded(onUserUnloaded);
    setAccessTokenProvider(async () => {
      const current = await manager.getUser();
      return current && !current.expired ? current.access_token : null;
    });

    const initialize = async () => {
      try {
        if (window.location.pathname === '/auth/callback') {
          const callbackUser = await manager.signinRedirectCallback();
          const returnUrl = (callbackUser.state as { returnUrl?: string } | undefined)?.returnUrl;
          const safeReturnUrl = returnUrl && new URL(returnUrl, window.location.origin).origin === window.location.origin
            ? returnUrl : '/';
          window.history.replaceState({}, document.title, safeReturnUrl);
        }
        update(await manager.getUser());
      } catch {
        update(null);
      }
    };
    void initialize();
    return () => {
      alive = false;
      manager.events.removeUserLoaded(onUserLoaded);
      manager.events.removeUserUnloaded(onUserUnloaded);
    };
  }, []);

  const value = useMemo<AuthContextValue>(() => ({
    configured,
    ready,
    user,
    signIn: async () => { if (manager) await manager.signinRedirect({ state: { returnUrl: window.location.href } }); },
    signUp: () => { if (manager) void manager.signinRedirect({ state: { returnUrl: window.location.href }, extraQueryParams: { screen_hint: 'signup' } }); },
    signOut: async () => { if (manager) await manager.signoutRedirect(); }
  }), [ready, user]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider.');
  return value;
}
