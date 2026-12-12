# Implementation roadmap

## First — modularization discovery and contracts

Do this before extracting features or changing core database tables:

1. Inventory current screens, API routes, entities, permissions, and background jobs. Mark each as shared core, workshop module, or infrastructure, and record its dependencies.
2. Agree on a small domain glossary for shared concepts: customer, service location/site, asset, job/work item, task, appointment, staff member, time entry, document, and billing record. Map current terms such as vehicle and workshop order to explicit workshop-module concepts.
3. Define a tenant-scoped module catalog and activation contract. Specify module IDs, dependencies, permissions, navigation contributions, and server-side enforcement. Do not equate a single industry selection with module activation; a business may need several modules.
4. Choose one thin end-to-end pilot that works without a vehicle or workshop order. Validate it with a cleaning or electrical service scenario using synthetic data.
5. Only after the pilot validates the shared contract, plan additive schema and API migrations to generalize the most tightly coupled records. Preserve existing workshop behavior during the transition.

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

