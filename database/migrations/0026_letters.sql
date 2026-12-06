CREATE TABLE IF NOT EXISTS letter_settings (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Enabled" boolean NOT NULL DEFAULT true, "CompanyName" varchar(240) NOT NULL DEFAULT '', "SenderLine" varchar(500),
  "Street" varchar(300), "PostalCode" varchar(30), "City" varchar(160), "Phone" varchar(100), "Email" varchar(320),
  "Website" varchar(320), "TaxNumber" varchar(120), "BankDetails" varchar(1000), "FooterText" varchar(2000), "LogoDataUrl" text,
  "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_letter_settings_TenantId" ON letter_settings("TenantId");
CREATE TABLE IF NOT EXISTS letters (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Title" varchar(240) NOT NULL, "RecipientName" varchar(240), "RecipientCompany" varchar(240), "RecipientStreet" varchar(300),
  "RecipientPostalCode" varchar(30), "RecipientCity" varchar(160), "RecipientEmail" varchar(320), "Subject" varchar(500),
  "Body" text NOT NULL, "CreatedByUserId" uuid NOT NULL REFERENCES users("Id") ON DELETE RESTRICT, "SentAt" timestamptz,
  "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_letters_TenantId_CreatedAt" ON letters("TenantId", "CreatedAt");
CREATE TABLE IF NOT EXISTS documents (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "FileName" varchar(255) NOT NULL, "Title" varchar(240) NOT NULL, "Category" varchar(80) NOT NULL DEFAULT 'Sonstiges',
  "Tags" varchar(1000), "SourceSystem" varchar(120), "ExternalId" varchar(240), "DocumentDate" date, "ContentType" varchar(160) NOT NULL, "Content" bytea, "SizeBytes" bigint NOT NULL DEFAULT 0,
  "UploadedByUserId" uuid NOT NULL REFERENCES users("Id") ON DELETE RESTRICT, "LetterId" uuid REFERENCES letters("Id") ON DELETE SET NULL,
  "CustomerId" uuid REFERENCES customers("Id") ON DELETE SET NULL, "VehicleId" uuid REFERENCES vehicles("Id") ON DELETE SET NULL,
  "WorkOrderId" uuid REFERENCES work_orders("Id") ON DELETE SET NULL, "IsArchived" boolean NOT NULL DEFAULT false,
  "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_documents_TenantId_Archive_CreatedAt" ON documents("TenantId", "IsArchived", "CreatedAt");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_documents_TenantId_LetterId" ON documents("TenantId", "LetterId") WHERE "LetterId" IS NOT NULL;
CREATE TABLE IF NOT EXISTS document_integration_keys (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Name" varchar(160) NOT NULL, "KeyHash" varchar(128) NOT NULL UNIQUE, "IsActive" boolean NOT NULL DEFAULT true,
  "LastUsedAt" timestamptz, "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
);
