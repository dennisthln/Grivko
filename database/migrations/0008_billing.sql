CREATE TABLE IF NOT EXISTS invoices (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "InvoiceNumber" varchar(80) NOT NULL,
    "CustomerId" uuid NOT NULL REFERENCES customers("Id") ON DELETE RESTRICT,
    "WorkOrderId" uuid REFERENCES work_orders("Id") ON DELETE SET NULL,
    "Status" integer NOT NULL DEFAULT 0,
    "PaymentStatus" integer NOT NULL DEFAULT 0,
    "IssueDate" date NOT NULL,
    "DueDate" date NOT NULL,
    "FinalizedAt" timestamptz,
    "NetTotal" numeric(12,2) NOT NULL DEFAULT 0,
    "TaxTotal" numeric(12,2) NOT NULL DEFAULT 0,
    "GrossTotal" numeric(12,2) NOT NULL DEFAULT 0,
    "PaidTotal" numeric(12,2) NOT NULL DEFAULT 0,
    "Notes" varchar(4000)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_invoices_tenant_number ON invoices ("TenantId", "InvoiceNumber");
CREATE INDEX IF NOT EXISTS ix_invoices_customer_date ON invoices ("TenantId", "CustomerId", "IssueDate");

CREATE TABLE IF NOT EXISTS invoice_items (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "InvoiceId" uuid NOT NULL REFERENCES invoices("Id") ON DELETE CASCADE,
    "ItemType" integer NOT NULL,
    "Description" varchar(500) NOT NULL,
    "Quantity" numeric(12,3) NOT NULL,
    "Unit" varchar(30) NOT NULL,
    "UnitPriceNet" numeric(12,2) NOT NULL,
    "TaxRate" numeric(5,2) NOT NULL,
    "NetTotal" numeric(12,2) NOT NULL,
    "TaxTotal" numeric(12,2) NOT NULL,
    "GrossTotal" numeric(12,2) NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_invoice_items_invoice ON invoice_items ("TenantId", "InvoiceId");

CREATE TABLE IF NOT EXISTS payments (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "InvoiceId" uuid NOT NULL REFERENCES invoices("Id") ON DELETE RESTRICT,
    "Amount" numeric(12,2) NOT NULL,
    "PaidOn" date NOT NULL,
    "Method" varchar(80) NOT NULL,
    "Reference" varchar(240)
);
CREATE INDEX IF NOT EXISTS ix_payments_invoice_date ON payments ("TenantId", "InvoiceId", "PaidOn");
