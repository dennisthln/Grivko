using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;
using DomainTaskStatus = Workshop.Api.Domain.TaskStatus;

namespace Workshop.Api.Application.WorkExecution;

public sealed record StartWorkSessionCommand(Guid? WorkOrderId, Guid? OperationId, Guid? TaskId, bool Billable, string? Description) : IRequest<CommandResult<WorkSessionResponse>>;
public sealed record PauseWorkSessionCommand(Guid SessionId) : IRequest<CommandResult<WorkSessionResponse>>;
public sealed record ResumeWorkSessionCommand(Guid SessionId) : IRequest<CommandResult<WorkSessionResponse>>;
public sealed record StopWorkSessionCommand(Guid SessionId) : IRequest<CommandResult<WorkSessionResponse>>;

public sealed class StartWorkSessionHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<StartWorkSessionCommand, CommandResult<WorkSessionResponse>>
{
    public async Task<CommandResult<WorkSessionResponse>> Handle(StartWorkSessionCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<WorkSessionResponse>.BadRequest("tenant_context_missing");
        var employee = await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct);
        if (employee is null) return new(403, default, "employee_not_active");
        if (await db.WorkSessions.AnyAsync(x => x.TenantId == tenantId && x.EmployeeId == employee.Id && (x.Status == WorkSessionStatus.Active || x.Status == WorkSessionStatus.Paused), ct)) return CommandResult<WorkSessionResponse>.Conflict("active_session_exists");
        if (command.WorkOrderId is Guid workOrderId && !await db.WorkOrders.AnyAsync(x => x.Id == workOrderId && x.TenantId == tenantId, ct)) return CommandResult<WorkSessionResponse>.NotFound("work_order_not_found");
        if (command.OperationId is Guid operationId)
        {
            var operation = await db.WorkOrderOperations.SingleOrDefaultAsync(x => x.Id == operationId && x.TenantId == tenantId, ct);
            if (operation is null) return CommandResult<WorkSessionResponse>.NotFound("operation_not_found");
            if (command.WorkOrderId is not Guid operationOrderId || operation.WorkOrderId != operationOrderId) return CommandResult<WorkSessionResponse>.BadRequest("operation_work_order_mismatch");
            if (!await db.OperationAssignments.AnyAsync(x => x.OperationId == operationId && x.EmployeeId == employee.Id && x.TenantId == tenantId, ct)) return new(403, default, "operation_not_assigned");
        }
        if (command.TaskId is Guid taskId)
        {
            var task = await db.Tasks.SingleOrDefaultAsync(x => x.Id == taskId && x.TenantId == tenantId, ct);
            if (task is null) return CommandResult<WorkSessionResponse>.NotFound("task_not_found");
            if (task.ServiceJobId is Guid serviceJobId)
            {
                if (!await db.ServiceJobs.AnyAsync(x => x.Id == serviceJobId && x.TenantId == tenantId && x.Status != ServiceJobStatus.Completed && x.Status != ServiceJobStatus.Cancelled, ct)) return CommandResult<WorkSessionResponse>.Conflict("service_job_closed");
                if (!await db.TaskAssignments.AnyAsync(x => x.TenantId == tenantId && x.TaskId == taskId && x.EmployeeId == employee.Id, ct) && !await db.ServiceJobAssignments.AnyAsync(x => x.TenantId == tenantId && x.ServiceJobId == serviceJobId && x.EmployeeId == employee.Id, ct)) return new(403, default, "task_not_assigned");
            }
        }
        var now = DateTimeOffset.UtcNow;
        var session = new WorkSession { TenantId = tenantId, EmployeeId = employee.Id, WorkOrderId = command.WorkOrderId, OperationId = command.OperationId, TaskId = command.TaskId, StartedAt = now, Billable = command.Billable, Description = command.Description?.Trim() };
        db.WorkSessions.Add(session); await db.SaveChangesAsync(ct);
        return CommandResult<WorkSessionResponse>.Success(WorkSessionResponse.From(session, now), 201);
    }
}

