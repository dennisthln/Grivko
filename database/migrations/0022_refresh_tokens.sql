CREATE TABLE IF NOT EXISTS refresh_tokens (
  "Id" uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  "UserId" uuid NOT NULL REFERENCES users("Id") ON DELETE CASCADE,
  "TenantId" uuid NOT NULL REFERENCES tenants("Id") ON DELETE CASCADE,
  "TokenHash" varchar(128) NOT NULL UNIQUE,
  "ExpiresAt" timestamptz NOT NULL,
  "CreatedAt" timestamptz NOT NULL,
  "RevokedAt" timestamptz
);

CREATE INDEX IF NOT EXISTS "IX_refresh_tokens_UserId_ExpiresAt"
  ON refresh_tokens("UserId", "ExpiresAt");
