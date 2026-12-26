import { useState } from 'react';

export type OneTimeScfDraft = {
  notification: 'none' | 'all';
  printWhenCompletedType: 'none' | 'ascii';
  printType: 'none' | 'ascii';
  resetSettings: 'none' | 'all';
  selfTest: 'none' | 'all' | 'msw' | 'bluetooth' | 'network' | 'printer' | 'printer_diff' | 'version';
  cloudService: 'default' | 'disabled' | 'enabled';
  serverUrl: string;
  pollingTime: string;
  userName: string;
  password: string;
  httpsTrustLevel: 'default' | 'list' | 'custom' | 'all';
  httpsTrustPath: string;
  ntpServer: 'default' | 'star' | 'custom';
  ntpServerOption: string;
  cipherSuites: 'default' | 'high+medium' | 'medium';
  useTls13: 'default' | 'disabled' | 'enabled';
  responseTimeout: 'default' | '10' | '20' | '30' | '40' | '50' | '60';
};

export const defaultOneTimeScfDraft: OneTimeScfDraft = {
  notification: 'none',
  printWhenCompletedType: 'ascii',
  printType: 'ascii',
  resetSettings: 'none',
  selfTest: 'printer_diff',
  cloudService: 'enabled',
  serverUrl: '',
  pollingTime: '5',
  userName: '',
  password: '',
  httpsTrustLevel: 'default',
  httpsTrustPath: '',
  ntpServer: 'default',
  ntpServerOption: '',
  cipherSuites: 'default',
  useTls13: 'default',
  responseTimeout: 'default'
};

export function buildOneTimeScf(draft: OneTimeScfDraft) {
  const cloudprnt: Record<string, string | number> = {
    service: draft.cloudService,
    polling_time: Number(draft.pollingTime || '5'),
    https_trust_level: draft.httpsTrustLevel,
    ntp_server: draft.ntpServer,
    cipher_suites_encryption_level: draft.cipherSuites,
    use_tls_13: draft.useTls13,
    http_response_timeout: draft.responseTimeout
  };
  if (draft.serverUrl.trim()) cloudprnt.server_url = draft.serverUrl.trim();
  if (draft.userName.trim()) cloudprnt.user_name = draft.userName.trim();
  if (draft.password) cloudprnt.password = draft.password;
  if (draft.httpsTrustPath.trim()) {
    cloudprnt.https_trust_level_path_type = 'url';
    cloudprnt.https_trust_level_path = draft.httpsTrustPath.trim();
  }
  if (draft.ntpServer === 'custom' && draft.ntpServerOption.trim())
    cloudprnt.ntp_server_option = draft.ntpServerOption.trim();

  return {
    title: 'star_configuration',
    version: '1.7.0',
    notification: draft.notification,
    print_when_completed_type: draft.printWhenCompletedType,
    print_when_completed: 'Firmware update and configuration changes have been completed.',
    configurations: [{
      device_name: 'all',
      print_type: draft.printType,
      print_before_writing: 'Start changing settings. Please wait until the change is complete.',
      reset_settings_to_default: draft.resetSettings,
      selftest_after_writing: draft.selfTest,
      password_protected_settings: {
        current_password: 'public',
        cloudprnt
      }
    }]
  };
}

type Props = { value: OneTimeScfDraft; onChange: (value: OneTimeScfDraft) => void };

