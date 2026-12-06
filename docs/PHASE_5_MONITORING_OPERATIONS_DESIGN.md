# Phase 5 — Monitoring operations and customer alerts

**Status:** Proposal — requires product-owner approval  
**Predecessor:** Phase 4 read-only SMCS monitoring  
**Scope:** Turn the Phase 4 status cache into a tenant-scoped fleet overview and actionable, deduplicated customer alerts  
**Not included:** Firmware or printer-setting writes, remote commands, customer-managed SMCS accounts, multi-vendor monitoring, or real-time push

## 1. Goal

Give each customer a clear view of the current condition of printers assigned to that customer's organization, and notify the right organization members when a confirmed issue needs attention. Alerts must be based on observed Star data, preserve the distinction between a printer problem and a monitoring/provider problem, and remain isolated by organization.

The Phase 4 system remains the source for observations: the API background worker checks mapped printers every 15 minutes by default, stores one sanitized latest-status snapshot per device, and reads detailed ASB history from Star on demand. The browser reads Star Fleet APIs only. Customer identity is managed by an external OIDC provider; organization membership, roles, device ownership, and alert recipients remain authoritative in Star Fleet's database.

## 2. OIDC and customer identity recommendation

OpenID Connect (OIDC) is the sign-in layer built on OAuth 2.0. OAuth 2.0 is primarily how an application obtains authorization to call a protected API; OIDC adds a standard way to authenticate a person and return an ID token describing the authenticated identity. The customer SPA uses Authorization Code with PKCE. The API validates the access token intended for Star Fleet's API, then resolves the identity by the validated issuer and subject and loads active organization membership from Star Fleet's database.

**Recommendation: Microsoft Entra External ID, using an external/customer tenant.** It is purpose-built for customer-facing identity. Microsoft's current published pricing gives the core External ID offering its first 50,000 monthly active users at no cost; premium add-ons are billed separately, and an Azure subscription is required for billing. Interactive customer sign-ins use the MAU model; the M2M add-on is a separate charge if later used for client-credentials service authentication. This is a cost-conscious starting point for the current React + ASP.NET product, while keeping authentication behind OIDC so the application is not coupled to Microsoft-specific identity claims.

Auth0 is the strongest alternative if its developer experience and customer identity tooling materially reduce implementation time; its current Free plan lists up to 25,000 external active users, with paid-plan pricing/features depending on the selected B2C or B2B use case. Okta Customer Identity is a capable enterprise option, but its current public pricing starts with a required $3,000/month platform billed annually, which is difficult to justify at this stage.

This is a recommendation, not a recorded vendor approval. Keep the provider configurable through standard OIDC issuer, audience, and client settings. Do not make provider user IDs, email addresses, groups, or organization claims the authorization source for tenant access. Do not build or host an OIDC token issuer in Star Fleet.

OIDC is separate from Star's SMCS OAuth connection. The platform owner connects the shared SMCS account once; customers do not approve Star access or receive SMCS tokens.

## 3. Phase 4 assumptions and monitoring semantics

- The API calls Printer Manager using only database-mapped `StarDeviceId` values. It does not re-register devices or enumerate provider inventory for customer pages.
- The collector stores a sanitized latest observation and collection metadata. It does not copy Star's ASB history into Star Fleet.
- The default scheduled poll is every 15 minutes. The open Devices view refreshes Star Fleet's cached summary every minute; this is not an SMCS poll. Manual refresh is an explicit provider request.
- The latest timestamped ASB record is an observation, not proof of a continuous state or an instantaneous live reading. UI and alert copy must show both provider observation time (when present) and Star Fleet's last successful check.
- A failed SMCS call, revoked token, missing history record, empty time range, expired history, or unrecognized status must produce **Unknown/Stale** or an integration-health condition. It must never be converted into **Printer offline** without confirmed provider semantics.
- A confirmed ASB boolean may support an alert only after its meaning has been validated for the supported printer models. Unknown, missing, or partial fields are represented as unknown and do not create false healthy states.

## 4. Scope

### 4.1 Fleet overview

Provide an organization-scoped monitoring view with:

- a summary of printers by confirmed status and freshness;
- filters for organization location, station, printer model, and status;
- each mapped device's name/model, location, station, current normalized condition, observation time, last check time, and any open alert;
- a clear distinction between **Online/Offline** (only where Star semantics are verified), **Attention**, and **Unknown/Stale**;
- a device detail view containing available Star ASB history and active/resolved alert history.

