-- Attendance integrity and correction workflow.
CREATE TABLE IF NOT EXISTS attendance_adjustments (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "AttendanceEntryId" uuid NOT NULL REFERENCES attendance_entries("Id") ON DELETE RESTRICT,
  "RequestedByUserId" uuid NOT NULL REFERENCES users("Id") ON DELETE RESTRICT,
  "RequiredReason" varchar(2000) NOT NULL,
  "RequestedValues" jsonb NOT NULL,
  "Status" integer NOT NULL DEFAULT 0,
  "ReviewedByUserId" uuid REFERENCES users("Id") ON DELETE RESTRICT,
  "ReviewedAt" timestamptz,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_attendance_adjustments_TenantId_Status_CreatedAt"
  ON attendance_adjustments("TenantId", "Status", "CreatedAt");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_attendance_entries_one_open_per_employee"
  ON attendance_entries("TenantId", "EmployeeId") WHERE "Status" = 0;
CREATE UNIQUE INDEX IF NOT EXISTS "UX_break_entries_one_open_per_attendance"
  ON break_entries("AttendanceEntryId") WHERE "Status" = 0;
