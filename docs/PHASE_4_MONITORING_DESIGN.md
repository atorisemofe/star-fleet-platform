# Phase 4 — Device monitoring design

**Status:** Initial monitoring slice implemented; live provider validation remains  
**Scope:** Read-only Star Printer Manager status for devices already registered in Star Fleet  
**Not included:** Easy Deployment registration/configuration, receipts, firmware changes, realtime push, or customer-managed Star accounts

## 1. Goal

Give each customer a reliable view of the latest known status for the printers assigned to that customer's organization, with a timestamp and useful history. The shared SMCS master account is connected once by the Star Fleet platform owner. Customers do not sign into SMCS or approve OAuth access.

## 2. Data flow

1. A platform owner starts **Connect SMCS account**. Star Fleet creates OAuth `state` and a PKCE verifier, then redirects the owner to Star's authorization page.
2. The owner signs into the shared SMCS account and approves the Star Fleet application. Star redirects to Star Fleet's registered callback.
3. The API validates `state`, exchanges the authorization code using the PKCE verifier, and stores the access token and refresh token server-side. The product owner confirmed that SMCS returns a refresh token. The API uses the actual `expires_in` from SMCS and refreshes access without another browser flow. The 3600-second value cited earlier comes from the RFC example and is not yet confirmed as SMCS's actual value.
4. A background worker selects Star device IDs from Star Fleet's own `managed_devices` mapping and requests ASB history from Printer Manager. It does not re-register printers and does not need to enumerate the entire Star account inventory.
5. The API stores a sanitized latest-status cache against the owning `organization_id` and `managed_device_id`. It fetches ASB history from Star when a customer requests a history view; it does not duplicate that history in Star Fleet.
6. Customer APIs return only rows for organizations where the caller has active membership. The browser never chooses an arbitrary Star device ID for a monitoring request.

The SMCS grant is shared across the customer base, so it is a platform-level integration credential. It must be encrypted at rest, excluded from browser storage and logs, and recoverable after deployment replacement or server restart. Refresh-token rotation, if SMCS uses it, must replace the stored token atomically. Verify the token refresh and rotation behavior in the application integration. If refresh fails because the grant is revoked or no longer valid, the platform owner reconnects once; customer observations remain visible but become stale.

## 3. Star API boundary

- Use the existing `StarDeviceId` on each registered `ManagedDevice`.
- Start with the least-privilege Printer Manager **devices** scope shown in the supplied API reference, after confirming that it grants status access for this application. Do not request the receipts scope.
- The supplied latest-status operation has an unspecified response schema and unknown limits, ordering, partial-result behavior, quotas, and status meanings. The initial cache instead uses the latest timestamped ASB history entry. Replace this source only after validating the latest-status payload in a sandbox.
- Use `GET /api/v1/devices/{id}/status/asb` for the latest-observation cache and customer history. The product owner tested it and provided a response containing timestamped status changes. Pass explicit `from` and `to` values so behavior does not depend on the endpoint's 24-hour defaults. Use the response's `updated_at` values to order entries rather than assuming array order.
- Before relying on batch current-status calls or broad history ranges, validate sandbox responses, ordering, empty-range behavior, and response limits. Correlate all results to the requested, database-authorized device IDs; never assign a result to another device based only on array position.
- Keep only allow-listed status fields after the response has been reviewed for sensitive network or configuration data. Do not persist the raw response by default.
- Treat a poll failure, missing result, or old observation as **unknown/stale**, not proof that the printer is offline. Only show Online/Offline/Attention when the mapped Star field's meaning has been confirmed.

## 4. Proposed records

Add tenant-owned current status data with composite organization keys and PostgreSQL RLS. Do not create a long-term local copy of ASB history in the first release:

- **Current status cache:** at most one row per managed device; normalized status, allow-listed details, provider timestamp if supplied, last successful collection time, last attempted collection time, and freshness/error state. This is a replaceable cache for the fleet list, not the history source.
- **ASB history:** fetch from Star on demand for a selected device and explicit time range. Do not duplicate those history entries in Star Fleet unless a later product requirement needs a locally retained archive.
- **SMCS connection state:** one platform-level connection record, independent of customer organizations. OAuth token material is encrypted using a durable key-management mechanism, not stored as plaintext application settings.

The first implementation projects the user-supplied ASB payload into an allow-listed snapshot and labels it as the latest Star observation. It does not infer a health label from `active`, `owned`, or an undocumented status field.

