# Phase 5 — Monitoring operations and in-app alerts

**Status:** First vertical slice implemented; remaining Phase 5 work is proposed  
**Predecessor:** Phase 4 read-only SMCS monitoring  
**Scope:** Turn validated ASB observations into tenant-scoped alert episodes with an in-app list, acknowledgment, and resolution  
**Not included:** OIDC provider selection or implementation, email/SMS delivery, configurable alert policies, firmware/configuration writes, remote commands, or real-time push

## 1. Goal

Help an organization understand printer readiness and SMCS connectivity without treating stale data or a shared Star integration failure as a printer condition. Alerts are derived from Star's ASB history through the API, attached to the Star Fleet managed device and organization, and visible only to active members of that organization.

Phase 5's first slice uses the application's existing local development identity and current API membership enforcement. It does not choose or integrate a customer OIDC provider. Provider choice and production customer sign-in work remain a separate later decision and are not a prerequisite for implementing or testing the alert feature.

## 2. Customer identity boundary — OIDC is deferred

The product owner has not selected an OIDC provider. Do not add provider-specific settings, SDK flows, redirect URIs, production login configuration, or provider claims as part of Phase 5.

When customer OIDC is implemented later, the identity provider will authenticate users; Star Fleet's database will continue to decide organization membership, roles, and access. The API must use validated issuer and subject values to resolve the Star Fleet user and active membership. An email, group, organization claim, or client-supplied organization ID must not independently grant tenant access.

Star's platform-owner SMCS OAuth connection remains separate from customer identity. This phase neither changes nor reauthorizes that connection.

## 3. Phase 4 dependencies and observation semantics

- The server collector checks mapped devices every 15 minutes by default. The Devices page refreshes cached summaries and alerts from Star Fleet once a minute while open; browser refreshes do not call SMCS.
- Manual **Refresh status & history** fetches Star's ASB history and updates the latest cache and alert lifecycle.
- The provider history response is ordered using `updated_at`; do not assume the last array item is newest.
- A Star history row is an observation, not proof of a continuous live connection. Show the provider observation time separately from the last successful check.
- A stale or unavailable observation is **Unknown/Stale**, not proof that the printer is disconnected or needs attention. Shared OAuth failure, network error, empty history, and malformed provider data do not create per-device printer alerts.
- The cache and alerts retain only allow-listed status fields, including `asb_version_number`. Star remains the source for detailed ASB history.
- Star documents `on_off_status: false` with `asb_version_number: "0000"` as an indication that the persistent printer-to-SMCS connection has been lost. SMCS can take several tens of seconds to detect that loss. Preserve the version number in status snapshots, history, and API responses so the UI and alert evaluator can distinguish this from an operational offline state.

## 4. Initial fixed alert conditions

The first release uses a fixed mapping in the API; it has no customer-authored rules or configurable thresholds. A condition opens only when its relevant field is explicitly `true`, except the connection conditions: `PrinterDisconnected` opens when `on_off_status` is `false` and `asb_version_number` is `0000`; the printer needs-attention condition opens for `on_off_status: false` when the version is not `0000`.

| Condition code | ASB field | Severity | Customer summary |
| --- | --- | --- | --- |
| `PrinterDisconnected` | `on_off_status == false` and `asb_version_number == "0000"` | Warning | Printer disconnected from SMCS |
| `PrinterOffline` | `on_off_status == false` and `asb_version_number != "0000"` | Warning | Printer needs attention |
| `PaperOut` | `paper_end == true` | Warning | Paper out |
| `PaperNearEnd` | `paper_near_end == true` | Warning | Paper near end |
| `CoverOpen` | `cover_status == true` | Warning | Cover open |
| `PaperJam` | `paper_jam_error == true` | Critical | Paper jam |
| `CutterError` | `auto_cutter_error == true` | Warning | Auto-cutter error |
| `HeadThermistorError` | `head_thermistor_error == true` | Critical | Head thermistor error |
| `UnrecoverableError` | `unrecoverable_error == true` | Critical | Unrecoverable printer error |
| `HighTemperatureStop` | `high_temp_stopping == true` | Critical | Printing suspended due to high head temperature |
| `HoldPrint` | `hold_print_status == true` | Warning | Hold Print is active |
| `CleaningRequired` | `cleaning_notification == true` | Maintenance | Printer cleaning is required |
| `PartsReplacement` | `parts_replacement_notification == true` | Maintenance | Printer parts replacement is due |

The table is a conservative first mapping, not a claim that every field behaves identically on every model. Validate field meaning and supported models before enabling production alerts. A missing/null field neither opens nor resolves an alert. A later explicit false observation resolves an existing episode. Paper near end is included as a warning so customers can act before paper runs out.

## 5. Alert lifecycle and deduplication

An alert represents one active condition episode for one organization-owned device and condition code:

