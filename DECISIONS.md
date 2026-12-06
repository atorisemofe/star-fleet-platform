# Decisions

## D001 — Star-only modular monolith

Use a modular monolith and focus on Star Micronics devices. Do not add generic multi-manufacturer abstraction. This follows the product scope and avoids premature infrastructure.

## D002 — Shared upstream SMCS account

Use one platform-controlled master account for customer devices. This is the product owner's direct confirmation that Star approved the intended model. It is not a substitute for preserving applicable written commercial terms before production.

## D003 — PostgreSQL tenant boundary

Use a shared PostgreSQL database with organization-scoped ownership, membership checks, composite tenant keys where applicable and row-level security. Customer-supplied organization IDs never establish access. RLS must be verified as the restricted app role before launch.

## D004 — External identity only

Do not build local passwords. Store external identity by issuer and subject. Production API bearer validation is scaffolded; identity provider and browser flow remain open, so frontend auth is not considered complete.

## D005 — Development-only identity shim

Local UI/API work uses `X-Dev-Subject` only when ASP.NET Core environment is Development. Production registers JWT bearer validation and does not register this handler.

## D006 — First tenant slice

Organization creation assigns creator as OrgOwner. OrgOwner and OrgAdmin may create locations. Active members may read organization locations. Business changes and audit rows are written in one transaction.

## D007 — Unknown Star behavior stays unknown

Supplied rendered docs are the primary evidence. Derived inventories aid navigation. No live API calls were made. Do not infer rate limits, batch guarantees, idempotency, completion meaning or webhook security from missing documentation.

## D008 — Customer signup and first organization

Customers authenticate through an external OIDC provider using SPA Authorization Code + PKCE. The identity provider handles registration. On first sign-in, the customer creates an organization in Star Fleet; the API assigns that authenticated identity `OrgOwner`. Organization lists and tenant routes are limited to active memberships. Tokens stay in browser memory. Provider-specific signup configuration is supplied through deployment settings.
