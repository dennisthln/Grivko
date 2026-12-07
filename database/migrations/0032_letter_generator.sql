-- Letter generator schema, additive and safe to replay. No historical PDF or snapshot is synthesized.
-- Historical status is unknowable from the legacy columns; rows are marked DRAFT + review-required,
-- never inferred from SentAt. Empty 0027 documents remain untouched and are not final PDF artifacts.

ALTER TABLE letters ADD COLUMN IF NOT EXISTS "Status" varchar(16) NOT NULL DEFAULT 'DRAFT';
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "Template" varchar(40);
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "Layout" varchar(24);
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "CustomerId" uuid;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "VehicleId" uuid;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "WorkOrderId" uuid;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "ParentLetterId" uuid;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "RecipientSnapshot" jsonb;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "SenderSnapshot" jsonb;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "BodyDocument" jsonb;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "ContextSnapshot" jsonb;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "FinalizedAt" timestamptz;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "CancelledAt" timestamptz;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "CancellationReason" varchar(1000);
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "CancelledByUserId" uuid;
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "RendererVersion" varchar(80);
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "PdfSha256" varchar(64);
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "LegacyStatus" varchar(24) NOT NULL DEFAULT 'UNKNOWN';
ALTER TABLE letters ADD COLUMN IF NOT EXISTS "LegacyReviewRequired" boolean NOT NULL DEFAULT true;

-- Keep upgrade defaults separate from defaults for rows created after the migration.
ALTER TABLE letters ALTER COLUMN "LegacyStatus" SET DEFAULT 'NONE';
ALTER TABLE letters ALTER COLUMN "LegacyReviewRequired" SET DEFAULT false;

