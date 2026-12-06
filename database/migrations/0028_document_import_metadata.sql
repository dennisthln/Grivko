ALTER TABLE documents ADD COLUMN IF NOT EXISTS "SourceSystem" varchar(120);
ALTER TABLE documents ADD COLUMN IF NOT EXISTS "ExternalId" varchar(240);
ALTER TABLE documents ADD COLUMN IF NOT EXISTS "DocumentDate" date;
CREATE TABLE IF NOT EXISTS document_integration_keys (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Name" varchar(160) NOT NULL, "KeyHash" varchar(128) NOT NULL UNIQUE, "CreatedByUserId" uuid REFERENCES users("Id") ON DELETE RESTRICT, "IsActive" boolean NOT NULL DEFAULT true,
  "LastUsedAt" timestamptz, "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL
);
ALTER TABLE document_integration_keys ADD COLUMN IF NOT EXISTS "CreatedByUserId" uuid REFERENCES users("Id") ON DELETE RESTRICT;
