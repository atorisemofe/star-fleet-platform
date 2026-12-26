# Star Fleet

Independent Star Micronics fleet-management SaaS build. This repository is isolated from the separate Claude implementation. The current checkpoint contains customer onboarding, tenant management, printer-station configuration, Phase 4 read-only SMCS monitoring, and the first Phase 5 in-app alert slice.

## Current checkpoint

- ASP.NET Core API source targeting .NET 10 with PostgreSQL / EF Core.
- React + TypeScript organization, location, and station management screen.
- PostgreSQL schema with tenant RLS policies and append-only audit event permissions.
- Local development identity headers; production uses external OIDC Authorization Code + PKCE and requires a configured issuer and audience.
- Customer self-service entry: a customer signs up with the configured identity provider, then creates an organization; the first organization creator becomes its owner.
- Tenant-scoped team invitations and member roles, plus a separate platform-owner overview.
- Platform-owner SMCS OAuth 2.0 Authorization Code + PKCE connection with encrypted token persistence and refresh-token support.
- Read-only ASB monitoring for mapped printers. A background worker checks every 15 minutes by default; the Devices view refreshes its cached summary every minute while open. Manual refresh fetches Star history and updates the cached latest observation. The first Phase 5 slice adds fixed-condition in-app alert episodes with acknowledgment and recovery; email/SMS and customer-defined rules are not included.
- Supplied Star API references stored under `docs/star-api/`. CI uses a fake Star client and does not make live provider calls.

See [PROJECT_STATE.md](PROJECT_STATE.md) for implemented scope and the next tasks.

## Local prerequisites

- .NET 10 SDK
- Node.js 24 and npm
- Docker Compose with PostgreSQL support

The current execution workspace does not have .NET, Docker or PostgreSQL installed, so API tests cannot be run locally here.

## Run locally

1. Start a fresh local database: `docker compose up -d postgres`. All nine SQL bootstrap files run only when the database volume is first created. If you already have a volume from an earlier slice, apply only migrations that have not yet been run, in order; these SQL files are not safe to rerun. If your database already has migrations 0001–0005, first apply 0006:
   ```sh
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0006_printer_stations.sql
   ```
   Then, for any existing database through migration 0006, apply 0007 through 0009:
   ```sh
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0007_smcs_oauth.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0008_device_status_cache.sql
   docker compose exec -T postgres psql -U starfleet_admin -d starfleet < db/migrations/0009_monitoring_alerts.sql
   ```
2. Trust the local ASP.NET HTTPS development certificate so Star can redirect to the registered callback: `dotnet dev-certs https --trust`. Configure the SMCS application client ID and generate a durable encryption key in the API's local user-secrets store:
   ```sh
   dotnet user-secrets set "Star:PrinterManager:ClientId" "YOUR_SMCS_CLIENT_ID" --project src/StarFleet.Api
   openssl rand -base64 32
   dotnet user-secrets set "Star:PrinterManager:TokenEncryptionKey" "PASTE_GENERATED_KEY_HERE" --project src/StarFleet.Api
   ```
   In the SMCS application, the callback must exactly match `https://localhost:8888/callback`. Star Fleet requests `https://starmicronicscloud.com/printer-manager/devices` and `https://starmicronicscloud.com/printer-manager/configurations`. Keep the generated encryption key stable and back it up in your secret manager; replacing it makes stored tokens unreadable.
3. Run the API: `dotnet run --project src/StarFleet.Api`. It listens on HTTPS `https://localhost:8888` for API calls and the OAuth callback, plus HTTP `http://localhost:5080` for local non-browser clients.
4. In another terminal, run the UI:
   ```sh
   cd src/StarFleet.Web
   npm install
   npm run dev
   ```
5. Open <http://localhost:5173>. Development requests use a local identity header, accepted only while the API runs in Development. In the **Platform owner** screen, choose **Connect SMCS account**, complete Star consent once, then return to the app. Refresh tokens are stored encrypted and refreshed by the API.

## Customer sign-in configuration

The local UI uses the development identity above. For a customer build, copy `src/StarFleet.Web/.env.example` to `src/StarFleet.Web/.env.local`, set the OIDC authority and public SPA client ID, and register the exact callback URI `/auth/callback` and logout URI with the identity provider. Configure `Authentication__Issuer`, `Authentication__Audience`, and `Web__Origin` for the API. The OIDC client must be a public client using Authorization Code + PKCE with the API audience and no client secret. The signup button sends `screen_hint=signup`; configure the identity provider to honor this parameter or route this client through its signup flow. After signup and first sign-in, the customer creates an organization in the app; the API gives that identity the `OrgOwner` role. Organization lists and tenant routes remain restricted to active members.

