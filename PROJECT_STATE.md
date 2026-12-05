# Project state

- **Project:** Star Fleet — Independent Build
- **Phase:** Phase 1 tenant foundation
- **Checkpoint:** `initial-tenant-slice` (local Git history; current branch is `main`)
- **Isolation:** New repository at this workspace root. No Claude project files were present or used.
- **Last completed work:** Added SPA OIDC entry, first-organization onboarding, invitation and membership APIs/UI, verified-email invite acceptance, ownership transfer, exact issuer/subject platform-admin gate, read-only platform overview, Star Printer Manager device inventory client, and tenant-scoped device mapping/UI.
- **Implemented:** Create/list organizations; creator becomes OrgOwner; create/list locations; Owner/Admin location writes; invitation links with hashed tokens and seven-day expiry; membership role changes/removal and owner transfer; platform owner can assign a shared-account device to one tenant; customer can see only assigned devices and set their location.
- **Database changes:** `db/migrations/0001_tenant_foundation.sql`, `0002_team_invitations.sql`, and `0003_managed_devices.sql`; Compose runs all three only on a fresh volume. Existing volumes need 0002 and 0003 applied manually.
- **Tests:** GitHub Actions run #2 passed on source commit `c8413b6`: PostgreSQL initialization, API tenant-isolation test and React production build all succeeded. This workspace cannot repeat those commands because its .NET and Node dependencies are unavailable.
- **Environment limitations:** Node 24/npm 11 and Git are present. .NET SDK, Docker, PostgreSQL client/server and frontend packages are unavailable. Offline npm lock generation failed because React metadata is not cached. External Star credentials and calls were not used.
- **Known gaps:** No OIDC provider or Star token is configured; invite delivery is a copyable link and requires a verified email claim; Star adapter uses a server-side access token with no refresh lifecycle; device registration via Easy Deployment, live status/configuration, and a full platform-owner customer support console are not implemented; production migration automation and deeper RLS negative tests remain.
- **Next tasks:** 1) Run CI for this expanded change and fix any compile/schema issues. 2) Apply migrations to an existing local DB volume. 3) Select/configure OIDC and its verified email claim. 4) Verify Star OAuth refresh behavior and implement Easy Deployment registration before enabling real customer devices.
- **Pending product-owner decisions:** None needed for this initial foundation; previously approved shared master account and organization role model are carried forward. OIDC implementation choice remains open in the project brief.
