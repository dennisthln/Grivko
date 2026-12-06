using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Attendance;

public sealed record CorrectAttendanceCommand(
    Guid AttendanceEntryId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<AttendanceBreakInput> Breaks,
    string Reason) : IRequest<CommandResult<AttendanceCommandResponse>>;

public sealed record AttendanceBreakInput(DateTimeOffset StartedAt, DateTimeOffset? EndedAt);

public sealed class CorrectAttendanceHandler(WorkshopDbContext db, ITenantContext tenant)
    : IRequestHandler<CorrectAttendanceCommand, CommandResult<AttendanceCommandResponse>>
{
    public async Task<CommandResult<AttendanceCommandResponse>> Handle(CorrectAttendanceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId)
            return new(401, default, "tenant_context_missing");

        var canManage = await db.Memberships
            .Include(x => x.Roles).ThenInclude(x => x.Permissions)
            .AnyAsync(x => x.TenantId == tenantId && x.UserId == userId && x.IsActive
                && x.Roles.Any(role => role.Name == "Owner / Administrator"
                    || role.Permissions.Any(permission => permission.Code == "attendance.manage")), ct);
        if (!canManage) return new(403, default, "attendance_manage_required");
        if (string.IsNullOrWhiteSpace(command.Reason)) return CommandResult<AttendanceCommandResponse>.BadRequest("reason_required");
        if (command.StartedAt >= (command.EndedAt ?? DateTimeOffset.UtcNow.AddMinutes(1))) return CommandResult<AttendanceCommandResponse>.BadRequest("invalid_attendance_range");
        if (command.Breaks.Count > 20) return CommandResult<AttendanceCommandResponse>.BadRequest("too_many_breaks");

        var entry = await db.AttendanceEntries.Include(x => x.Breaks)
            .SingleOrDefaultAsync(x => x.Id == command.AttendanceEntryId && x.TenantId == tenantId, ct);
        if (entry is null) return CommandResult<AttendanceCommandResponse>.NotFound("attendance_entry_not_found");

        var now = DateTimeOffset.UtcNow;
        var breaks = command.Breaks.OrderBy(x => x.StartedAt).ToList();
        for (var index = 0; index < breaks.Count; index++)
        {
            var item = breaks[index];
            if (item.EndedAt is not DateTimeOffset ended || item.StartedAt >= ended
                || item.StartedAt < command.StartedAt
                || command.EndedAt is DateTimeOffset entryEnd && ended > entryEnd
                || ended > now.AddMinutes(1))
                return CommandResult<AttendanceCommandResponse>.BadRequest("invalid_break_range");
            if (index > 0 && breaks[index - 1].EndedAt > item.StartedAt)
                return CommandResult<AttendanceCommandResponse>.BadRequest("overlapping_breaks");
        }

        var previous = new
        {
            entry.StartedAt,
            entry.EndedAt,
            breaks = entry.Breaks.OrderBy(x => x.StartedAt).Select(x => new { x.StartedAt, x.EndedAt }).ToArray()
        };
        var replacement = new
        {
            command.StartedAt,
            command.EndedAt,
            breaks = breaks.ToArray()
        };

        db.BreakEntries.RemoveRange(entry.Breaks);
        entry.StartedAt = command.StartedAt;
        entry.EndedAt = command.EndedAt;
        entry.Status = command.EndedAt is null ? AttendanceStatus.Open : AttendanceStatus.Closed;
        entry.Source = "Manual correction";
        entry.CorrectionReason = command.Reason.Trim();
        entry.UpdatedAt = now;
        foreach (var item in breaks)
            entry.Breaks.Add(new BreakEntry { TenantId = tenantId, AttendanceEntryId = entry.Id, StartedAt = item.StartedAt, EndedAt = item.EndedAt, Status = BreakStatus.Closed });

        db.AttendanceAdjustments.Add(new AttendanceAdjustment
        {
            TenantId = tenantId,
            AttendanceEntryId = entry.Id,
            RequestedByUserId = userId,
            ReviewedByUserId = userId,
            ReviewedAt = now,
            RequiredReason = command.Reason.Trim(),
            RequestedValues = JsonSerializer.Serialize(new { previous, replacement }),
            Status = AttendanceAdjustmentStatus.Approved
        });
        await db.SaveChangesAsync(ct);
        return CommandResult<AttendanceCommandResponse>.Success(AttendanceCommandResponse.From(entry, now));
    }
}
