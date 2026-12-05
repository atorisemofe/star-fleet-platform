# Star API unknown behavior and verification backlog

No live calls were made. The supplied documentation is a rendered reference, not a validated OpenAPI contract. Before enabling each real workflow, verify:

- OAuth flow, audience, least-privilege scopes and refresh/token behavior.
- Easy Deployment key rotation and provider-account access boundaries.
- Actual schemas for inventory/status/latest-configuration endpoints whose response is `any` or absent.
- Required fields and real validation for SCF and configuration settings.
- Model/firmware compatibility and behavior of settings that require passwords.
- Query/body size and batch limits, request quotas, throttling and retry-after behavior.
- Partial, duplicate, missing, null and unexpected device-ID mappings in batch responses.
- Provider idempotency and safe recovery after a lost response to a mutation.
- Meaning of requested/retrieved/completed timestamps and terminal errors.
- Cancellation/deletion races, sticky configurations and post-dispatch behavior.
- Status timestamps, ordering, staleness and actual provider history retention.
- Physical registration timeout and exact completion conditions.
- Webhook payload, authentication/signature, delivery retries, replay and correlation semantics.
- Applicable written terms, retention rules and production account limits.

Keep synthetic test behavior clearly labeled. Never report a synthetic result as successful live Star integration verification.
