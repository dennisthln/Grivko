using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.TimeClock;

public sealed class TimeClockCardKeyProtection(IDataProtectionProvider provider)
{
    private readonly IDataProtector protector = provider.CreateProtector("Workshop.Api.TimeClock.CardKey.v1");

    public string Protect(string cardKey) => protector.Protect(cardKey.Trim());
    public string Unprotect(string ciphertext) => protector.Unprotect(ciphertext);
}

public sealed record OfflineSnapshotEmployee(string CardKey, string EmployeeName, string Status, DateTimeOffset? UpdatedAtUtc);
public sealed record OfflineSnapshotResult(long SnapshotVersion, DateTimeOffset GeneratedAtUtc, bool Replacement, IReadOnlyList<OfflineSnapshotEmployee> Employees, IReadOnlyList<string> RevokedCardKeys);

public sealed class OfflineTimeClockSnapshotService(WorkshopDbContext db, TimeClockCardKeyProtection protection)
{
    public async Task<OfflineSnapshotResult> CreateAsync(TimeClockDevice device, CancellationToken ct)
    {
        var generatedAt = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockAsync(device.Id, ct);

        var cards = await (from card in db.EmployeeRfidCards
                           join employee in db.Employees on card.EmployeeId equals employee.Id
                           where card.TenantId == device.TenantId && employee.TenantId == device.TenantId && card.IsActive && employee.Status == EmploymentStatus.Active
                               && (device.LocationId == null || employee.LocationId == device.LocationId)
                           select new { card, employee }).ToListAsync(ct);
        var employeeIds = cards.Select(x => x.employee.Id).Distinct().ToArray();
        var openEntries = await db.AttendanceEntries.Include(x => x.Breaks)
            .Where(x => x.TenantId == device.TenantId && employeeIds.Contains(x.EmployeeId) && x.Status == AttendanceStatus.Open)
            .ToDictionaryAsync(x => x.EmployeeId, ct);

        var current = new List<OfflineSnapshotEmployee>();
        foreach (var item in cards)
        {
            if (string.IsNullOrWhiteSpace(item.card.CardKeyCiphertext)) continue;
            string cardKey;
            try { cardKey = protection.Unprotect(item.card.CardKeyCiphertext); }
            catch (Exception) { continue; }
            var status = openEntries.TryGetValue(item.employee.Id, out var entry)
                ? (entry.Breaks.Any(x => x.Status == BreakStatus.Open) ? "break" : "working")
                : "absent";
            var updatedAt = openEntries.TryGetValue(item.employee.Id, out var activeEntry)
                ? activeEntry.UpdatedAt
                : item.card.UpdatedAt;
            current.Add(new(cardKey, $"{item.employee.FirstName} {item.employee.LastName}".Trim(), status, updatedAt));
        }
        current = current.OrderBy(x => x.CardKey, StringComparer.Ordinal).ToList();
        var snapshotHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(current))));
        var previous = await db.TimeClockSnapshotCards.Where(x => x.TenantId == device.TenantId && x.TimeClockDeviceId == device.Id).ToListAsync(ct);
        var revoked = previous.Where(old => current.All(now => !string.Equals(old.CardKeyHash, CardKeyNormalization.Hash(now.CardKey), StringComparison.OrdinalIgnoreCase)))
            .Select(old => TryUnprotect(protection, old.CardKeyCiphertext)).Where(x => x is not null).Cast<string>().Order(StringComparer.Ordinal).ToList();
        if (!string.Equals(device.OfflineSnapshotHash, snapshotHash, StringComparison.Ordinal))
        {
            device.OfflineSnapshotVersion++;
            device.OfflineSnapshotHash = snapshotHash;
        }
        device.LastSeenAt = generatedAt;
        device.UpdatedAt = generatedAt;
        db.TimeClockSnapshotCards.RemoveRange(previous);
        foreach (var item in current)
        {
            var card = cards.First(x => string.Equals(TryUnprotect(protection, x.card.CardKeyCiphertext), item.CardKey, StringComparison.Ordinal));
            db.TimeClockSnapshotCards.Add(new TimeClockSnapshotCard { TenantId = device.TenantId, TimeClockDeviceId = device.Id, CardKeyHash = card.card.CardKeyHash, CardKeyCiphertext = card.card.CardKeyCiphertext! });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(device.OfflineSnapshotVersion, generatedAt, true, current, revoked);
    }

    private async Task LockAsync(Guid deviceId, CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [AdvisoryKey(deviceId)], ct);
    private static string? TryUnprotect(TimeClockCardKeyProtection protector, string? value) { if (string.IsNullOrWhiteSpace(value)) return null; try { return protector.Unprotect(value); } catch { return null; } }
    private static string HashKey(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())));
    private static long AdvisoryKey(Guid id) => BitConverter.ToInt64(SHA256.HashData(id.ToByteArray()), 0);
}

