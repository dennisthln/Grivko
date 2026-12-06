CREATE TABLE IF NOT EXISTS rfid_assignment_sessions (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
  "TimeClockDeviceId" uuid NOT NULL REFERENCES time_clock_devices("Id") ON DELETE RESTRICT,
  "Status" integer NOT NULL DEFAULT 0,
  "ExpiresAt" timestamptz NOT NULL,
  "InitiatedByUserId" uuid NOT NULL REFERENCES users("Id") ON DELETE RESTRICT,
  "CompletedByUserId" uuid REFERENCES users("Id") ON DELETE SET NULL,
  "CompletedAt" timestamptz,
  "CancelledAt" timestamptz,
  "Outcome" varchar(120),
  "CardKeyHash" varchar(128),
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_rfid_assignment_sessions_Tenant_Device_Status" ON rfid_assignment_sessions("TenantId", "TimeClockDeviceId", "Status");
CREATE TABLE IF NOT EXISTS rfid_assignment_scan_receipts (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "RfidAssignmentSessionId" uuid REFERENCES rfid_assignment_sessions("Id") ON DELETE CASCADE,
  "TimeClockDeviceId" uuid NOT NULL REFERENCES time_clock_devices("Id") ON DELETE RESTRICT,
  "ScanId" varchar(160) NOT NULL,
  "CardKeyHash" varchar(128) NOT NULL,
  "Result" varchar(40) NOT NULL,
  "Reason" varchar(120),
  "EmployeeName" varchar(320),
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "TimeClockDeviceId", "ScanId")
);
CREATE INDEX IF NOT EXISTS "IX_rfid_assignment_scan_receipts_Tenant_Session_Created" ON rfid_assignment_scan_receipts("TenantId", "RfidAssignmentSessionId", "CreatedAt");
CREATE TABLE IF NOT EXISTS rfid_assignment_audits (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "SessionId" uuid,
  "TimeClockDeviceId" uuid NOT NULL REFERENCES time_clock_devices("Id") ON DELETE RESTRICT,
  "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
  "ActorUserId" uuid REFERENCES users("Id") ON DELETE SET NULL,
  "Action" varchar(80) NOT NULL,
  "CardKeyHash" varchar(128),
  "Outcome" varchar(120),
  "OccurredAt" timestamptz NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_rfid_assignment_audits_Tenant_Occurred" ON rfid_assignment_audits("TenantId", "OccurredAt");
