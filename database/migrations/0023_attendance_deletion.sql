ALTER TABLE attendance_entries ADD COLUMN IF NOT EXISTS "IsDeleted" boolean NOT NULL DEFAULT false;
CREATE INDEX IF NOT EXISTS "IX_attendance_entries_TenantId_IsDeleted"
  ON attendance_entries("TenantId", "IsDeleted");
