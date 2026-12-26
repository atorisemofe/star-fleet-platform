import { useEffect, useState } from 'react';
import { api, type ManagedDevice, type SmcsConfigurationOperation } from '../api/client';

type Props = { organizationId: string; device: ManagedDevice; canManage: boolean };
type Draft = {
  currentPassword: string;
  newPassword: string;
  notification: '' | 'none' | 'all';
  printType: '' | 'none' | 'ascii';
  printBeforeWriting: string;
  resetSettings: '' | 'none' | 'all';
  selfTestAfterWriting: '' | 'none' | 'all' | 'msw' | 'bluetooth' | 'network' | 'printer' | 'printer_diff' | 'version';
  includeCloudPrnt: boolean;
  cloudService: '' | 'enabled' | 'disabled' | 'default';
  serverUrl: string;
  pollingTime: string;
  userName: string;
  password: string;
  httpsTrustLevel: '' | 'default' | 'list' | 'custom' | 'all';
  httpsTrustPath: string;
  ntpServer: '' | 'default' | 'star' | 'custom';
  ntpServerOption: string;
  cipherSuites: '' | 'default' | 'high+medium' | 'medium';
  useTls13: '' | 'default' | 'disabled' | 'enabled';
  responseTimeout: '' | 'default' | '10' | '20' | '30' | '40' | '50' | '60';
  includePrinterControl: boolean;
  mediaType: '' | 'default' | 'linerless_label' | 'die_cut_label' | 'continuous_label' | 'receipt';
  printWidth: string;
  reversePrinting: '' | 'default' | 'disabled' | 'enabled';
  printSpeed: '' | 'default' | 'high' | 'medium' | 'low';
  printDensity: '' | 'default' | 'standard' | '0' | '+1' | '+2' | '+3' | '+4' | '-1' | '-2' | '-3';
  cutType: '' | 'default' | 'follow_command' | 'partial_cut' | 'full_cut';
  topMargin: string;
  includePrinterStatus: boolean;
  ethernetAsb: '' | 'default' | 'disabled' | 'enabled';
  usbAsb: '' | 'default' | 'disabled' | 'enabled';
  includeInterface: boolean;
  targetDevice: 'eth0';
  dns1: string;
  dns2: string;
  includeFirmware: boolean;
  firmwareAction: 'upgrade' | 'force';
  firmwareUrl: string;
  printBeforeFirmware: string;
  selfTestAfterFirmware: 'none' | 'all' | 'msw' | 'bluetooth' | 'network' | 'printer' | 'printer_diff' | 'version';
  firmwareFileType: 'firmware' | 'font';
  modelFields: Record<string, string>;
};

const initialDraft: Draft = {
  currentPassword: 'public', newPassword: '', notification: '', printType: '', printBeforeWriting: '', resetSettings: '', selfTestAfterWriting: '', includeCloudPrnt: false, cloudService: '', serverUrl: '', pollingTime: '',
  userName: '', password: '', httpsTrustLevel: '', httpsTrustPath: '', ntpServer: '', ntpServerOption: '',
  cipherSuites: '', useTls13: '', responseTimeout: '',
  includePrinterControl: false, mediaType: '', printWidth: '', reversePrinting: '', printSpeed: '',
  printDensity: '', cutType: '', topMargin: '', includePrinterStatus: false,
  ethernetAsb: '', usbAsb: '', includeInterface: false, targetDevice: 'eth0', dns1: '', dns2: '',
  includeFirmware: false, firmwareAction: 'upgrade', firmwareUrl: '', printBeforeFirmware: 'Firmware update starting',
  selfTestAfterFirmware: 'version', firmwareFileType: 'firmware', modelFields: {}
};

function modelName(device: ManagedDevice) {
  const model = `${device.productName ?? ''} ${device.productType ?? ''}`.toLowerCase();
  if (model.includes('mcl32') || model.includes('mclabel3') || model.includes('mc-label3')) return 'mC-Label3';
  if (model.includes('mcp31') || model.includes('2ndgen') || model.includes('2nd gen') || model.includes('second gen')) return 'mC-Print3(2ndGen)';
  if (model.includes('mcp3') || model.includes('mc-print3')) return 'mC-Print3';
  return null;
}

