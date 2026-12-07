using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Billing;

public sealed record InvoiceItemInput(InvoiceItemType ItemType, string Description, decimal Quantity, string Unit, decimal UnitPriceNet, decimal TaxRate);
public sealed record InvoiceItemResponse(Guid Id, InvoiceItemType ItemType, string Description, decimal Quantity, string Unit, decimal UnitPriceNet, decimal TaxRate, decimal NetTotal, decimal TaxTotal, decimal GrossTotal);
public sealed record PaymentResponse(Guid Id, decimal Amount, DateOnly PaidOn, string Method, string? Reference);
public sealed record InvoiceCustomerContext(string CustomerType, string? FirstName, string? LastName, string? CompanyName, string? Email, string? Phone, string? Street, string? PostalCode, string? City, string? VatId);
public sealed record InvoiceResponse(Guid Id, string InvoiceNumber, Guid CustomerId, Guid? WorkOrderId, InvoiceStatus Status, PaymentStatus PaymentStatus, DateOnly IssueDate, DateOnly DueDate, decimal NetTotal, decimal TaxTotal, decimal GrossTotal, decimal PaidTotal, decimal OutstandingTotal, IReadOnlyList<InvoiceItemResponse> Items, IReadOnlyList<PaymentResponse>? Payments = null, string? Notes = null, InvoiceCustomerContext? Customer = null, string? WorkOrderNumber = null);
public sealed record CreateInvoiceCommand(Guid CustomerId, Guid? WorkOrderId, DateOnly? DueDate, string? Notes, IReadOnlyList<InvoiceItemInput> Items) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record UpdateInvoiceCommand(Guid InvoiceId, DateOnly DueDate, string? Notes, IReadOnlyList<InvoiceItemInput> Items) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record CreateFromWorkOrderCommand(Guid WorkOrderId, DateOnly? DueDate, string? Notes) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record FinalizeInvoiceCommand(Guid InvoiceId) : IRequest<CommandResult<InvoiceResponse>>;
public sealed record RegisterPaymentCommand(Guid InvoiceId, decimal Amount, DateOnly? PaidOn, string Method, string? Reference) : IRequest<CommandResult<InvoiceResponse>>;

internal static class BillingMapping
{
    public static InvoiceResponse ToResponse(Invoice invoice, bool payments = false) => new(invoice.Id, invoice.InvoiceNumber, invoice.CustomerId, invoice.WorkOrderId, invoice.Status, invoice.PaymentStatus, invoice.IssueDate, invoice.DueDate, invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal, invoice.PaidTotal, Math.Max(0, invoice.GrossTotal - invoice.PaidTotal), invoice.Items.OrderBy(x => x.CreatedAt).Select(x => new InvoiceItemResponse(x.Id, x.ItemType, x.Description, x.Quantity, x.Unit, x.UnitPriceNet, x.TaxRate ?? 0m, x.NetTotal, x.TaxTotal, x.GrossTotal)).ToList(), payments ? invoice.Payments.OrderBy(x => x.PaidOn).ThenBy(x => x.CreatedAt).Select(x => new PaymentResponse(x.Id,x.Amount,x.PaidOn,x.Method,x.Reference)).ToList() : null, invoice.Notes, invoice.Customer is null ? null : new InvoiceCustomerContext(invoice.Customer.CustomerType,invoice.Customer.FirstName,invoice.Customer.LastName,invoice.Customer.CompanyName,invoice.Customer.Email,invoice.Customer.Phone,invoice.Customer.Street,invoice.Customer.PostalCode,invoice.Customer.City,invoice.Customer.VatId), invoice.WorkOrder?.OrderNumber);
    public static InvoiceItemType ToInvoiceType(WorkOrderLineType type) => type switch { WorkOrderLineType.Labor => InvoiceItemType.Labor, WorkOrderLineType.Part => InvoiceItemType.Part, WorkOrderLineType.ExternalService => InvoiceItemType.ExternalService, WorkOrderLineType.Material => InvoiceItemType.Material, _ => InvoiceItemType.Other };
    public static bool Valid(IReadOnlyList<InvoiceItemInput>? items) => items is { Count: > 0 and <= 200 } && items.All(x => !string.IsNullOrWhiteSpace(x.Description) && x.Description.Length <= 500 && !string.IsNullOrWhiteSpace(x.Unit) && x.Unit.Length <= 30 && Enum.IsDefined(x.ItemType) && x.Quantity > 0 && x.Quantity <= 1_000_000 && x.UnitPriceNet >= 0 && x.UnitPriceNet <= 1_000_000_000 && x.TaxRate is >= 0 and <= 100 && decimal.Round(x.Quantity * x.UnitPriceNet, 2) <= 9999999999m);
    public static void SetItems(Invoice invoice, IReadOnlyList<InvoiceItemInput> inputs)
    {
        invoice.Items.Clear();
        foreach (var x in inputs)
        {
            var net = Round(x.Quantity * x.UnitPriceNet); var tax = Round(net * x.TaxRate / 100m);
            invoice.Items.Add(new InvoiceItem { TenantId = invoice.TenantId, ItemType = x.ItemType, Description = x.Description.Trim(), Quantity = x.Quantity, Unit = x.Unit.Trim(), UnitPriceNet = x.UnitPriceNet, TaxRate = x.TaxRate, NetTotal = net, TaxTotal = tax, GrossTotal = net + tax });
        }
        Recalculate(invoice);
    }
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public static void Recalculate(Invoice invoice) { invoice.NetTotal = invoice.Items.Sum(x => x.NetTotal); invoice.TaxTotal = invoice.Items.Sum(x => x.TaxTotal); invoice.GrossTotal = invoice.Items.Sum(x => x.GrossTotal); invoice.PaymentStatus = invoice.PaidTotal <= 0 ? PaymentStatus.Unpaid : invoice.PaidTotal >= invoice.GrossTotal ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid; }
}

