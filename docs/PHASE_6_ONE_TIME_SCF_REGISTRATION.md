# Phase 6 — One-time Star Configuration at Registration

## Goal

Let an organization owner or administrator register a printer with a one-time Star Configuration File (SCF), including per-printer CloudPRNT values, without creating or retaining a reusable Easy Deployment configuration ID.

## Registration choices

- **Station configuration:** use the existing configuration assigned to the selected printer station.
- **One-time SCF:** build a configuration for this printer and send it directly in `POST /accounts/device-operation/start` as `star_configuration`.

The two choices are exclusive. The one-time path may override a station's assigned configuration for this registration only. It does not update the station configuration and does not create a saved configuration record.

## Builder behavior

- Fix the required format fields (`title: star_configuration`, format version `1.7.0`, target `device_name: all`, and current printer password `public`).
- Accept CloudPRNT URL, polling interval, optional username and password, and HTTPS trust settings.
- Offer documented SCF enum values through select controls, including CloudPRNT service, notification, print type, reset behavior, self test, NTP, TLS, and response timeout values.
- Send the SCF as a JSON object, never as a JSON-encoded string.
- Clear one-time credentials from the form after the registration start request completes.

## Data handling

- The API validates the SCF object, title, version format, and a 1 MB maximum size.
- The API forwards the object directly to Star Easy Deployment and does not persist the submitted SCF.
- Registration sessions store only that they use inline configuration, never its content or credentials.
- The worker waits for the direct start call to succeed before polling the registration. If the API stops before the start completes, the session expires without being started with a different configuration.

## Out of scope

- Saving a reusable configuration from the builder.
- Sharing configurations between organizations or stations.
- Arbitrary editing of every SCF field or model-specific printer settings beyond the listed builder controls.
- OIDC provider selection and implementation.

## Verification checklist

- Saved station configuration registration still sends only `star_config_id`.
- One-time registration sends only `star_configuration` as a nested object.
- Missing or malformed SCF values are rejected before the provider call.
- A one-time SCF is absent from database rows, audit details, logs, and the saved configuration list.
- A failed or timed-out provider start does not cause the background worker to start the printer without the inline SCF.
- CloudPRNT enabled and disabled settings, credentials, polling interval, and trust options produce the expected SCF keys and JSON types.
