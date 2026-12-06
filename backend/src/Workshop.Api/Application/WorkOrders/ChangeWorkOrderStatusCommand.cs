using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.WorkOrders;

public sealed record ChangeWorkOrderStatusCommand(Guid WorkOrderId, WorkOrderStatus Status) : IRequest<CommandResult<WorkOrderStatusResponse>>;

public sealed class ChangeWorkOrderStatusHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ChangeWorkOrderStatusCommand, CommandResult<WorkOrderStatusResponse>>
{
    public async Task<CommandResult<WorkOrderStatusResponse>> Handle(ChangeWorkOrderStatusCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<WorkOrderStatusResponse>.BadRequest("tenant_context_missing");
        var order = await db.WorkOrders.Include(x => x.Reception).Include(x => x.Operations).Include(x => x.Assignments).Include(x => x.Approvals).SingleOrDefaultAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct); if (order is null) return CommandResult<WorkOrderStatusResponse>.NotFound("work_order_not_found");
        if (!Allowed(order.Status, command.Status)) return CommandResult<WorkOrderStatusResponse>.Conflict("invalid_status_transition");
        if (command.Status == WorkOrderStatus.VehicleReceived && order.Reception?.CheckedInAt is null) return CommandResult<WorkOrderStatusResponse>.Conflict("vehicle_reception_required");
        if (command.Status == WorkOrderStatus.ReadyForWork && order.Status == WorkOrderStatus.WaitingForDiagnosis && string.IsNullOrWhiteSpace(order.Diagnosis)) return CommandResult<WorkOrderStatusResponse>.Conflict("diagnosis_required");
        if (command.Status == WorkOrderStatus.ReadyForWork && order.Status == WorkOrderStatus.WaitingForCustomerApproval && !order.Approvals.Any(x => x.Status == ApprovalStatus.Approved)) return CommandResult<WorkOrderStatusResponse>.Conflict("customer_approval_required");
        if (command.Status == WorkOrderStatus.InProgress && order.Operations.Count == 0) return CommandResult<WorkOrderStatusResponse>.Conflict("operation_required");
        if (command.Status == WorkOrderStatus.InProgress && order.Assignments.Count == 0 && !await db.OperationAssignments.AnyAsync(x => x.TenantId == tenantId && order.Operations.Select(operation => operation.Id).Contains(x.OperationId), ct)) return CommandResult<WorkOrderStatusResponse>.Conflict("operation_assignment_required");
        if (command.Status == WorkOrderStatus.Completed && order.Reception?.CheckedOutAt is null) return CommandResult<WorkOrderStatusResponse>.Conflict("vehicle_handover_required");
        if (command.Status == WorkOrderStatus.ReadyForPickup && await db.WorkOrderChecklistItems.AnyAsync(x => x.TenantId == tenantId && x.WorkOrderId == order.Id && x.IsRequired && x.Status != ChecklistItemStatus.Completed, ct)) return CommandResult<WorkOrderStatusResponse>.Conflict("required_quality_checks_open");
        var previous = order.Status; var now = DateTimeOffset.UtcNow; order.Status = command.Status; if (command.Status == WorkOrderStatus.InProgress && order.ActualStart is null) order.ActualStart = now; if (command.Status == WorkOrderStatus.Completed) order.ActualCompletion = now;
        if (command.Status == WorkOrderStatus.QualityControl && !await db.WorkOrderChecklistItems.AnyAsync(x => x.TenantId == tenantId && x.WorkOrderId == order.Id, ct))
        {
            var defaults = new[] { "Bremsanlage geprüft", "Beleuchtung und Flüssigkeiten geprüft", "Probefahrt durchgeführt", "Arbeitsbereich und Fahrzeug sauber übergeben" };
            db.WorkOrderChecklistItems.AddRange(defaults.Select(title => new WorkOrderChecklistItem { TenantId = tenantId, WorkOrderId = order.Id, Title = title, Category = "Qualitätskontrolle", IsRequired = true }));
        }
        var userIds = await db.WorkOrderAssignments.Include(x => x.Employee).Where(x => x.TenantId == tenantId && x.WorkOrderId == order.Id && x.Employee != null).Select(x => x.Employee!.UserId).Distinct().ToListAsync(ct);
        db.Notifications.AddRange(userIds.Select(userId => new Notification { TenantId = tenantId, UserId = userId, Type = NotificationType.WorkOrder, Title = "Auftrag aktualisiert", Message = $"{order.OrderNumber}: {command.Status}", Link = $"/work-orders/{order.Id}" }));
        db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = order.Id, ActivityType = "status_changed", Message = $"Status geändert: {previous} → {command.Status}", CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); return CommandResult<WorkOrderStatusResponse>.Success(new(order.Id, order.OrderNumber, previous, order.Status));
    }

    private static bool Allowed(WorkOrderStatus from, WorkOrderStatus to) => from == to || (from, to) switch { (WorkOrderStatus.Draft, WorkOrderStatus.Scheduled or WorkOrderStatus.Cancelled) => true, (WorkOrderStatus.Scheduled, WorkOrderStatus.VehicleExpected or WorkOrderStatus.Cancelled) => true, (WorkOrderStatus.VehicleExpected, WorkOrderStatus.VehicleReceived or WorkOrderStatus.Cancelled) => true, (WorkOrderStatus.VehicleReceived, WorkOrderStatus.WaitingForDiagnosis or WorkOrderStatus.ReadyForWork) => true, (WorkOrderStatus.WaitingForDiagnosis, WorkOrderStatus.WaitingForCustomerApproval or WorkOrderStatus.ReadyForWork) => true, (WorkOrderStatus.WaitingForCustomerApproval, WorkOrderStatus.ReadyForWork or WorkOrderStatus.Cancelled) => true, (WorkOrderStatus.ReadyForWork, WorkOrderStatus.InProgress) => true, (WorkOrderStatus.InProgress, WorkOrderStatus.WaitingForParts or WorkOrderStatus.QualityControl) => true, (WorkOrderStatus.WaitingForParts, WorkOrderStatus.ReadyForWork) => true, (WorkOrderStatus.QualityControl, WorkOrderStatus.ReadyForPickup or WorkOrderStatus.InProgress) => true, (WorkOrderStatus.ReadyForPickup, WorkOrderStatus.Completed) => true, _ => false };
}

public sealed record WorkOrderStatusResponse(Guid WorkOrderId, string OrderNumber, WorkOrderStatus PreviousStatus, WorkOrderStatus Status);
