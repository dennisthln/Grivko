-- Separate tenant-scoped offer aggregate. No invoice or payment semantics.
CREATE TABLE IF NOT EXISTS offers (
  "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "CustomerId" uuid NOT NULL, "WorkOrderId" uuid NULL,
  "Status" varchar(16) NOT NULL CHECK ("Status" IN ('Draft','Finalized')), "OfferNumber" varchar(32) NULL,
  "OfferDate" date NOT NULL, "ValidUntil" date NOT NULL, "TemplateKey" varchar(32) NOT NULL,
  "Notes" varchar(2000) NULL, "RecipientJson" jsonb NULL, "SellerSnapshotJson" jsonb NULL,
  "CustomerSnapshotJson" jsonb NULL, "TaxProfileSnapshotJson" jsonb NULL,
  "NetTotal" numeric(12,2) NOT NULL CHECK ("NetTotal" >= 0), "TaxTotal" numeric(12,2) NOT NULL CHECK ("TaxTotal" >= 0),
  "GrossTotal" numeric(12,2) NOT NULL CHECK ("GrossTotal" >= 0), "Version" bigint NOT NULL CHECK ("Version" > 0),
  "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz NOT NULL, "FinalizedAt" timestamptz NULL, "FinalizedByUserId" uuid NULL,
  CONSTRAINT "AK_offers_TenantId_Id" UNIQUE ("TenantId","Id"),
  CONSTRAINT "FK_offers_customers_tenant" FOREIGN KEY ("TenantId","CustomerId") REFERENCES customers("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT "FK_offers_work_orders_tenant" FOREIGN KEY ("TenantId","WorkOrderId") REFERENCES work_orders("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT "CK_offers_validity" CHECK ("ValidUntil" >= "OfferDate"),
  CONSTRAINT "CK_offers_number_state" CHECK (("Status"='Draft' AND "OfferNumber" IS NULL AND "FinalizedAt" IS NULL) OR ("Status"='Finalized' AND "OfferNumber" IS NOT NULL AND "FinalizedAt" IS NOT NULL))
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_offers_tenant_number" ON offers("TenantId","OfferNumber") WHERE "OfferNumber" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_offers_tenant_status_date" ON offers("TenantId","Status","OfferDate" DESC);
CREATE INDEX IF NOT EXISTS "IX_offers_tenant_customer_date" ON offers("TenantId","CustomerId","OfferDate" DESC);

CREATE TABLE IF NOT EXISTS offer_items (
 "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "OfferId" uuid NOT NULL, "Type" varchar(24) NOT NULL,
 "Description" varchar(500) NOT NULL, "Quantity" numeric(12,3) NOT NULL CHECK ("Quantity">0), "Unit" varchar(30) NOT NULL,
 "UnitNet" numeric(12,2) NOT NULL CHECK ("UnitNet">=0), "DiscountKind" varchar(16) NOT NULL, "DiscountValue" numeric(12,2) NOT NULL CHECK ("DiscountValue">=0),
 "TaxCategory" varchar(32) NOT NULL, "TaxRate" numeric(5,2) NOT NULL CHECK ("TaxRate">=0), "TaxReason" varchar(500) NULL,
 "Net" numeric(12,2) NOT NULL CHECK ("Net">=0), "Tax" numeric(12,2) NOT NULL CHECK ("Tax">=0), "Gross" numeric(12,2) NOT NULL CHECK ("Gross">=0),
 CONSTRAINT "FK_offer_items_offer" FOREIGN KEY ("TenantId","OfferId") REFERENCES offers("TenantId","Id") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS "IX_offer_items_tenant_offer" ON offer_items("TenantId","OfferId");
CREATE TABLE IF NOT EXISTS offer_artifacts (
 "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "OfferId" uuid NOT NULL, "Bytes" bytea NOT NULL,
 "Sha256" varchar(64) NOT NULL CHECK ("Sha256" ~ '^[0-9a-f]{64}$'), "ByteLength" bigint NOT NULL CHECK ("ByteLength">0),
 "MimeType" varchar(64) NOT NULL, "GeneratorVersion" varchar(64) NOT NULL, "CreatedAt" timestamptz NOT NULL,
 CONSTRAINT "FK_offer_artifacts_offer" FOREIGN KEY ("TenantId","OfferId") REFERENCES offers("TenantId","Id") ON DELETE RESTRICT,
 CONSTRAINT "AK_offer_artifacts_offer" UNIQUE ("TenantId","OfferId")
);
CREATE TABLE IF NOT EXISTS offer_audit_events (
 "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "OfferId" uuid NOT NULL, "ActorUserId" uuid NULL,
 "Action" varchar(64) NOT NULL, "OccurredAt" timestamptz NOT NULL, "Details" jsonb NULL,
 CONSTRAINT "FK_offer_audit_offer" FOREIGN KEY ("TenantId","OfferId") REFERENCES offers("TenantId","Id") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS "IX_offer_audit_tenant_offer_time" ON offer_audit_events("TenantId","OfferId","OccurredAt");
CREATE TABLE IF NOT EXISTS offer_number_counters (
 "TenantId" uuid NOT NULL, "Year" integer NOT NULL CHECK ("Year" BETWEEN 2000 AND 9999),
 "LastNumber" integer NOT NULL CHECK ("LastNumber">0), PRIMARY KEY("TenantId","Year")
);
DO $$
DECLARE tenant_key_column text;
DECLARE membership_tenant_key text;
DECLARE membership_user_key text;
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='tenants' AND column_name='Id') THEN tenant_key_column := '"Id"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='tenants' AND column_name='id') THEN tenant_key_column := 'id';
  ELSE RAISE EXCEPTION 'Cannot add offers tenant FK: tenants key column not found'; END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='offers'::regclass AND conname='FK_offers_tenants') THEN
    EXECUTE format('ALTER TABLE offers ADD CONSTRAINT "FK_offers_tenants" FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT', tenant_key_column);
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='offer_number_counters'::regclass AND conname='FK_offer_number_counters_tenants') THEN
    EXECUTE format('ALTER TABLE offer_number_counters ADD CONSTRAINT "FK_offer_number_counters_tenants" FOREIGN KEY ("TenantId") REFERENCES tenants(%s) ON DELETE RESTRICT', tenant_key_column);
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='memberships' AND column_name='TenantId') THEN
    membership_tenant_key := '"TenantId"'; membership_user_key := '"UserId"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='memberships' AND column_name='tenant_id') THEN
    membership_tenant_key := 'tenant_id'; membership_user_key := 'user_id';
  ELSE RAISE EXCEPTION 'Cannot add offer actor FKs: membership tenant/user columns not found'; END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='offers'::regclass AND conname='FK_offers_finalized_by_membership') THEN
    EXECUTE format('ALTER TABLE offers ADD CONSTRAINT "FK_offers_finalized_by_membership" FOREIGN KEY ("TenantId","FinalizedByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key,membership_user_key);
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='offer_audit_events'::regclass AND conname='FK_offer_audit_actor_membership') THEN
    EXECUTE format('ALTER TABLE offer_audit_events ADD CONSTRAINT "FK_offer_audit_actor_membership" FOREIGN KEY ("TenantId","ActorUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID', membership_tenant_key,membership_user_key);
  END IF;
END $$;