Do not present a single fleet “healthy” count when a material part of the fleet is unknown or stale. Show the unknown/stale count separately.

### 4.2 Initial alert conditions

The first release should support a small set of fixed, well-defined conditions:

1. **Printer offline** — only if the chosen Star status field and its semantics are confirmed for the model. A stale observation alone is insufficient.
2. **Paper out** — based on a validated `paper_end` observation.
3. **Cover open** — based on a validated `cover_status` observation.
4. **Printer attention/error** — for a reviewed allow-list of actionable ASB fields, such as auto-cutter, head thermistor, paper jam, or unrecoverable error. Do not treat every diagnostic field as a customer alert.
5. **Status stale** — no successful usable observation within the configured freshness window. This is an observation/monitoring condition, not a printer offline condition.
6. **SMCS integration unavailable** — a platform-level condition for the platform owner when authorization or provider access fails. Do not create one customer printer alert per device during a shared-account outage.

The exact alertable fields and any model-specific exceptions are a release gate. Keep field mapping in a documented provider adapter/catalog, not scattered through UI components.

### 4.3 Policy and notification experience

For the first customer release, provide an organization alert policy with safe defaults. Owners and admins can enable or disable supported alert categories and choose eligible recipients from active organization members. Operators can view and acknowledge alerts. Viewers can view alert state and history. Only active members may be recipients; suspended, removed, or invited members cannot receive new notifications.

Deliver alerts in the in-app notification center and by transactional email. Email delivery must use a separately configured transactional provider; provider selection, verified sending domain, bounce handling, and unsubscribe/notification preferences are deployment gates. Do not send SMS, use personal SMTP credentials, or include tokens, raw provider payloads, receipt data, or network credentials in message content.

Email is an at-least-once external side effect. Use an outbox and idempotency key so retries do not create duplicate alert episodes or uncontrolled repeated email. The in-app alert remains the source of truth even if email delivery is delayed or fails.

## 5. Alert lifecycle and deduplication

Model an alert as a condition episode attached to one organization-owned managed device, not as one row per poll.

- **Open:** a new actionable condition is confirmed.
- **Acknowledged:** an authorized member has taken responsibility; the condition may still be active.
- **Resolved:** a subsequent usable observation confirms the condition is no longer present, or an authorized administrator closes it with an audit reason when the device was removed or the condition was invalidated.
- **Reopened/new episode:** if a resolved condition returns, create a new episode linked to the prior one.

Deduplicate using a stable key such as organization, managed device, condition code, and active episode. Repeated polls while the same condition remains true update the last-observed timestamp and count; they do not create a new alert or email every 15 minutes. Send one notification at the transition into Open. A repeat reminder, if enabled, must use an explicit cooldown and be configurable; default to no repeat email until a product owner approves a reminder interval. Send a resolution notification only when the organization policy requests it.

For stale alerts, require the configured freshness threshold to be exceeded and avoid generating one alert per missed poll. On recovery, close the stale episode. A shared SMCS outage or reauthorization requirement pauses device-condition evaluation for affected devices and reports the integration condition to the platform owner.

Manual acknowledgment or administrative closure must include the actor, timestamp, organization context, and optional reason in the audit trail. Acknowledgment does not modify printer state and cannot suppress a separate new condition.

## 6. Proposed records

Use organization-scoped keys and foreign keys throughout; add migrations with explicit PostgreSQL RLS policies. Exact names may follow the existing entity conventions.

- **Organization monitoring policy:** enabled alert categories, freshness threshold, eligible recipients, notification channels, and resolution/reminder preferences. Store safe defaults; enforce configured bounds.
- **Monitoring alert episode:** organization ID, managed device ID, condition code, severity, lifecycle state, first/last observed time, observation reference or sanitized field summary, acknowledged/resolved actor and times, dedupe key, and lifecycle timestamps.
- **Notification outbox item:** organization ID, alert ID, recipient user ID/email snapshot as required for delivery, message template/version, idempotency key, attempt count, next attempt time, sent time, and safe delivery state.
- **Integration health:** keep SMCS shared-account status platform-scoped. It must not be represented as a customer device condition.

Persist only allow-listed status values needed to explain the alert. Do not store full ASB history or raw provider errors in alert rows. Notification outbox retention and deletion policy must be documented, especially if it contains recipient email snapshots.

## 7. Collection and evaluation flow