public sealed record OfflineSyncEventInput(string EventId, string DeviceId, long Sequence, string CardKey, string Action, DateTimeOffset OccurredAtUtc);
public sealed record OfflineSyncResult(string EventId, string Status, string? ReasonCode = null, string? Message = null, string? ServerStatus = null);

public sealed class OfflineTimeClockSyncService(WorkshopDbContext db)
{
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    public async Task<OfflineSyncResult> ProcessAsync(TimeClockDevice device, OfflineSyncEventInput input, CancellationToken ct)
    {
        var receivedAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(input.EventId) || input.EventId.Length > 240) return new(input.EventId, "rejected", "invalid_event_id", "eventId is required and must be <= 240 characters");
        if (input.Sequence <= 0) return new(input.EventId, "rejected", "invalid_sequence", "sequence must be positive");
        if (string.IsNullOrWhiteSpace(input.CardKey) || input.CardKey.Length > 160) return new(input.EventId, "rejected", "invalid_card_key", "cardKey is required");
        if (!string.Equals(input.DeviceId, device.DeviceId, StringComparison.Ordinal)) return new(input.EventId, "rejected", "device_id_mismatch", "deviceId is not registered for this API key");
        var action = input.Action.Trim().ToLowerInvariant();
        if (action is not ("clock_in" or "break_start" or "break_end" or "clock_out")) return new(input.EventId, "rejected", "invalid_action", "Unsupported action");
        var occurred = input.OccurredAtUtc.ToUniversalTime();
        string normalizedCardKey; try { normalizedCardKey = CardKeyNormalization.Normalize(input.CardKey); } catch { return new(input.EventId, "rejected", "invalid_card_key", "cardKey must be a hexadecimal UID"); }
        var cardHash = CardKeyNormalization.Hash(normalizedCardKey);
        var payload = JsonSerializer.Serialize(new { input.EventId, input.DeviceId, input.Sequence, cardKeyHash = cardHash, action, occurredAtUtc = occurred });

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockAsync(device.Id, ct);
        var existing = await db.TimeClockSyncEvents.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.EventId == input.EventId, ct);
        if (existing is not null)
        {
            var same = existing.DeviceId == input.DeviceId && existing.Sequence == input.Sequence && existing.Action == action && existing.CardKeyHash == cardHash && existing.OccurredAtUtc == occurred;
            await transaction.CommitAsync(ct);
            if (!same) return new(input.EventId, "conflict", "event_id_reused", "eventId was already used with a different payload", existing.ServerStatus);
            return ResultForExisting(existing);
        }
        var sequenceEvent = await db.TimeClockSyncEvents.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.DeviceId == input.DeviceId && x.Sequence == input.Sequence, ct);
        if (sequenceEvent is not null)
        {
            await transaction.CommitAsync(ct);
            return new(input.EventId, "conflict", "sequence_already_used", "The device sequence is already assigned to another event", sequenceEvent.ServerStatus);
        }
        var audit = new TimeClockSyncEvent { TenantId = device.TenantId, EventId = input.EventId, DeviceId = input.DeviceId, Sequence = input.Sequence, CardKeyHash = cardHash, Action = action, OccurredAtUtc = occurred, ReceivedAtUtc = receivedAt, Status = TimeClockSyncStatus.Rejected, OriginalPayload = payload, IsBlocking = true };
        db.TimeClockSyncEvents.Add(audit);

        var expected = device.LastProcessedSequence is null ? (long?)null : device.LastProcessedSequence.Value + 1;
        if (expected is long expectedSequence && input.Sequence != expectedSequence)
            return await RejectAsync(audit, "sequence_gap", $"Expected device sequence {expectedSequence}, received {input.Sequence}", "blocked", transaction, ct);
        if (occurred > receivedAt + MaxFutureSkew)
            return await RejectAsync(audit, "occurred_at_in_future", "The event timestamp is too far in the future", "clock_skew", transaction, ct);

        var card = await db.EmployeeRfidCards.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.CardKeyHash == cardHash && x.IsActive, ct);
        var employee = card is null ? null : await db.Employees.SingleOrDefaultAsync(x => x.Id == card.EmployeeId && x.TenantId == device.TenantId && x.Status == EmploymentStatus.Active && (device.LocationId == null || x.LocationId == device.LocationId), ct);
        if (card is null || employee is null)
            return await RejectAsync(audit, "card_not_authorized", "The RFID card is unknown, inactive or not authorized for this device location", "card_not_authorized", transaction, ct);
        audit.EmployeeId = employee.Id;
        await LockEmployeeAsync(employee.Id, ct);
        var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct);
        var result = ApplyTransition(action, occurred, entry, employee, device, audit);
        if (result is not null) return await RejectAsync(audit, result.Value.Code, result.Value.Message, "attendance_conflict", transaction, ct, "conflict");

        switch (action)
        {
            case "clock_in":
                entry = new AttendanceEntry { TenantId = device.TenantId, EmployeeId = employee.Id, StartedAt = occurred, DeviceTimestamp = occurred.ToString("O"), TimeClockDeviceId = device.Id, Source = "TimeClock" };
                db.AttendanceEntries.Add(entry);
                audit.AttendanceEntryId = entry.Id;
                break;
            case "break_start":
                var newBreak = new BreakEntry { TenantId = device.TenantId, AttendanceEntryId = entry!.Id, StartedAt = occurred };
                db.BreakEntries.Add(newBreak);
                break;
            case "break_end":
                var openBreak = entry!.Breaks.Single(x => x.Status == BreakStatus.Open);
                if ((occurred - openBreak.StartedAt).TotalSeconds < 30) { entry.Breaks.Remove(openBreak); db.BreakEntries.Remove(openBreak); }
                else { openBreak.EndedAt = occurred; openBreak.Status = BreakStatus.Closed; openBreak.UpdatedAt = receivedAt; }
                break;
            case "clock_out":
                if ((occurred - entry!.StartedAt).TotalSeconds < 60) { entry.EndedAt = occurred; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = receivedAt; db.AttendanceEntries.Remove(entry); }
                else { entry.EndedAt = occurred; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = receivedAt; }
                break;
        }

        audit.Status = TimeClockSyncStatus.Accepted;
        audit.IsBlocking = false;
        audit.ServerStatus = entry?.Breaks.Any(x => x.Status == BreakStatus.Open) == true ? "break" : entry is null || entry.Status == AttendanceStatus.Closed ? "absent" : "working";
        device.LastProcessedSequence = input.Sequence;
        device.LastSeenAt = receivedAt;
        device.UpdatedAt = receivedAt;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(input.EventId, "accepted", ServerStatus: audit.ServerStatus);
    }

    private static (string Code, string Message)? ApplyTransition(string action, DateTimeOffset occurred, AttendanceEntry? entry, Employee employee, TimeClockDevice device, TimeClockSyncEvent audit)
    {
        switch (action)
        {
            case "clock_in":
                if (entry is not null) return ("already_working", "Employee is already clocked in");
                return null;
            case "break_start":
                if (entry is null) return ("not_working", "Employee is not clocked in");
                if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return ("break_already_open", "A break is already open");
                if (occurred < entry.StartedAt) return ("occurred_before_clock_in", "Event occurred before clock-in");
                return null;
            case "break_end":
                if (entry is null) return ("not_working", "Employee is not clocked in");
                var openBreak = entry.Breaks.SingleOrDefault(x => x.Status == BreakStatus.Open);
                if (openBreak is null) return ("no_open_break", "There is no open break");
                if (occurred < openBreak.StartedAt) return ("occurred_before_break_start", "Event occurred before break start");
                return null;
            case "clock_out":
                if (entry is null) return ("not_working", "Employee is not clocked in");
                if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return ("break_must_be_ended_first", "End the active break first");
                if (occurred < entry.StartedAt) return ("occurred_before_clock_in", "Event occurred before clock-in");
                return null;
            default: return ("invalid_action", "Unsupported action");
        }
    }

    private async Task<OfflineSyncResult> RejectAsync(TimeClockSyncEvent audit, string code, string message, string serverStatus, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, CancellationToken ct, string status = "rejected")
    {
        audit.Status = status == "conflict" ? TimeClockSyncStatus.Conflict : TimeClockSyncStatus.Rejected;
        audit.ReasonCode = code; audit.Message = message; audit.ServerStatus = serverStatus; audit.IsBlocking = true;
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return new(audit.EventId, status, code, message, serverStatus);
    }

    private static OfflineSyncResult ResultForExisting(TimeClockSyncEvent eventRecord) => eventRecord.Status switch
    {
        TimeClockSyncStatus.Accepted => new(eventRecord.EventId, "duplicate", ServerStatus: eventRecord.ServerStatus),
        TimeClockSyncStatus.Resolved => new(eventRecord.EventId, "duplicate", eventRecord.ReasonCode, eventRecord.Message, eventRecord.ServerStatus),
        TimeClockSyncStatus.Conflict => new(eventRecord.EventId, "conflict", eventRecord.ReasonCode, eventRecord.Message, eventRecord.ServerStatus),
        _ => new(eventRecord.EventId, "rejected", eventRecord.ReasonCode, eventRecord.Message, eventRecord.ServerStatus)
    };

    private async Task LockAsync(Guid deviceId, CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [AdvisoryKey(deviceId)], ct);
    private async Task LockEmployeeAsync(Guid employeeId, CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [AdvisoryKey(employeeId)], ct);
    private static string HashKey(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())));
    private static long AdvisoryKey(Guid id) => BitConverter.ToInt64(SHA256.HashData(id.ToByteArray()), 0);
}
