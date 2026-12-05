# Implementation roadmap

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Isolated repo, API/web structure, PostgreSQL setup, docs, CI, test harness | Implemented; GitHub Actions validates PostgreSQL setup, API tests and web build |
| 1 Tenant foundation | OIDC, organizations, roles, locations, RLS, invitations, audit, UI | Implemented in source; end-to-end OIDC still needs provider configuration |
| 2 Star integration | Platform account and credentials, two service clients, synthetic Star transport | Read-only Printer Manager inventory, platform-owner mapping and Easy Deployment client are implemented; Printer Manager token lifecycle remains |
| 3 Registration | Durable registration sessions, ownership and registration UI | Durable owner/admin registration session, background polling, tenant assignment and registration UI implemented; CI validated |
| 4 Monitoring | Batch status, observations/history, dashboard | Not started |
| 5 Realtime and alerts | SignalR authorization, reconnect and alerts | Not started |
| 6 Configuration | Profiles, SCF, native batching, durable jobs and uncertainty | Tenant-scoped SCF upload/catalog, reusable multi-location assignments and location-default registration are implemented in source; validating in CI |
| 7 Advanced device management | Readback, diagnostics, firmware visibility and gated actions | Not started |
| 8 Reporting and audit maturity | Exports, reporting and audit retention | Not started |
| 9 Billing | Plans, entitlements and verified billing events | Not started |
| 10 Resellers | Explicit, revocable delegation | Not started |
| 11 External integrations | Versioned API and customer webhooks | Not started |
| 12 Production readiness | Security, backups, restore, observability and load/recovery checks | Not started |
| 13 Controlled real integration | Approved Star test credentials and verified behavior | Not started; never use live mutation without explicit authorization |

## Current work package

The expanded tenant foundation and initial Phase 2/3 device work are in PR #1. The first Phase 6 slice adds tenant-owned SCF metadata, operator-managed multi-location assignment, a per-location default, and registration-time configuration IDs. GitHub Actions run #20 passed migration 0005 initialization, tenant/API integration tests, and the web build. Do not send live configuration uploads or printer mutations except through an explicit customer test action.
