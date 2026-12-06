using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Resources;

public sealed record CreateResourceCommand(Guid LocationId, string Name, WorkshopResourceType ResourceType, string? Description, bool IsExclusive) : IRequest<CommandResult<ResourceResponse>>;
public sealed record BookResourceCommand(Guid ResourceId, Guid? WorkOrderId, Guid? OperationId, Guid? EmployeeId, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt) : IRequest<CommandResult<ResourceBookingResponse>>;
public sealed record CancelResourceBookingCommand(Guid BookingId) : IRequest<CommandResult<bool>>;
public sealed record ChangeResourceBookingStatusCommand(Guid BookingId, ResourceBookingStatus Status) : IRequest<CommandResult<ResourceBookingResponse>>;

public sealed class CreateResourceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateResourceCommand, CommandResult<ResourceResponse>>
{
    public async Task<CommandResult<ResourceResponse>> Handle(CreateResourceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(command.Name)) return CommandResult<ResourceResponse>.BadRequest("resource_name_required");
        if (!await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<ResourceResponse>.NotFound("location_not_found");
        if (await db.WorkshopResources.AnyAsync(x => x.TenantId == tenantId && x.LocationId == command.LocationId && x.Name == command.Name.Trim(), ct)) return CommandResult<ResourceResponse>.Conflict("resource_name_exists");
        var resource = new WorkshopResource { TenantId = tenantId, LocationId = command.LocationId, Name = command.Name.Trim(), ResourceType = command.ResourceType, Description = command.Description?.Trim(), IsExclusive = command.IsExclusive };
        db.WorkshopResources.Add(resource); await db.SaveChangesAsync(ct);
        return CommandResult<ResourceResponse>.Success(new(resource.Id, resource.LocationId, resource.Name, resource.ResourceType, resource.Description, resource.IsExclusive, resource.IsActive), 201);
    }
}

public sealed class BookResourceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<BookResourceCommand, CommandResult<ResourceBookingResponse>>
{
    public async Task<CommandResult<ResourceBookingResponse>> Handle(BookResourceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(command.Title) || command.EndsAt <= command.StartsAt) return CommandResult<ResourceBookingResponse>.BadRequest("invalid_booking");
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var resource = await db.WorkshopResources.SingleOrDefaultAsync(x => x.Id == command.ResourceId && x.TenantId == tenantId && x.IsActive, ct);
        if (resource is null) return CommandResult<ResourceBookingResponse>.NotFound("resource_not_found");
        if (command.WorkOrderId is Guid workOrderId && !await db.WorkOrders.AnyAsync(x => x.Id == workOrderId && x.TenantId == tenantId, ct)) return CommandResult<ResourceBookingResponse>.NotFound("work_order_not_found");
        if (command.OperationId is Guid operationId)
        {
            var operation = await db.WorkOrderOperations.SingleOrDefaultAsync(x => x.Id == operationId && x.TenantId == tenantId, ct);
            if (operation is null) return CommandResult<ResourceBookingResponse>.NotFound("operation_not_found");
            if (command.WorkOrderId != operation.WorkOrderId) return CommandResult<ResourceBookingResponse>.BadRequest("operation_work_order_mismatch");
        }
        if (command.EmployeeId is Guid employeeId && !await db.Employees.AnyAsync(x => x.Id == employeeId && x.TenantId == tenantId && x.Status == EmploymentStatus.Active, ct)) return CommandResult<ResourceBookingResponse>.NotFound("employee_not_found");
        if (resource.IsExclusive && await db.ResourceBookings.AnyAsync(x => x.TenantId == tenantId && x.ResourceId == resource.Id && x.Status != ResourceBookingStatus.Cancelled && x.StartsAt < command.EndsAt && x.EndsAt > command.StartsAt, ct)) return CommandResult<ResourceBookingResponse>.Conflict("resource_conflict");
        var booking = new ResourceBooking { TenantId = tenantId, ResourceId = resource.Id, WorkOrderId = command.WorkOrderId, OperationId = command.OperationId, EmployeeId = command.EmployeeId, Title = command.Title.Trim(), StartsAt = command.StartsAt, EndsAt = command.EndsAt };
        db.ResourceBookings.Add(booking); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<ResourceBookingResponse>.Success(ResourceBookingResponse.From(booking), 201);
    }
}

public sealed class CancelResourceBookingHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CancelResourceBookingCommand, CommandResult<bool>>
{
    public async Task<CommandResult<bool>> Handle(CancelResourceBookingCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<bool>.BadRequest("tenant_context_missing");
        var booking = await db.ResourceBookings.SingleOrDefaultAsync(x => x.Id == command.BookingId && x.TenantId == tenantId, ct);
        if (booking is null) return CommandResult<bool>.NotFound("booking_not_found");
        booking.Status = ResourceBookingStatus.Cancelled; await db.SaveChangesAsync(ct); return CommandResult<bool>.Success(true);
    }
}

public sealed class ChangeResourceBookingStatusHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ChangeResourceBookingStatusCommand, CommandResult<ResourceBookingResponse>>
{
    public async Task<CommandResult<ResourceBookingResponse>> Handle(ChangeResourceBookingStatusCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<ResourceBookingResponse>.BadRequest("tenant_context_missing");
        var booking = await db.ResourceBookings.SingleOrDefaultAsync(x => x.Id == command.BookingId && x.TenantId == tenantId, ct);
        if (booking is null) return CommandResult<ResourceBookingResponse>.NotFound("booking_not_found");
        if (booking.Status == ResourceBookingStatus.Cancelled) return CommandResult<ResourceBookingResponse>.Conflict("booking_cancelled");
        booking.Status = command.Status; booking.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct);
        return CommandResult<ResourceBookingResponse>.Success(ResourceBookingResponse.From(booking));
    }
}

public sealed record ResourceResponse(Guid Id, Guid LocationId, string Name, WorkshopResourceType ResourceType, string? Description, bool IsExclusive, bool IsActive);
public sealed record ResourceBookingResponse(Guid Id, Guid ResourceId, Guid? WorkOrderId, Guid? OperationId, Guid? EmployeeId, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, ResourceBookingStatus Status)
{ public static ResourceBookingResponse From(ResourceBooking x) => new(x.Id, x.ResourceId, x.WorkOrderId, x.OperationId, x.EmployeeId, x.Title, x.StartsAt, x.EndsAt, x.Status); }
