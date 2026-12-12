# ADR 0002: Tenant-scoped module catalog and activation

- Status: Proposed; requires review before enforcement implementation
- Date: 2026-12-12
- Depends on: [ADR 0001](0001-industry-neutral-modular-platform.md)

## Context

The platform has a shared permission catalog, but no general module catalog or tenant activation state. The letters feature has a local `LetterSettings.Enabled` flag. That flag cannot define a consistent boundary for navigation, APIs, data retention, module dependencies, or other industries. Adding a second independent switch for letters would make the current inconsistency worse.

## Decision

Use a code-defined catalog of stable module IDs and tenant-scoped activation records. Module activation and user authorization are separate checks: a request is allowed only when its module is active for the tenant and the user has the endpoint's existing permission. A module being active never grants a permission.

`core` is implicit and cannot be disabled. It contains identity, tenant isolation, memberships, and the minimum application shell. Feature modules add capabilities to that core; an industry choice is not itself a module switch and a tenant may activate several industry modules.

Initial catalog proposal:

| ID | Boundary | Depends on |
| --- | --- | --- |
| `customers` | Customer records and contacts | `core` |
| `workforce` | Employee records, attendance, breaks, leave | `core` |
| `operations` | Service sites/jobs, tasks, appointments, work sessions | `core`, `customers`, `workforce` |
| `workshop` | Vehicles, repair orders, intake, repair lifecycle and quality checks | `customers`, `workforce`, `operations` |
| `inventory` | Products, stock, suppliers and movements | `core` |
| `billing` | Offers, invoices, payments and financial exports | `customers` |
| `documents` | Shared customer/business documents | `core` |
| `letters` | Letter drafts and finalized letter PDFs | `customers`, `documents` |

The catalog is application code, not editable tenant data. The initial IDs and dependencies must be reviewed against route ownership before endpoint guards are introduced. A module record stores only tenant ID, module ID, enabled state, who changed it, and timestamps; it does not duplicate permissions or module metadata.

## Activation and authorization contract

- The backend resolves the tenant from authenticated server context.
- Every module-owned read and write endpoint declares its module boundary. The backend checks activation before running module business logic, then checks the existing permission. Disabled modules return the standard `409 module_disabled` response with the module ID and correlation ID.
- Shared endpoints remain available according to permissions and must not be hidden behind an arbitrary industry module.
- Enabling a module validates that all dependencies are enabled and changes the activation rows atomically. Disabling a dependency is rejected while enabled dependents exist; the response identifies the dependents. No cascade-disable behavior is permitted.
- Only a tenant owner/administrator or a dedicated `modules.manage` permission can change activation. Module activation does not change role grants.
- The authenticated bootstrap response exposes active module IDs so navigation can reflect server state. This is presentation only; it is not an authorization check.
- Deactivation retains all module data. It does not delete, anonymize, export, or rewrite records. Data remains available when the module is re-enabled, subject to permissions and retention rules.
- A module can expose read-only migration or export paths only if they are explicitly declared; there is no implicit bypass for disabled modules.

## Compatibility and rollout

- Existing tenants are backfilled to preserve current behavior: enable the existing workshop feature set for all current tenants; enable `letters` only where the current letter settings are enabled. Do not infer activation from a tenant's display name, industry label, or whether it happens to contain data.
- Existing tenant permissions remain unchanged.
- New tenants start with `customers`, `workforce`, and `operations`, which support a vehicle-free service-business workflow. `workshop` and other optional modules are selected during onboarding or by a tenant administrator later.
- During the letters transition, `letters` activation is authoritative for module availability and the legacy sender/settings record remains configuration only. A one-time backfill maps `LetterSettings.Enabled` to the activation row. The UI must stop writing the legacy `Enabled` flag once the new activation endpoint is adopted. Remove the legacy field only in a later compatibility-reviewed migration.
- Add activation tables and APIs before adding endpoint guards. Roll out in stages: schema/backfill, API read/bootstrap, management UI, endpoint enforcement, then navigation filtering. This prevents a deployment from hiding features before their activation rows exist.
- Backfill and endpoint enforcement must be idempotent and tenant scoped. If activation state is missing during rollout, legacy endpoints keep their pre-guard behavior until enforcement is explicitly enabled; after enforcement, missing state fails closed for optional modules.

## Audit and failure handling

Activation changes are audited with tenant, actor, module ID, previous state, new state, and timestamp. Never log secrets or unrelated tenant data. Dependency checks and all activation writes occur in one transaction. If a dependency, permission, or concurrency precondition changes, reject the complete operation without partial activation.

## Consequences

- Every feature route must be classified before module middleware/filters can be safely enforced.
- Existing shared permissions continue to govern access; module activation is an additional tenant-level gate.
- Navigation and APIs can converge on one source of truth while business records survive deactivation.
- An inventory of route-to-module ownership and a tenant backfill review are required before the enforcement migration.
- This ADR defines the contract; it does not itself authorize a production migration or deployment.
