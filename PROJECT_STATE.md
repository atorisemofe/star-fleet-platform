# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 1 tenant foundation, Phase 2 Star clients, Phase 3 registration and initial Phase 6 configuration
- **Checkpoint:** Open GitHub PR #1, branch `phase-1-customer-onboarding`
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** Added a tenant-scoped SCF catalog. Operators, Admins and Owners can upload configurations, assign them to multiple locations, and set location defaults used by device registration.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; create/list/update/delete locations; Owner/Admin location writes; verified-email invitation links and role changes; platform-owner device assignment; customer-visible tenant device mappings; registration sessions persist in PostgreSQL, poll Star every two seconds, and map the returned printer only after authorization.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql` through `0005_organization_configurations.sql`; Compose runs all five only on a fresh volume. Existing volumes need unapplied migrations run manually in order.
- **Tests:** GitHub Actions run #20 passed PostgreSQL initialization, API integration tests (including Operator configuration upload, multi-location assignment, and default selection during registration), and the React production build.
- **Environment limitations:** Node 24/npm 11 and Git are present. .NET SDK, Docker, PostgreSQL client/server and frontend packages are unavailable. Offline npm lock generation failed because React metadata is not cached. External Star credentials and calls were not used.
- **Known gaps:** No OIDC provider or Star credentials are configured; invite delivery is a copyable link and requires a verified email claim; Printer Manager uses a server-side access token with no refresh lifecycle; applying configurations to already registered printers, configuration revision/deletion, full live status, production migration automation, registration-worker concurrency across multiple API instances, and deeper RLS negative tests remain.
- **Next tasks:** 1) Review and merge PR #1. 2) Configure an OIDC provider and verified email claim. 3) Configure approved Star test credentials, then test registration against one printer before expanding integration behavior.
- **Pending product-owner decisions:** None needed for this initial foundation; previously approved shared master account and organization role model are carried forward. OIDC implementation choice remains open in the project brief.
