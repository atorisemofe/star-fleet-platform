# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 1 tenant foundation
- **Checkpoint:** `initial-tenant-slice` (local Git history; current branch is `main`)
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** API/web scaffolds, PostgreSQL schema bootstrap, initial organization/location screens and endpoints, local development-only identity, PostgreSQL-backed cross-tenant API test, CI workflow, copied Star API reference bundle and baseline project docs. Added provider-neutral SPA OIDC Authorization Code + PKCE flow, in-memory access-token storage, sign-in/sign-up entry, and first-organization onboarding UI.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; create/list locations; Owner/Admin location writes; membership-based organization list and tenant route checks; RLS for locations/audit; organization/location audit events within business transactions.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql`; SQL bootstrap uses separate local API role. No migration has been executed in this environment.
- **Tests:** GitHub Actions run #2 passed on source commit `c8413b6`: PostgreSQL initialization, API tenant-isolation test and React production build all succeeded. This workspace cannot repeat those commands because its .NET and Node dependencies are unavailable.
- **Environment limitations:** Node 24/npm 11 and Git are present. .NET SDK, Docker, PostgreSQL client/server and frontend packages are unavailable. Offline npm lock generation failed because React metadata is not cached. External Star credentials and calls were not used.
- **Known gaps:** No OIDC provider is configured; provider-hosted signup URL may need provider-specific setup; invitation/member-management screens and endpoints are absent; schema migration automation absent; deeper RLS-specific negative tests remain; this workspace cannot restore/build dependencies.
- **Next tasks:** 1) Add invitation and membership lifecycle with last-owner protection. 2) Configure a real OIDC tenant, SPA client, callback/logout URLs and API audience. 3) Validate build in CI and run PostgreSQL tenant-isolation checks with restricted `starfleet_app` role. 4) Proceed to Star account/device integration.
- **Pending product-owner decisions:** None needed for this initial foundation; previously approved shared master account and organization role model are carried forward. OIDC implementation choice remains open in the project brief.
