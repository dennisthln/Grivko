# Implementation roadmap

## First — modularization discovery and contracts (inventory completed)

Do this before extracting features or changing core database tables:

1. **Done:** Inventory current screens, API routes, entities, permissions, and infrastructure. See [MODULE_INVENTORY.md](docs/MODULE_INVENTORY.md) for classifications, dependency map, and blockers.
2. **Done:** Agree on shared terms and pilot relationships. See [DOMAIN_GLOSSARY.md](docs/DOMAIN_GLOSSARY.md). The first implementation adds customer service sites and vehicle-free service jobs while preserving workshop orders.
3. **Design drafted; implementation pending:** Proposed tenant-scoped module catalog and activation rules are in [ADR 0002](docs/adr/0002-tenant-module-activation-contract.md). It covers stable IDs, dependencies, permission separation, legacy letters compatibility, staged backfill, and server enforcement. Review route ownership and compatibility before implementation; do not treat the proposal as a production migration plan.
4. **Implemented; validation pending:** The first vehicle-free pilot is available as `Einsätze`: customer service sites, scheduled service jobs, employee assignments, tasks, and task-based work sessions. It uses additive tables and an optional task link; existing workshop orders and vehicle requirements remain intact. Validate the full flow with synthetic cleaning or electrical service data before treating the shared contract as proven.
5. After pilot validation, review which existing records should adopt or reference the shared contract. The first additive schema/API slice is already present in migration `0036_service_jobs.sql`; further generalization remains a separate, compatibility-preserving design step.

The pilot code has not yet been build- or test-validated. Do not deploy or apply its migration to production until the normal review, validation, and release process is complete.

The first technical discovery target is the current `WorkOrder`/`Vehicle` relationship: workshop orders currently require a vehicle, which is the main blocker to modeling service work for other industries. Do not remove that requirement from existing workshop flows until a generalized work model and compatibility path are designed.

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

