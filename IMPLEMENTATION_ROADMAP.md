# Implementation roadmap

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Isolated repo, API/web structure, PostgreSQL setup, docs, CI, test harness | In progress; local DB/CI validation blocked by missing runtime tools |
| 1 Tenant foundation | OIDC, organizations, roles, locations, RLS, invitations, audit, UI | Implemented in source: self-service onboarding, tenant-scoped views, verified-email invites, team roles and platform-owner access; provider setup and CI validation remain |
| 2 Star integration | Platform account and credentials, two service clients, synthetic Star transport | In progress: read-only Printer Manager inventory adapter and owner-controlled tenant mapping; OAuth lifecycle and Easy Deployment client pending |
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

Phase 1 tenant foundation and initial Phase 2 Star inventory work. Next validate the updated migrations, team invitation lifecycle, platform-owner mapping path, and React build in GitHub Actions; then configure real OIDC and Star test credentials before registration and live integration work.