export default function OneTimeScfBuilder({ value, onChange }: Props) {
  const [showAdvanced, setShowAdvanced] = useState(false);
  const set = <K extends keyof OneTimeScfDraft>(key: K, next: OneTimeScfDraft[K]) => onChange({ ...value, [key]: next });
  return <div className="scf-builder">
    <div className="scf-fixed-grid" aria-label="Fixed Star Configuration fields">
      <div><span>title</span><strong>star_configuration</strong><small>Required by Star. Fixed.</small></div>
      <div><span>version</span><strong>1.7.0</strong><small>SCF format version. Fixed.</small></div>
      <div><span>print_when_completed_type</span><strong>ascii</strong><small>Print completion message as ASCII by default.</small></div>
      <div><span>print_when_completed</span><strong>Firmware update and configuration changes have been completed.</strong><small>Fixed default completion message.</small></div>
      <div><span>device_name</span><strong>all</strong><small>Apply to the registered printer. Fixed.</small></div>
      <div><span>current_password</span><strong>public</strong><small>Current printer password. Fixed for this setup.</small></div>
    </div>

    <div className="scf-section-heading"><div><strong>CloudPRNT</strong><small>Enter the service details for this printer.</small></div></div>
    <div className="scf-fields">
      <label><span>service</span><select value={value.cloudService} onChange={e => set('cloudService', e.target.value as OneTimeScfDraft['cloudService'])}><option value="default">default</option><option value="disabled">disabled</option><option value="enabled">enabled</option></select></label>
      <label><span>server_url</span><input type="url" required={value.cloudService === 'enabled'} value={value.serverUrl} onChange={e => set('serverUrl', e.target.value)} placeholder="https://your-cloudprnt-server/path" autoComplete="url" /></label>
      <label><span>polling_time</span><input type="number" min={-1} max={7200} step={1} value={value.pollingTime} onChange={e => set('pollingTime', e.target.value)} /><small>Seconds. Use -1 or 1–7200.</small></label>
      <label><span>user_name</span><input value={value.userName} onChange={e => set('userName', e.target.value)} placeholder="Optional CloudPRNT username" autoComplete="off" /></label>
      <label><span>password</span><input type="password" value={value.password} onChange={e => set('password', e.target.value)} placeholder="Optional CloudPRNT password" autoComplete="new-password" /></label>
      <label><span>https_trust_level</span><select value={value.httpsTrustLevel} onChange={e => set('httpsTrustLevel', e.target.value as OneTimeScfDraft['httpsTrustLevel'])}><option value="default">default</option><option value="list">list</option><option value="custom">custom</option><option value="all">all</option></select></label>
      {(value.httpsTrustLevel === 'list' || value.httpsTrustLevel === 'custom') && <label><span>https_trust_level_path</span><input type="url" required value={value.httpsTrustPath} onChange={e => set('httpsTrustPath', e.target.value)} placeholder="https://.../root-ca.pem" /></label>}
    </div>

    <button type="button" className="scf-advanced-toggle" aria-expanded={showAdvanced} onClick={() => setShowAdvanced(open => !open)}>{showAdvanced ? 'Hide' : 'Show'} additional SCF options</button>
    {showAdvanced && <div className="scf-advanced">
      <div className="scf-fields">
        <label><span>notification</span><select value={value.notification} onChange={e => set('notification', e.target.value as OneTimeScfDraft['notification'])}><option value="none">none</option><option value="all">all</option></select></label>
        <label><span>print_when_completed_type</span><select value={value.printWhenCompletedType} onChange={e => set('printWhenCompletedType', e.target.value as OneTimeScfDraft['printWhenCompletedType'])}><option value="none">none</option><option value="ascii">ascii</option></select></label>
        <label><span>print_type</span><select value={value.printType} onChange={e => set('printType', e.target.value as OneTimeScfDraft['printType'])}><option value="none">none</option><option value="ascii">ascii</option></select></label>
        <label><span>reset_settings_to_default</span><select value={value.resetSettings} onChange={e => set('resetSettings', e.target.value as OneTimeScfDraft['resetSettings'])}><option value="none">none</option><option value="all">all</option></select></label>
        <label><span>selftest_after_writing</span><select value={value.selfTest} onChange={e => set('selfTest', e.target.value as OneTimeScfDraft['selfTest'])}>{['none', 'all', 'msw', 'bluetooth', 'network', 'printer', 'printer_diff', 'version'].map(option => <option key={option} value={option}>{option}</option>)}</select></label>
        <label><span>ntp_server</span><select value={value.ntpServer} onChange={e => set('ntpServer', e.target.value as OneTimeScfDraft['ntpServer'])}><option value="default">default</option><option value="star">star</option><option value="custom">custom</option></select></label>
        {value.ntpServer === 'custom' && <label><span>ntp_server_option</span><input required value={value.ntpServerOption} onChange={e => set('ntpServerOption', e.target.value)} placeholder="NTP server URL" /></label>}
        <label><span>cipher_suites_encryption_level</span><select value={value.cipherSuites} onChange={e => set('cipherSuites', e.target.value as OneTimeScfDraft['cipherSuites'])}><option value="default">default</option><option value="high+medium">high+medium</option><option value="medium">medium</option></select></label>
        <label><span>use_tls_13</span><select value={value.useTls13} onChange={e => set('useTls13', e.target.value as OneTimeScfDraft['useTls13'])}><option value="default">default</option><option value="disabled">disabled</option><option value="enabled">enabled</option></select></label>
        <label><span>http_response_timeout</span><select value={value.responseTimeout} onChange={e => set('responseTimeout', e.target.value as OneTimeScfDraft['responseTimeout'])}>{['default', '10', '20', '30', '40', '50', '60'].map(option => <option key={option} value={option}>{option}</option>)}</select></label>
      </div>
    </div>}
    <p className="scf-privacy-note">This SCF is sent directly with this printer registration. Star Fleet does not save it as a reusable configuration. CloudPRNT credentials are cleared from the form after registration starts.</p>
  </div>;
}
