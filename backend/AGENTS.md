# Backend/API Engineering Guidelines

Diese Datei gilt für alles unter `backend/`, insbesondere für `backend/src/Workshop.Api/`.

## Architektur

Das Backend ist ein tenant-isolierter modularer Monolith. Neue Funktionalität wird als vertikaler Slice umgesetzt:

```text
Feature/
  Domain/          Aggregate, Value Objects, Domain Events
  Application/     Commands, Queries, Handler, DTOs, Validatoren
  Infrastructure/  EF-Core-Konfiguration, externe Adapter
  Api/              Endpoint-Mapping und HTTP-Verträge
```

HTTP-Endpoints dürfen keine Geschäftslogik enthalten und dürfen EF-Core-Entities nicht direkt als API-Vertrag ausgeben. Sie binden Request-DTOs, senden einen Command oder eine Query und mappen das Ergebnis auf den HTTP-Response.

## Command Pattern mit MediatR

Für Commands und Queries ist ausschließlich die freie Open-Source-Version `MediatR 12.5.0` zu verwenden. Diese Version steht unter der vorherigen Apache-2.0-Lizenz. Ein Upgrade auf MediatR-Versionen mit geänderter Lizenz ist ohne explizite Lizenzprüfung und Freigabe nicht erlaubt.

### Command-Regeln

- Ein Command beschreibt genau eine fachliche Zustandsänderung.
- Ein Command ist unveränderlich und implementiert `IRequest<TResponse>`.
- Der Handler implementiert `IRequestHandler<TCommand, TResponse>`.
- Der Handler ist die einzige Stelle für die fachliche Orchestrierung des Commands.
- Tenant-ID und Benutzer-ID werden niemals aus einem frei übergebenen Request-Feld als Autorisierung übernommen. Der Handler verwendet `ITenantContext` aus dem authentifizierten Kontext.
- Eingehende IDs werden im Handler immer zusätzlich mit `TenantId` geprüft.
- Mutationen verwenden Transaktionen, wenn mehrere Aggregate oder Tabellen gemeinsam geändert werden.
- Wiederholbare Mobile-Commands benötigen einen Idempotency-Key und müssen bei Wiederholung dasselbe fachliche Ergebnis liefern.
- Erfolgs- und Fehlerfälle werden über einen typisierten Result-Vertrag oder definierte Exceptions beschrieben; keine stillen `null`-Ergebnisse.

Beispiel:

```csharp
public sealed record StartWorkSessionCommand(
    Guid? WorkOrderId,
    Guid? OperationId,
    bool Billable,
    string? Description,
    string IdempotencyKey) : IRequest<Result<WorkSessionDto>>;

public sealed class StartWorkSessionHandler(
    WorkshopDbContext db,
    ITenantContext tenant,
    IClock clock) : IRequestHandler<StartWorkSessionCommand, Result<WorkSessionDto>>
{
    public async Task<Result<WorkSessionDto>> Handle(
        StartWorkSessionCommand command,
        CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId
            ?? throw new ForbiddenException("tenant_context_missing");

        var employee = await db.Employees.SingleOrDefaultAsync(
            employee => employee.TenantId == tenantId
                && employee.UserId == tenant.UserId
                && employee.Status == EmploymentStatus.Active,
            cancellationToken);

        if (employee is null)
            return Result<WorkSessionDto>.Forbidden("employee_not_active");

        var activeSession = await db.WorkSessions.AnyAsync(
            session => session.TenantId == tenantId
                && session.EmployeeId == employee.Id
                && (session.Status == WorkSessionStatus.Active
                    || session.Status == WorkSessionStatus.Paused),
            cancellationToken);

        if (activeSession)
            return Result<WorkSessionDto>.Conflict("active_session_exists");

        // Aggregate creation, persistence and outbox event belong here.
        // The endpoint must not duplicate this rule.
        var session = WorkSession.Start(
            tenantId,
            employee.Id,
            command.WorkOrderId,
            command.OperationId,
            clock.UtcNow,
            command.Billable,
            command.Description);

        db.WorkSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        return Result<WorkSessionDto>.Success(WorkSessionDto.From(session));
    }
}
```

### API-Aufbau

```csharp
public static class WorkSessionEndpoints
{
    public static RouteGroupBuilder MapWorkSessionEndpoints(
        this RouteGroupBuilder api)
    {
        api.MapPost("/work-sessions/start", async (
            StartWorkSessionRequest request,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(
                new StartWorkSessionCommand(
                    request.WorkOrderId,
                    request.OperationId,
                    request.Billable,
                    request.Description,
                    request.IdempotencyKey),
                cancellationToken);

            return result.ToHttpResult();
        }).RequireAuthorization("work-sessions.start");

        return api;
    }
}
```