1. The scheduled collector obtains its PostgreSQL advisory lock and loads active Star Fleet device mappings.
2. It requests provider data for the authorized mapped Star device IDs and correlates results by provider ID, never array position.
3. It updates the latest sanitized status cache and successful/attempted check metadata while preserving the last good observation on a failure.
4. An evaluator compares the new usable observation with the prior cache and active alert episodes using the organization policy.
5. In one database transaction, it records alert transitions, audit events where required, and notification outbox entries. A cache update without the corresponding alert transition must not leave a notification untraceable.
6. A separate delivery worker sends in-app/email notifications, retries transient failures with bounded exponential backoff and jitter, and marks permanently failing deliveries for operator review.
7. The collector/evaluator/delivery workers use database coordination or a durable job queue so multiple API instances do not send duplicate notifications or process the same due work concurrently.

Provider-wide authentication/rate-limit failures use a circuit-breaker/backoff policy and update platform integration health. They must not cause a tight retry loop or a tenant-wide storm of false device alerts.

## 8. API and UI surface

Illustrative endpoints (final route conventions should follow the current API):

- `GET /api/v1/organizations/{organizationId}/monitoring/summary`
- `GET /api/v1/organizations/{organizationId}/monitoring/alerts?state=&locationId=&stationId=&condition=`
- `GET /api/v1/organizations/{organizationId}/monitoring/alerts/{alertId}`
- `POST /api/v1/organizations/{organizationId}/monitoring/alerts/{alertId}/acknowledge`
- `GET /api/v1/organizations/{organizationId}/monitoring/policy`
- `PUT /api/v1/organizations/{organizationId}/monitoring/policy`
- Platform-owner integration health remains under the platform API and is not exposed as an organization route.

The UI should state when status was observed and last checked, provide clear labels for Unknown/Stale, and show why an alert opened. A notification link must require sign-in and re-check tenant membership; possession of an email link or alert ID grants no access. Do not put raw provider responses or stack traces in customer errors.

## 9. Security, privacy, and tenant guarantees

- Resolve the requesting principal from the validated OIDC `issuer` and `subject`; resolve organization access from active Star Fleet membership. The client-supplied organization ID is only a selector and never proves membership.
- Apply the existing load-then-modify authorization rule to every policy and alert mutation. Use PostgreSQL RLS as a second boundary; include organization ID in composite foreign keys to prevent cross-tenant linkage.
- Validate that every alert's managed device belongs to the same organization before creating, reading, acknowledging, or resolving it.
- Restrict policy changes and recipient management to owners/admins. Enforce role authorization in the API, not only by hiding UI buttons.
- Revalidate recipients immediately before delivery. Do not send new alerts to users who were removed or suspended after the outbox item was created.
- Redact OAuth access/refresh tokens, OIDC tokens, secrets, email addresses where appropriate, and any SCF/network values from logs. Use safe provider error categories and correlation IDs.
- Audit alert policy changes, acknowledgments, administrative closures, recipient changes, and integration reconnects without storing secrets or full ASB payloads.
- Apply rate limits to manual refresh and alert-policy changes; customers must not be able to trigger unbounded calls to Star.

## 10. Reliability, scale, and observability

- Preserve the current latest good status on transient provider failures and mark freshness independently.
- Use bounded retries with exponential backoff and jitter for provider and email failures; respect provider retry-after/rate-limit signals where available.
- Add worker health and lag metrics: last successful SMCS poll, due and completed device checks, provider errors by safe category, stale device count, active alerts by condition, oldest outbox age, delivery failures, and alert transition counts.
- Provide structured logs with correlation IDs and organization/device internal IDs where safe; never log bearer tokens or raw ASB bodies.
- Establish a documented concurrency limit and request budget per poll cycle based on confirmed Star quotas and maximum fleet size. Do not select a production interval or promise instant detection until Star quotas, response limits, and history/current-status behavior have been tested.
- Alert delivery outages must not discard alert episodes. Operators should be able to inspect and retry a failed outbox item without duplicating a delivered message.

## 11. Test and acceptance criteria

