# Shared domain glossary and first pilot

Status: agreed working vocabulary for implementation; 2026-12-12. Existing workshop APIs and database names remain compatible while the shared model is introduced additively.

## Shared terms

| Term | Meaning | Existing implementation / boundary |
| --- | --- | --- |
| Betrieb | A tenant using Grivko. Owns users, memberships, locations, and its operational data. | `Tenant` |
| Betriebsstandort | A location owned/operated by the business, such as a branch or office. It is not a customer's service address. | `Location` |
| Kunde | A person or organization receiving and paying for services. | `Customer`; contacts remain attached to it. |
| Einsatzort | A customer-owned or customer-designated address where work is performed. A customer may have multiple. | New shared `ServiceSite`; distinct from `Location`. |
| Anlage | A trackable object at or associated with an Einsatzort. | Not introduced in this pilot. Vehicles remain the workshop module's specialized asset until a generic asset contract is designed. |
| Einsatz | A planned or active unit of service work for a customer, usually at an Einsatzort. It owns scheduling, staff assignments, and its tasks. | New shared `ServiceJob`; separate from workshop `WorkOrder`. |
| Aufgabe | A bounded action within an Einsatz or, in existing workflows, independent work. | Existing `WorkTask`; gains an optional `ServiceJobId`. |
| Termin | A time interval on the business calendar. It can be linked to an Einsatz, customer, staff member, or business location. | Existing `Appointment`; the pilot stores its schedule on `ServiceJob` and does not change calendar behavior yet. |
| Mitarbeiter | A team member employed by or assigned to a Betrieb. | Existing `Employee`. |
| Anwesenheitszeit | Employment time recorded as clock-in, breaks, and clock-out. | Existing attendance records; distinct from task/work effort. |
| Arbeitszeitbuchung | Time spent on an Einsatz or Aufgabe. | Existing `WorkSession`; the pilot links effort through `TaskId` to a task with `ServiceJobId`. |
| Branchenmodul | A set of specialized records and workflows enabled for a business, such as vehicle reception and repair lifecycle. | No general module registry exists yet. The pilot does not alter module activation. |

## Pilot relationship model

```text
Betrieb
  ├── Kunde
  │    └── Einsatzort (one customer, many sites)
  │          └── Einsatz (one customer + one of that customer's sites)
  │                ├── Einsatzzuweisung → Mitarbeiter (many-to-many)
  │                └── Aufgabe (many)
  │                      └── Arbeitszeitbuchung / WorkSession (many)
  └── Mitarbeiter
```

Every relationship is tenant-scoped. The API must reject a site that belongs to a different customer and any employee, customer, site, job, or task from another tenant. The business's `Location` must never be treated as an `Einsatzort`.

## First implementation boundary

- Add `ServiceSite` and `ServiceJob` with tenant-scoped keys and constraints.
- Preserve existing `WorkOrder` and its required vehicle relationship unchanged.
- Allow employee assignment to an Einsatz.
- Link existing `WorkTask` and task-based `WorkSession` time to an Einsatz without requiring `VehicleId` or `WorkOrderId`.
- Keep the initial workflow to customer, Einsatzort, Einsatz, staff, and tasks/time. Quotes, invoices, assets, recurring visits, module installation, and generic calendar records are later slices.

This is a pilot boundary, not a claim that `ServiceJob` is the final universal job model. After validating the cleaning/electrical scenario, evaluate whether workshop orders should map to this contract through a compatibility adapter or an additive relationship. Do not remove or rewrite `WorkOrder` data as part of this pilot.
