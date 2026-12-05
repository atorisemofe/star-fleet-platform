# Star API capabilities evidenced by supplied references

The archived rendered documentation and derived catalogs were supplied by the product owner on 2026-12-05. The rendered source files are primary evidence; JSON/CSV/Markdown indexes are derived extracts. References have not been independently verified against live services.

## Printer Manager

- Base URL in supplied inventory: `https://device-manager.smcs.io/printer`.
- 52 documented REST method/path operations.
- Inventory endpoint: `GET /api/v1/devices`.
- Status: batch and per-device status endpoints are documented; batch supports device IDs plus category flags. Result schemas are `any` in the rendered reference.
- Configuration readback: batch and per-device endpoints are documented, with 29 category flags and a password query parameter marked required. Schemas are `any`; password use and scope require verification.
- Configuration submission: `POST /api/v1/star-configurations` accepts multiple device IDs and SCF; response carries nullable device IDs and setting IDs. Batch behavior/idempotency is unverified.
- Configuration progress response includes request/acquisition/completion timestamps but no documented success/failure enum. Completion time alone is not proof settings applied.
- Firmware lookup operations and SCF firmware actions appear in references. Live firmware behavior is not validated.
- Receipt APIs are excluded from this product.

## Easy Deployment

- Base URL: `https://easy-deployment.smcs.io/api/v1`.
- 5 documented REST operations.
- `POST /accounts/device-operation/start` begins registration; repeated start may return 503 while active.
- `GET /accounts/device-operation/{serialNumber}` polls registration; supplied guide recommends 2-second polling and documents a 30-second user-activity timeout.
- `POST /configurations/upload` uploads reusable SCF; resulting configuration ID is distinct from per-device setting request IDs.
- `POST /star-configurations` applies a stored SCF to a device.
- `GET /star-configurations/{id}` exposes progress timestamps only, not a trustworthy terminal success/failure contract.
- Easy Deployment authentication uses server-side `X-Api-Key`.

## Product-owner confirmations

Star approved the shared master SMCS account model. Registration through Easy Deployment makes a printer available through Printer Manager when both use the same SMCS account email, and the device ID remains identical. These are direct product-owner confirmations, not independently exercised API tests or documentary proof of commercial terms.

## Out of scope / not established

No printing or receipt contents. No quotas, rate limits, supported-model matrix, response guarantees, provider idempotency, webhook authentication/replay semantics, or field-level configuration validation are inferred from missing data. See `STAR_API_UNKNOWN_BEHAVIOR.md` and the original supplied files.
