ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "HardwareId" varchar(160);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "DeviceTokenHash" varchar(128);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "DeviceStatus" integer NOT NULL DEFAULT 1;
UPDATE time_clock_devices SET "HardwareId" = COALESCE(NULLIF("DeviceId", ''), 'legacy-' || replace("Id"::text, '-', '')) WHERE "HardwareId" IS NULL;
ALTER TABLE time_clock_devices ALTER COLUMN "HardwareId" SET NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_time_clock_devices_DeviceId_Global" ON time_clock_devices("DeviceId") WHERE "DeviceId" IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_time_clock_devices_Tenant_HardwareId" ON time_clock_devices("TenantId", "HardwareId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_time_clock_devices_HardwareId_Global" ON time_clock_devices("HardwareId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_time_clock_devices_DeviceTokenHash" ON time_clock_devices("DeviceTokenHash") WHERE "DeviceTokenHash" IS NOT NULL;

CREATE TABLE IF NOT EXISTS time_clock_provisioning_audits (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "HardwareIdHash" varchar(128) NOT NULL,
  "Action" varchar(80) NOT NULL,
  "ActorUserId" uuid REFERENCES users("Id") ON DELETE SET NULL,
  "DeviceId" uuid REFERENCES time_clock_devices("Id") ON DELETE SET NULL,
  "Outcome" varchar(120),
  "OccurredAt" timestamptz NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_time_clock_provisioning_audits_Tenant_Occurred" ON time_clock_provisioning_audits("TenantId", "OccurredAt");
