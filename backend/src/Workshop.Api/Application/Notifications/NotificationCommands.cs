using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Notifications;

public sealed record MarkNotificationReadCommand(Guid NotificationId) : IRequest<CommandResult<bool>>;
public sealed record MarkAllNotificationsReadCommand : IRequest<CommandResult<int>>;

public sealed class MarkNotificationReadHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<MarkNotificationReadCommand, CommandResult<bool>>
{
    public async Task<CommandResult<bool>> Handle(MarkNotificationReadCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return CommandResult<bool>.BadRequest("tenant_context_missing");
        var notification = await db.Notifications.SingleOrDefaultAsync(x => x.Id == command.NotificationId && x.TenantId == tenantId && x.UserId == userId, ct);
        if (notification is null) return CommandResult<bool>.NotFound("notification_not_found");
        notification.ReadAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return CommandResult<bool>.Success(true);
    }
}

public sealed class MarkAllNotificationsReadHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<MarkAllNotificationsReadCommand, CommandResult<int>>
{
    public async Task<CommandResult<int>> Handle(MarkAllNotificationsReadCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return CommandResult<int>.BadRequest("tenant_context_missing");
        var items = await db.Notifications.Where(x => x.TenantId == tenantId && x.UserId == userId && x.ReadAt == null).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow; foreach (var item in items) item.ReadAt = now;
        await db.SaveChangesAsync(ct);
        return CommandResult<int>.Success(items.Count);
    }
}
