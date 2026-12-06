using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediatR;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;
using Workshop.Api.Application.Inventory;
using Workshop.Api.Application.Common;
using Workshop.Api.Application.Attendance;
using Workshop.Api.Application.Billing;
using Workshop.Api.Application.Notifications;
using Workshop.Api.Application.Resources;
using Workshop.Api.Application.WorkExecution;
using Workshop.Api.Application.WorkOrders;
using Workshop.Api.Application.TimeClock;
using Workshop.Api.Application.Vehicles;
using DomainTaskStatus = Workshop.Api.Domain.TaskStatus;

namespace Workshop.Api.Api;

public static class CoreEndpoints
{
    public static void MapCoreEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/public/approvals/{token}", async (string token, WorkshopDbContext db, CancellationToken ct) =>
        {
            var approval = await db.WorkOrderApprovals.AsNoTracking().Include(x => x.WorkOrder).ThenInclude(x => x!.Customer).Include(x => x.WorkOrder).ThenInclude(x => x!.Vehicle).SingleOrDefaultAsync(x => x.PublicToken == token, ct);
            if (approval is null || approval.Status != ApprovalStatus.Pending || approval.ExpiresAt < DateTimeOffset.UtcNow) return Results.NotFound(new { code = "approval_link_invalid" });
            return Results.Ok(new { approval.Id, approval.Status, approval.RequestedItems, approval.Comment, approval.ExpiresAt, orderNumber = approval.WorkOrder!.OrderNumber, title = approval.WorkOrder.Title, customer = approval.WorkOrder.Customer!.CompanyName ?? $"{approval.WorkOrder.Customer.FirstName} {approval.WorkOrder.Customer.LastName}", vehicle = $"{approval.WorkOrder.Vehicle!.Manufacturer} {approval.WorkOrder.Vehicle.Model} {approval.WorkOrder.Vehicle.LicensePlate}" });
        }).AllowAnonymous().WithTags("Customer Approvals");
        app.MapPost("/api/v1/public/approvals/{token}/decision", async (string token, ApprovalDecisionRequest request, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (request.Status is not (ApprovalStatus.Approved or ApprovalStatus.Rejected)) return Results.BadRequest(new { code = "invalid_approval_status" });
            var approval = await db.WorkOrderApprovals.Include(x => x.WorkOrder).SingleOrDefaultAsync(x => x.PublicToken == token, ct);
            if (approval is null || approval.Status != ApprovalStatus.Pending || approval.ExpiresAt < DateTimeOffset.UtcNow) return Results.NotFound(new { code = "approval_link_invalid" });
            approval.Status = request.Status; approval.Comment = string.IsNullOrWhiteSpace(request.Comment) ? approval.Comment : request.Comment.Trim(); approval.RespondedAt = DateTimeOffset.UtcNow;
            await db.WorkOrderLineItems.Where(x => x.TenantId == approval.TenantId && x.WorkOrderId == approval.WorkOrderId && x.RequiresApproval && x.ApprovalStatus == ApprovalStatus.Pending).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ApprovalStatus, request.Status), ct);
            db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = approval.TenantId, WorkOrderId = approval.WorkOrderId, ActivityType = "customer_approval_decided", Message = request.Status == ApprovalStatus.Approved ? "Kunde hat die Freigabe erteilt." : "Kunde hat die Freigabe abgelehnt." });
            await db.SaveChangesAsync(ct); return Results.Ok(new { approval.Status, approval.RespondedAt });
        }).AllowAnonymous().WithTags("Customer Approvals");
        var localClock = app.MapGroup("/api/v1/public/time-clock").AllowAnonymous().RequireRateLimiting("timeclock");
        localClock.MapGet("/ping", () => Results.Ok(new { status = "ok", serverTimestamp = DateTimeOffset.UtcNow }))
            .WithTags("Local Time Clock");
        localClock.MapPost("/device/provision", async (TimeClockProvisionRequest request, string? hardwareId, string? firmwareVersion, string? deviceType, HttpRequest http, WorkshopDbContext db, TimeClockProvisioningService provisioning, CancellationToken ct) =>
        {
            var requestedHardware = string.IsNullOrWhiteSpace(hardwareId) ? request.HardwareId : hardwareId;
            var requestedVersion = string.IsNullOrWhiteSpace(firmwareVersion) ? request.FirmwareVersion : firmwareVersion;
            var requestedType = string.IsNullOrWhiteSpace(deviceType) ? request.DeviceType : deviceType;
            if (string.IsNullOrWhiteSpace(requestedHardware) || string.IsNullOrWhiteSpace(requestedVersion) || string.IsNullOrWhiteSpace(requestedType)) return Results.BadRequest(new { code = "hardware_id_firmware_version_and_device_type_required" });
            if (!http.Headers.TryGetValue("X-Timeclock-Key", out var suppliedBootstrap)) return Results.Unauthorized();
            var normalized = new TimeClockProvisionRequest(requestedHardware, requestedVersion, requestedType);
            var token = await provisioning.ProvisionAsync(normalized, suppliedBootstrap.ToString(), ct);
            if (token is null) return Results.Accepted();
            var hardware = TimeClockProvisioningValues.NormalizeHardwareId(requestedHardware);
            var device = await db.TimeClockDevices.AsNoTracking().SingleAsync(x => x.HardwareId == hardware && x.DeviceType == requestedType.Trim(), ct);
            return Results.Ok(new { deviceId = device.DeviceId, deviceToken = token });
        }).WithTags("Local Time Clock");
        localClock.MapGet("/status", async (string? cardKey, string? deviceId, HttpRequest http, WorkshopDbContext db, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(cardKey)) return Results.BadRequest(new { code = "card_key_required" });
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 160) return Results.BadRequest(new { code = "device_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, deviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            string cardHash; try { cardHash = CardKeyNormalization.Hash(cardKey); } catch { return Results.BadRequest(new { code = "invalid_card_uid" }); }
            var card = await db.EmployeeRfidCards.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.CardKeyHash == cardHash && x.IsActive, ct);
            if (card is null) return Results.NotFound(new { code = "rfid_card_not_registered" });
            var employee = await db.Employees.AsNoTracking().SingleOrDefaultAsync(x => x.Id == card.EmployeeId && x.TenantId == device.TenantId && x.Status == EmploymentStatus.Active, ct);
            if (employee is null) return Results.NotFound(new { code = "employee_not_active" });
            var entry = await db.AttendanceEntries.AsNoTracking().Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct);
            var openBreak = entry?.Breaks.SingleOrDefault(x => x.Status == BreakStatus.Open);
            var status = entry is null ? "absent" : openBreak is not null ? "break" : "working";
            var statusSinceUtc = openBreak?.StartedAt ?? entry?.StartedAt;
            return Results.Ok(new
            {
                employeeName = $"{employee.FirstName} {employee.LastName}".Trim(),
                status,
                statusSinceUtc,
                lastStatusChangedAtUtc = statusSinceUtc,
                clockedInAtUtc = entry?.StartedAt,
                breakStartedAtUtc = openBreak?.StartedAt,
                clockedInAt = entry is null ? (DateTimeOffset?)null : ToLocalTime(entry.StartedAt)
            });
        }).WithTags("Local Time Clock");
        localClock.MapGet("/offline-snapshot", async (string? deviceId, HttpRequest http, WorkshopDbContext db, OfflineTimeClockSnapshotService snapshots, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 160) return Results.BadRequest(new { code = "device_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, deviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            var snapshot = await snapshots.CreateAsync(device, ct);
            return Results.Ok(new { snapshotVersion = snapshot.SnapshotVersion, generatedAtUtc = snapshot.GeneratedAtUtc, replacement = snapshot.Replacement, employees = snapshot.Employees, revokedCardKeys = snapshot.RevokedCardKeys });
        }).WithTags("Local Time Clock");
        localClock.MapPost("/sync/batch", async (OfflineSyncBatchRequest request, HttpRequest http, WorkshopDbContext db, OfflineTimeClockSyncService sync, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (http.ContentLength > 256 * 1024) return Results.BadRequest(new { code = "payload_too_large", maxBytes = 256 * 1024 });
            if (request.Events is null || request.Events.Count == 0) return Results.BadRequest(new { code = "events_required" });
            if (request.Events.Count > 100) return Results.BadRequest(new { code = "batch_too_large", maxEvents = 100 });
            if (string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length > 160) return Results.BadRequest(new { code = "device_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, request.DeviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            var ordered = request.Events.Select((item, index) => (item, index)).OrderBy(x => x.item.Sequence).ThenBy(x => x.index).ToList();
            var results = new OfflineSyncResult[request.Events.Count];
            foreach (var (item, index) in ordered)
            {
                var eventDeviceId = string.IsNullOrWhiteSpace(item.DeviceId) ? request.DeviceId : item.DeviceId;
                results[index] = await sync.ProcessAsync(device, new OfflineSyncEventInput(item.EventId, eventDeviceId, item.Sequence, item.CardKey, item.Action, item.OccurredAtUtc), ct);
            }
            return Results.Ok(new { results });
        }).WithTags("Local Time Clock");
        localClock.MapPost("/card-scan", async (RfidCardScanRequest request, HttpRequest http, WorkshopDbContext db, RfidAssignmentService assignments, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (http.ContentLength > 8 * 1024) return Results.BadRequest(new { code = "payload_too_large" });
            if (string.IsNullOrWhiteSpace(request.DeviceId) || string.IsNullOrWhiteSpace(request.CardKey) || string.IsNullOrWhiteSpace(request.ScanId)) return Results.BadRequest(new { code = "device_id_card_key_and_scan_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, request.DeviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            try
            {
                var result = await assignments.ProcessScanAsync(device, request.DeviceId.Trim(), request.CardKey, request.ScanId.Trim(), ct);
                if (result.Result == "conflict") return Results.Json(new { result = "conflict", reason = "already_assigned" }, statusCode: StatusCodes.Status409Conflict);
                return result.Result == "assigned" ? Results.Ok(new { result = result.Result, employeeName = result.EmployeeName, sessionId = result.SessionId }) : Results.Ok(new { result = result.Result });
            }
            catch (RfidAssignmentException ex) { return ex.Code == "device_id_mismatch" ? Results.Forbid() : Results.BadRequest(new { code = ex.Code }); }
        }).WithTags("Local Time Clock");
        localClock.MapGet("/firmware/latest", async (string? currentVersion, string? deviceType, string? hardwareRevision, string? deviceId, string? updateStatus, HttpRequest http, WorkshopDbContext db, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            // Firmware discovery is public so legacy devices can bootstrap OTA.
            // A valid device token still enriches the device heartbeat when present.
            TimeClockDevice? device = null;
            if (!string.IsNullOrWhiteSpace(deviceId) && deviceId.Length <= 160)
                device = await deviceAuth.AuthenticateAsync(http, deviceId, db, ct);

            if (device is not null)
            {
                if (!string.IsNullOrWhiteSpace(deviceType)) device.DeviceType = deviceType.Trim();
                if (!string.IsNullOrWhiteSpace(hardwareRevision)) device.HardwareRevision = hardwareRevision.Trim();
                if (!string.IsNullOrWhiteSpace(currentVersion)) device.FirmwareVersion = currentVersion.Trim();
                if (!string.IsNullOrWhiteSpace(updateStatus)) device.UpdateStatus = updateStatus.Trim();
                device.LastSeenAt = DateTimeOffset.UtcNow; device.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            var requestedType = string.IsNullOrWhiteSpace(deviceType) ? device?.DeviceType ?? "ESP32" : deviceType.Trim();
            var requestedHardware = string.IsNullOrWhiteSpace(hardwareRevision) ? device?.HardwareRevision : hardwareRevision.Trim();
            var requestedVersion = string.IsNullOrWhiteSpace(currentVersion) ? device?.FirmwareVersion ?? "0.0.0" : currentVersion.Trim();
            if (!FirmwareVersion.TryParse(requestedVersion, out var installedVersion)) return Results.BadRequest(new { code = "invalid_firmware_version" });
            var releasesQuery = db.TimeClockFirmwares.AsNoTracking().Where(x => x.DeviceType == requestedType && x.IsPublished && x.IsActive && (x.HardwareRevision == null || x.HardwareRevision == requestedHardware));
            if (device is not null) releasesQuery = releasesQuery.Where(x => x.TenantId == device.TenantId);
            var releases = await releasesQuery.ToListAsync(ct);
            var release = releases.Where(x => FirmwareVersion.TryParse(x.Version, out var candidate) && candidate!.CompareTo(installedVersion) > 0).OrderByDescending(x => FirmwareVersion.TryParse(x.Version, out var candidate) ? candidate : null).FirstOrDefault();
            if (release is null) return Results.NoContent();
            var query = requestedType == "ESP32" && string.IsNullOrWhiteSpace(requestedHardware) ? "" : $"?deviceType={Uri.EscapeDataString(requestedType)}" + (string.IsNullOrWhiteSpace(requestedHardware) ? "" : $"&hardwareRevision={Uri.EscapeDataString(requestedHardware)}");
            return Results.Ok(new { version = release.Version, url = $"/api/v1/public/time-clock/firmware/download/{Uri.EscapeDataString(release.Version)}{query}" });
        }).WithTags("Local Time Clock");
        localClock.MapGet("/firmware/download/{version}", async (string version, string? deviceType, string? hardwareRevision, WorkshopDbContext db, FirmwareStorageService storage, CancellationToken ct) =>
        {
            var requestedType = string.IsNullOrWhiteSpace(deviceType) ? "ESP32" : deviceType.Trim();
            var releases = await db.TimeClockFirmwares.AsNoTracking().Where(x => x.Version == version && x.DeviceType == requestedType && x.IsPublished && x.IsActive && (x.HardwareRevision == null || x.HardwareRevision == hardwareRevision)).ToListAsync(ct);
            var release = releases.OrderByDescending(x => string.Equals(x.HardwareRevision, hardwareRevision, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
            if (release is null) return Results.NotFound(new { code = "firmware_not_found" });
            var path = storage.ResolveFilePath(release.FilePath);
            if (!File.Exists(path)) return Results.NotFound(new { code = "firmware_file_missing" });
            await using var verifyStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var checksum = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream, ct));
            if (!string.Equals(checksum, release.Sha256, StringComparison.OrdinalIgnoreCase)) return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Firmware integrity check failed", extensions: new Dictionary<string, object?> { ["code"] = "firmware_integrity_failed" });
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Results.File(stream, "application/octet-stream", enableRangeProcessing: true);
        }).WithTags("Local Time Clock");
        localClock.MapPost("/heartbeat", async (TimeClockHeartbeatRequest request, HttpRequest http, WorkshopDbContext db, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.DeviceId)) return Results.BadRequest(new { code = "device_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, request.DeviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            device.DeviceType = string.IsNullOrWhiteSpace(request.DeviceType) ? device.DeviceType : request.DeviceType.Trim(); device.HardwareRevision = string.IsNullOrWhiteSpace(request.HardwareRevision) ? device.HardwareRevision : request.HardwareRevision.Trim(); device.FirmwareVersion = string.IsNullOrWhiteSpace(request.FirmwareVersion) ? device.FirmwareVersion : request.FirmwareVersion.Trim(); device.UpdateStatus = request.UpdateStatus?.Trim(); device.LastUpdateError = request.LastUpdateError?.Trim(); device.LastSeenAt = DateTimeOffset.UtcNow; device.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct); return Results.Ok(new { success = true, serverTimestamp = DateTimeOffset.UtcNow });
        }).WithTags("Local Time Clock");
        localClock.MapPost("/events", async (TimeClockEventRequest request, HttpRequest http, WorkshopDbContext db, TimeClockDeviceAuthentication deviceAuth, CancellationToken ct) =>
        {
            if (http.ContentLength > 8 * 1024) return Results.BadRequest(new { code = "payload_too_large" });
            if (string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length > 160) return Results.BadRequest(new { code = "device_id_required" });
            var device = await deviceAuth.AuthenticateAsync(http, request.DeviceId, db, ct);
            if (device is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.CardKey) || string.IsNullOrWhiteSpace(request.Action)) return Results.BadRequest(new { code = "card_key_and_action_required" });
            string cardHash; try { cardHash = CardKeyNormalization.Hash(request.CardKey); } catch { return Results.BadRequest(new { code = "invalid_card_uid" }); }
            var card = await db.EmployeeRfidCards.SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.CardKeyHash == cardHash && x.IsActive, ct);
            if (card is null) return Results.NotFound(new { code = "rfid_card_not_registered" });
            var employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == card.EmployeeId && x.TenantId == device.TenantId && x.Status == EmploymentStatus.Active, ct);
            if (employee is null) return Results.NotFound(new { code = "employee_not_active" });
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var now = DateTimeOffset.UtcNow;
            var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == device.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct);
            var action = request.Action.Trim().ToLowerInvariant();
            var performedAction = action;
            switch (action)
            {
                case "clock_in":
                case "clock-in":
                case "in":
                    if (entry is null)
                    {
                        entry = new AttendanceEntry { TenantId = device.TenantId, EmployeeId = employee.Id, StartedAt = now, TimeClockDeviceId = device.Id, Source = "TimeClock" };
                        db.AttendanceEntries.Add(entry);
                    }
                    else
                    {
                        if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return Results.Conflict(new { code = "break_must_be_ended_first", message = "Bitte zuerst die Pause beenden." });
                        if ((now - entry.StartedAt).TotalSeconds < 60) { entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now; db.AttendanceEntries.Remove(entry); }
                        else { entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now; }
                        performedAction = "clock_out";
                    }
                    break;
                case "break_start":
                case "break-start":
                case "pause":
                    if (entry is null) return Results.Conflict(new { code = "not_clocked_in" });
                    if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return Results.Conflict(new { code = "break_already_open" });
                    var newBreak = new BreakEntry { TenantId = device.TenantId, AttendanceEntryId = entry.Id, StartedAt = now };
                    entry.Breaks.Add(newBreak); db.BreakEntries.Add(newBreak); break;
                case "break_end":
                case "break-end":
                    if (entry is null) return Results.Conflict(new { code = "not_clocked_in" });
                    var openBreak = entry.Breaks.SingleOrDefault(x => x.Status == BreakStatus.Open); if (openBreak is null) return Results.Conflict(new { code = "no_open_break" });
                    if ((now - openBreak.StartedAt).TotalSeconds < 60) { entry.Breaks.Remove(openBreak); db.BreakEntries.Remove(openBreak); }
                    else { openBreak.EndedAt = now; openBreak.Status = BreakStatus.Closed; openBreak.UpdatedAt = now; }
                    break;
                case "clock_out":
                case "clock-out":
                case "out":
                    if (entry is null) return Results.Conflict(new { code = "not_clocked_in" });
                    if (entry.Breaks.Any(x => x.Status == BreakStatus.Open)) return Results.Conflict(new { code = "break_must_be_ended_first", message = "Bitte zuerst die Pause beenden." });
                    if ((now - entry.StartedAt).TotalSeconds < 60) { entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now; db.AttendanceEntries.Remove(entry); }
                    else { entry.EndedAt = now; entry.Status = AttendanceStatus.Closed; entry.UpdatedAt = now; }
                    break;
                default: return Results.BadRequest(new { code = "invalid_action", allowed = new[] { "clock_in", "break_start", "break_end", "clock_out" } });
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            await BroadcastTenant(app, device.TenantId, "attendanceChanged", new { employeeId = employee.Id, action = performedAction });
            var current = entry.Status == AttendanceStatus.Closed ? null : entry;
            return Results.Ok(TimeClockResponse.From(employee, current, entry, device.Name, performedAction, now));
        }).WithTags("Local Time Clock");

        var api = app.MapGroup("/api/v1").RequireAuthorization();
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization();
        admin.MapPost("/time-clock/devices/provision", async (TimeClockProvisionRequest request, ITenantContext tenant, WorkshopDbContext db, TimeClockProvisioningService provisioning, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            try
            {
                var device = await provisioning.ApproveAsync(request, tenant, ct);
                return Results.Ok(new { device.Id, device.DeviceId, device.HardwareId, device.Name, device.DeviceType, status = device.DeviceStatus.ToString() });
            }
            catch (RfidAssignmentException ex) { return ex.Code == "hardware_id_already_assigned" ? Results.Conflict(new { code = ex.Code }) : Results.BadRequest(new { code = ex.Code }); }
        }).WithTags("Time Clock Provisioning");
        admin.MapDelete("/time-clock/devices/{id:guid}", async (Guid id, [FromBody] DeviceRemovalRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            if (!string.Equals(request.Confirmation, "ENTFERNEN", StringComparison.Ordinal)) return Results.BadRequest(new { code = "removal_confirmation_required" });
            if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized();
            var device = await db.TimeClockDevices.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (device is null) return Results.NotFound(new { code = "device_not_found" });
            var now = DateTimeOffset.UtcNow;
            device.DeviceStatus = TimeClockDeviceStatus.Disabled;
            device.IsActive = false;
            device.DeviceTokenHash = null;
            device.UpdatedAt = now;
            await db.RfidAssignmentSessions.Where(x => x.TenantId == tenantId && x.TimeClockDeviceId == id && x.Status == RfidAssignmentStatus.Waiting).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, RfidAssignmentStatus.Cancelled).SetProperty(x => x.CancelledAt, now).SetProperty(x => x.Outcome, "device_removed").SetProperty(x => x.UpdatedAt, now), ct);
            db.TimeClockProvisioningAudits.Add(new TimeClockProvisioningAudit { TenantId = tenantId, HardwareIdHash = TimeClockProvisioningValues.Hash(device.HardwareId), Action = "removed", ActorUserId = userId, DeviceId = device.Id, Outcome = "disabled_and_token_revoked", OccurredAt = now });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).WithTags("Time Clock Provisioning");
        admin.MapPost("/employees/{employeeId:guid}/rfid-assignment/start", async (Guid employeeId, RfidAssignmentStartRequest request, ITenantContext tenant, WorkshopDbContext db, RfidAssignmentService assignments, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            try { return Results.Ok(await assignments.StartAsync(employeeId, request.DeviceId, tenant, ct)); }
            catch (RfidAssignmentException ex) { return ex.Code is "employee_not_found" or "device_not_found" ? Results.NotFound(new { code = ex.Code }) : Results.Conflict(new { code = ex.Code }); }
        }).WithTags("RFID Assignment");
        admin.MapGet("/rfid-assignment/{sessionId:guid}", async (Guid sessionId, ITenantContext tenant, WorkshopDbContext db, RfidAssignmentService assignments, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var result = await assignments.GetAsync(sessionId, tenant, ct); return result is null ? Results.NotFound(new { code = "assignment_not_found" }) : Results.Ok(result);
        }).WithTags("RFID Assignment");
        admin.MapDelete("/rfid-assignment/{sessionId:guid}", async (Guid sessionId, ITenantContext tenant, WorkshopDbContext db, RfidAssignmentService assignments, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            return await assignments.CancelAsync(sessionId, tenant, ct) ? Results.NoContent() : Results.NotFound(new { code = "assignment_not_found" });
        }).WithTags("RFID Assignment");

        api.MapGet("/time-clock/firmware", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var releases = await db.TimeClockFirmwares.AsNoTracking().Where(x => x.TenantId == tenant.TenantId).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
            return Results.Ok(releases.Select(FirmwareDto.From));
        }).WithTags("Time Clock Firmware");
        api.MapPost("/time-clock/firmware", async (HttpRequest request, ITenantContext tenant, WorkshopDbContext db, FirmwareStorageService storage, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            if (!request.HasFormContentType) return Results.BadRequest(new { code = "multipart_form_required" });
            var form = await request.ReadFormAsync(ct); var file = form.Files.GetFile("file"); var version = form["version"].ToString().Trim(); var deviceType = form["deviceType"].ToString().Trim(); var hardwareRevision = form["hardwareRevision"].ToString().Trim();
            if (file is null || string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(deviceType)) return Results.BadRequest(new { code = "firmware_file_version_and_device_type_required" });
            if (!FirmwareVersion.TryParse(version, out var parsedVersion)) return Results.BadRequest(new { code = "invalid_firmware_version" });
            if (await db.TimeClockFirmwares.AnyAsync(x => x.TenantId == tenant.TenantId && x.Version == parsedVersion!.ToString() && x.DeviceType == deviceType && x.HardwareRevision == (string.IsNullOrWhiteSpace(hardwareRevision) ? null : hardwareRevision), ct)) return Results.Conflict(new { code = "firmware_version_exists" });
            FirmwareFileResult stored;
            try { stored = await storage.SaveAsync(file, ct); } catch (FirmwareValidationException ex) { return Results.BadRequest(new { code = ex.Code }); }
            var release = new TimeClockFirmware { TenantId = tenant.TenantId!.Value, Version = parsedVersion!.ToString(), DeviceType = deviceType, HardwareRevision = string.IsNullOrWhiteSpace(hardwareRevision) ? null : hardwareRevision, FilePath = stored.RelativePath, FileSize = stored.FileSize, Sha256 = stored.Sha256, ReleaseNotes = form["releaseNotes"].ToString().Trim(), Signature = form["signature"].ToString().Trim(), SignatureAlgorithm = form["signatureAlgorithm"].ToString().Trim(), SigningKeyId = form["signingKeyId"].ToString().Trim() };
            db.TimeClockFirmwares.Add(release);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { storage.Delete(stored.RelativePath); return Results.Conflict(new { code = "firmware_version_exists" }); }
            return Results.Created($"/api/v1/time-clock/firmware/{release.Id}", FirmwareDto.From(release));
        }).WithTags("Time Clock Firmware");
        api.MapPost("/time-clock/firmware/{id:guid}/publish", async (Guid id, FirmwarePublicationRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var release = await db.TimeClockFirmwares.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (release is null) return Results.NotFound(new { code = "firmware_not_found" });
            release.IsPublished = request.Published; release.PublishedAt = request.Published ? DateTimeOffset.UtcNow : null; if (!request.Published) release.IsActive = false; release.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Ok(FirmwareDto.From(release));
        }).WithTags("Time Clock Firmware");
        api.MapPost("/time-clock/firmware/{id:guid}/activate", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var release = await db.TimeClockFirmwares.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (release is null) return Results.NotFound(new { code = "firmware_not_found" }); if (!release.IsPublished) return Results.Conflict(new { code = "firmware_must_be_published" });
            await db.TimeClockFirmwares.Where(x => x.TenantId == tenant.TenantId && x.DeviceType == release.DeviceType && x.HardwareRevision == release.HardwareRevision).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsActive, false).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct); release.IsActive = true; release.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Ok(FirmwareDto.From(release));
        }).WithTags("Time Clock Firmware");
        api.MapDelete("/time-clock/firmware/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, FirmwareStorageService storage, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var release = await db.TimeClockFirmwares.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (release is null) return Results.NotFound(new { code = "firmware_not_found" }); if (release.IsPublished || release.IsActive) return Results.Conflict(new { code = "published_firmware_cannot_be_deleted" });
            db.TimeClockFirmwares.Remove(release); await db.SaveChangesAsync(ct); storage.Delete(release.FilePath); return Results.NoContent();
        }).WithTags("Time Clock Firmware");
        api.MapGet("/time-clock/devices", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            return Results.Ok(await db.TimeClockDevices.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.DeviceStatus != TimeClockDeviceStatus.Disabled).OrderBy(x => x.Name).Select(x => new TimeClockDeviceDto(x.Id, x.DeviceId, x.Name, x.HardwareId, x.DeviceStatus, x.DeviceType, x.HardwareRevision, x.FirmwareVersion, x.LastSeenAt, x.UpdateStatus, x.LastUpdateError, x.LastProcessedSequence, x.OfflineSnapshotVersion, x.IsActive)).ToListAsync(ct));
        }).WithTags("Local Time Clock");
        api.MapGet("/time-clock/sync/conflicts", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var conflicts = await db.TimeClockSyncEvents.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.IsBlocking && (x.Status == TimeClockSyncStatus.Conflict || x.Status == TimeClockSyncStatus.Rejected)).OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.EventId, x.DeviceId, x.Sequence, x.Action, x.OccurredAtUtc, x.ReceivedAtUtc, x.Status, x.ReasonCode, x.Message, x.ServerStatus, x.EmployeeId, x.CreatedAt }).ToListAsync(ct);
            return Results.Ok(conflicts);
        }).WithTags("Local Time Clock");
        api.MapPost("/time-clock/sync/conflicts/{id:guid}/resolve", async (Guid id, TimeClockConflictResolutionRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            if (!string.Equals(request.Action, "skip", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { code = "unsupported_resolution", allowed = new[] { "skip" } });
            var syncEvent = await db.TimeClockSyncEvents.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId && x.IsBlocking, ct);
            if (syncEvent is null) return Results.NotFound(new { code = "sync_conflict_not_found" });
            var device = await db.TimeClockDevices.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.DeviceId == syncEvent.DeviceId && x.IsActive, ct);
            if (device is null) return Results.Conflict(new { code = "device_not_available" });
            if (device.LastProcessedSequence is long last && syncEvent.Sequence != last + 1) return Results.Conflict(new { code = "conflict_not_next_in_sequence", expectedSequence = last + 1 });
            device.LastProcessedSequence = syncEvent.Sequence; device.UpdatedAt = DateTimeOffset.UtcNow;
            syncEvent.Status = TimeClockSyncStatus.Resolved; syncEvent.IsBlocking = false; syncEvent.ReasonCode = "admin_skipped"; syncEvent.Message = string.IsNullOrWhiteSpace(request.Note) ? "Administratively skipped without applying attendance." : request.Note.Trim(); syncEvent.ResolvedAtUtc = DateTimeOffset.UtcNow; syncEvent.ResolvedByUserId = tenant.UserId; syncEvent.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { syncEvent.Id, status = "resolved", device.LastProcessedSequence });
        }).WithTags("Local Time Clock");

        api.MapGet("/employees", async (ITenantContext tenant, WorkshopDbContext db, string? search, EmploymentStatus? status, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || !await HasPermissionAsync(tenant, db, "employees.read", ct)) return Results.Forbid();
            var canManage = await HasPermissionAsync(tenant, db, "employees.manage", ct);
            var query = db.Employees.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);
            if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => (x.FirstName + " " + x.LastName).ToLower().Contains(search.ToLower()) || x.EmployeeNumber.ToLower().Contains(search.ToLower()));
            if (status is EmploymentStatus selectedStatus) query = query.Where(x => x.Status == selectedStatus);
            return Results.Ok(await query.OrderBy(x => x.LastName).Select(x => new EmployeeDto(x.Id, x.UserId, x.EmployeeNumber, x.FirstName, x.LastName, x.Phone, x.JobTitle, x.Status, x.WeeklyTargetHours, x.EmploymentStartDate, x.EmploymentEndDate, x.WorkScheduleType, x.WorkScheduleHours, x.WorkingDaysMask, x.Qualifications, canManage ? x.InternalNotes : null, x.LocationId, x.Location == null ? null : x.Location.Name)).ToListAsync(ct));
        }).WithTags("Employees");
        api.MapGet("/permissions", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "admin.panel", ct)) return Results.Forbid();
            return Results.Ok(await db.Permissions.AsNoTracking().OrderBy(x => x.Code).Select(x => new PermissionDto(x.Id, x.Code, x.Description)).ToListAsync(ct));
        }).WithTags("Authorization");
        api.MapGet("/roles", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "admin.panel", ct)) return Results.Forbid();
            return Results.Ok(await db.Roles.AsNoTracking().Include(x => x.Permissions).Where(x => x.TenantId == tenant.TenantId).OrderBy(x => x.Name).Select(x => new RoleDto(x.Id, x.Name, x.Permissions.Select(p => p.Code).OrderBy(code => code).ToArray())).ToListAsync(ct));
        }).WithTags("Authorization");
        api.MapPut("/roles/{id:guid}/permissions", async (Guid id, RolePermissionsRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "admin.panel", ct)) return Results.Forbid();
            var role = await db.Roles.Include(x => x.Permissions).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (role is null) return Results.NotFound(new { code = "role_not_found" });
            if (role.Name == "Owner / Administrator") return Results.Conflict(new { code = "owner_permissions_are_fixed" });
            var permissions = await db.Permissions.Where(x => request.PermissionCodes.Contains(x.Code)).ToListAsync(ct);
            if (permissions.Count != request.PermissionCodes.Distinct(StringComparer.OrdinalIgnoreCase).Count()) return Results.BadRequest(new { code = "unknown_permission" });
            role.Permissions.Clear(); foreach (var permission in permissions) role.Permissions.Add(permission);
            await db.SaveChangesAsync(ct); return Results.Ok(new RoleDto(role.Id, role.Name, role.Permissions.Select(x => x.Code).OrderBy(x => x).ToArray()));
        }).WithTags("Authorization");
        api.MapPost("/employees", async (CreateEmployeeRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || tenant.UserId is null) return Results.Unauthorized();
            if (!await HasPermissionAsync(tenant, db, "employees.manage", ct)) return Results.Forbid();
            if (!ValidEmployeeFields(request.FirstName, request.LastName, request.EmployeeNumber, request.Phone, request.JobTitle, request.Qualifications, request.InternalNotes, request.WeeklyTargetHours, request.WorkScheduleHours, request.WorkingDaysMask, request.EmploymentStartDate, request.EmploymentEndDate, request.Status, request.WorkScheduleType)) return Results.BadRequest(new { code = "invalid_employee_data" });
            if (!await db.Users.AnyAsync(x => x.Id == request.UserId && x.IsActive, ct) || !await db.Memberships.AnyAsync(x => x.UserId == request.UserId && x.TenantId == tenant.TenantId && x.IsActive, ct)) return Results.BadRequest(new { code = "active_tenant_membership_required" });
            if (request.LocationId is Guid locationId && !await db.Locations.AnyAsync(x => x.Id == locationId && x.TenantId == tenant.TenantId, ct)) return Results.BadRequest(new { code = "location_not_found" });
            if (await db.Employees.AnyAsync(x => x.TenantId == tenant.TenantId && (x.EmployeeNumber == request.EmployeeNumber || x.UserId == request.UserId), ct)) return Results.Conflict(new { code = "employee_exists" });
            var employee = new Employee { TenantId = tenant.TenantId.Value, UserId = request.UserId, LocationId = request.LocationId, EmployeeNumber = request.EmployeeNumber.Trim(), FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), Phone = CleanOptional(request.Phone), JobTitle = CleanOptional(request.JobTitle), Status = request.Status ?? EmploymentStatus.Active, EmploymentStartDate = request.EmploymentStartDate ?? DateOnly.FromDateTime(DateTime.UtcNow), EmploymentEndDate = request.EmploymentEndDate, WeeklyTargetHours = request.WeeklyTargetHours ?? 40, WorkScheduleType = request.WorkScheduleType ?? WorkScheduleType.Weekly, WorkScheduleHours = request.WorkScheduleHours ?? request.WeeklyTargetHours ?? 40, WorkingDaysMask = request.WorkingDaysMask ?? 31, Qualifications = CleanOptional(request.Qualifications), InternalNotes = CleanOptional(request.InternalNotes) };
            db.Employees.Add(employee); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/employees/{employee.Id}", EmployeeDto.From(employee, true));
        }).WithTags("Employees");
        api.MapPost("/employees/with-account", async (CreateEmployeeAccountRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || tenant.UserId is null) return Results.Unauthorized();
            if (!await HasPermissionAsync(tenant, db, "employees.manage", ct)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 12 || !ValidEmployeeFields(request.FirstName, request.LastName, request.EmployeeNumber, request.Phone, request.JobTitle, request.Qualifications, request.InternalNotes, request.WeeklyTargetHours, request.WorkScheduleHours, request.WorkingDaysMask, request.EmploymentStartDate, request.EmploymentEndDate, request.Status, request.WorkScheduleType)) return Results.BadRequest(new { code = "invalid_employee_data" });
            if (request.LocationId is Guid locationId && !await db.Locations.AnyAsync(x => x.Id == locationId && x.TenantId == tenant.TenantId, ct)) return Results.BadRequest(new { code = "location_not_found" });
            var email = request.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(x => x.Email == email, ct)) return Results.Conflict(new { code = "email_exists" });
            if (await db.Employees.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeNumber == request.EmployeeNumber, ct)) return Results.Conflict(new { code = "employee_number_exists" });
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var user = new User { Email = email, DisplayName = $"{request.FirstName.Trim()} {request.LastName.Trim()}", PasswordHash = PasswordService.Hash(request.Password) };
            var membership = new Membership { TenantId = tenant.TenantId.Value, UserId = user.Id, LocationId = request.LocationId, EmployeeNumber = request.EmployeeNumber.Trim() };
            var role = await db.Roles.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.Name == request.Role, ct) ?? new Role { TenantId = tenant.TenantId.Value, Name = string.IsNullOrWhiteSpace(request.Role) ? "Mechanic" : request.Role };
            var employee = new Employee { TenantId = tenant.TenantId.Value, UserId = user.Id, LocationId = request.LocationId, EmployeeNumber = request.EmployeeNumber.Trim(), FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), Phone = CleanOptional(request.Phone), JobTitle = CleanOptional(request.JobTitle), Status = request.Status ?? EmploymentStatus.Active, EmploymentStartDate = request.EmploymentStartDate ?? DateOnly.FromDateTime(DateTime.UtcNow), EmploymentEndDate = request.EmploymentEndDate, WeeklyTargetHours = request.WeeklyTargetHours ?? 40, WorkScheduleType = request.WorkScheduleType ?? WorkScheduleType.Weekly, WorkScheduleHours = request.WorkScheduleHours ?? request.WeeklyTargetHours ?? 40, WorkingDaysMask = request.WorkingDaysMask ?? 31, Qualifications = CleanOptional(request.Qualifications), InternalNotes = CleanOptional(request.InternalNotes) };
            membership.Roles.Add(role); db.AddRange(user, membership, employee); if (role.Id != Guid.Empty && role.TenantId == tenant.TenantId && db.Entry(role).State == EntityState.Detached) db.Roles.Add(role); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            return Results.Created($"/api/v1/employees/{employee.Id}", EmployeeDto.From(employee, true));
        }).WithTags("Employees");
        api.MapPost("/time-clock/devices", async (TimeClockDeviceRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.HardwareId)) return Results.BadRequest(new { code = "device_name_and_hardware_id_required" });
            string hardwareId; try { hardwareId = TimeClockProvisioningValues.NormalizeHardwareId(request.HardwareId); } catch { return Results.BadRequest(new { code = "invalid_hardware_id" }); }
            if (await db.TimeClockDevices.AnyAsync(x => x.HardwareId == hardwareId, ct)) return Results.Conflict(new { code = "hardware_id_already_assigned" });
            var device = new TimeClockDevice { TenantId = tenant.TenantId.Value, Name = request.Name.Trim(), ApiKeyHash = TimeClockProvisioningValues.HashToken(Guid.NewGuid().ToString("N")), HardwareId = hardwareId, LocationId = request.LocationId, DeviceId = $"clock-{Guid.NewGuid():N}", DeviceType = string.IsNullOrWhiteSpace(request.DeviceType) ? "ESP32" : request.DeviceType.Trim(), DeviceStatus = TimeClockDeviceStatus.Pending, FirmwareVersion = "0.0.0" };
            db.TimeClockDevices.Add(device); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/time-clock/devices/{device.Id}", new { device.Id, device.Name, device.IsActive });
        }).WithTags("Local Time Clock");
        api.MapPost("/time-clock/cards", async (RfidCardRequest request, ITenantContext tenant, WorkshopDbContext db, TimeClockCardKeyProtection protection, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || string.IsNullOrWhiteSpace(request.CardKey)) return Results.BadRequest(new { code = "card_key_required" });
            if (!await db.Employees.AnyAsync(x => x.Id == request.EmployeeId && x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active, ct)) return Results.NotFound(new { code = "employee_not_found" });
            string cardKey;
            try { cardKey = CardKeyNormalization.Normalize(request.CardKey); } catch { return Results.BadRequest(new { code = "invalid_card_uid" }); }
            var cardKeyHash = CardKeyNormalization.Hash(cardKey);
            var existing = await db.EmployeeRfidCards.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.CardKeyHash == cardKeyHash, ct);
            if (existing is not null)
            {
                if (existing.EmployeeId == request.EmployeeId && string.IsNullOrWhiteSpace(existing.CardKeyCiphertext))
                {
                    existing.CardKeyCiphertext = protection.Protect(cardKey); existing.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct);
                    return Results.Ok(new { existing.Id, existing.EmployeeId, existing.Label, existing.IsActive, migrated = true });
                }
                return Results.Conflict(new { code = "rfid_card_exists", message = existing.EmployeeId == request.EmployeeId ? "Diese RFID-Karte ist für diesen Mitarbeiter bereits registriert." : "Diese RFID-Karte ist bereits einem anderen Mitarbeiter zugeordnet." });
            }
            var card = new EmployeeRfidCard { TenantId = tenant.TenantId.Value, EmployeeId = request.EmployeeId, CardKeyHash = cardKeyHash, CardKeyCiphertext = protection.Protect(cardKey), Label = request.Label };
            db.EmployeeRfidCards.Add(card);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Results.Conflict(new { code = "rfid_card_exists", message = "Diese RFID-Karte ist bereits registriert." }); }
            return Results.Created($"/api/v1/time-clock/cards/{card.Id}", new { card.Id, card.EmployeeId, card.Label, card.IsActive });
        }).WithTags("Local Time Clock");
        api.MapGet("/time-clock/cards", async (Guid employeeId, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null) return Results.Unauthorized();
            var cards = await db.EmployeeRfidCards.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employeeId).OrderByDescending(x => x.CreatedAt).Select(x => new RfidCardDto(x.Id, x.EmployeeId, x.Label, x.IsActive, x.CreatedAt)).ToListAsync(ct);
            return Results.Ok(cards);
        }).WithTags("Local Time Clock");
        api.MapDelete("/time-clock/cards/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await IsFirmwareAdminAsync(tenant, db, ct)) return Results.Forbid();
            var card = await db.EmployeeRfidCards.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (card is null) return Results.NotFound(new { code = "rfid_card_not_found" });
            var cardHash = card.CardKeyHash;
            db.EmployeeRfidCards.Remove(card);
            var device = await db.TimeClockDevices.Where(x => x.TenantId == tenant.TenantId && x.IsActive).OrderBy(x => x.Name).FirstOrDefaultAsync(ct);
            if (device is not null) { device.OfflineSnapshotHash = null; device.OfflineSnapshotVersion++; device.UpdatedAt = DateTimeOffset.UtcNow; db.RfidAssignmentAudits.Add(new RfidAssignmentAudit { TenantId = tenant.TenantId!.Value, TimeClockDeviceId = device.Id, EmployeeId = card.EmployeeId, ActorUserId = tenant.UserId, Action = "deleted", CardKeyHash = cardHash, Outcome = "removed", OccurredAt = DateTimeOffset.UtcNow }); }
            await db.SaveChangesAsync(ct); return Results.NoContent();
        }).WithTags("Local Time Clock");
        api.MapGet("/employees/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "employees.read", ct)) return Results.Forbid();
            var canManage = await HasPermissionAsync(tenant, db, "employees.manage", ct);
            var employee = await db.Employees.AsNoTracking().Include(x => x.Location).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            return employee is null ? Results.NotFound() : Results.Ok(EmployeeDto.From(employee, canManage));
        }).WithTags("Employees");
        api.MapPatch("/employees/{id:guid}", async (Guid id, UpdateEmployeeRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "employees.manage", ct)) return Results.Forbid();
            var employee = await db.Employees.Include(x => x.Location).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (employee is null) return Results.NotFound();
            if (request.FirstName is not null && (string.IsNullOrWhiteSpace(request.FirstName) || request.FirstName.Length > 100) || request.LastName is not null && (string.IsNullOrWhiteSpace(request.LastName) || request.LastName.Length > 100) || request.EmployeeNumber is not null && (string.IsNullOrWhiteSpace(request.EmployeeNumber) || request.EmployeeNumber.Length > 50)) return Results.BadRequest(new { code = "invalid_employee_data" });
            if (!TryOptionalString(request.Phone, 50, out var phone, out var phonePresent) || !TryOptionalString(request.JobTitle, 100, out var jobTitle, out var jobTitlePresent) || !TryOptionalString(request.Qualifications, 4000, out var qualifications, out var qualificationsPresent) || !TryOptionalString(request.InternalNotes, 4000, out var internalNotes, out var notesPresent) || !TryOptionalGuid(request.LocationId, out var locationId, out var locationPresent) || !TryOptionalDate(request.EmploymentEndDate, out var employmentEndDate, out var endDatePresent)) return Results.BadRequest(new { code = "invalid_employee_data" });
            if (request.WeeklyTargetHours is decimal weekly && (weekly < 0 || weekly > 168) || request.WorkScheduleHours is decimal schedule && (schedule < 0 || schedule > 744) || request.WorkingDaysMask is int days && (days < 0 || days > 127) || request.Status is EmploymentStatus st && !Enum.IsDefined(st) || request.WorkScheduleType is WorkScheduleType scheduleType && !Enum.IsDefined(scheduleType) || endDatePresent && employmentEndDate is DateOnly end && end < (request.EmploymentStartDate ?? employee.EmploymentStartDate)) return Results.BadRequest(new { code = "invalid_employee_data" });
            Location? updatedLocation = null;
            Membership? employeeMembership = null;
            if (locationPresent)
            {
                if (locationId is Guid loc)
                {
                    updatedLocation = await db.Locations.SingleOrDefaultAsync(x => x.Id == loc && x.TenantId == tenant.TenantId, ct);
                    if (updatedLocation is null) return Results.BadRequest(new { code = "location_not_found" });
                }
                var activeMemberships = await db.Memberships.Where(x => x.UserId == employee.UserId && x.TenantId == tenant.TenantId && x.IsActive).ToListAsync(ct);
                if (activeMemberships.Count != 1) return Results.Conflict(new { code = "employee_active_membership_not_unique", message = "Für diesen Mitarbeiter muss genau eine aktive Membership im aktuellen Tenant vorhanden sein, bevor der Standort geändert werden kann." });
                employeeMembership = activeMemberships[0];
            }
            if (request.EmployeeNumber is not null && await db.Employees.AnyAsync(x => x.TenantId == tenant.TenantId && x.Id != id && x.EmployeeNumber == request.EmployeeNumber.Trim(), ct)) return Results.Conflict(new { code = "employee_number_exists" });
            employee.FirstName = request.FirstName?.Trim() ?? employee.FirstName; employee.LastName = request.LastName?.Trim() ?? employee.LastName; employee.EmployeeNumber = request.EmployeeNumber?.Trim() ?? employee.EmployeeNumber; if (phonePresent) employee.Phone = phone; if (jobTitlePresent) employee.JobTitle = jobTitle; employee.Status = request.Status ?? employee.Status; if (locationPresent) { employee.LocationId = locationId; employee.Location = updatedLocation; employeeMembership!.LocationId = locationId; } employee.WeeklyTargetHours = request.WeeklyTargetHours ?? employee.WeeklyTargetHours; employee.WorkScheduleType = request.WorkScheduleType ?? employee.WorkScheduleType; employee.WorkScheduleHours = request.WorkScheduleHours ?? employee.WorkScheduleHours; employee.WorkingDaysMask = request.WorkingDaysMask ?? employee.WorkingDaysMask; employee.EmploymentStartDate = request.EmploymentStartDate ?? employee.EmploymentStartDate; if (endDatePresent) employee.EmploymentEndDate = employmentEndDate; if (qualificationsPresent) employee.Qualifications = qualifications; if (notesPresent) employee.InternalNotes = internalNotes; employee.UpdatedAt = DateTimeOffset.UtcNow;
            var user = await db.Users.SingleOrDefaultAsync(x => x.Id == employee.UserId, ct); if (user is not null && request.FirstName is not null || user is not null && request.LastName is not null) user!.DisplayName = $"{employee.FirstName} {employee.LastName}".Trim();
            await db.SaveChangesAsync(ct); return Results.Ok(EmployeeDto.From(employee, true));
        }).WithTags("Employees");
        api.MapDelete("/employees/{id:guid}", async (Guid id, [FromBody] DeleteEmployeeRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "employees.manage", ct)) return Results.Forbid();
            if (!string.Equals(request.Confirmation, "MITARBEITER LÖSCHEN", StringComparison.Ordinal)) return Results.BadRequest(new { code = "delete_confirmation_required", message = "Bitte die Bestätigung exakt eingeben." });
            var employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (employee is null) return Results.NotFound(new { code = "employee_not_found" });
            var hasHistory = await db.AttendanceEntries.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.WorkSessions.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.WorkOrderAssignments.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.OperationAssignments.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.TaskAssignments.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.LeaveRequests.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.RfidAssignmentSessions.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct) || await db.RfidAssignmentAudits.AnyAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == id, ct);
            if (hasHistory) return Results.Conflict(new { code = "employee_has_history", message = "Dieser Mitarbeiter hat bereits Arbeitszeiten, Aufträge oder andere Historie. Bitte deaktivieren statt löschen, damit Nachweise erhalten bleiben.", archiveInstead = true });
            var cards = await db.EmployeeRfidCards.Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == id).ToListAsync(ct); db.EmployeeRfidCards.RemoveRange(cards);
            var memberships = await db.Memberships.Where(x => x.TenantId == tenant.TenantId && x.UserId == employee.UserId).ToListAsync(ct); db.Memberships.RemoveRange(memberships);
            db.Employees.Remove(employee); var user = await db.Users.SingleOrDefaultAsync(x => x.Id == employee.UserId, ct); if (user is not null && !await db.Memberships.AnyAsync(x => x.UserId == user.Id, ct)) db.Users.Remove(user);
            await db.SaveChangesAsync(ct); return Results.NoContent();
        }).WithTags("Employees");

        api.MapGet("/leave", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var canManage = await HasPermissionAsync(tenant, db, "attendance.manage", ct);
            var employee = canManage ? null : await CurrentEmployee(db, tenant, ct);
            if (!canManage && employee is null) return Results.Forbid();
            var query = db.LeaveRequests.AsNoTracking().Include(x => x.Employee).Where(x => x.TenantId == tenantId);
            query = canManage ? query.Where(x => employeeId == null || x.EmployeeId == employeeId) : query.Where(x => x.EmployeeId == employee!.Id);
            if (from is DateOnly start) query = query.Where(x => x.EndDate >= start);
            if (to is DateOnly end) query = query.Where(x => x.StartDate <= end);
            var items = await query.OrderByDescending(x => x.StartDate).ToListAsync(ct);
            return Results.Ok(items.Select(LeaveDto.From));
        }).WithTags("Leave");
        api.MapPost("/leave/requests", async (LeaveCreateRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized();
            if (request.EndDate < request.StartDate) return Results.BadRequest(new { code = "invalid_leave_range" });
            var canManage = await HasPermissionAsync(tenant, db, "attendance.manage", ct);
            var current = await CurrentEmployee(db, tenant, ct);
            var employeeId = canManage ? request.EmployeeId : current?.Id;
            if (employeeId is not Guid targetEmployeeId) return Results.Forbid();
            if (!canManage && request.EmployeeId is not null && request.EmployeeId != targetEmployeeId) return Results.Forbid();
            var overlap = await db.LeaveRequests.AnyAsync(x => x.TenantId == tenantId && x.EmployeeId == targetEmployeeId && x.Status != LeaveRequestStatus.Rejected && x.Status != LeaveRequestStatus.Cancelled && x.StartDate <= request.EndDate && x.EndDate >= request.StartDate, ct);
            if (overlap) return Results.Conflict(new { code = "leave_overlap" });
            if (request.HoursPerDay is < 0 or > 24) return Results.BadRequest(new { code = "invalid_leave_hours" });
            var item = new LeaveRequest { TenantId = tenantId, EmployeeId = targetEmployeeId, StartDate = request.StartDate, EndDate = request.EndDate, Type = request.Type, HoursPerDay = request.HoursPerDay, Note = request.Note?.Trim(), RequestedByUserId = userId, Status = canManage && request.ApproveImmediately ? LeaveRequestStatus.Approved : LeaveRequestStatus.Pending, ReviewedByUserId = canManage && request.ApproveImmediately ? userId : null, ReviewedAt = canManage && request.ApproveImmediately ? DateTimeOffset.UtcNow : null };
            db.LeaveRequests.Add(item); await db.SaveChangesAsync(ct);
            await db.Entry(item).Reference(x => x.Employee).LoadAsync(ct);
            return Results.Created($"/api/v1/leave/{item.Id}", LeaveDto.From(item));
        }).WithTags("Leave");
        api.MapPatch("/leave/{id:guid}/decision", async (Guid id, LeaveDecisionRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "attendance.manage", ct)) return Results.Forbid();
            if (!Enum.TryParse<LeaveRequestStatus>(request.Status, true, out var status) || status is LeaveRequestStatus.Pending) return Results.BadRequest(new { code = "invalid_leave_status" });
            var item = await db.LeaveRequests.Include(x => x.Employee).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (item is null) return Results.NotFound();
            item.Status = status; item.ReviewComment = request.Comment?.Trim(); item.ReviewedByUserId = tenant.UserId; item.ReviewedAt = DateTimeOffset.UtcNow; item.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Ok(LeaveDto.From(item));
        }).WithTags("Leave");
        api.MapDelete("/leave/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var canManage = await HasPermissionAsync(tenant, db, "attendance.manage", ct); var current = canManage ? null : await CurrentEmployee(db, tenant, ct);
            var item = await db.LeaveRequests.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && (canManage || x.EmployeeId == current!.Id), ct);
            if (item is null) return Results.NotFound(); item.Status = LeaveRequestStatus.Cancelled; item.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.NoContent();
        }).WithTags("Leave");

        api.MapGet("/attendance/current", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid();
            var entry = await db.AttendanceEntries.Include(x => x.Breaks).AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct);
            return Results.Ok(AttendanceDto.From(entry, DateTimeOffset.UtcNow));
        }).WithTags("Attendance");
        api.MapGet("/attendance/me/status", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid();
            var now = DateTimeOffset.UtcNow;
            var entry = await db.AttendanceEntries.Include(x => x.Breaks).AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct);
            return Results.Ok(AttendanceStatusDto.From(entry, now, "Europe/Berlin"));
        }).WithTags("Attendance");
        api.MapPost("/attendance/clock-in", async (AttendanceCommand command, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(command.Type) && !Enum.TryParse<AttendanceType>(command.Type, true, out _)) return Results.BadRequest(new { code = "invalid_attendance_type" });
            var type = string.IsNullOrWhiteSpace(command.Type) ? AttendanceType.Regular : Enum.Parse<AttendanceType>(command.Type, true);
            return await AttendanceCommandResult(await sender.Send(new ClockInCommand(command.DeviceTimestamp, type), ct), hub, tenant, ct);
        }).WithTags("Attendance");
        api.MapPost("/attendance/clock-out", async (AttendanceCommand command, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) => AttendanceCommandResult(await sender.Send(new ClockOutCommand(command.DeviceTimestamp), ct), hub, tenant, ct)).WithTags("Attendance");
        api.MapPost("/attendance/breaks/start", async (ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) => AttendanceCommandResult(await sender.Send(new StartBreakCommand(), ct), hub, tenant, ct)).WithTags("Attendance");
        api.MapPost("/attendance/breaks/end", async (ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) => AttendanceCommandResult(await sender.Send(new EndBreakCommand(), ct), hub, tenant, ct)).WithTags("Attendance");
        api.MapGet("/attendance/history", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid(); var start = from?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) ?? DateTime.UtcNow.AddDays(-30); var end = to?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc) ?? DateTime.UtcNow;
            var entries = await db.AttendanceEntries.Include(x => x.Breaks).AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.StartedAt >= start && x.StartedAt <= end).OrderByDescending(x => x.StartedAt).ToListAsync(ct); return Results.Ok(entries.Select(x => AttendanceDto.From(x, DateTimeOffset.UtcNow)));
        }).WithTags("Attendance");
        api.MapGet("/attendance/me/history", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, int? page, int? pageSize, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid();
            var start = new DateTimeOffset((from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30))).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var end = new DateTimeOffset((to ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc));
            var number = Math.Max(page ?? 1, 1); var size = Math.Clamp(pageSize ?? 50, 1, 100);
            var query = db.AttendanceEntries.Include(x => x.Breaks).AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.StartedAt >= start && x.StartedAt <= end);
            var total = await query.CountAsync(ct); var entries = await query.OrderByDescending(x => x.StartedAt).Skip((number - 1) * size).Take(size).ToListAsync(ct);
            return Results.Ok(new { items = entries.Select(x => AttendanceHistoryDto.From(x, DateTimeOffset.UtcNow)), page = number, pageSize = size, total });
        }).WithTags("Attendance");
        api.MapGet("/attendance/me/summary", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid();
            var now = DateTimeOffset.UtcNow; var today = DateOnly.FromDateTime(now.UtcDateTime); var weekStart = today.AddDays(-((int)today.DayOfWeek + 6) % 7); var monthStart = new DateOnly(today.Year, today.Month, 1);
            var entries = await db.AttendanceEntries.Include(x => x.Breaks).AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.StartedAt >= monthStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).ToListAsync(ct);
            static int Net(AttendanceEntry x, DateTimeOffset now) => AttendanceHistoryDto.From(x, now).NetSeconds;
            return Results.Ok(new { todayNetSeconds = entries.Where(x => DateOnly.FromDateTime(x.StartedAt.UtcDateTime) == today).Sum(x => Net(x, now)), weekNetSeconds = entries.Where(x => DateOnly.FromDateTime(x.StartedAt.UtcDateTime) >= weekStart).Sum(x => Net(x, now)), monthNetSeconds = entries.Sum(x => Net(x, now)), scheduledSeconds = (int)(employee.WeeklyTargetHours * 3600 / 5), overtimeSeconds = (int)(entries.Where(x => DateOnly.FromDateTime(x.StartedAt.UtcDateTime) >= weekStart).Sum(x => Net(x, now)) - employee.WeeklyTargetHours * 3600 / 5), breakSeconds = entries.Sum(x => AttendanceHistoryDto.From(x, now).BreakSeconds) });
        }).WithTags("Attendance");
        api.MapPost("/attendance/me/corrections", async (AttendanceCorrectionRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null || tenant.UserId is null) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Reason)) return Results.BadRequest(new { code = "reason_required" });
            var entry = await db.AttendanceEntries.SingleOrDefaultAsync(x => x.Id == request.AttendanceEntryId && x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id, ct); if (entry is null) return Results.NotFound();
            var adjustment = new AttendanceAdjustment { TenantId = tenant.TenantId!.Value, AttendanceEntryId = entry.Id, RequestedByUserId = tenant.UserId.Value, RequiredReason = request.Reason.Trim(), RequestedValues = JsonSerializer.Serialize(new { request.StartedAt, request.EndedAt, request.Breaks }) };
            db.AttendanceAdjustments.Add(adjustment); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/attendance/me/corrections/{adjustment.Id}", new { adjustment.Id, adjustment.Status, adjustment.CreatedAt });
        }).WithTags("Attendance");
        api.MapPut("/attendance/{id:guid}", async (Guid id, AttendanceCorrectionUpdateRequest request, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) =>
        {
            var result = await sender.Send(new CorrectAttendanceCommand(id, request.StartedAt, request.EndedAt, request.Breaks ?? [], request.Reason), ct);
            if (result.StatusCode == 200 && tenant.TenantId is Guid tenantId)
                await hub.Clients.Group(tenantId.ToString()).SendAsync("attendanceChanged", new { attendanceEntryId = id, corrected = true }, ct);
            return result.StatusCode switch
            {
                200 => Results.Ok(result.Value),
                401 => Results.Unauthorized(),
                403 => Results.Forbid(),
                404 => Results.NotFound(new { code = result.Code }),
                _ => Results.BadRequest(new { code = result.Code, message = result.Message })
            };
        }).WithTags("Attendance");
        api.MapDelete("/attendance/{id:guid}", async (Guid id, [FromBody] AttendanceDeletionRequest request, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) =>
        {
            var result = await sender.Send(new DeleteAttendanceCommand(id, request.Reason), ct);
            if (result.StatusCode == 200 && tenant.TenantId is Guid tenantId)
                await hub.Clients.Group(tenantId.ToString()).SendAsync("attendanceChanged", new { attendanceEntryId = id, deleted = true }, ct);
            return result.StatusCode switch
            {
                200 => Results.NoContent(),
                401 => Results.Unauthorized(),
                403 => Results.Forbid(),
                404 => Results.NotFound(new { code = result.Code }),
                _ => Results.BadRequest(new { code = result.Code, message = result.Message })
            };
        }).WithTags("Attendance");
        api.MapGet("/attendance/live", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || !await HasPermissionAsync(tenant, db, "attendance.manage", ct)) return Results.Forbid();
            var entries = await db.AttendanceEntries.Include(x => x.Employee).Include(x => x.Breaks).AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.Status == AttendanceStatus.Open).OrderBy(x => x.StartedAt).ToListAsync(ct);
            return Results.Ok(entries.Select(x => new { employee = EmployeeDto.From(x.Employee!), attendance = AttendanceDto.From(x, DateTimeOffset.UtcNow) }));
        }).WithTags("Attendance");
        api.MapGet("/attendance/report", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || (!await HasPermissionAsync(tenant, db, "employees.attendance.read.all", ct) && !await HasPermissionAsync(tenant, db, "attendance.manage", ct))) return Results.Forbid();
            var report = await AttendanceReportService.BuildAsync(db, tenant.TenantId.Value, from, to, employeeId, ct);
            return Results.Ok(report.Employees.Select(x => new
            {
                x.EmployeeId, x.EmployeeName, x.EmployeeNumber, x.WeeklyTargetHours, x.Days,
                scheduledSeconds = x.ScheduledSeconds, grossSeconds = x.GrossSeconds,
                breakSeconds = x.BreakSeconds, netSeconds = x.NetSeconds, leaveSeconds = x.LeaveSeconds, overtimeSeconds = x.OvertimeSeconds
            }));
        }).WithTags("Attendance");
        api.MapGet("/attendance/report/details", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var canReadAll = await HasPermissionAsync(tenant, db, "employees.attendance.read.all", ct) || await HasPermissionAsync(tenant, db, "attendance.manage", ct);
            if (!canReadAll)
            {
                var ownEmployee = await CurrentEmployee(db, tenant, ct);
                if (!await HasPermissionAsync(tenant, db, "employees.attendance.read.self", ct) || ownEmployee is null || employeeId != ownEmployee.Id) return Results.Forbid();
            }
            return Results.Ok(await AttendanceReportService.BuildAsync(db, tenantId, from, to, employeeId, ct));
        }).WithTags("Attendance Reports");
        api.MapGet("/attendance/report/export/csv", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!await HasPermissionAsync(tenant, db, "employees.attendance.read.all", ct) && !await HasPermissionAsync(tenant, db, "attendance.manage", ct)) return Results.Forbid();
            var report = await AttendanceReportService.BuildAsync(db, tenantId, from, to, employeeId, ct);
            return Results.File(AttendanceReportService.ToCsv(report), "text/csv; charset=utf-8", $"anwesenheit-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.csv");
        }).WithTags("Attendance Reports");
        api.MapGet("/attendance/report/export/excel", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!await HasPermissionAsync(tenant, db, "employees.attendance.read.all", ct) && !await HasPermissionAsync(tenant, db, "attendance.manage", ct)) return Results.Forbid();
            var report = await AttendanceReportService.BuildAsync(db, tenantId, from, to, employeeId, ct);
            return Results.File(AttendanceReportService.ToExcel(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"anwesenheit-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx");
        }).WithTags("Attendance Reports");
        api.MapGet("/attendance/report/export/pdf", async (ITenantContext tenant, WorkshopDbContext db, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            if (!await HasPermissionAsync(tenant, db, "employees.attendance.read.all", ct) && !await HasPermissionAsync(tenant, db, "attendance.manage", ct)) return Results.Forbid();
            var report = await AttendanceReportService.BuildAsync(db, tenantId, from, to, employeeId, ct);
            return Results.File(AttendanceReportService.ToPdf(report), "application/pdf", $"anwesenheit-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.pdf");
        }).WithTags("Attendance Reports");

        api.MapGet("/customers", async (ITenantContext tenant, WorkshopDbContext db, string? search, int? page, int? pageSize, CancellationToken ct) =>
        {
            var size = Math.Clamp(pageSize ?? 25, 1, 100); var number = Math.Max(page ?? 1, 1); var query = db.Customers.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && !x.IsArchived); if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(x => (x.FirstName + " " + x.LastName + " " + x.CompanyName + " " + x.CustomerNumber + " " + x.Email + " " + x.Phone + " " + x.MobilePhone).ToLower().Contains(term)); } var total = await query.CountAsync(ct); var items = await query.OrderBy(x => x.LastName).Skip((number - 1) * size).Take(size).Select(CustomerDto.Projection).ToListAsync(ct); return Results.Ok(new { items, page = number, pageSize = size, total });
        }).WithTags("Customers");
        api.MapPost("/customers", async (CustomerRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.CustomerType)) return Results.BadRequest(new { code = "customer_type_required" }); var number = await NextNumber(db.Customers.Where(x => x.TenantId == tenant.TenantId).Select(x => x.CustomerNumber), "C"); var customer = new Customer { TenantId = tenant.TenantId!.Value, CustomerNumber = number, CustomerType = request.CustomerType, FirstName = request.FirstName, LastName = request.LastName, CompanyName = request.CompanyName, Email = request.Email, Phone = request.Phone, MobilePhone = request.MobilePhone, Street = request.Street, PostalCode = request.PostalCode, City = request.City, VatId = request.VatId, InternalNotes = request.InternalNotes }; db.Customers.Add(customer); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/customers/{customer.Id}", CustomerDto.From(customer));
        }).WithTags("Customers");
        api.MapGet("/customers/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var customer = await db.Customers.Include(x => x.Contacts).Include(x => x.VehicleOwnerships).ThenInclude(x => x.Vehicle).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (customer is null) return Results.NotFound();
            var orders = await db.WorkOrders.Include(x => x.Vehicle).AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.CustomerId == id).OrderByDescending(x => x.CreatedAt).Take(100).Select(x => new CustomerWorkOrderDto(x.Id, x.OrderNumber, x.Title, x.Status, x.Priority, x.ScheduledStart, x.CreatedAt, x.Vehicle!.Manufacturer + " " + x.Vehicle.Model + " " + x.Vehicle.LicensePlate)).ToListAsync(ct);
            return Results.Ok(CustomerDetailDto.From(customer, orders));
        }).WithTags("Customers");
        api.MapPatch("/customers/{id:guid}", async (Guid id, CustomerRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var customer = await db.Customers.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (customer is null) return Results.NotFound();
            customer.CustomerType = request.CustomerType; customer.FirstName = request.FirstName; customer.LastName = request.LastName; customer.CompanyName = request.CompanyName; customer.Email = request.Email; customer.Phone = request.Phone; customer.MobilePhone = request.MobilePhone; customer.Street = request.Street; customer.PostalCode = request.PostalCode; customer.City = request.City; customer.VatId = request.VatId; customer.InternalNotes = request.InternalNotes; customer.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct); return Results.Ok(CustomerDto.From(customer));
        }).WithTags("Customers");
        api.MapPost("/customers/{id:guid}/contacts", async (Guid id, CustomerContactRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.FirstName) || string.IsNullOrWhiteSpace(request.LastName)) return Results.BadRequest(new { code = "contact_name_required" });
            var customerExists = await db.Customers.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (!customerExists) return Results.NotFound();
            if (request.IsPrimary) await db.CustomerContacts.Where(x => x.TenantId == tenant.TenantId && x.CustomerId == id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsPrimary, false), ct);
            var contact = new CustomerContact { TenantId = tenant.TenantId!.Value, CustomerId = id, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), Role = request.Role, Email = request.Email, Phone = request.Phone, MobilePhone = request.MobilePhone, IsPrimary = request.IsPrimary, Notes = request.Notes };
            db.CustomerContacts.Add(contact); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/customers/{id}/contacts/{contact.Id}", CustomerContactDto.From(contact));
        }).WithTags("Customers");
        api.MapDelete("/customers/{id:guid}/contacts/{contactId:guid}", async (Guid id, Guid contactId, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var contact = await db.CustomerContacts.SingleOrDefaultAsync(x => x.Id == contactId && x.CustomerId == id && x.TenantId == tenant.TenantId, ct); if (contact is null) return Results.NotFound(); db.CustomerContacts.Remove(contact); await db.SaveChangesAsync(ct); return Results.NoContent(); }).WithTags("Customers");
        api.MapGet("/suppliers", async (ITenantContext tenant, WorkshopDbContext db, string? search, CancellationToken ct) => { var query = db.Suppliers.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && !x.IsArchived); if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Name.ToLower().Contains(search.Trim().ToLower()) || (x.SupplierNumber != null && x.SupplierNumber.ToLower().Contains(search.Trim().ToLower()))); return Results.Ok(await query.OrderBy(x => x.Name).Select(x => new SupplierDto(x.Id, x.Name, x.SupplierNumber, x.Email, x.Phone, x.City)).ToListAsync(ct)); }).WithTags("Inventory");
        api.MapPost("/suppliers", async (SupplierRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(request.Name)) return Results.BadRequest(new { code = "supplier_name_required" }); var supplier = new Supplier { TenantId = tenantId, Name = request.Name.Trim(), SupplierNumber = request.SupplierNumber?.Trim(), Email = request.Email?.Trim(), Phone = request.Phone?.Trim(), Street = request.Street?.Trim(), PostalCode = request.PostalCode?.Trim(), City = request.City?.Trim(), VatId = request.VatId?.Trim() }; db.Suppliers.Add(supplier); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/suppliers/{supplier.Id}", SupplierDto.From(supplier)); }).WithTags("Inventory");
        api.MapGet("/inventory/products", async (ITenantContext tenant, WorkshopDbContext db, string? search, string? category, CancellationToken ct) => { var query = db.Products.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.IsActive); if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(x => x.Name.ToLower().Contains(term) || x.PartNumber.ToLower().Contains(term) || (x.Barcode != null && x.Barcode.ToLower().Contains(term))); } if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category); return Results.Ok(await query.OrderBy(x => x.Name).Select(ProductDto.Projection).ToListAsync(ct)); }).WithTags("Inventory");
        api.MapPost("/inventory/products", async (ProductRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CreateProductCommand(request.PartNumber, request.SupplierPartNumber, request.Barcode, request.Name, request.Category, request.Unit, request.MinimumStock, request.PurchasePriceNet, request.SalesPriceNet, request.TaxRate, request.SupplierId), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/inventory/products/{result.Value?.Id}", result.Value), 400 => Results.BadRequest(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code }), _ => Results.Ok(result.Value) }; }).WithTags("Inventory");
        api.MapGet("/inventory/stocks", async (ITenantContext tenant, WorkshopDbContext db, Guid? locationId, bool? lowStock, CancellationToken ct) => { var query = db.InventoryStocks.AsNoTracking().Include(x => x.Product).Include(x => x.Location).Where(x => x.TenantId == tenant.TenantId); if (locationId is Guid location) query = query.Where(x => x.LocationId == location); if (lowStock == true) query = query.Where(x => x.Quantity - x.ReservedQuantity <= x.Product!.MinimumStock); return Results.Ok(await query.OrderBy(x => x.Product!.Name).Select(x => new InventoryStockDto(x.Id, x.ProductId, x.Product!.PartNumber, x.Product.Name, x.Product.Unit, x.LocationId, x.Location!.Name, x.Quantity, x.ReservedQuantity, x.Quantity - x.ReservedQuantity, x.Product.MinimumStock)).ToListAsync(ct)); }).WithTags("Inventory");
        api.MapPost("/inventory/receipts", async (InventoryReceiptRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new ReceiveInventoryCommand(request.ProductId, request.LocationId, request.Quantity, request.UnitPriceNet, request.Reference), ct); return result.StatusCode switch { 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), _ => Results.Ok(result.Value) }; }).WithTags("Inventory");
        api.MapPost("/inventory/adjustments", async (InventoryAdjustmentRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new AdjustInventoryCommand(request.ProductId, request.LocationId, request.Delta, request.Reason), ct); return result.StatusCode switch { 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.Ok(result.Value) }; }).WithTags("Inventory");

        api.MapGet("/invoices", async (ITenantContext tenant, WorkshopDbContext db, InvoiceStatus? status, PaymentStatus? paymentStatus, string? search, Guid? customerId, DateOnly? from, DateOnly? to, int? page, int? pageSize, CancellationToken ct) => { if (!await HasPermissionAsync(tenant,db,"billing.read",ct)) return Results.Forbid(); var query=db.Invoices.AsNoTracking().Where(x=>x.TenantId==tenant.TenantId&&x.Customer!=null&&x.Customer.TenantId==tenant.TenantId); if(status is not null)query=query.Where(x=>x.Status==status); if(paymentStatus is not null)query=query.Where(x=>x.PaymentStatus==paymentStatus); if(customerId is Guid cid)query=query.Where(x=>x.CustomerId==cid); if(from is DateOnly f)query=query.Where(x=>x.IssueDate>=f); if(to is DateOnly t)query=query.Where(x=>x.IssueDate<=t); if(!string.IsNullOrWhiteSpace(search)){var term=search.Trim().ToLower();query=query.Where(x=>x.InvoiceNumber.ToLower().Contains(term)||(x.Customer!.CompanyName!=null&&x.Customer.CompanyName.ToLower().Contains(term))||x.Customer!.FirstName.ToLower().Contains(term)||x.Customer.LastName.ToLower().Contains(term));} var total=await query.CountAsync(ct); var p=Math.Clamp(page??1,1,100000);var size=Math.Clamp(pageSize??25,1,100);var items=await query.OrderByDescending(x=>x.IssueDate).ThenByDescending(x=>x.CreatedAt).Skip((p-1)*size).Take(size).Select(x=>new InvoiceListDto(x.Id,x.InvoiceNumber,x.CustomerId,x.Customer!.CompanyName??(x.Customer.FirstName+" "+x.Customer.LastName),x.WorkOrderId,x.Status,x.PaymentStatus,x.IssueDate,x.DueDate,x.GrossTotal,x.PaidTotal,x.GrossTotal-x.PaidTotal)).ToListAsync(ct); return Results.Ok(new { items,total,page=p,pageSize=size }); }).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (!await HasPermissionAsync(tenant,db,"billing.read",ct)) return Results.Forbid(); var invoice = await db.Invoices.AsNoTracking().Include(x => x.Items).Include(x=>x.Payments).Include(x=>x.Customer).Include(x=>x.WorkOrder).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId && x.Customer!.TenantId==tenant.TenantId && (x.WorkOrderId==null||x.WorkOrder!.TenantId==tenant.TenantId), ct); return invoice is null ? Results.NotFound() : Results.Ok(BillingMapping.ToResponse(invoice,true)); }).WithTags("Billing");
        api.MapPost("/invoices", async (CreateInvoiceRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.manage",ct))return Results.Forbid(); var result=await sender.Send(new CreateInvoiceCommand(request.CustomerId,request.WorkOrderId,request.DueDate,request.Notes,request.Items),ct); return result.StatusCode switch {201=>Results.Created($"/api/v1/invoices/{result.Value?.Id}",result.Value),400=>Results.BadRequest(new{code=result.Code}),404=>Results.NotFound(),409=>Results.Conflict(new{code=result.Code}),_=>Results.Ok(result.Value)}; }).WithTags("Billing");
        api.MapPut("/invoices/{id:guid}", async (Guid id, UpdateInvoiceRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.manage",ct))return Results.Forbid(); var result=await sender.Send(new UpdateInvoiceCommand(id,request.DueDate,request.Notes,request.Items),ct); return result.StatusCode switch {200=>Results.Ok(result.Value),400=>Results.BadRequest(new{code=result.Code}),404=>Results.NotFound(),409=>Results.Conflict(new{code=result.Code}),_=>Results.BadRequest(new{code=result.Code})}; }).WithTags("Billing");
        api.MapPost("/invoices/from-work-order/{workOrderId:guid}", async (Guid workOrderId, CreateFromWorkOrderRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.manage",ct))return Results.Forbid(); var result = await sender.Send(new CreateFromWorkOrderCommand(workOrderId, request.DueDate, request.Notes), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/invoices/{result.Value?.Id}", result.Value), 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.Ok(result.Value) }; }).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/finalize", async (Guid id, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.manage",ct))return Results.Forbid(); var result = await sender.Send(new FinalizeInvoiceCommand(id), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/payments", async (Guid id, RegisterPaymentRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.manage",ct))return Results.Forbid(); var result = await sender.Send(new RegisterPaymentCommand(id, request.Amount, request.PaidOn, request.Method, request.Reference), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}/payments", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.read",ct))return Results.Forbid(); if(!await db.Invoices.AnyAsync(x=>x.Id==id&&x.TenantId==tenant.TenantId,ct))return Results.NotFound(); var payments=await db.Payments.AsNoTracking().Where(x=>x.InvoiceId==id&&x.TenantId==tenant.TenantId).OrderByDescending(x=>x.PaidOn).ThenByDescending(x=>x.CreatedAt).Select(x=>new PaymentResponse(x.Id,x.Amount,x.PaidOn,x.Method,x.Reference)).ToListAsync(ct); return Results.Ok(payments); }).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}/pdf", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if(!await HasPermissionAsync(tenant,db,"billing.read",ct))return Results.Forbid(); var invoice = await db.Invoices.AsNoTracking().Include(x => x.Customer).Include(x => x.Items).Include(x => x.WorkOrder).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId && x.Customer!.TenantId==tenant.TenantId && (x.WorkOrderId==null||x.WorkOrder!.TenantId==tenant.TenantId), ct); return invoice is null ? Results.NotFound() : Results.File(InvoicePdfService.Render(invoice), "application/pdf", $"{invoice.InvoiceNumber}-rechnung.pdf"); }).WithTags("Billing");

        api.MapGet("/notifications", async (ITenantContext tenant, WorkshopDbContext db, bool? unreadOnly, int? limit, CancellationToken ct) => { if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized(); var query = db.Notifications.AsNoTracking().Where(x => x.TenantId == tenantId && x.UserId == userId); if (unreadOnly == true) query = query.Where(x => x.ReadAt == null); var size = Math.Clamp(limit ?? 50, 1, 100); return Results.Ok(await query.OrderByDescending(x => x.CreatedAt).Take(size).Select(x => new NotificationDto(x.Id, x.Type, x.Title, x.Message, x.Link, x.ReadAt, x.CreatedAt)).ToListAsync(ct)); }).WithTags("Notifications");
        api.MapPost("/notifications/{id:guid}/read", async (Guid id, ISender sender, CancellationToken ct) => { var result = await sender.Send(new MarkNotificationReadCommand(id), ct); return result.StatusCode switch { 200 => Results.Ok(new { success = true }), 404 => Results.NotFound(), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Notifications");
        api.MapPost("/notifications/read-all", async (ISender sender, CancellationToken ct) => { var result = await sender.Send(new MarkAllNotificationsReadCommand(), ct); return result.StatusCode == 200 ? Results.Ok(new { marked = result.Value }) : Results.BadRequest(new { code = result.Code }); }).WithTags("Notifications");

        api.MapGet("/locations", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => Results.Ok(await db.Locations.AsNoTracking().Where(x => x.TenantId == tenant.TenantId).OrderBy(x => x.Name).Select(x => new LocationDto(x.Id, x.Name, x.Street, x.PostalCode, x.City, x.TimeZone)).ToListAsync(ct))).WithTags("Locations");
        api.MapGet("/vehicles", async (ITenantContext tenant, WorkshopDbContext db, string? search, Guid? customerId, CancellationToken ct) => { var query = db.Vehicles.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && !x.IsArchived); if (customerId is Guid owner) query = query.Where(x => x.Ownerships.Any(o => o.CustomerId == owner && o.EndedOn == null)); if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => (x.LicensePlate + " " + x.Vin + " " + x.Manufacturer + " " + x.Model).ToLower().Contains(search.ToLower())); return Results.Ok(await query.OrderBy(x => x.LicensePlate).Select(VehicleDto.Projection).ToListAsync(ct)); }).WithTags("Vehicles");
        api.MapPost("/vehicles/registration-ocr", async (HttpRequest request, VehicleRegistrationOcrService ocr, CancellationToken ct) =>
        {
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length == 0) return Results.BadRequest(new { code = "registration_document_required" });
            if (file.Length > 12 * 1024 * 1024) return Results.BadRequest(new { code = "registration_document_too_large" });
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant() is ".png" or ".webp" ? Path.GetExtension(file.FileName).ToLowerInvariant() : ".jpg";
            try
            {
                await using var stream = file.OpenReadStream();
                var result = await ocr.ExtractAsync(stream, extension, ct);
                return Results.Ok(new { fields = result.Fields, rawText = result.RawText, missingFields = result.MissingFields, processedImage = result.ProcessedImageDataUrl });
            }
            catch (InvalidOperationException ex) { return Results.Problem(ex.Message, statusCode: 503); }
        }).WithTags("Vehicles");
        api.MapPost("/vehicles", async (VehicleRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(request.VehicleType)) return Results.BadRequest(new { code = "vehicle_type_required" }); var vin = request.Vin?.Trim().ToUpperInvariant(); var plate = request.LicensePlate?.Trim().ToUpperInvariant(); if (!string.IsNullOrWhiteSpace(vin) && vin.Length != 17) return Results.BadRequest(new { code = "invalid_vin" }); if (!string.IsNullOrWhiteSpace(vin) && await db.Vehicles.AnyAsync(x => x.TenantId == tenantId && x.Vin == vin && !x.IsArchived, ct)) return Results.Conflict(new { code = "vin_already_exists" }); if (!string.IsNullOrWhiteSpace(plate) && await db.Vehicles.AnyAsync(x => x.TenantId == tenantId && x.LicensePlate == plate && !x.IsArchived, ct)) return Results.Conflict(new { code = "license_plate_already_exists" }); var vehicle = new Vehicle { TenantId = tenantId, VehicleType = request.VehicleType.Trim(), LicensePlate = plate, Vin = vin, Manufacturer = request.Manufacturer?.Trim(), Model = request.Model?.Trim(), Variant = request.Variant?.Trim(), ProductionYear = request.ProductionYear, FirstRegistrationDate = request.FirstRegistrationDate, Mileage = request.Mileage, Color = request.Color?.Trim(), Notes = request.Notes?.Trim() }; db.Vehicles.Add(vehicle); if (request.CustomerId is Guid customerId) { if (!await db.Customers.AnyAsync(x => x.Id == customerId && x.TenantId == tenantId && !x.IsArchived, ct)) return Results.BadRequest(new { code = "customer_not_found" }); db.VehicleOwnerships.Add(new VehicleOwnership { TenantId = tenantId, VehicleId = vehicle.Id, CustomerId = customerId, StartedOn = DateOnly.FromDateTime(DateTime.UtcNow) }); } await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/vehicles/{vehicle.Id}", VehicleDto.From(vehicle)); }).WithTags("Vehicles");
        api.MapGet("/vehicles/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var vehicle = await db.Vehicles.Include(x => x.Ownerships).ThenInclude(x => x.Customer).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); return vehicle is null ? Results.NotFound() : Results.Ok(VehicleDto.From(vehicle)); }).WithTags("Vehicles");

        api.MapGet("/work-orders/me", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid();
            var orders = await db.WorkOrders.AsNoTracking().Include(x => x.Customer).Include(x => x.Vehicle).Include(x => x.Assignments).Include(x => x.Operations).ThenInclude(x => x.Assignments)
                .Where(x => x.TenantId == tenant.TenantId && (x.Assignments.Any(a => a.EmployeeId == employee.Id) || x.Operations.Any(o => o.Assignments.Any(a => a.EmployeeId == employee.Id))))
                .OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
            return Results.Ok(orders.Select(x => EmployeeWorkOrderDto.From(x, employee.Id)).ToList());
        }).WithTags("WorkOrders");
        api.MapGet("/work-orders", async (ITenantContext tenant, WorkshopDbContext db, WorkOrderStatus? status, Guid? employeeId, string? search, CancellationToken ct) => { var query = db.WorkOrders.AsNoTracking().Include(x => x.Customer).Include(x => x.Vehicle).Include(x => x.Operations).Where(x => x.TenantId == tenant.TenantId); if (status is not null) query = query.Where(x => x.Status == status); if (employeeId is Guid employee) query = query.Where(x => x.Assignments.Any(a => a.EmployeeId == employee) || x.Operations.Any(o => o.Assignments.Any(a => a.EmployeeId == employee))); if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(x => (x.OrderNumber + " " + x.Title + " " + x.Customer!.FirstName + " " + x.Customer.LastName + " " + x.Customer.CompanyName + " " + x.Vehicle!.LicensePlate + " " + x.Vehicle.Vin + " " + x.Vehicle.Manufacturer + " " + x.Vehicle.Model).ToLower().Contains(term)); } return Results.Ok(await query.OrderByDescending(x => x.CreatedAt).Take(100).Select(WorkOrderDto.Projection).ToListAsync(ct)); }).WithTags("WorkOrders");
        api.MapGet("/work-orders/calendar", async (ITenantContext tenant, WorkshopDbContext db, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        {
            if (!await HasPermissionAsync(tenant, db, "calendar.read", ct) && !await HasPermissionAsync(tenant, db, "work-orders.read.all", ct)) return Results.Forbid();
            var start = from ?? DateTimeOffset.UtcNow.Date;
            var end = to ?? start.AddDays(14);
            var orders = await db.WorkOrders.AsNoTracking().Include(x => x.Customer).Include(x => x.Vehicle).Include(x => x.Assignments).ThenInclude(x => x.Employee)
                .Where(x => x.TenantId == tenant.TenantId && x.ScheduledCompletion != null && x.ScheduledCompletion >= start && x.ScheduledCompletion < end && x.Status != WorkOrderStatus.Cancelled && x.Status != WorkOrderStatus.Completed)
                .OrderBy(x => x.ScheduledCompletion).ToListAsync(ct);
            return Results.Ok(orders.Select(x => new WorkOrderCalendarDto(x.Id, x.OrderNumber, x.Title, x.Status, x.Priority, x.ScheduledStart, x.ScheduledCompletion, x.Customer is null ? null : (x.Customer.CompanyName ?? $"{x.Customer.FirstName} {x.Customer.LastName}"), x.Vehicle is null ? null : $"{x.Vehicle.Manufacturer} {x.Vehicle.Model} {x.Vehicle.LicensePlate}", x.Assignments.Where(a => a.Employee is not null).Select(a => new EmployeePrintDto(a.Employee!.Id, $"{a.Employee.FirstName} {a.Employee.LastName}", a.Employee.EmployeeNumber)).ToList())));
        }).WithTags("WorkOrders", "Calendar");
        api.MapPost("/work-orders", async (WorkOrderRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null || tenant.UserId is null || request.CustomerId == Guid.Empty || request.VehicleId == Guid.Empty || string.IsNullOrWhiteSpace(request.Title)) return Results.BadRequest(new { code = "order_fields_required" });
            if (!Enum.TryParse<WorkOrderPriority>(request.Priority, true, out var priority)) return Results.BadRequest(new { code = "invalid_priority" });
            if (!await db.Customers.AnyAsync(x => x.Id == request.CustomerId && x.TenantId == tenant.TenantId, ct) || !await db.Vehicles.AnyAsync(x => x.Id == request.VehicleId && x.TenantId == tenant.TenantId && !x.IsArchived, ct)) return Results.BadRequest(new { code = "customer_or_vehicle_not_found", message = "Kunde und Fahrzeug müssen in der Werkstatt vorhanden sein." });
            var locationId = request.LocationId ?? await db.Locations.Where(x => x.TenantId == tenant.TenantId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (locationId is null) return Results.BadRequest(new { code = "location_not_found", message = "Für die Werkstatt ist noch kein Standort angelegt." });
            if (!await db.Locations.AnyAsync(x => x.Id == locationId && x.TenantId == tenant.TenantId, ct)) return Results.BadRequest(new { code = "location_not_found" });
            var employeeIds = (request.EmployeeIds ?? []).Distinct().ToArray();
            var employees = await db.Employees.Where(x => x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active && employeeIds.Contains(x.Id)).ToListAsync(ct);
            if (employees.Count != employeeIds.Length) return Results.BadRequest(new { code = "invalid_employee_assignment" });
            var operations = (request.Operations ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Title)).ToArray();
            if (operations.Any(x => x.EstimatedMinutes <= 0)) return Results.BadRequest(new { code = "invalid_operation" });
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var order = new WorkOrder { TenantId = tenant.TenantId.Value, OrderNumber = await NextNumber(db.WorkOrders.Where(x => x.TenantId == tenant.TenantId).Select(x => x.OrderNumber), "WO"), LocationId = locationId.Value, CustomerId = request.CustomerId, VehicleId = request.VehicleId, Title = request.Title.Trim(), Description = request.Description, CustomerComplaint = request.CustomerComplaint, Diagnosis = request.Diagnosis, InternalNotes = request.InternalNotes, Priority = priority, Status = request.ScheduledStart is null ? WorkOrderStatus.Draft : WorkOrderStatus.Scheduled, ScheduledStart = request.ScheduledStart, ScheduledCompletion = request.ScheduledCompletion, EstimatedMinutes = Math.Max(0, request.EstimatedMinutes), CreatedByUserId = tenant.UserId.Value };
            db.WorkOrders.Add(order);
            db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId.Value, WorkOrderId = order.Id, ActivityType = "created", Message = "Werkstattauftrag angelegt.", CreatedByUserId = tenant.UserId });
            db.WorkOrderOperations.AddRange(operations.Select(x => new WorkOrderOperation { TenantId = tenant.TenantId.Value, WorkOrderId = order.Id, Title = x.Title.Trim(), Description = x.Description, EstimatedMinutes = x.EstimatedMinutes }));
            db.WorkOrderAssignments.AddRange(employees.Select(x => new WorkOrderAssignment { TenantId = tenant.TenantId.Value, WorkOrderId = order.Id, EmployeeId = x.Id }));
            if (order.ScheduledStart is DateTimeOffset start && order.ScheduledCompletion is DateTimeOffset end && end > start) db.Appointments.Add(new Appointment { TenantId = tenant.TenantId.Value, LocationId = order.LocationId, CustomerId = order.CustomerId, VehicleId = order.VehicleId, WorkOrderId = order.Id, EventType = "work_order", Title = order.Title, StartsAt = start, EndsAt = end, Description = order.Description });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Created($"/api/v1/work-orders/{order.Id}", WorkOrderDto.From(order));
        }).WithTags("WorkOrders");
        api.MapPut("/work-orders/{id:guid}", async (Guid id, WorkOrderUpdateRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            var order = await db.WorkOrders.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (order is null) return Results.NotFound(new { code = "work_order_not_found" });
            if (string.IsNullOrWhiteSpace(request.Title)) return Results.BadRequest(new { code = "title_required" });
            if (!Enum.TryParse<WorkOrderPriority>(request.Priority, true, out var priority)) return Results.BadRequest(new { code = "invalid_priority" });
            if (request.ScheduledStart is DateTimeOffset start && request.ScheduledCompletion is DateTimeOffset end && end <= start) return Results.BadRequest(new { code = "invalid_schedule" });
            var changes = new List<string>();
            if (order.Title != request.Title.Trim()) changes.Add("Titel geändert");
            if (order.Priority != priority) changes.Add($"Priorität geändert: {order.Priority} → {priority}");
            if (order.ScheduledCompletion != request.ScheduledCompletion) changes.Add("Fälligkeit geändert");
            if (order.InternalNotes != request.InternalNotes) changes.Add("Interne Notiz geändert");
            order.Title = request.Title.Trim(); order.Description = request.Description?.Trim(); order.CustomerComplaint = request.CustomerComplaint?.Trim(); order.Diagnosis = request.Diagnosis?.Trim(); order.InternalNotes = request.InternalNotes?.Trim(); order.Priority = priority; order.ScheduledStart = request.ScheduledStart; order.ScheduledCompletion = request.ScheduledCompletion; order.EstimatedMinutes = Math.Max(0, request.EstimatedMinutes); order.UpdatedAt = DateTimeOffset.UtcNow;
            var appointment = await db.Appointments.SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.WorkOrderId == id && !x.IsCancelled, ct);
            if (order.ScheduledStart is DateTimeOffset scheduledStart && order.ScheduledCompletion is DateTimeOffset scheduledEnd && scheduledEnd > scheduledStart)
            {
                if (appointment is null) db.Appointments.Add(new Appointment { TenantId = order.TenantId, LocationId = order.LocationId, CustomerId = order.CustomerId, VehicleId = order.VehicleId, WorkOrderId = order.Id, EventType = "work_order", Title = order.Title, StartsAt = scheduledStart, EndsAt = scheduledEnd, Description = order.Description });
                else { appointment.Title = order.Title; appointment.StartsAt = scheduledStart; appointment.EndsAt = scheduledEnd; appointment.Description = order.Description; appointment.UpdatedAt = DateTimeOffset.UtcNow; }
            }
            else if (appointment is not null) appointment.IsCancelled = true;
            foreach (var change in changes) db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = order.TenantId, WorkOrderId = order.Id, ActivityType = "order_updated", Message = change, CreatedByUserId = tenant.UserId });
            await db.SaveChangesAsync(ct);
            return Results.Ok(WorkOrderDto.From(order));
        }).WithTags("WorkOrders");
        api.MapGet("/work-orders/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var order = await WorkOrderWithWorkflow(db, id, tenant.TenantId, ct); if (order is null) return Results.NotFound(); var sessions = await db.WorkSessions.AsNoTracking().Include(x => x.Employee).Where(x => x.TenantId == tenant.TenantId && x.WorkOrderId == id).OrderByDescending(x => x.StartedAt).ToListAsync(ct); return Results.Ok(WorkOrderDetailDto.From(order, sessions)); }).WithTags("WorkOrders");
        api.MapGet("/work-orders/{id:guid}/checklist", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (!await db.WorkOrders.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct)) return Results.NotFound(); return Results.Ok(await db.WorkOrderChecklistItems.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.WorkOrderId == id).OrderBy(x => x.Category).ThenBy(x => x.CreatedAt).Select(x => new ChecklistItemResponse(x.Id, x.WorkOrderId, x.Title, x.Category, x.IsRequired, x.Status, x.CompletedByUserId, x.CompletedAt, x.Notes)).ToListAsync(ct)); }).WithTags("Quality Control");
        api.MapPost("/work-orders/{id:guid}/checklist", async (Guid id, ChecklistItemRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new AddChecklistItemCommand(id, request.Title, request.Category, request.IsRequired), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/work-orders/{id}/checklist/{result.Value!.Id}", result.Value), 404 => Results.NotFound(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Quality Control");
        api.MapPost("/work-orders/{id:guid}/checklist/{itemId:guid}", async (Guid id, Guid itemId, ChecklistCompletionRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CompleteChecklistItemCommand(itemId, request.Status, request.Notes), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 404 => Results.NotFound(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Quality Control");
        api.MapGet("/work-orders/{id:guid}/pdf", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var order = await WorkOrderWithWorkflow(db, id, tenant.TenantId, ct); return order is null ? Results.NotFound() : Results.File(WorkOrderPdfService.Render(order), "application/pdf", $"{order.OrderNumber}-werkstattauftrag.pdf"); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/reception", async (Guid id, VehicleReceptionRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new SaveVehicleReceptionCommand(id, request.CheckedIn, request.CheckedOut, request.MileageIn, request.MileageOut, request.FuelOrBatteryLevel, request.ExistingDamage, request.KeysAndAccessories, request.CustomerComplaint, request.HandoverNotes, request.CustomerSignature, request.Photos, request.Checklist, request.TestDriveNotes, request.FinalCondition), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 404 => Results.NotFound(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/registration-document", async (Guid id, RegistrationDocumentRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.ImageDataUrl) || request.ImageDataUrl.Length > 2_000_000 || !request.ImageDataUrl.StartsWith("data:image/jpeg;base64,", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { code = "invalid_registration_document" });
            var order = await db.WorkOrders.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct);
            if (order is null) return Results.NotFound(new { code = "work_order_not_found" });
            var reception = await db.VehicleReceptions.SingleOrDefaultAsync(x => x.WorkOrderId == id && x.TenantId == tenant.TenantId, ct);
            reception ??= new VehicleReception { TenantId = tenant.TenantId!.Value, WorkOrderId = id };
            var photos = string.IsNullOrWhiteSpace(reception.PhotosJson) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(reception.PhotosJson) ?? [];
            if (photos.Count >= 5) return Results.Conflict(new { code = "reception_photo_limit_reached" });
            photos.Add(request.ImageDataUrl); reception.PhotosJson = JsonSerializer.Serialize(photos); reception.UpdatedAt = DateTimeOffset.UtcNow;
            if (reception.Id == Guid.Empty) db.VehicleReceptions.Add(reception);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { stored = true, photoCount = photos.Count });
        }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/line-items", async (Guid id, WorkOrderLineItemRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (string.IsNullOrWhiteSpace(request.Description) || request.Quantity <= 0 || request.UnitPriceNet < 0) return Results.BadRequest(new { code = "invalid_line_item" }); if (!await db.WorkOrders.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct)) return Results.NotFound(); var item = new WorkOrderLineItem { TenantId = tenant.TenantId!.Value, WorkOrderId = id, LineType = request.LineType, Description = request.Description.Trim(), Quantity = request.Quantity, Unit = request.Unit, UnitPriceNet = request.UnitPriceNet, TaxRate = request.TaxRate, RequiresApproval = request.RequiresApproval, ApprovalStatus = request.RequiresApproval ? ApprovalStatus.Pending : ApprovalStatus.Approved }; db.WorkOrderLineItems.Add(item); db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId.Value, WorkOrderId = id, ActivityType = "line_item_added", Message = $"Kostenposition hinzugefügt: {item.Description}", CreatedByUserId = tenant.UserId }); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/work-orders/{id}/line-items/{item.Id}", WorkOrderLineItemDto.From(item)); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/parts/consume", async (Guid id, ConsumePartRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new ConsumePartCommand(id, request.ProductId, request.LocationId, request.Quantity, request.UnitPriceNet, request.RequiresApproval, request.Reference), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/work-orders/{id}/line-items/{result.Value?.LineItemId}", result.Value), 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.Ok(result.Value) }; }).WithTags("Inventory");
        api.MapPost("/work-orders/{id:guid}/parts/reserve", async (Guid id, ReservePartRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new ReservePartCommand(id, request.ProductId, request.LocationId, request.Quantity), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/work-orders/{id}/parts/reservations/{result.Value?.Id}", result.Value), 400 => Results.BadRequest(new { code = result.Code }), 404 => Results.NotFound(), 409 => Results.Conflict(new { code = result.Code }), _ => Results.Ok(result.Value) }; }).WithTags("Inventory");
        api.MapPost("/work-orders/{id:guid}/approval-requests", async (Guid id, ApprovalRequest request, ITenantContext tenant, WorkshopDbContext db, IConfiguration configuration, CancellationToken ct) => { if (!await db.WorkOrders.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct)) return Results.NotFound(); var approval = new WorkOrderApproval { TenantId = tenant.TenantId!.Value, WorkOrderId = id, RequestedItems = request.RequestedItems, Comment = request.Comment, PublicToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) }; db.WorkOrderApprovals.Add(approval); db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId.Value, WorkOrderId = id, ActivityType = "approval_requested", Message = "Kundenfreigabe angefordert.", CreatedByUserId = tenant.UserId }); await db.SaveChangesAsync(ct); var publicBase = configuration["PublicWebBaseUrl"] ?? "http://localhost:3000"; return Results.Created($"/api/v1/work-orders/{id}/approval-requests/{approval.Id}", new { approval.Id, approval.Status, approval.RequestedItems, approval.Comment, approval.ExpiresAt, approvalUrl = $"{publicBase.TrimEnd('/')}/approval/{approval.PublicToken}" }); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/approval-requests/{approvalId:guid}/decision", async (Guid id, Guid approvalId, ApprovalDecisionRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (request.Status is not (ApprovalStatus.Approved or ApprovalStatus.Rejected)) return Results.BadRequest(new { code = "invalid_approval_status" }); var approval = await db.WorkOrderApprovals.SingleOrDefaultAsync(x => x.Id == approvalId && x.WorkOrderId == id && x.TenantId == tenant.TenantId, ct); if (approval is null) return Results.NotFound(); if (approval.Status != ApprovalStatus.Pending) return Results.Conflict(new { code = "approval_already_decided" }); approval.Status = request.Status; approval.Comment = string.IsNullOrWhiteSpace(request.Comment) ? approval.Comment : request.Comment.Trim(); approval.RespondedByUserId = tenant.UserId; approval.RespondedAt = DateTimeOffset.UtcNow; db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId!.Value, WorkOrderId = id, ActivityType = "approval_decided", Message = request.Status == ApprovalStatus.Approved ? "Kundenfreigabe erteilt." : "Kundenfreigabe abgelehnt.", CreatedByUserId = tenant.UserId }); await db.SaveChangesAsync(ct); return Results.Ok(approval); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/activities", async (Guid id, ActivityRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (string.IsNullOrWhiteSpace(request.Message)) return Results.BadRequest(new { code = "activity_message_required" }); if (!await db.WorkOrders.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct)) return Results.NotFound(); var activity = new WorkOrderActivity { TenantId = tenant.TenantId!.Value, WorkOrderId = id, ActivityType = request.ActivityType ?? "note", Message = request.Message.Trim(), CreatedByUserId = tenant.UserId }; db.WorkOrderActivities.Add(activity); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/work-orders/{id}/activities/{activity.Id}", activity); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/operations", async (Guid id, OperationRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var order = await db.WorkOrders.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (order is null) return Results.NotFound(); if (string.IsNullOrWhiteSpace(request.Title) || request.EstimatedMinutes <= 0) return Results.BadRequest(new { code = "invalid_operation" }); var operation = new WorkOrderOperation { TenantId = tenant.TenantId!.Value, WorkOrderId = id, Title = request.Title.Trim(), Description = request.Description, EstimatedMinutes = request.EstimatedMinutes }; db.WorkOrderOperations.Add(operation); db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId.Value, WorkOrderId = id, ActivityType = "operation_added", Message = $"Arbeitsposition hinzugefügt: {operation.Title}", CreatedByUserId = tenant.UserId }); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/work-orders/{id}/operations/{operation.Id}", operation); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/operations/{operationId:guid}/assignments", async (Guid id, Guid operationId, AssignmentRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var operation = await db.WorkOrderOperations.SingleOrDefaultAsync(x => x.Id == operationId && x.WorkOrderId == id && x.TenantId == tenant.TenantId, ct); if (operation is null) return Results.NotFound(new { code = "operation_not_found" }); var employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == request.EmployeeId && x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active, ct); if (employee is null) return Results.NotFound(new { code = "employee_not_found" }); if (!await db.OperationAssignments.AnyAsync(x => x.OperationId == operationId && x.EmployeeId == request.EmployeeId && x.TenantId == tenant.TenantId, ct)) db.OperationAssignments.Add(new OperationAssignment { TenantId = tenant.TenantId!.Value, OperationId = operationId, EmployeeId = request.EmployeeId }); await db.SaveChangesAsync(ct); return Results.Ok(new { operationId, employeeId = request.EmployeeId }); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/operations/{operationId:guid}/status", async (Guid id, Guid operationId, OperationStatusRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var operation = await db.WorkOrderOperations.SingleOrDefaultAsync(x => x.Id == operationId && x.WorkOrderId == id && x.TenantId == tenant.TenantId, ct); if (operation is null) return Results.NotFound(new { code = "operation_not_found" }); if (request.Status == OperationStatus.InProgress && !await db.OperationAssignments.AnyAsync(x => x.OperationId == operationId && x.TenantId == tenant.TenantId, ct)) return Results.Conflict(new { code = "operation_assignment_required" }); operation.Status = request.Status; operation.CompletedAt = request.Status == OperationStatus.Completed ? DateTimeOffset.UtcNow : null; operation.UpdatedAt = DateTimeOffset.UtcNow; db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId!.Value, WorkOrderId = id, ActivityType = "operation_status_changed", Message = $"Arbeitsposition '{operation.Title}' auf {request.Status} gesetzt.", CreatedByUserId = tenant.UserId }); await db.SaveChangesAsync(ct); return Results.Ok(operation); }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/status", async (Guid id, StatusRequest request, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) =>
        {
            var result = await sender.Send(new ChangeWorkOrderStatusCommand(id, request.Status), ct);
            if (result.StatusCode == 200 && tenant.TenantId is Guid tenantId)
            {
                await hub.Clients.Group(tenantId.ToString()).SendAsync("workOrderChanged", new { workOrderId = id }, ct);
                await hub.Clients.Group(tenantId.ToString()).SendAsync("notificationCreated", new { workOrderId = id }, ct);
            }
            return result.StatusCode switch
            {
                200 => Results.Ok(result.Value),
                404 => Results.NotFound(new { code = result.Code }),
                409 => Results.Conflict(new { code = result.Code }),
                _ => Results.BadRequest(new { code = result.Code })
            };
        }).WithTags("WorkOrders");
        api.MapPost("/work-orders/{id:guid}/assignments", async (Guid id, AssignmentRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (!await db.WorkOrders.AnyAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct)) return Results.NotFound(); var employee = await db.Employees.SingleOrDefaultAsync(x => x.Id == request.EmployeeId && x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active, ct); if (employee is null) return Results.NotFound(); if (!await db.WorkOrderAssignments.AnyAsync(x => x.WorkOrderId == id && x.EmployeeId == request.EmployeeId, ct)) { db.WorkOrderAssignments.Add(new WorkOrderAssignment { TenantId = tenant.TenantId!.Value, WorkOrderId = id, EmployeeId = request.EmployeeId }); db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenant.TenantId.Value, WorkOrderId = id, ActivityType = "employee_assigned", Message = "Mitarbeiter dem Auftrag zugewiesen.", CreatedByUserId = tenant.UserId }); db.Notifications.Add(new Notification { TenantId = tenant.TenantId.Value, UserId = employee.UserId, Type = NotificationType.WorkOrder, Title = "Neuer Auftrag zugewiesen", Message = "Dir wurde ein Werkstattauftrag zugewiesen.", Link = $"/work-orders/{id}" }); } await db.SaveChangesAsync(ct); return Results.Ok(); }).WithTags("WorkOrders");

        api.MapGet("/work-sessions/current", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid(); var session = await db.WorkSessions.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && (x.Status == WorkSessionStatus.Active || x.Status == WorkSessionStatus.Paused), ct); return Results.Ok(session is null ? null : WorkSessionDto.From(session, DateTimeOffset.UtcNow)); }).WithTags("WorkSessions");
        api.MapPost("/work-sessions/start", async (StartSessionRequest request, ISender sender, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct) => { var result = await sender.Send(new StartWorkSessionCommand(request.WorkOrderId, request.OperationId, request.TaskId, request.Billable, request.Description), ct); if (result.StatusCode == 201) await hub.Clients.Group(tenant.TenantId!.Value.ToString()).SendAsync("workSessionChanged", new { sessionId = result.Value!.Id }, ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/work-sessions/{result.Value!.Id}", result.Value), 403 => Results.Forbid(), 404 => Results.NotFound(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("WorkSessions");
        api.MapPost("/work-sessions/{id:guid}/pause", async (Guid id, ISender sender, CancellationToken ct) => SessionResult(await sender.Send(new PauseWorkSessionCommand(id), ct))).WithTags("WorkSessions");
        api.MapPost("/work-sessions/{id:guid}/resume", async (Guid id, ISender sender, CancellationToken ct) => SessionResult(await sender.Send(new ResumeWorkSessionCommand(id), ct))).WithTags("WorkSessions");
        api.MapPost("/work-sessions/{id:guid}/stop", async (Guid id, ISender sender, CancellationToken ct) => SessionResult(await sender.Send(new StopWorkSessionCommand(id), ct))).WithTags("WorkSessions");

        api.MapGet("/tasks", async (ITenantContext tenant, WorkshopDbContext db, DomainTaskStatus? status, Guid? workOrderId, bool? assignedToMe, CancellationToken ct) =>
        {
            var query = db.Tasks.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);
            if (status is not null) query = query.Where(x => x.Status == status);
            if (workOrderId is Guid selectedOrder) query = query.Where(x => x.WorkOrderId == selectedOrder);
            if (assignedToMe == true)
            {
                var employee = await CurrentEmployee(db, tenant, ct);
                if (employee is null) return Results.Forbid();
                var assignedOrderIds = db.WorkOrderAssignments.Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id).Select(x => x.WorkOrderId);
                var assignedOperationOrderIds = db.WorkOrderOperations.Where(x => x.TenantId == tenant.TenantId && x.Assignments.Any(a => a.TenantId == tenant.TenantId && a.EmployeeId == employee.Id)).Select(x => x.WorkOrderId);
                query = query.Where(x => db.TaskAssignments.Any(a => a.TenantId == tenant.TenantId && a.TaskId == x.Id && a.EmployeeId == employee.Id) || (x.WorkOrderId != null && assignedOrderIds.Concat(assignedOperationOrderIds).Contains(x.WorkOrderId.Value)) || (x.WorkOrderId == null && !db.TaskAssignments.Any(a => a.TenantId == tenant.TenantId && a.TaskId == x.Id)));
            }
            return Results.Ok(await query.OrderBy(x => x.Status).ThenBy(x => x.DueAt).Select(TaskDto.Projection).ToListAsync(ct));
        }).WithTags("Tasks");
        api.MapPost("/tasks", async (TaskRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CreateTaskCommand(request.Title, request.Description, request.Priority, request.DueAt, request.EstimatedMinutes, request.EmployeeId, request.CustomerId, request.VehicleId, request.WorkOrderId), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/tasks/{result.Value!.Id}", result.Value), 404 => Results.NotFound(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Tasks");
        api.MapPost("/tasks/{id:guid}/status", async (Guid id, StatusTaskRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new ChangeTaskStatusCommand(id, request.Status), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 403 => Results.Forbid(), 404 => Results.NotFound(), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Tasks");

        api.MapGet("/appointments", async (ITenantContext tenant, WorkshopDbContext db, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => { var start = from ?? DateTimeOffset.UtcNow.Date; var end = to ?? start.AddDays(7); return Results.Ok(await db.Appointments.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && !x.IsCancelled && x.StartsAt < end && x.EndsAt > start).OrderBy(x => x.StartsAt).ToListAsync(ct)); }).WithTags("Calendar");
        api.MapGet("/appointments/me", async (ITenantContext tenant, WorkshopDbContext db, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        {
            var employee = await CurrentEmployee(db, tenant, ct);
            if (employee is null) return Results.Forbid();
            var start = from ?? DateTimeOffset.UtcNow.Date;
            var end = to ?? start.AddDays(7);
            return Results.Ok(await db.Appointments.AsNoTracking()
                .Where(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && !x.IsCancelled && x.StartsAt < end && x.EndsAt > start)
                .OrderBy(x => x.StartsAt)
                .Select(x => new AppointmentResponse(x.Id, x.LocationId, x.CustomerId, x.VehicleId, x.WorkOrderId, x.EmployeeId, x.EventType, x.Title, x.StartsAt, x.EndsAt, x.Description, x.IsCancelled))
                .ToListAsync(ct));
        }).WithTags("Calendar");
        api.MapPost("/appointments", async (AppointmentRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CreateAppointmentCommand(request.LocationId, request.CustomerId, request.VehicleId, request.WorkOrderId, request.EmployeeId, request.EventType, request.Title, request.StartsAt, request.EndsAt, request.Description), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/appointments/{result.Value!.Id}", result.Value), 409 => Results.Conflict(new { code = result.Code }), 404 => Results.NotFound(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Calendar");
        api.MapGet("/resources", async (ITenantContext tenant, WorkshopDbContext db, Guid? locationId, CancellationToken ct) => { var query = db.WorkshopResources.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.IsActive); if (locationId is Guid selectedLocation) query = query.Where(x => x.LocationId == selectedLocation); return Results.Ok(await query.OrderBy(x => x.Name).Select(x => new ResourceResponse(x.Id, x.LocationId, x.Name, x.ResourceType, x.Description, x.IsExclusive, x.IsActive)).ToListAsync(ct)); }).WithTags("Resources");
        api.MapPost("/resources", async (ResourceRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CreateResourceCommand(request.LocationId, request.Name, request.ResourceType, request.Description, request.IsExclusive), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/resources/{result.Value?.Id}", result.Value), 409 => Results.Conflict(new { code = result.Code }), 404 => Results.NotFound(), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Resources");
        api.MapGet("/resource-bookings", async (ITenantContext tenant, WorkshopDbContext db, Guid? resourceId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => { var start = from ?? DateTimeOffset.UtcNow.Date; var end = to ?? start.AddDays(7); var query = db.ResourceBookings.AsNoTracking().Where(x => x.TenantId == tenant.TenantId && x.Status != ResourceBookingStatus.Cancelled && x.StartsAt < end && x.EndsAt > start); if (resourceId is Guid selectedResource) query = query.Where(x => x.ResourceId == selectedResource); return Results.Ok(await query.OrderBy(x => x.StartsAt).Select(x => new ResourceBookingResponse(x.Id, x.ResourceId, x.WorkOrderId, x.OperationId, x.EmployeeId, x.Title, x.StartsAt, x.EndsAt, x.Status)).ToListAsync(ct)); }).WithTags("Resources");
        api.MapPost("/resource-bookings", async (ResourceBookingRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new BookResourceCommand(request.ResourceId, request.WorkOrderId, request.OperationId, request.EmployeeId, request.Title, request.StartsAt, request.EndsAt), ct); return result.StatusCode switch { 201 => Results.Created($"/api/v1/resource-bookings/{result.Value?.Id}", result.Value), 409 => Results.Conflict(new { code = result.Code }), 404 => Results.NotFound(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Resources");
        api.MapPost("/resource-bookings/{id:guid}/cancel", async (Guid id, ISender sender, CancellationToken ct) => { var result = await sender.Send(new CancelResourceBookingCommand(id), ct); return result.StatusCode switch { 200 => Results.Ok(new { success = true }), 404 => Results.NotFound(), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Resources");
        api.MapPost("/resource-bookings/{id:guid}/status", async (Guid id, ResourceBookingStatusRequest request, ISender sender, CancellationToken ct) => { var result = await sender.Send(new ChangeResourceBookingStatusCommand(id, request.Status), ct); return result.StatusCode switch { 200 => Results.Ok(result.Value), 404 => Results.NotFound(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code }), _ => Results.BadRequest(new { code = result.Code }) }; }).WithTags("Resources");
        api.MapGet("/reports/overview", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is null) return Results.Unauthorized();
            var today = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var tomorrow = today.AddDays(1);
            return Results.Ok(new { employees = await db.Employees.CountAsync(x => x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active, ct), present = await db.AttendanceEntries.CountAsync(x => x.TenantId == tenant.TenantId && x.Status == AttendanceStatus.Open, ct), activeOrders = await db.WorkOrders.CountAsync(x => x.TenantId == tenant.TenantId && x.Status == WorkOrderStatus.InProgress, ct), scheduledToday = await db.WorkOrders.CountAsync(x => x.TenantId == tenant.TenantId && x.ScheduledStart >= today && x.ScheduledStart < tomorrow, ct), openTasks = await db.Tasks.CountAsync(x => x.TenantId == tenant.TenantId && x.Status != DomainTaskStatus.Completed && x.Status != DomainTaskStatus.Cancelled, ct), appointmentsToday = await db.Appointments.CountAsync(x => x.TenantId == tenant.TenantId && !x.IsCancelled && x.StartsAt >= today && x.StartsAt < tomorrow, ct) });
        }).WithTags("Reports");
    }

    private static Task<WorkOrder?> WorkOrderWithWorkflow(WorkshopDbContext db, Guid id, Guid? tenantId, CancellationToken ct) => db.WorkOrders.Include(x => x.Location).Include(x => x.Customer).Include(x => x.Vehicle).Include(x => x.Assignments).ThenInclude(x => x.Employee).Include(x => x.Operations).ThenInclude(x => x.Assignments).ThenInclude(x => x.Employee).Include(x => x.LineItems).Include(x => x.Activities).Include(x => x.Approvals).Include(x => x.Reception).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
    private static Task<bool> IsFirmwareAdminAsync(ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => tenant.UserId is not Guid userId || tenant.TenantId is not Guid tenantId ? Task.FromResult(false) : db.Memberships.Include(x => x.Roles).ThenInclude(x => x.Permissions).AnyAsync(x => x.UserId == userId && x.TenantId == tenantId && x.IsActive && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(permission => permission.Code == "admin.panel")), ct);
    private static Task<bool> HasPermissionAsync(ITenantContext tenant, WorkshopDbContext db, string permission, CancellationToken ct) => tenant.UserId is not Guid userId || tenant.TenantId is not Guid tenantId ? Task.FromResult(false) : db.Memberships.Include(x => x.Roles).ThenInclude(x => x.Permissions).AnyAsync(x => x.UserId == userId && x.TenantId == tenantId && x.IsActive && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(item => item.Code == permission)), ct);
    private static string? CleanOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool ValidEmployeeFields(string firstName, string lastName, string number, string? phone, string? title, string? qualifications, string? notes, decimal? weeklyHours, decimal? scheduleHours, int? days, DateOnly? start, DateOnly? end, EmploymentStatus? status, WorkScheduleType? scheduleType) =>
        !string.IsNullOrWhiteSpace(firstName) && firstName.Trim().Length <= 100 && !string.IsNullOrWhiteSpace(lastName) && lastName.Trim().Length <= 100 && !string.IsNullOrWhiteSpace(number) && number.Trim().Length <= 50 &&
        (phone?.Length ?? 0) <= 50 && (title?.Length ?? 0) <= 100 && (qualifications?.Length ?? 0) <= 4000 && (notes?.Length ?? 0) <= 4000 &&
        (weeklyHours is null or >= 0 and <= 168) && (scheduleHours is null or >= 0 and <= 744) && (days is null or >= 0 and <= 127) &&
        (start is null || end is null || end >= start) && (status is null || Enum.IsDefined(status.Value)) && (scheduleType is null || Enum.IsDefined(scheduleType.Value));
    private static bool TryOptionalString(JsonElement value, int maxLength, out string? result, out bool present)
    {
        present = value.ValueKind != JsonValueKind.Undefined;
        result = null;
        if (!present || value.ValueKind == JsonValueKind.Null) return true;
        if (value.ValueKind != JsonValueKind.String) return false;
        var text = value.GetString();
        if (text is null || text.Length > maxLength) return false;
        result = CleanOptional(text);
        return true;
    }
    private static bool TryOptionalGuid(JsonElement value, out Guid? result, out bool present)
    {
        present = value.ValueKind != JsonValueKind.Undefined; result = null;
        if (!present || value.ValueKind == JsonValueKind.Null) return true;
        if (value.ValueKind != JsonValueKind.String || !Guid.TryParse(value.GetString(), out var parsed) || parsed == Guid.Empty) return false;
        result = parsed; return true;
    }
    private static bool TryOptionalDate(JsonElement value, out DateOnly? result, out bool present)
    {
        present = value.ValueKind != JsonValueKind.Undefined; result = null;
        if (!present || value.ValueKind == JsonValueKind.Null) return true;
        if (value.ValueKind != JsonValueKind.String || !DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed)) return false;
        result = parsed; return true;
    }
    private static async Task<Employee?> CurrentEmployee(WorkshopDbContext db, ITenantContext tenant, CancellationToken ct) => tenant.UserId is null || tenant.TenantId is null ? null : await db.Employees.SingleOrDefaultAsync(x => x.UserId == tenant.UserId && x.TenantId == tenant.TenantId && x.Status == EmploymentStatus.Active, ct);
    private static async Task<IResult> ChangeBreak(ITenantContext tenant, WorkshopDbContext db, bool start, CancellationToken ct) { var employee = await CurrentEmployee(db, tenant, ct); if (employee is null) return Results.Forbid(); var entry = await db.AttendanceEntries.Include(x => x.Breaks).SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId && x.EmployeeId == employee.Id && x.Status == AttendanceStatus.Open, ct); if (entry is null) return Results.Conflict(new { code = "not_clocked_in" }); var open = entry.Breaks.SingleOrDefault(x => x.Status == BreakStatus.Open); if (start && open is not null) return Results.Conflict(new { code = "break_already_open" }); if (!start && open is null) return Results.Conflict(new { code = "no_open_break" }); if (start) db.BreakEntries.Add(new BreakEntry { TenantId = tenant.TenantId!.Value, AttendanceEntryId = entry.Id, StartedAt = DateTimeOffset.UtcNow }); else { open!.EndedAt = DateTimeOffset.UtcNow; open.Status = BreakStatus.Closed; } await db.SaveChangesAsync(ct); return Results.Ok(AttendanceDto.From(entry, DateTimeOffset.UtcNow)); }
    private static IResult SessionResult(CommandResult<WorkSessionResponse> result) => result.StatusCode switch { 200 => Results.Ok(result.Value), 404 => Results.NotFound(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code }), 403 => Results.Forbid(), _ => Results.BadRequest(new { code = result.Code }) };
    private static async Task<IResult> AttendanceCommandResult(CommandResult<AttendanceCommandResponse> result, IHubContext<WorkshopHub> hub, ITenantContext tenant, CancellationToken ct)
    {
        if ((result.StatusCode is 200 or 201) && tenant.TenantId is Guid tenantId) await hub.Clients.Group(tenantId.ToString()).SendAsync("attendanceChanged", new { userId = tenant.UserId }, ct);
        return result.StatusCode switch { 200 or 201 => Results.Ok(result.Value), 403 => Results.Forbid(), 404 => Results.NotFound(new { code = result.Code }), 409 => Results.Conflict(new { code = result.Code, message = result.Message }), _ => Results.BadRequest(new { code = result.Code }) };
    }
    private static async Task Broadcast(WebApplication app, ITenantContext tenant, string name, object payload) { if (tenant.TenantId is not Guid tenantId) return; await BroadcastTenant(app, tenantId, name, payload); }
    private static async Task BroadcastTenant(WebApplication app, Guid tenantId, string name, object payload) => await app.Services.GetRequiredService<IHubContext<WorkshopHub>>().Clients.Group(tenantId.ToString()).SendAsync(name, payload);
    private static string HashKey(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())));
    private static DateTimeOffset ToLocalTime(DateTimeOffset value)
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        return TimeZoneInfo.ConvertTime(value, timeZone);
    }
    private static async Task<string> NextNumber(IQueryable<string> values, string prefix) { var current = await values.OrderByDescending(x => x).FirstOrDefaultAsync(); var number = current is not null && int.TryParse(current.Split('-').Last(), out var parsed) ? parsed + 1 : 1; return $"{prefix}-{DateTime.UtcNow:yyyy}-{number:0000}"; }
}

public sealed record CreateEmployeeRequest(Guid UserId, string FirstName, string LastName, string EmployeeNumber, Guid? LocationId, string? Phone, string? JobTitle, DateOnly? EmploymentStartDate, decimal? WeeklyTargetHours, string? Qualifications, string? InternalNotes, WorkScheduleType? WorkScheduleType = null, decimal? WorkScheduleHours = null, int? WorkingDaysMask = null, EmploymentStatus? Status = null, DateOnly? EmploymentEndDate = null);
public sealed record CreateEmployeeAccountRequest(string Email, string Password, string FirstName, string LastName, string EmployeeNumber, string? Role, Guid? LocationId, string? Phone, string? JobTitle, DateOnly? EmploymentStartDate, decimal? WeeklyTargetHours, string? Qualifications, WorkScheduleType? WorkScheduleType = null, decimal? WorkScheduleHours = null, int? WorkingDaysMask = null, string? InternalNotes = null, EmploymentStatus? Status = null, DateOnly? EmploymentEndDate = null);
public sealed record UpdateEmployeeRequest(string? FirstName = null, string? LastName = null, string? EmployeeNumber = null, JsonElement Phone = default, JsonElement JobTitle = default, EmploymentStatus? Status = null, JsonElement LocationId = default, decimal? WeeklyTargetHours = null, DateOnly? EmploymentStartDate = null, JsonElement EmploymentEndDate = default, WorkScheduleType? WorkScheduleType = null, decimal? WorkScheduleHours = null, int? WorkingDaysMask = null, JsonElement Qualifications = default, JsonElement InternalNotes = default);
public sealed record DeleteEmployeeRequest(string? Confirmation);
public sealed record LeaveCreateRequest(Guid? EmployeeId, DateOnly StartDate, DateOnly EndDate, LeaveType Type, string? Note, decimal? HoursPerDay = null, bool ApproveImmediately = false);
public sealed record LeaveDecisionRequest(string Status, string? Comment);
public sealed record AttendanceCommand(string? DeviceTimestamp, string? Type = null);
public sealed record AttendanceCorrectionRequest(Guid AttendanceEntryId, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, object[]? Breaks, string Reason);
public sealed record AttendanceCorrectionUpdateRequest(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, IReadOnlyList<AttendanceBreakInput>? Breaks, string Reason);
public sealed record AttendanceDeletionRequest(string Reason);
public sealed record CustomerRequest(string CustomerType, string? FirstName, string? LastName, string? CompanyName, string? Email, string? Phone, string? MobilePhone, string? Street, string? PostalCode, string? City, string? VatId, string? InternalNotes);
public sealed record CustomerContactRequest(string FirstName, string LastName, string? Role, string? Email, string? Phone, string? MobilePhone, bool IsPrimary, string? Notes);
public sealed record VehicleRequest(string VehicleType, string? LicensePlate, string? Vin, string? Manufacturer, string? Model, string? Variant, int? ProductionYear, DateOnly? FirstRegistrationDate, int? Mileage, string? Color, string? Notes, Guid? CustomerId);
public sealed record WorkOrderRequest(Guid? LocationId, Guid CustomerId, Guid VehicleId, string Title, string? Description, string? CustomerComplaint, string? Diagnosis, string? InternalNotes, string Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? ScheduledCompletion, int EstimatedMinutes, IReadOnlyList<OperationRequest>? Operations = null, IReadOnlyList<Guid>? EmployeeIds = null);
public sealed record WorkOrderUpdateRequest(string Title, string? Description, string? CustomerComplaint, string? Diagnosis, string? InternalNotes, string Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? ScheduledCompletion, int EstimatedMinutes);
public sealed record VehicleReceptionRequest(bool CheckedIn, bool CheckedOut, int? MileageIn, int? MileageOut, decimal? FuelOrBatteryLevel, string? ExistingDamage, string? KeysAndAccessories, string? CustomerComplaint, string? HandoverNotes, string? CustomerSignature, IReadOnlyList<string>? Photos, IReadOnlyDictionary<string, bool>? Checklist, string? TestDriveNotes, string? FinalCondition);
public sealed record RegistrationDocumentRequest(string ImageDataUrl);
public sealed record ChecklistItemRequest(string Title, string? Category, bool IsRequired);
public sealed record ChecklistCompletionRequest(ChecklistItemStatus Status, string? Notes);
public sealed record WorkOrderLineItemRequest(WorkOrderLineType LineType, string Description, decimal Quantity, string Unit, decimal UnitPriceNet, decimal TaxRate, bool RequiresApproval);
public sealed record ApprovalRequest(string? RequestedItems, string? Comment);
public sealed record ApprovalDecisionRequest(ApprovalStatus Status, string? Comment);
public sealed record ActivityRequest(string? ActivityType, string Message);
public sealed record SupplierRequest(string Name, string? SupplierNumber, string? Email, string? Phone, string? Street, string? PostalCode, string? City, string? VatId);
public sealed record ProductRequest(string PartNumber, string? SupplierPartNumber, string? Barcode, string Name, string? Category, string Unit, decimal MinimumStock, decimal PurchasePriceNet, decimal SalesPriceNet, decimal TaxRate, Guid? SupplierId);
public sealed record InventoryReceiptRequest(Guid ProductId, Guid LocationId, decimal Quantity, decimal? UnitPriceNet, string? Reference);
public sealed record InventoryAdjustmentRequest(Guid ProductId, Guid LocationId, decimal Delta, string Reason);
public sealed record ConsumePartRequest(Guid ProductId, Guid LocationId, decimal Quantity, decimal? UnitPriceNet, bool RequiresApproval, string? Reference);
public sealed record ReservePartRequest(Guid ProductId, Guid LocationId, decimal Quantity);
public sealed record CreateInvoiceRequest(Guid CustomerId, Guid? WorkOrderId, DateOnly? DueDate, string? Notes, IReadOnlyList<InvoiceItemInput> Items);
public sealed record CreateFromWorkOrderRequest(DateOnly? DueDate, string? Notes);
public sealed record UpdateInvoiceRequest(DateOnly DueDate, string? Notes, IReadOnlyList<InvoiceItemInput> Items);
public sealed record RegisterPaymentRequest(decimal Amount, DateOnly? PaidOn, string Method, string? Reference);
public sealed record OperationRequest(string Title, string? Description, int EstimatedMinutes);
public sealed record OperationStatusRequest(OperationStatus Status);
public sealed record StatusRequest(WorkOrderStatus Status);
public sealed record AssignmentRequest(Guid EmployeeId);
public sealed record RolePermissionsRequest(IReadOnlyList<string> PermissionCodes);
public sealed record PermissionDto(Guid Id, string Code, string Description);
public sealed record RoleDto(Guid Id, string Name, IReadOnlyList<string> Permissions);
public sealed record StartSessionRequest(Guid? WorkOrderId, Guid? OperationId, Guid? TaskId, bool Billable, string? Description);
public sealed record TaskRequest(string Title, string? Description, WorkOrderPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes, Guid? EmployeeId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId);
public sealed record StatusTaskRequest(DomainTaskStatus Status);
public sealed record AppointmentRequest(Guid LocationId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId, Guid? EmployeeId, string EventType, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Description);
public sealed record ResourceRequest(Guid LocationId, string Name, WorkshopResourceType ResourceType, string? Description, bool IsExclusive);
public sealed record ResourceBookingRequest(Guid ResourceId, Guid? WorkOrderId, Guid? OperationId, Guid? EmployeeId, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
public sealed record ResourceBookingStatusRequest(ResourceBookingStatus Status);
public sealed record TimeClockEventRequest(string DeviceId, string CardKey, string Action);
public sealed record OfflineSyncBatchRequest(string DeviceId, IReadOnlyList<OfflineSyncEventRequest>? Events);
public sealed record OfflineSyncEventRequest(string EventId, string DeviceId, long Sequence, string CardKey, string Action, DateTimeOffset OccurredAtUtc);
public sealed record TimeClockConflictResolutionRequest(string Action, string? Note);
public sealed record TimeClockDeviceRequest(string Name, string ApiKey, Guid? LocationId, string HardwareId, string? DeviceId = null, string? DeviceType = null, string? HardwareRevision = null, string? FirmwareVersion = null);
public sealed record DeviceRemovalRequest(string Confirmation);
public sealed record RfidCardRequest(Guid EmployeeId, string CardKey, string? Label);
public sealed record FirmwarePublicationRequest(bool Published);
public sealed record TimeClockHeartbeatRequest(string? DeviceId, string? FirmwareVersion, string? DeviceType, string? HardwareRevision, string? UpdateStatus, string? LastUpdateError);
public sealed record RfidCardScanRequest(string DeviceId, string CardKey, string ScanId);
public sealed record RfidAssignmentStartRequest(string? DeviceId);

public sealed record EmployeeDto(Guid Id, Guid UserId, string EmployeeNumber, string FirstName, string LastName, string? Phone, string? JobTitle, EmploymentStatus Status, decimal WeeklyTargetHours, DateOnly EmploymentStartDate, DateOnly? EmploymentEndDate, WorkScheduleType WorkScheduleType, decimal WorkScheduleHours, int WorkingDaysMask, string? Qualifications, string? InternalNotes, Guid? LocationId, string? LocationName)
{ public static EmployeeDto From(Employee x, bool includeInternalNotes = false) => new(x.Id, x.UserId, x.EmployeeNumber, x.FirstName, x.LastName, x.Phone, x.JobTitle, x.Status, x.WeeklyTargetHours, x.EmploymentStartDate, x.EmploymentEndDate, x.WorkScheduleType, x.WorkScheduleHours, x.WorkingDaysMask, x.Qualifications, includeInternalNotes ? x.InternalNotes : null, x.LocationId, x.Location?.Name); }
public sealed record LeaveDto(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly StartDate, DateOnly EndDate, LeaveType Type, LeaveRequestStatus Status, decimal? HoursPerDay, string? Note, string? ReviewComment)
{ public static LeaveDto From(LeaveRequest x) => new(x.Id, x.EmployeeId, $"{x.Employee?.FirstName} {x.Employee?.LastName}".Trim(), x.StartDate, x.EndDate, x.Type, x.Status, x.HoursPerDay, x.Note, x.ReviewComment); }
public sealed record AttendanceDto(Guid? Id, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, AttendanceStatus? Status, AttendanceType? Type, int GrossSeconds, int BreakSeconds, int NetSeconds, IReadOnlyList<BreakDto> Breaks)
{ public static AttendanceDto? From(AttendanceEntry? x, DateTimeOffset now) => x is null ? null : new(x.Id, x.StartedAt, x.EndedAt, x.Status, x.Type, (int)((x.EndedAt ?? now) - x.StartedAt).TotalSeconds, x.Breaks.Sum(b => (int)((b.EndedAt ?? now) - b.StartedAt).TotalSeconds), (int)((x.EndedAt ?? now) - x.StartedAt).TotalSeconds - x.Breaks.Sum(b => (int)((b.EndedAt ?? now) - b.StartedAt).TotalSeconds), x.Breaks.Select(BreakDto.From).ToList()); }
public sealed record BreakDto(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, BreakStatus Status) { public static BreakDto From(BreakEntry x) => new(x.Id, x.StartedAt, x.EndedAt, x.Status); }
public sealed record AttendanceStatusDto(string State, Guid? AttendanceEntryId, AttendanceType? Type, DateTimeOffset? ClockInAt, DateTimeOffset? ActiveBreakAt, int GrossSeconds, int BreakSeconds, int NetSeconds, DateTimeOffset ServerTimestamp, string TimeZone)
{
    public static AttendanceStatusDto From(AttendanceEntry? x, DateTimeOffset now, string timeZone) => x is null
        ? new("clocked_out", null, null, null, null, 0, 0, 0, now, timeZone)
        : new(x.Breaks.Any(b => b.Status == BreakStatus.Open) ? "on_break" : "working", x.Id, x.Type, x.StartedAt, x.Breaks.SingleOrDefault(b => b.Status == BreakStatus.Open)?.StartedAt, AttendanceHistoryDto.From(x, now).GrossSeconds, AttendanceHistoryDto.From(x, now).BreakSeconds, AttendanceHistoryDto.From(x, now).NetSeconds, now, timeZone);
}
public sealed record AttendanceHistoryDto(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, AttendanceStatus Status, AttendanceType Type, int GrossSeconds, int BreakSeconds, int NetSeconds, IReadOnlyList<BreakDto> Breaks)
{
    public static AttendanceHistoryDto From(AttendanceEntry x, DateTimeOffset now) { var gross = Math.Max(0, (int)((x.EndedAt ?? now) - x.StartedAt).TotalSeconds); var breaks = x.Breaks.Sum(b => Math.Max(0, (int)((b.EndedAt ?? now) - b.StartedAt).TotalSeconds)); return new(x.Id, x.StartedAt, x.EndedAt, x.Status, x.Type, gross, breaks, Math.Max(0, gross - breaks), x.Breaks.Select(BreakDto.From).ToList()); }
}
public sealed record CustomerDto(Guid Id, string CustomerNumber, string CustomerType, string? FirstName, string? LastName, string? CompanyName, string? Email, string? Phone, string? City)
{ public static CustomerDto From(Customer x) => new(x.Id, x.CustomerNumber, x.CustomerType, x.FirstName, x.LastName, x.CompanyName, x.Email, x.Phone, x.City); public static System.Linq.Expressions.Expression<Func<Customer, CustomerDto>> Projection => x => new(x.Id, x.CustomerNumber, x.CustomerType, x.FirstName, x.LastName, x.CompanyName, x.Email, x.Phone, x.City); }
public sealed record CustomerContactDto(Guid Id, string FirstName, string LastName, string? Role, string? Email, string? Phone, string? MobilePhone, bool IsPrimary, string? Notes)
{ public static CustomerContactDto From(CustomerContact x) => new(x.Id, x.FirstName, x.LastName, x.Role, x.Email, x.Phone, x.MobilePhone, x.IsPrimary, x.Notes); }
public sealed record CustomerWorkOrderDto(Guid Id, string OrderNumber, string Title, WorkOrderStatus Status, WorkOrderPriority Priority, DateTimeOffset? ScheduledStart, DateTimeOffset CreatedAt, string? Vehicle);
public sealed record CustomerDetailDto(Guid Id, string CustomerNumber, string CustomerType, string? FirstName, string? LastName, string? CompanyName, string? Email, string? Phone, string? MobilePhone, string? Street, string? PostalCode, string? City, string? VatId, string? InternalNotes, bool IsArchived, IReadOnlyList<CustomerContactDto> Contacts, IReadOnlyList<VehicleDto> Vehicles, IReadOnlyList<CustomerWorkOrderDto> WorkOrders)
{
    public static CustomerDetailDto From(Customer x, IReadOnlyList<CustomerWorkOrderDto> orders) => new(x.Id, x.CustomerNumber, x.CustomerType, x.FirstName, x.LastName, x.CompanyName, x.Email, x.Phone, x.MobilePhone, x.Street, x.PostalCode, x.City, x.VatId, x.InternalNotes, x.IsArchived, x.Contacts.Select(CustomerContactDto.From).ToList(), x.VehicleOwnerships.Where(o => o.Vehicle is not null).Select(o => VehicleDto.From(o.Vehicle!)).ToList(), orders);
}
public sealed record VehicleDto(Guid Id, string VehicleType, string? LicensePlate, string? Vin, string? Manufacturer, string? Model, int? Mileage, string? CurrentOwner = null)
{ public static VehicleDto From(Vehicle x) => new(x.Id, x.VehicleType, x.LicensePlate, x.Vin, x.Manufacturer, x.Model, x.Mileage, x.Ownerships.Where(o => o.EndedOn == null && o.Customer != null).Select(o => o.Customer!.CompanyName ?? $"{o.Customer.FirstName} {o.Customer.LastName}").FirstOrDefault()); public static System.Linq.Expressions.Expression<Func<Vehicle, VehicleDto>> Projection => x => new(x.Id, x.VehicleType, x.LicensePlate, x.Vin, x.Manufacturer, x.Model, x.Mileage, x.Ownerships.Where(o => o.EndedOn == null).Select(o => o.Customer!.CompanyName ?? $"{o.Customer.FirstName} {o.Customer.LastName}").FirstOrDefault()); }
public sealed record LocationDto(Guid Id, string Name, string? Street, string? PostalCode, string? City, string TimeZone);
public sealed record WorkOrderDto(Guid Id, string OrderNumber, string Title, WorkOrderStatus Status, WorkOrderPriority Priority, string? CustomerName, string? Vehicle, int EstimatedMinutes, int ActualMinutes, IReadOnlyList<OperationSummaryDto> Operations)
{ public static WorkOrderDto From(WorkOrder x) => new(x.Id, x.OrderNumber, x.Title, x.Status, x.Priority, x.Customer is null ? null : (x.Customer.CompanyName ?? $"{x.Customer.FirstName} {x.Customer.LastName}"), x.Vehicle is null ? null : $"{x.Vehicle.Manufacturer} {x.Vehicle.Model} {x.Vehicle.LicensePlate}", x.EstimatedMinutes, 0, x.Operations.Select(o => new OperationSummaryDto(o.Id, o.Title, o.Status, o.EstimatedMinutes)).ToList()); public static System.Linq.Expressions.Expression<Func<WorkOrder, WorkOrderDto>> Projection => x => new(x.Id, x.OrderNumber, x.Title, x.Status, x.Priority, x.Customer!.CompanyName, x.Vehicle!.LicensePlate, x.EstimatedMinutes, 0, x.Operations.Select(o => new OperationSummaryDto(o.Id, o.Title, o.Status, o.EstimatedMinutes)).ToList()); }
public sealed record WorkOrderCalendarDto(Guid Id, string OrderNumber, string Title, WorkOrderStatus Status, WorkOrderPriority Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? DueAt, string? CustomerName, string? Vehicle, IReadOnlyList<EmployeePrintDto> Assignments);
public sealed record OperationSummaryDto(Guid Id, string Title, OperationStatus Status, int EstimatedMinutes);
public sealed record EmployeeWorkOrderDto(Guid Id, string OrderNumber, string Title, WorkOrderStatus Status, WorkOrderPriority Priority, Guid CustomerId, string? CustomerName, string? CustomerEmail, string? CustomerPhone, Guid VehicleId, string? Vehicle, string? Description, string? CustomerComplaint, string? Diagnosis, IReadOnlyList<EmployeeOperationDto> Operations)
{
    public static EmployeeWorkOrderDto From(WorkOrder x, Guid employeeId) => new(x.Id, x.OrderNumber, x.Title, x.Status, x.Priority, x.CustomerId, x.Customer is null ? null : (x.Customer.CompanyName ?? $"{x.Customer.FirstName} {x.Customer.LastName}"), x.Customer?.Email, x.Customer?.Phone ?? x.Customer?.MobilePhone, x.VehicleId, x.Vehicle is null ? null : $"{x.Vehicle.Manufacturer} {x.Vehicle.Model} {x.Vehicle.LicensePlate}", x.Description, x.CustomerComplaint, x.Diagnosis, x.Operations.Where(o => o.Assignments.Any(a => a.EmployeeId == employeeId) || x.Assignments.Any(a => a.EmployeeId == employeeId)).Select(o => new EmployeeOperationDto(o.Id, o.Title, o.Description, o.Status, o.EstimatedMinutes, o.Assignments.Any(a => a.EmployeeId == employeeId))).ToList());
}
public sealed record EmployeeOperationDto(Guid Id, string Title, string? Description, OperationStatus Status, int EstimatedMinutes, bool AssignedToMe);
public sealed record WorkOrderDetailDto(Guid Id, string OrderNumber, Guid LocationId, string LocationName, Guid CustomerId, string CustomerName, CustomerContactPrintDto Customer, Guid VehicleId, VehiclePrintDto Vehicle, string Title, string? Description, string? CustomerComplaint, string? Diagnosis, string? InternalNotes, WorkOrderStatus Status, WorkOrderPriority Priority, DateTimeOffset? ScheduledStart, DateTimeOffset? ScheduledCompletion, DateTimeOffset? ActualStart, DateTimeOffset? ActualCompletion, int EstimatedMinutes, IReadOnlyList<EmployeePrintDto> Assignments, IReadOnlyList<OperationDetailDto> Operations, IReadOnlyList<WorkOrderLineItemDto> LineItems, IReadOnlyList<WorkOrderActivityDto> Activities, VehicleReceptionDto? Reception, ApprovalStatus? ApprovalStatus, IReadOnlyList<WorkSessionDetailDto> WorkSessions)
{
    public static WorkOrderDetailDto From(WorkOrder x) => From(x, Array.Empty<WorkSession>());
    public static WorkOrderDetailDto From(WorkOrder x, IReadOnlyList<WorkSession> sessions) => new(x.Id, x.OrderNumber, x.LocationId, x.Location?.Name ?? "Werkstatt", x.CustomerId, x.Customer is null ? "" : (x.Customer.CompanyName ?? $"{x.Customer.FirstName} {x.Customer.LastName}"), new(x.Customer?.Street, x.Customer?.PostalCode, x.Customer?.City, x.Customer?.Email, x.Customer?.Phone, x.Customer?.MobilePhone), x.VehicleId, new(x.Vehicle?.VehicleType ?? "", x.Vehicle?.LicensePlate, x.Vehicle?.Vin, x.Vehicle?.Manufacturer, x.Vehicle?.Model, x.Vehicle?.Variant, x.Vehicle?.Mileage, x.Vehicle?.Color), x.Title, x.Description, x.CustomerComplaint, x.Diagnosis, x.InternalNotes, x.Status, x.Priority, x.ScheduledStart, x.ScheduledCompletion, x.ActualStart, x.ActualCompletion, x.EstimatedMinutes, x.Assignments.Where(a => a.Employee is not null).Select(a => new EmployeePrintDto(a.Employee!.Id, $"{a.Employee.FirstName} {a.Employee.LastName}", a.Employee.EmployeeNumber)).ToList(), x.Operations.Select(o => new OperationDetailDto(o.Id, o.Title, o.Description, o.EstimatedMinutes, o.Status, o.CompletedAt, o.Assignments.Where(a => a.Employee is not null).Select(a => new EmployeePrintDto(a.Employee!.Id, $"{a.Employee.FirstName} {a.Employee.LastName}", a.Employee.EmployeeNumber)).ToList())).ToList(), x.LineItems.Select(WorkOrderLineItemDto.From).ToList(), x.Activities.OrderByDescending(a => a.CreatedAt).Select(WorkOrderActivityDto.From).ToList(), x.Reception is null ? null : VehicleReceptionDto.From(x.Reception), x.Approvals.OrderByDescending(a => a.CreatedAt).Select(a => a.Status).FirstOrDefault(), sessions.Select(s => WorkSessionDetailDto.From(s, x.Operations)).ToList());
}
public sealed record CustomerContactPrintDto(string? Street, string? PostalCode, string? City, string? Email, string? Phone, string? MobilePhone);
public sealed record VehiclePrintDto(string VehicleType, string? LicensePlate, string? Vin, string? Manufacturer, string? Model, string? Variant, int? Mileage, string? Color);
public sealed record EmployeePrintDto(Guid Id, string Name, string EmployeeNumber);
public sealed record WorkSessionDetailDto(Guid Id, string EmployeeName, string? OperationName, WorkSessionStatus Status, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int ElapsedSeconds, bool Billable)
{
    public static WorkSessionDetailDto From(WorkSession x, IEnumerable<WorkOrderOperation> operations)
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = x.AccumulatedSeconds + (x.Status == WorkSessionStatus.Active ? Math.Max(0, (int)(now - x.StartedAt).TotalSeconds) : 0);
        return new(x.Id, x.Employee is null ? "Mitarbeiter" : $"{x.Employee.FirstName} {x.Employee.LastName}", operations.FirstOrDefault(o => o.Id == x.OperationId)?.Title, x.Status, x.StartedAt, x.EndedAt, elapsed, x.Billable);
    }
}
public sealed record OperationDetailDto(Guid Id, string Title, string? Description, int EstimatedMinutes, OperationStatus Status, DateTimeOffset? CompletedAt, IReadOnlyList<EmployeePrintDto> Assignments);
public sealed record WorkOrderLineItemDto(Guid Id, WorkOrderLineType LineType, string Description, decimal Quantity, string Unit, decimal UnitPriceNet, decimal TaxRate, decimal TotalNet, bool RequiresApproval, ApprovalStatus ApprovalStatus)
{ public static WorkOrderLineItemDto From(WorkOrderLineItem x) => new(x.Id, x.LineType, x.Description, x.Quantity, x.Unit, x.UnitPriceNet, x.TaxRate, x.Quantity * x.UnitPriceNet, x.RequiresApproval, x.ApprovalStatus); }
public sealed record SupplierDto(Guid Id, string Name, string? SupplierNumber, string? Email, string? Phone, string? City)
{ public static SupplierDto From(Supplier x) => new(x.Id, x.Name, x.SupplierNumber, x.Email, x.Phone, x.City); }
public sealed record ProductDto(Guid Id, string PartNumber, string? SupplierPartNumber, string? Barcode, string Name, string? Category, string Unit, decimal MinimumStock, decimal PurchasePriceNet, decimal SalesPriceNet, decimal TaxRate, Guid? SupplierId, string? SupplierName)
{ public static ProductDto From(Product x) => new(x.Id, x.PartNumber, x.SupplierPartNumber, x.Barcode, x.Name, x.Category, x.Unit, x.MinimumStock, x.PurchasePriceNet, x.SalesPriceNet, x.TaxRate, x.SupplierId, x.Supplier?.Name); public static System.Linq.Expressions.Expression<Func<Product, ProductDto>> Projection => x => new(x.Id, x.PartNumber, x.SupplierPartNumber, x.Barcode, x.Name, x.Category, x.Unit, x.MinimumStock, x.PurchasePriceNet, x.SalesPriceNet, x.TaxRate, x.SupplierId, x.Supplier!.Name); }
public sealed record InventoryStockDto(Guid Id, Guid ProductId, string PartNumber, string ProductName, string Unit, Guid LocationId, string LocationName, decimal Quantity, decimal ReservedQuantity, decimal AvailableQuantity, decimal MinimumStock);
public sealed record InvoiceListDto(Guid Id, string InvoiceNumber, Guid CustomerId, string CustomerName, Guid? WorkOrderId, InvoiceStatus Status, PaymentStatus PaymentStatus, DateOnly IssueDate, DateOnly DueDate, decimal GrossTotal, decimal PaidTotal, decimal OutstandingTotal);
public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Message, string? Link, DateTimeOffset? ReadAt, DateTimeOffset CreatedAt);
public sealed record WorkOrderActivityDto(Guid Id, string ActivityType, string Message, DateTimeOffset CreatedAt) { public static WorkOrderActivityDto From(WorkOrderActivity x) => new(x.Id, x.ActivityType, x.Message, x.CreatedAt); }
public sealed record VehicleReceptionDto(DateTimeOffset? CheckedInAt, DateTimeOffset? CheckedOutAt, int? MileageIn, int? MileageOut, decimal? FuelOrBatteryLevel, string? ExistingDamage, string? KeysAndAccessories, string? CustomerComplaint, string? HandoverNotes, string? CustomerSignature, IReadOnlyList<string>? Photos, IReadOnlyDictionary<string, bool>? Checklist, string? TestDriveNotes, string? FinalCondition) { public static VehicleReceptionDto From(VehicleReception x) => VehicleReceptionResponse.From(x) is var value ? new(value.CheckedInAt, value.CheckedOutAt, value.MileageIn, value.MileageOut, value.FuelOrBatteryLevel, value.ExistingDamage, value.KeysAndAccessories, value.CustomerComplaint, value.HandoverNotes, value.CustomerSignature, value.Photos, value.Checklist, value.TestDriveNotes, value.FinalCondition) : null!; }
public sealed record WorkSessionDto(Guid Id, Guid? WorkOrderId, Guid? OperationId, Guid? TaskId, WorkSessionStatus Status, int ElapsedSeconds, bool Billable)
{ public static WorkSessionDto From(WorkSession x, DateTimeOffset now) => new(x.Id, x.WorkOrderId, x.OperationId, x.TaskId, x.Status, x.AccumulatedSeconds + (x.Status == WorkSessionStatus.Active ? (int)(now - x.StartedAt).TotalSeconds : 0), x.Billable); }
public sealed record TaskDto(Guid Id, string Title, string? Description, DomainTaskStatus Status, WorkOrderPriority Priority, DateTimeOffset? DueAt, int EstimatedMinutes, Guid? WorkOrderId)
{ public static System.Linq.Expressions.Expression<Func<WorkTask, TaskDto>> Projection => x => new(x.Id, x.Title, x.Description, x.Status, x.Priority, x.DueAt, x.EstimatedMinutes, x.WorkOrderId); }
public sealed record RfidCardDto(Guid Id, Guid EmployeeId, string? Label, bool IsActive, DateTimeOffset CreatedAt);
public sealed record FirmwareDto(Guid Id, string Version, string DeviceType, string? HardwareRevision, long FileSize, string Sha256, string? ReleaseNotes, bool IsActive, bool IsPublished, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, string? SignatureAlgorithm, string? SigningKeyId)
{
    public static FirmwareDto From(TimeClockFirmware x) => new(x.Id, x.Version, x.DeviceType, x.HardwareRevision, x.FileSize, x.Sha256, x.ReleaseNotes, x.IsActive, x.IsPublished, x.CreatedAt, x.PublishedAt, x.SignatureAlgorithm, x.SigningKeyId);
}
public sealed record TimeClockDeviceDto(Guid Id, string? DeviceId, string Name, string HardwareId, TimeClockDeviceStatus DeviceStatus, string DeviceType, string? HardwareRevision, string FirmwareVersion, DateTimeOffset? LastSeenAt, string? UpdateStatus, string? LastUpdateError, long? LastProcessedSequence, long OfflineSnapshotVersion, bool IsActive);
public sealed record TimeClockResponse(Guid EmployeeId, string EmployeeName, string? EmployeeNumber, string DeviceName, string Action, string State, DateTimeOffset ServerTimestamp, DateTimeOffset? ClockInAt, DateTimeOffset? ClockOutAt, DateTimeOffset? ActiveBreakAt, int GrossSeconds, int BreakSeconds, int NetSeconds, DateTimeOffset? StatusSinceUtc, DateTimeOffset? LastStatusChangedAtUtc, DateTimeOffset? ClockedInAtUtc, DateTimeOffset? BreakStartedAtUtc)
{
    public string GrossTime => FormatDuration(GrossSeconds);
    public string BreakTime => FormatDuration(BreakSeconds);
    public string WorkingTime => FormatDuration(NetSeconds);

