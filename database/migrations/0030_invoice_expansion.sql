-- Invoice expansion. Existing invoices intentionally receive no historical snapshot backfill.
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "SellerSnapshotJson" jsonb;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "RecipientSnapshotJson" jsonb;

-- Finalization seeds this tenant/year counter from the maximum existing finalized invoice number,
-- then increments it atomically in the same transaction as invoice finalization.
CREATE TABLE IF NOT EXISTS invoice_number_counters (
    "TenantId" uuid NOT NULL,
    "Year" integer NOT NULL CHECK ("Year" BETWEEN 2000 AND 9999),
    "LastNumber" integer NOT NULL CHECK ("LastNumber" >= 0),
    PRIMARY KEY ("TenantId", "Year")
);

DO $$
DECLARE tenant_key_column text;
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='tenants' AND column_name='Id') THEN
    tenant_key_column := '"Id"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='tenants' AND column_name='id') THEN
    tenant_key_column := 'id';
  ELSE
    RAISE EXCEPTION 'Cannot add invoice_number_counters tenant FK: tenants has neither Id nor id key column';
  END IF;

  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conname='fk_invoice_number_counters_tenant'
      AND conrelid='invoice_number_counters'::regclass
  ) THEN
    EXECUTE format(
      'ALTER TABLE invoice_number_counters ADD CONSTRAINT fk_invoice_number_counters_tenant FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT',
      tenant_key_column
    );
  END IF;
END $$;

-- Production permission catalog and owner grants are idempotent. Custom roles are intentionally
-- unchanged and can be granted permissions through the existing role permissions UI/API.
DO $$
BEGIN
  -- Support both legacy migration columns (lowercase) and EF EnsureCreated columns
  -- (quoted PascalCase), since this script also runs in compatibility mode.
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='permissions' AND column_name='Id') THEN
    INSERT INTO permissions ("Id", "Code", "Description") VALUES
      (gen_random_uuid(), 'billing.read', 'View invoices, payments and invoice PDFs'),
      (gen_random_uuid(), 'billing.manage', 'Create, edit, finalize invoices and record payments')
    ON CONFLICT ("Code") DO NOTHING;
    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='role_permissions' AND column_name='RolesId') THEN
      INSERT INTO role_permissions ("RolesId", "PermissionsId")
      SELECT r."Id", p."Id" FROM roles r CROSS JOIN permissions p
      WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('billing.read','billing.manage')
      ON CONFLICT ("RolesId", "PermissionsId") DO NOTHING;
    ELSE
      INSERT INTO role_permissions ("RoleId", "PermissionId")
      SELECT r."Id", p."Id" FROM roles r CROSS JOIN permissions p
      WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('billing.read','billing.manage')
      ON CONFLICT ("RoleId", "PermissionId") DO NOTHING;
    END IF;
  ELSE
    INSERT INTO permissions (id, code, description) VALUES
      (gen_random_uuid(), 'billing.read', 'View invoices, payments and invoice PDFs'),
      (gen_random_uuid(), 'billing.manage', 'Create, edit, finalize invoices and record payments')
    ON CONFLICT (code) DO NOTHING;
    INSERT INTO role_permissions (roles_id, permissions_id)
    SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
    WHERE r.name='Owner / Administrator' AND p.code IN ('billing.read','billing.manage')
    ON CONFLICT (roles_id, permissions_id) DO NOTHING;
  END IF;
END $$;
