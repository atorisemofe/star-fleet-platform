# Star Easy Deployment API — technical reference

Source: user-supplied rendered reference, 1,205 lines. Not official OpenAPI. No live requests performed.

Base URL: `https://easy-deployment.smcs.io/api/v1`
Authentication: `X-Api-Key` (server-side secret).

## POST `/accounts/device-operation/start`

Source line 26.

- Start a registration/authentication operation.
- The reference says repeat start returns 503 until the process succeeds or fails.
- `star_config_id` and `star_configuration` are mutually exclusive.
- `star_configuration` is a temporary SCF JSON object for this registration and does not appear in the saved configuration list.
- If neither property is supplied, the common configuration may be selected; if none is configured, setup is not performed.

Request example:
```json
{
  "serial_number": "xxxxxxxxxxxxxxxx",
  "star_configuration": {
    "title": "star_configuration",
    "version": "1.7.0",
    "configurations": []
  }
}
```

Omit `star_config_id` when using `star_configuration`. Do not send the string `"null"` as a configuration ID.

| HTTP status | Example response |
|---|---|
| 200 | No response body documented |
| 400 | `{"title": "One or more validation errors occurred", "status": 400, "detail": "Validation failed", "errors": {"serial_number": ["The serial_number is required."]}}` |
| 401 | `{"title": "External Service Error", "status": 401, "detail": "Authentication failed."}` |
| 500 | `{"title": "Internal server error", "status": 500, "detail": "Exception Message."}` |
| 503 | `{"title": "External Service Error", "status": 503, "detail": "Failed to start awaiting user actions for serial number xxxxxxxxxxxxxxxx. Status code: InternalServerError"}` |

See JSON inventory for full captured request and response schemas and source lines.

## GET `/accounts/device-operation/{serialNumber}`

Source line 224.

- Poll every two seconds (recommended).
- 30 seconds without required cover action can produce error.
- Stop polling when authorize=true or apply_star_configuration.id is present, per source. Confirm exact conditions when initial setup is requested.
- Printer setup webhook is mentioned; no payload or authentication spec supplied.

Path parameters: serialNumber (required string)

| HTTP status | Example response |
|---|---|
| 200 | `{"serial_number": "xxxxxxxxxxxxxxxx", "runtime_status": "Running", "created_time": "2025-09-12T05:48:48.3411267+00:00", "last_updated_time": "2025-09-12T05:48:50.6572583+00:00", "device_id": "xxxxxxxxxxxx", "step": 1, "prompt": "Cover Open", "authorize": true, "device_profile": {"device_id": "xxxxxxxxxxxx", "serial_number": "xxxxxxxxxxxxxxxx", "mac_address": "00:1A:2B:3C:4D:5E", "created_at": "2025-06-24T07:57:05.565Z", "updated_at": "2025-10-14T00:21:17.192Z", "hw_version": "2.0", "model_name": "TSP100IV", "model": "TSP143IV-UE SK", "main_version": "3.0", "boot_version": "3.0", "font_file_version": "1.0", "product_type": "TSP100IV", "product_name": "TSP143IV-UE SK", "body_color": "GY", "image_url": "https://stsmcsprod.blob.core.windows.net/printers/img/tsp100IV/black.png"}, "apply_star_configuration": {"id": "xxxxxxxxxxx-3-xxxxxxxxxxxx"}}` |
| 400 | `{"title": "Invalid request parameter", "status": 400, "detail": "No user activity has been detected for 30 seconds. Please try again after some time."}` |
| 401 | `{"title": "External Service Error", "status": 401, "detail": "Authentication failed."}` |
| 429 | `{"title": "Too many requests", "status": 429, "detail": "TooManyRequests"}` |
| 500 | `{"title": "Internal server error", "status": 500, "detail": "Exception Message."}` |
| 503 | `{"title": "External Service Error", "status": 503, "detail": "Failed to start awaiting user actions for serial number xxxxxxxxxxxxxxxx. Status code: InternalServerError"}` |

See JSON inventory for full captured request and response schemas and source lines.

