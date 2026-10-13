# PostgreSQL schema blueprint

All tables use UUID primary keys, `tenant_id` where tenant-owned, `created_at`, `updated_at`, and a concurrency token where mutable. Foreign keys use `RESTRICT` for financial/history records and `CASCADE` only for owned child records.

## Identity and tenancy

`tenants` 1—N `locations`; `users` N—N `tenants` through `memberships`; `memberships` N—N `roles` through `membership_roles`; `roles` N—N `permissions` through `role_permissions`. `employees` is a profile attached 1—1 to a membership. Roles are tenant-scoped except immutable system permission definitions.

## Operations

`customers` 1—N `customer_contacts` and `vehicles`; `vehicles` N—N `customers` through `vehicle_ownerships`. `work_orders` reference customer, vehicle, location, and status; `work_order_operations` reference an order; `operation_assignments` reference employees; `work_order_parts` reference products. Status history and audit entries are append-only.

`attendance_entries` own `break_entries` and `time_adjustments`; `work_sessions` are intentionally separate and may reference an order, operation, task, or general activity. `appointments` create `resource_bookings` and employee assignments. PostgreSQL exclusion constraints prevent overlapping exclusive bookings; application transactions enforce cross-resource rules.

## Commerce and records

`products`, `suppliers`, `purchase_orders`, `inventory_stocks`, `stock_movements`, and `stock_reservations` form the stock ledger. `estimates`, `invoices`, `invoice_items`, `payments`, and `credit_notes` keep tax, price, and customer-address snapshots. `documents` and `attachments` are tenant-authorized metadata for object storage. `notifications`, `outbox_events`, and `audit_logs` support asynchronous delivery and traceability.

Important indexes include `(tenant_id, normalized_name)`, `(tenant_id, license_plate)`, `(tenant_id, vin)`, `(tenant_id, status)`, `(tenant_id, scheduled_start)`, `(tenant_id, created_at)`, and partial indexes for active sessions, open orders, and unpaid invoices. Sensitive employee and financial fields are permission-gated and should be encrypted at rest through the deployment platform.

