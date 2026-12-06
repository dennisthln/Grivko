-- Distinguishes regular attendance from paid/excused vocational training (ÜBL).
ALTER TABLE attendance_entries
  ADD COLUMN IF NOT EXISTS "Type" integer NOT NULL DEFAULT 0;

CREATE INDEX IF NOT EXISTS "IX_attendance_entries_TenantId_EmployeeId_Type"
  ON attendance_entries("TenantId", "EmployeeId", "Type");
