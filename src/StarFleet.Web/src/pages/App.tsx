import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, type AsbStatus, type AuditEvent, type DeviceRegistration, type Invitation, type Location, type ManagedDevice, type MonitoringAlert, type Organization, type OrganizationMember, type PlatformOverview, type PrinterStation, type SmcsConnection, type StarConfiguration, type UpstreamDevice } from '../api/client';
import { useAuth } from '../auth/AuthProvider';
import OneTimeScfBuilder, { buildOneTimeScf, defaultOneTimeScfDraft, type OneTimeScfDraft } from './OneTimeScfBuilder';
import DeviceConfigurationEditor from './DeviceConfigurationEditor';

function initials(name: string) { return name.split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase(); }


type FleetStatusCategory = 'online' | 'low-paper' | 'paper-empty' | 'needs-attention' | 'disconnected' | 'monitoring-delayed' | 'monitoring-unavailable' | 'no-data' | 'unknown';
const fleetStatusMeta: Record<FleetStatusCategory, { label: string; color: string }> = {
  online: { label: 'Ready', color: '#7ab6e8' },
  'low-paper': { label: 'Low paper', color: '#84e8d2' },
  'paper-empty': { label: 'Paper empty', color: '#ffc68f' },
  'needs-attention': { label: 'Needs attention', color: '#df876b' },
  disconnected: { label: 'Disconnected from SMCS', color: '#f08ea9' },
  'monitoring-delayed': { label: 'Monitoring delayed · under 24h', color: '#9c91c8' },
  'monitoring-unavailable': { label: 'Monitoring unavailable · over 24h', color: '#d95c5c' },
  'no-data': { label: 'No status data yet', color: '#9aa3af' },
  unknown: { label: 'Printer state unknown', color: '#c7ccd4' }
};

function fleetStatusCategory(device: ManagedDevice, now = Date.now()): FleetStatusCategory {
  if (!device.lastStatusCheckedAt) return 'no-data';
  const age = now - new Date(device.lastStatusCheckedAt).getTime();
  if (age > 24 * 60 * 60 * 1000) return 'monitoring-unavailable';
  if (device.statusIsStale || !device.latestStatus) return 'monitoring-delayed';
  if (device.latestStatus.onOffStatus === false && device.latestStatus.asbVersionNumber === '0000') return 'disconnected';
  if (device.latestStatus.onOffStatus === false) return 'needs-attention';
  if (device.latestStatus.paperEnd === true) return 'paper-empty';
  if (device.latestStatus.paperNearEnd === true) return 'low-paper';
  if (device.latestStatus.onOffStatus === true) return 'online';
  return 'unknown';
}

function printerState(status: AsbStatus) {
  if (status.onOffStatus === false && status.asbVersionNumber === '0000') return 'Disconnected from SMCS';
  if (status.onOffStatus === false) return 'Needs attention';
  if (status.onOffStatus === true) return 'Ready';
  return 'Unknown';
}

function FleetStatusChart({ devices }: { devices: ManagedDevice[] }) {
  const categories = Object.keys(fleetStatusMeta) as FleetStatusCategory[];
  const counts = categories.map(category => ({ category, count: devices.filter(device => fleetStatusCategory(device) === category).length }));
  const delayedCount = counts.find(item => item.category === 'monitoring-delayed')?.count ?? 0;
  const unavailableCount = (counts.find(item => item.category === 'monitoring-unavailable')?.count ?? 0) + (counts.find(item => item.category === 'no-data')?.count ?? 0);
  const circumference = 2 * Math.PI * 78;
  let offset = 0;
  return <section className="panel fleet-status-panel" aria-labelledby="fleet-status-title">
    <div className="panel-heading"><div><h2 id="fleet-status-title">Printer status overview</h2><p>Latest fleet status and monitoring freshness for this organization.</p></div><span className="count-pill">{devices.length} total</span></div>
    {(delayedCount > 0 || unavailableCount > 0) && <div className="monitoring-health-banner" role="status"><strong>Monitoring data may be out of date</strong><span>{[delayedCount > 0 ? `${delayedCount} delayed` : '', unavailableCount > 0 ? `${unavailableCount} unavailable or not checked yet` : ''].filter(Boolean).join(' · ')}. These counts describe Star Fleet’s checks, not confirmed printer disconnections.</span></div>}
    {devices.length === 0 ? <div className="state">Register or assign printers to see the fleet status breakdown.</div> : <div className="fleet-status-content">
      <div className="fleet-donut-wrap">
        <svg className="fleet-donut" viewBox="0 0 200 200" role="img" aria-label={`Status overview for ${devices.length} printers`}>
          <circle className="fleet-donut-track" cx="100" cy="100" r="78" />
          <g transform="rotate(-90 100 100)">{counts.filter(item => item.count > 0).map(({ category, count }) => {
            const length = circumference * count / devices.length;
            const currentOffset = offset;
            offset += length;
            return <circle key={category} className="fleet-donut-segment" cx="100" cy="100" r="78" stroke={fleetStatusMeta[category].color} strokeDasharray={`${length} ${circumference - length}`} strokeDashoffset={-currentOffset} />;
          })}</g>
          <text className="fleet-donut-total" x="100" y="96" textAnchor="middle">{devices.length}</text>
          <text className="fleet-donut-caption" x="100" y="118" textAnchor="middle">PRINTERS</text>
        </svg>
      </div>
      <ul className="fleet-status-legend">{counts.filter(item => item.count > 0).map(({ category, count }) => <li key={category}><span className="fleet-status-swatch" style={{ backgroundColor: fleetStatusMeta[category].color }} /><span>{fleetStatusMeta[category].label}</span><strong>{count}</strong></li>)}</ul>
    </div>}
    <p className="fleet-status-note">Disconnected from SMCS means a fresh ASB status reports `on_off_status: false` and `asb_version_number: "0000"`. Other recent false on/off values mean the printer Needs attention. Delayed or unavailable monitoring describes Star Fleet's check freshness, not the printer's connection state. Open a device below for its ASB change history.</p>
  </section>;
}

