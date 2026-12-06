using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Workshop.Api.Api;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.TimeClock;

public static partial class CardKeyNormalization
{
    [GeneratedRegex("[\\s:.-]")]
    private static partial Regex Separators();

    public static string Normalize(string value)
    {
        var normalized = Separators().Replace(value.Trim(), "").ToUpperInvariant();
        if (normalized.Length is < 2 or > 64 || normalized.Length % 2 != 0 || normalized.Any(ch => !Uri.IsHexDigit(ch))) throw new ArgumentException("invalid_card_uid");
        return normalized;
    }

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(value))));
}

public sealed record RfidAssignmentDto(Guid Id, Guid EmployeeId, string EmployeeName, Guid DeviceId, string DeviceName, RfidAssignmentStatus Status, DateTimeOffset ExpiresAt, string? Outcome, string? CardKeyHash)
{
    public static RfidAssignmentDto From(RfidAssignmentSession session, Employee employee, TimeClockDevice device) => new(session.Id, employee.Id, $"{employee.FirstName} {employee.LastName}".Trim(), device.Id, device.Name, session.Status, session.ExpiresAt, session.Outcome, session.CardKeyHash);
}

public sealed record RfidCardScanResult(string Result, string? EmployeeName = null, Guid? SessionId = null, string? Reason = null);

public sealed class RfidAssignmentService(WorkshopDbContext db, IHubContext<WorkshopHub> hub, TimeClockCardKeyProtection protection)
{
    private static readonly TimeSpan SessionDuration = TimeSpan.FromSeconds(60);

