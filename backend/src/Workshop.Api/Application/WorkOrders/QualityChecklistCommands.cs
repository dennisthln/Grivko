using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.WorkOrders;

public sealed record AddChecklistItemCommand(Guid WorkOrderId, string Title, string? Category, bool IsRequired) : IRequest<CommandResult<ChecklistItemResponse>>;
public sealed record CompleteChecklistItemCommand(Guid ItemId, ChecklistItemStatus Status, string? Notes) : IRequest<CommandResult<ChecklistItemResponse>>;

public sealed class AddChecklistItemHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<AddChecklistItemCommand, CommandResult<ChecklistItemResponse>>
{
    public async Task<CommandResult<ChecklistItemResponse>> Handle(AddChecklistItemCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(command.Title)) return CommandResult<ChecklistItemResponse>.BadRequest("checklist_title_required");
        if (!await db.WorkOrders.AnyAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct)) return CommandResult<ChecklistItemResponse>.NotFound("work_order_not_found");
        var item = new WorkOrderChecklistItem { TenantId = tenantId, WorkOrderId = command.WorkOrderId, Title = command.Title.Trim(), Category = string.IsNullOrWhiteSpace(command.Category) ? "Qualitätskontrolle" : command.Category.Trim(), IsRequired = command.IsRequired };
        db.WorkOrderChecklistItems.Add(item); db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = command.WorkOrderId, ActivityType = "checklist_item_added", Message = $"Prüfpunkt hinzugefügt: {item.Title}", CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); return CommandResult<ChecklistItemResponse>.Success(ChecklistItemResponse.From(item), 201);
    }
}

public sealed class CompleteChecklistItemHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CompleteChecklistItemCommand, CommandResult<ChecklistItemResponse>>
{
    public async Task<CommandResult<ChecklistItemResponse>> Handle(CompleteChecklistItemCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return CommandResult<ChecklistItemResponse>.BadRequest("tenant_context_missing");
        if (command.Status is not (ChecklistItemStatus.Completed or ChecklistItemStatus.Skipped)) return CommandResult<ChecklistItemResponse>.BadRequest("invalid_checklist_status");
        var item = await db.WorkOrderChecklistItems.SingleOrDefaultAsync(x => x.Id == command.ItemId && x.TenantId == tenantId, ct); if (item is null) return CommandResult<ChecklistItemResponse>.NotFound("checklist_item_not_found");
        if (command.Status == ChecklistItemStatus.Skipped && item.IsRequired) return CommandResult<ChecklistItemResponse>.Conflict("required_item_cannot_be_skipped");
        item.Status = command.Status; item.CompletedByUserId = userId; item.CompletedAt = DateTimeOffset.UtcNow; item.Notes = command.Notes?.Trim(); item.UpdatedAt = DateTimeOffset.UtcNow;
        db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = item.WorkOrderId, ActivityType = "checklist_item_completed", Message = $"Prüfpunkt {item.Status.ToString().ToLowerInvariant()}: {item.Title}", CreatedByUserId = userId });
        await db.SaveChangesAsync(ct); return CommandResult<ChecklistItemResponse>.Success(ChecklistItemResponse.From(item));
    }
}

public sealed record ChecklistItemResponse(Guid Id, Guid WorkOrderId, string Title, string Category, bool IsRequired, ChecklistItemStatus Status, Guid? CompletedByUserId, DateTimeOffset? CompletedAt, string? Notes)
{
    public static ChecklistItemResponse From(WorkOrderChecklistItem x) => new(x.Id, x.WorkOrderId, x.Title, x.Category, x.IsRequired, x.Status, x.CompletedByUserId, x.CompletedAt, x.Notes);
}