type ModelField = { key: string; label: string; kind: 'text' | 'number' | 'select'; options?: string[]; hint?: string; secondGenOnly?: boolean };
const mcp3FieldGroups: { title: string; fields: ModelField[] }[] = [
  { title: 'Printer control · additional', fields: [
    { key: 'printer_control.print_startup_control', label: 'print_startup_control', kind: 'select', options: ['default', 'page', 'line'] },
    { key: 'printer_control.line_feed_amount', label: 'line_feed_amount', kind: 'select', options: ['default', '4mm', '3mm'] },
    { key: 'printer_control.processing_after_error_recovery', label: 'processing_after_error_recovery', kind: 'select', options: ['default', 'discard', 'reprint'] },
    { key: 'printer_control.cutter_operation', label: 'cutter_operation', kind: 'select', options: ['default', 'enabled', 'no_cut_with_feed_to_cutter', 'no_cut_with_feed_to_tearbar'] },
    { key: 'printer_control.automatic_external_device_drive', label: 'automatic_external_device_drive', kind: 'select', options: ['default', 'none', 'buzzer_setting1', 'buzzer_setting2', 'buzzer_setting3'] }
  ]},
  { title: 'Printer status · ASB and NSB', fields: [
    { key: 'printer_status.asb.ethernet', label: 'asb.ethernet', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'printer_status.asb.bluetooth', label: 'asb.bluetooth', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'printer_status.asb.usb_a', label: 'asb.usb_a', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'printer_status.asb.usb_b_c', label: 'asb.usb_b_c', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'printer_status.nsb.ethernet', label: 'nsb.ethernet', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'printer_status.nsb.usb_b_c', label: 'nsb.usb_b_c', kind: 'select', options: ['default', 'disabled', 'enabled'] }
  ]},
  { title: 'Printer buttons', fields: [
    { key: 'printer_button.feed_button', label: 'feed_button', kind: 'select', options: ['default', 'enabled', 'disabled'] },
    { key: 'printer_button.power_button', label: 'power_button', kind: 'select', options: ['default', 'enabled', 'disabled'] }
  ]},
  { title: 'Reduced printing and paper saving', fields: [
    { key: 'reduced_printing.horizontal_reduced_printing', label: 'horizontal_reduced_printing', kind: 'select', options: ['default', 'disabled', '67%'] },
    { key: 'reduced_printing.barcode_reduced_printing', label: 'barcode_reduced_printing', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'reduced_printing.horizontal_paper_saving', label: 'horizontal_paper_saving', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'reduced_printing.vertical_paper_saving', label: 'vertical_paper_saving', kind: 'select', options: ['default', 'disabled', 'enabled'] }
  ]},
  { title: 'Interface and USB', fields: [
    { key: 'interface.general.interface_lock_timeout', label: 'interface_lock_timeout', kind: 'text', hint: 'Enter default or a timeout value in seconds.' },
    { key: 'interface.general.communication_detection', label: 'communication_detection', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'interface.usb.usb_c_function', label: 'usb_c_function', kind: 'select', options: ['default', 'power_communication', 'power', 'communication'] },
    { key: 'interface.usb.serial_number', label: 'usb.serial_number', kind: 'select', options: ['default', 'disabled', 'enabled'] }
  ]},
  { title: 'Character', fields: [
    { key: 'character.character_code', label: 'character_code', kind: 'select', options: ['default', 'none', 'gb2312', 'gb18030', 'big5', 'shift_jis', 'japanese_ank'] },
    { key: 'character.special_region', label: 'special_region', kind: 'select', options: ['default', 'standard', 'thai'] },
    { key: 'character.international_character', label: 'international_character', kind: 'text' },
    { key: 'character.large_font', label: 'large_font', kind: 'select', options: ['default', 'disabled', 'enabled'] },
    { key: 'character.code_page', label: 'code_page', kind: 'text' },
    { key: 'character.zero_style', label: 'zero_style', kind: 'select', options: ['default', 'normal', 'slashed'] },
    { key: 'character.kanji_character_pitch', label: 'kanji_character_pitch', kind: 'select', options: ['default', 'standard', 'wide'] },
    { key: 'character.ank_character_pitch', label: 'ank_character_pitch', kind: 'select', options: ['default', 'standard', 'wide'] }
  ]},
  { title: 'Sound', fields: [
    { key: 'sound.error_sound_playback_function', label: 'error_sound_playback_function', kind: 'select', options: ['default', 'disabled', 'enabled'] }
  ]}
];

