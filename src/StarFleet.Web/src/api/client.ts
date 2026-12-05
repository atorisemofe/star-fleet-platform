const apiBase = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5080/api/v1';
let accessTokenProvider: (() => Promise<string | null>) | null = null;
export function setAccessTokenProvider(provider: () => Promise<string | null>) { accessTokenProvider = provider; }

export type Organization = { id: string; name: string; role: string };
export type Location = { id: string; name: string; timeZone: string | null; createdAt: string };

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const token = await accessTokenProvider?.();
  const headers = new Headers(init?.headers);
  headers.set('Content-Type', 'application/json');
  if (import.meta.env.DEV) {
    headers.set('X-Dev-Subject', 'local-operator');
    headers.set('X-Dev-Name', 'Local workspace user');
  }
  if (token) headers.set('Authorization', `Bearer ${token}`);
  const response = await fetch(`${apiBase}${path}`, {
    ...init,
    headers
  });
  if (!response.ok) {
    const body = await response.json().catch(() => null);
    throw new Error(body?.detail ?? body?.error ?? `Request failed (${response.status})`);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

export const api = {
  organizations: () => request<Organization[]>('/organizations'),
  createOrganization: (name: string) => request<Organization>('/organizations', { method: 'POST', body: JSON.stringify({ name }) }),
  locations: (organizationId: string) => request<Location[]>(`/organizations/${organizationId}/locations`),
  createLocation: (organizationId: string, name: string, timeZone: string) =>
    request<Location>(`/organizations/${organizationId}/locations`, { method: 'POST', body: JSON.stringify({ name, timeZone: timeZone || null }) })
};
