# Star Printer Manager API v2.1 — endpoint index

Source: supplied expanded rendered text; line numbers refer to SOURCE_RENDERED_REFERENCE.txt. Not a validated OpenAPI specification. Unknowns are retained.

| Method | Endpoint | Parameters | Response schema | Source lines |
|---|---|---:|---|---|
| GET | `/api/v1/devices` | 0 | array<object> (13 fields) | 34–96 |
| GET | `/api/v1/devices/{id}/firmwares/standard` | 1 | array<string> (0 fields) | 100–125 |
| GET | `/api/v1/devices/{id}/firmwares/{custom}` | 2 | array<string> (0 fields) | 126–155 |
| GET | `/api/v1/devices/{id}/receipts` | 4 | array<object> (3 fields) | 159–215 |
| GET | `/api/v1/devices/{id}/receipts/{receipt_id}` | 2 | schema not found (0 fields) | 216–245 |
| POST | `/api/v1/star-configurations` | 3 | array<object> (2 fields) | 249–2672 |
| GET | `/api/v1/star-configurations/{id}` | 1 | object (4 fields) | 2673–2712 |
| DELETE | `/api/v1/star-configurations/{id}` | 1 | not provided (0 fields) | 2713–2732 |
| GET | `/api/v1/devices/star-configurations` | 31 | any (0 fields) | 2737–2912 |
| GET | `/api/v1/devices/{id}/star-configurations` | 31 | any (0 fields) | 2913–3088 |
| GET | `/api/v1/devices/{id}/star-configurations/password-protected-settings` | 5 | array<object> (25 fields) | 3089–3211 |
| GET | `/api/v1/devices/{id}/star-configurations/cloudprnt` | 4 | array<object> (13 fields) | 3212–3296 |
| GET | `/api/v1/devices/{id}/star-configurations/dns` | 4 | array<object> (2 fields) | 3297–3348 |
| GET | `/api/v1/devices/{id}/star-configurations/wlan` | 4 | array<object> (5 fields) | 3349–3409 |
| GET | `/api/v1/devices/{id}/star-configurations/printer-control` | 3 | array<object> (12 fields) | 3410–3487 |
| GET | `/api/v1/devices/{id}/star-configurations/printer-status` | 4 | array<object> (10 fields) | 3488–3562 |
| GET | `/api/v1/devices/{id}/star-configurations/asb` | 3 | array<object> (5 fields) | 3563–3619 |
| GET | `/api/v1/devices/{id}/star-configurations/nsb` | 3 | array<object> (3 fields) | 3620–3670 |
| GET | `/api/v1/devices/{id}/star-configurations/printer-button` | 4 | array<object> (7 fields) | 3671–3739 |
| GET | `/api/v1/devices/{id}/star-configurations/one-touch-label` | 3 | array<object> (3 fields) | 3740–3790 |
| GET | `/api/v1/devices/{id}/star-configurations/printer-sensor` | 4 | array<object> (15 fields) | 3791–3881 |
| GET | `/api/v1/devices/{id}/star-configurations/top-search` | 4 | array<object> (7 fields) | 3882–3948 |
| GET | `/api/v1/devices/{id}/star-configurations/black-mark` | 3 | array<object> (2 fields) | 3949–3996 |
| GET | `/api/v1/devices/{id}/star-configurations/paper-taken` | 3 | array<object> (5 fields) | 3997–4053 |
| GET | `/api/v1/devices/{id}/star-configurations/reduced-printing` | 3 | array<object> (5 fields) | 4054–4110 |
| GET | `/api/v1/devices/{id}/star-configurations/interface` | 4 | array<object> (35 fields) | 4111–4256 |
| GET | `/api/v1/devices/{id}/star-configurations/general` | 3 | array<object> (2 fields) | 4257–4304 |
| GET | `/api/v1/devices/{id}/star-configurations/bluetooth` | 3 | array<object> (5 fields) | 4305–4361 |
| GET | `/api/v1/devices/{id}/star-configurations/ble` | 3 | array<object> (1 fields) | 4362–4406 |
| GET | `/api/v1/devices/{id}/star-configurations/network` | 3 | array<object> (19 fields) | 4407–4502 |
| GET | `/api/v1/devices/{id}/star-configurations/dynamic` | 3 | array<object> (1 fields) | 4503–4547 |
| GET | `/api/v1/devices/{id}/star-configurations/static` | 3 | array<object> (3 fields) | 4548–4598 |
| GET | `/api/v1/devices/{id}/star-configurations/system-configurations` | 3 | array<object> (10 fields) | 4599–4670 |
| GET | `/api/v1/devices/{id}/star-configurations/usb` | 3 | array<object> (3 fields) | 4671–4721 |
| GET | `/api/v1/devices/{id}/star-configurations/character` | 3 | array<object> (8 fields) | 4722–4787 |
| GET | `/api/v1/devices/{id}/star-configurations/printer-server-tls` | 3 | array<object> (1 fields) | 4788–4832 |
| GET | `/api/v1/devices/{id}/star-configurations/steadylan` | 3 | array<object> (2 fields) | 4833–4880 |
| GET | `/api/v1/devices/{id}/star-configurations/tetherlan` | 3 | array<object> (1 fields) | 4881–4925 |
| GET | `/api/v1/devices/{id}/star-configurations/maintenance` | 3 | array<object> (6 fields) | 4926–4985 |
| GET | `/api/v1/devices/status` | 14 | any (0 fields) | 4989–5080 |
| GET | `/api/v1/devices/{id}/status` | 14 | any (0 fields) | 5081–5172 |
| GET | `/api/v1/devices/{id}/status/asb` | 3 | array<object> (32 fields) | 5173–5310 |
| GET | `/api/v1/devices/{id}/status/melody-speaker` | 3 | array<object> (3 fields) | 5311–5361 |
| GET | `/api/v1/devices/{id}/status/bluetooth` | 3 | array<object> (6 fields) | 5362–5419 |
| GET | `/api/v1/devices/{id}/status/cloudprnt` | 3 | array<object> (11 fields) | 5420–5494 |
| GET | `/api/v1/devices/{id}/status/logo` | 3 | array<object> (3 fields) | 5495–5546 |
| GET | `/api/v1/devices/{id}/status/sbcs-font-version` | 3 | array<object> (4 fields) | 5547–5601 |
| GET | `/api/v1/devices/{id}/status/mbcs-font-version` | 3 | array<object> (4 fields) | 5602–5656 |
| GET | `/api/v1/devices/{id}/status/msw` | 3 | not provided (0 fields) | 5657–5690 |
| GET | `/api/v1/devices/{id}/status/network` | 3 | array<object> (7 fields) | 5692–5754 |
| GET | `/api/v1/devices/{id}/status/printer-server-tls` | 3 | not provided (0 fields) | 5755–5788 |
| GET | `/api/v1/devices/{id}/status/usb-peripheral` | 3 | array<object> (6 fields) | 5790–5849 |
