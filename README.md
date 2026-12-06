# Star Fleet

Independent Star Micronics fleet-management SaaS build. This repository is isolated from the separate Claude implementation. The current checkpoint contains the Phase 0 foundation and Phase 1 customer onboarding, organization/location management, and printer-station configuration.

## Current checkpoint

- ASP.NET Core API source targeting .NET 10 with PostgreSQL / EF Core.
- React + TypeScript organization, location, and station management screen.
- PostgreSQL schema with tenant RLS policies and append-only audit event permissions.
- Local development identity headers; production uses external OIDC Authorization Code + PKCE and requires a configured issuer and audience.
- Customer self-service entry: a customer signs up with the configured identity provider, then creates an organization; the first organization creator becomes its owner.
- Tenant-scoped team invitations and member roles, plus a separate platform-owner overview.
- Initial Star Printer Manager inventory adapter and owner-controlled device assignment. The adapter is read-only and requires a server-side access token.
- Supplied Star API references stored under `docs/star-api/`. No live Star API calls have been made.

See [PROJECT_STATE.md](PROJECT_STATE.md) for implemented scope and the next tasks.
The latest completed GitHub Actions run passed PostgreSQL initialization, API integration tests, and the production web build. This local execution workspace lacks .NET and Docker for local API test reruns.

## Local prerequisites

- .NET 10 SDK
- Node.js 24 and npm
- Docker Compose with PostgreSQL support

The current execution workspace does not have .NET, Docker or PostgreSQL installed, so these commands have not been run here.

## Run locally

1. Start a fresh local database: `docker compose up -d postgres`. The six SQL bootstrap files run only when the database volume is first created. If you already have a volume from an earlier slice, apply the missing migrations from the repository root:
   ```sh
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0002_team_invitations.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0003_managed_devices.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0004_device_registration.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0005_organization_configurations.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0006_printer_stations.sql
   ```
2. Run the API: `dotnet run --project src/StarFleet.Api`.
3. In another terminal, run the UI:
   ```sh
   cd src/StarFleet.Web
   npm install
   npm run dev
   ```
4. Open <http://localhost:5173>. Development requests use a local identity header, accepted only while the API runs in Development.

## Customer sign-in configuration

The local UI uses the development identity above. For a customer build, copy `src/StarFleet.Web/.env.example` to `src/StarFleet.Web/.env.local`, set the OIDC authority and public SPA client ID, and register the exact callback URI `/auth/callback` and logout URI with the identity provider. Configure `Authentication__Issuer`, `Authentication__Audience`, and `Web__Origin` for the API. The OIDC client must be a public client using Authorization Code + PKCE with the API audience and no client secret. The signup button sends `screen_hint=signup`; configure the identity provider to honor this parameter or route this client through its signup flow. After signup and first sign-in, the customer creates an organization in the app; the API gives that identity the `OrgOwner` role. Organization lists and tenant routes remain restricted to active members.

OIDC provider configuration is not present in the repository. Until one is configured, the production build shows a configuration message and does not fall back to the development identity.

## Team, platform owner and devices

Organization owners and admins invite teammates from the Team panel. The first version displays a one-time invite link for the admin to share; the invited person must sign in with the same verified email address. Owners can grant Admin, Operator or Viewer access, transfer ownership, and remove non-owners. Admins can invite Operators and Viewers. Email delivery is not configured yet. Owners and admins can also edit and delete locations; a location with assigned devices cannot be deleted until those devices are moved. The Recent activity panel shows the latest 100 tenant audit events.

The platform-owner screen uses `PlatformAdmin__Issuer` and `PlatformAdmin__Subject` in the API environment. These must match the platform owner's validated OIDC `iss` and `sub`; they are never taken from a client-supplied organization header. In Development only, the local development identity is treated as platform owner.

The platform owner can view account-level Star inventory and assign a device to one organization. Customer pages show only their mapped devices and let organization owners/admins put them at a location or station, or remove the mapping. A customer can add any number of named stations under a location, such as Kitchen, Front Counter, Kiosk, Pickup, or Prep. Each station has its own SCF configuration; registering a printer to that station passes the station's configuration ID to Easy Deployment. Multiple printers may be registered to one station. Stations and their configurations belong to one organization and one location; each location needs its own upload if it uses the same SCF. A background worker starts the provider registration flow, polls every two seconds, and adds the device to that organization and station only after Star authorizes it. This requires server-side `Star__EasyDeployment__ApiKey`; no API key or live Star request is included. Printer Manager inventory still uses a server-only `Star__PrinterManager__AccessToken` and has no refresh lifecycle. Both credentials belong only in API server configuration, never in Vite `.env` or browser code. Registration uses the documented cover open/close flow and times out if the printer does not complete authorization.

Organizations can upload a Star Configuration File (SCF) JSON file to the shared Star account and attach it to one station. An SCF is never implicitly shared across locations or organizations; upload it again when another station should use the same setup. Owners, admins, and operators can create stations and upload their configurations; only owners/admins can change printer assignments. Viewers can read the catalog. The raw SCF JSON is sent to the API and Star, then discarded by Star Fleet because an SCF can contain Wi-Fi keys and printer passwords. The API checks valid JSON plus the required `title` and `version` values; Star validates the remaining model-specific settings. Customer and platform actions are written to separate append-only audit streams; the platform audit endpoint is platform-owner-only. Live status/configuration and Printer Manager OAuth refresh remain future work.

The local PostgreSQL script uses fixed development-only passwords. Replace them before using any shared environment. It is a bootstrap migration, not a production secret-management pattern.

## API

- `GET /health/live`
- `GET /health/ready`
- `GET /api/v1/organizations`
- `POST /api/v1/organizations`
- `GET /api/v1/organizations/{organizationId}/locations`
- `POST /api/v1/organizations/{organizationId}/locations`
- `PATCH` / `DELETE /api/v1/organizations/{organizationId}/locations/{locationId}`
- `GET` / `POST` `/api/v1/organizations/{organizationId}/locations/{locationId}/stations`
- `PATCH` / `DELETE` `/api/v1/organizations/{organizationId}/locations/{locationId}/stations/{stationId}`
- `GET /api/v1/organizations/{organizationId}/members`
- `POST /api/v1/organizations/{organizationId}/invitations` and `/invitations/accept`
- `GET /api/v1/organizations/{organizationId}/devices`
- `GET` / `POST /api/v1/organizations/{organizationId}/device-registrations`
- `GET` / `POST` `/api/v1/organizations/{organizationId}/configurations`
- `GET /api/v1/organizations/{organizationId}/audit-events`
- `GET /api/v1/platform/overview`, `/platform/devices/upstream`, `/platform/audit-events`
- OpenAPI document: `/openapi/v1.json`

Production token validation expects `Authentication:Issuer` and `Authentication:Audience`. The direct SPA vs BFF decision remains open; the UI authentication path must not be treated as complete.
