CREATE TABLE IF NOT EXISTS service_sites (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "CustomerId" uuid NOT NULL,
  "Name" varchar(160) NOT NULL,
  "Street" varchar(240),
  "PostalCode" varchar(32),
  "City" varchar(160),
  "AccessNotes" varchar(2000),
  "IsActive" boolean NOT NULL DEFAULT true,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  CONSTRAINT "AK_service_sites_tenant_id" UNIQUE ("TenantId", "Id"),
  CONSTRAINT "AK_service_sites_tenant_customer_id" UNIQUE ("TenantId", "CustomerId", "Id"),
  CONSTRAINT "FK_service_sites_customers_tenant" FOREIGN KEY ("TenantId", "CustomerId") REFERENCES customers("TenantId", "Id") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS "IX_service_sites_tenant_customer_name" ON service_sites("TenantId", "CustomerId", "Name");

CREATE TABLE IF NOT EXISTS service_jobs (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "CustomerId" uuid NOT NULL,
  "ServiceSiteId" uuid NOT NULL,
  "Title" varchar(200) NOT NULL,
  "Description" varchar(4000),
  "Status" integer NOT NULL DEFAULT 0 CHECK ("Status" BETWEEN 0 AND 4),
  "Priority" integer NOT NULL DEFAULT 1 CHECK ("Priority" BETWEEN 0 AND 3),
  "ScheduledStart" timestamptz,
  "ScheduledEnd" timestamptz,
  "EstimatedMinutes" integer NOT NULL DEFAULT 0 CHECK ("EstimatedMinutes" >= 0),
  "CreatedByUserId" uuid NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  CONSTRAINT "AK_service_jobs_tenant_id" UNIQUE ("TenantId", "Id"),
  CONSTRAINT "FK_service_jobs_customers_tenant" FOREIGN KEY ("TenantId", "CustomerId") REFERENCES customers("TenantId", "Id") ON DELETE RESTRICT,
  CONSTRAINT "FK_service_jobs_service_site_customer" FOREIGN KEY ("TenantId", "CustomerId", "ServiceSiteId") REFERENCES service_sites("TenantId", "CustomerId", "Id") ON DELETE RESTRICT,
  CONSTRAINT "CK_service_jobs_schedule" CHECK ("ScheduledEnd" IS NULL OR "ScheduledStart" IS NULL OR "ScheduledEnd" > "ScheduledStart")
);
CREATE INDEX IF NOT EXISTS "IX_service_jobs_tenant_status_start" ON service_jobs("TenantId", "Status", "ScheduledStart");
CREATE INDEX IF NOT EXISTS "IX_service_jobs_tenant_customer_created" ON service_jobs("TenantId", "CustomerId", "CreatedAt" DESC);

CREATE TABLE IF NOT EXISTS service_job_assignments (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "ServiceJobId" uuid NOT NULL,
  "EmployeeId" uuid NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  CONSTRAINT "FK_service_job_assignments_jobs_tenant" FOREIGN KEY ("TenantId", "ServiceJobId") REFERENCES service_jobs("TenantId", "Id") ON DELETE CASCADE,
  CONSTRAINT "FK_service_job_assignments_employees_tenant" FOREIGN KEY ("TenantId", "EmployeeId") REFERENCES employees("TenantId", "Id") ON DELETE RESTRICT,
  CONSTRAINT "AK_service_job_assignments_employee" UNIQUE ("TenantId", "ServiceJobId", "EmployeeId")
);
CREATE INDEX IF NOT EXISTS "IX_service_job_assignments_tenant_employee" ON service_job_assignments("TenantId", "EmployeeId", "ServiceJobId");

CREATE UNIQUE INDEX IF NOT EXISTS "UX_employees_tenant_id" ON employees("TenantId", "Id");
ALTER TABLE tasks ADD COLUMN IF NOT EXISTS "ServiceJobId" uuid NULL;
CREATE INDEX IF NOT EXISTS "IX_tasks_tenant_service_job" ON tasks("TenantId", "ServiceJobId") WHERE "ServiceJobId" IS NOT NULL;
DO $$ BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_tasks_service_jobs_tenant') THEN
    ALTER TABLE tasks ADD CONSTRAINT "FK_tasks_service_jobs_tenant"
      FOREIGN KEY ("TenantId", "ServiceJobId") REFERENCES service_jobs("TenantId", "Id") ON DELETE RESTRICT;
  END IF;
END $$;
