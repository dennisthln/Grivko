# Offline-first RFID time clock

The existing `status`, `events`, and OTA endpoints remain compatible. Offline synchronization uses a separate explicit state-machine contract.

## Snapshot

```http
GET /api/v1/public/time-clock/offline-snapshot
X-Timeclock-Key: <device-key>
```

The response is a complete replacement snapshot. `replacement` is always `true`; the device replaces its local card cache and removes every key in `revokedCardKeys`. Cards are limited to the device tenant and, when configured, its location. `snapshotVersion` only changes when the card/status snapshot changes.

Card keys are stored hashed for lookup and encrypted for this authenticated device snapshot. Cards created before migration `0018` have no recoverable plaintext key; re-registering the same key for the same employee once migrates its encrypted value.

## Batch synchronization

```http
POST /api/v1/public/time-clock/sync/batch
X-Timeclock-Key: <device-key>
Content-Type: application/json
```

The request contains `deviceId` and at most 100 events. Events are processed in sequence order, while the response keeps the request order. The first sequence observed for a device establishes its baseline; every following event must be exactly the next sequence. A rejected/conflicting event is persisted as a blocking audit record, so later events cannot silently pass it.

`accepted` is durable, `duplicate` means the exact accepted event was already committed, `rejected` means validation/card/state failed, and `conflict` means ordering or cross-device state requires review. Every event stores occurred time, received time, redacted original payload, device, reason and result.

The admin workflow is:

```http
GET  /api/v1/time-clock/sync/conflicts
POST /api/v1/time-clock/sync/conflicts/{id}/resolve
{ "action": "skip", "note": "Manually reviewed ..." }
```

Skipping is explicit, audited, and advances only the next blocked sequence; it never silently discards an event.

## ESP32 changes

- Keep `X-Timeclock-Key` on snapshot and batch requests.
- Persist `deviceId`, a monotonically increasing `sequence`, and each event's stable `eventId` in flash/NVS.
- Store events until the response is `accepted` or `duplicate`.
- Sort/retry events by sequence; stop sending later events after `rejected` or `conflict`.
- Use UTC ISO-8601 timestamps for `occurredAtUtc` and synchronize time with NTP before stamping.
- Replace the local card cache on every snapshot response and remove `revokedCardKeys`.
- Do not use the legacy `/events` endpoint for offline queue replay; it intentionally retains its existing toggle behavior.
