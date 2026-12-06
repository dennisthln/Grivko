CREATE TABLE IF NOT EXISTS notifications (
    "Id" uuid PRIMARY KEY,
    "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE RESTRICT,
    "CreatedAt" timestamptz NOT NULL,
    "UpdatedAt" timestamptz NOT NULL,
    "UserId" uuid NOT NULL REFERENCES users("Id") ON DELETE CASCADE,
    "Type" integer NOT NULL,
    "Title" varchar(200) NOT NULL,
    "Message" varchar(2000) NOT NULL,
    "Link" varchar(500),
    "ReadAt" timestamptz
);
CREATE INDEX IF NOT EXISTS ix_notifications_user_read_created ON notifications ("TenantId", "UserId", "ReadAt", "CreatedAt");
