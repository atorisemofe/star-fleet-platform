# Star Fleet

Independent Star Micronics fleet-management SaaS build. This repository is isolated from the separate Claude implementation. The current checkpoint contains the Phase 0 foundation and an initial Phase 1 organization/location vertical slice.

## Current checkpoint

- ASP.NET Core API source targeting .NET 10 with PostgreSQL / EF Core.
- React + TypeScript organization and location screen.
- PostgreSQL schema with tenant RLS policies and append-only audit event permissions.
- Local development identity headers; production requires a configured OIDC issuer and audience.
- Supplied Star API references stored under `docs/star-api/`. No live Star API calls have been made.

See [PROJECT_STATE.md](PROJECT_STATE.md) for implemented scope and the next tasks.
GitHub Actions CI runs the PostgreSQL tenant-isolation test and builds the web application. The latest completed run on the initial source checkpoint passed both steps. This local execution workspace still lacks the SDK and dependencies for local reruns.

## Local prerequisites

- .NET 10 SDK
- Node.js 24 and npm
- Docker Compose with PostgreSQL support

The current execution workspace does not have .NET, Docker or PostgreSQL installed, so these commands have not been run here.

## Run locally

1. Start a fresh local database: `docker compose up -d postgres`. The SQL bootstrap runs only when the database volume is first created.
2. Run the API: `dotnet run --project src/StarFleet.Api`.
3. In another terminal, run the UI:
   ```sh
   cd src/StarFleet.Web
   npm install
   npm run dev
   ```
4. Open <http://localhost:5173>. Development requests use a local identity header, accepted only while the API runs in Development.

The local PostgreSQL script uses fixed development-only passwords. Replace them before using any shared environment. It is a bootstrap migration, not a production secret-management pattern.

## API

- `GET /health/live`
- `GET /health/ready`
- `GET /api/v1/organizations`
- `POST /api/v1/organizations`
- `GET /api/v1/organizations/{organizationId}/locations`
- `POST /api/v1/organizations/{organizationId}/locations`
- OpenAPI document: `/openapi/v1.json`

Production token validation expects `Authentication:Issuer` and `Authentication:Audience`. The direct SPA vs BFF decision remains open; the UI authentication path must not be treated as complete.
