# Implementation roadmap

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Isolated repo, API/web structure, PostgreSQL setup, docs, CI, test harness | Implemented; GitHub Actions validates PostgreSQL setup, API tests and web build |
| 1 Tenant foundation | OIDC, organizations, roles, locations, RLS, invitations, audit, UI | Implemented in source; end-to-end OIDC still needs provider configuration |
| 2 Star integration | Platform account and credentials, two service clients, synthetic Star transport | Initial read-only Printer Manager inventory and platform-owner device mapping are implemented; token lifecycle and Easy Deployment client remain |
| 3 Registration | Durable registration sessions, ownership and registration UI | Not started |
| 4 Monitoring | Batch status, observations/history, dashboard | Not started |
| 5 Realtime and alerts | SignalR authorization, reconnect and alerts | Not started |
| 6 Configuration | Profiles, SCF, native batching, durable jobs and uncertainty | Not started |
| 7 Advanced device management | Readback, diagnostics, firmware visibility and gated actions | Not started |
| 8 Reporting and audit maturity | Exports, reporting and audit retention | Not started |
| 9 Billing | Plans, entitlements and verified billing events | Not started |
| 10 Resellers | Explicit, revocable delegation | Not started |
| 11 External integrations | Versioned API and customer webhooks | Not started |
| 12 Production readiness | Security, backups, restore, observability and load/recovery checks | Not started |
| 13 Controlled real integration | Approved Star test credentials and verified behavior | Not started; never use live mutation without explicit authorization |

## Current work package

The expanded tenant foundation and initial Phase 2 inventory work are in PR #1. GitHub Actions run #13 passed the database initialization, API tests, and production web build. Next, configure an OIDC provider and Star test credentials before implementing durable printer registration and live integration behavior. Do not send unapproved live mutations to Star services.
