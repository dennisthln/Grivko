ALTER TABLE attendance_entries ADD COLUMN IF NOT EXISTS "TimeClockDeviceId" uuid REFERENCES time_clock_devices("Id") ON DELETE SET NULL;
ALTER TABLE attendance_entries ADD COLUMN IF NOT EXISTS "Source" varchar(40);
CREATE INDEX IF NOT EXISTS ix_attendance_entries_time_clock_device ON attendance_entries ("TimeClockDeviceId");