    public async Task<RfidAssignmentDto> StartAsync(Guid employeeId, string? requestedDeviceId, ITenantContext tenant, CancellationToken ct)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("tenant_context_missing");
        var userId = tenant.UserId ?? throw new InvalidOperationException("user_context_missing");
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var device = await SelectDeviceAsync(tenantId, requestedDeviceId, ct) ?? throw new RfidAssignmentException("device_not_found");
        await LockDeviceAsync(device.Id, ct);
        var employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == employeeId && x.TenantId == tenantId && x.Status == EmploymentStatus.Active, ct) ?? throw new RfidAssignmentException("employee_not_found");
        if (device.LocationId is Guid location && employee.LocationId is Guid employeeLocation && location != employeeLocation) throw new RfidAssignmentException("employee_not_in_device_scope");
        var now = DateTimeOffset.UtcNow;
        var active = await db.RfidAssignmentSessions.Where(x => x.TenantId == tenantId && x.TimeClockDeviceId == device.Id && x.Status == RfidAssignmentStatus.Waiting).ToListAsync(ct);
        foreach (var old in active)
        {
            old.Status = old.ExpiresAt <= now ? RfidAssignmentStatus.Expired : RfidAssignmentStatus.Cancelled;
            old.CancelledAt = now; old.Outcome = "replaced"; old.UpdatedAt = now;
            db.RfidAssignmentAudits.Add(Audit(old, device.Id, old.EmployeeId, userId, old.Status == RfidAssignmentStatus.Expired ? "expired" : "cancelled", old.Outcome));
        }
        var session = new RfidAssignmentSession { TenantId = tenantId, EmployeeId = employeeId, TimeClockDeviceId = device.Id, InitiatedByUserId = userId, ExpiresAt = now.Add(SessionDuration) };
        db.RfidAssignmentSessions.Add(session);
        db.RfidAssignmentAudits.Add(Audit(session, device.Id, employeeId, userId, "started", "waiting"));
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        await Broadcast(tenantId, session, employee, device);
        return RfidAssignmentDto.From(session, employee, device);
    }

    public async Task<RfidAssignmentDto?> GetAsync(Guid sessionId, ITenantContext tenant, CancellationToken ct)
    {
        var session = await db.RfidAssignmentSessions.SingleOrDefaultAsync(x => x.Id == sessionId && x.TenantId == tenant.TenantId, ct);
        if (session is null) return null;
        if (session.Status == RfidAssignmentStatus.Waiting)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            await LockDeviceAsync(session.TimeClockDeviceId, ct);
            session = await db.RfidAssignmentSessions.SingleAsync(x => x.Id == sessionId && x.TenantId == tenant.TenantId, ct);
            if (session.Status == RfidAssignmentStatus.Waiting && session.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                session.Status = RfidAssignmentStatus.Expired; session.Outcome = "expired"; session.UpdatedAt = DateTimeOffset.UtcNow;
                db.RfidAssignmentAudits.Add(Audit(session, session.TimeClockDeviceId, session.EmployeeId, null, "expired", "expired"));
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
        }
        var employee = await db.Employees.AsNoTracking().SingleAsync(x => x.Id == session.EmployeeId && x.TenantId == session.TenantId, ct);
        var device = await db.TimeClockDevices.AsNoTracking().SingleAsync(x => x.Id == session.TimeClockDeviceId && x.TenantId == session.TenantId, ct);
        return RfidAssignmentDto.From(session, employee, device);
    }

    public async Task<bool> CancelAsync(Guid sessionId, ITenantContext tenant, CancellationToken ct)
    {
        var session = await db.RfidAssignmentSessions.SingleOrDefaultAsync(x => x.Id == sessionId && x.TenantId == tenant.TenantId, ct);
        if (session is null) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockDeviceAsync(session.TimeClockDeviceId, ct);
        if (session.Status != RfidAssignmentStatus.Waiting) return true;
        var now = DateTimeOffset.UtcNow; session.Status = RfidAssignmentStatus.Cancelled; session.CancelledAt = now; session.UpdatedAt = now; session.Outcome = "cancelled";
        db.RfidAssignmentAudits.Add(Audit(session, session.TimeClockDeviceId, session.EmployeeId, tenant.UserId, "cancelled", "cancelled"));
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        var employee = await db.Employees.AsNoTracking().SingleAsync(x => x.Id == session.EmployeeId, ct); var device = await db.TimeClockDevices.AsNoTracking().SingleAsync(x => x.Id == session.TimeClockDeviceId, ct);
        await Broadcast(session.TenantId, session, employee, device); return true;
    }

    public async Task<RfidCardScanResult> ProcessScanAsync(TimeClockDevice device, string deviceId, string cardKey, string scanId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 160 || !string.Equals(device.DeviceId, deviceId.Trim(), StringComparison.Ordinal)) throw new RfidAssignmentException("device_id_mismatch");
        if (string.IsNullOrWhiteSpace(scanId) || scanId.Length > 160 || scanId.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '-' or '_'))) throw new RfidAssignmentException("invalid_scan_id");
        string normalized; try { normalized = CardKeyNormalization.Normalize(cardKey); } catch { throw new RfidAssignmentException("invalid_card_uid"); }
        var hash = CardKeyNormalization.Hash(normalized);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockDeviceAsync(device.Id, ct);
        var existingReceipt = await db.RfidAssignmentScanReceipts.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.TimeClockDeviceId == device.Id && x.ScanId == scanId, ct);
        if (existingReceipt is not null)
        {
            await transaction.CommitAsync(ct);
            return new(existingReceipt.Result, existingReceipt.EmployeeName, existingReceipt.Result == "assigned" ? existingReceipt.RfidAssignmentSessionId : null, existingReceipt.Reason);
        }
        var now = DateTimeOffset.UtcNow;
        var session = await db.RfidAssignmentSessions.Where(x => x.TenantId == device.TenantId && x.TimeClockDeviceId == device.Id && x.Status == RfidAssignmentStatus.Waiting).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (session is not null && session.ExpiresAt <= now)
        {
            session.Status = RfidAssignmentStatus.Expired; session.Outcome = "expired"; session.UpdatedAt = now;
            db.RfidAssignmentAudits.Add(Audit(session, device.Id, session.EmployeeId, null, "expired", "expired")); session = null;
        }
        var card = await db.EmployeeRfidCards.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.CardKeyHash == hash, ct);
        if (session is null)
        {
            var result = card is null ? new RfidCardScanResult("unassigned") : card.IsActive ? new RfidCardScanResult("normal") : new RfidCardScanResult("disabled");
            db.RfidAssignmentScanReceipts.Add(Receipt(device, null, scanId, hash, result)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return result;
        }
        var target = await db.Employees.SingleAsync(x => x.Id == session.EmployeeId && x.TenantId == device.TenantId, ct);
        if (card is not null && !card.IsActive)
        {
            var disabled = new RfidCardScanResult("disabled", SessionId: session.Id); db.RfidAssignmentScanReceipts.Add(Receipt(device, session.Id, scanId, hash, disabled)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return disabled;
        }
        if (card is not null && card.EmployeeId != session.EmployeeId)
        {
            var conflict = new RfidCardScanResult("conflict", Reason: "already_assigned", SessionId: session.Id); db.RfidAssignmentScanReceipts.Add(Receipt(device, session.Id, scanId, hash, conflict)); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return conflict;
        }
        if (card is null)
        {
            card = new EmployeeRfidCard { TenantId = device.TenantId, EmployeeId = session.EmployeeId, CardKeyHash = hash, CardKeyCiphertext = protection.Protect(normalized), Label = "Live zugewiesen" }; db.EmployeeRfidCards.Add(card);
        }
        session.Status = RfidAssignmentStatus.Assigned; session.CardKeyHash = hash; session.CompletedAt = now; session.UpdatedAt = now; session.Outcome = "assigned";
        db.RfidAssignmentAudits.Add(Audit(session, device.Id, session.EmployeeId, session.InitiatedByUserId, "completed", "assigned"));
        await db.TimeClockDevices.Where(x => x.TenantId == device.TenantId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.OfflineSnapshotHash, (string?)null).SetProperty(x => x.OfflineSnapshotVersion, x => x.OfflineSnapshotVersion + 1).SetProperty(x => x.UpdatedAt, now), ct);
        var assigned = new RfidCardScanResult("assigned", $"{target.FirstName} {target.LastName}".Trim(), session.Id);
        db.RfidAssignmentScanReceipts.Add(Receipt(device, session.Id, scanId, hash, assigned));
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        await Broadcast(device.TenantId, session, target, device); return assigned;
    }

    private async Task<TimeClockDevice?> SelectDeviceAsync(Guid tenantId, string? deviceId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(deviceId)) return await db.TimeClockDevices.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.IsActive && x.DeviceId == deviceId.Trim(), ct);
        var devices = await db.TimeClockDevices.Where(x => x.TenantId == tenantId && x.IsActive).OrderBy(x => x.Name).Take(2).ToListAsync(ct);
        if (devices.Count > 1) throw new RfidAssignmentException("device_required");
        return devices.SingleOrDefault();
    }
    private async Task LockDeviceAsync(Guid id, CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [AdvisoryKey(id)], ct);
    private static long AdvisoryKey(Guid id) => BitConverter.ToInt64(SHA256.HashData(id.ToByteArray()), 0);
    private static RfidAssignmentScanReceipt Receipt(TimeClockDevice device, Guid? sessionId, string scanId, string hash, RfidCardScanResult result) => new() { TenantId = device.TenantId, TimeClockDeviceId = device.Id, RfidAssignmentSessionId = sessionId, ScanId = scanId, CardKeyHash = hash, Result = result.Result, Reason = result.Reason, EmployeeName = result.EmployeeName };
    private static RfidAssignmentAudit Audit(RfidAssignmentSession session, Guid deviceId, Guid employeeId, Guid? actor, string action, string? outcome) => new() { TenantId = session.TenantId, SessionId = session.Id, TimeClockDeviceId = deviceId, EmployeeId = employeeId, ActorUserId = actor, Action = action, Outcome = outcome, CardKeyHash = session.CardKeyHash, OccurredAt = DateTimeOffset.UtcNow };
    private async Task Broadcast(Guid tenantId, RfidAssignmentSession session, Employee employee, TimeClockDevice device) => await hub.Clients.Group(tenantId.ToString()).SendAsync("rfidAssignmentChanged", new { sessionId = session.Id, employeeId = employee.Id, deviceId = device.DeviceId, status = session.Status.ToString().ToLowerInvariant(), expiresAt = session.ExpiresAt, employeeName = session.Status == RfidAssignmentStatus.Assigned ? $"{employee.FirstName} {employee.LastName}".Trim() : null });
}

public sealed class RfidAssignmentException(string code) : Exception(code) { public string Code { get; } = code; }
