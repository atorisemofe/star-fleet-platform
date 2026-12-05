# Architecture

## Initial decisions

| Area | Decision | Status |
|---|---|---|
| Application shape | ASP.NET Core modular monolith, grouped by feature | Implemented foundation |
| Backend | C# / ASP.NET Core targeting .NET 10 | Source scaffolded; SDK unavailable here |
| Data | PostgreSQL through EF Core; shared database and tenant keys | Initial schema implemented |
| Tenant isolation | Application membership/role check plus PostgreSQL RLS on locations and audit events | Initial slice implemented; needs PostgreSQL tests |
| Identity | External OIDC; API JWT validation outside Development | API boundary scaffolded; vendor and browser flow not selected |
| Development identity | Header-based local-only handler registered only in Development | Implemented; never use in production |
| Frontend | React + TypeScript + Vite | Initial organization/location interface |
| Star boundary | Two service clients to be implemented in the same module | Not started |
| Real-time / jobs | Durable PostgreSQL-backed work and SignalR later, after use cases exist | Deferred |

## Tenant request path

1. Authenticate the caller. In Development only, local request headers simulate an identity. Production validates bearer JWT issuer and audience.
2. Resolve the stable `(issuer, subject)` identity to an internal user ID.
3. Check active organization membership and the required role before a tenant operation.
4. Start a transaction and set transaction-local `app.organization_id` and `app.user_id` values.
5. Execute tenant queries under RLS and commit business data plus audit event together.

Organization IDs in routes are selectors only. Membership lookup is the authority. PostgreSQL RLS is defense in depth and still requires verification with the actual restricted application role.

## Open decisions

- Direct SPA OIDC flow or same-origin BFF before UI authentication is implemented.
- Identity provider and invitation delivery provider.
- Production role provisioning and migration execution process.
- Star credential vault / secret store and operational control model.
- Whether and how customer operators receive explicitly scoped write permissions.

## Initial API surface

See `README.md` for routes. Error handling uses HTTP status codes and Problem Details for validation. OpenAPI is enabled. Pagination, rate limits, API keys, billing and external customer APIs are future work.
