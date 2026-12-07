-- View-only archive storage for imported legacy invoices.
-- This migration creates schema only: it performs no source import or data backfill.
CREATE TABLE IF NOT EXISTS legacy_invoice_archive (
  "Id" uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  "TenantId" uuid NOT NULL,
  "SourceSystem" varchar(120) NOT NULL,
  "SourceDocumentId" varchar(128) NOT NULL,
  "SourceDocumentType" varchar(40) NOT NULL,
  "InvoiceNumber" varchar(255),
  "InvoiceDate" timestamp without time zone NOT NULL,
  "SourceStatus" text NOT NULL,
  "Currency" char(3),
  "TotalAmount" numeric(20,16) NOT NULL,
  "SourceTotalLexical" text NOT NULL,
  "CustomerSnapshotJson" jsonb NOT NULL,
  "InvoiceLinesSnapshotJson" jsonb NOT NULL,
  "SourcePaymentSnapshotJson" jsonb,
  "LineReconciliationStatus" varchar(24) NOT NULL,
  "SourceValidationFlagsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "PdfBytes" bytea,
  "PdfSha256" varchar(64),
  "PdfMatchStatus" varchar(40) NOT NULL,
  "ImportedAt" timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT "CK_legacy_invoice_archive_JsonShapes" CHECK (
    jsonb_typeof("CustomerSnapshotJson") = 'object'
    AND jsonb_typeof("InvoiceLinesSnapshotJson") = 'array'
    AND jsonb_typeof("SourceValidationFlagsJson") = 'array'
  ),
  CONSTRAINT "CK_legacy_invoice_archive_SourcePaymentSnapshot" CHECK (
    "SourcePaymentSnapshotJson" IS NULL OR (
      jsonb_typeof("SourcePaymentSnapshotJson") = 'object'
      AND ("SourcePaymentSnapshotJson" - 'IsPaid' - 'PaymentType' - 'PaymentDeadline') = '{}'::jsonb
      AND (NOT ("SourcePaymentSnapshotJson" ? 'IsPaid') OR jsonb_typeof("SourcePaymentSnapshotJson" -> 'IsPaid') IN ('boolean', 'null'))
      AND (NOT ("SourcePaymentSnapshotJson" ? 'PaymentType') OR jsonb_typeof("SourcePaymentSnapshotJson" -> 'PaymentType') IN ('string', 'null'))
      AND (NOT ("SourcePaymentSnapshotJson" ? 'PaymentDeadline') OR jsonb_typeof("SourcePaymentSnapshotJson" -> 'PaymentDeadline') IN ('string', 'null'))
    )
  ),
  CONSTRAINT "CK_legacy_invoice_archive_SourceDocumentType" CHECK (
    "SourceDocumentType" IN ('INVOICE', 'INVOICE_REMINDER', 'INVOICE_CANCELLATION')
  ),
  CONSTRAINT "CK_legacy_invoice_archive_LineReconciliationStatus" CHECK (
    "LineReconciliationStatus" IN ('matched', 'mismatch', 'no_numeric_positions')
  ),
  CONSTRAINT "CK_legacy_invoice_archive_PdfMatch" CHECK (
    ("PdfMatchStatus" IN ('matched_single_content', 'matched_duplicate_content')
      AND "PdfBytes" IS NOT NULL AND "PdfSha256" IS NOT NULL)
    OR
    ("PdfMatchStatus" IN ('multiple_distinct_contents', 'no_filename_match')
      AND "PdfBytes" IS NULL AND "PdfSha256" IS NULL)
  ),
  CONSTRAINT "CK_legacy_invoice_archive_PdfSha256" CHECK (
    "PdfSha256" IS NULL OR "PdfSha256" ~ '^[0-9a-f]{64}$'
  ),
  CONSTRAINT "CK_legacy_invoice_archive_PdfBytes" CHECK (
    "PdfBytes" IS NULL OR octet_length("PdfBytes") > 0
  ),
  CONSTRAINT "UQ_legacy_invoice_archive_Source" UNIQUE ("TenantId", "SourceSystem", "SourceDocumentId")
);

