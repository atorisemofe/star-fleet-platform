# Local development and deployment notes

## Local development

See `README.md` for commands. The SQL bootstrap runs on a new Docker volume only. If changing the bootstrap after initialization, recreate the local volume only when its contents are disposable. Use a separate disposable test database for automated tests.

The development API accepts `X-Dev-Subject` only when ASP.NET Core environment is Development. Do not deploy with `ASPNETCORE_ENVIRONMENT=Development`. Production needs HTTPS, an external OIDC issuer, API audience, protected secrets, an appropriately restricted PostgreSQL role, controlled schema migrations and a same-origin/authenticated frontend design.

## Production readiness work still required

- Select and configure the identity provider and SPA/BFF approach.
- Replace local passwords with managed secrets; rotate credentials and document recovery.
- Provision the database and app role separately. Confirm RLS policies work for that role and that application requests cannot change trusted SQL context.
- Replace the one-time SQL bootstrap with an audited forward migration process and rollback/backout plan.
- Add deployment orchestration, health checks, TLS, structured logging, tracing, alerting, backup/restore and retention runbooks.
- Perform threat modeling, dependency review, authorization review and recovery testing.
- Obtain and document commercial/account limits and test-account approvals before real Star calls.
- Do not use real Star mutation APIs, physical registration, firmware operations or paid infrastructure without explicit authorization.

No production deployment has been performed or authorized.
