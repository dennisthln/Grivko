using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;
using DomainTaskStatus = Workshop.Api.Domain.TaskStatus;

namespace Workshop.Api.Application.Inventory;

public sealed record ProductCreatedResponse(Guid Id, string PartNumber, string Name, string Unit, decimal SalesPriceNet);
public sealed record InventoryStockResponse(Guid Id, decimal Quantity, decimal ReservedQuantity);
public sealed record ConsumedPartResponse(Guid LineItemId, Guid ProductId, decimal Quantity, decimal RemainingQuantity);
public sealed record ReservePartCommand(Guid WorkOrderId, Guid ProductId, Guid LocationId, decimal Quantity) : IRequest<CommandResult<PartReservationResponse>>;
public sealed record PartReservationResponse(Guid Id, Guid WorkOrderId, Guid ProductId, decimal Quantity, PartReservationStatus Status, Guid? ShortageTaskId);

public sealed record CreateProductCommand(
    string PartNumber,
    string? SupplierPartNumber,
    string? Barcode,
    string Name,
    string? Category,
    string Unit,
    decimal MinimumStock,
    decimal PurchasePriceNet,
    decimal SalesPriceNet,
    decimal TaxRate,
    Guid? SupplierId) : IRequest<CommandResult<ProductCreatedResponse>>;

public sealed record ReceiveInventoryCommand(
    Guid ProductId,
    Guid LocationId,
    decimal Quantity,
    decimal? UnitPriceNet,
    string? Reference) : IRequest<CommandResult<InventoryStockResponse>>;

public sealed record AdjustInventoryCommand(
    Guid ProductId,
    Guid LocationId,
    decimal Delta,
    string Reason) : IRequest<CommandResult<InventoryStockResponse>>;

public sealed record ConsumePartCommand(
    Guid WorkOrderId,
    Guid ProductId,
    Guid LocationId,
    decimal Quantity,
    decimal? UnitPriceNet,
    bool RequiresApproval,
    string? Reference) : IRequest<CommandResult<ConsumedPartResponse>>;

public sealed class CreateProductHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateProductCommand, CommandResult<ProductCreatedResponse>>
{
    public async Task<CommandResult<ProductCreatedResponse>> Handle(CreateProductCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || string.IsNullOrWhiteSpace(command.PartNumber) || string.IsNullOrWhiteSpace(command.Name)) return CommandResult<ProductCreatedResponse>.BadRequest("product_fields_required");
        var partNumber = command.PartNumber.Trim();
        if (await db.Products.AnyAsync(x => x.TenantId == tenantId && x.PartNumber == partNumber, ct)) return CommandResult<ProductCreatedResponse>.Conflict("part_number_exists");
        if (command.SupplierId is Guid supplierId && !await db.Suppliers.AnyAsync(x => x.Id == supplierId && x.TenantId == tenantId && !x.IsArchived, ct)) return CommandResult<ProductCreatedResponse>.BadRequest("supplier_not_found");
        var product = new Product { TenantId = tenantId, PartNumber = partNumber, SupplierPartNumber = command.SupplierPartNumber?.Trim(), Barcode = command.Barcode?.Trim(), Name = command.Name.Trim(), Category = command.Category?.Trim(), Unit = string.IsNullOrWhiteSpace(command.Unit) ? "Stk." : command.Unit.Trim(), MinimumStock = command.MinimumStock, PurchasePriceNet = command.PurchasePriceNet, SalesPriceNet = command.SalesPriceNet, TaxRate = command.TaxRate, SupplierId = command.SupplierId };
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return CommandResult<ProductCreatedResponse>.Success(new(product.Id, product.PartNumber, product.Name, product.Unit, product.SalesPriceNet), 201);
    }
}

