# Phase 7 — mC-Print3 SCF editor support

## Model targeting

The SCF device name for an mC-Print3 2nd Generation is `mC-Print3(2ndGen)`. The support table groups both generations under mC-Print3 and its SMCS (`S`) column. The support table lists `automatic_external_device_drive` as V3.8.1 for mC-Print3 1st Gen and V5.2 for 2nd Gen. The UI asks for generation when SMCS only identifies the family as mC-Print3.

## Settings exposed in the guided editor

The editor exposes the settings marked supported in the mC-Print3 SMCS column:

- Common SCF fields: notification, completion-print fields, target model, print type, pre-change message, reset-to-default, and post-write self-test.
- Firmware: action, URL path, file type, print type, pre-write message, and post-write self-test.
- Password-protected settings and CloudPRNT fields: current/new printer password, service, server URL, polling, credentials, HTTPS trust, NTP, cipher level, TLS 1.3, and response timeout.
- Printer control: print width, reverse printing, startup control, speed, density, line-feed amount, error recovery, cutter operation, top margin, and automatic external-device drive.
- Status: ASB Ethernet, Bluetooth, USB-A, USB-B/C; NSB Ethernet and USB-B/C.
- Buttons: feed and power.
- Reduced printing: horizontal reduction, barcode reduction, horizontal paper saving, and vertical paper saving.
- Interface: lock timeout, communication detection, USB-C function, and USB serial-number function.
- Character: character code, special region, international character, large font, code page, zero style, Kanji pitch, and ANK pitch.
- Sound: error-sound playback.

Enum values use dropdowns where SCF defines a fixed set. String settings that accept model-specific or user-defined values remain text inputs. The editor preserves the model's SCF `device_name` and only emits fields the user changed.

Fields without a user value are omitted from the request. The device-specific request remains `sticky=false`.

## Intentionally omitted for this model

The mC-Print3 SMCS column marks Ethernet DNS/WLAN SCF settings, `media_type`, `cut_type`, printer sensor settings, One Touch Label, and mC-Label-specific settings as unsupported. Those controls must not appear for this profile.

## Source

Star Configuration Format Specifications Manual, Rev. 2.80, support status table by model, printed pages 92–98: [Star SCF specification](https://download.starmicronics.com/Command%20Specs/star_configuration_format_spc_en.pdf).
