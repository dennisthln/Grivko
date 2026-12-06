ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "DeviceId" varchar(160);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "DeviceType" varchar(100) NOT NULL DEFAULT 'ESP32';
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "HardwareRevision" varchar(100);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "FirmwareVersion" varchar(100) NOT NULL DEFAULT '0.0.0';
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "LastSeenAt" timestamptz;
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "UpdateStatus" varchar(80);
ALTER TABLE time_clock_devices ADD COLUMN IF NOT EXISTS "LastUpdateError" varchar(2000);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_time_clock_devices_TenantId_DeviceId" ON time_clock_devices("TenantId", "DeviceId") WHERE "DeviceId" IS NOT NULL;

CREATE TABLE IF NOT EXISTS time_clock_firmwares (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Version" varchar(100) NOT NULL,
  "DeviceType" varchar(100) NOT NULL,
  "HardwareRevision" varchar(100),
  "FilePath" varchar(500) NOT NULL,
  "FileSize" bigint NOT NULL,
  "Sha256" varchar(128) NOT NULL,
  "ReleaseNotes" varchar(4000),
  "IsActive" boolean NOT NULL DEFAULT false,
  "IsPublished" boolean NOT NULL DEFAULT false,
  "PublishedAt" timestamptz,
  "Signature" varchar(2000),
  "SignatureAlgorithm" varchar(100),
  "SigningKeyId" varchar(160),
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "DeviceType", "HardwareRevision", "Version")
);
CREATE INDEX IF NOT EXISTS "IX_time_clock_firmwares_TenantId_DeviceType_Release" ON time_clock_firmwares("TenantId", "DeviceType", "HardwareRevision", "IsPublished", "IsActive");