    private static string FormatDuration(int seconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
    }

    public static TimeClockResponse From(Employee employee, AttendanceEntry? current, AttendanceEntry completed, string deviceName, string action, DateTimeOffset now)
    {
        var reference = current ?? completed;
        var gross = Math.Max(0, (int)((reference.EndedAt ?? now) - reference.StartedAt).TotalSeconds);
        var breakSeconds = reference.Breaks.Sum(b => Math.Max(0, (int)((b.EndedAt ?? now) - b.StartedAt).TotalSeconds));
        var state = current is null ? "clocked_out" : current.Breaks.Any(b => b.Status == BreakStatus.Open) ? "on_break" : "working";
        var openBreak = current?.Breaks.SingleOrDefault(b => b.Status == BreakStatus.Open);
        var statusSinceUtc = openBreak?.StartedAt ?? current?.StartedAt;
        return new(employee.Id, $"{employee.FirstName} {employee.LastName}".Trim(), employee.EmployeeNumber, deviceName, action, state, now, reference.StartedAt, reference.EndedAt, openBreak?.StartedAt, gross, breakSeconds, Math.Max(0, gross - breakSeconds), statusSinceUtc, statusSinceUtc, current?.StartedAt ?? reference.StartedAt, openBreak?.StartedAt);
    }
}
