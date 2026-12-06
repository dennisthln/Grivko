CREATE TABLE IF NOT EXISTS customer_contacts (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "CustomerId" uuid NOT NULL REFERENCES customers("Id") ON DELETE CASCADE,
  "FirstName" varchar(160) NOT NULL,
  "LastName" varchar(160) NOT NULL,
  "Role" varchar(160),
  "Email" varchar(320),
  "Phone" varchar(50),
  "MobilePhone" varchar(50),
  "IsPrimary" boolean NOT NULL DEFAULT false,
  "Notes" text,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_customer_contacts_TenantId_CustomerId"
  ON customer_contacts("TenantId", "CustomerId");