function asbHighlights(status: AsbStatus) {
  const fields = [status.paperEnd, status.paperNearEnd, status.coverStatus, status.paperJamError, status.autoCutterError, status.unrecoverableError, status.highTempStopping, status.holdPrintStatus, status.cleaningNotification, status.partsReplacementNotification];
  if (fields.every(value => value === null)) return 'Status flags unavailable';
  const flags = [
    status.onOffStatus === false && status.asbVersionNumber === '0000' && 'SMCS connection lost',
    status.paperEnd && 'Paper out', status.paperNearEnd && 'Paper near end', status.coverStatus && 'Cover open',
    status.paperJamError && 'Paper jam', status.autoCutterError && 'Cutter error',
    status.unrecoverableError && 'Unrecoverable error', status.highTempStopping && 'High temperature stop',
    status.holdPrintStatus && 'Hold print', status.cleaningNotification && 'Cleaning required',
    status.partsReplacementNotification && 'Parts replacement'
  ].filter((value): value is string => Boolean(value));
  return flags.length ? flags.join(' · ') : 'No reported attention flags';
}

export default function App() {
  const auth = useAuth();
  const [organizations, setOrganizations] = useState<Organization[]>([]);
  const [selected, setSelected] = useState('');
  const [locations, setLocations] = useState<Location[]>([]);
  const [stations, setStations] = useState<PrinterStation[]>([]);
  const [stationDrafts, setStationDrafts] = useState<Record<string, string>>({});
  const [auditEvents, setAuditEvents] = useState<AuditEvent[]>([]);
  const [devices, setDevices] = useState<ManagedDevice[]>([]);
  const [alerts, setAlerts] = useState<MonitoringAlert[]>([]);
  const [alertState, setAlertState] = useState<'' | MonitoringAlert['state']>('');
  const [registrations, setRegistrations] = useState<DeviceRegistration[]>([]);
  const [configurations, setConfigurations] = useState<StarConfiguration[]>([]);
  const [members, setMembers] = useState<OrganizationMember[]>([]);
  const [invitations, setInvitations] = useState<Invitation[]>([]);
  const [orgName, setOrgName] = useState('');
  const [locationName, setLocationName] = useState('');
  const [timeZone, setTimeZone] = useState('');
  const [deviceSerialNumber, setDeviceSerialNumber] = useState('');
  const [registrationLocation, setRegistrationLocation] = useState('');
  const [registrationStation, setRegistrationStation] = useState('');
  const [registrationUsesInlineScf, setRegistrationUsesInlineScf] = useState(false);
  const [oneTimeScfDraft, setOneTimeScfDraft] = useState<OneTimeScfDraft>(defaultOneTimeScfDraft);
  const [configurationName, setConfigurationName] = useState('');
  const [configurationFile, setConfigurationFile] = useState<File | null>(null);
  const [configurationStation, setConfigurationStation] = useState('');
  const [inviteEmail, setInviteEmail] = useState('');
  const [inviteRole, setInviteRole] = useState('OrgOperator');
  const [inviteLink, setInviteLink] = useState('');
  const [isPlatformAdmin, setIsPlatformAdmin] = useState(false);
  const [platformView, setPlatformView] = useState(false);
  const [platformOverview, setPlatformOverview] = useState<PlatformOverview | null>(null);
  const [upstreamDevices, setUpstreamDevices] = useState<UpstreamDevice[]>([]);
  const [smcsConnection, setSmcsConnection] = useState<SmcsConnection | null>(null);
  const [asbHistory, setAsbHistory] = useState<Record<string, AsbStatus[]>>({});
  const [loadingHistory, setLoadingHistory] = useState<Record<string, boolean>>({});
  const [assignmentOrganization, setAssignmentOrganization] = useState('');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const current = organizations.find(org => org.id === selected);
  const openAlertCount = alerts.filter(alert => alert.state !== 'Resolved').length;
  const locationStations = stations.filter(station => station.locationId === registrationLocation);
  const selectedStation = stations.find(station => station.id === registrationStation);
  const configurationTargetStation = stations.find(station => station.id === configurationStation);

  const refreshOrganizations = useCallback(async () => {
    if (auth.configured && !auth.user) { setOrganizations([]); setSelected(''); setLoading(false); return; }
    const items = await api.organizations();
    setOrganizations(items);
    if (!selected && items.length) setSelected(items[0].id);
    if (selected && !items.some(item => item.id === selected)) setSelected(items[0]?.id ?? '');
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!auth.ready) return;
    if (auth.configured && !auth.user) { setLoading(false); return; }
    refreshOrganizations().catch(err => setError(err.message)).finally(() => setLoading(false));
  }, [auth.ready, auth.configured, auth.user, refreshOrganizations]);

  useEffect(() => {
    if (auth.configured && !auth.user) { setLocations([]); setAuditEvents([]); return; }
    if (!selected) { setLocations([]); setAuditEvents([]); return; }
    api.locations(selected).then(setLocations).catch(err => setError(err.message));
    api.auditEvents(selected).then(setAuditEvents).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user) || locations.length === 0) { setStations([]); return; }
    Promise.all(locations.map(location => api.stations(selected, location.id)))
      .then(groups => setStations(groups.flat()))
      .catch(err => setError(err.message));
  }, [auth.configured, auth.user, locations, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setDevices([]); return; }
    api.devices(selected).then(setDevices).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setAlerts([]); return; }
    api.alerts(selected, alertState || undefined).then(setAlerts).catch(err => setError(err.message));
  }, [alertState, auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setRegistrations([]); return; }
    api.deviceRegistrations(selected).then(setRegistrations).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setConfigurations([]); return; }
    api.configurations(selected).then(setConfigurations).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    setRegistrationLocation('');
    setRegistrationStation('');
    setConfigurationStation('');
  }, [selected]);

  useEffect(() => {
    if (!locationStations.some(station => station.id === registrationStation))
      setRegistrationStation(locationStations.length === 1 ? locationStations[0].id : '');
  }, [locationStations, registrationStation]);

  const hasActiveRegistration = registrations.some(x => x.status === 'Starting' || x.status === 'Pending');
  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) return;
    const refreshDevices = () => {
      if (document.visibilityState !== 'visible') return;
      api.devices(selected).then(setDevices).catch(err => setError(err.message));
      api.alerts(selected, alertState || undefined).then(setAlerts).catch(err => setError(err.message));
    };
    const timer = window.setInterval(refreshDevices, 60_000);
    window.addEventListener('focus', refreshDevices);
    return () => {
      window.clearInterval(timer);
      window.removeEventListener('focus', refreshDevices);
    };
  }, [alertState, auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || !hasActiveRegistration || (auth.configured && !auth.user)) return;
    const timer = window.setInterval(() => {
      api.deviceRegistrations(selected).then(setRegistrations).catch(err => setError(err.message));
      api.devices(selected).then(setDevices).catch(err => setError(err.message));
      api.alerts(selected, alertState || undefined).then(setAlerts).catch(err => setError(err.message));
    }, 2500);
    return () => window.clearInterval(timer);
  }, [alertState, auth.configured, auth.user, hasActiveRegistration, selected]);

  useEffect(() => {
    if (!auth.ready || (auth.configured && !auth.user)) { setIsPlatformAdmin(false); return; }
    api.platformAccess().then(result => setIsPlatformAdmin(result.isPlatformAdmin)).catch(() => setIsPlatformAdmin(false));
  }, [auth.ready, auth.configured, auth.user]);

  useEffect(() => {
    if (!platformView || !isPlatformAdmin) return;
    api.platformOverview().then(result => {
      setPlatformOverview(result);
      setAssignmentOrganization(current => current || result.organizations[0]?.id || '');
    }).catch(err => setError(err.message));
    api.upstreamDevices().then(setUpstreamDevices).catch(err => setError(err.message));
    api.smcsStatus().then(setSmcsConnection).catch(err => setError(err.message));
  }, [platformView, isPlatformAdmin]);

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    const smcsResult = params.get('smcs');
    if (!smcsResult) return;
    setError(smcsResult === 'connected' ? 'SMCS account connected successfully.' : 'SMCS connection could not be completed. Check the client ID, callback URI, and server configuration, then try again.');
    window.history.replaceState({}, document.title, window.location.pathname + window.location.hash);
  }, []);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setMembers([]); setInvitations([]); return; }
    api.members(selected).then(setMembers).catch(err => setError(err.message));
    if (current?.role === 'OrgOwner' || current?.role === 'OrgAdmin')
      api.invitations(selected).then(setInvitations).catch(err => setError(err.message));
    else setInvitations([]);
  }, [auth.configured, auth.user, current?.role, selected]);

  useEffect(() => {
    if (!auth.ready || (auth.configured && !auth.user)) return;
    const params = new URLSearchParams(window.location.hash.slice(1));
    const token = params.get('invite');
    const organizationId = params.get('organization');
    if (!token || !organizationId) return;
    api.acceptInvitation(organizationId, token).then(result => {
      setSelected(result.organizationId);
      setError('Invitation accepted. You now have access to the organization.');
    }).catch(err => setError((err as Error).message)).finally(() => {
      window.history.replaceState({}, document.title, window.location.pathname + window.location.search);
    });
  }, [auth.ready, auth.configured, auth.user]);

  async function createOrganization(event: FormEvent) {
    event.preventDefault(); setBusy(true); setError('');
    try {
      const created = await api.createOrganization(orgName);
      setOrganizations(items => [...items, created]); setSelected(created.id); setOrgName('');
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function createLocation(event: FormEvent) {
    event.preventDefault(); if (!selected) return;
    setBusy(true); setError('');
    try {
      const created = await api.createLocation(selected, locationName, timeZone);
      setLocations(items => [...items, created].sort((a, b) => a.name.localeCompare(b.name)));
      setAuditEvents(await api.auditEvents(selected));
      setLocationName(''); setTimeZone('');
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function editLocation(location: Location) {
    if (!selected) return;
    const name = window.prompt('Location name', location.name);
    if (name === null) return;
    const timeZoneValue = window.prompt('Time zone (leave blank to clear)', location.timeZone || '');
    if (timeZoneValue === null) return;
    try {
      const updated = await api.updateLocation(selected, location.id, name, timeZoneValue.trim() || null);
      setLocations(items => items.map(item => item.id === updated.id ? updated : item).sort((a, b) => a.name.localeCompare(b.name)));
      setAuditEvents(await api.auditEvents(selected));
    } catch (err) { setError((err as Error).message); }
  }

  async function deleteLocation(location: Location) {
    if (!selected || !window.confirm(`Delete ${location.name}? Devices assigned there must be moved first.`)) return;
    try {
      await api.deleteLocation(selected, location.id);
      setLocations(items => items.filter(item => item.id !== location.id));
      setAuditEvents(await api.auditEvents(selected));
    } catch (err) { setError((err as Error).message); }
  }

  async function startDeviceRegistration(event: FormEvent) {
    event.preventDefault(); if (!selected) return;
    if (registrationLocation && !registrationStation) {
      setError('Choose the printer station for this registration.');
      return;
    }
    if (registrationStation && !selectedStation?.configuration && !registrationUsesInlineScf) {
      setError('Upload a configuration for this station or build a one-time SCF for this printer.');
      return;
    }
    if (registrationUsesInlineScf) {
      const pollingTime = Number(oneTimeScfDraft.pollingTime);
      if (!Number.isInteger(pollingTime) || (pollingTime !== -1 && (pollingTime < 1 || pollingTime > 7200))) {
        setError('CloudPRNT polling time must be -1 or a whole number from 1 to 7200 seconds.');
        return;
      }
    }
    setBusy(true); setError('');
    try {
      const starConfiguration = registrationUsesInlineScf ? buildOneTimeScf(oneTimeScfDraft) : null;
      await api.startDeviceRegistration(selected, deviceSerialNumber, registrationLocation || null,
        registrationUsesInlineScf ? null : selectedStation?.configuration?.id ?? null,
        registrationStation || null, starConfiguration);
      setDeviceSerialNumber('');
      setRegistrationUsesInlineScf(false);
      setOneTimeScfDraft(defaultOneTimeScfDraft);
      setRegistrations(await api.deviceRegistrations(selected));
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function createConfiguration(event: FormEvent) {
    event.preventDefault(); if (!selected || !configurationFile || !configurationStation) return;
    setBusy(true); setError('');
    try {
      await api.createConfiguration(selected, configurationName, configurationFile.name, await configurationFile.text(), configurationStation);
      setConfigurationName(''); setConfigurationFile(null);
      const input = document.getElementById('configuration-file') as HTMLInputElement | null;
      if (input) input.value = '';
      setConfigurations(await api.configurations(selected));
      setStations((await Promise.all(locations.map(location => api.stations(selected, location.id)))).flat());
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function removeConfiguration(configuration: StarConfiguration) {
    if (!selected || !window.confirm(`Remove ${configuration.name} from Star Fleet? This deletes only Star Fleet's local record. The configuration will remain in Star Easy Deployment, and printers already registered with it will not change.`)) return;
    setBusy(true); setError('');
    try {
      await api.deleteConfiguration(selected, configuration.id);
      setConfigurations(await api.configurations(selected));
      setStations((await Promise.all(locations.map(location => api.stations(selected, location.id)))).flat());
      setAuditEvents(await api.auditEvents(selected));
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function createStation(event: FormEvent, location: Location) {
    event.preventDefault(); if (!selected) return;
    const name = stationDrafts[location.id]?.trim();
    if (!name) return;
    setBusy(true); setError('');
    try {
      const created = await api.createStation(selected, location.id, name);
      setStations(items => [...items, created].sort((a, b) => a.name.localeCompare(b.name)));
      setStationDrafts(current => ({ ...current, [location.id]: '' }));
      setAuditEvents(await api.auditEvents(selected));
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function editStation(station: PrinterStation) {
    if (!selected) return;
    const name = window.prompt('Station name', station.name);
    if (name === null) return;
    try {
      const updated = await api.updateStation(selected, station.locationId, station.id, name);
      setStations(items => items.map(item => item.id === station.id ? updated : item));
    } catch (err) { setError((err as Error).message); }
  }

  async function deleteStation(station: PrinterStation) {
    if (!selected || !window.confirm(`Delete the ${station.name} station? It must not have a configuration or devices.`)) return;
    try {
      await api.deleteStation(selected, station.locationId, station.id);
      setStations(items => items.filter(item => item.id !== station.id));
      if (registrationStation === station.id) setRegistrationStation('');
    } catch (err) { setError((err as Error).message); }
  }

  async function inviteMember(event: FormEvent) {
    event.preventDefault(); if (!selected) return;
    setBusy(true); setError(''); setInviteLink('');
    try {
      const invite = await api.inviteMember(selected, inviteEmail, inviteRole);
      setInvitations(items => [invite, ...items]);
      setInviteLink(`${window.location.origin}/#invite=${encodeURIComponent(invite.inviteToken)}&organization=${selected}`);
      setInviteEmail('');
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function revokeInvitation(invitationId: string) {
    if (!selected) return;
    try { await api.revokeInvitation(selected, invitationId); setInvitations(items => items.filter(x => x.id !== invitationId)); }
    catch (err) { setError((err as Error).message); }
  }

  async function changeMemberRole(member: OrganizationMember, role: string) {
    if (!selected) return;
    try {
      if (role === 'OrgOwner') await api.transferOwnership(selected, member.userId);
      else await api.updateMemberRole(selected, member.userId, role);
      setMembers(await api.members(selected));
      await refreshOrganizations();
    } catch (err) { setError((err as Error).message); }
  }

  async function suspendMember(member: OrganizationMember) {
    if (!selected) return;
    try { await api.suspendMember(selected, member.userId); setMembers(await api.members(selected)); }
    catch (err) { setError((err as Error).message); }
  }

  async function changeDeviceLocation(device: ManagedDevice, locationId: string) {
    if (!selected) return;
    try {
      await api.setDeviceLocation(selected, device.id, locationId || null);
      setDevices(await api.devices(selected));
    } catch (err) { setError((err as Error).message); }
  }

  async function changeDeviceStation(device: ManagedDevice, stationId: string) {
    if (!selected) return;
    try {
      await api.setDeviceStation(selected, device.id, stationId || null);
      setDevices(await api.devices(selected));
    } catch (err) { setError((err as Error).message); }
  }

  async function removeManagedDevice(device: ManagedDevice) {
    if (!selected) return;
    try { await api.removeDevice(selected, device.id); setDevices(items => items.filter(x => x.id !== device.id)); }
    catch (err) { setError((err as Error).message); }
  }

  async function assignUpstreamDevice(device: UpstreamDevice) {
    if (!assignmentOrganization) return;
    try {
      await api.assignDevice(assignmentOrganization, device.deviceId);
      const [overview, upstream] = await Promise.all([api.platformOverview(), api.upstreamDevices()]);
      setPlatformOverview(overview); setUpstreamDevices(upstream);
    } catch (err) { setError((err as Error).message); }
  }

  async function connectSmcs() {
    try {
      const { authorizationUrl } = await api.smcsConnect();
      window.location.assign(authorizationUrl);
    } catch (err) { setError((err as Error).message); }
  }

  async function loadAsbHistory(device: ManagedDevice) {
    if (!selected) return;
    setLoadingHistory(current => ({ ...current, [device.id]: true }));
    try {
      const response = await api.refreshAsbStatus(selected, device.id);
      setAsbHistory(current => ({ ...current, [device.id]: response.history }));
      const [updatedDevices, updatedAlerts] = await Promise.all([api.devices(selected), api.alerts(selected, alertState || undefined)]);
      setDevices(updatedDevices); setAlerts(updatedAlerts);
    } catch (err) { setError((err as Error).message); }
    finally { setLoadingHistory(current => ({ ...current, [device.id]: false })); }
  }

  async function acknowledgeMonitoringAlert(alert: MonitoringAlert) {
    if (!selected) return;
    try {
      await api.acknowledgeAlert(selected, alert.id);
      const [updatedAlerts, updatedAudit] = await Promise.all([api.alerts(selected, alertState || undefined), api.auditEvents(selected)]);
      setAlerts(updatedAlerts); setAuditEvents(updatedAudit);
    } catch (err) { setError((err as Error).message); }
  }

  if (!auth.ready) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Loading your session…</h1></section></div>;
  if (!auth.configured && !import.meta.env.DEV) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Sign-in is not configured</h1><p>Set the OIDC authority and client ID for this deployment before opening the customer portal.</p></section></div>;
  if (auth.configured && !auth.user) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><div className="eyebrow">STAR FLEET</div><h1>Manage your printer fleet</h1><p>Sign in to your workspace or create an account to set up your organization.</p><button className="primary-button auth-action" onClick={() => void auth.signIn()}>Sign in</button><button className="secondary-button auth-action" onClick={auth.signUp}>Create an account</button></section></div>;

  const displayName = auth.user?.profile.name || auth.user?.profile.email || 'Customer user';

  if (platformView && isPlatformAdmin) return <div className="shell"><aside className="sidebar"><div className="brand"><div className="brand-mark">SF</div><span>star fleet</span></div><div className="workspace-label">PLATFORM</div><nav><button className="nav-item" onClick={() => setPlatformView(false)}>← Customer workspace</button></nav></aside><main className="main-content platform-content"><header className="topbar"><div className="breadcrumb">Platform <span>/</span> <strong>Overview</strong></div><div className="profile"><span className="avatar">{initials(displayName)}</span><div><strong>{displayName}</strong><small>Platform administrator</small></div>{auth.configured && <button className="text-button" onClick={() => void auth.signOut()}>Sign out</button>}</div></header><section className="page-heading"><div><div className="eyebrow">PLATFORM OWNER</div><h1>Customer accounts</h1><p>Review platform tenants and assign devices from the shared Star account.</p></div></section>{error && <div className="alert" role="alert"><span>Something needs attention</span><p>{error}</p><button onClick={() => setError('')} aria-label="Dismiss error">×</button></div>}<section className="panel admin-panel"><div className="panel-heading"><div><h2>Shared SMCS connection</h2><p>One platform-owned Star account supplies read-only printer status to customer workspaces.</p></div><span className="role-pill">{smcsConnection?.status ?? 'Loading'}</span></div><p className="state">{smcsConnection?.lastSuccessfulCallAt ? `Last successful Star API call: ${new Date(smcsConnection.lastSuccessfulCallAt).toLocaleString()}` : 'No successful Star API call recorded yet.'}</p><button className="primary-button" onClick={() => void connectSmcs()}>{smcsConnection?.status === 'Connected' ? 'Reconnect SMCS account' : 'Connect SMCS account'}</button></section><div className="summary-grid"><article className="summary-card"><span className="summary-icon violet">▦</span><div><small>Customer organizations</small><strong>{platformOverview?.organizationCount ?? '—'}</strong></div></article><article className="summary-card"><span className="summary-icon blue">▣</span><div><small>Star account devices</small><strong>{upstreamDevices.length}</strong></div></article><article className="summary-card"><span className="summary-icon mint">○</span><div><small>Unassigned devices</small><strong>{upstreamDevices.filter(x => !x.assignedOrganizationId).length}</strong></div></article></div><section className="panel admin-panel"><div className="panel-heading"><div><h2>Organizations</h2><p>Customer workspaces registered in Star Fleet.</p></div></div>{platformOverview ? <div className="admin-org-list">{platformOverview.organizations.map(org => <div className="admin-org-row" key={org.id}><div><strong>{org.name}</strong><small>{org.memberCount} members · {org.locationCount} locations</small></div><span>{new Date(org.createdAt).toLocaleDateString()}</span></div>)}</div> : <div className="state">Loading customer accounts…</div>}</section><section className="panel admin-panel"><div className="panel-heading"><div><h2>Star Printer Manager inventory</h2><p>Inventory is read from the platform's shared Star account. Assignment links a device to one customer.</p></div><span className="count-pill">{upstreamDevices.length}</span></div><div className="create-form"><label htmlFor="assignment-org">Assign unassigned device to</label><select id="assignment-org" value={assignmentOrganization} onChange={e => setAssignmentOrganization(e.target.value)}><option value="">Select an organization</option>{platformOverview?.organizations.map(org => <option key={org.id} value={org.id}>{org.name}</option>)}</select></div><div className="admin-device-list">{upstreamDevices.map(device => <div className="admin-device-row" key={device.deviceId}><div><strong>{device.deviceName || device.productName || device.serialNumber || device.deviceId}</strong><small>{device.serialNumber || 'Serial unavailable'} · {device.productType || device.productName || 'Star device'} · {device.owned ? 'owned' : 'not owned'} / {device.active ? 'enabled' : 'disabled'}</small></div>{device.assignedOrganizationId ? <span className="role-pill">{device.assignedOrganizationName}</span> : <button className="primary-button" disabled={!assignmentOrganization} onClick={() => void assignUpstreamDevice(device)}>Assign</button>}</div>)}{upstreamDevices.length === 0 && <div className="state">No inventory returned. Connect the shared SMCS account to load Star device inventory.</div>}</div></section><footer className="footer"><span>Star Fleet <span className="dot">·</span> Platform administration</span><span>Device assignment does not register a printer in Star Cloud.</span></footer></main></div>;

  return <div className="shell">
    <aside className="sidebar">
      <div className="brand"><div className="brand-mark">SF</div><span>star fleet</span></div>
      <div className="workspace-label">WORKSPACE</div>
      <nav aria-label="Main navigation">
        <a className="nav-item active" href="#organizations"><span className="nav-icon">▦</span>Organizations</a>
        <a className="nav-item" href="#locations"><span className="nav-icon">⌖</span>Locations</a>
        <a className="nav-item" href="#configurations"><span className="nav-icon">⚙</span>Configurations</a>
        <a className="nav-item" href="#devices"><span className="nav-icon">▣</span>Devices</a>
        <a className="nav-item" href="#alerts"><span className="nav-icon">!</span>Alerts{openAlertCount > 0 && <span className="nav-count">{openAlertCount}</span>}</a>
        <a className="nav-item" href="#team"><span className="nav-icon">♧</span>Team</a>
        {isPlatformAdmin && <button className="nav-item" onClick={() => setPlatformView(true)}><span className="nav-icon">⚙</span>Platform owner</button>}
      </nav>
      <div className="sidebar-bottom"><div className="help-icon">✓</div><div><strong>Phase 1 foundation</strong><small>Tenant setup</small></div></div>
    </aside>

    <main className="main-content" id="organizations">
      <header className="topbar"><div className="breadcrumb">Workspace <span>/</span> <strong>Organizations</strong></div><div className="profile"><span className="avatar">{initials(displayName)}</span><div><strong>{displayName}</strong><small>{auth.configured ? 'Customer account' : 'Development session'}</small></div>{auth.configured && <button className="text-button" onClick={() => void auth.signOut()}>Sign out</button>}</div></header>
      <section className="page-heading"><div><div className="eyebrow">YOUR WORKSPACE</div><h1>{organizations.length === 0 && !loading ? 'Set up your organization' : 'Organizations'}</h1><p>{organizations.length === 0 && !loading ? 'Create your organization to get started. You will be its owner.' : 'Manage the organizations you belong to and their physical locations.'}</p></div>{!auth.configured && <span className="dev-badge"><i /> LOCAL DEVELOPMENT</span>}</section>
      {error && <div className="alert" role="alert"><span>Something needs attention</span><p>{error}</p><button onClick={() => setError('')} aria-label="Dismiss error">×</button></div>}
      <div className="summary-grid">
        <article className="summary-card"><span className="summary-icon violet">▦</span><div><small>Organizations</small><strong>{organizations.length}</strong></div><span className="card-hint">in your workspace</span></article>
        <article className="summary-card"><span className="summary-icon blue">⌖</span><div><small>Locations</small><strong>{locations.length}</strong></div><span className="card-hint">in selected organization</span></article>
        <article className="summary-card"><span className="summary-icon mint">♧</span><div><small>Your access</small><strong className="role-value">{current?.role ?? '—'}</strong></div><span className="card-hint">organization role</span></article>
      </div>
      <FleetStatusChart devices={devices} />
      <div className="content-grid">
        <section className="panel organization-panel">
          <div className="panel-heading"><div><h2>Your organizations</h2><p>Choose a workspace to manage its locations.</p></div><span className="count-pill">{organizations.length}</span></div>
          {loading ? <div className="state">Loading organizations…</div> : organizations.length === 0 ? <div className="empty-state"><div className="empty-art">▦</div><h3>Start with your organization</h3><p>Create your workspace. Your account will become its owner, and only members you add will be able to access it.</p></div> : <div className="org-list">{organizations.map(org => <button key={org.id} className={`org-row ${selected === org.id ? 'selected' : ''}`} onClick={() => setSelected(org.id)}><span className="org-avatar">{initials(org.name)}</span><span className="org-copy"><strong>{org.name}</strong><small>{org.role}</small></span><span className="row-arrow">›</span></button>)}</div>}
          <form className="create-form" onSubmit={createOrganization}><label htmlFor="org-name">{organizations.length ? 'Create another organization' : 'Organization name'}</label><div className="field-row"><input id="org-name" value={orgName} onChange={e => setOrgName(e.target.value)} placeholder="e.g. Northstar Retail" maxLength={120} required /><button className="primary-button" disabled={busy}>Create</button></div></form>
        </section>
        <section className="panel location-panel" id="locations">
          <div className="panel-heading"><div><h2>Locations</h2><p>{current ? `Physical sites managed by ${current.name}.` : 'Select an organization to view its sites.'}</p></div><span className="count-pill">{locations.length}</span></div>
      {!current ? <div className="state">Choose an organization to get started.</div> : locations.length === 0 ? <div className="empty-state compact"><div className="empty-art pin">⌖</div><h3>No locations yet</h3><p>Add a store, office, or service site to organize your fleet.</p></div> : <div className="location-list">{locations.map(location => <div className="location-row station-location-row" key={location.id}><span className="location-icon">⌖</span><div className="location-main"><strong>{location.name}</strong><small>{location.timeZone || 'Time zone not set'}</small><div className="station-list"><strong>Stations</strong>{stations.filter(station => station.locationId === location.id).map(station => <div className="station-chip" key={station.id}><span>{station.name}{station.configuration ? ` · ${station.configuration.name}` : ' · setup needed'}</span>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator') && <><button className="link-button" onClick={() => void editStation(station)}>Rename</button><button className="link-button danger" onClick={() => void deleteStation(station)}>Delete</button></>}</div>)}{(current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator') && <form className="station-create-form" onSubmit={event => void createStation(event, location)}><input aria-label={`New station at ${location.name}`} value={stationDrafts[location.id] ?? ''} onChange={event => setStationDrafts(current => ({ ...current, [location.id]: event.target.value }))} placeholder="Station name (e.g. Kitchen, Pickup, Prep)" maxLength={120} required /><button className="secondary-button" disabled={busy}>Add station</button></form>}</div></div>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin') && <><button className="link-button" onClick={() => void editLocation(location)}>Edit</button><button className="link-button danger" onClick={() => void deleteLocation(location)}>Delete</button></>}</div>)}</div>}
          <form className="create-form" onSubmit={createLocation}><label htmlFor="location-name">Add a location</label><div className="field-row"><input id="location-name" value={locationName} onChange={e => setLocationName(e.target.value)} placeholder="Location name" maxLength={120} required disabled={!current} /><button className="secondary-button" disabled={busy || !current}>Add location</button></div><input className="timezone-input" value={timeZone} onChange={e => setTimeZone(e.target.value)} placeholder="Time zone (optional), e.g. America/New_York" disabled={!current} /></form>
        </section>
        <section className="panel team-panel" id="team">
          <div className="panel-heading"><div><h2>Team</h2><p>{current ? `People with access to ${current.name}.` : 'Select an organization to manage its team.'}</p></div><span className="count-pill">{members.length}</span></div>
          {!current ? <div className="state">Choose an organization to view its team.</div> : members.length === 0 ? <div className="state">No team members found.</div> : <div className="member-list">{members.map(member => <div className="member-row" key={member.userId}><div className="member-avatar">{initials(member.name || member.email || 'Member')}</div><div className="member-copy"><strong>{member.name || member.email || `Member ${member.userId.slice(0, 8)}`}{member.isCurrentUser ? ' (you)' : ''}</strong><small>{member.email || member.userId.slice(0, 8)} · {member.status}</small></div>{member.role === 'OrgOwner' ? <span className="role-pill">Owner</span> : current.role === 'OrgAdmin' && member.role === 'OrgAdmin' ? <span className="role-pill">Admin</span> : current.role === 'OrgOwner' || current.role === 'OrgAdmin' ? <><select aria-label={`Role for ${member.name || member.email || 'member'}`} value={member.role} onChange={e => void changeMemberRole(member, e.target.value)}>{current.role === 'OrgOwner' && <option value="OrgAdmin">Admin</option>}<option value="OrgOperator">Operator</option><option value="OrgViewer">Viewer</option>{current.role === 'OrgOwner' && <option value="OrgOwner">Transfer ownership</option>}</select>{!member.isCurrentUser && <button className="link-button danger" onClick={() => void suspendMember(member)}>Remove</button>}</> : <span className="role-pill">{member.role.replace('Org','')}</span>}</div>)}</div>}
          {current && (current.role === 'OrgOwner' || current.role === 'OrgAdmin') && <>
            <form className="create-form invite-form" onSubmit={inviteMember}><label htmlFor="invite-email">Invite a teammate</label><div className="field-row"><input id="invite-email" type="email" value={inviteEmail} onChange={e => setInviteEmail(e.target.value)} placeholder="name@company.com" required /><select value={inviteRole} onChange={e => setInviteRole(e.target.value)}><option value="OrgOperator">Operator</option><option value="OrgViewer">Viewer</option>{current.role === 'OrgOwner' && <option value="OrgAdmin">Admin</option>}</select><button className="primary-button" disabled={busy}>Create invite</button></div>{inviteLink && <div className="invite-created"><span>Invite created. Share this link with the invited email address.</span><button type="button" className="link-button" onClick={() => void navigator.clipboard.writeText(inviteLink)}>Copy invite link</button><code>{inviteLink}</code></div>}</form>
            {invitations.length > 0 && <div className="pending-invites"><h3>Pending invitations</h3>{invitations.map(invite => <div className="invite-row" key={invite.id}><span>{invite.email}<small>{invite.role.replace('Org','')} · expires {new Date(invite.expiresAt).toLocaleDateString()}</small></span><button className="link-button danger" onClick={() => void revokeInvitation(invite.id)}>Revoke</button></div>)}</div>}
          </>}
        </section>
        <section className="panel team-panel" id="configurations">
          <div className="panel-heading"><div><h2>Star Configurations</h2><p>{current ? `Reusable printer setup profiles for ${current.name}.` : 'Select an organization to manage its printer configurations.'}</p></div><span className="count-pill">{configurations.length}</span></div>
          {!current ? <div className="state">Choose an organization to view its configurations.</div> : configurations.length === 0 ? <div className="empty-state compact"><div className="empty-art">⚙</div><h3>No configurations saved</h3><p>Create a station under a location, then upload its printer setup here.</p></div> : <div className="admin-device-list">{configurations.map(configuration => <div className="configuration-row" key={configuration.id}><div className="configuration-summary"><strong>{configuration.name}</strong><small>{configuration.fileName}</small><small>{configuration.station ? `${configuration.station.locationName} / ${configuration.station.name}` : 'Not assigned to a printer station'}</small></div>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator') && <button className="link-button danger" disabled={busy} onClick={() => void removeConfiguration(configuration)}>Remove from Star Fleet</button>}</div>)}</div>}
          {current && (current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator') && <form className="create-form configuration-form" onSubmit={createConfiguration}><label htmlFor="configuration-name">Upload a station configuration</label><div className="field-row"><input id="configuration-name" value={configurationName} onChange={e => setConfigurationName(e.target.value)} placeholder="Setup name" maxLength={120} required /><select aria-label="Station for configuration" value={configurationStation} onChange={e => { const station = stations.find(item => item.id === e.target.value); setConfigurationStation(e.target.value); if (station?.configuration) setConfigurationName(station.configuration.name); }} required><option value="">Choose a station</option>{locations.map(location => <optgroup key={location.id} label={location.name}>{stations.filter(station => station.locationId === location.id).map(station => <option key={station.id} value={station.id}>{station.name}{station.configuration ? ' · replace setup' : ''}</option>)}</optgroup>)}</select><input id="configuration-file" type="file" accept=".json,.scf,application/json" onChange={e => setConfigurationFile(e.target.files?.[0] ?? null)} required /><button className="primary-button" disabled={busy || !configurationFile || !configurationStation}>{configurationTargetStation?.configuration ? 'Replace setup' : 'Upload'}</button></div><small>Each station has its own configuration. Replacing it updates the setup used by new registrations; existing printers are unchanged. The SCF is sent to Star and not stored in Star Fleet because it may contain Wi-Fi or printer passwords. Re-upload a file for another station if it needs the same setup.</small></form>}
        </section>
        <section className="panel team-panel alerts-panel" id="alerts">
          <div className="panel-heading"><div><h2>Printer alerts</h2><p>{current ? `Status conditions reported for ${current.name}.` : 'Select an organization to view its alerts.'}</p></div><select aria-label="Filter printer alerts" value={alertState} onChange={e => setAlertState(e.target.value as '' | MonitoringAlert['state'])}><option value="">Active and recent</option><option value="Open">Open</option><option value="Acknowledged">Acknowledged</option><option value="Resolved">Resolved</option></select><span className="count-pill">{openAlertCount} active</span></div>
          {!current ? <div className="state">Choose an organization to view its alerts.</div> : alerts.length === 0 ? <div className="empty-state compact"><div className="empty-art">✓</div><h3>No alerts in this view</h3><p>Star status observations will appear here when a supported condition is reported.</p></div> : <div className="monitoring-alert-list">{alerts.map(alert => {
            const device = devices.find(item => item.id === alert.managedDeviceId);
            const locationName = locations.find(location => location.id === device?.locationId)?.name;
            const stationName = stations.find(station => station.id === device?.stationId)?.name;
            const canAcknowledge = current.role !== 'OrgViewer' && alert.state === 'Open';
            return <article className={`monitoring-alert severity-${alert.severity.toLowerCase()}`} key={alert.id}>
              <div className="monitoring-alert-main"><div className="monitoring-alert-title"><strong>{alert.summary}</strong><span className={`alert-state state-${alert.state.toLowerCase()}`}>{alert.state}</span><span className="alert-severity">{alert.severity}</span></div><p>{device?.deviceName || device?.productName || device?.serialNumber || 'Star printer'}{device?.serialNumber ? ` · ${device.serialNumber}` : ''}{locationName ? ` · ${locationName}` : ''}{stationName ? ` / ${stationName}` : ''}</p><small>First observed {new Date(alert.firstObservedAt).toLocaleString()} · Last reported {new Date(alert.lastObservedAt).toLocaleString()} · {alert.occurrenceCount} observation{alert.occurrenceCount === 1 ? '' : 's'}</small></div>
              {canAcknowledge && <button className="secondary-button" onClick={() => void acknowledgeMonitoringAlert(alert)}>Acknowledge</button>}
            </article>;
          })}</div>}
          <p className="monitoring-note">Alerts are based on Star's latest reported ASB status, not a live connection. A stale observation does not by itself mean the printer needs attention or has lost its SMCS connection. Email notifications are not enabled yet.</p>
        </section>
        <section className="panel team-panel" id="devices">
          <div className="panel-heading"><div><h2>Devices</h2><p>{current ? `Star printers assigned to ${current.name}.` : 'Select an organization to view its devices.'}</p></div>{current && <button className="secondary-button" onClick={() => void api.devices(selected).then(setDevices).catch(err => setError(err.message))}>Refresh status</button>}<span className="count-pill">{devices.length}</span></div>
          {!current ? <div className="state">Choose an organization to view its devices.</div> : devices.length === 0 ? <div className="empty-state compact"><div className="empty-art">▣</div><h3>No devices assigned</h3><p>Your organization will see devices assigned by the platform owner or completed through device registration.</p></div> : <div className="admin-device-list">{devices.map(device => <div className="device-monitor-card" key={device.id}><div className="admin-device-row"><div><strong>{device.deviceName || device.productName || device.serialNumber || 'Star device'}</strong><small>{device.serialNumber || 'Serial unavailable'} · {device.productType || device.productName || 'Star printer'}</small><small>{device.latestStatus ? `Latest Star observation: ${printerState(device.latestStatus)} · ${new Date(device.latestStatus.updatedAt).toLocaleString()}` : 'No Star status observation collected yet.'}</small><small>{device.latestStatus ? asbHighlights(device.latestStatus) : ''}</small><small>{`${device.statusIsStale ? (device.latestStatus ? 'No recent successful Star check' : 'Status unavailable') : 'Last checked'} · ${device.lastStatusCheckedAt ? new Date(device.lastStatusCheckedAt).toLocaleString() : 'not checked yet'}`}</small></div>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin') ? <><select aria-label={`Location for ${device.deviceName || device.serialNumber || 'device'}`} value={device.locationId || ''} onChange={e => void changeDeviceLocation(device, e.target.value)}><option value="">No location</option>{locations.map(location => <option key={location.id} value={location.id}>{location.name}</option>)}</select><select aria-label={`Station for ${device.deviceName || device.serialNumber || 'device'}`} value={device.stationId || ''} onChange={e => void changeDeviceStation(device, e.target.value)}><option value="">No station</option>{stations.filter(station => station.locationId === device.locationId && station.configuration).map(station => <option key={station.id} value={station.id}>{station.name}</option>)}</select><button className="link-button danger" onClick={() => void removeManagedDevice(device)}>Remove</button></> : <span className="role-pill">{stations.find(station => station.id === device.stationId)?.name || locations.find(x => x.id === device.locationId)?.name || 'Unassigned'}</span>}<button className="secondary-button" disabled={loadingHistory[device.id]} onClick={() => void loadAsbHistory(device)}>{loadingHistory[device.id] ? 'Checking…' : 'Refresh status & history'}</button></div>{asbHistory[device.id] && <div className="asb-history"><strong>ASB history · last 24 hours · {asbHistory[device.id].length} observations</strong>{asbHistory[device.id].length === 0 ? <p>Star returned no status changes for this period.</p> : <div className="asb-observations">{[...asbHistory[device.id]].reverse().map((item, index) => <div className="asb-observation" key={`${item.updatedAt}-${index}`}><time>{new Date(item.updatedAt).toLocaleString()}</time><span>Printer state: {printerState(item)}</span>{item.paperEnd && <span className="status-flag">Paper out</span>}{item.paperNearEnd && <span className="status-flag">Paper near end</span>}{item.coverStatus && <span className="status-flag">Cover open</span>}{item.paperJamError && <span className="status-flag">Paper jam</span>}{item.autoCutterError && <span className="status-flag">Cutter error</span>}{item.unrecoverableError && <span className="status-flag">Unrecoverable error</span>}{item.highTempStopping && <span className="status-flag">High temperature stop</span>}{item.holdPrintStatus && <span className="status-flag">Hold print</span>}{item.cleaningNotification && <span className="status-flag">Cleaning required</span>}{item.partsReplacementNotification && <span className="status-flag">Parts replacement</span>}</div>)}</div>}</div>}<DeviceConfigurationEditor organizationId={selected} device={device} canManage={current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator'} /></div>)}</div>}
          {current && (current.role === 'OrgOwner' || current.role === 'OrgAdmin') && <form className="create-form registration-form" onSubmit={startDeviceRegistration}>
            <label htmlFor="device-serial">Register a Star printer</label>
            <div className="field-row"><input id="device-serial" value={deviceSerialNumber} onChange={e => setDeviceSerialNumber(e.target.value)} placeholder="Serial number on the printer" maxLength={100} required /><select aria-label="Assign registration to location" value={registrationLocation} onChange={e => { setRegistrationLocation(e.target.value); setRegistrationStation(''); }}><option value="">No location</option>{locations.map(location => <option key={location.id} value={location.id}>{location.name}</option>)}</select><select aria-label="Printer station" value={registrationStation} onChange={e => setRegistrationStation(e.target.value)} disabled={!registrationLocation || locationStations.length === 0} required={!!registrationLocation}><option value="">{locationStations.length ? 'Choose a station' : 'Create a station first'}</option>{locationStations.map(station => <option key={station.id} value={station.id}>{station.name}{station.configuration ? ` · ${station.configuration.name}` : ' · setup needed'}</option>)}</select><button className="primary-button" disabled={busy}>Start registration</button></div>
            <small>{selectedStation?.configuration && !registrationUsesInlineScf ? `Station setup: ${selectedStation.configuration.name}. ` : 'Choose the station configuration below, or create a one-time SCF for this printer. '}The printer will be registered to the selected station. Follow the printer cover prompts within 30 seconds.</small>
            <label className="scf-mode-toggle"><input type="checkbox" checked={registrationUsesInlineScf} onChange={e => setRegistrationUsesInlineScf(e.target.checked)} /> Configure a one-time SCF for this printer</label>
            {registrationUsesInlineScf && <OneTimeScfBuilder value={oneTimeScfDraft} onChange={setOneTimeScfDraft} />}
          </form>}
          {registrations.length > 0 && <div className="pending-invites"><h3>Registration activity</h3>{registrations.map(registration => <div className="invite-row" key={registration.id}><span><strong>{registration.serialNumber}</strong><small>{registration.status}{registration.prompt ? ` · ${registration.prompt}` : ''}{registration.error ? ` · ${registration.error}` : ''}</small></span>{registration.status === 'Pending' && <span className="role-pill">Waiting for printer</span>}</div>)}</div>}
        </section>
        <section className="panel team-panel" id="activity">
          <div className="panel-heading"><div><h2>Recent activity</h2><p>Latest recorded changes in this organization.</p></div><span className="count-pill">{auditEvents.length}</span></div>
          {!current ? <div className="state">Choose an organization to view its activity.</div> : auditEvents.length === 0 ? <div className="state">No recorded activity yet.</div> : <div className="member-list">{auditEvents.map(event => <div className="member-row" key={event.id}><div className="member-avatar">✓</div><div className="member-copy"><strong>{event.action.replaceAll('.', ' ')}</strong><small>{event.targetType}{event.targetId ? ` · ${event.targetId.slice(0, 8)}` : ''} · {new Date(event.occurredAt).toLocaleString()}</small></div></div>)}</div>}
        </section>
      </div>
      <footer className="footer"><span>Star Fleet <span className="dot">·</span> Tenant foundation</span><span>Changes are recorded in the organization audit history.</span></footer>
    </main>
  </div>;
}