- **Open:** a newly observed condition is active.
- **Acknowledged:** an owner, admin, or operator has taken responsibility. The condition remains open until Star reports recovery.
- **Resolved:** a later usable provider observation explicitly clears the condition.
- **New episode:** if the condition returns after resolution, create a new alert row. Preserve the resolved episode as history.

Repeated polls with the same `updated_at` do not increment the occurrence count or create another alert. A later timestamp while the condition remains active updates `last_observed_at` and `occurrence_count`. A partial unique database index permits only one unresolved episode for a device/condition/organization. An acknowledged episode stays acknowledged during subsequent active observations.

A stale collector, invalid refresh token, empty response, or provider outage does not resolve existing alerts and does not create a printer needs-attention or SMCS-disconnected alert. Preserve the last good status and show monitoring freshness independently.

## 6. Data model and tenant boundaries

Migration `0009_monitoring_alerts.sql` adds a tenant-owned alert episode table with:

- organization and managed-device IDs;
- condition code, severity, lifecycle state, and short summary;
- first/last provider observation times and occurrence count;
- optional acknowledgment actor/time and resolution time.

The table has a composite foreign key to `managed_devices(organization_id, id)`, row-level security, an active-condition unique index, and a cascading delete when a device mapping is removed. It does not store the full ASB response, email addresses, or notification outbox items.

The scheduled collector already runs under the platform write policy for the status cache. It evaluates and writes alerts in the same transaction as the latest sanitized status update. Customer reads run with the caller's tenant membership context. Customer acknowledgment requires an API membership/role check before the endpoint uses the existing platform-write RLS context; RLS is not the user authorization mechanism.

## 7. Collector and manual refresh behavior

1. The background collector acquires its existing PostgreSQL advisory lock and reads the platform's mapped device IDs.
2. It requests explicit Star history for each mapped device and chooses the record with the greatest `updated_at`.
3. It preserves an existing newer cache if a provider response is out of order.
4. For a usable new/current observation, it updates the status cache and applies fixed alert conditions in the same transaction.
5. A condition opens once, remains open while explicitly active, and resolves only when a later usable observation explicitly clears it.
6. Provider failures retain the last successful snapshot and do not run condition transitions.
7. The manual refresh endpoint follows the same ordering, cache, and alert-evaluation rules, then returns the ASB history for display.

There is no separate email or notification-delivery worker in this slice. The in-app alert is the only delivery surface.

## 8. API surface

- `GET /api/v1/organizations/{organizationId}/alerts` returns up to 100 alerts for that organization, with unresolved alerts first.
- `GET /api/v1/organizations/{organizationId}/alerts?state=Open` filters by `Open`, `Acknowledged`, or `Resolved`.
- `GET /api/v1/organizations/{organizationId}/alerts?deviceId={managedDeviceId}` filters to one managed device.
- `POST /api/v1/organizations/{organizationId}/alerts/{alertId}/acknowledge` acknowledges an open alert. Repeating the request is idempotent. A resolved alert cannot be acknowledged.
- Existing tenant-scoped device status/history endpoints remain unchanged except that successful manual refresh updates alerts as well as the cache.

The API never accepts a Star device ID to fetch or mutate customer alert data. It resolves the managed device through the authorized organization and returns the internal managed device ID.

## 9. UI behavior

The customer workspace has an Alerts section and navigation link. It lists the latest active/recent alerts, can filter by state, and shows severity, condition summary, printer, location/station when assigned, first/last observation time, occurrence count, and lifecycle state. Owners/admins/operators can acknowledge open alerts; viewers can only read them.

The alert count and data refresh with the Star Fleet API while the browser page is visible. A status note explains that ASB is the latest reported observation rather than a live connection and that email delivery is not enabled. No email or SMS provider is configured.

The Devices overview also contains a color-coded donut chart for the selected organization's current fleet. Each printer contributes to one segment: Ready, Low paper, Paper empty, Needs attention, Disconnected from SMCS (`on_off_status: false` plus `asb_version_number: "0000"`), Monitoring delayed (under 24 hours), Monitoring unavailable (over 24 hours), No status data yet, or Printer state unknown. The chart uses the latest cached ASB result and collector check timestamp. It does not reconstruct a timeline or replace Star's ASB change history; users can still load that history for an individual printer below.

A monitoring banner appears when any device's last successful check is delayed, unavailable, or has not occurred. It explicitly distinguishes monitoring freshness from confirmed printer connectivity. Only a recent successful ASB observation with `on_off_status == false` and `asb_version_number != "0000"` is categorized as Needs attention. A recent false value with version `0000` is categorized as Disconnected from SMCS; stale status remains a monitoring-freshness category.

## 10. Authorization and auditing

