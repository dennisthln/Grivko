# Implementation roadmap

## Phase 1 — foundation

Repository, Docker, configuration, API error contract, health checks, tenant-aware identity, JWT login, roles/permissions, OpenAPI, Nuxt shell, Flutter shell, and CI checks.

## Phase 2 — shared operations core and first industry module

Employees and schedules; attendance including breaks and overnight shifts; customer relationships; generic asset and work records; tasks and independent work sessions; appointments; dashboards; SignalR updates; PostgreSQL integration tests. Keep vehicle data and workshop order/repair lifecycles in an automotive and motorcycle workshop module built on the shared core.

## Phase 3 — advanced operations

Resource capacity, inventory and suppliers, estimates and invoices, leave workflows, reporting exports, documents, audit views, and German financial document rules. Add industry-specific extensions such as vehicle reception/handover as optional modules.

## Phase 4 — commercial extensions

Customer portal, online booking, accounting/e-invoice adapters, reminders, tire storage, fleet management, AI-assisted summaries, tenant billing, and additional locales.

## Concrete task list

1. Add migration runner and seed a development tenant, owner, roles, and permissions.
2. Add refresh-token rotation, password reset, MFA extension points, and session revocation.
3. Implement employee profile and location assignment commands.
4. Implement attendance aggregate with database constraints and offline reconciliation.
5. Implement customer/vehicle aggregates and duplicate detection.
6. Implement work-order state machine and operation assignment.
7. Implement task/work-session aggregate with overlap policy.
8. Add calendar conflict queries and SignalR invalidation events.
9. Add inventory movement ledger and reservation transactions.
10. Add quote/invoice immutable snapshots and numbering sequences.
11. Add integration tests for every critical rule listed in the prompt.
12. Add observability, backups, retention jobs, and deployment automation.

