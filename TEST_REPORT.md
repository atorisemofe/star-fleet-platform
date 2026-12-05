# Test report

## 2026-12-05 — initial checkpoint

- `dotnet test StarFleet.slnx`: blocked; command not found (exit 127).
- `node --version`: v24.22.3.
- `npm --version`: 11.19.1.
- `npm install --package-lock-only --ignore-scripts --offline`: failed with `ENOTCACHED` for `@types/react`; no lockfile generated.
- `npm run build`: blocked; `tsc` is not installed because package installation could not access cached dependencies.
- Python JSON parsing passed for the package manifest, TypeScript config, launch settings and supplied API JSON catalogs.
- `git diff --cached --check` passed after imported API references were marked as source data.
- Docker/PostgreSQL executables: not present.
- API test source exists but was not executed.
- No API build, database migration, UI build, Star request or device operation was executed.

## 2026-12-05 — GitHub Actions run #2

- Repository: `atorisemofe/star-fleet-platform`
- Commit: `c8413b6ca88f0687d161674dc30cd891f729b4a4`
- Workflow: `ci`, run 2, conclusion **success**.
- PostgreSQL 17.6 Compose initialization: passed.
- `dotnet test StarFleet.slnx --configuration Release`: passed, including the PostgreSQL-backed organization/location cross-tenant test.
- `npm install --no-audit --no-fund && npm run build`: passed.
- The environment run validates this initial slice only. Deeper PostgreSQL RLS bypass tests, OIDC, invitations, Star API behavior and live device operations remain unverified.
