# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 0 foundation / Phase 1 tenant foundation
- **Checkpoint:** `initial-tenant-slice` (local Git history; current branch is `main`)
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** API/web scaffolds, PostgreSQL schema bootstrap, initial organization/location screens and endpoints, local development-only identity, PostgreSQL-backed cross-tenant API test, CI workflow, copied Star API reference bundle and baseline project docs.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; create/list locations; Owner/Admin location writes; membership-based organization list and tenant route checks; RLS for locations/audit; organization/location audit events within business transactions.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql`; SQL bootstrap uses separate local API role. No migration has been executed in this environment.
- **Tests:** One PostgreSQL-backed API integration test is authored. Not executed. No build or test is claimed as passing.
- **Environment limitations:** Node 24/npm 11 and Git are present. .NET SDK, Docker, PostgreSQL client/server and frontend packages are unavailable. Offline npm lock generation failed because React metadata is not cached. External Star credentials and calls were not used.
- **Known gaps:** OIDC is not wired to a provider; direct SPA versus BFF is open; invitations/member-management screens and endpoints are absent; local CI has not run; schema migration automation absent; RLS needs PostgreSQL execution and negative tests; package versions not restored/verified.
- **Next tasks:** 1) Validate build in a .NET 10 + Docker environment. 2) Run PostgreSQL migration and cross-tenant test with restricted `starfleet_app` role. 3) Fix compile/runtime issues. 4) Add invitation and membership lifecycle with last-owner protection. 5) Decide OIDC browser flow before implementing sign-in.
- **Pending product-owner decisions:** None needed for this initial foundation; previously approved shared master account and organization role model are carried forward. OIDC implementation choice remains open in the project brief.
