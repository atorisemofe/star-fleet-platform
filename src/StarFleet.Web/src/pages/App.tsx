import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, type Location, type Organization } from '../api/client';

function initials(name: string) { return name.split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase(); }

export default function App() {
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
    const items = await api.organizations();
    setOrganizations(items);
    if (!selected && items.length) setSelected(items[0].id);
    if (selected && !items.some(item => item.id === selected)) setSelected(items[0]?.id ?? '');
  }, [selected]);

  useEffect(() => {
    refreshOrganizations().catch(err => setError(err.message)).finally(() => setLoading(false));
  }, [refreshOrganizations]);

  useEffect(() => {
    if (!selected) { setLocations([]); return; }
    api.locations(selected).then(setLocations).catch(err => setError(err.message));
  }, [selected]);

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
      <header className="topbar"><div className="breadcrumb">Workspace <span>/</span> <strong>Organizations</strong></div><div className="profile"><span className="avatar">LA</span><div><strong>Local workspace user</strong><small>Development session</small></div><span className="chevron">⌄</span></div></header>
      <section className="page-heading"><div><div className="eyebrow">TENANT FOUNDATION</div><h1>Organizations</h1><p>Set up customer workspaces and their physical locations.</p></div><span className="dev-badge"><i /> LOCAL DEVELOPMENT</span></section>
      {error && <div className="alert" role="alert"><span>Something needs attention</span><p>{error}</p><button onClick={() => setError('')} aria-label="Dismiss error">×</button></div>}
      <div className="summary-grid">
        <article className="summary-card"><span className="summary-icon violet">▦</span><div><small>Organizations</small><strong>{organizations.length}</strong></div><span className="card-hint">in your workspace</span></article>
        <article className="summary-card"><span className="summary-icon blue">⌖</span><div><small>Locations</small><strong>{locations.length}</strong></div><span className="card-hint">in selected organization</span></article>
        <article className="summary-card"><span className="summary-icon mint">♧</span><div><small>Your access</small><strong className="role-value">{current?.role ?? '—'}</strong></div><span className="card-hint">organization role</span></article>
      </div>
      <div className="content-grid">
        <section className="panel organization-panel">
          <div className="panel-heading"><div><h2>Your organizations</h2><p>Choose a workspace to manage its locations.</p></div><span className="count-pill">{organizations.length}</span></div>
          {loading ? <div className="state">Loading organizations…</div> : organizations.length === 0 ? <div className="empty-state"><div className="empty-art">▦</div><h3>Start with an organization</h3><p>Create a workspace for a customer or business unit. Members and devices will belong to an organization.</p></div> : <div className="org-list">{organizations.map(org => <button key={org.id} className={`org-row ${selected === org.id ? 'selected' : ''}`} onClick={() => setSelected(org.id)}><span className="org-avatar">{initials(org.name)}</span><span className="org-copy"><strong>{org.name}</strong><small>{org.role}</small></span><span className="row-arrow">›</span></button>)}</div>}
          <form className="create-form" onSubmit={createOrganization}><label htmlFor="org-name">Create an organization</label><div className="field-row"><input id="org-name" value={orgName} onChange={e => setOrgName(e.target.value)} placeholder="e.g. Northstar Retail" maxLength={120} required /><button className="primary-button" disabled={busy}>Create</button></div></form>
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