1. A customer can view only their own organization summary, devices, alerts, policies, and notification history.
2. Cross-tenant reads and mutations fail when a user changes the organization ID, alert ID, managed-device ID, or station/location filter; integration tests run with the restricted API role and PostgreSQL RLS.
3. OIDC Authorization Code + PKCE sign-in validates issuer, audience, signature, expiry, state, and nonce; the API never treats an ID token as an API access token. An authenticated identity with no active organization membership is denied tenant data.
4. A confirmed status transition creates one alert episode and one notification outbox item. Repeated identical poll results update the active episode and do not create duplicate alerts or emails.
5. A resolved issue followed by a new occurrence creates a new episode and preserves the earlier episode history.
6. A provider failure, empty history range, unknown status field, stale timestamp, or invalid refresh grant does not create a false Offline/Paper out alert.
7. A shared SMCS failure marks integration health unavailable, backs off, preserves last good observations, and avoids one false alert per printer.
8. An alert only resolves after a subsequent usable observation confirms recovery, or an authorized administrator records an audited closure reason.
9. An acknowledged alert remains open until recovery/closure; acknowledgment does not alter cached Star state.
10. Removed or suspended members receive no new notification even if an outbox entry was queued before their membership changed.
11. Email worker retries transient failure with bounded backoff; idempotency prevents duplicate delivery when a worker crashes after send but before database commit. Permanent failures remain inspectable and retryable.
12. Alert policy updates enforce role, field bounds, recipient membership, and audit logging.
13. Alert and outbox retention follows a documented policy; tests verify deletion/redaction behavior without deleting audit records required for compliance.
14. CI uses fake Printer Manager and fake email clients with sanitized fixtures. CI makes no live SMCS calls, sends no real email, and mutates no printer settings.

## 12. Rollout gates

Before enabling customer notifications:

- Phase 4's OAuth callback, refresh-token rotation, expiry, revocation, durable restart recovery, ASB response ordering, range/retention, supported models, quotas, and rate limits are verified with the owner's approved SMCS account and permitted devices.
- Each alert field and Online/Offline interpretation is documented against Star's official status specification and tested against known printer states.
- The production OIDC provider is selected and configured in a customer/external tenant. Redirect/logout URIs, API audience, verified-email behavior, signup and password recovery, account deletion, MFA policy, and support recovery are tested in a production-like environment.
- The API validates the external provider through discovery/JWKS and the existing local development identity cannot be used outside Development.
- A transactional email provider and verified sending domain are configured; opt-in, bounce, suppression, and unsubscribe requirements are decided.
- RLS policies, migrations, backups, token-encryption key handling, outbox recovery, dashboard metrics, and deployment secrets are reviewed before launch.
- A limited pilot confirms alert volume, deduplication, latency under the 15-minute poll cadence, and provider usage cost before expanding to all organizations.

## 13. Suggested implementation sequence

1. Close Phase 4 validation gaps and document confirmed Star field meanings, response limits, token lifecycle, and quotas.
2. Select/configure the production OIDC provider and complete production customer sign-in and membership regression tests. **Recommendation:** Microsoft Entra External ID; product-owner approval remains open.
3. Add tenant-scoped policy, alert-episode, and notification-outbox migrations with RLS and composite organization constraints.
4. Implement provider status normalization and the deterministic alert lifecycle evaluator, using fake-provider fixtures first.
5. Add tenant-authorized alert summary/list/detail and acknowledge/policy APIs, with role tests.
6. Add the customer fleet summary, notification center, alert details, and policy controls.
7. Add transactional email delivery, idempotent outbox processing, backoff, and operator visibility for permanent failures.
8. Run CI and security/tenant-isolation checks; execute a staged pilot with one organization before enabling notifications broadly.

## 14. Decisions required before implementation

- Approve Microsoft Entra External ID, or keep the OIDC provider selection open among Entra External ID, Auth0, and Okta.
- Select a transactional email provider and determine whether the first release sends email, in-app alerts, or both.
- Decide which roles can acknowledge alerts and whether resolution emails are sent by default.
- Approve default freshness threshold and whether stale alerts require one or two missed scheduled checks.
- Approve the exact ASB fields/model coverage that create customer alerts and the severity mapping.
- Decide whether organization admins can create multiple policies or one organization-wide policy in the first release.
- Define customer alert-history and notification-outbox retention periods.

## 15. Explicitly out of scope

- Firmware discovery/update, printer configuration writes, remote reboot/reset, or any other device mutation.
- Copying Star's complete ASB history into Star Fleet or promising retention beyond Star's actual service.
- Customer-owned SMCS OAuth grants or separate Star accounts per customer.
- Multi-vendor support, SMS, real-time push/SignalR, and custom per-device rule scripting.
- Treating an old or missing observation as proof a printer is offline.
