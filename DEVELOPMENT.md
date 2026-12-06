# Development

## Prerequisites

.NET 10 SDK, Node.js 22+, Flutter stable, Docker, and PostgreSQL client tools.

## Commands

```bash
docker compose up -d postgres redis
dotnet restore backend/Workshop.sln
dotnet run --project backend/src/Workshop.Api
dotnet test backend/Workshop.sln
cd web && bun install && bun run dev
cd mobile && flutter pub get && flutter test
```

The foundation and incremental SQL migrations are in `database/migrations/` (currently through `0011_vehicle_reception_details.sql`). Future migrations are created with `dotnet ef migrations add <Name> --project backend/src/Workshop.Infrastructure --startup-project backend/src/Workshop.Api` and applied by the deployment pipeline, never implicitly in production startup. Configuration is supplied by environment variables or a secret manager.