public sealed class PauseWorkSessionHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<PauseWorkSessionCommand, CommandResult<WorkSessionResponse>>
{
    public Task<CommandResult<WorkSessionResponse>> Handle(PauseWorkSessionCommand command, CancellationToken ct) => Change(command.SessionId, true, ct);
    private async Task<CommandResult<WorkSessionResponse>> Change(Guid id, bool pause, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<WorkSessionResponse>.BadRequest("tenant_context_missing");
        var employee = await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct);
        var session = employee is null ? null : await db.WorkSessions.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && x.EmployeeId == employee.Id, ct);
        if (session is null) return CommandResult<WorkSessionResponse>.NotFound("session_not_found");
        if (session.Status != WorkSessionStatus.Active) return CommandResult<WorkSessionResponse>.Conflict("session_not_active");
        var now = DateTimeOffset.UtcNow;
        session.AccumulatedSeconds += Math.Max(0, (int)(now - session.StartedAt).TotalSeconds); session.PausedAt = now; session.Status = WorkSessionStatus.Paused; session.UpdatedAt = now;
        await db.SaveChangesAsync(ct); return CommandResult<WorkSessionResponse>.Success(WorkSessionResponse.From(session, now));
    }
}

public sealed class ResumeWorkSessionHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ResumeWorkSessionCommand, CommandResult<WorkSessionResponse>>
{
    public async Task<CommandResult<WorkSessionResponse>> Handle(ResumeWorkSessionCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<WorkSessionResponse>.BadRequest("tenant_context_missing");
        var employee = await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct);
        var session = employee is null ? null : await db.WorkSessions.SingleOrDefaultAsync(x => x.Id == command.SessionId && x.TenantId == tenantId && x.EmployeeId == employee.Id, ct);
        if (session is null) return CommandResult<WorkSessionResponse>.NotFound("session_not_found");
        if (session.Status != WorkSessionStatus.Paused) return CommandResult<WorkSessionResponse>.Conflict("session_not_paused");
        var now = DateTimeOffset.UtcNow; session.StartedAt = now; session.PausedAt = null; session.Status = WorkSessionStatus.Active; session.UpdatedAt = now;
        await db.SaveChangesAsync(ct); return CommandResult<WorkSessionResponse>.Success(WorkSessionResponse.From(session, now));
    }
}

public sealed class StopWorkSessionHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<StopWorkSessionCommand, CommandResult<WorkSessionResponse>>
{
    public async Task<CommandResult<WorkSessionResponse>> Handle(StopWorkSessionCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<WorkSessionResponse>.BadRequest("tenant_context_missing");
        var employee = await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct);
        var session = employee is null ? null : await db.WorkSessions.SingleOrDefaultAsync(x => x.Id == command.SessionId && x.TenantId == tenantId && x.EmployeeId == employee.Id && (x.Status == WorkSessionStatus.Active || x.Status == WorkSessionStatus.Paused), ct);
        if (session is null) return CommandResult<WorkSessionResponse>.NotFound("session_not_found");
        var now = DateTimeOffset.UtcNow; if (session.Status == WorkSessionStatus.Active) session.AccumulatedSeconds += Math.Max(0, (int)(now - session.StartedAt).TotalSeconds); session.EndedAt = now; session.PausedAt = null; session.Status = WorkSessionStatus.Completed; session.UpdatedAt = now;
        await db.SaveChangesAsync(ct); return CommandResult<WorkSessionResponse>.Success(WorkSessionResponse.From(session, now));
    }
}

public sealed record WorkSessionResponse(Guid Id, Guid? WorkOrderId, Guid? OperationId, Guid? TaskId, WorkSessionStatus Status, int ElapsedSeconds, bool Billable)
{
    public static WorkSessionResponse From(WorkSession session, DateTimeOffset now) => new(session.Id, session.WorkOrderId, session.OperationId, session.TaskId, session.Status, session.AccumulatedSeconds + (session.Status == WorkSessionStatus.Active ? Math.Max(0, (int)(now - session.StartedAt).TotalSeconds) : 0), session.Billable);
}

