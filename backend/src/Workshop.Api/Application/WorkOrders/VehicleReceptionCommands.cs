using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.WorkOrders;

public sealed record SaveVehicleReceptionCommand(Guid WorkOrderId, bool CheckedIn, bool CheckedOut, int? MileageIn, int? MileageOut, decimal? FuelOrBatteryLevel, string? ExistingDamage, string? KeysAndAccessories, string? CustomerComplaint, string? HandoverNotes, string? CustomerSignature, IReadOnlyList<string>? Photos, IReadOnlyDictionary<string, bool>? Checklist, string? TestDriveNotes, string? FinalCondition) : IRequest<CommandResult<VehicleReceptionResponse>>;

public sealed class SaveVehicleReceptionHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<SaveVehicleReceptionCommand, CommandResult<VehicleReceptionResponse>>
{
    public async Task<CommandResult<VehicleReceptionResponse>> Handle(SaveVehicleReceptionCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<VehicleReceptionResponse>.BadRequest("tenant_context_missing");
        var order = await db.WorkOrders.Include(x => x.Vehicle).SingleOrDefaultAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct); if (order is null) return CommandResult<VehicleReceptionResponse>.NotFound("work_order_not_found");
        if (command.MileageIn is < 0 || command.MileageOut is < 0 || command.FuelOrBatteryLevel is < 0 or > 100 || command.MileageOut is not null && command.MileageIn is not null && command.MileageOut < command.MileageIn) return CommandResult<VehicleReceptionResponse>.BadRequest("invalid_reception_values");
        var reception = await db.VehicleReceptions.SingleOrDefaultAsync(x => x.WorkOrderId == command.WorkOrderId && x.TenantId == tenantId, ct);
        var isNew = reception is null;
        reception ??= new VehicleReception { TenantId = tenantId, WorkOrderId = command.WorkOrderId };
        var now = DateTimeOffset.UtcNow;
        if (command.CheckedIn) reception.CheckedInAt ??= now;
        if (command.CheckedOut) reception.CheckedOutAt = now;
        reception.MileageIn = command.MileageIn ?? reception.MileageIn; reception.MileageOut = command.MileageOut ?? reception.MileageOut; reception.FuelOrBatteryLevel = command.FuelOrBatteryLevel ?? reception.FuelOrBatteryLevel;
        if (command.Photos is { Count: > 5 } || command.Photos?.Any(photo => photo.Length > 2_000_000 || !photo.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) == true) return CommandResult<VehicleReceptionResponse>.BadRequest("invalid_reception_photo");
        reception.ExistingDamage = command.ExistingDamage ?? reception.ExistingDamage; reception.KeysAndAccessories = command.KeysAndAccessories ?? reception.KeysAndAccessories; reception.CustomerComplaint = command.CustomerComplaint ?? reception.CustomerComplaint; reception.HandoverNotes = command.HandoverNotes ?? reception.HandoverNotes; reception.CustomerSignature = command.CustomerSignature ?? reception.CustomerSignature; reception.PhotosJson = command.Photos is null ? reception.PhotosJson : JsonSerializer.Serialize(command.Photos); reception.ChecklistJson = command.Checklist is null ? reception.ChecklistJson : JsonSerializer.Serialize(command.Checklist); reception.TestDriveNotes = command.TestDriveNotes ?? reception.TestDriveNotes; reception.FinalCondition = command.FinalCondition ?? reception.FinalCondition; reception.UpdatedAt = now;
        if (!string.IsNullOrWhiteSpace(command.CustomerComplaint)) order.CustomerComplaint = command.CustomerComplaint.Trim();
        if (order.Vehicle is not null && command.MileageIn is int mileageIn && (order.Vehicle.Mileage is null || mileageIn > order.Vehicle.Mileage)) order.Vehicle.Mileage = mileageIn;
        if (order.Vehicle is not null && command.MileageOut is int mileageOut && (order.Vehicle.Mileage is null || mileageOut > order.Vehicle.Mileage)) order.Vehicle.Mileage = mileageOut;
        if (command.CheckedIn && order.Status == WorkOrderStatus.VehicleExpected) order.Status = WorkOrderStatus.VehicleReceived;
        if (isNew) db.VehicleReceptions.Add(reception);
        var eventType = command.CheckedOut ? "handover" : command.CheckedIn ? "reception" : "reception_updated";
        db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = command.WorkOrderId, ActivityType = eventType, Message = command.CheckedOut ? "Fahrzeugübergabe dokumentiert." : command.CheckedIn ? "Fahrzeugannahme dokumentiert." : "Fahrzeugannahme aktualisiert.", CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); return CommandResult<VehicleReceptionResponse>.Success(VehicleReceptionResponse.From(reception));
    }
}

public sealed record VehicleReceptionResponse(DateTimeOffset? CheckedInAt, DateTimeOffset? CheckedOutAt, int? MileageIn, int? MileageOut, decimal? FuelOrBatteryLevel, string? ExistingDamage, string? KeysAndAccessories, string? CustomerComplaint, string? HandoverNotes, string? CustomerSignature, IReadOnlyList<string>? Photos, IReadOnlyDictionary<string, bool>? Checklist, string? TestDriveNotes, string? FinalCondition)
{
    public static VehicleReceptionResponse From(VehicleReception x)
    {
        IReadOnlyList<string>? photos = null;
        IReadOnlyDictionary<string, bool>? checklist = null;
        if (!string.IsNullOrWhiteSpace(x.PhotosJson)) { try { photos = JsonSerializer.Deserialize<List<string>>(x.PhotosJson); } catch (JsonException) { } }
        if (!string.IsNullOrWhiteSpace(x.ChecklistJson)) { try { checklist = JsonSerializer.Deserialize<Dictionary<string, bool>>(x.ChecklistJson); } catch (JsonException) { } }
        return new(x.CheckedInAt, x.CheckedOutAt, x.MileageIn, x.MileageOut, x.FuelOrBatteryLevel, x.ExistingDamage, x.KeysAndAccessories, x.CustomerComplaint, x.HandoverNotes, x.CustomerSignature, photos, checklist, x.TestDriveNotes, x.FinalCondition);
    }
}
