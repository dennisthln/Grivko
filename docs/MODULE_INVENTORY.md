# Current module and dependency inventory

Status: repository inspection, 2026-12-12. This records the current implementation, not the target architecture. “Shared candidate” means the capability appears reusable but is not yet isolated from workshop assumptions.

## Inventory by boundary

| Area | Current functionality | Classification | Current coupling / notes |
| --- | --- | --- | --- |
| Identity and tenancy | Tenant, users, memberships, locations, roles, permissions, refresh tokens, JWT context | Platform infrastructure / shared core | Every business record is tenant-scoped. `WorkshopBranding` is still named after the original vertical. |
| Customer relationships | Customers, contacts, addresses, archive state, customer service sites | Shared core | Customers are referenced by vehicles, appointments, work orders, letters, offers, invoices, tasks, and service jobs. `ServiceSite` represents a customer service address and is distinct from the tenant's `Location`. |
| Workforce | Employee profile, schedule, attendance, breaks, leave, correction/audit history | Shared core candidate | Employee assignments are linked to work orders, tasks, appointments, and work sessions. RFID and offline time-clock support are optional hardware capabilities. |
| Tasks and execution | Tasks, assignments, work sessions, status and elapsed time; service jobs and job assignments | Shared core | `WorkTask` has optional vehicle/order context and optional `ServiceJobId`; `WorkSession` can point at an order, operation, or task. Task priority now uses shared `WorkPriority`; workshop orders retain `WorkOrderPriority`. |
| Scheduling and resources | Appointments, resource bookings and conflict handling | Shared core candidate | Appointment has optional vehicle/order links. `WorkshopResourceType` includes bays, lifts, diagnostics, and tools; this needs a generic resource type before reuse. |
| Vehicles | Vehicle identity, VIN, registration, mileage, service/repair history, ownership | Workshop module | `Vehicle` is a distinct domain entity and is referenced by work orders, appointments, tasks, letters, documents, and AI intake. It should become a specialization of a generic asset only after the target asset model is agreed. |
| Workshop work management | Work orders, operations, repair statuses, reception, checklists, approvals, activity history, quality control | Workshop module | `WorkOrder.VehicleId` is required. Work-order states include vehicle arrival, diagnosis, parts, repair, quality control, and pickup. Many API routes and child records are keyed directly to `WorkOrderId`. |
| Inventory and suppliers | Suppliers, products, stock by location, receipts, adjustments, movements | Shared capability candidate | Stock and suppliers are potentially reusable; `PartReservation`, work-order consumption, line-item categories, and UI wording are workshop-oriented. |
| Offers and billing | Offers, invoices, taxes, payments, settlements, immutable artifacts, exports | Shared capability candidate | Customer is required; work order is optional but directly referenced. Item types and workflows include labor, parts, and external services. Tax/financial rules may be locale-specific, not industry-specific. |
| Documents and letters | Tenant documents, letter templates, preview/finalized PDFs, audit history | Shared capability candidate | Letter and document context has optional customer, vehicle, and work-order references. Letter module currently has its own `Enabled` flag; no general tenant module catalog/activation model was found. |
| Notifications and reporting | Notifications, overview and attendance exports | Shared capability candidate | Notification types include work orders and attendance. Some reports are specifically time/attendance or workshop-oriented. |
| Vehicle AI and registration | Vehicle registration OCR and vehicle intake assistant | Workshop module / external integration | Inputs and outputs are vehicle-specific; provider configuration and service availability belong to infrastructure. |
| API, persistence and delivery | ASP.NET Core API, EF Core/PostgreSQL, migrations, Redis, SignalR, file storage, Docker, deployment and health checks | Platform infrastructure | Several feature handlers issue EF queries directly from `CoreEndpoints`; endpoints for unrelated domains are mixed in this large file. Domain entities are grouped in `CoreEntities.cs` rather than by bounded module. Migration `0036_service_jobs.sql` adds the vehicle-free service-job pilot. |
| Clients | Nuxt pages for staff, customers, vehicles, work orders, time, inventory, billing, documents, letters and settings; Flutter employee app | Presentation layer | Navigation and pages include both generic candidates and workshop-only features. The app shell currently contains workshop wording and branding. |

## Dependency map

```text
Tenant / Membership / Permissions
  └── all tenant-scoped modules

Customer
  ├── VehicleOwnership → Vehicle [workshop]
  ├── WorkOrder → Vehicle [workshop; vehicle currently required]
  ├── Appointment / WorkTask / Letter [optional context]
  └── Offer / Invoice [billing]

Employee
  ├── WorkOrderAssignment / OperationAssignment [workshop]
  ├── TaskAssignment / Appointment / WorkSession [shared candidates]
  └── Attendance / Leave / TimeClock [workforce]

WorkOrder [workshop]
  ├── Operations / line items / approvals / reception / checklists
  ├── task, appointment, work session and resource-booking links
  ├── parts reservations and inventory consumption
  └── offer, invoice, letter, document and notification context
```

## Main blockers to a second industry

1. `WorkOrder` still requires both `CustomerId` and `VehicleId`; existing workshop records cannot represent generic field work without a separate service job.
2. There is no generic asset model. `ServiceSite` now covers customer service addresses, while `Location` remains the tenant's own branch.
3. Generic candidates (`WorkTask`, `Appointment`, `WorkSession`, `ResourceBooking`, billing and letters) carry optional direct references to `VehicleId` or `WorkOrderId`, so the workshop module is not isolated.
4. Shared types reuse workshop vocabulary/semantics: `WorkOrderPriority`, workshop resource types, repair-specific work-order states, notification labels, and “workshop” UI copy.
5. There is no general module catalog, tenant-to-module activation model, dependency declaration, or centralized module authorization. `LetterSettings.Enabled` remains a feature-specific switch, not a platform module system.
6. API and domain code are not yet organized around these boundaries: core, workforce, customer, vehicle, workshop, inventory, and scheduling routes coexist in `CoreEndpoints`; several handlers query persistence directly.

## Current pilot boundary

The vehicle-free `ServiceJob` pilot now covers customer, service site, assigned employees, tasks, and task-based work sessions. It does not yet include quotes/invoices, generic assets, recurring visits, module installation, or generic calendar records. The API checks tenant scope and `service-jobs.read` / `service-jobs.manage`; it does not yet check a centrally registered module activation state.

## Recommended next design slice

Define the module catalog and tenant activation contract before enforcing activation in endpoints. Keep stable module IDs and dependencies in code, tenant activation state in the database, and authorization as the conjunction of active module plus existing permission. Backfill existing tenants compatibly and bridge the current letters-specific switch; see [ADR 0002](adr/0002-tenant-module-activation-contract.md). Then validate the vehicle-free pilot end to end with synthetic cleaning/electrical data and use the findings to plan additive workshop compatibility.

Do not treat this inventory as approval to rename tables, remove `VehicleId`, or migrate production data. Those changes require separate designs, compatibility planning, and migration review.
