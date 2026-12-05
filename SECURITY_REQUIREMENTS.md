# Security requirements

- Production identity must come from an external OIDC provider. API JWT issuer and audience are required outside Development.
- Development header authentication is compiled into the app but registered only in Development. Never configure a deployed environment as Development.
- Never use Star credentials as customer credentials. Star tokens and Easy Deployment keys stay server-side and are not implemented yet.
- Treat route organization IDs as lookup hints. Resolve membership using authenticated issuer+subject and require active membership for every tenant operation.
- Location and audit database calls set transaction-local organization/user context. RLS policies enforce this context and verify active membership.
- Run normal application traffic with the separate `starfleet_app` role, not the database owner. Do not grant the app role audit update/delete access.
- Commit audit events atomically with organization/location business changes. Do not include secrets or raw provider payloads in audit details.
- Organization membership operations must prevent suspending/removing the last active owner; this invariant is not yet implemented because membership mutation endpoints are pending.
- Before production, add secret storage, CSRF strategy for selected browser flow, rate limiting, log redaction, backup/restore protection and independent authorization review.
