ALTER TABLE resource_bookings ADD COLUMN IF NOT EXISTS "OperationId" uuid REFERENCES work_order_operations("Id") ON DELETE SET NULL;
ALTER TABLE resource_bookings ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0;
CREATE INDEX IF NOT EXISTS ix_resource_bookings_tenant_operation ON resource_bookings ("TenantId", "OperationId", "StartsAt");
