# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 1 tenant foundation and customer onboarding; initial Star registration and station-scoped configuration workflows
- **Checkpoint:** Open GitHub PR #1, branch `phase-1-customer-onboarding`
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** Added arbitrary named printer stations under locations and made each station own its SCF configuration. Registration now sends that station's Star configuration ID, and multiple printers can be registered to the same station.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; manage locations and stations; verified-email invitation links and role changes; platform-owner device assignment; customer-visible tenant device mappings; durable Star registration sessions; SCF upload and station-specific replacement; RLS tenant boundaries for organization-owned records.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql` through `0006_printer_stations.sql`; Compose runs all six only on a fresh volume. Existing volumes with migrations 0001–0005 applied must run 0006 once.
- **Tests:** GitHub Actions run #29 passed PostgreSQL initialization/migration, API integration tests for station creation, station-specific registration and tenant isolation, and the production web build. The frontend production build also passed locally.
- **Environment limitations:** Node 24/npm 11 and Git are present. This execution workspace has no .NET SDK, Docker or PostgreSQL client/server, so the API suite ran in hosted CI. No Star credentials or live provider calls were used.
- **Known gaps:** No OIDC provider or Star credentials are configured; invite delivery is a copyable link and requires a verified email claim; Printer Manager access tokens have no refresh lifecycle; existing-device configuration application, live status, production migration automation, and registration-worker concurrency across multiple API instances remain.
- **Next tasks:** 1) Review PR #1. 2) Apply migration 0006 to an existing development database. 3) Test creating multiple named stations under one location, uploading station-specific SCFs, and registering printers to each station. 4) Start Phase 4 Monitoring: define and implement device status collection, status history, and a tenant-scoped monitoring view. Configure an OIDC provider and verified email claim before customer sign-in.
- **Pending product-owner decisions:** Identity-provider vendor and production migration/secret-management processes remain open; the station hierarchy and organization-only configuration ownership are decided.