**History retention:** Star's endpoint supplies the ASB history. Its maximum retention period is not established by the supplied reference or the sample response. Do not promise a customer history window until Star's retention and range limits are confirmed. Star Fleet retains only the latest status cache and the necessary fetch metadata in the first release.

## 5. Collection behavior

- Run current-status collection in a server-side background worker; customer browsers read Star Fleet's API and never call SMCS directly. Manual refresh fetches ASB history through the API and updates the cached latest observation.
- Use a conservative, configurable pilot cadence (implemented default: every 15 minutes). The open Devices view refreshes cached summaries every minute; those browser refreshes query Star Fleet's database, not SMCS. Confirm SMCS quotas, rate limits, history response size, and supported model behavior before committing to a production cadence.
- Coordinate work across API instances with a PostgreSQL advisory lock so the same fleet is not polled concurrently.
- Failed calls retain the last successful snapshot and store only safe error categories and timestamps. The next scheduled cycle retries; exponential backoff remains future hardening.
- When one poll fails, retain the last good current-status cache and mark it stale. A provider outage must not erase cached status or masquerade as a printer outage.

## 6. Customer experience

In the organization Devices view, show:

- printer name/model, organization location and station;
- confirmed normalized status, or **Unknown** until its meaning is known;
- **Last checked** and, separately, provider-reported observation time when available;
- a stale indicator when the last successful observation exceeds the configured freshness window;
- a per-device ASB history view queried from Star with explicit start/end dates. If Star has no entries in the requested interval or has aged them out, explain that the provider returned no history; do not fabricate a continuous local timeline.

Phase 4 uses normal API refresh/manual refresh. SignalR and customer alerts remain Phase 5. A platform-owner-only connection panel should show Connected, Reauthorization required, or Not configured, plus the last successful SMCS call. Do not expose token values or raw OAuth errors.

## 7. Security and tenant guarantees

- The scheduled worker may read the platform-wide device mapping, but each current-status cache row is attributed to the organization and managed device selected from the database.
- Customer current-status reads run with the existing membership check and PostgreSQL RLS context. History requests first resolve the device through the caller's tenant-scoped mapping, then call Star with that database-owned device ID. Add negative tests proving an organization cannot read another organization's current status or request its ASB history by changing an organization ID or device ID.
- Do not accept tenant/device ownership from a provider response or browser request. Provider IDs must match the requested, database-authorized set.
- Do not include receipt scopes, receipt endpoints, firmware/settings scopes, firmware operations, or configuration readback in this phase.

## 8. Acceptance checks

1. Platform owner completes the SMCS PKCE consent once; the confirmed refresh token renews access without another browser flow, including after an API restart with durable storage intact.
2. A rejected/revoked refresh grant changes the platform integration state and prompts only the platform owner to reconnect. Customer status is labeled stale; organization/device data remains intact.
3. The worker queries only registered and mapped device IDs, never a full-account inventory for customer display.
4. A latest-status response is parsed into an allow-listed model, including missing/partial results and an unknown status value.
5. The ASB history endpoint returns entries for an explicit range; empty ranges and provider errors are represented accurately. Tenant isolation tests cover the current cache and history proxy under the restricted API database role/RLS policies.
6. CI uses a fake Printer Manager client and sanitized fixtures; no live credentials or device mutations are used in CI.
7. The pilot cadence, batch size, retention, provider quotas, and SMCS application approval are documented before enabling production polling.

## 9. Gates before live monitoring

The product owner confirmed that SMCS returns a refresh token. Verify refresh-token rotation, lifetime/revocation behavior, the actual access-token `expires_in`, and restart recovery in the integration. Also verify current-status payload shape, ASB history range/retention, supported models, batching, quotas, and the Star application's approval for the hosted multi-customer service. No firmware or printer-setting write is permitted as part of this monitoring phase.

## 10. Suggested implementation sequence

1. Implemented: platform-owner PKCE connection and callback, PostgreSQL encrypted token storage, access-token refresh, connection state, and shared Printer Manager client.
2. Implemented: tenant-scoped ASB history endpoint, latest-observation cache with RLS, 15-minute collector coordinated by a PostgreSQL advisory lock, auto-refreshing Devices view, and manual refresh that updates the cache and history.
3. Next: add fake-provider contract and tenant-isolation tests, run hosted CI, then validate against an approved SMCS account/device and document token rotation, status semantics, response size, quotas, and history retention.

The cadence, Star-provided history window, normalized health labels, and final current-status fields remain subject to the validation gates above.
