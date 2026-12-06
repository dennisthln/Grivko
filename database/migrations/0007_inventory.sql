CREATE TABLE IF NOT EXISTS suppliers (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "Name" varchar(240) NOT NULL,
    "SupplierNumber" varchar(100),
    "Email" varchar(320),
    "Phone" varchar(80),
    "Street" varchar(240),
    "PostalCode" varchar(30),
    "City" varchar(120),
    "VatId" varchar(80),
    "IsArchived" boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_suppliers_tenant_number ON suppliers ("TenantId", "SupplierNumber") WHERE "SupplierNumber" IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_suppliers_tenant_name ON suppliers ("TenantId", "Name");

CREATE TABLE IF NOT EXISTS products (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "PartNumber" varchar(120) NOT NULL,
    "SupplierPartNumber" varchar(120),
    "Barcode" varchar(80),
    "Name" varchar(240) NOT NULL,
    "Category" varchar(120),
    "Unit" varchar(30) NOT NULL DEFAULT 'Stk.',
    "MinimumStock" numeric(12,3) NOT NULL DEFAULT 0,
    "PurchasePriceNet" numeric(12,2) NOT NULL DEFAULT 0,
    "SalesPriceNet" numeric(12,2) NOT NULL DEFAULT 0,
    "TaxRate" numeric(5,2) NOT NULL DEFAULT 19,
    "SupplierId" uuid REFERENCES suppliers("Id") ON DELETE SET NULL,
    "IsActive" boolean NOT NULL DEFAULT true
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_products_tenant_part_number ON products ("TenantId", "PartNumber");
CREATE INDEX IF NOT EXISTS ix_products_tenant_barcode ON products ("TenantId", "Barcode");

ALTER TABLE work_order_line_items ADD COLUMN IF NOT EXISTS "ProductId" uuid REFERENCES products("Id") ON DELETE SET NULL;
CREATE INDEX IF NOT EXISTS ix_work_order_line_items_product ON work_order_line_items ("TenantId", "ProductId");

CREATE TABLE IF NOT EXISTS inventory_stocks (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "ProductId" uuid NOT NULL REFERENCES products("Id") ON DELETE CASCADE,
    "LocationId" uuid NOT NULL REFERENCES locations("Id") ON DELETE RESTRICT,
    "Quantity" numeric(12,3) NOT NULL DEFAULT 0,
    "ReservedQuantity" numeric(12,3) NOT NULL DEFAULT 0,
    CONSTRAINT ck_inventory_stock_available CHECK ("Quantity" >= 0 AND "ReservedQuantity" >= 0 AND "ReservedQuantity" <= "Quantity")
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_inventory_stocks_product_location ON inventory_stocks ("TenantId", "ProductId", "LocationId");

CREATE TABLE IF NOT EXISTS stock_movements (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "ProductId" uuid NOT NULL REFERENCES products("Id") ON DELETE RESTRICT,
    "LocationId" uuid NOT NULL REFERENCES locations("Id") ON DELETE RESTRICT,
    "WorkOrderId" uuid REFERENCES work_orders("Id") ON DELETE SET NULL,
    "MovementType" integer NOT NULL,
    "Quantity" numeric(12,3) NOT NULL,
    "UnitPriceNet" numeric(12,2),
    "Reference" varchar(240),
    "CreatedByUserId" uuid
);
CREATE INDEX IF NOT EXISTS ix_stock_movements_product_created ON stock_movements ("TenantId", "ProductId", "CreatedAt");