public sealed class CreateInvoiceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateInvoiceCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(CreateInvoiceCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tid) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        if (c.WorkOrderId is not null) return CommandResult<InvoiceResponse>.BadRequest("work_order_invoices_must_use_from_work_order");
        if (!BillingMapping.Valid(c.Items) || string.IsNullOrWhiteSpace(c.Notes) == false && c.Notes!.Length > 4000) return CommandResult<InvoiceResponse>.BadRequest("invalid_invoice_items");
        var customer=await db.Customers.SingleOrDefaultAsync(x => x.Id == c.CustomerId && x.TenantId == tid, ct); if (customer is null) return CommandResult<InvoiceResponse>.NotFound("customer_not_found");
        WorkOrder? workOrder=null; if(c.WorkOrderId is Guid wid){workOrder=await db.WorkOrders.SingleOrDefaultAsync(x=>x.Id==wid&&x.TenantId==tid&&x.CustomerId==c.CustomerId,ct);if(workOrder is null)return CommandResult<InvoiceResponse>.BadRequest("work_order_customer_mismatch");}
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var invoice = new Invoice { TenantId = tid, InvoiceNumber = $"DRAFT-{Guid.NewGuid():N}", CustomerId = c.CustomerId, Customer=customer, WorkOrderId = c.WorkOrderId, WorkOrder=workOrder, IssueDate = today, DueDate = c.DueDate ?? today.AddDays(14), Notes = c.Notes?.Trim() };
        BillingMapping.SetItems(invoice, c.Items); db.Invoices.Add(invoice); await db.SaveChangesAsync(ct); return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice), 201);
    }
}

public sealed class UpdateInvoiceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<UpdateInvoiceCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(UpdateInvoiceCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tid) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        if (!BillingMapping.Valid(c.Items) || (c.Notes?.Length ?? 0) > 4000) return CommandResult<InvoiceResponse>.BadRequest("invalid_invoice_items");
        var invoice = await db.Invoices.Include(x => x.Items).Include(x=>x.Customer).Include(x=>x.WorkOrder).SingleOrDefaultAsync(x => x.Id == c.InvoiceId && x.TenantId == tid, ct);
        if (invoice is null) return CommandResult<InvoiceResponse>.NotFound("invoice_not_found"); if (invoice.Status != InvoiceStatus.Draft) return CommandResult<InvoiceResponse>.Conflict("invoice_not_draft");
        if(invoice.WorkOrderId is not null && !SameItems(invoice.Items,c.Items)) return CommandResult<InvoiceResponse>.Conflict("work_order_invoice_items_immutable");
        if(invoice.WorkOrderId is null) BillingMapping.SetItems(invoice, c.Items);
        invoice.DueDate = c.DueDate; invoice.Notes = c.Notes?.Trim(); invoice.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice));
    }

    private static bool SameItems(ICollection<InvoiceItem> existing,IReadOnlyList<InvoiceItemInput> requested)
    {
        if(existing.Count!=requested.Count)return false; var remaining=existing.ToList();
        foreach(var x in requested){var i=remaining.FindIndex(y=>y.ItemType==x.ItemType&&y.Description==x.Description.Trim()&&y.Quantity==x.Quantity&&y.Unit==x.Unit.Trim()&&y.UnitPriceNet==x.UnitPriceNet&&y.TaxRate==x.TaxRate);if(i<0)return false;remaining.RemoveAt(i);} return remaining.Count==0;
    }
}

