-- Offline-first RFID time clock snapshots, idempotent events and audit trail.
ALTER TABLE employee_rfid_cards ADD COLUMN IF NOT EXISTS "CardKeyCiphertext" varchar(2000);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "LastProcessedSequence" bigint;
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "OfflineSnapshotVersion" bigint NOT NULL DEFAULT 0;
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "OfflineSnapshotHash" varchar(128);

CREATE TABLE IF NOT EXISTS time_clock_sync_events (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "EventId" varchar(240) NOT NULL,
  "DeviceId" varchar(160) NOT NULL,
  "Sequence" bigint NOT NULL,
  "CardKeyHash" varchar(128) NOT NULL,
  "Action" varchar(40) NOT NULL,
  "OccurredAtUtc" timestamptz NOT NULL,
  "ReceivedAtUtc" timestamptz NOT NULL,
  "Status" integer NOT NULL,
  "ReasonCode" varchar(120),
  "Message" varchar(2000),
  "ServerStatus" varchar(80),
  "OriginalPayload" jsonb NOT NULL,
  "EmployeeId" uuid REFERENCES employees("Id") ON DELETE SET NULL,
  "AttendanceEntryId" uuid REFERENCES attendance_entries("Id") ON DELETE SET NULL,
  "IsBlocking" boolean NOT NULL DEFAULT false,
  "ResolvedAtUtc" timestamptz,
  "ResolvedByUserId" uuid REFERENCES users("Id") ON DELETE SET NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "EventId"),
  UNIQUE("TenantId", "DeviceId", "Sequence")
);
CREATE INDEX IF NOT EXISTS "IX_time_clock_sync_events_Tenant_Status_Blocking_Created"
  ON time_clock_sync_events("TenantId", "Status", "IsBlocking", "CreatedAt");
CREATE INDEX IF NOT EXISTS "IX_time_clock_sync_events_Tenant_Employee_Occurred"
  ON time_clock_sync_events("TenantId", "EmployeeId", "OccurredAtUtc");

CREATE TABLE IF NOT EXISTS time_clock_snapshot_cards (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "TimeClockDeviceId" uuid NOT NULL REFERENCES time_clock_devices("Id") ON DELETE CASCADE,
  "CardKeyHash" varchar(128) NOT NULL,
  "CardKeyCiphertext" varchar(2000) NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "TimeClockDeviceId", "CardKeyHash")
);
