CREATE TABLE IF NOT EXISTS part_reservations (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "WorkOrderId" uuid NOT NULL REFERENCES work_orders("Id") ON DELETE CASCADE,
    "ProductId" uuid NOT NULL REFERENCES products("Id") ON DELETE RESTRICT,
    "LocationId" uuid NOT NULL REFERENCES locations("Id") ON DELETE RESTRICT,
    "Quantity" numeric(12,3) NOT NULL,
    "Status" integer NOT NULL DEFAULT 0,
    "ShortageTaskId" uuid REFERENCES tasks("Id") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ix_part_reservations_tenant_order_status ON part_reservations ("TenantId", "WorkOrderId", "Status");