public sealed class CreateFromWorkOrderHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<CreateFromWorkOrderCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(CreateFromWorkOrderCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tid) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        var order = await db.WorkOrders.Include(x => x.Customer).Include(x => x.LineItems).SingleOrDefaultAsync(x => x.Id == c.WorkOrderId && x.TenantId == tid, ct); if (order is null) return CommandResult<InvoiceResponse>.NotFound("work_order_not_found");
        if (order.Status == WorkOrderStatus.Cancelled) return CommandResult<InvoiceResponse>.Conflict("cancelled_work_order");
        if (await db.Invoices.AnyAsync(x => x.TenantId == tid && x.WorkOrderId == order.Id && x.Status != InvoiceStatus.Cancelled, ct)) return CommandResult<InvoiceResponse>.Conflict("work_order_already_invoiced");
        var lines = order.LineItems.Where(x => !x.RequiresApproval || x.ApprovalStatus == ApprovalStatus.Approved).Select(x => new InvoiceItemInput(BillingMapping.ToInvoiceType(x.LineType),x.Description,x.Quantity,x.Unit,x.UnitPriceNet,x.TaxRate)).ToList();
        if (!BillingMapping.Valid(lines)) return CommandResult<InvoiceResponse>.BadRequest("no_approved_line_items");
        if(order.Customer is null||order.Customer.TenantId!=tid)return CommandResult<InvoiceResponse>.Conflict("invoice_relation_invalid");
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var invoice = new Invoice { TenantId=tid, InvoiceNumber=$"DRAFT-{Guid.NewGuid():N}", CustomerId=order.CustomerId, Customer=order.Customer, WorkOrderId=order.Id, WorkOrder=order, IssueDate=today, DueDate=c.DueDate ?? today.AddDays(14), Notes=c.Notes?.Trim() };
        BillingMapping.SetItems(invoice,lines); db.Invoices.Add(invoice); await db.SaveChangesAsync(ct); return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice),201);
    }
}

