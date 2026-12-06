using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Attendance;

public sealed record DeleteAttendanceCommand(Guid AttendanceEntryId, string Reason) : IRequest<CommandResult<bool>>;

public sealed class DeleteAttendanceHandler(WorkshopDbContext db, ITenantContext tenant)
    : IRequestHandler<DeleteAttendanceCommand, CommandResult<bool>>
{
    public async Task<CommandResult<bool>> Handle(DeleteAttendanceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId)
            return new(401, false, "tenant_context_missing");
        var canManage = await db.Memberships.Include(x => x.Roles).ThenInclude(x => x.Permissions)
            .AnyAsync(x => x.TenantId == tenantId && x.UserId == userId && x.IsActive && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(permission => permission.Code == "attendance.manage")), ct);
        if (!canManage) return new(403, false, "attendance_manage_required");
        if (string.IsNullOrWhiteSpace(command.Reason)) return CommandResult<bool>.BadRequest("reason_required");
        var entry = await db.AttendanceEntries.IgnoreQueryFilters().Include(x => x.Breaks).SingleOrDefaultAsync(x => x.Id == command.AttendanceEntryId && x.TenantId == tenantId, ct);
        if (entry is null || entry.IsDeleted) return CommandResult<bool>.NotFound("attendance_entry_not_found");
        var now = DateTimeOffset.UtcNow;
        var previous = new { entry.StartedAt, entry.EndedAt, entry.Status, entry.Source, breaks = entry.Breaks.OrderBy(x => x.StartedAt).Select(x => new { x.StartedAt, x.EndedAt }).ToArray() };
        entry.IsDeleted = true;
        entry.UpdatedAt = now;
        entry.CorrectionReason = command.Reason.Trim();
        db.AttendanceAdjustments.Add(new AttendanceAdjustment { TenantId = tenantId, AttendanceEntryId = entry.Id, RequestedByUserId = userId, ReviewedByUserId = userId, ReviewedAt = now, RequiredReason = command.Reason.Trim(), RequestedValues = JsonSerializer.Serialize(new { action = "delete", previous }), Status = AttendanceAdjustmentStatus.Approved });
        await db.SaveChangesAsync(ct);
        return CommandResult<bool>.Success(true);
    }
}
