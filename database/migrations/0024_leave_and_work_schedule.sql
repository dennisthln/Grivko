ALTER TABLE employees ADD COLUMN IF NOT EXISTS "WorkScheduleType" integer NOT NULL DEFAULT 1;
ALTER TABLE employees ADD COLUMN IF NOT EXISTS "WorkScheduleHours" numeric(6,2) NOT NULL DEFAULT 40;
ALTER TABLE employees ADD COLUMN IF NOT EXISTS "WorkingDaysMask" integer NOT NULL DEFAULT 31;
CREATE TABLE IF NOT EXISTS leave_requests (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
  "StartDate" date NOT NULL,
  "EndDate" date NOT NULL,
  "Type" integer NOT NULL DEFAULT 0,
  "HoursPerDay" numeric(5,2),
  "Status" integer NOT NULL DEFAULT 0,
  "Note" varchar(2000),
  "RequestedByUserId" uuid NOT NULL REFERENCES users("Id") ON DELETE RESTRICT,
  "ReviewedByUserId" uuid REFERENCES users("Id") ON DELETE RESTRICT,
  "ReviewedAt" timestamptz,
  "ReviewComment" varchar(2000),
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  CONSTRAINT "CK_leave_requests_date_range" CHECK ("EndDate" >= "StartDate")
);
CREATE INDEX IF NOT EXISTS "IX_leave_requests_TenantId_EmployeeId_Dates" ON leave_requests("TenantId", "EmployeeId", "StartDate", "EndDate");
