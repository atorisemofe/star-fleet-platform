# Known issues and blockers

- .NET 10 SDK is absent in this execution environment; C# compile and test results are unknown.
- Docker and PostgreSQL are absent; SQL bootstrap, database mappings and RLS have not executed.
- npm package metadata is not cached and package registry access is blocked here; no package lock or UI build output was produced.
- Identity provider and direct-SPA/BFF approach are unresolved. The development identity handler is not production authentication.
- Membership invitation and lifecycle operations are not implemented.
- SQL bootstrap has a fixed local-only password and is intended for a fresh local Docker volume. It is not a production migration process.
- RLS currently protects locations and audit events only. The policies require real PostgreSQL positive and negative tests.
- CI workflow is authored but has not run; npm lockfile generation remains unverified.
- No live Star credentials, requests or device operations have been used.
