# Implementation roadmap

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Isolated repo, API/web structure, PostgreSQL setup, docs, CI, test harness | In progress; local DB/CI validation blocked by missing runtime tools |
| 1 Tenant foundation | OIDC, organizations, roles, locations, RLS, invitations, audit, UI | In progress: self-service OIDC sign-in/signup and first-organization onboarding wired; provider setup, invitations and broader team management pending |
| 2 Star integration | Platform account and credentials, two service clients, synthetic Star transport | Not started |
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

Phase 0 baseline plus Phase 1 tenant foundation. Customer SPA OIDC and first-organization onboarding are implemented in source; next complete invitation/membership flows, configure a real OIDC provider, then validate build and tenant isolation in CI.