public sealed class FinalizeInvoiceHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<FinalizeInvoiceCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(FinalizeInvoiceCommand c, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tid) return CommandResult<InvoiceResponse>.BadRequest("tenant_context_missing");
        for(var attempt=1;attempt<=3;attempt++)
        {
            try { return await FinalizeAttempt(c,tid,ct); }
            catch(Exception ex) when(IsSerializationFailure(ex))
            {
                db.ChangeTracker.Clear();
                if(attempt==3)return CommandResult<InvoiceResponse>.Conflict("invoice_finalization_retry_exhausted");
                await Task.Delay(TimeSpan.FromMilliseconds(25*attempt),ct);
            }
        }
        return CommandResult<InvoiceResponse>.Conflict("invoice_finalization_retry_exhausted");
    }

    private async Task<CommandResult<InvoiceResponse>> FinalizeAttempt(FinalizeInvoiceCommand c,Guid tid,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        try
        {
            var invoice=await db.Invoices.Include(x=>x.Items).Include(x=>x.Customer).Include(x=>x.WorkOrder).SingleOrDefaultAsync(x=>x.Id==c.InvoiceId&&x.TenantId==tid,ct);
            if(invoice is null)return CommandResult<InvoiceResponse>.NotFound("invoice_not_found"); if(invoice.Status!=InvoiceStatus.Draft)return CommandResult<InvoiceResponse>.Conflict("invoice_not_draft");
            if(!await db.Customers.AnyAsync(x=>x.Id==invoice.CustomerId&&x.TenantId==tid,ct) || invoice.WorkOrderId is Guid wid && !await db.WorkOrders.AnyAsync(x=>x.Id==wid&&x.TenantId==tid&&x.CustomerId==invoice.CustomerId,ct)) return CommandResult<InvoiceResponse>.Conflict("invoice_relation_invalid");
            BillingMapping.Recalculate(invoice); var now=DateTimeOffset.UtcNow; var year=now.Year; var prefix=$"INV-{year}-"; var seller=await db.Tenants.AsNoTracking().SingleAsync(x=>x.Id==tid,ct);
            var max=await db.Invoices.Where(x=>x.TenantId==tid&&x.Status==InvoiceStatus.Finalized&&x.InvoiceNumber.StartsWith(prefix)).Select(x=>x.InvoiceNumber).ToListAsync(ct);
            var prior=max.Select(x=>int.TryParse(x[prefix.Length..],out var n)?n:0).DefaultIfEmpty(0).Max();
            var settings=await db.LetterSettings.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tid,ct);
            var counters=await db.Database.SqlQuery<int>($"INSERT INTO invoice_number_counters (\"TenantId\",\"Year\",\"LastNumber\") VALUES ({tid},{year},{prior+1}) ON CONFLICT (\"TenantId\",\"Year\") DO UPDATE SET \"LastNumber\"=GREATEST(invoice_number_counters.\"LastNumber\",{prior})+1 RETURNING \"LastNumber\" AS \"Value\"").ToListAsync(ct);
            var number=counters.Single(); invoice.InvoiceNumber=$"{prefix}{number:0000}"; invoice.SellerSnapshotJson=JsonSerializer.Serialize(new { CompanyName=settings?.CompanyName??seller.Name, SenderLine=settings?.SenderLine, Street=settings?.Street, PostalCode=settings?.PostalCode, City=settings?.City, Phone=settings?.Phone, Email=settings?.Email, Website=settings?.Website, TaxNumber=settings?.TaxNumber, BankDetails=settings?.BankDetails, FooterText=settings?.FooterText }); invoice.RecipientSnapshotJson=JsonSerializer.Serialize(new { invoice.Customer!.CustomerType, invoice.Customer.FirstName, invoice.Customer.LastName, invoice.Customer.CompanyName, invoice.Customer.Email, invoice.Customer.Phone, invoice.Customer.Street, invoice.Customer.PostalCode, invoice.Customer.City, invoice.Customer.VatId }); invoice.Status=InvoiceStatus.Finalized; invoice.FinalizedAt=now; invoice.UpdatedAt=now;
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice));
        }
        catch(Exception ex) when(IsSerializationFailure(ex))
        {
            await tx.RollbackAsync(CancellationToken.None); throw;
        }
    }

    private static bool IsSerializationFailure(Exception ex)
    {
        for(Exception? current=ex;current is not null;current=current.InnerException)
            if(current is Npgsql.PostgresException pg && pg.SqlState=="40001") return true;
        return false;
    }
}

public sealed class RegisterPaymentHandler(WorkshopDbContext db, ITenantContext tenant) : IRequestHandler<RegisterPaymentCommand, CommandResult<InvoiceResponse>>
{
    public async Task<CommandResult<InvoiceResponse>> Handle(RegisterPaymentCommand c,CancellationToken ct)
    {
        if(tenant.TenantId is not Guid tid||c.Amount<=0||c.Amount>9999999999m||decimal.Round(c.Amount,2)!=c.Amount||string.IsNullOrWhiteSpace(c.Method)||c.Method.Length>80||(c.Reference?.Length??0)>240)return CommandResult<InvoiceResponse>.BadRequest("invalid_payment");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct); var invoice=await db.Invoices.Include(x=>x.Items).Include(x=>x.Payments).Include(x=>x.Customer).Include(x=>x.WorkOrder).SingleOrDefaultAsync(x=>x.Id==c.InvoiceId&&x.TenantId==tid,ct);
        if(invoice is null)return CommandResult<InvoiceResponse>.NotFound("invoice_not_found"); if(invoice.Status!=InvoiceStatus.Finalized)return CommandResult<InvoiceResponse>.Conflict("invoice_not_finalized"); if(invoice.PaidTotal+c.Amount>invoice.GrossTotal)return CommandResult<InvoiceResponse>.Conflict("payment_exceeds_outstanding");
        invoice.Payments.Add(new Payment{TenantId=tid,InvoiceId=invoice.Id,Amount=c.Amount,PaidOn=c.PaidOn??DateOnly.FromDateTime(DateTime.UtcNow),Method=c.Method.Trim(),Reference=c.Reference?.Trim()}); invoice.PaidTotal+=c.Amount; BillingMapping.Recalculate(invoice); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return CommandResult<InvoiceResponse>.Success(BillingMapping.ToResponse(invoice,true));
    }
}