- All alert list queries verify active membership in the requested organization, then set the PostgreSQL tenant context.
- Acknowledgment is available to `OrgOwner`, `OrgAdmin`, and `OrgOperator`; `OrgViewer` receives a forbidden response.
- Cross-organization alert IDs are indistinguishable from missing IDs and return not found.
- Alert acknowledgment writes an append-only tenant audit event with actor, organization, alert, and timestamp.
- The collector is a trusted platform process and is the only alert creator/resolver. Customers cannot submit a condition, observation, severity, organization, or device owner.
- Do not log bearer tokens, refresh tokens, raw provider responses, SCF values, or secrets. Keep provider errors as safe categories.

## 11. Failure and concurrency behavior

- The collector's global advisory lock prevents concurrent scheduled cycles across API instances.
- Database uniqueness protects against duplicate active condition episodes if the worker and manual refresh race.
- Status/cache updates and lifecycle transitions are transactionally grouped. A failed transaction leaves neither a partially updated cache nor an untraceable alert transition.
- Provider failures keep the last good status and existing open alerts. The existing connection-health surface remains the place to diagnose shared SMCS authorization problems.
- Email retries, alert delivery outbox, reminder cooldowns, policy management, and worker health metrics remain future work.

## 12. Acceptance checks

1. A confirmed ASB condition opens one alert with the correct organization, managed device, condition, severity, summary, and provider timestamp.
2. A repeated identical observation does not create another active episode or increment occurrence count.
3. A newer active observation updates the existing episode count/time without creating a duplicate.
4. A later explicit false value resolves the active episode; missing/null status does not open or resolve it.
5. If a resolved condition returns, a new episode can be inserted while the resolved record remains visible in history.
6. Manual refresh and scheduled collection use the same newest-`updated_at` selection and evaluator.
7. A shared Star auth failure, empty history range, invalid JSON, or timeout does not become a needs-attention or paper-out alert and does not erase the cached last good observation.
8. An owner/admin/operator can acknowledge; a viewer cannot; repeated acknowledgment is idempotent; a resolved alert cannot be acknowledged.
9. A non-member cannot list, inspect, or acknowledge another organization's alert by changing organization or alert IDs. Tests exercise PostgreSQL RLS using the restricted application role.
10. Removing a device removes its alert rows through the explicit database cascade and records the device removal in the existing audit history.
11. CI uses fake Star status fixtures, makes no live SMCS requests, sends no email, and performs no printer-setting changes.
12. The production web build succeeds and the API builds/tests with migration 0009 applied.

## 13. Rollout gates

- Validate ASB field meaning and model coverage with permitted devices before enabling alert creation for customer production data.
- Verify the 15-minute cadence, provider range/order/retention/quotas, access-token refresh, refresh-token rotation, revocation handling, and restart recovery under Phase 4 gates.
- Apply migration 0009 exactly once to existing databases after 0008. New databases include it in Compose initialization.
- Verify the development identity remains Development-only and tenant membership checks plus RLS remain active.
- Start with the in-app feed only. Do not advertise email/SMS notifications or instant detection.
- Keep stale/unknown and shared-provider failures distinct from printer condition alerts.

Production customer OIDC configuration remains a later launch requirement, but it does not block Phase 5 development or local/CI verification.

## 14. Suggested implementation sequence

1. Implemented: migration 0009, condition evaluator, transactionally deduplicated alert episodes, tenant-scoped list/filters, owner/admin/operator acknowledgment, and the customer Alerts panel.
2. Run hosted CI against PostgreSQL migration initialization, API integration tests, and production frontend build.
3. Validate the fixed ASB condition map and alert lifecycle with the product owner's permitted Star device.
4. Add stale/integration-health alerting only after separate rules can avoid turning a shared Star outage into per-printer alert noise.
5. Later, after a separate identity-provider decision, configure production customer OIDC and verify the API's issuer/audience validation.
6. Consider email, customizable policies, and delivery outbox only after a transactional email provider and recipient/notification preferences are chosen.

## 15. Decisions deferred or requiring approval

- OIDC vendor selection and production OIDC implementation are deferred and do not block this phase.
- Transactional email/SMS provider and outbound delivery are deferred; current Phase 5 delivers only in-app alerts.
- Fixed alert field mapping and severity are a pilot proposal; verify them against official Star specifications and supported models before production.
- Stale alert thresholds, repeat reminders, customer-configurable policies, and role changes require separate approval.
- The 15-minute collector interval remains configurable and subject to Star quota validation.

## 16. Explicitly out of scope

- OIDC provider procurement, SDK configuration, redirect flows, and production customer sign-in implementation.
- Email/SMS notification delivery, recipients, email templates, send retries, and outbox.
- Customer-authored alert policies, per-device thresholds, and scripting.
- Firmware discovery/update, printer configuration writes, remote reboot/reset, and other device mutations.
- Customer-owned SMCS OAuth grants, multi-vendor monitoring, real-time push/SignalR, or a local copy of Star's full ASB history.
- Interpreting a stale or missing observation as proof the printer is disconnected or needs attention.
