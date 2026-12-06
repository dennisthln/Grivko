CREATE TABLE IF NOT EXISTS work_order_checklist_items (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "WorkOrderId" uuid NOT NULL REFERENCES work_orders("Id") ON DELETE CASCADE,
    "Title" varchar(300) NOT NULL,
    "Category" varchar(100) NOT NULL,
    "IsRequired" boolean NOT NULL DEFAULT TRUE,
    "Status" integer NOT NULL DEFAULT 0,
    "CompletedByUserId" uuid REFERENCES users("Id") ON DELETE SET NULL,
    "CompletedAt" timestamptz,
    "Notes" text
);
CREATE INDEX IF NOT EXISTS ix_work_order_checklist_tenant_order_status ON work_order_checklist_items ("TenantId", "WorkOrderId", "Status");