public sealed record CreateTaskCommand(string Title, string? Description, WorkPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes, Guid? EmployeeId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId, Guid? ServiceJobId = null) : IRequest<CommandResult<TaskResponse>>;
public sealed record ChangeTaskStatusCommand(Guid TaskId, DomainTaskStatus Status) : IRequest<CommandResult<TaskResponse>>;

public sealed class CreateTaskHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateTaskCommand, CommandResult<TaskResponse>>
{
    public async Task<CommandResult<TaskResponse>> Handle(CreateTaskCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId || string.IsNullOrWhiteSpace(command.Title)) return CommandResult<TaskResponse>.BadRequest("task_title_required");
        Employee? employee = null;
        if (command.EmployeeId is Guid employeeId) { employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == employeeId && x.TenantId == tenantId && x.Status == EmploymentStatus.Active, ct); if (employee is null) return CommandResult<TaskResponse>.NotFound("employee_not_found"); }
        ServiceJob? serviceJob = null;
        if (command.ServiceJobId is Guid serviceJobId)
        {
            serviceJob = await db.ServiceJobs.SingleOrDefaultAsync(x => x.Id == serviceJobId && x.TenantId == tenantId, ct);
            if (serviceJob is null) return CommandResult<TaskResponse>.NotFound("service_job_not_found");
            if (serviceJob.Status is ServiceJobStatus.Completed or ServiceJobStatus.Cancelled) return CommandResult<TaskResponse>.Conflict("service_job_closed");
            if (command.WorkOrderId is not null || command.VehicleId is not null || command.CustomerId is not null && command.CustomerId != serviceJob.CustomerId) return CommandResult<TaskResponse>.BadRequest("service_job_context_mismatch");
            if (employee is not null && !await db.ServiceJobAssignments.AnyAsync(x => x.TenantId == tenantId && x.ServiceJobId == serviceJobId && x.EmployeeId == employee.Id, ct)) return new(403, default, "employee_not_assigned_to_service_job");
        }
        var task = new WorkTask { TenantId = tenantId, Title = command.Title.Trim(), Description = command.Description, Priority = command.Priority, DueAt = command.DueAt, EstimatedMinutes = Math.Max(0, command.EstimatedMinutes), CreatedByUserId = userId, WorkOrderId = command.WorkOrderId, CustomerId = serviceJob?.CustomerId ?? command.CustomerId, VehicleId = command.VehicleId, ServiceJobId = command.ServiceJobId };
        db.Tasks.Add(task);
        if (employee is not null) { db.TaskAssignments.Add(new TaskAssignment { TenantId = tenantId, TaskId = task.Id, EmployeeId = employee.Id }); db.Notifications.Add(new Notification { TenantId = tenantId, UserId = employee.UserId, Type = NotificationType.Task, Title = "Neue Aufgabe", Message = $"Dir wurde die Aufgabe '{task.Title}' zugewiesen.", Link = "/tasks" }); }
        await db.SaveChangesAsync(ct); return CommandResult<TaskResponse>.Success(new(task.Id, task.Title, task.Description, task.Status, task.Priority, task.DueAt, task.EstimatedMinutes), 201);
    }
}

