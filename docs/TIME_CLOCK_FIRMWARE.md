# ESP32 time-clock firmware updates

The API stores firmware binaries in the persistent `firmware-data` Docker volume. Firmware is uploaded only through the authenticated admin API, is validated as an ESP32 image (`0xE9` image header), hashed with SHA-256, and is never overwritten in place.

## First upload

```bash
curl -X POST http://localhost:8080/api/v1/time-clock/firmware \
  -H "Authorization: Bearer $TOKEN" \
  -F version=1.0.1 \
  -F deviceType=ESP32 \
  -F hardwareRevision=rev-a \
  -F releaseNotes="Initial OTA release" \
  -F file=@firmware.bin
```

The response contains the SHA-256 checksum and release ID. Publish and activate it after reviewing the metadata:

```bash
curl -X POST http://localhost:8080/api/v1/time-clock/firmware/{id}/publish \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"published":true}'

curl -X POST http://localhost:8080/api/v1/time-clock/firmware/{id}/activate \
  -H "Authorization: Bearer $TOKEN"
```

Only an active and published release is exposed to devices. A device checks for an update with:

```http
GET /api/v1/public/time-clock/firmware/latest?currentVersion=1.0.0&deviceType=ESP32&hardwareRevision=rev-a
X-Timeclock-Key: <device-key>
```

The response is `204 No Content` when no higher compatible release exists. Otherwise it contains the sketch-compatible `version` and `url` fields. The download endpoint is intentionally header-free for compatibility with the ESP32 HTTP update client, but it only serves published active files and verifies the stored SHA-256 before streaming.

## Required ESP32 changes

- Keep a semantic `CURRENT_FIRMWARE_VERSION` such as `1.0.0` and send it as `currentVersion`.
- Send a stable `deviceId`, `deviceType` (`ESP32`) and `hardwareRevision`.
- Call the latest endpoint before starting an update; do not invent a status when the request fails.
- Download the returned URL over HTTPS in production and use `HTTPUpdate` only after validating the response version.
- Send a heartbeat after boot and after an update to `/api/v1/public/time-clock/heartbeat` with the same device key. Include `firmwareVersion`, `updateStatus` (`idle`, `checking`, `downloading`, `success`, `failed`) and `lastUpdateError`.
- For production, add firmware signature verification in the ESP32 bootloader. The API stores optional `signature`, `signatureAlgorithm` and `signingKeyId` metadata for this future enforcement.

The device list endpoint for administrators is `GET /api/v1/time-clock/devices` and exposes last contact, firmware version, update status and the last update error.
