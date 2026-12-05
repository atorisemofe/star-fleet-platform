# Test strategy

## Current tests

`TenantFoundationTests` uses ASP.NET `WebApplicationFactory` and a real PostgreSQL test database selected by `STARFLEET_TEST_CONNECTION`. It verifies that a user who creates an organization can add a location and that an unrelated user cannot read that location. Apply the schema bootstrap to a clean test database first.

The GitHub Actions workflow starts the local PostgreSQL Compose service, then runs `dotnet test StarFleet.slnx` and the Vite production build. This workflow is authored but has not yet executed.

## Required validation

- Build API and frontend on pinned supported runtimes.
- Run API integration tests against real PostgreSQL; do not substitute EF InMemory for RLS or concurrency guarantees.
- Verify missing/invalid identity, suspended membership, OrgViewer write denial, tenant ID tampering and audit atomicity.
- Verify RLS with the restricted application role, including no tenant context and cross-tenant ID attempts.
- Add last-owner and concurrent-membership tests before membership mutations are enabled.
- Add accessibility checks and browser tests once the UI toolchain is available.
- Add synthetic Star HTTP tests before connecting any Star client.

No test result is marked successful until the command has actually run.
