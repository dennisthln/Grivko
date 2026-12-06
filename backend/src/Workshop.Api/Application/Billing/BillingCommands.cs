using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Billing;

public sealed record InvoiceItemResponse(Guid Id, InvoiceItemType ItemType, string Description, decimal Quantity, string Unit, decimal UnitPriceNet, decimal TaxRate, decimal NetTotal, decimal TaxTotal, decimal GrossTotal);
public sealed record InvoiceResponse(Guid Id, string InvoiceNumber, Guid CustomerId, Guid? WorkOrderId, InvoiceStatus Status, PaymentStatus PaymentStatus, DateOnly IssueDate, DateOnly DueDate, decimal NetTotal, decimal TaxTotal, decimal GrossTotal, decimal PaidTotal, decimal OutstandingTotal, IReadOnlyList<InvoiceItemResponse> Items);

public sealed record CreateInvoiceCommand(Guid WorkOrderId, DateOnly? DueDate, string? Notes) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record FinalizeInvoiceCommand(Guid InvoiceId) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record RegisterPaymentCommand(Guid InvoiceId, decimal Amount, DateOnly? PaidOn, string Method, string? Reference) : IRequest<CommandResult<InvoiceResponse>>;

internal static class BillingMapping
{
    public static InvoiceResponse ToResponse(Invoice invoice) => new(invoice.Id, invoice.InvoiceNumber, invoice.CustomerId, invoice.WorkOrderId, invoice.Status, invoice.PaymentStatus, invoice.IssueDate, invoice.DueDate, invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal, invoice.PaidTotal, Math.Max(0, invoice.GrossTotal - invoice.PaidTotal), invoice.Items.OrderBy(x => x.CreatedAt).Select(x => new InvoiceItemResponse(x.Id, x.ItemType, x.Description, x.Quantity, x.Unit, x.UnitPriceNet, x.TaxRate, x.NetTotal, x.TaxTotal, x.GrossTotal)).ToList());

    public static InvoiceItemType ToInvoiceType(WorkOrderLineType type) => type switch { WorkOrderLineType.Labor => InvoiceItemType.Labor, WorkOrderLineType.Part => InvoiceItemType.Part, WorkOrderLineType.ExternalService => InvoiceItemType.ExternalService, WorkOrderLineType.Material => InvoiceItemType.Material, _ => InvoiceItemType.Other };
}

public sealed class CreateInvoiceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateInvoiceCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(CreateInvoiceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        var order = await db.WorkOrders.Include(x => x.LineItems).SingleOrDefaultAsync(x => x.Id == command.WorkOrderId && x.TenantId == tenantId, ct);
        if (order is null) return CommandResult<InvoiceResponse>.NotFound("work_order_not_found");
        if (order.Status == WorkOrderStatus.Cancelled) return CommandResult<InvoiceResponse>.Conflict("cancelled_work_order");
        if (await db.Invoices.AnyAsync(x => x.TenantId == tenantId && x.WorkOrderId == order.Id && x.Status != InvoiceStatus.Cancelled, ct)) return CommandResult<InvoiceResponse>.Conflict("work_order_already_invoiced");
        if (order.LineItems.Count == 0) return CommandResult<InvoiceResponse>.BadRequest("invoice_requires_line_items");
        var invoice = new Invoice { TenantId = tenantId, InvoiceNumber = $"DRAFT-{Guid.NewGuid():N}", CustomerId = order.CustomerId, WorkOrderId = order.Id, IssueDate = DateOnly.FromDateTime(DateTime.UtcNow), DueDate = command.DueDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)), Notes = command.Notes };
        foreach (var source in order.LineItems.Where(x => !x.RequiresApproval || x.ApprovalStatus == ApprovalStatus.Approved))
        {
            var net = Math.Round(source.Quantity * source.UnitPriceNet, 2, MidpointRounding.AwayFromZero);
            var tax = Math.Round(net * source.TaxRate / 100m, 2, MidpointRounding.AwayFromZero);
            invoice.Items.Add(new InvoiceItem { TenantId = tenantId, ItemType = BillingMapping.ToInvoiceType(source.LineType), Description = source.Description, Quantity = source.Quantity, Unit = source.Unit, UnitPriceNet = source.UnitPriceNet, TaxRate = source.TaxRate, NetTotal = net, TaxTotal = tax, GrossTotal = net + tax });
        }
        if (invoice.Items.Count == 0) return CommandResult<InvoiceResponse>.BadRequest("no_approved_line_items");
        Recalculate(invoice); db.Invoices.Add(invoice); await db.SaveChangesAsync(ct);
        return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice), 201);
    }

    internal static void Recalculate(Invoice invoice) { invoice.NetTotal = invoice.Items.Sum(x => x.NetTotal); invoice.TaxTotal = invoice.Items.Sum(x => x.TaxTotal); invoice.GrossTotal = invoice.Items.Sum(x => x.GrossTotal); invoice.PaymentStatus = invoice.PaidTotal <= 0 ? PaymentStatus.Unpaid : invoice.PaidTotal >= invoice.GrossTotal ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid; }
}

public sealed class FinalizeInvoiceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<FinalizeInvoiceCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(FinalizeInvoiceCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var invoice = await db.Invoices.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == command.InvoiceId && x.TenantId == tenantId, ct);
        if (invoice is null) return CommandResult<InvoiceResponse>.NotFound("invoice_not_found");
        if (invoice.Status != InvoiceStatus.Draft) return CommandResult<InvoiceResponse>.Conflict("invoice_already_finalized");
        var year = DateTime.UtcNow.Year; var prefix = $"INV-{year}-"; var existing = await db.Invoices.Where(x => x.TenantId == tenantId && x.InvoiceNumber.StartsWith(prefix)).Select(x => x.InvoiceNumber).ToListAsync(ct); var next = existing.Select(x => int.TryParse(x[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max() + 1;
        invoice.InvoiceNumber = $"{prefix}{next:0000}"; invoice.Status = InvoiceStatus.Finalized; invoice.FinalizedAt = DateTimeOffset.UtcNow; CreateInvoiceHandler.Recalculate(invoice); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice));
    }
}

public sealed class RegisterPaymentHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<RegisterPaymentCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(RegisterPaymentCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || command.Amount <= 0 || string.IsNullOrWhiteSpace(command.Method)) return CommandResult<InvoiceResponse>.BadRequest("invalid_payment");
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var invoice = await db.Invoices.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == command.InvoiceId && x.TenantId == tenantId, ct);
        if (invoice is null) return CommandResult<InvoiceResponse>.NotFound("invoice_not_found");
        if (invoice.Status != InvoiceStatus.Finalized) return CommandResult<InvoiceResponse>.Conflict("invoice_not_finalized");
        if (invoice.PaidTotal + command.Amount > invoice.GrossTotal) return CommandResult<InvoiceResponse>.Conflict("payment_exceeds_outstanding");
        db.Payments.Add(new Payment { TenantId = tenantId, InvoiceId = invoice.Id, Amount = command.Amount, PaidOn = command.PaidOn ?? DateOnly.FromDateTime(DateTime.UtcNow), Method = command.Method.Trim(), Reference = command.Reference?.Trim() }); invoice.PaidTotal += command.Amount; CreateInvoiceHandler.Recalculate(invoice); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice));
    }
}