public sealed class ChangeTaskStatusHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ChangeTaskStatusCommand, CommandResult<TaskResponse>>
{
    public async Task<CommandResult<TaskResponse>> Handle(ChangeTaskStatusCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<TaskResponse>.BadRequest("tenant_context_missing");
        var task = await db.Tasks.SingleOrDefaultAsync(x => x.Id == command.TaskId && x.TenantId == tenantId, ct); if (task is null) return CommandResult<TaskResponse>.NotFound("task_not_found");
        if (command.Status is not (DomainTaskStatus.Open or DomainTaskStatus.Planned or DomainTaskStatus.InProgress or DomainTaskStatus.Completed or DomainTaskStatus.Cancelled)) return CommandResult<TaskResponse>.BadRequest("invalid_task_status");
        if (tenant.UserId is Guid userId)
        {
            var employee = await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == userId && x.Status == EmploymentStatus.Active, ct);
            if (employee is not null)
            {
                var directlyAssigned = await db.TaskAssignments.AnyAsync(x => x.TenantId == tenantId && x.TaskId == task.Id && x.EmployeeId == employee.Id, ct);
                var assignedToOrder = task.WorkOrderId is Guid orderId && await db.WorkOrderAssignments.AnyAsync(x => x.TenantId == tenantId && x.WorkOrderId == orderId && x.EmployeeId == employee.Id, ct);
                var assignedToServiceJob = task.ServiceJobId is Guid serviceJobId && await db.ServiceJobAssignments.AnyAsync(x => x.TenantId == tenantId && x.ServiceJobId == serviceJobId && x.EmployeeId == employee.Id, ct);
                var openForAnyEmployee = task.WorkOrderId is null && task.ServiceJobId is null && !await db.TaskAssignments.AnyAsync(x => x.TenantId == tenantId && x.TaskId == task.Id, ct);
                if (!directlyAssigned && !assignedToOrder && !assignedToServiceJob && !openForAnyEmployee) return new(403, default, "task_not_assigned");
            }
        }
        task.Status = command.Status; task.CompletedAt = command.Status == DomainTaskStatus.Completed ? DateTimeOffset.UtcNow : null; await db.SaveChangesAsync(ct);
        return CommandResult<TaskResponse>.Success(new(task.Id, task.Title, task.Description, task.Status, task.Priority, task.DueAt, task.EstimatedMinutes));
    }
}

public sealed record TaskResponse(Guid Id, string Title, string? Description, DomainTaskStatus Status, WorkPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes);

public sealed record CreateAppointmentCommand(Guid LocationId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId, Guid? EmployeeId, string EventType, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Description) : IRequest<CommandResult<AppointmentResponse>>;

public sealed class CreateAppointmentHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateAppointmentCommand, CommandResult<AppointmentResponse>>
{
    public async Task<CommandResult<AppointmentResponse>> Handle(CreateAppointmentCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.EndsAt <= command.StartsAt || string.IsNullOrWhiteSpace(command.Title)) return CommandResult<AppointmentResponse>.BadRequest("invalid_appointment");
        if (!await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<AppointmentResponse>.NotFound("location_not_found");
        if (command.EmployeeId is Guid employeeId && await db.Appointments.AnyAsync(x => x.TenantId == tenantId && x.EmployeeId == employeeId && !x.IsCancelled && x.StartsAt < command.EndsAt && x.EndsAt > command.StartsAt, ct)) return CommandResult<AppointmentResponse>.Conflict("employee_conflict");
        var appointment = new Appointment { TenantId = tenantId, LocationId = command.LocationId, CustomerId = command.CustomerId, VehicleId = command.VehicleId, WorkOrderId = command.WorkOrderId, EmployeeId = command.EmployeeId, EventType = command.EventType.Trim(), Title = command.Title.Trim(), StartsAt = command.StartsAt, EndsAt = command.EndsAt, Description = command.Description };
        db.Appointments.Add(appointment); await db.SaveChangesAsync(ct); return CommandResult<AppointmentResponse>.Success(AppointmentResponse.From(appointment), 201);
    }
}

public sealed record AppointmentResponse(Guid Id, Guid LocationId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId, Guid? EmployeeId, string EventType, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Description, bool IsCancelled)
{
    public static AppointmentResponse From(Appointment x) => new(x.Id, x.LocationId, x.CustomerId, x.VehicleId, x.WorkOrderId, x.EmployeeId, x.EventType, x.Title, x.StartsAt, x.EndsAt, x.Description, x.IsCancelled);
}
