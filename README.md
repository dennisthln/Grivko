# Grivko

Grivko is a modular operations platform for service businesses. It is designed to support teams such as cleaning services, electricians, automotive workshops, and motorcycle workshops through a shared operational core and optional industry modules. The repository is a monorepo containing the ASP.NET Core API, Nuxt 4 administration application, and Flutter employee application.

Industry-specific capabilities such as vehicle records, workshop orders, inspections, and repair history belong to optional vertical modules. The shared core should use neutral concepts for customers, assets, work, scheduling, staff, documents, and billing so that no industry has to adopt another industry's terminology or data model.

## Phase 1 status

The current increment establishes the production-oriented foundation:

- tenant-aware PostgreSQL model for companies, locations, users, memberships, roles, and permissions;
- JWT login and server-side permission checks;
- OpenAPI and health endpoints;
- Docker Compose for PostgreSQL, Redis, and the API;
- Nuxt and Flutter application shells prepared for the shared API contract.

The complete blueprint and implementation order are in [ARCHITECTURE.md](ARCHITECTURE.md) and [ROADMAP.md](ROADMAP.md).

## Quick start

1. Copy `.env.example` to `.env` and replace secrets.
2. Start infrastructure with `docker compose up -d postgres redis`.
3. Run the API from `backend` with `dotnet run --project src/Workshop.Api`.
4. Start the web app from `web` with `bun install && bun run dev`.
5. Start the mobile app from `mobile` with `flutter pub get && flutter run`.

See [DEVELOPMENT.md](DEVELOPMENT.md) for migrations, tests, and local tooling.
