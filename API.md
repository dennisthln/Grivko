# API contract outline

Base URL: `/api/v1`. JSON uses camelCase. Errors use RFC 9457 Problem Details with a stable `code`, correlation ID, and field errors.

## Foundation endpoints

| Method | Route | Purpose |
| --- | --- | --- |
| POST | `/auth/login` | Authenticate and return access token |
| POST | `/auth/refresh` | Rotate refresh token |
| POST | `/auth/logout` | Revoke current session |
| GET | `/me` | Current user, tenant, locations, permissions |
| GET | `/tenants/{tenantId}/locations` | Accessible locations |
| GET | `/health` | Liveness/readiness |

## Planned resource endpoints

`/employees`, `/attendance`, `/attendance/corrections`, `/customers`, `/vehicles`, `/work-orders`, `/work-orders/{id}/operations`, `/work-orders/{id}/status`, `/tasks`, `/work-sessions`, `/appointments`, `/resources`, `/products`, `/suppliers`, `/estimates`, `/invoices`, `/payments`, `/reports`, and `/notifications` support standard list/detail commands with explicit action endpoints for state transitions.

Use `Idempotency-Key` for mobile commands, `If-Match` or an explicit version for optimistic concurrency, cursor pagination for large lists, and `X-Tenant-Id` only as a validated UI hint—not as an authorization mechanism. SignalR hubs expose `/hubs/workshop` and group clients by tenant and location after server-side authorization.

