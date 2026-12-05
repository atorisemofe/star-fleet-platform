import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, type AuditEvent, type DeviceRegistration, type Invitation, type Location, type ManagedDevice, type Organization, type OrganizationMember, type PlatformOverview, type StarConfiguration, type UpstreamDevice } from '../api/client';
import { useAuth } from '../auth/AuthProvider';

function initials(name: string) { return name.split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase(); }

export default function App() {
  const auth = useAuth();
  const [organizations, setOrganizations] = useState<Organization[]>([]);
  const [selected, setSelected] = useState('');
  const [locations, setLocations] = useState<Location[]>([]);
  const [auditEvents, setAuditEvents] = useState<AuditEvent[]>([]);
  const [devices, setDevices] = useState<ManagedDevice[]>([]);
  const [registrations, setRegistrations] = useState<DeviceRegistration[]>([]);
  const [configurations, setConfigurations] = useState<StarConfiguration[]>([]);
  const [members, setMembers] = useState<OrganizationMember[]>([]);
  const [invitations, setInvitations] = useState<Invitation[]>([]);
  const [orgName, setOrgName] = useState('');
  const [locationName, setLocationName] = useState('');
  const [timeZone, setTimeZone] = useState('');
  const [deviceSerialNumber, setDeviceSerialNumber] = useState('');
  const [registrationLocation, setRegistrationLocation] = useState('');
  const [configurationName, setConfigurationName] = useState('');
  const [configurationFile, setConfigurationFile] = useState<File | null>(null);
  const [configurationLocationSelections, setConfigurationLocationSelections] = useState<Record<string, string[]>>({});
  const [configurationDefaultSelections, setConfigurationDefaultSelections] = useState<Record<string, string[]>>({});
  const [inviteEmail, setInviteEmail] = useState('');
  const [inviteRole, setInviteRole] = useState('OrgOperator');
  const [inviteLink, setInviteLink] = useState('');
  const [isPlatformAdmin, setIsPlatformAdmin] = useState(false);
  const [platformView, setPlatformView] = useState(false);
  const [platformOverview, setPlatformOverview] = useState<PlatformOverview | null>(null);
  const [upstreamDevices, setUpstreamDevices] = useState<UpstreamDevice[]>([]);
  const [assignmentOrganization, setAssignmentOrganization] = useState('');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const current = organizations.find(org => org.id === selected);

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
    if (!selected || (auth.configured && !auth.user)) { setDevices([]); return; }
    api.devices(selected).then(setDevices).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setRegistrations([]); return; }
    api.deviceRegistrations(selected).then(setRegistrations).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  useEffect(() => {
    if (!selected || (auth.configured && !auth.user)) { setConfigurations([]); return; }
    api.configurations(selected).then(setConfigurations).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

  const hasActiveRegistration = registrations.some(x => x.status === 'Starting' || x.status === 'Pending');
  useEffect(() => {
    if (!selected || !hasActiveRegistration || (auth.configured && !auth.user)) return;
    const timer = window.setInterval(() => {
      api.deviceRegistrations(selected).then(setRegistrations).catch(err => setError(err.message));
      api.devices(selected).then(setDevices).catch(err => setError(err.message));
    }, 2500);
    return () => window.clearInterval(timer);
  }, [auth.configured, auth.user, hasActiveRegistration, selected]);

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
  }, [platformView, isPlatformAdmin]);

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
    setBusy(true); setError('');
    try {
      await api.startDeviceRegistration(selected, deviceSerialNumber, registrationLocation || null);
      setDeviceSerialNumber('');
      setRegistrations(await api.deviceRegistrations(selected));
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function createConfiguration(event: FormEvent) {
    event.preventDefault(); if (!selected || !configurationFile) return;
    setBusy(true); setError('');
    try {
      const saved = await api.createConfiguration(selected, configurationName, configurationFile.name, await configurationFile.text());
      const locationIds = configurationLocationSelections.new || [];
      const defaultLocationIds = (configurationDefaultSelections.new || []).filter(id => locationIds.includes(id));
      setConfigurationName(''); setConfigurationFile(null); setConfigurationLocationSelections(current => ({ ...current, new: [] }));
      setConfigurationDefaultSelections(current => ({ ...current, new: [] }));
      const input = document.getElementById('configuration-file') as HTMLInputElement | null;
      if (input) input.value = '';
      if (locationIds.length) {
        try { await api.setConfigurationLocations(selected, saved.id, locationIds, defaultLocationIds); }
        catch (assignmentError) {
          setConfigurations(await api.configurations(selected));
          throw new Error(`The configuration was uploaded to Star, but its location assignments did not save: ${(assignmentError as Error).message}`);
        }
      }
      setConfigurations(await api.configurations(selected));
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  async function saveConfigurationLocations(configuration: StarConfiguration) {
    if (!selected) return;
    setBusy(true); setError('');
    try {
      await api.setConfigurationLocations(selected, configuration.id,
        configurationLocationSelections[configuration.id] ?? configuration.locations.map(x => x.id),
        configurationDefaultSelections[configuration.id] ?? configuration.locations.filter(x => x.isDefault).map(x => x.id));
      setConfigurations(await api.configurations(selected));
      setConfigurationLocationSelections({}); setConfigurationDefaultSelections({});
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  function toggleLocationSelection(configurationId: string, locationId: string, isDefault: boolean) {
    const configuration = configurations.find(x => x.id === configurationId);
    const assigned = configurationLocationSelections[configurationId] ?? (configurationId === 'new' ? [] : configuration?.locations.map(x => x.id) ?? []);
    const defaults = configurationDefaultSelections[configurationId] ?? (configurationId === 'new' ? [] : configuration?.locations.filter(x => x.isDefault).map(x => x.id) ?? []);
    if (isDefault) {
      const nextDefaults = defaults.includes(locationId) ? defaults.filter(x => x !== locationId) : [...defaults, locationId];
      setConfigurationDefaultSelections(current => ({ ...current, [configurationId]: nextDefaults }));
      if (!defaults.includes(locationId) && !assigned.includes(locationId))
        setConfigurationLocationSelections(current => ({ ...current, [configurationId]: [...assigned, locationId] }));
      return;
    }
    const nextAssigned = assigned.includes(locationId) ? assigned.filter(x => x !== locationId) : [...assigned, locationId];
    setConfigurationLocationSelections(current => ({ ...current, [configurationId]: nextAssigned }));
    if (!nextAssigned.includes(locationId) && defaults.includes(locationId))
      setConfigurationDefaultSelections(current => ({ ...current, [configurationId]: defaults.filter(x => x !== locationId) }));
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

  if (!auth.ready) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Loading your session…</h1></section></div>;
  if (!auth.configured && !import.meta.env.DEV) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Sign-in is not configured</h1><p>Set the OIDC authority and client ID for this deployment before opening the customer portal.</p></section></div>;
  if (auth.configured && !auth.user) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><div className="eyebrow">STAR FLEET</div><h1>Manage your printer fleet</h1><p>Sign in to your workspace or create an account to set up your organization.</p><button className="primary-button auth-action" onClick={() => void auth.signIn()}>Sign in</button><button className="secondary-button auth-action" onClick={auth.signUp}>Create an account</button></section></div>;

  const displayName = auth.user?.profile.name || auth.user?.profile.email || 'Customer user';

  if (platformView && isPlatformAdmin) return <div className="shell"><aside className="sidebar"><div className="brand"><div className="brand-mark">SF</div><span>star fleet</span></div><div className="workspace-label">PLATFORM</div><nav><button className="nav-item" onClick={() => setPlatformView(false)}>← Customer workspace</button></nav></aside><main className="main-content platform-content"><header className="topbar"><div className="breadcrumb">Platform <span>/</span> <strong>Overview</strong></div><div className="profile"><span className="avatar">{initials(displayName)}</span><div><strong>{displayName}</strong><small>Platform administrator</small></div>{auth.configured && <button className="text-button" onClick={() => void auth.signOut()}>Sign out</button>}</div></header><section className="page-heading"><div><div className="eyebrow">PLATFORM OWNER</div><h1>Customer accounts</h1><p>Review platform tenants and assign devices from the shared Star account.</p></div></section>{error && <div className="alert" role="alert"><span>Something needs attention</span><p>{error}</p><button onClick={() => setError('')} aria-label="Dismiss error">×</button></div>}<div className="summary-grid"><article className="summary-card"><span className="summary-icon violet">▦</span><div><small>Customer organizations</small><strong>{platformOverview?.organizationCount ?? '—'}</strong></div></article><article className="summary-card"><span className="summary-icon blue">▣</span><div><small>Star account devices</small><strong>{upstreamDevices.length}</strong></div></article><article className="summary-card"><span className="summary-icon mint">○</span><div><small>Unassigned devices</small><strong>{upstreamDevices.filter(x => !x.assignedOrganizationId).length}</strong></div></article></div><section className="panel admin-panel"><div className="panel-heading"><div><h2>Organizations</h2><p>Customer workspaces registered in Star Fleet.</p></div></div>{platformOverview ? <div className="admin-org-list">{platformOverview.organizations.map(org => <div className="admin-org-row" key={org.id}><div><strong>{org.name}</strong><small>{org.memberCount} members · {org.locationCount} locations</small></div><span>{new Date(org.createdAt).toLocaleDateString()}</span></div>)}</div> : <div className="state">Loading customer accounts…</div>}</section><section className="panel admin-panel"><div className="panel-heading"><div><h2>Star Printer Manager inventory</h2><p>Inventory is read from the platform's shared Star account. Assignment links a device to one customer.</p></div><span className="count-pill">{upstreamDevices.length}</span></div><div className="create-form"><label htmlFor="assignment-org">Assign unassigned device to</label><select id="assignment-org" value={assignmentOrganization} onChange={e => setAssignmentOrganization(e.target.value)}><option value="">Select an organization</option>{platformOverview?.organizations.map(org => <option key={org.id} value={org.id}>{org.name}</option>)}</select></div><div className="admin-device-list">{upstreamDevices.map(device => <div className="admin-device-row" key={device.deviceId}><div><strong>{device.deviceName || device.productName || device.serialNumber || device.deviceId}</strong><small>{device.serialNumber || 'Serial unavailable'} · {device.productType || device.productName || 'Star device'} · {device.owned ? 'owned' : 'not owned'} / {device.active ? 'enabled' : 'disabled'}</small></div>{device.assignedOrganizationId ? <span className="role-pill">{device.assignedOrganizationName}</span> : <button className="primary-button" disabled={!assignmentOrganization} onClick={() => void assignUpstreamDevice(device)}>Assign</button>}</div>)}{upstreamDevices.length === 0 && <div className="state">No inventory returned. Configure the server side Star Printer Manager access token to load devices.</div>}</div></section><footer className="footer"><span>Star Fleet <span className="dot">·</span> Platform administration</span><span>Device assignment does not register a printer in Star Cloud.</span></footer></main></div>;

  return <div className="shell">
    <aside className="sidebar">
      <div className="brand"><div className="brand-mark">SF</div><span>star fleet</span></div>
      <div className="workspace-label">WORKSPACE</div>
      <nav aria-label="Main navigation">
        <a className="nav-item active" href="#organizations"><span className="nav-icon">▦</span>Organizations</a>
        <a className="nav-item" href="#locations"><span className="nav-icon">⌖</span>Locations</a>
        <a className="nav-item" href="#configurations"><span className="nav-icon">⚙</span>Configurations</a>
        <a className="nav-item" href="#devices"><span className="nav-icon">▣</span>Devices</a>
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
      <div className="content-grid">
        <section className="panel organization-panel">
          <div className="panel-heading"><div><h2>Your organizations</h2><p>Choose a workspace to manage its locations.</p></div><span className="count-pill">{organizations.length}</span></div>
          {loading ? <div className="state">Loading organizations…</div> : organizations.length === 0 ? <div className="empty-state"><div className="empty-art">▦</div><h3>Start with your organization</h3><p>Create your workspace. Your account will become its owner, and only members you add will be able to access it.</p></div> : <div className="org-list">{organizations.map(org => <button key={org.id} className={`org-row ${selected === org.id ? 'selected' : ''}`} onClick={() => setSelected(org.id)}><span className="org-avatar">{initials(org.name)}</span><span className="org-copy"><strong>{org.name}</strong><small>{org.role}</small></span><span className="row-arrow">›</span></button>)}</div>}
          <form className="create-form" onSubmit={createOrganization}><label htmlFor="org-name">{organizations.length ? 'Create another organization' : 'Organization name'}</label><div className="field-row"><input id="org-name" value={orgName} onChange={e => setOrgName(e.target.value)} placeholder="e.g. Northstar Retail" maxLength={120} required /><button className="primary-button" disabled={busy}>Create</button></div></form>
        </section>
        <section className="panel location-panel" id="locations">
          <div className="panel-heading"><div><h2>Locations</h2><p>{current ? `Physical sites managed by ${current.name}.` : 'Select an organization to view its sites.'}</p></div><span className="count-pill">{locations.length}</span></div>
      {!current ? <div className="state">Choose an organization to get started.</div> : locations.length === 0 ? <div className="empty-state compact"><div className="empty-art pin">⌖</div><h3>No locations yet</h3><p>Add a store, office, or service site to organize your fleet.</p></div> : <div className="location-list">{locations.map(location => <div className="location-row" key={location.id}><span className="location-icon">⌖</span><div><strong>{location.name}</strong><small>{location.timeZone || 'Time zone not set'}</small></div>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin') && <><button className="link-button" onClick={() => void editLocation(location)}>Edit</button><button className="link-button danger" onClick={() => void deleteLocation(location)}>Delete</button></>}</div>)}</div>}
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
          {!current ? <div className="state">Choose an organization to view its configurations.</div> : configurations.length === 0 ? <div className="empty-state compact"><div className="empty-art">⚙</div><h3>No configurations saved</h3><p>Upload a Star Configuration File (JSON) to the shared Star account, then assign it to locations.</p></div> : <div className="admin-device-list">{configurations.map(configuration => {
            const assigned = configurationLocationSelections[configuration.id] ?? configuration.locations.map(x => x.id);
            const defaults = configurationDefaultSelections[configuration.id] ?? configuration.locations.filter(x => x.isDefault).map(x => x.id);
            const canManageConfigurations = current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator';
            return <div className="configuration-row" key={configuration.id}><div className="configuration-summary"><strong>{configuration.name}</strong><small>{configuration.fileName} · {configuration.locations.length} assigned locations</small><small>{configuration.locations.map(location => `${location.name}${location.isDefault ? ' (default)' : ''}`).join(', ') || 'Not assigned to a location'}</small></div>{canManageConfigurations && <div className="configuration-assignment"><strong>Assign to locations</strong>{locations.map(location => <div className="configuration-location" key={location.id}><label><input type="checkbox" checked={assigned.includes(location.id)} onChange={() => toggleLocationSelection(configuration.id, location.id, false)} />{location.name}</label><label><input type="checkbox" aria-label={`Use ${configuration.name} as the default for ${location.name}`} checked={defaults.includes(location.id)} onChange={() => toggleLocationSelection(configuration.id, location.id, true)} /> Default</label></div>)}<button className="secondary-button" disabled={busy} onClick={() => void saveConfigurationLocations(configuration)}>Save assignments</button></div>}</div>;
          })}</div>}
          {current && (current.role === 'OrgOwner' || current.role === 'OrgAdmin' || current.role === 'OrgOperator') && <form className="create-form configuration-form" onSubmit={createConfiguration}><label htmlFor="configuration-name">Add a configuration</label><div className="field-row"><input id="configuration-name" value={configurationName} onChange={e => setConfigurationName(e.target.value)} placeholder="e.g. Store Wi-Fi and CloudPRNT" maxLength={120} required /><input id="configuration-file" type="file" accept=".json,.scf,application/json" onChange={e => setConfigurationFile(e.target.files?.[0] ?? null)} required /><button className="primary-button" disabled={busy || !configurationFile}>Upload</button></div><small>Upload the SCF JSON file. It is sent to Star and not stored in Star Fleet because it may contain Wi-Fi or printer passwords.</small>{locations.length > 0 && <div className="configuration-location-pickers"><strong>Assign this configuration</strong>{locations.map(location => <div className="configuration-location" key={location.id}><label><input type="checkbox" checked={(configurationLocationSelections.new ?? []).includes(location.id)} onChange={() => toggleLocationSelection('new', location.id, false)} />{location.name}</label><label><input type="checkbox" aria-label={`Use new configuration as default for ${location.name}`} checked={(configurationDefaultSelections.new ?? []).includes(location.id)} onChange={() => toggleLocationSelection('new', location.id, true)} /> Default</label></div>)}</div>}</form>}
        </section>
        <section className="panel team-panel" id="devices">
          <div className="panel-heading"><div><h2>Devices</h2><p>{current ? `Star printers assigned to ${current.name}.` : 'Select an organization to view its devices.'}</p></div><span className="count-pill">{devices.length}</span></div>
          {!current ? <div className="state">Choose an organization to view its devices.</div> : devices.length === 0 ? <div className="empty-state compact"><div className="empty-art">▣</div><h3>No devices assigned</h3><p>Your organization will see devices assigned by the platform owner or completed through device registration.</p></div> : <div className="admin-device-list">{devices.map(device => <div className="admin-device-row" key={device.id}><div><strong>{device.deviceName || device.productName || device.serialNumber || 'Star device'}</strong><small>{device.serialNumber || 'Serial unavailable'} · {device.productType || device.productName || 'Star printer'}</small></div>{(current.role === 'OrgOwner' || current.role === 'OrgAdmin') ? <><select aria-label={`Location for ${device.deviceName || device.serialNumber || 'device'}`} value={device.locationId || ''} onChange={e => void changeDeviceLocation(device, e.target.value)}><option value="">No location</option>{locations.map(location => <option key={location.id} value={location.id}>{location.name}</option>)}</select><button className="link-button danger" onClick={() => void removeManagedDevice(device)}>Remove</button></> : <span className="role-pill">{locations.find(x => x.id === device.locationId)?.name || 'Unassigned'}</span>}</div>)}</div>}
          {current && (current.role === 'OrgOwner' || current.role === 'OrgAdmin') && <form className="create-form" onSubmit={startDeviceRegistration}><label htmlFor="device-serial">Register a Star printer</label><div className="field-row"><input id="device-serial" value={deviceSerialNumber} onChange={e => setDeviceSerialNumber(e.target.value)} placeholder="Serial number on the printer" maxLength={100} required /><select aria-label="Assign registration to location" value={registrationLocation} onChange={e => setRegistrationLocation(e.target.value)}><option value="">No location</option>{locations.map(location => <option key={location.id} value={location.id}>{location.name}{configurations.some(configuration => configuration.locations.some(item => item.id === location.id && item.isDefault)) ? ' · configuration applied' : ''}</option>)}</select><button className="primary-button" disabled={busy}>Start registration</button></div><small>Registration uses the location’s default Star Configuration when one is assigned. Follow the printer cover prompts within 30 seconds.</small></form>}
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
