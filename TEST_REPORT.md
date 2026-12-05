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
