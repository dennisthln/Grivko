ALTER TABLE work_order_approvals ADD COLUMN IF NOT EXISTS "PublicToken" varchar(128);
ALTER TABLE work_order_approvals ADD COLUMN IF NOT EXISTS "ExpiresAt" timestamptz;
CREATE UNIQUE INDEX IF NOT EXISTS ix_work_order_approvals_public_token ON work_order_approvals ("PublicToken") WHERE "PublicToken" IS NOT NULL;
