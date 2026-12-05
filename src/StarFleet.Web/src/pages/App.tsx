import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, type Location, type Organization } from '../api/client';
import { useAuth } from '../auth/AuthProvider';

function initials(name: string) { return name.split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase(); }

export default function App() {
  const auth = useAuth();
  const [organizations, setOrganizations] = useState<Organization[]>([]);
  const [selected, setSelected] = useState('');
  const [locations, setLocations] = useState<Location[]>([]);
  const [orgName, setOrgName] = useState('');
  const [locationName, setLocationName] = useState('');
  const [timeZone, setTimeZone] = useState('');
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
    if (auth.configured && !auth.user) { setLocations([]); return; }
    if (!selected) { setLocations([]); return; }
    api.locations(selected).then(setLocations).catch(err => setError(err.message));
  }, [auth.configured, auth.user, selected]);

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
      setLocationName(''); setTimeZone('');
    } catch (err) { setError((err as Error).message); }
    finally { setBusy(false); }
  }

  if (!auth.ready) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Loading your session…</h1></section></div>;
  if (!auth.configured && !import.meta.env.DEV) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><h1>Sign-in is not configured</h1><p>Set the OIDC authority and client ID for this deployment before opening the customer portal.</p></section></div>;
  if (auth.configured && !auth.user) return <div className="auth-screen"><section className="auth-card"><div className="brand-mark">SF</div><div className="eyebrow">STAR FLEET</div><h1>Manage your printer fleet</h1><p>Sign in to your workspace or create an account to set up your organization.</p><button className="primary-button auth-action" onClick={() => void auth.signIn()}>Sign in</button><button className="secondary-button auth-action" onClick={auth.signUp}>Create an account</button></section></div>;

  const displayName = auth.user?.profile.name || auth.user?.profile.email || 'Customer user';

  return <div className="shell">
    <aside className="sidebar">
      <div className="brand"><div className="brand-mark">SF</div><span>star fleet</span></div>
      <div className="workspace-label">WORKSPACE</div>
      <nav aria-label="Main navigation">
        <a className="nav-item active" href="#organizations"><span className="nav-icon">▦</span>Organizations</a>
        <a className="nav-item" href="#locations"><span className="nav-icon">⌖</span>Locations</a>
        <span className="nav-item disabled" aria-disabled="true"><span className="nav-icon">▣</span>Devices</span>
        <span className="nav-item disabled" aria-disabled="true"><span className="nav-icon">♧</span>Team</span>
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
          {!current ? <div className="state">Choose an organization to get started.</div> : locations.length === 0 ? <div className="empty-state compact"><div className="empty-art pin">⌖</div><h3>No locations yet</h3><p>Add a store, office, or service site to organize your fleet.</p></div> : <div className="location-list">{locations.map(location => <div className="location-row" key={location.id}><span className="location-icon">⌖</span><div><strong>{location.name}</strong><small>{location.timeZone || 'Time zone not set'}</small></div></div>)}</div>}
          <form className="create-form" onSubmit={createLocation}><label htmlFor="location-name">Add a location</label><div className="field-row"><input id="location-name" value={locationName} onChange={e => setLocationName(e.target.value)} placeholder="Location name" maxLength={120} required disabled={!current} /><button className="secondary-button" disabled={busy || !current}>Add location</button></div><input className="timezone-input" value={timeZone} onChange={e => setTimeZone(e.target.value)} placeholder="Time zone (optional), e.g. America/New_York" disabled={!current} /></form>
        </section>
      </div>
      <footer className="footer"><span>Star Fleet <span className="dot">·</span> Tenant foundation</span><span>Changes are recorded in the organization audit history.</span></footer>
    </main>
  </div>;
}
