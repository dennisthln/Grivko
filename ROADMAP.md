# Implementation roadmap

## Phase 1 — foundation

Repository, Docker, configuration, API error contract, health checks, tenant-aware identity, JWT login, roles/permissions, OpenAPI, Nuxt shell, Flutter shell, and CI checks.

## Phase 2 — core workshop MVP

Employees and schedules; attendance including breaks and overnight shifts; customers and vehicles; order/operation lifecycle; tasks and independent work sessions; appointments; dashboards; SignalR updates; PostgreSQL integration tests.

## Phase 3 — advanced operations

Resource capacity, inventory and suppliers, estimates and invoices, vehicle reception/handover, leave workflows, reporting exports, documents, audit views, and German financial document rules.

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