OIDC provider configuration is not present in the repository. Until one is configured, the production build shows a configuration message and does not fall back to the development identity.

## Team, platform owner and devices

Organization owners and admins invite teammates from the Team panel. The first version displays a one-time invite link for the admin to share; the invited person must sign in with the same verified email address. Owners can grant Admin, Operator or Viewer access, transfer ownership, and remove non-owners. Admins can invite Operators and Viewers. Email delivery is not configured yet. Owners and admins can also edit and delete locations; a location with assigned devices cannot be deleted until those devices are moved. The Recent activity panel shows the latest 100 tenant audit events.

The platform-owner screen uses `PlatformAdmin__Issuer` and `PlatformAdmin__Subject` in the API environment. These must match the platform owner's validated OIDC `iss` and `sub`; they are never taken from a client-supplied organization header. In Development only, the local development identity is treated as platform owner.

The platform owner can view account-level Star inventory and assign a device to one organization. Customer pages show only their mapped devices and let organization owners/admins put them at a location or station, or remove the mapping. A customer can add any number of named stations under a location, such as Kitchen, Front Counter, Kiosk, Pickup, or Prep. Each station has its own SCF configuration; registering a printer to that station passes the station's configuration ID to Easy Deployment. Multiple printers may be registered to one station. Stations and their configurations belong to one organization and one location; each location needs its own upload if it uses the same SCF. A background worker starts the provider registration flow, polls every two seconds, and adds the device to that organization and station only after Star authorizes it. This requires server-side `Star__EasyDeployment__ApiKey`. Easy Deployment and SMCS OAuth credentials belong only in API configuration, never in Vite `.env` or browser code. Registration uses the documented cover open/close flow and times out if the printer does not complete authorization. The shared SMCS account connection is managed from the platform-owner screen and uses encrypted access/refresh tokens.

Organizations can upload a Star Configuration File (SCF) JSON file to the shared Star account and attach it to one station. An SCF is never implicitly shared across locations or organizations; upload it again when another station should use the same setup. Owners, admins, and operators can create stations and upload their configurations; only owners/admins can change printer assignments. Viewers can read the catalog. The raw SCF JSON is sent to the API and Star, then discarded by Star Fleet because an SCF can contain Wi-Fi keys and printer passwords. The API checks valid JSON plus the required `title` and `version` values; Star validates the remaining model-specific settings. Customer and platform actions are written to separate append-only audit streams; the platform audit endpoint is platform-owner-only. For monitoring, only the latest sanitized ASB snapshot is cached locally; detailed status history is queried from Star when requested.

The device card's **Configure printer** action sends an advanced, device-specific SCF through SMCS. The first reviewed capability profile is mC-Label3 and its SCF `S` support column. CloudPRNT, Ethernet DNS, printer control, ASB and firmware sections are collapsed until opened; unchanged fields are omitted. Submissions always use `sticky=false`. Star Fleet stores the returned setting ID and transmission timestamps, not the SCF or printer credentials. A pending request can be cancelled through SMCS; cancellation does not undo settings already applied. Reconnect the platform SMCS account after granting the `configurations` scope.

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
- `GET /api/v1/organizations/{organizationId}/devices/{deviceId}/status/asb` (default last 24 hours; max range 31 days)\n- `POST /api/v1/organizations/{organizationId}/devices/{deviceId}/status/asb/refresh`\n- `GET /api/v1/organizations/{organizationId}/alerts` (optional `state` and `deviceId` filters)\n- `POST /api/v1/organizations/{organizationId}/alerts/{alertId}/acknowledge`
- `GET` / `POST /api/v1/organizations/{organizationId}/device-registrations`
- `GET` / `POST` `/api/v1/organizations/{organizationId}/configurations`
- `GET` / `POST` `/api/v1/organizations/{organizationId}/devices/{deviceId}/configuration-operations`; `POST .../{operationId}/refresh`; `DELETE .../{operationId}`
- `GET /api/v1/platform/smcs/status`, `POST /api/v1/platform/smcs/connect`, OAuth callback `/callback`
- `GET /api/v1/organizations/{organizationId}/audit-events`
- `GET /api/v1/platform/overview`, `/platform/devices/upstream`, `/platform/audit-events`
- OpenAPI document: `/openapi/v1.json`

Production token validation expects `Authentication:Issuer` and `Authentication:Audience`. The direct SPA vs BFF decision remains open; the UI authentication path must not be treated as complete.