function buildConfiguration(draft: Draft, model: string) {
  const scf: Record<string, unknown> = {
    title: 'star_configuration', version: '1.7.0',
    print_when_completed_type: 'ascii',
    print_when_completed: 'Star Configuration applied.'
  };
  if (draft.notification) scf.notification = draft.notification;
  const configuration: Record<string, unknown> = { device_name: model };
  const protectedSettings: Record<string, unknown> = {};

  if (draft.includeCloudPrnt) {
    const cloudprnt: Record<string, string | number> = {};
    if (draft.cloudService) cloudprnt.service = draft.cloudService;
    if (draft.pollingTime.trim()) cloudprnt.polling_time = Number(draft.pollingTime);
    if (draft.httpsTrustLevel) cloudprnt.https_trust_level = draft.httpsTrustLevel;
    if (draft.ntpServer) cloudprnt.ntp_server = draft.ntpServer;
    if (draft.cipherSuites) cloudprnt.cipher_suites_encryption_level = draft.cipherSuites;
    if (draft.useTls13) cloudprnt.use_tls_13 = draft.useTls13;
    if (draft.responseTimeout) cloudprnt.http_response_timeout = draft.responseTimeout;
    if (draft.serverUrl.trim()) cloudprnt.server_url = draft.serverUrl.trim();
    if (draft.userName.trim()) cloudprnt.user_name = draft.userName.trim();
    if (draft.password) cloudprnt.password = draft.password;
    if ((draft.httpsTrustLevel === 'list' || draft.httpsTrustLevel === 'custom') && draft.httpsTrustPath.trim()) {
      cloudprnt.https_trust_level_path_type = 'url';
      cloudprnt.https_trust_level_path = draft.httpsTrustPath.trim();
    }
    if (draft.ntpServer === 'custom' && draft.ntpServerOption.trim()) cloudprnt.ntp_server_option = draft.ntpServerOption.trim();
    if (Object.keys(cloudprnt).length) protectedSettings.cloudprnt = cloudprnt;
  }

  if (draft.includeInterface) {
    const network: Record<string, unknown> = { target_device: draft.targetDevice };
    const dns: Record<string, string> = {};
    if (draft.dns1.trim()) dns.dns1 = draft.dns1.trim();
    if (draft.dns2.trim()) dns.dns2 = draft.dns2.trim();
    if (Object.keys(dns).length) network.dns = dns;
    if (Object.keys(network).length > 1) protectedSettings.interface = { network: [network] };
  }
  if (draft.newPassword) protectedSettings.new_password = draft.newPassword;
  if (Object.keys(protectedSettings).length) {
    protectedSettings.current_password = draft.currentPassword;
    configuration.password_protected_settings = protectedSettings;
  }

  if (draft.printType) configuration.print_type = draft.printType;
  if (draft.printBeforeWriting.trim()) configuration.print_before_writing = draft.printBeforeWriting.trim();
  if (draft.resetSettings) configuration.reset_settings_to_default = draft.resetSettings;
  if (draft.selfTestAfterWriting) configuration.selftest_after_writing = draft.selfTestAfterWriting;

  if (draft.includePrinterControl) {
    const printerControl: Record<string, string> = {};
    if (draft.mediaType) printerControl.media_type = draft.mediaType;
    if (draft.reversePrinting) printerControl.reverse_printing = draft.reversePrinting;
    if (draft.printSpeed) printerControl.print_speed = draft.printSpeed;
    if (draft.printDensity) printerControl.print_density = draft.printDensity;
    if (draft.cutType) printerControl.cut_type = draft.cutType;
    if (draft.topMargin) printerControl.top_margin = draft.topMargin;
    if (draft.printWidth.trim()) printerControl.print_width = draft.printWidth.trim();
    if (Object.keys(printerControl).length) configuration.printer_control = printerControl;
  }
  if (draft.includePrinterStatus) {
    const asb: Record<string, string> = {};
    if (draft.ethernetAsb) asb.ethernet = draft.ethernetAsb;
    if (draft.usbAsb) asb.usb_a = draft.usbAsb;
    if (Object.keys(asb).length) configuration.printer_status = { asb };
  }
  if (model.startsWith('mC-Print3')) {
    for (const [path, rawValue] of Object.entries(draft.modelFields)) {
      if (!rawValue.trim()) continue;
      const parts = path.split('.');
      let target = configuration;
      for (const part of parts.slice(0, -1)) {
        if (!target[part] || typeof target[part] !== 'object') target[part] = {};
        target = target[part] as Record<string, unknown>;
      }
      target[parts.at(-1)!] = rawValue;
    }
  }
  if (Object.keys(configuration).length > 1) scf.configurations = [configuration];
  if (draft.includeFirmware) {
    scf.firmwares = [{
      action: draft.firmwareAction,
      device_name: model,
      path_type: 'url',
      path: draft.firmwareUrl.trim(),
      file_type: draft.firmwareFileType,
      print_type: 'ascii',
      print_before_writing: draft.printBeforeFirmware,
      selftest_after_writing: draft.selfTestAfterFirmware
    }];
  }
  return scf;
}

