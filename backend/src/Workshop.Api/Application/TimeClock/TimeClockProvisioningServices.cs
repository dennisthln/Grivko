using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.TimeClock;

public static partial class TimeClockProvisioningValues
{
    [GeneratedRegex("[\\s:.-]")]
    private static partial Regex HardwareSeparators();

    public static string NormalizeHardwareId(string value)
    {
        var normalized = HardwareSeparators().Replace(value.Trim(), "").ToUpperInvariant();
        if (normalized.Length is < 8 or > 32 || normalized.Any(ch => !Uri.IsHexDigit(ch))) throw new ArgumentException("invalid_hardware_id");
        return normalized;
    }

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())));
    public static string HashToken(string value) => Hash(value);
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

public sealed class TimeClockDeviceAuthentication(IConfiguration configuration)
{
    public async Task<TimeClockDevice?> AuthenticateAsync(HttpRequest request, string? deviceId, WorkshopDbContext db, CancellationToken ct)
    {
        if (!request.Headers.TryGetValue("X-Device-Token", out var suppliedToken) || string.IsNullOrWhiteSpace(suppliedToken) || string.IsNullOrWhiteSpace(deviceId)) return null;
        var device = await db.TimeClockDevices.SingleOrDefaultAsync(x => x.DeviceId == deviceId.Trim() && x.DeviceTokenHash == TimeClockProvisioningValues.HashToken(suppliedToken.ToString()) && x.IsActive, ct);
        if (device is null || device.DeviceStatus != TimeClockDeviceStatus.Active) return null;
        device.LastSeenAt = DateTimeOffset.UtcNow; device.UpdatedAt = DateTimeOffset.UtcNow;
        return device;
    }

    public bool IsBootstrapKeyValid(string? supplied) => !string.IsNullOrWhiteSpace(supplied) && FixedEquals(configuration["TimeClock:BootstrapKey"], supplied);
    private static bool FixedEquals(string? expected, string? actual) => !string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(actual) && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}

public sealed class TimeClockProvisioningService(WorkshopDbContext db, TimeClockDeviceAuthentication authentication)
{
    public async Task<TimeClockDevice> ApproveAsync(TimeClockProvisionRequest request, ITenantContext tenant, CancellationToken ct)
    {
        var tenantId = tenant.TenantId ?? throw new RfidAssignmentException("tenant_context_missing");
        var actor = tenant.UserId ?? throw new RfidAssignmentException("user_context_missing");
        string hardwareId; try { hardwareId = TimeClockProvisioningValues.NormalizeHardwareId(request.HardwareId); } catch { throw new RfidAssignmentException("invalid_hardware_id"); }
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 160) throw new RfidAssignmentException("device_name_required");
        var existing = await db.TimeClockDevices.SingleOrDefaultAsync(x => x.HardwareId == hardwareId, ct);
        if (existing is not null)
        {
            if (existing.TenantId != tenantId) throw new RfidAssignmentException("hardware_id_already_assigned");
            if (existing.DeviceStatus == TimeClockDeviceStatus.Disabled)
            {
                existing.DeviceStatus = TimeClockDeviceStatus.Pending;
                existing.IsActive = true;
                existing.DeviceTokenHash = null;
                existing.Name = request.Name.Trim();
                existing.DeviceType = string.IsNullOrWhiteSpace(request.DeviceType) ? "ESP32" : request.DeviceType.Trim();
                existing.FirmwareVersion = "0.0.0";
                existing.UpdatedAt = DateTimeOffset.UtcNow;
                db.TimeClockProvisioningAudits.Add(new TimeClockProvisioningAudit { TenantId = tenantId, HardwareIdHash = TimeClockProvisioningValues.Hash(hardwareId), Action = "re-approved", ActorUserId = actor, DeviceId = existing.Id, Outcome = "pending_device", OccurredAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync(ct);
            }
            return existing;
        }
        var now = DateTimeOffset.UtcNow;
        var device = new TimeClockDevice { TenantId = tenantId, Name = request.Name.Trim(), ApiKeyHash = TimeClockProvisioningValues.HashToken(Guid.NewGuid().ToString("N")), HardwareId = hardwareId, DeviceId = $"clock-{Guid.NewGuid():N}", LocationId = request.LocationId, DeviceType = string.IsNullOrWhiteSpace(request.DeviceType) ? "ESP32" : request.DeviceType.Trim(), DeviceStatus = TimeClockDeviceStatus.Pending, FirmwareVersion = "0.0.0", CreatedAt = now, UpdatedAt = now };
        db.TimeClockDevices.Add(device);
        db.TimeClockProvisioningAudits.Add(new TimeClockProvisioningAudit { TenantId = tenantId, HardwareIdHash = TimeClockProvisioningValues.Hash(hardwareId), Action = "approved", ActorUserId = actor, DeviceId = device.Id, Outcome = "pending_device", OccurredAt = now });
        await db.SaveChangesAsync(ct); return device;
    }

    public async Task<string?> ProvisionAsync(TimeClockProvisionRequest request, string? suppliedBootstrap, CancellationToken ct)
    {
        if (!authentication.IsBootstrapKeyValid(suppliedBootstrap)) return null;
        string hardwareId; try { hardwareId = TimeClockProvisioningValues.NormalizeHardwareId(request.HardwareId); } catch { return null; }
        var device = await db.TimeClockDevices.SingleOrDefaultAsync(x => x.HardwareId == hardwareId && x.DeviceType == request.DeviceType.Trim(), ct);
        if (device is null || device.DeviceStatus == TimeClockDeviceStatus.Disabled) return null;
        var token = TimeClockProvisioningValues.NewToken(); var now = DateTimeOffset.UtcNow;
        device.DeviceTokenHash = TimeClockProvisioningValues.HashToken(token); device.DeviceStatus = TimeClockDeviceStatus.Active; device.FirmwareVersion = request.FirmwareVersion.Trim(); device.LastSeenAt = now; device.UpdatedAt = now;
        db.TimeClockProvisioningAudits.Add(new TimeClockProvisioningAudit { TenantId = device.TenantId, HardwareIdHash = TimeClockProvisioningValues.Hash(hardwareId), Action = "provisioned", DeviceId = device.Id, Outcome = "active", OccurredAt = now });
        await db.SaveChangesAsync(ct); return token;
    }
}

public sealed record TimeClockProvisionRequest(string HardwareId, string FirmwareVersion, string DeviceType = "ESP32", string? Name = null, Guid? LocationId = null);
