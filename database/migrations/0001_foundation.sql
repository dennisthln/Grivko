-- Foundation migration. Run inside a transaction in deployment tooling.
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS tenants (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  name varchar(200) NOT NULL,
  slug varchar(100) NOT NULL UNIQUE,
  default_locale varchar(16) NOT NULL DEFAULT 'de-DE',
  time_zone varchar(64) NOT NULL DEFAULT 'Europe/Berlin',
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS locations (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), tenant_id uuid NOT NULL REFERENCES tenants(id) ON DELETE RESTRICT,
  name varchar(200) NOT NULL, street varchar(200), postal_code varchar(20), city varchar(120), time_zone varchar(64) NOT NULL DEFAULT 'Europe/Berlin',
  UNIQUE(tenant_id, name)
);
CREATE TABLE IF NOT EXISTS users (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), email varchar(320) NOT NULL UNIQUE, display_name varchar(200) NOT NULL,
  password_hash text NOT NULL, is_active boolean NOT NULL DEFAULT true, created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS memberships (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), tenant_id uuid NOT NULL REFERENCES tenants(id) ON DELETE RESTRICT,
  user_id uuid NOT NULL REFERENCES users(id) ON DELETE RESTRICT, location_id uuid REFERENCES locations(id) ON DELETE SET NULL,
  employee_number varchar(80) NOT NULL, is_active boolean NOT NULL DEFAULT true, UNIQUE(tenant_id, user_id)
);
CREATE TABLE IF NOT EXISTS roles (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), tenant_id uuid NOT NULL REFERENCES tenants(id) ON DELETE RESTRICT,
  name varchar(120) NOT NULL, UNIQUE(tenant_id, name)
);
CREATE TABLE IF NOT EXISTS permissions (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), code varchar(160) NOT NULL UNIQUE, description varchar(300) NOT NULL
);
CREATE TABLE IF NOT EXISTS membership_roles (
  memberships_id uuid NOT NULL REFERENCES memberships(id) ON DELETE CASCADE, roles_id uuid NOT NULL REFERENCES roles(id) ON DELETE CASCADE,
  PRIMARY KEY (memberships_id, roles_id)
);
CREATE TABLE IF NOT EXISTS role_permissions (
  roles_id uuid NOT NULL REFERENCES roles(id) ON DELETE CASCADE, permissions_id uuid NOT NULL REFERENCES permissions(id) ON DELETE CASCADE,
  PRIMARY KEY (roles_id, permissions_id)
);
CREATE INDEX IF NOT EXISTS ix_memberships_tenant_active ON memberships(tenant_id, is_active);
CREATE INDEX IF NOT EXISTS ix_locations_tenant ON locations(tenant_id);

