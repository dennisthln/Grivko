# Werkstatt OS

Werkstatt OS is a modular workshop-management platform for automotive and motorcycle repair businesses. The repository is a monorepo containing the ASP.NET Core API, Nuxt 4 administration application, and Flutter employee application.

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
4. Start the web app from `web` with `npm install && npm run dev`.
5. Start the mobile app from `mobile` with `flutter pub get && flutter run`.

See [DEVELOPMENT.md](DEVELOPMENT.md) for migrations, tests, and local tooling.

