-- Invoice controls. Additive only: legacy invoice/payment rows are not backfilled.
-- Finalized invoices use nullable snapshot fields for historic compatibility; newly
-- finalized invoices must satisfy the guarded snapshot check below.

ALTER TABLE invoices ALTER COLUMN "InvoiceNumber" DROP NOT NULL;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "Kind" varchar(24);
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "ServiceDate" date;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "ServicePeriodStart" date;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "ServicePeriodEnd" date;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "Currency" varchar(3);
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "SellerSnapshotJson" jsonb;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "RecipientSnapshotJson" jsonb;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "TaxProfileSnapshotJson" jsonb;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "TemplateKey" varchar(24);
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "TemplateVersion" varchar(80);
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "RenderVersion" varchar(80);
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "FinalizedByUserId" uuid;
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS "RowVersion" bigint NOT NULL DEFAULT 1;

ALTER TABLE invoice_items ALTER COLUMN "TaxRate" DROP NOT NULL;
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "TaxCategory" varchar(32);
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "TaxTreatment" varchar(32);
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "TaxReason" varchar(500);
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "DiscountKind" varchar(16);
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "DiscountValue" numeric(12,2);
ALTER TABLE invoice_items ADD COLUMN IF NOT EXISTS "DiscountAmount" numeric(12,2);