Endpoints bleiben damit dünn: Request-Binding, `ISender.Send`, Response-Mapping.

## Queries

- Queries implementieren ebenfalls `IRequest<TResponse>` und nutzen `IRequestHandler<,>`.
- Queries dürfen keine Zustandsänderungen ausführen.
- Read-Modelle und Projektionen verwenden `AsNoTracking()`.
- Große Listen verwenden Pagination, Filter und Sortierung serverseitig.
- DTO-Projektionen wählen nur tatsächlich benötigte Spalten aus.
- Cross-tenant joins sind verboten, auch wenn die übergebene ID gültig ist.

## Pipeline-Verhalten

Registriere zentrale MediatR-Pipeline-Behaviors in dieser Reihenfolge:

1. Correlation/Structured Logging
2. Request Validation mit FluentValidation
3. Authorization/Permission Check
4. Idempotency für Commands, die von Mobile/Offline synchronisiert werden
5. Transaction Behavior für mutierende Commands
6. Performance-Metriken

Validierung und Berechtigungsprüfung dürfen nicht ausschließlich im Nuxt- oder Flutter-Client stattfinden.

## Tenant-Isolation und Autorisierung

- Jede tenant-owned Entity enthält `TenantId`.
- Jede Query filtert nach dem Tenant aus `ITenantContext`.
- Jede Mutation prüft Tenant, Rolle und Permission im Handler.
- `X-Tenant-Id` oder Request-Body-Werte sind nur UI-Hinweise, niemals die Autoritätsquelle.
- Finanzdaten, Gehaltsdaten und vertrauliche Mitarbeiterdaten benötigen eigene Permissions.
- SignalR-Gruppen werden nach Tenant gebildet; Events enthalten keine Daten, die der Empfänger nicht per Permission lesen darf.

## Persistenz und Zeit

- PostgreSQL ist die Quelle der Wahrheit.
- EF Core-Migrationen sind versioniert und werden nicht automatisch in Production ausgeführt.
- Datenbankzeitpunkte werden in UTC als `DateTimeOffset` gespeichert.
- Anzeige- und Arbeitszeitberechnungen verwenden die Zeitzone des Standorts/Tenants.
- Attendance und Work Sessions sind getrennte Aggregate und Tabellen.
- Finalisierte Historien werden nicht destruktiv überschrieben; Korrekturen erzeugen Audit-Daten.
- Optimistische Concurrency wird für Aufträge, Arbeitszeiten, Termine und Inventar verwendet.

## Fehlerverträge

API-Fehler verwenden RFC-9457 Problem Details mit:

- stabilem `code`;
- verständlicher lokalisierbarer Meldung;
- Correlation-ID;
- Feldfehlern bei Validierungsfehlern.

Keine Stacktraces, SQL-Details oder Secrets an Clients ausgeben.

## Tests

Jeder neue Command benötigt mindestens:

- Handler-Unit-Tests für erfolgreiche und abgelehnte Geschäftsregeln;
- API-Integrationstest mit PostgreSQL;
- Tenant-Isolation-Test;
- Wiederholungs-/Idempotency-Test bei Mobile-Commands;
- Concurrency-Test, wenn derselbe Zustand parallel geändert werden kann.

Kritische Regeln wie Clock-in/Clock-out, Breaks, Overnight-Shifts, Statusübergänge und aktive Work Sessions dürfen nicht nur durch Mock-Tests abgedeckt werden.

## Abhängigkeiten

```xml
<PackageReference Include="MediatR" Version="12.5.0" />
```

Die Paketversion muss mit dieser Anleitung synchron bleiben. Neue Drittanbieter-Abhängigkeiten brauchen eine Begründung, eine Lizenzprüfung und einen Test, der den konkreten Einsatz rechtfertigt.

## Verifikation

Vor jedem Backend-Handoff:

```bash
dotnet restore backend/Workshop.sln
dotnet build backend/Workshop.sln --no-restore
dotnet test backend/Workshop.sln --no-restore
docker compose config
```

Bei API-Änderungen zusätzlich den betroffenen Docker-Service neu bauen und mindestens Health, Authentifizierung sowie den geänderten Command/Query-Endpunkt gegen PostgreSQL prüfen.

