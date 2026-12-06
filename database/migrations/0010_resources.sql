CREATE TABLE IF NOT EXISTS workshop_resources (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "LocationId" uuid NOT NULL REFERENCES locations("Id") ON DELETE RESTRICT,
    "Name" varchar(160) NOT NULL,
    "ResourceType" integer NOT NULL,
    "Description" text,
    "IsExclusive" boolean NOT NULL DEFAULT TRUE,
    "IsActive" boolean NOT NULL DEFAULT TRUE
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_workshop_resources_tenant_location_name ON workshop_resources ("TenantId", "LocationId", "Name");

CREATE TABLE IF NOT EXISTS resource_bookings (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "ResourceId" uuid NOT NULL REFERENCES workshop_resources("Id") ON DELETE CASCADE,
    "WorkOrderId" uuid REFERENCES work_orders("Id") ON DELETE SET NULL,
    "EmployeeId" uuid REFERENCES employees("Id") ON DELETE SET NULL,
    "Title" varchar(200) NOT NULL,
    "StartsAt" timestamptz NOT NULL,
    "EndsAt" timestamptz NOT NULL,
    "IsCancelled" boolean NOT NULL DEFAULT FALSE,
    CONSTRAINT ck_resource_booking_range CHECK ("EndsAt" > "StartsAt")
);
CREATE INDEX IF NOT EXISTS ix_resource_bookings_tenant_resource_time ON resource_bookings ("TenantId", "ResourceId", "StartsAt", "EndsAt");