function formatRedactedPreview(configuration: Record<string, unknown>) {
  return JSON.stringify(configuration, (key, value) =>
    ['password', 'current_password', 'security_key'].includes(key) && typeof value === 'string' && value.length > 0
      ? '••••••'
      : value, 2);
}

export default function DeviceConfigurationEditor({ organizationId, device, canManage }: Props) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState<Draft>(initialDraft);
  const [operations, setOperations] = useState<SmcsConfigurationOperation[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const detectedModel = modelName(device);
  const supportedModel = detectedModel !== null;
  const [targetModel, setTargetModel] = useState(detectedModel ?? '');
  useEffect(() => { setTargetModel(detectedModel ?? ''); }, [device.id, detectedModel]);

  useEffect(() => {
    if (!open || !supportedModel) return;
    api.configurationOperations(organizationId, device.id).then(setOperations).catch(err => setError(err.message));
  }, [device.id, open, organizationId, supportedModel]);

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft(current => ({ ...current, [key]: value }));
  const setModelField = (key: string, value: string) => setDraft(current => ({ ...current, modelFields: { ...current.modelFields, [key]: value } }));
  const scfPreview = buildConfiguration(draft, targetModel);
  const hasScfChanges = 'configurations' in scfPreview || 'firmwares' in scfPreview;
  const refreshOperation = async (operation: SmcsConfigurationOperation) => {
    setBusy(true); setError('');
    try {
      const updated = await api.refreshConfigurationOperation(organizationId, device.id, operation.id);
      setOperations(items => items.map(item => item.id === updated.id ? updated : item));
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not refresh configuration status.'); }
    finally { setBusy(false); }
  };
  const cancelOperation = async (operation: SmcsConfigurationOperation) => {
    if (!window.confirm('Cancel this pending SMCS configuration request? This will not restore settings already applied to the printer.')) return;
    setBusy(true); setError('');
    try {
      const updated = await api.cancelConfigurationOperation(organizationId, device.id, operation.id);
      setOperations(items => items.map(item => item.id === updated.id ? { ...item, ...updated } : item));
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not cancel configuration request.'); }
    finally { setBusy(false); }
  };
  const submit = async (event: import('react').FormEvent<HTMLFormElement>) => {
    event.preventDefault(); setBusy(true); setError(''); setMessage('');
    try {
      if ((draft.includeCloudPrnt || draft.includeInterface || draft.newPassword) && !draft.currentPassword.trim()) {
        setError('Enter the current printer password for password-protected settings.');
        return;
      }
      if (draft.includeCloudPrnt && draft.pollingTime.trim() && !Number.isInteger(Number(draft.pollingTime))) {
        setError('Polling time must be a whole number of seconds.');
        return;
      }
      const scf = scfPreview;
      const created = await api.submitDeviceConfiguration(organizationId, device.id, scf);
      setOperations(items => [created, ...items]);
      setDraft(initialDraft);
      setMessage(`Configuration sent to SMCS. Setting ID: ${created.starSettingId}`);
    } catch (err) { setError(err instanceof Error ? err.message : 'Could not send configuration.'); }
    finally { setBusy(false); }
  };

  return <div className="device-configuration">
    <button type="button" className="secondary-button" aria-expanded={open} onClick={() => setOpen(value => !value)}>
      {open ? 'Close configuration' : 'Configure printer'}
    </button>
    {open && <div className="device-configuration-body">
      <div className="scf-section-heading"><div><strong>SMCS device configuration</strong><small>{device.productName || device.productType || 'Printer'} · SCF target: {targetModel || 'select model'} · blank fields leave current settings unchanged</small></div></div>
      {!detectedModel ? <div className="state">The guided editor has reviewed SCF profiles for mC-Label3 and mC-Print3. This model is not identified, so configuration is disabled until its SCF support is mapped.</div> : <>
        {error && <div className="alert compact-alert" role="alert"><span>Something needs attention</span><p>{error}</p></div>}
        {message && <div className="success-note" role="status">{message}</div>}
        {canManage ? <form onSubmit={submit}>
          {detectedModel === 'mC-Print3' && <label className="scf-current-password"><span>SCF device_name · confirm generation</span><select value={targetModel} onChange={event => setTargetModel(event.target.value)}><option value="mC-Print3">mC-Print3 (1st Generation)</option><option value="mC-Print3(2ndGen)">mC-Print3 (2nd Generation)</option></select><small>Choose the exact printer generation so the editor omits unsupported settings.</small></label>}
          <details className="device-scf-section"><summary>Configuration behavior and completion print</summary><div className="scf-fields">
            <label><span>notification</span><select value={draft.notification} onChange={event => set('notification', event.target.value as Draft['notification'])}><option value="">No change</option><option value="none">none</option><option value="all">all</option></select></label>
            <label><span>print_type</span><select value={draft.printType} onChange={event => set('printType', event.target.value as Draft['printType'])}><option value="">No change</option><option value="none">none</option><option value="ascii">ascii</option></select></label>
            <label><span>print_before_writing</span><input value={draft.printBeforeWriting} onChange={event => set('printBeforeWriting', event.target.value)} placeholder="Optional ASCII message" /></label>
            <label><span>reset_settings_to_default</span><select value={draft.resetSettings} onChange={event => set('resetSettings', event.target.value as Draft['resetSettings'])}><option value="">No change</option><option value="none">none</option><option value="all">all</option></select></label>
            <label><span>selftest_after_writing</span><select value={draft.selfTestAfterWriting} onChange={event => set('selfTestAfterWriting', event.target.value as Draft['selfTestAfterWriting'])}><option value="">No change</option>{['none', 'all', 'msw', 'bluetooth', 'network', 'printer', 'printer_diff', 'version'].map(value => <option key={value}>{value}</option>)}</select></label>
          </div><small className="scf-privacy-note">Every submitted SCF prints “Star Configuration applied.” after processing (ASCII). Star Fleet never stores the printed configuration secrets.</small></details>
          <label className="scf-current-password"><span>Current printer password</span><input type="password" autoComplete="current-password" value={draft.currentPassword} onChange={event => set('currentPassword', event.target.value)} /><small>Used only when the update includes password-protected settings. Star Fleet does not save it.</small></label>
          <label className="scf-current-password"><span>new_password · optional</span><input type="password" autoComplete="new-password" value={draft.newPassword} onChange={event => set('newPassword', event.target.value)} /><small>Included only when you enter a new printer password.</small></label>
          <details className="device-scf-section"><summary>CloudPRNT and time settings</summary>
            <label className="scf-section-enable"><input type="checkbox" checked={draft.includeCloudPrnt} onChange={event => set('includeCloudPrnt', event.target.checked)} /> Include in this update</label>
            {draft.includeCloudPrnt && <div className="scf-fields">
              <label><span>service</span><select value={draft.cloudService} onChange={event => set('cloudService', event.target.value as Draft['cloudService'])}><option value="">No change</option><option value="default">default</option><option value="enabled">enabled</option><option value="disabled">disabled</option></select></label>
              <label><span>server_url</span><input type="url" value={draft.serverUrl} onChange={event => set('serverUrl', event.target.value)} placeholder="https://printer-service.example/path" /></label>
              <label><span>polling_time (seconds)</span><input type="number" min={-1} max={7200} step={1} placeholder="No change" value={draft.pollingTime} onChange={event => set('pollingTime', event.target.value)} /></label>
              <label><span>user_name</span><input autoComplete="off" value={draft.userName} onChange={event => set('userName', event.target.value)} /></label>
              <label><span>password</span><input type="password" autoComplete="new-password" value={draft.password} onChange={event => set('password', event.target.value)} /></label>
              <label><span>https_trust_level</span><select value={draft.httpsTrustLevel} onChange={event => set('httpsTrustLevel', event.target.value as Draft['httpsTrustLevel'])}><option value="">No change</option>{['default', 'list', 'custom', 'all'].map(value => <option key={value}>{value}</option>)}</select></label>
              {(draft.httpsTrustLevel === 'list' || draft.httpsTrustLevel === 'custom') && <label><span>https_trust_level_path</span><input type="url" value={draft.httpsTrustPath} onChange={event => set('httpsTrustPath', event.target.value)} /></label>}
              <label><span>ntp_server</span><select value={draft.ntpServer} onChange={event => set('ntpServer', event.target.value as Draft['ntpServer'])}><option value="">No change</option>{['default', 'star', 'custom'].map(value => <option key={value}>{value}</option>)}</select></label>
              {draft.ntpServer === 'custom' && <label><span>ntp_server_option</span><input value={draft.ntpServerOption} onChange={event => set('ntpServerOption', event.target.value)} /></label>}
              <label><span>cipher_suites_encryption_level</span><select value={draft.cipherSuites} onChange={event => set('cipherSuites', event.target.value as Draft['cipherSuites'])}><option value="">No change</option>{['default', 'high+medium', 'medium'].map(value => <option key={value}>{value}</option>)}</select></label>
              <label><span>use_tls_13</span><select value={draft.useTls13} onChange={event => set('useTls13', event.target.value as Draft['useTls13'])}><option value="">No change</option>{['default', 'disabled', 'enabled'].map(value => <option key={value}>{value}</option>)}</select></label>
              <label><span>http_response_timeout</span><select value={draft.responseTimeout} onChange={event => set('responseTimeout', event.target.value as Draft['responseTimeout'])}><option value="">No change</option>{['default', '10', '20', '30', '40', '50', '60'].map(value => <option key={value}>{value}</option>)}</select></label>
            </div>}
          </details>
          {targetModel === 'mC-Label3' && <details className="device-scf-section"><summary>Interface · Ethernet DNS</summary>
            <label className="scf-section-enable"><input type="checkbox" checked={draft.includeInterface} onChange={event => set('includeInterface', event.target.checked)} /> Include in this update</label>
            {draft.includeInterface && <div className="scf-fields">
              <label><span>target_device</span><select value={draft.targetDevice} onChange={event => set('targetDevice', event.target.value as Draft['targetDevice'])}><option value="eth0">eth0 (Ethernet)</option></select></label>
              <label><span>dns1</span><input value={draft.dns1} onChange={event => set('dns1', event.target.value)} placeholder="default or IPv4 address" /></label>
              <label><span>dns2</span><input value={draft.dns2} onChange={event => set('dns2', event.target.value)} placeholder="default or IPv4 address" /></label>
              <small>Changing network settings can interrupt the printer’s SMCS connection.</small>
            </div>}
          </details>}
          <details className="device-scf-section"><summary>Printer control</summary>
            <label className="scf-section-enable"><input type="checkbox" checked={draft.includePrinterControl} onChange={event => set('includePrinterControl', event.target.checked)} /> Include in this update</label>
            {draft.includePrinterControl && <div className="scf-fields">
              {targetModel === 'mC-Label3' && <label><span>media_type</span><select value={draft.mediaType} onChange={event => set('mediaType', event.target.value as Draft['mediaType'])}><option value="">No change</option>{['default', 'linerless_label', 'die_cut_label', 'continuous_label', 'receipt'].map(value => <option key={value}>{value}</option>)}</select></label>}
              <label><span>print_width</span><input value={draft.printWidth} onChange={event => set('printWidth', event.target.value)} placeholder="default or supported width" /></label>
              <label><span>reverse_printing</span><select value={draft.reversePrinting} onChange={event => set('reversePrinting', event.target.value as Draft['reversePrinting'])}><option value="">No change</option>{['default', 'disabled', 'enabled'].map(value => <option key={value}>{value}</option>)}</select></label>
              <label><span>print_speed</span><select value={draft.printSpeed} onChange={event => set('printSpeed', event.target.value as Draft['printSpeed'])}><option value="">No change</option>{['default', 'high', 'medium', 'low'].map(value => <option key={value}>{value}</option>)}</select></label>
              <label><span>print_density</span><select value={draft.printDensity} onChange={event => set('printDensity', event.target.value as Draft['printDensity'])}><option value="">No change</option>{['default', 'standard', '0', '+1', '+2', '+3', '+4', '-1', '-2', '-3'].map(value => <option key={value}>{value}</option>)}</select></label>
              {targetModel === 'mC-Label3' && <label><span>cut_type</span><select value={draft.cutType} onChange={event => set('cutType', event.target.value as Draft['cutType'])}><option value="">No change</option>{['default', 'follow_command', 'partial_cut', 'full_cut'].map(value => <option key={value}>{value}</option>)}</select></label>}
              <label><span>top_margin</span><select value={draft.topMargin} onChange={event => set('topMargin', event.target.value)}><option value="">No change</option>{['default', '2mm', '3mm', '4mm', '5mm', '6mm', '7mm', '8mm', '9mm', '10mm', '11mm'].map(value => <option key={value}>{value}</option>)}</select></label>
            </div>}
          </details>
          {targetModel === 'mC-Label3' && <details className="device-scf-section"><summary>Printer status · ASB</summary>
            <label className="scf-section-enable"><input type="checkbox" checked={draft.includePrinterStatus} onChange={event => set('includePrinterStatus', event.target.checked)} /> Include in this update</label>
            {draft.includePrinterStatus && <div className="scf-fields">
              <label><span>asb.ethernet</span><select value={draft.ethernetAsb} onChange={event => set('ethernetAsb', event.target.value as Draft['ethernetAsb'])}><option value="">No change</option>{['default', 'disabled', 'enabled'].map(value => <option key={value}>{value}</option>)}</select></label>
              <label><span>asb.usb_a</span><select value={draft.usbAsb} onChange={event => set('usbAsb', event.target.value as Draft['usbAsb'])}><option value="">No change</option>{['default', 'disabled', 'enabled'].map(value => <option key={value}>{value}</option>)}</select></label>
            </div>}
          </details>}
          {targetModel.startsWith('mC-Print3') && mcp3FieldGroups.map(group => <details className="device-scf-section" key={group.title}>
            <summary>{group.title}</summary><div className="scf-fields">
              {group.fields.filter(field => !field.secondGenOnly || targetModel === 'mC-Print3(2ndGen)').map(field => <label key={field.key}><span>{field.label}</span>
                {field.kind === 'select' ? <select value={draft.modelFields[field.key] ?? ''} onChange={event => setModelField(field.key, event.target.value)}><option value="">No change</option>{field.options?.map(option => <option key={option} value={option}>{option}</option>)}</select>
                  : <input type={field.kind} value={draft.modelFields[field.key] ?? ''} onChange={event => setModelField(field.key, event.target.value)} placeholder="No change" />}
                {field.hint && <small>{field.hint}</small>}
              </label>)}
            </div>
          </details>)}
          <details className="device-scf-section"><summary>Firmware update</summary>
            <label className="scf-section-enable"><input type="checkbox" checked={draft.includeFirmware} onChange={event => set('includeFirmware', event.target.checked)} /> Include a firmware update</label>
            {draft.includeFirmware && <div className="scf-fields">
              <label><span>action</span><select value={draft.firmwareAction} onChange={event => set('firmwareAction', event.target.value as Draft['firmwareAction'])}><option value="upgrade">upgrade</option><option value="force">force</option></select></label>
              <label><span>file_type</span><select value={draft.firmwareFileType} onChange={event => set('firmwareFileType', event.target.value as Draft['firmwareFileType'])}><option value="firmware">firmware</option><option value="font">font</option></select></label>
              <label><span>firmware URL</span><input type="url" required value={draft.firmwareUrl} onChange={event => set('firmwareUrl', event.target.value)} placeholder="https://..." /></label>
              <label><span>print_before_writing</span><input value={draft.printBeforeFirmware} onChange={event => set('printBeforeFirmware', event.target.value)} /></label>
              <label><span>selftest_after_writing</span><select value={draft.selfTestAfterFirmware} onChange={event => set('selfTestAfterFirmware', event.target.value as Draft['selfTestAfterFirmware'])}>{['none', 'all', 'msw', 'bluetooth', 'network', 'printer', 'printer_diff', 'version'].map(value => <option key={value}>{value}</option>)}</select></label>
              <small>Confirm the firmware file is intended for the selected printer model before sending. Firmware updates can interrupt printing.</small>
            </div>}
          </details>
          <details className="device-scf-section"><summary>SCF preview · credentials masked</summary><pre className="scf-preview">{formatRedactedPreview(scfPreview)}</pre></details>
          <div className="device-config-actions"><button className="primary-button" disabled={busy || !hasScfChanges}>{busy ? 'Sending…' : 'Send SCF to printer'}</button><p>SMCS submission is always non-sticky. Star Fleet records the returned setting ID; cancelling only cancels a request that has not already been applied.</p></div>
        </form> : <p className="state">Your organization role can view configuration activity but cannot change printer settings.</p>}
        <div className="configuration-operations"><h3>Recent SMCS requests</h3>{operations.length === 0 ? <p>No configuration requests recorded for this printer.</p> : operations.map(operation => <div className="configuration-operation" key={operation.id}><div><strong>{operation.status}</strong><small>Setting ID {operation.starSettingId} · {new Date(operation.createdAt).toLocaleString()} · sticky {operation.isSticky ? 'on' : 'off'}</small>{operation.completedAt && <small>Provider completion timestamp: {new Date(operation.completedAt).toLocaleString()} (does not verify each setting)</small>}</div><button className="link-button" disabled={busy} onClick={() => void refreshOperation(operation)}>Refresh</button>{canManage && operation.status !== 'Cancelled' && operation.status !== 'Completed' && <button className="link-button danger" disabled={busy} onClick={() => void cancelOperation(operation)}>Cancel request</button>}</div>)}</div>
      </>}
    </div>}
  </div>;
}
