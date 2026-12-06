CREATE TABLE IF NOT EXISTS time_clock_devices (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "Name" varchar(160) NOT NULL,
  "ApiKeyHash" varchar(128) NOT NULL,
  "LocationId" uuid REFERENCES locations("Id") ON DELETE SET NULL,
  "IsActive" boolean NOT NULL DEFAULT true,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "ApiKeyHash")
);
CREATE TABLE IF NOT EXISTS employee_rfid_cards (
  "Id" uuid PRIMARY KEY,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
  "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
  "CardKeyHash" varchar(128) NOT NULL,
  "Label" varchar(160),
  "IsActive" boolean NOT NULL DEFAULT true,
  "CreatedAt" timestamptz NOT NULL,
  "UpdatedAt" timestamptz NOT NULL,
  UNIQUE("TenantId", "CardKeyHash")
);
CREATE INDEX IF NOT EXISTS "IX_employee_rfid_cards_TenantId_EmployeeId" ON employee_rfid_cards("TenantId", "EmployeeId");