CREATE UNIQUE INDEX IF NOT EXISTS "UX_letters_TenantId_Id_0032" ON letters("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_vehicles_TenantId_Id_0032" ON vehicles("TenantId", "Id");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_documents_TenantId_Id_0032" ON documents("TenantId", "Id");

DO $$ BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_status_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_status_0032 CHECK ("Status" IN ('DRAFT','FINALIZED','CANCELLED')) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_version_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_version_0032 CHECK ("Version">0) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_template_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_template_0032 CHECK ("Template" IS NULL OR "Template" IN ('APPOINTMENT_HANDOVER','QUESTION_APPROVAL','STATUS_PICKUP','GENERAL_MESSAGE')) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_layout_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_layout_0032 CHECK ("Layout" IS NULL OR "Layout" IN ('CLASSIC','COMPACT','SERVICE_REPORT')) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_final_snapshot_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_final_snapshot_0032 CHECK (
      "Status"='DRAFT' OR
      ("FinalizedAt" IS NOT NULL AND "Template" IS NOT NULL AND "Layout" IS NOT NULL AND
       "RecipientSnapshot" IS NOT NULL AND "SenderSnapshot" IS NOT NULL AND "BodyDocument" IS NOT NULL AND
       "ContextSnapshot" IS NOT NULL AND "RendererVersion" IS NOT NULL AND "PdfSha256" ~ '^[0-9a-f]{64}$')
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_letters_cancellation_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT ck_letters_cancellation_0032 CHECK (
      ("Status"='CANCELLED' AND "CancelledAt" IS NOT NULL AND "CancelledByUserId" IS NOT NULL AND length(btrim("CancellationReason")) BETWEEN 5 AND 1000)
      OR ("Status"<>'CANCELLED' AND "CancelledAt" IS NULL AND "CancelledByUserId" IS NULL AND "CancellationReason" IS NULL)
    ) NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_customer_tenant_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT fk_letters_customer_tenant_0032 FOREIGN KEY ("TenantId","CustomerId") REFERENCES customers("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_vehicle_tenant_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT fk_letters_vehicle_tenant_0032 FOREIGN KEY ("TenantId","VehicleId") REFERENCES vehicles("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_work_order_tenant_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT fk_letters_work_order_tenant_0032 FOREIGN KEY ("TenantId","WorkOrderId") REFERENCES work_orders("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_parent_tenant_0032' AND conrelid='letters'::regclass) THEN
    ALTER TABLE letters ADD CONSTRAINT fk_letters_parent_tenant_0032 FOREIGN KEY ("TenantId","ParentLetterId") REFERENCES letters("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_documents_letter_tenant_0032' AND conrelid='documents'::regclass) THEN
    ALTER TABLE documents ADD CONSTRAINT fk_documents_letter_tenant_0032 FOREIGN KEY ("TenantId","LetterId") REFERENCES letters("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_documents_customer_tenant_0032' AND conrelid='documents'::regclass) THEN
    ALTER TABLE documents ADD CONSTRAINT fk_documents_customer_tenant_0032 FOREIGN KEY ("TenantId","CustomerId") REFERENCES customers("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_documents_vehicle_tenant_0032' AND conrelid='documents'::regclass) THEN
    ALTER TABLE documents ADD CONSTRAINT fk_documents_vehicle_tenant_0032 FOREIGN KEY ("TenantId","VehicleId") REFERENCES vehicles("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_documents_work_order_tenant_0032' AND conrelid='documents'::regclass) THEN
    ALTER TABLE documents ADD CONSTRAINT fk_documents_work_order_tenant_0032 FOREIGN KEY ("TenantId","WorkOrderId") REFERENCES work_orders("TenantId","Id") ON DELETE RESTRICT NOT VALID;
  END IF;
END $$;

DO $$
DECLARE membership_tenant_key text;
DECLARE membership_user_key text;
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='memberships' AND column_name='TenantId') THEN
    membership_tenant_key:='"TenantId"'; membership_user_key:='"UserId"';
  ELSIF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='memberships' AND column_name='tenant_id') THEN
    membership_tenant_key:='tenant_id'; membership_user_key:='user_id';
  ELSE
    RAISE EXCEPTION 'Cannot add letter actor FKs: membership tenant/user columns not found';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_created_by_membership_0032' AND conrelid='letters'::regclass) THEN
    EXECUTE format('ALTER TABLE letters ADD CONSTRAINT fk_letters_created_by_membership_0032 FOREIGN KEY ("TenantId","CreatedByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID',membership_tenant_key,membership_user_key);
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letters_cancelled_by_membership_0032' AND conrelid='letters'::regclass) THEN
    EXECUTE format('ALTER TABLE letters ADD CONSTRAINT fk_letters_cancelled_by_membership_0032 FOREIGN KEY ("TenantId","CancelledByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID',membership_tenant_key,membership_user_key);
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_documents_uploaded_by_membership_0032' AND conrelid='documents'::regclass) THEN
    EXECUTE format('ALTER TABLE documents ADD CONSTRAINT fk_documents_uploaded_by_membership_0032 FOREIGN KEY ("TenantId","UploadedByUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID',membership_tenant_key,membership_user_key);
  END IF;
END $$;

CREATE TABLE IF NOT EXISTS letter_audit_events (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "LetterId" uuid NOT NULL,
  "ActorUserId" uuid NOT NULL,
  "EventType" varchar(32) NOT NULL,
  "OccurredAt" timestamptz NOT NULL,
  "Details" jsonb NOT NULL DEFAULT '{}'::jsonb,
  CONSTRAINT fk_letter_audit_letter_tenant_0032 FOREIGN KEY ("TenantId","LetterId") REFERENCES letters("TenantId","Id") ON DELETE RESTRICT,
  CONSTRAINT ck_letter_audit_event_type_0032 CHECK ("EventType" IN ('FINALIZED','CANCELLED'))
);
DO $$
DECLARE membership_tenant_key text;
DECLARE membership_user_key text;
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='memberships' AND column_name='TenantId') THEN
    membership_tenant_key:='"TenantId"'; membership_user_key:='"UserId"';
  ELSE
    membership_tenant_key:='tenant_id'; membership_user_key:='user_id';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_letter_audit_actor_membership_0032' AND conrelid='letter_audit_events'::regclass) THEN
    EXECUTE format('ALTER TABLE letter_audit_events ADD CONSTRAINT fk_letter_audit_actor_membership_0032 FOREIGN KEY ("TenantId","ActorUserId") REFERENCES memberships(%s,%s) ON DELETE RESTRICT NOT VALID',membership_tenant_key,membership_user_key);
  END IF;
END $$;
CREATE INDEX IF NOT EXISTS "IX_letter_audit_events_TenantId_LetterId_OccurredAt_0032" ON letter_audit_events("TenantId","LetterId","OccurredAt");
CREATE OR REPLACE FUNCTION letter_0032_guard_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP='DELETE' THEN
    RAISE EXCEPTION 'letters cannot be deleted' USING ERRCODE='55000';
  END IF;
  IF OLD."LegacyReviewRequired" AND NOT NEW."LegacyReviewRequired" THEN
    IF NEW."Status"='DRAFT' AND NEW."LegacyStatus"='REVIEWED' AND
       (to_jsonb(NEW)-ARRAY['LegacyReviewRequired','LegacyStatus','UpdatedAt','Version']) =
       (to_jsonb(OLD)-ARRAY['LegacyReviewRequired','LegacyStatus','UpdatedAt','Version']) THEN
      RETURN NEW;
    END IF;
    RAISE EXCEPTION 'legacy letter requires an explicit reviewed transition' USING ERRCODE='55000';
  END IF;
  IF OLD."Status" IN ('FINALIZED','CANCELLED') THEN
    IF OLD."Status"='FINALIZED' AND NEW."Status"='CANCELLED' AND
       (to_jsonb(NEW)-ARRAY['Status','CancelledAt','CancellationReason','CancelledByUserId','UpdatedAt','Version']) =
       (to_jsonb(OLD)-ARRAY['Status','CancelledAt','CancellationReason','CancelledByUserId','UpdatedAt','Version']) THEN
      RETURN NEW;
    END IF;
    RAISE EXCEPTION 'finalized letters are immutable' USING ERRCODE='55000';
  END IF;
  IF OLD."LegacyReviewRequired" AND NEW."Status"<>'DRAFT' THEN
    RAISE EXCEPTION 'unreviewed legacy letters cannot be finalized or cancelled' USING ERRCODE='55000';
  END IF;
  IF OLD."Status"<>'DRAFT' AND NEW."Status" NOT IN ('FINALIZED','CANCELLED') THEN
    RAISE EXCEPTION 'invalid letter status transition' USING ERRCODE='55000';
  END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_letters_guard_mutation_0032 ON letters;
CREATE TRIGGER trg_letters_guard_mutation_0032 BEFORE UPDATE OR DELETE ON letters FOR EACH ROW EXECUTE FUNCTION letter_0032_guard_mutation();

CREATE OR REPLACE FUNCTION letter_0032_check_context() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE order_customer uuid;
DECLARE order_vehicle uuid;
BEGIN
  IF NEW."WorkOrderId" IS NOT NULL THEN
    SELECT w."CustomerId",w."VehicleId" INTO order_customer,order_vehicle FROM work_orders w
      WHERE w."TenantId"=NEW."TenantId" AND w."Id"=NEW."WorkOrderId";
    IF NOT FOUND THEN RAISE EXCEPTION 'work order must belong to letter tenant' USING ERRCODE='23503'; END IF;
    IF (NEW."CustomerId" IS NOT NULL AND NEW."CustomerId" IS DISTINCT FROM order_customer) OR
       (NEW."VehicleId" IS NOT NULL AND NEW."VehicleId" IS DISTINCT FROM order_vehicle) THEN
      RAISE EXCEPTION 'letter context does not match work order' USING ERRCODE='23514';
    END IF;
  END IF;
  IF NEW."CustomerId" IS NOT NULL AND NEW."VehicleId" IS NOT NULL AND NOT EXISTS (
    SELECT 1 FROM vehicle_ownerships vo WHERE vo."TenantId"=NEW."TenantId" AND vo."CustomerId"=NEW."CustomerId" AND vo."VehicleId"=NEW."VehicleId"
  ) THEN RAISE EXCEPTION 'letter vehicle is not associated with customer' USING ERRCODE='23514'; END IF;
  RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_letters_context_0032 ON letters;
CREATE TRIGGER trg_letters_context_0032 BEFORE INSERT OR UPDATE OF "CustomerId","VehicleId","WorkOrderId","TenantId" ON letters FOR EACH ROW EXECUTE FUNCTION letter_0032_check_context();

CREATE OR REPLACE FUNCTION letter_0032_guard_document_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE letter_tenant uuid;
DECLARE letter_id uuid;
DECLARE finalized_at timestamptz;
BEGIN
  IF TG_OP='INSERT' THEN
    letter_tenant:=NEW."TenantId"; letter_id:=NEW."LetterId";
  ELSE
    letter_tenant:=OLD."TenantId"; letter_id:=OLD."LetterId";
  END IF;
  IF letter_id IS NOT NULL THEN
    SELECT l."FinalizedAt" INTO finalized_at FROM letters l WHERE l."TenantId"=letter_tenant AND l."Id"=letter_id;
    IF finalized_at IS NOT NULL THEN RAISE EXCEPTION 'documents of finalized letters are immutable' USING ERRCODE='55000'; END IF;
  END IF;
  IF TG_OP='UPDATE' AND NEW."LetterId" IS DISTINCT FROM OLD."LetterId" AND NEW."LetterId" IS NOT NULL THEN
    SELECT l."FinalizedAt" INTO finalized_at FROM letters l WHERE l."TenantId"=NEW."TenantId" AND l."Id"=NEW."LetterId";
    IF finalized_at IS NOT NULL THEN RAISE EXCEPTION 'documents cannot be attached to finalized letters' USING ERRCODE='55000'; END IF;
  END IF;
  IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
END $$;
DROP TRIGGER IF EXISTS trg_letter_documents_immutable_0032 ON documents;
CREATE TRIGGER trg_letter_documents_immutable_0032 BEFORE INSERT OR UPDATE OR DELETE ON documents FOR EACH ROW EXECUTE FUNCTION letter_0032_guard_document_mutation();

CREATE OR REPLACE FUNCTION letter_0032_require_pdf() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW."Status" IN ('FINALIZED','CANCELLED') AND OLD."Status"='DRAFT' THEN
    IF NEW."LegacyReviewRequired" THEN
      RAISE EXCEPTION 'legacy letter must be explicitly reviewed before finalization' USING ERRCODE='23514';
    END IF;
    IF NOT EXISTS (
      SELECT 1 FROM documents d WHERE d."TenantId"=NEW."TenantId" AND d."LetterId"=NEW."Id"
        AND d."ContentType"='application/pdf' AND d."Content" IS NOT NULL AND octet_length(d."Content")>0
        AND d."SizeBytes"=octet_length(d."Content") AND encode(digest(d."Content",'sha256'),'hex')=NEW."PdfSha256"
        AND d."Category"='Brief' AND d."CustomerId" IS NOT DISTINCT FROM NEW."CustomerId"
        AND d."VehicleId" IS NOT DISTINCT FROM NEW."VehicleId" AND d."WorkOrderId" IS NOT DISTINCT FROM NEW."WorkOrderId"
    ) THEN RAISE EXCEPTION 'finalized letter requires its non-empty PDF document in the same transaction' USING ERRCODE='23514'; END IF;
    IF NOT EXISTS (SELECT 1 FROM letter_audit_events a WHERE a."TenantId"=NEW."TenantId" AND a."LetterId"=NEW."Id" AND a."EventType"='FINALIZED') THEN
      RAISE EXCEPTION 'finalized letter requires a finalization audit event in the same transaction' USING ERRCODE='23514';
    END IF;
  END IF;
  IF NEW."Status"='CANCELLED' AND OLD."Status"='FINALIZED' AND NOT EXISTS (
    SELECT 1 FROM letter_audit_events a WHERE a."TenantId"=NEW."TenantId" AND a."LetterId"=NEW."Id" AND a."EventType"='CANCELLED'
  ) THEN RAISE EXCEPTION 'cancellation requires an audit event in the same transaction' USING ERRCODE='23514'; END IF;
  RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_letters_require_pdf_0032 ON letters;
CREATE CONSTRAINT TRIGGER trg_letters_require_pdf_0032 AFTER UPDATE ON letters DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION letter_0032_require_pdf();

CREATE OR REPLACE FUNCTION letter_0032_reject_audit_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'letter audit events are append-only' USING ERRCODE='55000'; END $$;
DROP TRIGGER IF EXISTS trg_letter_audit_append_only_0032 ON letter_audit_events;
CREATE TRIGGER trg_letter_audit_append_only_0032 BEFORE UPDATE OR DELETE ON letter_audit_events FOR EACH ROW EXECUTE FUNCTION letter_0032_reject_audit_mutation();
DROP TRIGGER IF EXISTS trg_letter_audit_no_truncate_0032 ON letter_audit_events;
CREATE TRIGGER trg_letter_audit_no_truncate_0032 BEFORE TRUNCATE ON letter_audit_events FOR EACH STATEMENT EXECUTE FUNCTION letter_0032_reject_audit_mutation();

-- Catalog the two permissions and grant them only to the built-in Owner / Administrator role.
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='permissions' AND column_name='Id') THEN
    INSERT INTO permissions ("Id","Code","Description") VALUES
      (gen_random_uuid(),'letters.read','Read letters, catalog and final PDFs'),
      (gen_random_uuid(),'letters.manage','Create, edit, finalize and cancel letters') ON CONFLICT ("Code") DO NOTHING;
    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='role_permissions' AND column_name='RolesId') THEN
      INSERT INTO role_permissions ("RolesId","PermissionsId")
      SELECT r."Id",p."Id" FROM roles r CROSS JOIN permissions p WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('letters.read','letters.manage')
      ON CONFLICT ("RolesId","PermissionsId") DO NOTHING;
    ELSE
      INSERT INTO role_permissions ("RoleId","PermissionId")
      SELECT r."Id",p."Id" FROM roles r CROSS JOIN permissions p WHERE r."Name"='Owner / Administrator' AND p."Code" IN ('letters.read','letters.manage')
      ON CONFLICT ("RoleId","PermissionId") DO NOTHING;
    END IF;
  ELSE
    INSERT INTO permissions (id,code,description) VALUES
      (gen_random_uuid(),'letters.read','Read letters, catalog and final PDFs'),
      (gen_random_uuid(),'letters.manage','Create, edit, finalize and cancel letters') ON CONFLICT (code) DO NOTHING;
    INSERT INTO role_permissions (roles_id,permissions_id)
    SELECT r.id,p.id FROM roles r CROSS JOIN permissions p WHERE r.name='Owner / Administrator' AND p.code IN ('letters.read','letters.manage')
    ON CONFLICT (roles_id,permissions_id) DO NOTHING;
  END IF;
END $$;
