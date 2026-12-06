using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Attendance;

public sealed record ClockInCommand(string? DeviceTimestamp, AttendanceType Type = AttendanceType.Regular) : IRequest<CommandResult<AttendanceCommandResponse>>;
public sealed record ClockOutCommand(string? DeviceTimestamp) : IRequest<CommandResult<AttendanceCommandResponse>>;
public sealed record StartBreakCommand : IRequest<CommandResult<AttendanceCommandResponse>>;
public sealed record EndBreakCommand : IRequest<CommandResult<AttendanceCommandResponse>>;

public sealed class ClockInHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ClockInCommand, CommandResult<AttendanceCommandResponse>>
{
    public async Task<CommandResult<AttendanceCommandResponse>> Handle(ClockInCommand command, CancellationToken ct)
    {
        var employee = await EmployeeAsync(ct); if (employee is null) return new(403, default, "employee_not_active");
        if (command.Type is not (AttendanceType.Regular or AttendanceType.Uebl)) return CommandResult<AttendanceCommandResponse>.BadRequest("invalid_attendance_type");
        if (await db.AttendanceEntries.AnyAsync(x => x.TenantId == employee.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct)) return CommandResult<AttendanceCommandResponse>.Conflict("already_clocked_in");
        if (command.Type == AttendanceType.Uebl && await db.WorkSessions.AnyAsync(x => x.TenantId == employee.TenantId && x.EmployeeId == employee.Id && (x.Status == WorkSessionStatus.Active || x.Status == WorkSessionStatus.Paused), ct))
            return CommandResult<AttendanceCommandResponse>.Conflict("active_work_session_exists", "Bitte beende zuerst die laufende Auftragszeit.");
        var now = DateTimeOffset.UtcNow; var entry = new AttendanceEntry { TenantId = employee.TenantId, EmployeeId = employee.Id, StartedAt = now, Type = command.Type, DeviceTimestamp = command.DeviceTimestamp?.Trim(), Source = "Web" }; db.AttendanceEntries.Add(entry); await db.SaveChangesAsync(ct); return CommandResult<AttendanceCommandResponse>.Success(AttendanceCommandResponse.From(entry, now));
    }
    private Task<Employee?> EmployeeAsync(CancellationToken ct) => tenant.TenantId is Guid tenantId ? db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct) : Task.FromResult<Employee?>(null);
}

public sealed class ClockOutHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ClockOutCommand, CommandResult<AttendanceCommandResponse>>
{
    public async Task<CommandResult<AttendanceCommandResponse>> Handle(ClockOutCommand command, CancellationToken ct)
    {
        var employee = await EmployeeAsync(ct); if (employee is null) return new(403, default, "employee_not_active");
        var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == employee.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct); if (entry is null) return CommandResult<AttendanceCommandResponse>.Conflict("not_clocked_in");
        if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return CommandResult<AttendanceCommandResponse>.Conflict("break_must_be_ended_first", "Bitte beende zuerst die aktive Pause.");
        var now = DateTimeOffset.UtcNow;
        if ((now - entry.StartedAt).TotalSeconds < 60)
        {
            entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now;
            db.AttendanceEntries.Remove(entry);
        }
        else
        {
            entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct); return CommandResult<AttendanceCommandResponse>.Success(AttendanceCommandResponse.From(entry, now));
    }
    private Task<Employee?> EmployeeAsync(CancellationToken ct) => tenant.TenantId is Guid tenantId ? db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct) : Task.FromResult<Employee?>(null);
}

public sealed class StartBreakHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<StartBreakCommand, CommandResult<AttendanceCommandResponse>>
{
    public async Task<CommandResult<AttendanceCommandResponse>> Handle(StartBreakCommand command, CancellationToken ct) => await Change(ct, true);
    private async Task<CommandResult<AttendanceCommandResponse>> Change(CancellationToken ct, bool start)
    {
        var employee = tenant.TenantId is Guid tenantId ? await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct) : null; if (employee is null) return new(403, default, "employee_not_active");
        var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == employee.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct); if (entry is null) return CommandResult<AttendanceCommandResponse>.Conflict("not_clocked_in");
        if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return CommandResult<AttendanceCommandResponse>.Conflict("break_already_open");
        var now = DateTimeOffset.UtcNow; var breakEntry = new BreakEntry { TenantId = employee.TenantId, AttendanceEntryId = entry.Id, StartedAt = now }; db.BreakEntries.Add(breakEntry); await db.SaveChangesAsync(ct); return CommandResult<AttendanceCommandResponse>.Success(AttendanceCommandResponse.From(entry, now));
    }
}

public sealed class EndBreakHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<EndBreakCommand, CommandResult<AttendanceCommandResponse>>
{
    public async Task<CommandResult<AttendanceCommandResponse>> Handle(EndBreakCommand command, CancellationToken ct)
    {
        var employee = tenant.TenantId is Guid tenantId ? await db.Employees.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == tenant.UserId && x.Status == EmploymentStatus.Active, ct) : null; if (employee is null) return new(403, default, "employee_not_active");
        var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == employee.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct); if (entry is null) return CommandResult<AttendanceCommandResponse>.Conflict("not_clocked_in");
        var open = entry.Breaks.SingleOrDefault(x => x.Status == BreakStatus.Open); if (open is null) return CommandResult<AttendanceCommandResponse>.Conflict("no_open_break");
        var now = DateTimeOffset.UtcNow;
        if ((now - open.StartedAt).TotalSeconds < 60)
        {
            entry.Breaks.Remove(open); db.BreakEntries.Remove(open);
        }
        else
        {
            open.EndedAt = now; open.Status = BreakStatus.Closed; open.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct); return CommandResult<AttendanceCommandResponse>.Success(AttendanceCommandResponse.From(entry, now));
    }
}

public sealed record AttendanceCommandResponse(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, AttendanceStatus Status, AttendanceType Type, int GrossSeconds, int BreakSeconds, int NetSeconds, IReadOnlyList<BreakResponse> Breaks)
{
    public static AttendanceCommandResponse From(AttendanceEntry entry, DateTimeOffset now)
    {
        var gross = Math.Max(0, (int)((entry.EndedAt ?? now) - entry.StartedAt).TotalSeconds);
        var breaks = entry.Breaks.Select(x => new BreakResponse(x.Id, x.StartedAt, x.EndedAt, x.Status)).ToList();
        var breakSeconds = breaks.Sum(x => Math.Max(0, (int)((x.EndedAt ?? now) - x.StartedAt).TotalSeconds));
        return new(entry.Id, entry.StartedAt, entry.EndedAt, entry.Status, entry.Type, gross, breakSeconds, Math.Max(0, gross - breakSeconds), breaks);
    }
}
public sealed record BreakResponse(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, BreakStatus Status);
