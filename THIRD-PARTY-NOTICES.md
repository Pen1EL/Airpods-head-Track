# Third-party components

## aap-head-tracker (bundled binary)

- Source: https://github.com/FIocker/aap-head-tracker
- License: GPL-3.0
- Location: `payload/aap-headtracker.exe` in the release zip
- The binary is an unmodified `dotnet publish` output of that project.

## MagicAAP driver (NOT bundled)

- Source: https://magicpods.app/magicaap/
- License: closed source, by the MagicPods author
- This project **downloads it at runtime** from the official URL, verifies the SHA-256
  published on that page, and hands installation to `pnputil`.
- We do not host, modify or redistribute the driver.

## OpenTrack (NOT bundled)

- Source: https://github.com/opentrack/opentrack
- License: GPL-2.0
- Install separately; this project only sends UDP poses to port 4242.

## Apple

No Apple code, firmware or assets are included. The AirPods speak a private
accessory protocol; all protocol knowledge used here comes from public
reverse-engineering work (LibrePods, apple-wireshark rtbuddy dissector).
