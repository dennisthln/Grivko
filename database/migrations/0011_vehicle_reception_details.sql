ALTER TABLE vehicle_receptions ADD COLUMN IF NOT EXISTS "ChecklistJson" text;
ALTER TABLE vehicle_receptions ADD COLUMN IF NOT EXISTS "TestDriveNotes" text;
ALTER TABLE vehicle_receptions ADD COLUMN IF NOT EXISTS "FinalCondition" text;
