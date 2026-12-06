# Implementation roadmap

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Isolated repo, API/web structure, PostgreSQL setup, docs, CI, test harness | Implemented; GitHub Actions validates PostgreSQL setup, API tests and web build |
| 1 Tenant foundation | OIDC, organizations, roles, locations, RLS, invitations, audit, UI | Implemented in source; end-to-end OIDC still needs provider configuration |
| 2 Star integration | Platform account and credentials, two service clients, synthetic Star transport | Read-only Printer Manager inventory, platform-owner mapping, SCF upload and Easy Deployment client are implemented; Printer Manager token lifecycle remains |
| 3 Registration | Durable registration sessions, ownership and registration UI | Durable owner/admin registration session, background polling, tenant assignment, named station selection and registration UI implemented; CI validated |
| 4 Monitoring | Batch status, observations/history, dashboard | Not started |
| 5 Realtime and alerts | SignalR authorization, reconnect and alerts | Not started |
| 6 Configuration | Profiles, SCF, native batching, durable jobs and uncertainty | Initial station-scoped SCF workflow implemented: one configuration belongs to one station in one organization; registration passes that station's configuration ID. Sharing across stations/locations requires a separate upload. Applying a new configuration to already registered printers is not implemented |
| 7 Advanced device management | Readback, diagnostics, firmware visibility and gated actions | Not started |
| 8 Reporting and audit maturity | Exports, reporting and audit retention | Not started |
| 9 Billing | Plans, entitlements and verified billing events | Not started |
| 10 Resellers | Explicit, revocable delegation | Not started |
| 11 External integrations | Versioned API and customer webhooks | Not started |
| 12 Production readiness | Security, backups, restore, observability and load/recovery checks | Not started |
| 13 Controlled real integration | Approved Star test credentials and verified behavior | Not started; never use live mutation without explicit authorization |

## Current work package

The expanded tenant foundation and initial Phase 2/3 device work are in PR #1. The first Phase 6 slice adds arbitrary named stations under locations, tenant-owned SCF metadata scoped to one station, and registration-time configuration IDs. Migration 0006 converts prior location assignments to stations; if a configuration had been assigned to several locations, only one location retains that configuration and the other stations require their own upload. GitHub Actions run #29 passed PostgreSQL migration initialization, tenant/API integration tests, and the web build. Do not send live configuration uploads or printer mutations except through an explicit customer test action.
