# Architecture

## Initial decisions

| Area | Decision | Status |
|---|---|---|
| Application shape | ASP.NET Core modular monolith, grouped by feature | Implemented foundation |
| Backend | C# / ASP.NET Core targeting .NET 10 | Source scaffolded; SDK unavailable here |
| Data | PostgreSQL through EF Core; shared database and tenant keys | Initial schema implemented |
| Tenant isolation | Application membership/role check plus PostgreSQL RLS on tenant-owned records | Implemented for current organization, location, station, configuration, device, invitation and audit flows; CI covers integration paths |
| Identity | External OIDC; SPA Authorization Code + PKCE; API JWT validation outside Development | Provider-neutral browser flow wired; provider registration/configuration remains deployment work |
| Development identity | Header-based local-only handler registered only in Development | Implemented; never use in production |
| Frontend | React + TypeScript + Vite | Customer organization, team, location, station, configuration and device workflows implemented |
| Star boundary | Easy Deployment and Printer Manager service clients stay server-side | Initial registration, SCF upload and inventory flows implemented |
| Real-time / jobs | Durable PostgreSQL-backed registration work; SignalR later | Registration worker implemented; SignalR deferred |

## Tenant request path

1. Authenticate the caller. In Development only, local request headers simulate an identity. Production validates bearer JWT issuer and audience.
2. Resolve the stable `(issuer, subject)` identity to an internal user ID.
3. Check active organization membership and the required role before a tenant operation.
4. Start a transaction and set transaction-local `app.organization_id` and `app.user_id` values.
5. Execute tenant queries under RLS and commit business data plus audit event together.

Organization IDs in routes are selectors only. Membership lookup is the authority. PostgreSQL RLS is defense in depth and still requires verification with the actual restricted application role.

## Open decisions

- Identity provider and provider-specific hosted signup URL.
- Invitation delivery provider.
- Production role provisioning and migration execution process.
- Star credential vault / secret store and operational control model.
- Whether and how customer operators receive explicitly scoped write permissions.

## Initial API surface

See `README.md` for routes. Error handling uses HTTP status codes and Problem Details for validation. OpenAPI is enabled. Pagination, rate limits, API keys, billing and external customer APIs are future work.

## Self-service customer onboarding

The customer SPA uses an external identity provider with Authorization Code + PKCE. Access tokens are held in memory and sent to the API as bearer tokens. The identity provider owns account creation; after the first sign-in, a customer creates an organization in the portal. The API binds the stable `(issuer, subject)` identity to an application user and atomically assigns the creator `OrgOwner`. Organization listing is membership-scoped, and tenant endpoints resolve access from active membership before querying data. The browser never establishes access by submitting an organization ID alone.

The current development identity remains a local-only convenience. It is omitted from production builds and the API accepts it only in ASP.NET Core Development. Production deployments must configure the OIDC issuer/audience, SPA client, callback/logout URLs, API URL and exact allowed web origin. The signup button adds `screen_hint=signup` to the authorization request; the provider must support this convention or be configured to show signup for this client.

## Team, platform administration and device ownership

Organization owners and admins can create invitations. The API stores only a SHA-256 token digest, limits invitations to seven days, requires a verified identity-provider email match on acceptance, and records acceptance in the tenant audit log. Invitation delivery is currently a copyable link; no email provider is configured. Owners alone can grant Admin or transfer ownership. An active-owner unique index plus explicit transfer operation prevents removal of the last owner. Platform administration uses an exact server-side OIDC issuer/subject allowlist and has a separate, read-only customer overview plus device assignment screen; customer roles never grant platform access.

Customer-visible Star devices are explicit mappings between one organization and one upstream Star device ID. A global unique index prevents assignment to more than one customer. Customer device queries run through tenant checks and PostgreSQL RLS. The Printer Manager inventory adapter calls the documented inventory endpoint with a server-held access token and the `devices` read scope; it never requests the receipts scope. Easy Deployment registration uses a durable PostgreSQL-backed worker, checks the printer authorization flow, then maps the returned printer to the selected station.

## Location stations and printer configuration

The customer hierarchy is Organization → Location → Station → Printers. A station has an organization-scoped, user-provided name and belongs to exactly one location. Names are not a fixed set of printer types. One station can contain several printers that use the same setup. Each station has at most one SCF configuration; uploading another SCF to that station replaces the Star configuration ID for future registrations, while existing printers keep their current setup until they are configured through a future device-update workflow.

An SCF configuration belongs to one station in one organization. The API requires a station for new uploads and registration, and the database foreign keys and RLS scope station/configuration relationships by organization. The app does not retain raw SCF JSON. A station at another location needs its own upload, even if its SCF contents are identical. The migration converts old single-location assignments into stations; when an old configuration was assigned to multiple locations, only the first assigned location retains it and the others require their own upload.
