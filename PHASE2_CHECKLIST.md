# Phase 2 implementation checklist

The repository currently contains only the Phase 1 identity foundation, a minimal Nuxt dashboard shell, and a Flutter home screen. There are no existing employee, attendance, CRM, workshop, task, calendar, SignalR, or integration-test modules to preserve.

## Current increment

- [x] Inspect existing structure and runtime configuration
- [x] Confirm PostgreSQL/Redis/API/web Docker services and health path
- [ ] Add Phase 2 relational model and migration
- [ ] Add tenant-scoped employee, attendance, CRM, vehicle, order, operation, session, task, and appointment services
- [ ] Add server-side validators, transitions, concurrency, and idempotency
- [ ] Add REST endpoints and SignalR notifications
- [ ] Connect Nuxt tables/detail/workspace views to the API
- [ ] Connect Flutter attendance, orders, tasks, and profile flows to the API
- [ ] Add PostgreSQL integration tests and critical domain tests
- [ ] Verify the end-to-end definition-of-done workflow in Docker

## Dependency order

Identity/tenant context → employee profile → attendance → customers/vehicles → work orders/operations → work sessions → tasks → appointments → dashboards/realtime → integration tests.

