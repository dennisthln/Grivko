# ADR 0001: Industry-neutral modular platform

- Status: Accepted
- Date: 2026-12-12

## Context

Grivko began with automotive and motorcycle workshop workflows. The product is intended to serve service businesses across industries, including cleaning services and electrical contractors. A workshop-only product model, vocabulary, or data schema would prevent those businesses from using the shared operational capabilities naturally.

## Decision

Build Grivko as a multi-tenant operations platform with a reusable cross-industry core and optional industry modules.

The shared core owns concepts that apply across businesses, including tenants, locations, users, permissions, customers, staff, schedules, tasks, work records, documents, communication, and billing. Industry modules add their own specialized concepts, workflows, fields, permissions, navigation, and terminology.

The automotive and motorcycle workshop module remains a first-class module. Vehicle records, VINs, mileage, repair history, workshop intake, and repair-specific order flows belong there. Other modules can add concepts such as cleaning locations and recurring visits or electrical installations and field-service work.

## Architectural rules

- New functionality must be classified as shared core or a named industry module before implementation.
- Shared records must not require fields from one industry. Extend them through explicit module-owned relationships or extension models.
- Shared UI language defaults to neutral wording. Industry modules may use specialized labels in their own context.
- Module activation is tenant-scoped. The backend enforces module state and permissions; hiding navigation alone is not access control.
- Cross-module integration uses explicit application contracts/events and preserves tenant boundaries.
- Existing workshop workflows are generalized incrementally. This decision does not authorize a disruptive rewrite or schema migration by itself.

## Consequences

- Product copy, onboarding, documentation, and roadmap must describe Grivko as a service-business platform rather than workshop-only software.
- Domain models and APIs will need gradual extraction of generic concepts from existing workshop-specific structures.
- Industry modules need a consistent registration, activation, permission, and navigation model before broad rollout.
- Automotive and motorcycle capabilities remain supported and can continue to receive specialized improvements inside their module.
- Multi-industry UX and tenant isolation require explicit review as modules are introduced.

## Migration approach

1. Use neutral language for the shared product shell and shared workflows.
2. Inventory existing features as core or workshop module without moving data yet.
3. Define generic asset, work, and scheduling contracts where current models are industry-bound.
4. Extract workshop-specific workflows behind module boundaries while preserving API compatibility where practical.
5. Add other industry modules only after the shared contracts support them without workshop-specific assumptions.