-- Match the existing tenant-key casing used by the target schema (EF-created or legacy).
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
    RAISE EXCEPTION 'Cannot add legacy_invoice_archive tenant FK: tenants key column not found';
  END IF;

  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conname='FK_legacy_invoice_archive_TenantId'
      AND conrelid='legacy_invoice_archive'::regclass
  ) THEN
    EXECUTE format(
      'ALTER TABLE legacy_invoice_archive ADD CONSTRAINT "FK_legacy_invoice_archive_TenantId" FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT',
      tenant_key_column
    );
  END IF;
END $$;

CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_TenantId_InvoiceDate"
  ON legacy_invoice_archive ("TenantId", "InvoiceDate" DESC, "Id");
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_TenantId_SourceStatus_InvoiceDate"
  ON legacy_invoice_archive ("TenantId", "SourceStatus", "InvoiceDate" DESC);
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_TenantId_SourceDocumentType_InvoiceDate"
  ON legacy_invoice_archive ("TenantId", "SourceDocumentType", "InvoiceDate" DESC);
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_TenantId_InvoiceNumber"
  ON legacy_invoice_archive ("TenantId", "InvoiceNumber");
-- Prefix-only name/number search; no pg_trgm or other extension is required.
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_InvoiceNumberPrefix"
  ON legacy_invoice_archive ("TenantId", lower("InvoiceNumber") text_pattern_ops);
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_CustomerFirstNamePrefix"
  ON legacy_invoice_archive (
    "TenantId",
    lower(COALESCE("CustomerSnapshotJson" ->> 'FirstName', "CustomerSnapshotJson" ->> 'firstName', '')) text_pattern_ops
  );
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_CustomerLastNamePrefix"
  ON legacy_invoice_archive (
    "TenantId",
    lower(COALESCE("CustomerSnapshotJson" ->> 'LastName', "CustomerSnapshotJson" ->> 'lastName', '')) text_pattern_ops
  );
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_CustomerCompanyPrefix"
  ON legacy_invoice_archive (
    "TenantId",
    lower(COALESCE("CustomerSnapshotJson" ->> 'CompanyName', "CustomerSnapshotJson" ->> 'company', '')) text_pattern_ops
  );
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_TenantId_PdfMatchStatus"
  ON legacy_invoice_archive ("TenantId", "PdfMatchStatus");
-- jsonb_path_ops supports JSON containment predicates (@>), not substring search.
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_CustomerSnapshotJson_Gin"
  ON legacy_invoice_archive USING gin ("CustomerSnapshotJson" jsonb_path_ops);
CREATE INDEX IF NOT EXISTS "IX_legacy_invoice_archive_InvoiceLinesSnapshotJson_Gin"
  ON legacy_invoice_archive USING gin ("InvoiceLinesSnapshotJson" jsonb_path_ops);

CREATE OR REPLACE FUNCTION legacy_invoice_archive_reject_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'legacy invoice archive rows are append-only' USING ERRCODE='55000';
END $$;

CREATE OR REPLACE FUNCTION legacy_invoice_archive_reject_truncate()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'legacy invoice archive is append-only' USING ERRCODE='55000';
END $$;

DROP TRIGGER IF EXISTS "TR_legacy_invoice_archive_AppendOnly" ON legacy_invoice_archive;
CREATE TRIGGER "TR_legacy_invoice_archive_AppendOnly"
  BEFORE UPDATE OR DELETE ON legacy_invoice_archive
  FOR EACH ROW EXECUTE FUNCTION legacy_invoice_archive_reject_mutation();
DROP TRIGGER IF EXISTS "TR_legacy_invoice_archive_NoTruncate" ON legacy_invoice_archive;
CREATE TRIGGER "TR_legacy_invoice_archive_NoTruncate"
  BEFORE TRUNCATE ON legacy_invoice_archive
  FOR EACH STATEMENT EXECUTE FUNCTION legacy_invoice_archive_reject_truncate();
