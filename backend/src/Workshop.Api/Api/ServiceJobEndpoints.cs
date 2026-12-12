using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.WorkExecution;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public static class ServiceJobEndpoints
{
    public static void MapServiceJobEndpoints(this WebApplication app)
    {
        var sites = app.MapGroup("/api/v1/service-sites").RequireAuthorization().WithTags("Service Sites");
        sites.MapGet("", async (ITenantContext tenant, WorkshopDbContext db, Guid? customerId, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.read", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var query = db.ServiceSites.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive);
            if (customerId is Guid id) query = query.Where(x => x.CustomerId == id);
            return Results.Ok(await query.OrderBy(x => x.Name).Select(x => new ServiceSiteDto(x.Id, x.CustomerId, x.Name, x.Street, x.PostalCode, x.City, x.AccessNotes, x.IsActive)).ToListAsync(ct));
        });
        sites.MapPost("", async (CreateServiceSiteRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!ValidSite(request)) return Error(400, "invalid_service_site");
            if (!await db.Customers.AnyAsync(x => x.Id == request.CustomerId && x.TenantId == tenantId && !x.IsArchived, ct)) return Error(404, "customer_not_found");
            var site = new ServiceSite { TenantId = tenantId, CustomerId = request.CustomerId, Name = request.Name.Trim(), Street = Clean(request.Street), PostalCode = Clean(request.PostalCode), City = Clean(request.City), AccessNotes = Clean(request.AccessNotes) };
            db.ServiceSites.Add(site);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/service-sites/{site.Id}", ServiceSiteDto.From(site));
        });

        var jobs = app.MapGroup("/api/v1/service-jobs").RequireAuthorization().WithTags("Service Jobs");
        jobs.MapGet("/staff", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.read", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            return Results.Ok(await db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId && x.Status == EmploymentStatus.Active).OrderBy(x => x.LastName).ThenBy(x => x.FirstName).Select(x => new ServiceJobEmployeeDto(x.Id, (x.FirstName + " " + x.LastName).Trim())).ToListAsync(ct));
        });
        jobs.MapGet("", async (ITenantContext tenant, WorkshopDbContext db, ServiceJobStatus? status, Guid? customerId, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.read", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var query = JobQuery(db, tenantId);
            if (status is not null) query = query.Where(x => x.Status == status);
            if (customerId is Guid id) query = query.Where(x => x.CustomerId == id);
            var results = await query.OrderByDescending(x => x.ScheduledStart).ThenByDescending(x => x.CreatedAt).Take(200).ToListAsync(ct);
            return Results.Ok(results.Select(ServiceJobDto.From));
        });
        jobs.MapPost("", async (CreateServiceJobRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized();
            if (!ValidJob(request)) return Error(400, "invalid_service_job");
            if (!await db.ServiceSites.AnyAsync(x => x.Id == request.ServiceSiteId && x.CustomerId == request.CustomerId && x.TenantId == tenantId && x.IsActive, ct)) return Error(404, "service_site_not_found");
            if (!await db.Customers.AnyAsync(x => x.Id == request.CustomerId && x.TenantId == tenantId && !x.IsArchived, ct)) return Error(404, "customer_not_found");
            var employeeIds = (request.EmployeeIds ?? []).Distinct().ToArray();
            if (employeeIds.Length > 100) return Error(400, "too_many_service_job_assignments");
            List<Guid> employees = employeeIds.Length == 0 ? [] : await db.Employees.Where(x => x.TenantId == tenantId && employeeIds.Contains(x.Id) && x.Status == EmploymentStatus.Active).Select(x => x.Id).ToListAsync(ct);
            if (employees.Count != employeeIds.Length) return Error(404, "employee_not_found");
            var job = new ServiceJob { TenantId = tenantId, CustomerId = request.CustomerId, ServiceSiteId = request.ServiceSiteId, Title = request.Title.Trim(), Description = Clean(request.Description), Priority = request.Priority, ScheduledStart = request.ScheduledStart, ScheduledEnd = request.ScheduledEnd, EstimatedMinutes = request.EstimatedMinutes, CreatedByUserId = userId, Status = request.ScheduledStart is null ? ServiceJobStatus.Draft : ServiceJobStatus.Planned };
            db.ServiceJobs.Add(job);
            foreach (var employeeId in employeeIds) db.ServiceJobAssignments.Add(new ServiceJobAssignment { TenantId = tenantId, ServiceJobId = job.Id, EmployeeId = employeeId });
            await db.SaveChangesAsync(ct);
            var saved = await JobQuery(db, tenantId).SingleAsync(x => x.Id == job.Id, ct);
            return Results.Created($"/api/v1/service-jobs/{job.Id}", ServiceJobDto.From(saved));
        });
        jobs.MapGet("/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.read", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var job = await JobQuery(db, tenantId).SingleOrDefaultAsync(x => x.Id == id, ct);
            return job is null ? Error(404, "service_job_not_found") : Results.Ok(ServiceJobDto.From(job));
        });
        jobs.MapPatch("/{id:guid}/status", async (Guid id, UpdateServiceJobStatusRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!Enum.IsDefined(request.Status)) return Error(400, "invalid_service_job_status");
            var job = await db.ServiceJobs.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (job is null) return Error(404, "service_job_not_found");
            if (!CanTransition(job.Status, request.Status)) return Results.Conflict(new { code = "invalid_service_job_transition", currentStatus = job.Status, requestedStatus = request.Status });
            job.Status = request.Status;
            job.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            var updated = await JobQuery(db, tenantId).SingleAsync(x => x.Id == id, ct);
            return Results.Ok(ServiceJobDto.From(updated));
        });
        jobs.MapPost("/{id:guid}/assignments", async (Guid id, ServiceJobAssignmentRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!await db.ServiceJobs.AnyAsync(x => x.Id == id && x.TenantId == tenantId && x.Status != ServiceJobStatus.Completed && x.Status != ServiceJobStatus.Cancelled, ct)) return Error(404, "service_job_not_found");
            if (!await db.Employees.AnyAsync(x => x.Id == request.EmployeeId && x.TenantId == tenantId && x.Status == EmploymentStatus.Active, ct)) return Error(404, "employee_not_found");
            if (!await db.ServiceJobAssignments.AnyAsync(x => x.TenantId == tenantId && x.ServiceJobId == id && x.EmployeeId == request.EmployeeId, ct))
            {
                db.ServiceJobAssignments.Add(new ServiceJobAssignment { TenantId = tenantId, ServiceJobId = id, EmployeeId = request.EmployeeId });
                await db.SaveChangesAsync(ct);
            }
            var updated = await JobQuery(db, tenantId).SingleAsync(x => x.Id == id, ct);
            return Results.Ok(ServiceJobDto.From(updated));
        });
        jobs.MapDelete("/{id:guid}/assignments/{employeeId:guid}", async (Guid id, Guid employeeId, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var assignment = await db.ServiceJobAssignments.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ServiceJobId == id && x.EmployeeId == employeeId, ct);
            if (assignment is null) return Error(404, "service_job_assignment_not_found");
            if (await db.WorkSessions.AnyAsync(x => x.TenantId == tenantId && x.EmployeeId == employeeId && x.TaskId != null && db.Tasks.Any(task => task.Id == x.TaskId && task.ServiceJobId == id), ct)) return Results.Conflict(new { code = "service_job_assignment_has_time_history" });
            db.ServiceJobAssignments.Remove(assignment);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        jobs.MapPost("/{id:guid}/tasks", async (Guid id, CreateServiceJobTaskRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) =>
        {
            if (!await Allowed(db, tenant, "service-jobs.manage", ct)) return Results.Forbid();
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200 || (request.Description?.Length ?? 0) > 4000 || request.EstimatedMinutes is < 0 or > 100000 || !Enum.IsDefined(request.Priority)) return Error(400, "invalid_service_job_task");
            var job = await db.ServiceJobs.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && x.Status != ServiceJobStatus.Completed && x.Status != ServiceJobStatus.Cancelled, ct);
            if (job is null) return Error(404, "service_job_not_found");
            var result = await sender.Send(new CreateTaskCommand(request.Title, request.Description, request.Priority, request.DueAt, request.EstimatedMinutes, request.EmployeeId, job.CustomerId, null, null, job.Id), ct);
            return result.StatusCode switch { 201 => Results.Created($"/api/v1/tasks/{result.Value!.Id}", result.Value), 403 => Results.Forbid(), 404 => Error(404, result.Code ?? "resource_not_found"), 409 => Error(409, result.Code ?? "service_job_closed"), _ => Error(400, result.Code ?? "invalid_service_job_task") };
        });
    }

    private static IQueryable<ServiceJob> JobQuery(WorkshopDbContext db, Guid tenantId) => db.ServiceJobs.AsNoTracking()
        .Where(x => x.TenantId == tenantId)
        .Include(x => x.Customer)
        .Include(x => x.ServiceSite)
        .Include(x => x.Assignments).ThenInclude(x => x.Employee)
        .Include(x => x.Tasks).ThenInclude(x => x.Assignments).ThenInclude(x => x.Employee);

    private static Task<bool> Allowed(WorkshopDbContext db, ITenantContext tenant, string permission, CancellationToken ct) =>
        tenant.TenantId is Guid tenantId && tenant.UserId is Guid userId
            ? db.Memberships.AnyAsync(x => x.TenantId == tenantId && x.UserId == userId && x.IsActive && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(p => p.Code == permission)), ct)
            : Task.FromResult(false);

    private static bool ValidSite(CreateServiceSiteRequest request) => request.CustomerId != Guid.Empty && !string.IsNullOrWhiteSpace(request.Name) && request.Name.Trim().Length <= 160 && Length(request.Street, 240) && Length(request.PostalCode, 32) && Length(request.City, 160) && Length(request.AccessNotes, 2000);
    private static bool ValidJob(CreateServiceJobRequest request) => request.CustomerId != Guid.Empty && request.ServiceSiteId != Guid.Empty && !string.IsNullOrWhiteSpace(request.Title) && request.Title.Trim().Length <= 200 && Length(request.Description, 4000) && Enum.IsDefined(request.Priority) && (request.ScheduledStart is null || request.ScheduledEnd is null || request.ScheduledEnd > request.ScheduledStart) && request.EstimatedMinutes is >= 0 and <= 100000;
    private static bool Length(string? value, int max) => value is null || value.Length <= max;
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool CanTransition(ServiceJobStatus current, ServiceJobStatus next) => current == next || ((current, next) switch
    {
        (ServiceJobStatus.Draft, ServiceJobStatus.Planned or ServiceJobStatus.Cancelled) => true,
        (ServiceJobStatus.Planned, ServiceJobStatus.InProgress or ServiceJobStatus.Cancelled) => true,
        (ServiceJobStatus.InProgress, ServiceJobStatus.Completed or ServiceJobStatus.Cancelled) => true,
        _ => false
    });
    private static IResult Error(int status, string code) => Results.Json(new { code }, statusCode: status);
}

