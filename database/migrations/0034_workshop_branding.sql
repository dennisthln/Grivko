-- Tenant-scoped workshop logo storage. This migration adds schema only; no logo data is backfilled.
CREATE TABLE IF NOT EXISTS workshop_branding (
  "TenantId" uuid PRIMARY KEY,
  "RelativePath" varchar(80) NOT NULL,
  "ContentType" varchar(32) NOT NULL,
  "SizeBytes" bigint NOT NULL,
  "Sha256" varchar(64) NOT NULL,
  "Width" integer NOT NULL,
  "Height" integer NOT NULL,
  "UpdatedAt" timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT "CK_workshop_branding_relative_path" CHECK ("RelativePath" ~ '^[0-9a-f]{32}/[0-9a-f]{32}[.](png|jpg)$'),
  CONSTRAINT "CK_workshop_branding_logo_size" CHECK ("SizeBytes" BETWEEN 1 AND 524288),
  CONSTRAINT "CK_workshop_branding_content_type" CHECK ("ContentType" IN ('image/png', 'image/jpeg')),
  CONSTRAINT "CK_workshop_branding_sha256" CHECK ("Sha256" ~ '^[0-9a-f]{64}$'),
  CONSTRAINT "CK_workshop_branding_dimensions" CHECK (
    "Width" BETWEEN 1 AND 4096 AND "Height" BETWEEN 1 AND 4096
    AND ("Width"::bigint * "Height") <= 8388608
  )
);

DO $$
DECLARE tenant_key_column text;
BEGIN
  IF EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema='public' AND table_name='tenants' AND column_name='Id'
  ) THEN
    tenant_key_column := '"Id"';
  ELSIF EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema='public' AND table_name='tenants' AND column_name='id'
  ) THEN
    tenant_key_column := 'id';
  ELSE
    RAISE EXCEPTION 'Cannot add workshop_branding tenant FK: tenants key column not found';
  END IF;

  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conrelid='workshop_branding'::regclass AND contype='f'
  ) THEN
    EXECUTE format(
      'ALTER TABLE workshop_branding ADD CONSTRAINT "FK_workshop_branding_TenantId" FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT',
      tenant_key_column
    );
  END IF;
END $$;

CREATE TABLE IF NOT EXISTS workshop_branding_cleanup (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "RelativePath" varchar(80) NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT "CK_workshop_branding_cleanup_relative_path"
    CHECK ("RelativePath" ~ '^[0-9a-f]{32}/[0-9a-f]{32}[.](png|jpg)$'),
  CONSTRAINT "AK_workshop_branding_cleanup_tenant_path" UNIQUE ("TenantId", "RelativePath")
);

DO $$
DECLARE tenant_key_column text;
BEGIN
  IF EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema='public' AND table_name='tenants' AND column_name='Id'
  ) THEN
    tenant_key_column := '"Id"';
  ELSIF EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema='public' AND table_name='tenants' AND column_name='id'
  ) THEN
    tenant_key_column := 'id';
  ELSE
    RAISE EXCEPTION 'Cannot add workshop_branding_cleanup tenant FK: tenants key column not found';
  END IF;

  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conrelid='workshop_branding_cleanup'::regclass AND contype='f'
  ) THEN
    EXECUTE format(
      'ALTER TABLE workshop_branding_cleanup ADD CONSTRAINT "FK_workshop_branding_cleanup_TenantId" FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT',
      tenant_key_column
    );
  END IF;
END $$;
