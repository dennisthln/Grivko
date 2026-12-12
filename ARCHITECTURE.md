# Technical blueprint

## 1. Functional specification

The product is a multi-tenant, industry-neutral operations platform for service businesses. A tenant (company) owns locations, memberships, customers, assets, work, schedules, documents, and financial records. Industry-specific records such as vehicles, workshop repair orders, inspections, and maintenance history are provided by optional vertical modules. Every request resolves a tenant context from the authenticated membership; repositories and database policies must scope reads and writes to that tenant.

Core bounded modules:

| Module | Responsibility | Phase |
| --- | --- | --- |
| Identity & tenancy | users, memberships, locations, roles, permissions, sessions, audit | 1 |
| Workforce | employee profiles, qualifications, schedules, attendance, leave | 2/3 |
| Customer relationships | customers, contacts, communication history | 2 |
| Assets | generic equipment/assets and ownership; optional vehicle specialization | 2+ |
| Work management | jobs, work items, status transitions, approvals and service-specific workflows | 2/3 |
| Work execution | tasks, checklists, work sessions, productivity | 2 |
| Planning | appointments, resources, capacity and conflicts | 2/3 |
| Inventory | products, suppliers, purchase orders, reservations and movements | 3 |
| Billing | estimates, invoices, payments, credit notes and exports | 3 |
| Communication | notifications, templates, outbox and provider adapters | 2/4 |
| Reporting | read models, exports and role-specific dashboards | 2/3 |

Every module exposes application commands/queries, domain rules, persistence mappings, REST endpoints, and integration events. Cross-module writes use transactions and an outbox event; long-running work runs in background jobs.

### Industry modules and terminology

- Keep identity, tenancy, permissions, locations, workforce, customer relationships, scheduling, documents, and billing capabilities reusable across industries.
- Treat industry packs as optional modules that contribute their own data, workflows, permissions, navigation, and terminology. Examples include workshop operations with vehicle/repair records and field-service operations for cleaning or electrical businesses.
- A tenant must be able to activate only the modules it uses. Module visibility in the UI is not authorization: the API must enforce tenant module state and permissions on every protected operation.
- Do not make a generic customer, job, asset, or task depend on a vehicle or workshop-specific field. Use explicit extensions/relationships for specialized data rather than nullable fields that encode one industry's assumptions.
- User-facing labels should use neutral core terms by default. A selected industry module may add contextual labels such as “Fahrzeug”, “Werkstattauftrag” or “Einsatz”, without changing the meaning of shared records.
- New features should state whether they belong to the shared core or a vertical module before implementation. Existing automotive workflows remain supported as one first-class module while the shared model is generalized incrementally.

## 2. Recommended architecture

Use a modular monolith with vertical slices inside one deployable API. ASP.NET Core handles HTTP, SignalR, authentication, validation, OpenAPI, and dependency injection. EF Core/Npgsql is the write model. PostgreSQL is the system of record; Redis is a cache and distributed coordination aid, never the source of truth. An outbox dispatcher publishes SignalR notifications and external messages after commit.

Rules:

- UTC is stored in the database; the tenant location timezone is used for display and workday calculations.
- Money is decimal with currency and tax snapshots on finalized documents.
- Finalized financial documents are immutable; corrections use credit notes or explicit adjustment documents.
- Concurrency tokens protect orders, inventory, schedules, and invoices.
- Files are stored outside PostgreSQL behind a tenant-authorized document service.
- All commands are idempotent where mobile/offline retry can duplicate delivery.

## 3. Backend project structure

```text
backend/
  Dockerfile
  src/
    Workshop.Api/          HTTP endpoints, middleware, SignalR, composition root
    Workshop.Application/ commands, queries, validators, DTOs, authorization
    Workshop.Domain/       aggregates, value objects, domain events, policies
    Workshop.Infrastructure/EF Core, PostgreSQL, Redis, JWT, files, jobs
  tests/
    Workshop.UnitTests/
    Workshop.IntegrationTests/
```

Within each feature, keep `Domain`, `Application`, `Infrastructure`, and `Api` concerns together where that improves discoverability. Do not make controllers repositories.

## 4. Nuxt 4 structure

```text
web/
  app.vue
  nuxt.config.ts
  app/{layouts,pages,components,composables,plugins,middleware}
  stores/{auth,notifications,workshop}.ts
  services/{api,signalr,offline}.ts
  types/
  assets/scss/{tokens,base,components,utilities}.scss
  i18n/{de,en}.json
```

Pinia stores hold client state only; permissions and business rules remain server-side. API composables model loading, empty, error, and retry states. The web shell uses a left rail, dense data views, keyboard-friendly dialogs, and responsive tablet layouts without Tailwind.

## 5. Flutter structure

```text
mobile/lib/
  app/{router.dart,theme.dart,bootstrap.dart}
  core/{api,auth,db,errors,logging,sync}
  features/{home,calendar,orders,tasks,profile,attendance}
    data/{dto,repositories,sources}
    domain/{entities,commands}
    presentation/{providers,screens,widgets}
```

Riverpod owns state and repositories. Dio adds access tokens and idempotency keys. Drift stores an append-only sync queue and read models. GoRouter gates routes by authenticated session; secure storage contains refresh credentials, never database data.