public sealed class ReceiveInventoryHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ReceiveInventoryCommand, CommandResult<InventoryStockResponse>>
{
    public async Task<CommandResult<InventoryStockResponse>> Handle(ReceiveInventoryCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.Quantity <= 0) return CommandResult<InventoryStockResponse>.BadRequest("positive_quantity_required");
        if (!await db.Products.AnyAsync(x => x.Id == command.ProductId && x.TenantId == tenantId && x.IsActive, ct) || !await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<InventoryStockResponse>.NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var stock = await db.InventoryStocks.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ProductId == command.ProductId && x.LocationId == command.LocationId, ct);
        var isNew = stock is null;
        stock ??= new InventoryStock { TenantId = tenantId, ProductId = command.ProductId, LocationId = command.LocationId };
        stock.Quantity += command.Quantity;
        if (isNew) db.InventoryStocks.Add(stock);
        db.StockMovements.Add(new StockMovement { TenantId = tenantId, ProductId = command.ProductId, LocationId = command.LocationId, MovementType = StockMovementType.Receipt, Quantity = command.Quantity, UnitPriceNet = command.UnitPriceNet, Reference = command.Reference, CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<InventoryStockResponse>.Success(new(stock.Id, stock.Quantity, stock.ReservedQuantity));
    }
}

public sealed class AdjustInventoryHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<AdjustInventoryCommand, CommandResult<InventoryStockResponse>>
{
    public async Task<CommandResult<InventoryStockResponse>> Handle(AdjustInventoryCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.Delta == 0 || string.IsNullOrWhiteSpace(command.Reason)) return CommandResult<InventoryStockResponse>.BadRequest("adjustment_delta_and_reason_required");
        if (!await db.Products.AnyAsync(x => x.Id == command.ProductId && x.TenantId == tenantId, ct) || !await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<InventoryStockResponse>.NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var stock = await db.InventoryStocks.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ProductId == command.ProductId && x.LocationId == command.LocationId, ct);
        if (stock is null && command.Delta < 0) return CommandResult<InventoryStockResponse>.Conflict("stock_would_be_negative");
        var isNew = stock is null;
        stock ??= new InventoryStock { TenantId = tenantId, ProductId = command.ProductId, LocationId = command.LocationId };
        if (stock.Quantity + command.Delta < stock.ReservedQuantity) return CommandResult<InventoryStockResponse>.Conflict("stock_would_be_below_reserved");
        stock.Quantity += command.Delta; if (isNew) db.InventoryStocks.Add(stock);
        db.StockMovements.Add(new StockMovement { TenantId = tenantId, ProductId = command.ProductId, LocationId = command.LocationId, MovementType = StockMovementType.Adjustment, Quantity = command.Delta, Reference = command.Reason.Trim(), CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<InventoryStockResponse>.Success(new(stock.Id, stock.Quantity, stock.ReservedQuantity));
    }
}

public sealed class ConsumePartHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ConsumePartCommand, CommandResult<ConsumedPartResponse>>
{
    public async Task<CommandResult<ConsumedPartResponse>> Handle(ConsumePartCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.Quantity <= 0) return CommandResult<ConsumedPartResponse>.BadRequest("positive_quantity_required");
        var order = await db.WorkOrders.SingleOrDefaultAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct);
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == command.ProductId && x.TenantId == tenantId && x.IsActive, ct);
        if (order is null || product is null || !await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<ConsumedPartResponse>.NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var stock = await db.InventoryStocks.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ProductId == product.Id && x.LocationId == command.LocationId, ct);
        if (stock is null || stock.Quantity - stock.ReservedQuantity < command.Quantity) return CommandResult<ConsumedPartResponse>.Conflict("insufficient_available_stock");
        stock.Quantity -= command.Quantity;
        var item = new WorkOrderLineItem { TenantId = tenantId, WorkOrderId = order.Id, ProductId = product.Id, LineType = WorkOrderLineType.Part, Description = product.Name, Quantity = command.Quantity, Unit = product.Unit, UnitPriceNet = command.UnitPriceNet ?? product.SalesPriceNet, TaxRate = product.TaxRate, RequiresApproval = command.RequiresApproval, ApprovalStatus = command.RequiresApproval ? ApprovalStatus.Pending : ApprovalStatus.Approved };
        db.WorkOrderLineItems.Add(item);
        db.StockMovements.Add(new StockMovement { TenantId = tenantId, ProductId = product.Id, LocationId = command.LocationId, WorkOrderId = order.Id, MovementType = StockMovementType.Issue, Quantity = -command.Quantity, UnitPriceNet = product.PurchasePriceNet, Reference = command.Reference, CreatedByUserId = tenant.UserId });
        db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = order.Id, ActivityType = "part_consumed", Message = $"Teil aus Lager entnommen: {product.Name} ({command.Quantity:0.###} {product.Unit})", CreatedByUserId = tenant.UserId });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<ConsumedPartResponse>.Success(new(item.Id, product.Id, command.Quantity, stock.Quantity), 201);
    }
}

public sealed class ReservePartHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<ReservePartCommand, CommandResult<PartReservationResponse>>
{
    public async Task<CommandResult<PartReservationResponse>> Handle(ReservePartCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.Quantity <= 0) return CommandResult<PartReservationResponse>.BadRequest("positive_quantity_required");
        var order = await db.WorkOrders.SingleOrDefaultAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct);
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == command.ProductId && x.TenantId == tenantId && x.IsActive, ct);
        if (order is null || product is null || !await db.Locations.AnyAsync(x => x.Id == command.LocationId && x.TenantId == tenantId, ct)) return CommandResult<PartReservationResponse>.NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var stock = await db.InventoryStocks.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ProductId == product.Id && x.LocationId == command.LocationId, ct);
        var available = stock?.Quantity - stock?.ReservedQuantity ?? 0;
        var reservation = new PartReservation { TenantId = tenantId, WorkOrderId = order.Id, ProductId = product.Id, LocationId = command.LocationId, Quantity = command.Quantity, Status = available >= command.Quantity ? PartReservationStatus.Reserved : PartReservationStatus.Shortage };
        db.PartReservations.Add(reservation);
        if (reservation.Status == PartReservationStatus.Reserved) stock!.ReservedQuantity += command.Quantity;
        else
        {
            var task = new WorkTask { TenantId = tenantId, Title = $"Fehlteil beschaffen: {product.Name}", Description = $"Für {order.OrderNumber} werden {command.Quantity:0.###} {product.Unit} benötigt.", Status = DomainTaskStatus.Blocked, Priority = MapPriority(order.Priority), EstimatedMinutes = 15, CreatedByUserId = tenant.UserId ?? Guid.Empty, WorkOrderId = order.Id, VehicleId = order.VehicleId, CustomerId = order.CustomerId };
            db.Tasks.Add(task); reservation.ShortageTaskId = task.Id;
            db.WorkOrderActivities.Add(new WorkOrderActivity { TenantId = tenantId, WorkOrderId = order.Id, ActivityType = "part_shortage_created", Message = $"Fehlteil-Aufgabe erstellt: {product.Name} ({command.Quantity:0.###} {product.Unit})", CreatedByUserId = tenant.UserId });
        }
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<PartReservationResponse>.Success(new(reservation.Id, reservation.WorkOrderId, reservation.ProductId, reservation.Quantity, reservation.Status, reservation.ShortageTaskId), 201);
    }

    private static WorkPriority MapPriority(WorkOrderPriority priority) => priority switch
    {
        WorkOrderPriority.Low => WorkPriority.Low,
        WorkOrderPriority.Normal => WorkPriority.Normal,
        WorkOrderPriority.High => WorkPriority.High,
        WorkOrderPriority.Urgent => WorkPriority.Urgent,
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, "Unknown work order priority.")
    };
}
