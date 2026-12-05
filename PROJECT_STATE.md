# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 1 tenant foundation, Phase 2 Star clients and Phase 3 registration
- **Checkpoint:** Open GitHub PR #1, branch `phase-1-customer-onboarding`
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** Added customer onboarding and team access, location CRUD, tenant/platform audit streams, read-only Printer Manager inventory, and a durable Easy Deployment registration flow with background polling and customer UI.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; create/list/update/delete locations; Owner/Admin location writes; verified-email invitation links and role changes; platform-owner device assignment; customer-visible tenant device mappings; registration sessions persist in PostgreSQL, poll Star every two seconds, and map the returned printer only after authorization.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql` through `0004_device_registration.sql`; Compose runs all four only on a fresh volume. Existing volumes need unapplied migrations run manually in order.
- **Tests:** GitHub Actions run #14 passed before registration changes. Registration is not yet CI-validated. Earlier runs passed PostgreSQL initialization, two API integration tests (tenant isolation/location audit history and verified invitation membership), and the React production build. Updated NuGet dependencies produced no advisory warnings in runs #12–14.
- **Environment limitations:** Node 24/npm 11 and Git are present. .NET SDK, Docker, PostgreSQL client/server and frontend packages are unavailable. Offline npm lock generation failed because React metadata is not cached. External Star credentials and calls were not used.
- **Known gaps:** No OIDC provider or Star credentials are configured; invite delivery is a copyable link and requires a verified email claim; Printer Manager uses a server-side access token with no refresh lifecycle; live status/configuration, full platform support tooling, production migration automation, registration-worker concurrency across multiple API instances, and deeper RLS negative tests remain.
- **Next tasks:** 1) Validate registration migration, background worker, and UI in CI. 2) Review and merge PR #1. 3) Configure an OIDC provider and verified email claim. 4) Configure approved Star test credentials, then test registration against one printer before expanding integration behavior.
- **Pending product-owner decisions:** None needed for this initial foundation; previously approved shared master account and organization role model are carried forward. OIDC implementation choice remains open in the project brief.