public sealed record CreateServiceSiteRequest(Guid CustomerId, string Name, string? Street, string? PostalCode, string? City, string? AccessNotes);
public sealed record ServiceSiteDto(Guid Id, Guid CustomerId, string Name, string? Street, string? PostalCode, string? City, string? AccessNotes, bool IsActive)
{
    public static ServiceSiteDto From(ServiceSite site) => new(site.Id, site.CustomerId, site.Name, site.Street, site.PostalCode, site.City, site.AccessNotes, site.IsActive);
}
public sealed record CreateServiceJobRequest(Guid CustomerId, Guid ServiceSiteId, string Title, string? Description, WorkPriority Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? ScheduledEnd, int EstimatedMinutes, Guid[]? EmployeeIds);
public sealed record UpdateServiceJobStatusRequest(ServiceJobStatus Status);
public sealed record ServiceJobAssignmentRequest(Guid EmployeeId);
public sealed record CreateServiceJobTaskRequest(string Title, string? Description, WorkPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes, Guid? EmployeeId);
public sealed record ServiceJobEmployeeDto(Guid Id, string Name);
public sealed record ServiceJobTaskDto(Guid Id, string Title, string? Description, Workshop.Api.Domain.TaskStatus Status, WorkPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes, IReadOnlyList<ServiceJobEmployeeDto> Assignees);
public sealed record ServiceJobDto(Guid Id, Guid CustomerId, string CustomerName, Guid ServiceSiteId, string ServiceSiteName, string? Street, string? PostalCode, string? City, string? AccessNotes, string Title, string? Description, ServiceJobStatus Status, WorkPriority Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? ScheduledEnd, int EstimatedMinutes, IReadOnlyList<ServiceJobEmployeeDto> Assignees, IReadOnlyList<ServiceJobTaskDto> Tasks)
{
    public static ServiceJobDto From(ServiceJob job) => new(job.Id, job.CustomerId, job.Customer is null ? "" : string.IsNullOrWhiteSpace(job.Customer.CompanyName) ? $"{job.Customer.FirstName} {job.Customer.LastName}".Trim() : job.Customer.CompanyName, job.ServiceSiteId, job.ServiceSite?.Name ?? "", job.ServiceSite?.Street, job.ServiceSite?.PostalCode, job.ServiceSite?.City, job.ServiceSite?.AccessNotes, job.Title, job.Description, job.Status, job.Priority, job.ScheduledStart, job.ScheduledEnd, job.EstimatedMinutes, job.Assignments.Select(x => new ServiceJobEmployeeDto(x.EmployeeId, $"{x.Employee?.FirstName} {x.Employee?.LastName}".Trim())).ToArray(), job.Tasks.OrderBy(x => x.CreatedAt).Select(x => new ServiceJobTaskDto(x.Id, x.Title, x.Description, x.Status, x.Priority, x.DueAt, x.EstimatedMinutes, x.Assignments.Select(a => new ServiceJobEmployeeDto(a.EmployeeId, $"{a.Employee?.FirstName} {a.Employee?.LastName}".Trim())).ToArray())).ToArray());
}