## POST `/configurations/upload`

Source line 598.

- Upload a reusable SCF file in the outer JSON request.
- Response id is used as configuration ID in subsequent requests; source describes it as setting change request ID.

**Verified request behavior (2026-12-06):** a successful Postman request sends `star_configuration_format` as a nested JSON object. This differs from the captured schema below, which declares the field as a string. The API client sends the verified object form.

Request example (as documented):
```json
{
  "file_name": "xxxxxxxxxxxxxxxx",
  "star_configuration_format": {
    "title": "star_configuration",
    "version": "1.4.0",
    "configurations": []
  }
}
```

The source documentation labels `star_configuration_format` as a string; retain this note until Star clarifies the mismatch.

| HTTP status | Example response |
|---|---|
| 200 | `{"id": "xxxxxxxxxxxx"}` |
| 400 | `{"title": "One or more validation errors occurred", "status": 400, "detail": "Validation failed", "errors": {"file_name": ["The file_name is required."], "star_configuration_format": ["The star_configuration_format must contain the key 'title' with the value 'star_configuration'."]}}` |
| 401 | `{"title": "External Service Error", "status": 401, "detail": "Authentication failed."}` |
| 500 | `{"title": "Internal server error", "status": 500, "detail": "Exception Message."}` |

See JSON inventory for full captured request and response schemas and source lines.

## POST `/star-configurations`

Source line 784.

- Applies a stored SCF to one printer.
- Response id is the setting change request ID; star_config_id is the saved configuration ID.

Request example (as documented):
```json
{
  "serial_number": "xxxxxxxxxxxxxxxx",
  "device_id": "xxxxxxxxxxxx",
  "star_config_id": "xxxxxxxxxxxx"
}
```

| HTTP status | Example response |
|---|---|
| 200 | `{"device_id": "xxxxxxxxxxxx", "id": "xxxxxxxxxxx-3-xxxxxxxxxxxx", "star_config_id": "xxxxxxxxxxxx"}` |
| 400 | `{"title": "One or more validation errors occurred", "status": 400, "detail": "Validation failed", "errors": {"serial_number": ["The serial_number is required."]}}` |
| 401 | `{"title": "External Service Error", "status": 401, "detail": "Authentication failed."}` |
| 500 | `{"title": "Internal server error", "status": 500, "detail": "Exception Message."}` |
| 503 | `{"title": "External Service Error", "status": 503, "detail": "Failed to start awaiting user actions for serial number xxxxxxxxxxxxxxxx. Status code: InternalServerError"}` |

See JSON inventory for full captured request and response schemas and source lines.

## GET `/star-configurations/{id}`

Source line 1018.

- Progress timestamps only; no explicit success/failure state.
- Source schema declares all three timestamps required strings; incomplete response nullability/omission is unverified.

Path parameters: id (required string)

| HTTP status | Example response |
|---|---|
| 200 | `{"requested_at": "2025-10-24T09:23:41.397", "retrieved_at": "2025-10-24T09:23:41.397", "completed_at": "2025-10-24T09:23:41.397"}` |
| 400 | `{"title": "Invalid operation", "status": 400, "detail": "Failed to deserialize get config response."}` |
| 401 | `{"title": "External Service Error", "status": 401, "detail": "Authentication failed."}` |
| 500 | `{"title": "Internal server error", "status": 500, "detail": "Exception Message."}` |
| 503 | `{"title": "External Service Error", "status": 503, "detail": "Failed to retrieve configuration for config ID xxxxxxxxxxx"}` |

See JSON inventory for full captured request and response schemas and source lines.

## Integration guardrails

Use Easy Deployment for physical registration and optional initial setup; prefer Printer Manager native batching for ongoing changes. Cross-service device identity and account scope require validation. Persist saved SCF ID separately from setting-request ID. Never rely on serial number alone for tenant authorization. No credentials in profiles, logs, or exports. Do not infer idempotency, cancellation or verified application from timestamps alone. Webhook payload/authentication/replay rules require separate documentation. No receipt or printing functionality.