CREATE UNIQUE INDEX IF NOT EXISTS "UX_invoices_TenantId_Id" ON invoices("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_customers_TenantId_Id" ON customers("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_work_orders_TenantId_Id" ON work_orders("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_invoice_items_TenantId_Id" ON invoice_items("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_invoice_items_TenantId_InvoiceId_Id" ON invoice_items("TenantId", "InvoiceId", "Id");

DO $$ BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoices_kind_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT ck_invoices_kind_0031 CHECK
      ("Kind" IS NULL OR "Kind" IN ('Standard','Advance','Final','Correction','CreditNote','DebitNote')) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoices_currency_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT ck_invoices_currency_0031 CHECK ("Currency" IS NULL OR "Currency"='EUR') NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoices_status_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT ck_invoices_status_0031 CHECK ("Status" BETWEEN 0 AND 3) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoices_service_period_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT ck_invoices_service_period_0031 CHECK (
      "TaxProfileSnapshotJson" IS NULL OR
      (("ServiceDate" IS NOT NULL AND "ServicePeriodStart" IS NULL AND "ServicePeriodEnd" IS NULL) OR
       ("ServiceDate" IS NULL AND "ServicePeriodStart" IS NOT NULL AND "ServicePeriodEnd" IS NOT NULL AND "ServicePeriodStart" <= "ServicePeriodEnd"))
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoices_frozen_snapshot_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT ck_invoices_frozen_snapshot_0031 CHECK (
      "TaxProfileSnapshotJson" IS NULL OR
      ("SellerSnapshotJson" IS NOT NULL AND "RecipientSnapshotJson" IS NOT NULL AND "Kind" IS NOT NULL AND
       "InvoiceNumber" IS NOT NULL AND "Currency"='EUR' AND "TemplateKey" IS NOT NULL AND "TemplateKey" IN ('Classic','Compact','Workshop') AND
       "TemplateVersion" IS NOT NULL AND "RenderVersion" IS NOT NULL AND "FinalizedAt" IS NOT NULL)
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoice_items_tax_metadata_0031' AND conrelid='invoice_items'::regclass) THEN
    ALTER TABLE invoice_items ADD CONSTRAINT ck_invoice_items_tax_metadata_0031 CHECK (
      "TaxCategory" IS NULL OR
      ("TaxCategory" IN ('StandardRate','ReducedRate','SmallBusiness19') AND
       "TaxTreatment" IS NOT NULL AND "TaxTreatment" IN ('Standard','SmallBusiness19') AND
       (("TaxCategory"='StandardRate' AND "TaxTreatment"='Standard' AND "TaxRate"=19 AND "TaxReason" IS NULL) OR
        ("TaxCategory"='ReducedRate' AND "TaxTreatment"='Standard' AND "TaxRate"=7 AND "TaxReason" IS NOT NULL AND length(btrim("TaxReason"))>0) OR
        ("TaxCategory"='SmallBusiness19' AND "TaxTreatment"='SmallBusiness19' AND "TaxRate"=0 AND "TaxReason" IS NOT NULL AND length(btrim("TaxReason"))>0)))
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoice_items_discount_0031' AND conrelid='invoice_items'::regclass) THEN
    ALTER TABLE invoice_items ADD CONSTRAINT ck_invoice_items_discount_0031 CHECK (
      ("DiscountKind" IS NULL AND "DiscountValue" IS NULL AND "DiscountAmount" IS NULL) OR
      ("DiscountKind"='None' AND "DiscountValue" IS NOT NULL AND "DiscountAmount" IS NOT NULL AND "DiscountValue"=0 AND "DiscountAmount"=0) OR
      ("DiscountKind" IN ('Percent','Amount') AND "DiscountValue" IS NOT NULL AND "DiscountAmount" IS NOT NULL AND "DiscountValue">=0 AND "DiscountAmount">=0 AND
       "DiscountAmount" <= round("Quantity" * "UnitPriceNet",2) AND
       ("DiscountKind"<>'Percent' OR "DiscountValue"<=100) AND
       ("DiscountKind"<>'Amount' OR "DiscountValue"<=round("Quantity" * "UnitPriceNet",2)))
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_invoice_items_line_math_0031' AND conrelid='invoice_items'::regclass) THEN
    ALTER TABLE invoice_items ADD CONSTRAINT ck_invoice_items_line_math_0031 CHECK (
      "DiscountKind" IS NULL OR "TaxCategory" IS NULL OR
      ("NetTotal"=round("Quantity"*"UnitPriceNet"-"DiscountAmount",2) AND
       "TaxTotal"=round("NetTotal"*"TaxRate"/100,2) AND "GrossTotal"="NetTotal"+"TaxTotal")
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoices_customer_tenant_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT fk_invoices_customer_tenant_0031
      FOREIGN KEY ("TenantId","CustomerId") REFERENCES customers("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoices_work_order_tenant_0031' AND conrelid='invoices'::regclass) THEN
    ALTER TABLE invoices ADD CONSTRAINT fk_invoices_work_order_tenant_0031
      FOREIGN KEY ("TenantId","WorkOrderId") REFERENCES work_orders("TenantId","Id") ON DELETE SET NULL ("WorkOrderId") NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoice_items_invoice_tenant_0031' AND conrelid='invoice_items'::regclass) THEN
    ALTER TABLE invoice_items ADD CONSTRAINT fk_invoice_items_invoice_tenant_0031
      FOREIGN KEY ("TenantId","InvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE CASCADE NOT VALID;
  END IF;
END $$;

CREATE TABLE IF NOT EXISTS billing_profiles (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL UNIQUE,
  "SellerLegalName" varchar(240) NOT NULL,
  "Street" varchar(240) NOT NULL,
  "PostalCode" varchar(24) NOT NULL,
  "City" varchar(160) NOT NULL,
  "CountryCode" varchar(2) NOT NULL,
  "TaxNumber" varchar(80),
  "VatId" varchar(40),
  "TaxRegime" varchar(32) NOT NULL,
  "EffectiveFrom" date NOT NULL,
  "TaxPolicyVersion" varchar(80) NOT NULL,
  "SmallBusinessWording" varchar(1000),
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  CONSTRAINT ck_billing_profiles_tax_regime_0031 CHECK ("TaxRegime" IN ('Standard','SmallBusiness19')),
  CONSTRAINT ck_billing_profiles_tax_id_0031 CHECK ("TaxNumber" IS NOT NULL OR "VatId" IS NOT NULL),
  CONSTRAINT ck_billing_profiles_country_0031 CHECK ("CountryCode"='DE'),
  CONSTRAINT ck_billing_profiles_small_business_wording_0031 CHECK ("TaxRegime"<>'SmallBusiness19' OR ("SmallBusinessWording" IS NOT NULL AND length(btrim("SmallBusinessWording"))>0))
);

CREATE TABLE IF NOT EXISTS invoice_tax_summaries (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "InvoiceId" uuid NOT NULL,
  "TaxCategory" varchar(32) NOT NULL,
  "TaxRate" numeric(5,2) NOT NULL,
  "TaxReason" varchar(500),
  "TaxableBasis" numeric(12,2) NOT NULL,
  "DiscountAmount" numeric(12,2) NOT NULL,
  "TaxAmount" numeric(12,2) NOT NULL,
  "GrossAmount" numeric(12,2) NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT fk_invoice_tax_summaries_invoice_0031 FOREIGN KEY ("TenantId","InvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT uq_invoice_tax_summaries_group_0031 UNIQUE NULLS NOT DISTINCT ("TenantId","InvoiceId","TaxCategory","TaxRate","TaxReason"),
  CONSTRAINT ck_invoice_tax_summaries_category_0031 CHECK (
    ("TaxCategory"='StandardRate' AND "TaxRate"=19 AND "TaxReason" IS NULL) OR
    ("TaxCategory"='ReducedRate' AND "TaxRate"=7 AND "TaxReason" IS NOT NULL AND length(btrim("TaxReason"))>0) OR
    ("TaxCategory"='SmallBusiness19' AND "TaxRate"=0 AND "TaxReason" IS NOT NULL AND length(btrim("TaxReason"))>0)
  ),
  CONSTRAINT ck_invoice_tax_summaries_amounts_0031 CHECK ("TaxableBasis">=0 AND "DiscountAmount">=0 AND "TaxAmount">=0 AND "GrossAmount">=0)
);

CREATE TABLE IF NOT EXISTS invoice_artifacts (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "InvoiceId" uuid NOT NULL,
  "Format" varchar(32) NOT NULL,
  "ArtifactBytes" bytea NOT NULL,
  "Sha256" varchar(64) NOT NULL,
  "ByteLength" bigint NOT NULL,
  "MimeType" varchar(120) NOT NULL,
  "GeneratorVersion" varchar(80) NOT NULL,
  "TemplateVersion" varchar(80),
  "ValidationStatus" varchar(24),
  "ValidatorVersion" varchar(80),
  "RulesetVersion" varchar(120),
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT fk_invoice_artifacts_invoice_0031 FOREIGN KEY ("TenantId","InvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT uq_invoice_artifacts_invoice_format_0031 UNIQUE ("TenantId","InvoiceId","Format"),
  CONSTRAINT ck_invoice_artifacts_format_0031 CHECK ("Format" IN ('Pdf','En16931CiiXml')),
  CONSTRAINT ck_invoice_artifacts_size_0031 CHECK ("ByteLength">0 AND "ByteLength"=octet_length("ArtifactBytes") AND "ByteLength"<=10485760),
  CONSTRAINT ck_invoice_artifacts_sha256_0031 CHECK ("Sha256" ~ '^[0-9a-f]{64}$'),
  CONSTRAINT ck_invoice_artifacts_mime_0031 CHECK (("Format"='Pdf' AND "MimeType"='application/pdf') OR ("Format"='En16931CiiXml' AND "MimeType" IN ('application/xml','text/xml'))),
  CONSTRAINT ck_invoice_artifacts_validation_0031 CHECK ("ValidationStatus" IS NULL OR "ValidationStatus" IN ('NotRequired','Passed','Failed'))
);

CREATE TABLE IF NOT EXISTS invoice_relations (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "SourceInvoiceId" uuid NOT NULL,
  "TargetInvoiceId" uuid NOT NULL,
  "RelationType" varchar(24) NOT NULL,
  "Reason" varchar(1000),
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT fk_invoice_relations_source_0031 FOREIGN KEY ("TenantId","SourceInvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT fk_invoice_relations_target_0031 FOREIGN KEY ("TenantId","TargetInvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT uq_invoice_relations_edge_0031 UNIQUE ("TenantId","SourceInvoiceId","TargetInvoiceId","RelationType"),
  CONSTRAINT ck_invoice_relations_distinct_0031 CHECK ("SourceInvoiceId"<>"TargetInvoiceId"),
  CONSTRAINT ck_invoice_relations_type_0031 CHECK ("RelationType" IN ('Corrects','Credits','Debits','SettlesAdvance','SettledByFinal'))
);
CREATE INDEX IF NOT EXISTS "IX_invoice_relations_target" ON invoice_relations("TenantId","TargetInvoiceId","RelationType");

CREATE TABLE IF NOT EXISTS invoice_settlements (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "FinalInvoiceId" uuid NOT NULL,
  "AdvanceInvoiceId" uuid NOT NULL,
  "TaxCategory" varchar(32) NOT NULL,
  "TaxRate" numeric(5,2) NOT NULL,
  "TaxReason" varchar(500),
  "AllocatedAmount" numeric(12,2) NOT NULL,
  "AllocatedTaxAmount" numeric(12,2) NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "CreatedByUserId" uuid,
  CONSTRAINT fk_invoice_settlements_final_0031 FOREIGN KEY ("TenantId","FinalInvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT fk_invoice_settlements_advance_0031 FOREIGN KEY ("TenantId","AdvanceInvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT uq_invoice_settlements_group_0031 UNIQUE NULLS NOT DISTINCT ("TenantId","FinalInvoiceId","AdvanceInvoiceId","TaxCategory","TaxRate","TaxReason"),
  CONSTRAINT ck_invoice_settlements_distinct_0031 CHECK ("FinalInvoiceId"<>"AdvanceInvoiceId"),
  CONSTRAINT ck_invoice_settlements_amounts_0031 CHECK ("AllocatedAmount">0 AND "AllocatedTaxAmount">=0),
  CONSTRAINT ck_invoice_settlements_category_0031 CHECK ("TaxCategory" IN ('StandardRate','ReducedRate','SmallBusiness19'))
);
CREATE INDEX IF NOT EXISTS "IX_invoice_settlements_advance" ON invoice_settlements("TenantId","AdvanceInvoiceId");

CREATE TABLE IF NOT EXISTS payment_events (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "InvoiceId" uuid NOT NULL,
  "EventType" varchar(16) NOT NULL,
  "Amount" numeric(12,2) NOT NULL,
  "ReceivedAt" timestamptz NOT NULL,
  "Method" varchar(40) NOT NULL,
  "ExternalReference" varchar(240),
  "Note" varchar(1000),
  "ActorUserId" uuid NOT NULL,
  "Reason" varchar(1000),
  "ReversesEventId" uuid,
  "IdempotencyKey" varchar(200) NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT fk_payment_events_invoice_0031 FOREIGN KEY ("TenantId","InvoiceId") REFERENCES invoices("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT uq_payment_events_tenant_invoice_id_0031 UNIQUE ("TenantId","InvoiceId","Id"),
  CONSTRAINT uq_payment_events_idempotency_0031 UNIQUE ("TenantId","IdempotencyKey"),
  CONSTRAINT fk_payment_events_reversal_0031 FOREIGN KEY ("TenantId","InvoiceId","ReversesEventId") REFERENCES payment_events("TenantId","InvoiceId","Id") ON DELETE RESTRICT,
  CONSTRAINT ck_payment_events_type_0031 CHECK ("EventType" IN ('Receipt','Reversal')),
  CONSTRAINT ck_payment_events_amount_0031 CHECK ("Amount">0),
  CONSTRAINT ck_payment_events_reversal_shape_0031 CHECK (("EventType"='Receipt' AND "ReversesEventId" IS NULL AND "Reason" IS NULL) OR ("EventType"='Reversal' AND "ReversesEventId" IS NOT NULL AND "Reason" IS NOT NULL AND length(btrim("Reason"))>0))
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_payment_events_one_reversal" ON payment_events("TenantId","ReversesEventId") WHERE "ReversesEventId" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_payment_events_invoice_received" ON payment_events("TenantId","InvoiceId","ReceivedAt","CreatedAt");

CREATE TABLE IF NOT EXISTS invoice_audit_events (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "ActorUserId" uuid,
  "OccurredAt" timestamptz NOT NULL,
  "CorrelationId" uuid NOT NULL,
  "Action" varchar(80) NOT NULL,
  "ResourceType" varchar(40) NOT NULL,
  "ResourceId" uuid,
  "BeforeHash" varchar(64),
  "AfterHash" varchar(64),
  "SafeDiffJson" jsonb,
  CONSTRAINT ck_invoice_audit_action_0031 CHECK (length(btrim("Action"))>0),
  CONSTRAINT ck_invoice_audit_hashes_0031 CHECK (("BeforeHash" IS NULL OR "BeforeHash" ~ '^[0-9a-f]{64}$') AND ("AfterHash" IS NULL OR "AfterHash" ~ '^[0-9a-f]{64}$'))
);
CREATE INDEX IF NOT EXISTS "IX_invoice_audit_tenant_time" ON invoice_audit_events("TenantId","OccurredAt","Id");
CREATE INDEX IF NOT EXISTS "IX_invoice_audit_resource" ON invoice_audit_events("TenantId","ResourceType","ResourceId","OccurredAt");

CREATE TABLE IF NOT EXISTS invoice_export_events (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "ActorUserId" uuid NOT NULL,
  "OccurredAt" timestamptz NOT NULL,
  "CorrelationId" uuid NOT NULL,
  "Format" varchar(16) NOT NULL,
  "FromDate" date,
  "ToDate" date,
  "RowCount" integer NOT NULL,
  "ContentSha256" varchar(64) NOT NULL,
  CONSTRAINT ck_invoice_export_format_0031 CHECK ("Format" IN ('Csv','Jsonl')),
  CONSTRAINT ck_invoice_export_range_0031 CHECK ("FromDate" IS NULL OR "ToDate" IS NULL OR "FromDate"<="ToDate"),
  CONSTRAINT ck_invoice_export_count_0031 CHECK ("RowCount">=0),
  CONSTRAINT ck_invoice_export_hash_0031 CHECK ("ContentSha256" ~ '^[0-9a-f]{64}$')
);
CREATE INDEX IF NOT EXISTS "IX_invoice_export_tenant_time" ON invoice_export_events("TenantId","OccurredAt","Id");

CREATE TABLE IF NOT EXISTS billing_idempotency (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL,
  "PrincipalId" uuid NOT NULL,
  "Operation" varchar(120) NOT NULL,
  "IdempotencyKey" varchar(200) NOT NULL,
  "RequestSha256" varchar(64) NOT NULL,
  "HttpStatus" integer NOT NULL,
  "ResponseJson" jsonb NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  CONSTRAINT uq_billing_idempotency_scope_0031 UNIQUE ("TenantId","PrincipalId","Operation","IdempotencyKey"),
  CONSTRAINT ck_billing_idempotency_status_0031 CHECK ("HttpStatus" BETWEEN 100 AND 599),
  CONSTRAINT ck_billing_idempotency_hash_0031 CHECK ("RequestSha256" ~ '^[0-9a-f]{64}$')
);

-- Tenant foreign keys are resolved dynamically because the foundation migration uses
-- lowercase Id while EF EnsureCreated uses quoted PascalCase Id.
DO $$
DECLARE tenant_key text;
DECLARE table_name text;
DECLARE tables text[] := ARRAY['billing_profiles','invoice_tax_summaries','invoice_artifacts','invoice_relations','invoice_settlements','payment_events','invoice_audit_events','invoice_export_events','billing_idempotency'];
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE information_schema.columns.table_schema='public' AND information_schema.columns.table_name='tenants' AND information_schema.columns.column_name='Id') THEN
    tenant_key := '"Id"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE information_schema.columns.table_schema='public' AND information_schema.columns.table_name='tenants' AND information_schema.columns.column_name='id') THEN
    tenant_key := 'id';
  ELSE
    RAISE EXCEPTION 'Cannot add invoice controls tenant FKs: tenants key column not found';
  END IF;
  FOREACH table_name IN ARRAY tables LOOP
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname=('fk_'||table_name||'_tenant_0031') AND conrelid=to_regclass(table_name)) THEN
      EXECUTE format('ALTER TABLE %I ADD CONSTRAINT %I FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT', table_name, 'fk_'||table_name||'_tenant_0031', tenant_key);
    END IF;
  END LOOP;
END $$;

-- Actor references are tenant-scoped through membership (legacy snake_case and
-- EnsureCreated PascalCase column spellings are both supported).
DO $$
DECLARE membership_tenant_key text;
DECLARE membership_user_key text;
DECLARE tenant_actor_tables text[] := ARRAY['payment_events','invoice_audit_events','invoice_export_events','invoice_settlements'];
DECLARE table_name text;
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE information_schema.columns.table_schema='public' AND information_schema.columns.table_name='memberships' AND information_schema.columns.column_name='TenantId') THEN
    membership_tenant_key := '"TenantId"';
    membership_user_key := '"UserId"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE information_schema.columns.table_schema='public' AND information_schema.columns.table_name='memberships' AND information_schema.columns.column_name='tenant_id') THEN
    membership_tenant_key := 'tenant_id';
    membership_user_key := 'user_id';
  ELSE
    RAISE EXCEPTION 'Cannot add invoice controls actor FKs: membership tenant/user columns not found';
  END IF;
  FOREACH table_name IN ARRAY tenant_actor_tables LOOP
    IF table_name='payment_events' AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_payment_events_actor_membership_0031' AND conrelid='payment_events'::regclass) THEN
      EXECUTE format('ALTER TABLE payment_events ADD CONSTRAINT fk_payment_events_actor_membership_0031 FOREIGN KEY ("TenantId","ActorUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key, membership_user_key);
    ELSIF table_name='invoice_audit_events' AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoice_audit_actor_membership_0031' AND conrelid='invoice_audit_events'::regclass) THEN
      EXECUTE format('ALTER TABLE invoice_audit_events ADD CONSTRAINT fk_invoice_audit_actor_membership_0031 FOREIGN KEY ("TenantId","ActorUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key, membership_user_key);
    ELSIF table_name='invoice_export_events' AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoice_export_actor_membership_0031' AND conrelid='invoice_export_events'::regclass) THEN
      EXECUTE format('ALTER TABLE invoice_export_events ADD CONSTRAINT fk_invoice_export_actor_membership_0031 FOREIGN KEY ("TenantId","ActorUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key, membership_user_key);
    ELSIF table_name='invoice_settlements' AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoice_settlements_actor_membership_0031' AND conrelid='invoice_settlements'::regclass) THEN
      EXECUTE format('ALTER TABLE invoice_settlements ADD CONSTRAINT fk_invoice_settlements_actor_membership_0031 FOREIGN KEY ("TenantId","CreatedByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key, membership_user_key);
    END IF;
  END LOOP;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_invoices_finalizer_membership_0031' AND conrelid='invoices'::regclass) THEN
    EXECUTE format('ALTER TABLE invoices ADD CONSTRAINT fk_invoices_finalizer_membership_0031 FOREIGN KEY ("TenantId","FinalizedByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key, membership_user_key);
  END IF;
END $$;

CREATE OR REPLACE FUNCTION invoice_0031_reject_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION '% rows are append-only', TG_TABLE_NAME USING ERRCODE='55000';
END $$;
CREATE OR REPLACE FUNCTION invoice_0031_reject_truncate() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE='55000';
END $$;

DO $$
DECLARE table_name text;
DECLARE tables text[] := ARRAY['invoice_artifacts','invoice_relations','payment_events','invoice_audit_events','invoice_export_events'];
BEGIN
  FOREACH table_name IN ARRAY tables LOOP
    EXECUTE format('DROP TRIGGER IF EXISTS %I ON %I', 'trg_'||table_name||'_append_only_0031', table_name);
    EXECUTE format('CREATE TRIGGER %I BEFORE UPDATE OR DELETE ON %I FOR EACH ROW EXECUTE FUNCTION invoice_0031_reject_mutation()', 'trg_'||table_name||'_append_only_0031', table_name);
    EXECUTE format('DROP TRIGGER IF EXISTS %I ON %I', 'trg_'||table_name||'_no_truncate_0031', table_name);
    EXECUTE format('CREATE TRIGGER %I BEFORE TRUNCATE ON %I FOR EACH STATEMENT EXECUTE FUNCTION invoice_0031_reject_truncate()', 'trg_'||table_name||'_no_truncate_0031', table_name);
  END LOOP;
END $$;

CREATE OR REPLACE FUNCTION invoice_0031_guard_finalized_document() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE finalized_at timestamptz;
BEGIN
  IF TG_TABLE_NAME='invoices' THEN
    IF TG_OP='DELETE' AND OLD."FinalizedAt" IS NOT NULL THEN
      RAISE EXCEPTION 'finalized invoices cannot be deleted' USING ERRCODE='55000';
    END IF;
    IF TG_OP='UPDATE' AND OLD."FinalizedAt" IS NOT NULL THEN
      RAISE EXCEPTION 'finalized invoices are immutable' USING ERRCODE='55000';
    END IF;
    IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
  END IF;
  SELECT i."FinalizedAt" INTO finalized_at FROM invoices i WHERE i."TenantId"=OLD."TenantId" AND i."Id"=OLD."InvoiceId";
  IF finalized_at IS NOT NULL THEN
    RAISE EXCEPTION 'rows of a finalized invoice are immutable' USING ERRCODE='55000';
  END IF;
  IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
END $$;
DROP TRIGGER IF EXISTS trg_invoices_finalized_immutable_0031 ON invoices;
CREATE TRIGGER trg_invoices_finalized_immutable_0031 BEFORE UPDATE OR DELETE ON invoices FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_finalized_document();
DROP TRIGGER IF EXISTS trg_invoice_items_finalized_immutable_0031 ON invoice_items;
CREATE TRIGGER trg_invoice_items_finalized_immutable_0031 BEFORE UPDATE OR DELETE ON invoice_items FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_finalized_document();
DROP TRIGGER IF EXISTS trg_invoice_tax_summaries_finalized_immutable_0031 ON invoice_tax_summaries;
CREATE TRIGGER trg_invoice_tax_summaries_finalized_immutable_0031 BEFORE UPDATE OR DELETE ON invoice_tax_summaries FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_finalized_document();

CREATE OR REPLACE FUNCTION invoice_0031_guard_invoice_child_insert() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE finalized_at timestamptz;
BEGIN
  SELECT i."FinalizedAt" INTO finalized_at FROM invoices i WHERE i."TenantId"=NEW."TenantId" AND i."Id"=NEW."InvoiceId" FOR KEY SHARE;
  IF finalized_at IS NOT NULL THEN RAISE EXCEPTION 'cannot add rows to a finalized invoice' USING ERRCODE='55000'; END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_invoice_items_finalized_insert_0031 ON invoice_items;
CREATE TRIGGER trg_invoice_items_finalized_insert_0031 BEFORE INSERT ON invoice_items FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_invoice_child_insert();
DROP TRIGGER IF EXISTS trg_invoice_tax_summaries_finalized_insert_0031 ON invoice_tax_summaries;
CREATE TRIGGER trg_invoice_tax_summaries_finalized_insert_0031 BEFORE INSERT ON invoice_tax_summaries FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_invoice_child_insert();
DROP TRIGGER IF EXISTS trg_invoice_artifacts_finalized_insert_0031 ON invoice_artifacts;
CREATE OR REPLACE FUNCTION invoice_0031_guard_artifact_insert() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE finalized_at timestamptz;
BEGIN
  SELECT i."FinalizedAt" INTO finalized_at FROM invoices i WHERE i."TenantId"=NEW."TenantId" AND i."Id"=NEW."InvoiceId" FOR KEY SHARE;
  IF finalized_at IS NULL THEN RAISE EXCEPTION 'artifacts can only be persisted for finalized invoices' USING ERRCODE='55000'; END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER trg_invoice_artifacts_finalized_insert_0031 BEFORE INSERT ON invoice_artifacts FOR EACH ROW EXECUTE FUNCTION invoice_0031_guard_artifact_insert();

CREATE OR REPLACE FUNCTION invoice_0031_require_final_artifact() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE net_total numeric(12,2);
DECLARE discount_total numeric(12,2);
DECLARE tax_total numeric(12,2);
DECLARE gross_total numeric(12,2);
DECLARE item_count integer;
DECLARE unclassified_count integer;
DECLARE item_net numeric(12,2);
DECLARE item_tax numeric(12,2);
DECLARE item_gross numeric(12,2);
BEGIN
  IF NEW."FinalizedAt" IS NOT NULL AND OLD."FinalizedAt" IS NULL THEN
    IF NEW."Status"<>1 OR NEW."FinalizedByUserId" IS NULL OR NEW."TaxProfileSnapshotJson" IS NULL OR
       NEW."SellerSnapshotJson" IS NULL OR NEW."RecipientSnapshotJson" IS NULL THEN
      RAISE EXCEPTION 'new finalization requires finalized status, actor, and complete frozen snapshots' USING ERRCODE='23514';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM invoice_artifacts a WHERE a."TenantId"=NEW."TenantId" AND a."InvoiceId"=NEW."Id" AND a."Format"='Pdf') THEN
      RAISE EXCEPTION 'finalized invoice must persist its exact PDF artifact in the same transaction' USING ERRCODE='23514';
    END IF;
    SELECT count(*),count(*) FILTER (WHERE i."TaxCategory" IS NULL OR i."DiscountKind" IS NULL),
           coalesce(sum(i."NetTotal"),0),coalesce(sum(i."TaxTotal"),0),coalesce(sum(i."GrossTotal"),0)
      INTO item_count,unclassified_count,item_net,item_tax,item_gross FROM invoice_items i
      WHERE i."TenantId"=NEW."TenantId" AND i."InvoiceId"=NEW."Id";
    IF item_count=0 OR unclassified_count<>0 OR item_net<>NEW."NetTotal" OR item_tax<>NEW."TaxTotal" OR item_gross<>NEW."GrossTotal" THEN
      RAISE EXCEPTION 'finalized invoice lines must be classified and reconcile to frozen totals' USING ERRCODE='23514';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM invoice_tax_summaries s WHERE s."TenantId"=NEW."TenantId" AND s."InvoiceId"=NEW."Id") THEN
      RAISE EXCEPTION 'finalized invoice must persist tax summaries in the same transaction' USING ERRCODE='23514';
    END IF;
    SELECT coalesce(sum(s."TaxableBasis"),0),coalesce(sum(s."DiscountAmount"),0),coalesce(sum(s."TaxAmount"),0),coalesce(sum(s."GrossAmount"),0)
      INTO net_total,discount_total,tax_total,gross_total FROM invoice_tax_summaries s
      WHERE s."TenantId"=NEW."TenantId" AND s."InvoiceId"=NEW."Id";
    IF net_total-discount_total<>NEW."NetTotal" OR tax_total<>NEW."TaxTotal" OR gross_total<>NEW."GrossTotal" THEN
      RAISE EXCEPTION 'invoice tax summaries must reconcile to frozen totals' USING ERRCODE='23514';
    END IF;
  END IF;
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_invoice_finalization_require_artifact_0031 ON invoices;
CREATE CONSTRAINT TRIGGER trg_invoice_finalization_require_artifact_0031
AFTER UPDATE ON invoices DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION invoice_0031_require_final_artifact();

CREATE OR REPLACE FUNCTION invoice_0031_check_relation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE source_row invoices%ROWTYPE;
DECLARE target_row invoices%ROWTYPE;
DECLARE creates_cycle boolean;
BEGIN
  PERFORM pg_advisory_xact_lock(hashtextextended(NEW."TenantId"::text,0));
  SELECT * INTO source_row FROM invoices WHERE "TenantId"=NEW."TenantId" AND "Id"=NEW."SourceInvoiceId";
  SELECT * INTO target_row FROM invoices WHERE "TenantId"=NEW."TenantId" AND "Id"=NEW."TargetInvoiceId";
  IF source_row."CustomerId" IS DISTINCT FROM target_row."CustomerId" OR coalesce(source_row."Currency",'EUR')<>coalesce(target_row."Currency",'EUR') THEN
    RAISE EXCEPTION 'invoice relation requires same customer and currency' USING ERRCODE='23514';
  END IF;
  IF NEW."RelationType" IN ('Corrects','Credits','Debits') AND (target_row."FinalizedAt" IS NULL OR source_row."Kind" IS NULL OR source_row."Kind" NOT IN ('Correction','CreditNote','DebitNote')) THEN
    RAISE EXCEPTION 'correction relation requires a finalized original and correction document kind' USING ERRCODE='23514';
  END IF;
  IF NEW."RelationType"='SettlesAdvance' AND (source_row."Kind" IS DISTINCT FROM 'Final' OR target_row."Kind" IS DISTINCT FROM 'Advance') THEN
    RAISE EXCEPTION 'SettlesAdvance requires a final source and advance target' USING ERRCODE='23514';
  END IF;
  IF NEW."RelationType"='SettledByFinal' AND (source_row."Kind" IS DISTINCT FROM 'Advance' OR target_row."Kind" IS DISTINCT FROM 'Final') THEN
    RAISE EXCEPTION 'SettledByFinal requires an advance source and final target' USING ERRCODE='23514';
  END IF;
  WITH RECURSIVE reach(id,path) AS (
    SELECT NEW."TargetInvoiceId", ARRAY[NEW."TargetInvoiceId"]::uuid[]
    UNION ALL
    SELECT r."TargetInvoiceId", reach.path||r."TargetInvoiceId"
      FROM reach JOIN invoice_relations r ON r."TenantId"=NEW."TenantId" AND r."SourceInvoiceId"=reach.id
      WHERE NOT r."TargetInvoiceId"=ANY(reach.path)
  ) SELECT EXISTS(SELECT 1 FROM reach WHERE id=NEW."SourceInvoiceId") INTO creates_cycle;
  IF creates_cycle THEN RAISE EXCEPTION 'invoice relation would create a cycle' USING ERRCODE='23514'; END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_invoice_relations_validate_0031 ON invoice_relations;
CREATE TRIGGER trg_invoice_relations_validate_0031 BEFORE INSERT ON invoice_relations FOR EACH ROW EXECUTE FUNCTION invoice_0031_check_relation();

CREATE OR REPLACE FUNCTION invoice_0031_check_payment_event() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE original payment_events%ROWTYPE;
BEGIN
  IF NEW."EventType"='Reversal' THEN
    SELECT * INTO original FROM payment_events WHERE "TenantId"=NEW."TenantId" AND "InvoiceId"=NEW."InvoiceId" AND "Id"=NEW."ReversesEventId" FOR KEY SHARE;
    IF original."Id" IS NULL OR original."EventType'<>'Receipt' OR original."Amount"<>NEW."Amount" THEN
      RAISE EXCEPTION 'reversal must fully reverse one receipt event' USING ERRCODE='23514';
    END IF;
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_payment_events_validate_reversal_0031 ON payment_events;
CREATE TRIGGER trg_payment_events_validate_reversal_0031 BEFORE INSERT ON payment_events FOR EACH ROW EXECUTE FUNCTION invoice_0031_check_payment_event();

CREATE OR REPLACE FUNCTION invoice_0031_check_settlement() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE final_row invoices%ROWTYPE;
DECLARE advance_row invoices%ROWTYPE;
BEGIN
  SELECT * INTO final_row FROM invoices WHERE "TenantId"=NEW."TenantId" AND "Id"=NEW."FinalInvoiceId" FOR UPDATE;
  SELECT * INTO advance_row FROM invoices WHERE "TenantId"=NEW."TenantId" AND "Id"=NEW."AdvanceInvoiceId" FOR UPDATE;
  IF final_row."Kind" IS DISTINCT FROM 'Final' OR final_row."FinalizedAt" IS NOT NULL OR advance_row."Kind" IS DISTINCT FROM 'Advance' OR advance_row."FinalizedAt" IS NULL OR
     final_row."CustomerId" IS DISTINCT FROM advance_row."CustomerId" OR coalesce(final_row."Currency",'EUR')<>coalesce(advance_row."Currency",'EUR') THEN
    RAISE EXCEPTION 'settlement requires a draft final invoice and same-customer finalized advance invoice' USING ERRCODE='23514';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM invoice_tax_summaries s WHERE s."TenantId"=NEW."TenantId" AND s."InvoiceId"=NEW."AdvanceInvoiceId" AND s."TaxCategory"=NEW."TaxCategory" AND s."TaxRate"=NEW."TaxRate" AND s."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") THEN
    RAISE EXCEPTION 'settlement tax group must exist on advance invoice' USING ERRCODE='23514';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM invoice_tax_summaries s WHERE s."TenantId"=NEW."TenantId" AND s."InvoiceId"=NEW."FinalInvoiceId" AND s."TaxCategory"=NEW."TaxCategory" AND s."TaxRate"=NEW."TaxRate" AND s."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") THEN
    RAISE EXCEPTION 'settlement tax group must exist on final invoice' USING ERRCODE='23514';
  END IF;
  IF (SELECT coalesce(sum(s."AllocatedAmount"),0)+NEW."AllocatedAmount" FROM invoice_settlements s WHERE s."TenantId"=NEW."TenantId" AND s."AdvanceInvoiceId"=NEW."AdvanceInvoiceId" AND s."TaxCategory"=NEW."TaxCategory" AND s."TaxRate"=NEW."TaxRate" AND s."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") >
     (SELECT x."GrossAmount" FROM invoice_tax_summaries x WHERE x."TenantId"=NEW."TenantId" AND x."InvoiceId"=NEW."AdvanceInvoiceId" AND x."TaxCategory"=NEW."TaxCategory" AND x."TaxRate"=NEW."TaxRate" AND x."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") OR
     (SELECT coalesce(sum(s."AllocatedTaxAmount"),0)+NEW."AllocatedTaxAmount" FROM invoice_settlements s WHERE s."TenantId"=NEW."TenantId" AND s."AdvanceInvoiceId"=NEW."AdvanceInvoiceId" AND s."TaxCategory"=NEW."TaxCategory" AND s."TaxRate"=NEW."TaxRate" AND s."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") >
     (SELECT x."TaxAmount" FROM invoice_tax_summaries x WHERE x."TenantId"=NEW."TenantId" AND x."InvoiceId"=NEW."AdvanceInvoiceId" AND x."TaxCategory"=NEW."TaxCategory" AND x."TaxRate"=NEW."TaxRate" AND x."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") THEN
    RAISE EXCEPTION 'settlement exceeds remaining advance tax group' USING ERRCODE='23514';
  END IF;
  IF (SELECT coalesce(sum(s."AllocatedAmount"),0)+NEW."AllocatedAmount" FROM invoice_settlements s WHERE s."TenantId"=NEW."TenantId" AND s."FinalInvoiceId"=NEW."FinalInvoiceId" AND s."TaxCategory"=NEW."TaxCategory" AND s."TaxRate"=NEW."TaxRate" AND s."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") >
     (SELECT x."GrossAmount" FROM invoice_tax_summaries x WHERE x."TenantId"=NEW."TenantId" AND x."InvoiceId"=NEW."FinalInvoiceId" AND x."TaxCategory"=NEW."TaxCategory" AND x."TaxRate"=NEW."TaxRate" AND x."TaxReason" IS NOT DISTINCT FROM NEW."TaxReason") THEN
    RAISE EXCEPTION 'settlement exceeds final invoice tax group amount' USING ERRCODE='23514';
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_invoice_settlements_validate_0031 ON invoice_settlements;
CREATE TRIGGER trg_invoice_settlements_validate_0031 BEFORE INSERT ON invoice_settlements FOR EACH ROW EXECUTE FUNCTION invoice_0031_check_settlement();

-- New billing privileges are catalogued but granted only to existing owner/admin roles.
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='permissions' AND column_name='Id') THEN
    INSERT INTO permissions ("Id","Code","Description") VALUES
      (gen_random_uuid(),'billing.draft.manage','Create and edit invoice drafts'),
      (gen_random_uuid(),'billing.finalize','Finalize invoices'),
      (gen_random_uuid(),'billing.payment.record','Record invoice receipts'),
      (gen_random_uuid(),'billing.payment.reverse','Reverse new invoice receipt events'),
      (gen_random_uuid(),'billing.profile.manage','Manage billing profile and tax settings'),
      (gen_random_uuid(),'billing.export','Export invoice data'),
      (gen_random_uuid(),'billing.audit.read','Read invoice audit events')
    ON CONFLICT ("Code") DO NOTHING;
    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='role_permissions' AND column_name='RolesId') THEN
      INSERT INTO role_permissions ("RolesId","PermissionsId")
      SELECT r."Id",p."Id" FROM roles r CROSS JOIN permissions p
       WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('billing.draft.manage','billing.finalize','billing.payment.record','billing.payment.reverse','billing.profile.manage','billing.export','billing.audit.read')
      ON CONFLICT ("RolesId","PermissionsId") DO NOTHING;
    ELSE
      INSERT INTO role_permissions ("RoleId","PermissionId")
      SELECT r."Id",p."Id" FROM roles r CROSS JOIN permissions p
       WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('billing.draft.manage','billing.finalize','billing.payment.record','billing.payment.reverse','billing.profile.manage','billing.export','billing.audit.read')
      ON CONFLICT ("RoleId","PermissionId") DO NOTHING;
    END IF;
  ELSE
    INSERT INTO permissions (id,code,description) VALUES
      (gen_random_uuid(),'billing.draft.manage','Create and edit invoice drafts'),
      (gen_random_uuid(),'billing.finalize','Finalize invoices'),
      (gen_random_uuid(),'billing.payment.record','Record invoice receipts'),
      (gen_random_uuid(),'billing.payment.reverse','Reverse new invoice receipt events'),
      (gen_random_uuid(),'billing.profile.manage','Manage billing profile and tax settings'),
      (gen_random_uuid(),'billing.export','Export invoice data'),
      (gen_random_uuid(),'billing.audit.read','Read invoice audit events')
    ON CONFLICT (code) DO NOTHING;
    INSERT INTO role_permissions (roles_id,permissions_id)
    SELECT r.id,p.id FROM roles r CROSS JOIN permissions p
     WHERE r.name='Owner / Administrator' AND p.code IN ('billing.draft.manage','billing.finalize','billing.payment.record','billing.payment.reverse','billing.profile.manage','billing.export','billing.audit.read')
    ON CONFLICT (roles_id,permissions_id) DO NOTHING;
  END IF;
END $$;
