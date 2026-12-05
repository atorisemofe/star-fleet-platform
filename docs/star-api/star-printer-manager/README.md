# Star Printer Manager API v2.1 — extracted technical reference

Source: expanded rendered API reference supplied by the product owner, reproduced in `SOURCE_RENDERED_REFERENCE.txt`. Reference URL: https://device-manager.smcs.site/api/. Base URL: https://device-manager.smcs.io/printer.

This is an inventory, not an official OpenAPI document or tested API contract. All 52 distinct method/path operations and all 487 visible request/response field declarations (including nested containers) were mechanically reconciled against the supplied text. The CSVs flatten nested paths (`[]` denotes an array). Source-line references are 1-based. Field declarations repeated across different response schemas are counted separately. Requiredness is unknown for schema properties; parameter `required_marked` describes whether the rendered reference shows an asterisk, not a validated runtime contract. Enum values are preserved as rendered strings. `nullable_explicit` records an explicit nullable marker only. Do not infer runtime validation rules from the absence of a marker.

## Contents
- `STAR_API_INVENTORY.json`: all 52 operations, parameters, request/response schemas, authentication and provenance.
- `STAR_API_ENDPOINTS.md`: complete operation index.
- `STAR_CONFIGURATION_CATALOG.json` / `STAR_CONFIGURATION_FIELDS.csv`: all 173 SCF declarations, including 37 object/array containers and 136 leaf fields; 105 enum fields.
- `STAR_STATUS_CATALOG.json`: 44 operations covering both configuration readback and status/history.
- `STAR_RESPONSE_FIELDS.csv`: 314 response field declarations across endpoints, including containers.
- `STAR_ENDPOINT_PARAMETERS.csv`: 234 parameter occurrences across endpoints.
- `STAR_SAAS_INTEGRATION_NOTES.md`: confirmed capabilities, limitations and proposed integration implications.
- `SOURCE_RENDERED_REFERENCE.txt`: original supplied text for verification.

## Source-quality limitations
Four latest-state endpoints return `any` in the rendered schema. Three responses have no schema shown (configuration deletion, memory switch history, TLS history); receipt image response is `image/png` with “Schema not found”. 52 SCF fields contain a repeated unrelated description block, flagged in the inventory; use the original SCF specification to establish actual meaning and validation. Model-specific compatibility, full firmware support, requiredness, API limits, exact wire serialization and error responses require verification. No live API requests were made. Receipt endpoints are inventoried but excluded from SaaS scope. No receipt scope, content collection or printing workflows are authorized.
