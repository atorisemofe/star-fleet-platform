const apiBase = import.meta.env.VITE_API_BASE_URL ?? 'https://localhost:8888/api/v1';
let accessTokenProvider: (() => Promise<string | null>) | null = null;
export function setAccessTokenProvider(provider: () => Promise<string | null>) { accessTokenProvider = provider; }

export type Organization = { id: string; name: string; role: string };
export type Location = { id: string; name: string; timeZone: string | null; createdAt: string };
export type AuditEvent = { id: string; actorUserId: string; action: string; targetType: string; targetId: string | null; detailsJson: string | null; occurredAt: string };
export type OrganizationMember = { userId: string; isCurrentUser: boolean; name: string | null; email: string | null; role: string; status: string; joinedAt: string };
export type Invitation = { id: string; email: string; role: string; createdAt: string; expiresAt: string };
export type ManagedDevice = { id: string; starDeviceId: string; serialNumber: string | null; deviceName: string | null; productType: string | null; productName: string | null; locationId: string | null; stationId: string | null; assignedAt: string; latestStatus: AsbStatus | null; lastStatusCheckedAt: string | null; statusIsStale: boolean };
export type DeviceRegistration = { id: string; serialNumber: string; status: 'Starting' | 'Pending' | 'Completed' | 'Failed' | 'TimedOut'; step: number | null; prompt: string | null; error: string | null; managedDeviceId: string | null; locationId: string | null; stationId: string | null; starConfigId: string | null; createdAt: string; updatedAt: string };
export type PrinterStation = { id: string; locationId: string; name: string; createdAt: string; configuration: { id: string; name: string; fileName: string; starConfigId: string } | null };
export type SmcsConfigurationOperation = { id: string; starSettingId: string; isSticky: boolean; status: string; createdAt: string; updatedAt: string; requestedAt: string | null; acquiredAt: string | null; completedAt: string | null; cancelledAt: string | null };
export type StarConfiguration = { id: string; name: string; fileName: string; starConfigId: string; createdAt: string; station: { id: string; name: string; locationId: string; locationName: string } | null };
export type UpstreamDevice = { deviceId: string; deviceName: string | null; serialNumber: string | null; productType: string | null; productName: string | null; owned: boolean; active: boolean; assignedOrganizationId: string | null; assignedOrganizationName: string | null };
export type PlatformOverview = { organizationCount: number; organizations: Array<{ id: string; name: string; createdAt: string; memberCount: number; locationCount: number }> };
export type SmcsConnection = { status: 'NotConfigured' | 'AuthorizationPending' | 'Connected' | 'ReauthorizationRequired'; connectedAt: string | null; lastSuccessfulCallAt: string | null };
export type AsbStatus = { updatedAt: string; asbVersionNumber: string | null; onOffStatus: boolean | null; coverStatus: boolean | null; paperEnd: boolean | null; paperNearEnd: boolean | null; autoCutterError: boolean | null; paperJamError: boolean | null; headThermistorError: boolean | null; unrecoverableError: boolean | null; highTempStopping: boolean | null; holdPrintStatus: boolean | null; cleaningNotification: boolean | null; partsReplacementNotification: boolean | null; detectedPaperWidth: string | null };
export type MonitoringAlert = { id: string; managedDeviceId: string; conditionCode: string; severity: 'Info' | 'Warning' | 'Critical' | 'Maintenance'; state: 'Open' | 'Acknowledged' | 'Resolved'; summary: string; firstObservedAt: string; lastObservedAt: string; occurrenceCount: number; acknowledgedAt: string | null; acknowledgedByUserId: string | null; resolvedAt: string | null };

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
  stations: (organizationId: string, locationId: string) => request<PrinterStation[]>(`/organizations/${organizationId}/locations/${locationId}/stations`),
  createStation: (organizationId: string, locationId: string, name: string) => request<PrinterStation>(`/organizations/${organizationId}/locations/${locationId}/stations`, { method: 'POST', body: JSON.stringify({ name }) }),
  updateStation: (organizationId: string, locationId: string, stationId: string, name: string) => request<PrinterStation>(`/organizations/${organizationId}/locations/${locationId}/stations/${stationId}`, { method: 'PATCH', body: JSON.stringify({ name }) }),
  deleteStation: (organizationId: string, locationId: string, stationId: string) => request<void>(`/organizations/${organizationId}/locations/${locationId}/stations/${stationId}`, { method: 'DELETE' }),
  createLocation: (organizationId: string, name: string, timeZone: string) =>
    request<Location>(`/organizations/${organizationId}/locations`, { method: 'POST', body: JSON.stringify({ name, timeZone: timeZone || null }) }),
  updateLocation: (organizationId: string, locationId: string, name: string, timeZone: string | null) =>
    request<Location>(`/organizations/${organizationId}/locations/${locationId}`, { method: 'PATCH', body: JSON.stringify({ name, timeZone }) }),
  deleteLocation: (organizationId: string, locationId: string) =>
    request<void>(`/organizations/${organizationId}/locations/${locationId}`, { method: 'DELETE' }),
  auditEvents: (organizationId: string) => request<AuditEvent[]>(`/organizations/${organizationId}/audit-events`),
  members: (organizationId: string) => request<OrganizationMember[]>(`/organizations/${organizationId}/members`),
  invitations: (organizationId: string) => request<Invitation[]>(`/organizations/${organizationId}/invitations`),
  inviteMember: (organizationId: string, email: string, role: string) => request<Invitation & { inviteToken: string }>(
    `/organizations/${organizationId}/invitations`, { method: 'POST', body: JSON.stringify({ email, role }) }),
  revokeInvitation: (organizationId: string, invitationId: string) => request<void>(
    `/organizations/${organizationId}/invitations/${invitationId}`, { method: 'DELETE' }),
  acceptInvitation: (organizationId: string, token: string) => request<{ organizationId: string; role: string }>(
    `/organizations/${organizationId}/invitations/accept`, { method: 'POST', body: JSON.stringify({ token }) }),
  updateMemberRole: (organizationId: string, memberId: string, role: string) => request<void>(
    `/organizations/${organizationId}/members/${memberId}/role`, { method: 'PATCH', body: JSON.stringify({ role }) }),
  suspendMember: (organizationId: string, memberId: string) => request<void>(
    `/organizations/${organizationId}/members/${memberId}`, { method: 'DELETE' }),
  transferOwnership: (organizationId: string, newOwnerUserId: string) => request<void>(
    `/organizations/${organizationId}/ownership/transfer`, { method: 'POST', body: JSON.stringify({ newOwnerUserId }) }),
  devices: (organizationId: string) => request<ManagedDevice[]>(`/organizations/${organizationId}/devices`),
  alerts: (organizationId: string, state?: MonitoringAlert['state']) => request<MonitoringAlert[]>(
    `/organizations/${organizationId}/alerts${state ? `?state=${encodeURIComponent(state)}` : ''}`),
  acknowledgeAlert: (organizationId: string, alertId: string) => request<MonitoringAlert>(
    `/organizations/${organizationId}/alerts/${alertId}/acknowledge`, { method: 'POST' }),
  deviceRegistrations: (organizationId: string) => request<DeviceRegistration[]>(`/organizations/${organizationId}/device-registrations`),
  configurationOperations: (organizationId: string, deviceId: string) => request<SmcsConfigurationOperation[]>(`/organizations/${organizationId}/devices/${deviceId}/configuration-operations`),
    submitDeviceConfiguration: (organizationId: string, deviceId: string, starConfiguration: object) => request<SmcsConfigurationOperation>(`/organizations/${organizationId}/devices/${deviceId}/configuration-operations`, { method: 'POST', body: JSON.stringify({ starConfiguration }) }),
    refreshConfigurationOperation: (organizationId: string, deviceId: string, operationId: string) => request<SmcsConfigurationOperation>(`/organizations/${organizationId}/devices/${deviceId}/configuration-operations/${operationId}/refresh`, { method: 'POST' }),
    cancelConfigurationOperation: (organizationId: string, deviceId: string, operationId: string) => request<SmcsConfigurationOperation>(`/organizations/${organizationId}/devices/${deviceId}/configuration-operations/${operationId}`, { method: 'DELETE' }),
  configurations: (organizationId: string) => request<StarConfiguration[]>(`/organizations/${organizationId}/configurations`),
  deleteConfiguration: (organizationId: string, configurationId: string) => request<void>(
    `/organizations/${organizationId}/configurations/${configurationId}`, { method: 'DELETE' }),
  createConfiguration: (organizationId: string, name: string, fileName: string, starConfigurationFormat: string, stationId: string | null) => request<StarConfiguration>(
    `/organizations/${organizationId}/configurations`, { method: 'POST', body: JSON.stringify({ name, fileName, starConfigurationFormat, stationId }) }),
  startDeviceRegistration: (organizationId: string, serialNumber: string, locationId: string | null, configurationId: string | null, stationId: string | null, starConfiguration: object | null = null) => request<Pick<DeviceRegistration, 'id' | 'serialNumber' | 'status' | 'createdAt' | 'starConfigId'>>(
    `/organizations/${organizationId}/device-registrations`, { method: 'POST', body: JSON.stringify({ serialNumber, locationId, configurationId, stationId, starConfiguration }) }),
  setDeviceLocation: (organizationId: string, deviceId: string, locationId: string | null) => request<void>(
    `/organizations/${organizationId}/devices/${deviceId}/location`, { method: 'PATCH', body: JSON.stringify({ locationId }) }),
  setDeviceStation: (organizationId: string, deviceId: string, stationId: string | null) => request<void>(
    `/organizations/${organizationId}/devices/${deviceId}/station`, { method: 'PATCH', body: JSON.stringify({ stationId }) }),
  removeDevice: (organizationId: string, deviceId: string) => request<void>(
    `/organizations/${organizationId}/devices/${deviceId}`, { method: 'DELETE' }),
  asbHistory: (organizationId: string, deviceId: string) => request<{ from: string; to: string; history: AsbStatus[] }>(
    `/organizations/${organizationId}/devices/${deviceId}/status/asb`),
  refreshAsbStatus: (organizationId: string, deviceId: string) => request<{ from: string; to: string; history: AsbStatus[] }>(
    `/organizations/${organizationId}/devices/${deviceId}/status/asb/refresh`, { method: 'POST' }),
  platformAccess: () => request<{ isPlatformAdmin: boolean }>('/platform/access'),
  platformOverview: () => request<PlatformOverview>('/platform/overview'),
  smcsStatus: () => request<SmcsConnection>('/platform/smcs/status'),
  smcsConnect: () => request<{ authorizationUrl: string }>('/platform/smcs/connect', { method: 'POST' }),
  upstreamDevices: () => request<UpstreamDevice[]>('/platform/devices/upstream'),
  assignDevice: (organizationId: string, starDeviceId: string) => request<ManagedDevice>(
    `/platform/organizations/${organizationId}/devices`, { method: 'POST', body: JSON.stringify({ starDeviceId, locationId: null }) })
};
