using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public sealed record BillingProfileRequest(string SellerName, string Street, string PostalCode, string City, string CountryCode, string? TaxNumber, string? VatId, string TaxRegime, DateOnly EffectiveDate, string? BankName = null, string? Iban = null, string? Bic = null, string? Phone = null, string? Email = null, string? Website = null);
public sealed record InvoiceLineRequest(string Type, string Description, decimal Quantity, string Unit, string UnitNet, string DiscountKind, string DiscountValue, string TaxCategory, string? TaxRate, string? TaxReason);
public sealed record InvoiceRecipientRequest(string? LegalName, string? Street, string? PostalCode, string? City, string? CountryCode, string? Email, string? Phone, string? VatId);
public sealed record InvoiceCreateRequest(Guid CustomerId, Guid? WorkOrderId, string Kind, DateOnly? IssueDate, DateOnly? DueDate, DateOnly? ServiceDate, DateOnly? ServicePeriodStart, DateOnly? ServicePeriodEnd, string Currency, string TemplateKey, string? Notes, IReadOnlyList<InvoiceLineRequest> Items, Guid? OriginalInvoiceId = null, string? Reason = null, InvoiceRecipientRequest? Recipient = null);
public sealed record InvoiceUpdateRequest(string ExpectedVersion, DateOnly? ServiceDate, DateOnly? ServicePeriodStart, DateOnly? ServicePeriodEnd, string TemplateKey, string? Notes, IReadOnlyList<InvoiceLineRequest> Items, InvoiceRecipientRequest? Recipient = null);
public sealed record InvoiceFinalizeRequest(string ExpectedVersion);
public sealed record InvoicePreviewRequest(string? TemplateKey);
public sealed record InvoiceCorrectionRequest(string Kind, DateOnly? IssueDate, DateOnly? ServiceDate, DateOnly? ServicePeriodStart, DateOnly? ServicePeriodEnd, string? TemplateKey, string Reason, IReadOnlyList<InvoiceLineRequest> Items);
public sealed record InvoiceTaxAllocation(string TaxCategory, decimal? TaxRate, string? TaxReason, string AllocatedAmount, string AllocatedTaxAmount);
public sealed record InvoiceSettlementRequest(Guid AdvanceInvoiceId, string Amount, IReadOnlyList<InvoiceTaxAllocation> AllocationsByTaxGroup);
public sealed record InvoicePaymentRequest(string Amount, DateTimeOffset ReceivedAt, string Method, string? ExternalReference, string? Note);
public sealed record InvoiceReversalRequest(string Reason);

public sealed record BillingProfileDto(string SellerName, string Street, string PostalCode, string City, string CountryCode, string? TaxNumber, string? VatId, string TaxRegime, DateOnly EffectiveDate, string TaxPolicyVersion, string? SmallBusinessWording, string? BankName = null, string? Iban = null, string? Bic = null, string? Phone = null, string? Email = null, string? Website = null);
public sealed record InvoiceTemplateDto(string Key, string Name, string Description, bool PreviewAvailable, string RenderVersion);
public sealed record InvoiceLineDto(Guid Id, string Type, string Description, decimal Quantity, string Unit, decimal UnitNet, string DiscountKind, decimal DiscountValue, decimal Discount, string TaxCategory, decimal? TaxRate, string? TaxReason, decimal Net, decimal Tax, decimal Gross);
public sealed record InvoiceTaxGroupDto(string TaxCategory, decimal? TaxRate, string? Reason, decimal TaxableBasis, decimal Discount, decimal TaxAmount, decimal GrossAmount);
public sealed record InvoiceRelationDto(string Relation, Guid InvoiceId, string? InvoiceNumber, decimal? Amount, string? Reason);
public sealed record InvoiceAllocationDto(string TaxCategory, decimal? TaxRate, string? TaxReason, decimal AllocatedAmount, decimal AllocatedTaxAmount);
public sealed record InvoiceSettlementDto(Guid AdvanceInvoiceId, string? AdvanceInvoiceNumber, decimal AllocatedAmount, IReadOnlyList<InvoiceAllocationDto> AllocationsByTaxGroup);
public sealed record InvoicePaymentEventDto(Guid Id, string Type, decimal Amount, DateTimeOffset OccurredAt, string Method, string? ExternalReference, string? Note, Guid? ReversalOfEventId, decimal RunningBalance);
public sealed record InvoiceArtifactDto(string Format, string Sha256, long ByteLength, string MimeType, string GeneratorVersion, string? ValidationStatus, string? ValidatorVersion, string? RulesetVersion);
public sealed record InvoiceDto(Guid Id, string? InvoiceNumber, Guid CustomerId, string CustomerName, Guid? WorkOrderId, string Kind, string Status, string PaymentStatus, DateOnly IssueDate, DateOnly DueDate, DateOnly? ServiceDate, DateOnly? ServicePeriodStart, DateOnly? ServicePeriodEnd, string Currency, string TemplateKey, string? TemplateVersion, string? RenderVersion, string? Notes, IReadOnlyList<InvoiceLineDto> Items, decimal NetTotal, decimal TaxTotal, decimal GrossTotal, decimal PaidTotal, decimal PaymentBalance, decimal OutstandingTotal, IReadOnlyList<InvoiceTaxGroupDto> TaxSummary, IReadOnlyList<InvoiceRelationDto> Relations, IReadOnlyList<InvoiceSettlementDto> Settlements, IReadOnlyList<InvoicePaymentEventDto> PaymentEvents, IReadOnlyList<InvoiceArtifactDto> Artifacts, BillingProfileDto? SellerSnapshot, IReadOnlyDictionary<string,string>? RecipientSnapshot, Guid? OriginalInvoiceId, string? Reason, string ExpectedVersion);

public static class InvoiceControlEndpoints
{
    private const decimal MaximumAmount = 9999999999.99m;
    private const string PolicyVersion = "DE-R1-2026.1";
    private const string PdfGeneratorVersion = "QuestPDF-2025.7.4+masterdata-bank-v1";
    private const string XmlGeneratorVersion = "Mustangproject-2.26.0";
    private const string XmlRulesetVersion = "EN16931-CII-1.3.16";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly InvoiceTemplateDto[] Templates =
    [
        new("Classic", "Classic business", "Traditionelle Geschäftsrechnung mit klarer Positions- und Steuerübersicht.", true, "invoice-pdf-classic-1.0"),
        new("Compact", "Compact modern", "Kompakte Darstellung mit identischen Pflichtangaben und Steuerdaten.", true, "invoice-pdf-compact-1.0"),
        new("Workshop", "Workshop detail", "Werkstattdarstellung mit Auftrags- und Leistungsdetails.", true, "invoice-pdf-workshop-1.0")
    ];

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/billing/profile", GetProfile).WithTags("Billing");
        api.MapPut("/billing/profile", () => Problem(409, "MASTER_DATA_PROFILE_ONLY")).WithTags("Billing");
        api.MapGet("/billing/templates", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!await CanAny(tenant, db, ct, "billing.read", "billing.draft.manage", "billing.manage")) return Results.Forbid();
            return Results.Ok(Templates);
        }).WithTags("Billing");
        api.MapGet("/invoices", ListInvoices).WithTags("Billing");
        api.MapPost("/invoices", CreateInvoice).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}", GetInvoice).WithTags("Billing");
        api.MapPut("/invoices/{id:guid}", UpdateInvoice).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/preview", PreviewInvoice).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/finalize", FinalizeInvoice).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/corrections", CreateCorrection).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/settlements", CreateSettlement).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/payments", RecordPayment).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/payments/{eventId:guid}/reversals", ReversePayment).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}/payments", GetPaymentEvents).WithTags("Billing");
        api.MapGet("/invoices/{id:guid}/artifacts/{format}", GetArtifact).WithTags("Billing");
        api.MapPost("/invoices/{id:guid}/einvoice/validate", ValidateEInvoice).WithTags("Billing");
        api.MapGet("/billing/audit", GetAudit).WithTags("Billing");
        api.MapGet("/billing/exports/invoices", ExportInvoices).WithTags("Billing");
    }

    private static async Task<IResult> GetProfile(ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.read", "billing.draft.manage", "billing.manage", "billing.profile.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var profile = await db.BillingProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tid, ct);
        return Results.Ok(profile is null ? new BillingProfileDto("", "", "", "", "DE", null, null, "Unconfigured", DateOnly.MinValue, PolicyVersion, null) : ToProfile(profile));
    }

    public static async Task<IResult> PutProfile(BillingProfileRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.profile.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.SellerName) || request.SellerName.Length > 240 || string.IsNullOrWhiteSpace(request.Street) || request.Street.Length > 240 || string.IsNullOrWhiteSpace(request.PostalCode) || request.PostalCode.Length > 24 || string.IsNullOrWhiteSpace(request.City) || request.City.Length > 160 || request.CountryCode != "DE" || (string.IsNullOrWhiteSpace(request.TaxNumber) && string.IsNullOrWhiteSpace(request.VatId)) || (request.TaxNumber?.Length ?? 0) > 80 || (request.VatId?.Length ?? 0) > 40 || request.TaxRegime is not ("Standard" or "SmallBusiness19") || request.EffectiveDate == DateOnly.MinValue || (request.BankName?.Length ?? 0) > 120 || (request.Iban?.Length ?? 0) > 34 || (request.Bic?.Length ?? 0) > 11 || (!string.IsNullOrWhiteSpace(request.Iban) && !System.Text.RegularExpressions.Regex.IsMatch(request.Iban.Replace(" ", ""), "^[A-Za-z]{2}[0-9A-Za-z]{13,32}$")) || (!string.IsNullOrWhiteSpace(request.Bic) && !System.Text.RegularExpressions.Regex.IsMatch(request.Bic, "^[A-Za-z0-9]{8}([A-Za-z0-9]{3})?$")) || (request.Phone?.Length ?? 0) > 100 || (request.Email?.Length ?? 0) > 320 || (request.Website?.Length ?? 0) > 320 || !ValidEmail(request.Email) || !ValidWebsite(request.Website))
            return Problem(422, "BILLING_PROFILE_INCOMPLETE");
        return await Idempotent(http, db, tid, userId, "billing.profile.update", request, async () =>
        {
            var entity = await db.BillingProfiles.SingleOrDefaultAsync(x => x.TenantId == tid, ct);
            var before = entity is null ? null : HashJson(entity);
            if (entity is null) { entity = new BillingProfile { TenantId = tid, SellerLegalName = request.SellerName.Trim(), Street = request.Street.Trim(), PostalCode = request.PostalCode.Trim(), City = request.City.Trim(), CountryCode = "DE", TaxNumber = NullTrim(request.TaxNumber), VatId = NullTrim(request.VatId), TaxRegime = request.TaxRegime, EffectiveFrom = request.EffectiveDate, TaxPolicyVersion = PolicyVersion, SmallBusinessWording = request.TaxRegime == "SmallBusiness19" ? "Steuerbefreiung für Kleinunternehmer gemäß § 19 UStG." : null, BankName = NullTrim(request.BankName), Iban = NormalizeIban(request.Iban), Bic = NormalizeBic(request.Bic), Phone = NullTrim(request.Phone), Email = NullTrim(request.Email), Website = NormalizeWebsite(request.Website) }; db.BillingProfiles.Add(entity); }
            else { entity.SellerLegalName = request.SellerName.Trim(); entity.Street = request.Street.Trim(); entity.PostalCode = request.PostalCode.Trim(); entity.City = request.City.Trim(); entity.CountryCode = "DE"; entity.TaxNumber = NullTrim(request.TaxNumber); entity.VatId = NullTrim(request.VatId); entity.TaxRegime = request.TaxRegime; entity.EffectiveFrom = request.EffectiveDate; entity.TaxPolicyVersion = PolicyVersion; entity.SmallBusinessWording = request.TaxRegime == "SmallBusiness19" ? "Steuerbefreiung für Kleinunternehmer gemäß § 19 UStG." : null; entity.BankName = NullTrim(request.BankName); entity.Iban = NormalizeIban(request.Iban); entity.Bic = NormalizeBic(request.Bic); entity.Phone = NullTrim(request.Phone); entity.Email = NullTrim(request.Email); entity.Website = NormalizeWebsite(request.Website); entity.UpdatedAt = DateTimeOffset.UtcNow; }
            var after = HashJson(entity); AddAudit(db, tid, userId, "billing.profile.updated", "BillingProfile", entity.Id, before, after, ["SellerLegalName", "Street", "PostalCode", "City", "CountryCode", "TaxRegime", "EffectiveFrom", "TaxPolicyVersion", "BankName", "Iban", "Bic", "Phone", "Email", "Website"]);
            return new IdemResult(200, ToProfile(entity));
        }, ct);
    }

    private static async Task<IResult> ListInvoices(ITenantContext tenant, WorkshopDbContext db, string? search, string? status, string? kind, string? paymentStatus, DateOnly? from, DateOnly? to, int? page, int? pageSize, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.read", "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var q = db.Invoices.AsNoTracking().Where(x => x.TenantId == tid && x.Customer != null && x.Customer.TenantId == tid);
        if (Enum.TryParse<InvoiceStatus>(status, out var st)) q = q.Where(x => x.Status == st);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(x => x.Kind == kind);
        if (from is not null) q = q.Where(x => x.IssueDate >= from);
        if (to is not null) q = q.Where(x => x.IssueDate <= to);
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLowerInvariant(); q = q.Where(x => (x.InvoiceNumber != null && x.InvoiceNumber.ToLower().Contains(term)) || (x.Customer!.CompanyName != null && x.Customer.CompanyName.ToLower().Contains(term)) || x.Customer.FirstName.ToLower().Contains(term) || x.Customer.LastName.ToLower().Contains(term)); }
        var count = await q.CountAsync(ct); var p = Math.Clamp(page ?? 1, 1, 100000); var size = Math.Clamp(pageSize ?? 25, 1, 100);
        var ids = await q.OrderByDescending(x => x.IssueDate).ThenByDescending(x => x.CreatedAt).Skip((p - 1) * size).Take(size).Select(x => x.Id).ToListAsync(ct);
        var items = new List<InvoiceDto>();
        foreach (var id in ids) { var dto = await ReadInvoice(db, tid, id, ct); if (dto is null) continue; if (paymentStatus is null || dto.PaymentStatus.Equals(paymentStatus, StringComparison.OrdinalIgnoreCase)) items.Add(dto); }
        return Results.Ok(new { items, total = count, page = p, pageSize = size });
    }

    private static async Task<IResult> CreateInvoice(InvoiceCreateRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        var validation = ValidateDraftRequest(request.Kind, request.Currency, request.TemplateKey, request.ServiceDate, request.ServicePeriodStart, request.ServicePeriodEnd, request.Items, request.Notes, request.Reason);
        if (validation is not null) return Problem(422, validation);
        if (request.Recipient?.CountryCode is { Length: > 0 } recipientCountry && recipientCountry != "DE") return Problem(422, "COUNTRY_UNSUPPORTED");
        if (request.Kind is "Correction" or "CreditNote" or "DebitNote") return Problem(422, "CORRECTION_ORIGINAL_REQUIRED");
        return await Idempotent(http, db, tid, userId, "invoice.create", request, async () =>
        {
            var customer = await db.Customers.SingleOrDefaultAsync(x => x.Id == request.CustomerId && x.TenantId == tid, ct);
            if (customer is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (request.WorkOrderId is Guid wid && !await db.WorkOrders.AnyAsync(x => x.Id == wid && x.TenantId == tid && x.CustomerId == customer.Id, ct)) return new IdemResult(404, new { code = "invoice_not_found" });
            var issue = request.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var invoice = new Invoice { TenantId = tid, CustomerId = customer.Id, WorkOrderId = request.WorkOrderId, Kind = request.Kind, Status = InvoiceStatus.Draft, IssueDate = issue, DueDate = request.DueDate ?? issue.AddDays(14), ServiceDate = request.ServiceDate, ServicePeriodStart = request.ServicePeriodStart, ServicePeriodEnd = request.ServicePeriodEnd, Currency = "EUR", TemplateKey = request.TemplateKey, TemplateVersion = TemplateVersion(request.TemplateKey), RenderVersion = RenderVersion(request.TemplateKey), Notes = NullTrim(request.Notes), RowVersion = 1 };
            SetRecipientDraft(invoice, request.Recipient, customer);
            ApplyLines(invoice, request.Items);
            db.Invoices.Add(invoice); await ReplaceTaxSummaries(db, invoice, ct);
            AddAudit(db, tid, userId, "invoice.draft.created", "Invoice", invoice.Id, null, HashJson(new { invoice.Kind, invoice.CustomerId, invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal }), ["Kind", "CustomerId", "Items", "ServicePeriod", "TemplateKey"]);
            await db.SaveChangesAsync(ct);
            return new IdemResult(201, await ReadInvoice(db, tid, invoice.Id, ct) ?? ToBasicDto(invoice, customer));
        }, ct);
    }

    private static async Task<IResult> GetInvoice(Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.read", "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var dto = await ReadInvoice(db, tid, id, ct); return dto is null ? Results.NotFound() : Results.Ok(dto);
    }

    private static async Task<IResult> UpdateInvoice(Guid id, InvoiceUpdateRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        var validation = ValidateDraftRequest("Standard", "EUR", request.TemplateKey, request.ServiceDate, request.ServicePeriodStart, request.ServicePeriodEnd, request.Items, request.Notes, null);
        if (validation is not null) return Problem(422, validation);
        if (request.Recipient?.CountryCode is { Length: > 0 } recipientCountry && recipientCountry != "DE") return Problem(422, "COUNTRY_UNSUPPORTED");
        if (!long.TryParse(request.ExpectedVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var expected)) return Problem(422, "VERSION_REQUIRED");
        return await Idempotent(http, db, tid, userId, $"invoice.update:{id}", request, async () =>
        {
            var invoice = await db.Invoices.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tid, ct);
            if (invoice is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (invoice.Status != InvoiceStatus.Draft) return new IdemResult(409, new { code = "INVOICE_NOT_DRAFT" });
            if (invoice.RowVersion != expected) return new IdemResult(409, new { code = "VERSION_CONFLICT" });
            var before = InvoiceHash(invoice); invoice.Items.Clear(); ApplyLines(invoice, request.Items);
            invoice.ServiceDate = request.ServiceDate; invoice.ServicePeriodStart = request.ServicePeriodStart; invoice.ServicePeriodEnd = request.ServicePeriodEnd;
            invoice.TemplateKey = request.TemplateKey; invoice.TemplateVersion = TemplateVersion(request.TemplateKey); invoice.RenderVersion = RenderVersion(request.TemplateKey); invoice.Notes = NullTrim(request.Notes);
            if (request.Recipient is not null) invoice.RecipientSnapshotJson = JsonSerializer.Serialize(Recipient(request.Recipient), WebJson);
            invoice.RowVersion++; invoice.UpdatedAt = DateTimeOffset.UtcNow;
            await db.InvoiceTaxSummaries.Where(x => x.TenantId == tid && x.InvoiceId == id).ExecuteDeleteAsync(ct); await ReplaceTaxSummaries(db, invoice, ct);
            AddAudit(db, tid, userId, "invoice.draft.updated", "Invoice", id, before, InvoiceHash(invoice), ["Items", "ServiceDate", "ServicePeriodStart", "ServicePeriodEnd", "TemplateKey", "Notes", "Recipient"]);
            await db.SaveChangesAsync(ct);
            return new IdemResult(200, (object?)await ReadInvoice(db, tid, id, ct) ?? new { code = "invoice_not_found" });
        }, ct);
    }

    private static async Task<IResult> PreviewInvoice(Guid id, InvoicePreviewRequest request, ITenantContext tenant, WorkshopDbContext db, WorkshopBrandingStorageService storage, CancellationToken ct)
    {
        if (!await Can(tenant, db, "billing.read", ct)) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var invoice = await LoadInvoice(db, tid, id, ct); if (invoice is null) return Results.NotFound();
        if (invoice.Status != InvoiceStatus.Draft) return Problem(409, "INVOICE_ALREADY_FINALIZED");
        var template = string.IsNullOrWhiteSpace(request.TemplateKey) ? invoice.TemplateKey : request.TemplateKey;
        if (template is null || !Templates.Any(x => x.Key == template)) return Problem(422, "TEMPLATE_UNAVAILABLE");
        invoice.TemplateKey = template; invoice.TemplateVersion = TemplateVersion(template); invoice.RenderVersion = RenderVersion(template);
        if (string.IsNullOrWhiteSpace(invoice.SellerSnapshotJson))
        {
            var profile = await db.BillingProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tid, ct);
            if (profile is not null) invoice.SellerSnapshotJson = JsonSerializer.Serialize(ToProfile(profile), WebJson);
        }
        var pdfSettlements = await LoadPdfSettlements(db, tid, id, ct);
        var dueAfterAllocations = Math.Max(0, invoice.GrossTotal - invoice.PaidTotal - pdfSettlements.Sum(x => x.Gross));
        try
        {
            var workshopLogo = await LoadWorkshopLogo(db, storage, tid, ct);
            var bytes = InvoicePdfService.Render(invoice, template, true, pdfSettlements, dueAfterAllocations, workshopLogo?.Bytes);
            return Results.File(bytes, "application/pdf", "entwurf.pdf");
        }
        catch (WorkshopLogoStorageException) { return Problem(503, "WORKSHOP_LOGO_STORAGE_UNAVAILABLE"); }
        catch { return Problem(503, "ARTIFACT_STORAGE_UNAVAILABLE"); }
    }

    private static async Task<IResult> FinalizeInvoice(Guid id, InvoiceFinalizeRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, WorkshopBrandingStorageService storage, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.finalize", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (!long.TryParse(request.ExpectedVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var expected)) return Problem(422, "VERSION_REQUIRED");
        return await Idempotent(http, db, tid, userId, $"invoice.finalize:{id}", request, async () =>
        {
            var invoice = await LoadInvoice(db, tid, id, ct);
            if (invoice is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (invoice.Status != InvoiceStatus.Draft) return new IdemResult(409, new { code = "INVOICE_NOT_DRAFT" });
            if (invoice.RowVersion != expected) return new IdemResult(409, new { code = "VERSION_CONFLICT" });
            var profile = await db.BillingProfiles.SingleOrDefaultAsync(x => x.TenantId == tid, ct);
            if (profile is null || profile.EffectiveFrom > invoice.IssueDate) return new IdemResult(422, new { code = "BILLING_PROFILE_INCOMPLETE" });
            var customer = invoice.Customer!;
            var recipient = RecipientFrom(invoice, customer);
            if (string.IsNullOrWhiteSpace(profile.SellerLegalName) || string.IsNullOrWhiteSpace(profile.Street) || string.IsNullOrWhiteSpace(profile.PostalCode) || string.IsNullOrWhiteSpace(profile.City) || (string.IsNullOrWhiteSpace(profile.TaxNumber) && string.IsNullOrWhiteSpace(profile.VatId)) || string.IsNullOrWhiteSpace(recipient.LegalName) || string.IsNullOrWhiteSpace(recipient.Street) || string.IsNullOrWhiteSpace(recipient.PostalCode) || string.IsNullOrWhiteSpace(recipient.City)) return new IdemResult(422, new { code = "INVOICE_REQUIRED_FIELD_MISSING" });
            if (invoice.Currency != "EUR" || invoice.Kind is null || invoice.TemplateKey is null || invoice.Items.Count == 0 || (invoice.ServiceDate is null) == (invoice.ServicePeriodStart is null || invoice.ServicePeriodEnd is null)) return new IdemResult(422, new { code = "INVOICE_REQUIRED_FIELD_MISSING" });
            var taxValidation = ValidateLinesForProfile(invoice.Items.ToList(), profile);
            if (taxValidation is not null) return new IdemResult(422, new { code = taxValidation });
            WorkshopLogoAsset? workshopLogo;
            try { workshopLogo = await LoadWorkshopLogo(db, storage, tid, ct); }
            catch (WorkshopLogoStorageException) { return new IdemResult(503, new { code = "WORKSHOP_LOGO_STORAGE_UNAVAILABLE" }); }
            var before = InvoiceHash(invoice); Recalculate(invoice); await db.InvoiceTaxSummaries.Where(x => x.TenantId == tid && x.InvoiceId == id).ExecuteDeleteAsync(ct); await ReplaceTaxSummaries(db, invoice, ct);
            var now = DateTimeOffset.UtcNow; var year = now.UtcDateTime.Year;
            var maxNumber = await db.Invoices.Where(x => x.TenantId == tid && x.Status == InvoiceStatus.Finalized && x.InvoiceNumber != null && x.InvoiceNumber.StartsWith($"INV-{year}-")).Select(x => x.InvoiceNumber!).ToListAsync(ct);
            var prior = maxNumber.Select(x => int.TryParse(x.AsSpan($"INV-{year}-".Length), out var n) ? n : 0).DefaultIfEmpty().Max();
            var number = (await db.Database.SqlQuery<int>($"INSERT INTO invoice_number_counters (\"TenantId\",\"Year\",\"LastNumber\") VALUES ({tid},{year},{prior + 1}) ON CONFLICT (\"TenantId\",\"Year\") DO UPDATE SET \"LastNumber\"=GREATEST(invoice_number_counters.\"LastNumber\",{prior})+1 RETURNING \"LastNumber\" AS \"Value\"").ToListAsync(ct)).Single();
            invoice.InvoiceNumber = $"INV-{year}-{number:0000}"; invoice.SellerSnapshotJson = SellerSnapshotJson(profile, workshopLogo); invoice.RecipientSnapshotJson = JsonSerializer.Serialize(recipient, WebJson); invoice.TaxProfileSnapshotJson = JsonSerializer.Serialize(new { profile.TaxRegime, profile.EffectiveFrom, profile.TaxPolicyVersion, profile.SmallBusinessWording, roundingPolicy = "PerLineNetThenTax-AwayFromZero-v1" }, WebJson);
            invoice.TemplateVersion = TemplateVersion(invoice.TemplateKey); invoice.RenderVersion = RenderVersion(invoice.TemplateKey); invoice.FinalizedByUserId = userId; invoice.FinalizedAt = now; invoice.Status = InvoiceStatus.Finalized; invoice.RowVersion++; invoice.UpdatedAt = now;
            byte[] pdf;
            var pdfSettlements = await LoadPdfSettlements(db, tid, id, ct);
            var dueAfterAllocations = Math.Max(0, invoice.GrossTotal - invoice.PaidTotal - pdfSettlements.Sum(x => x.Gross));
            try { pdf = InvoicePdfService.Render(invoice, invoice.TemplateKey, false, pdfSettlements, dueAfterAllocations, workshopLogo?.Bytes); } catch { return new IdemResult(503, new { code = "ARTIFACT_STORAGE_UNAVAILABLE" }); }
            if (pdf.Length is 0 or > 10485760) return new IdemResult(503, new { code = "ARTIFACT_STORAGE_UNAVAILABLE" });
            db.InvoiceArtifacts.Add(Artifact(tid, invoice.Id, "Pdf", pdf, "application/pdf", PdfGeneratorVersion, invoice.TemplateVersion, null, null, null));
            AddAudit(db, tid, userId, "invoice.finalized", "Invoice", id, before, InvoiceHash(invoice), ["InvoiceNumber", "Snapshots", "Totals", "TemplateKey", "TemplateVersion", "FinalizedAt"]);
            await db.SaveChangesAsync(ct);
            return new IdemResult(200, (object?)await ReadInvoice(db, tid, id, ct) ?? new { code = "invoice_not_found" });
        }, ct);
    }

    private static async Task<IResult> CreateCorrection(Guid id, InvoiceCorrectionRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (request.Kind is not ("Correction" or "CreditNote" or "DebitNote") || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000) return Problem(422, "CORRECTION_RELATION_INVALID");
        var template = request.TemplateKey ?? "Classic"; var invalid = ValidateDraftRequest(request.Kind, "EUR", template, request.ServiceDate, request.ServicePeriodStart, request.ServicePeriodEnd, request.Items, null, request.Reason);
        if (invalid is not null) return Problem(422, invalid);
        return await Idempotent(http, db, tid, userId, $"invoice.correction:{id}", request, async () =>
        {
            var original = await LoadInvoice(db, tid, id, ct);
            if (original is null || original.Status != InvoiceStatus.Finalized || original.TaxProfileSnapshotJson is null) return new IdemResult(404, new { code = "invoice_not_found" });
            var customer = original.Customer!;
            var correction = new Invoice { TenantId = tid, CustomerId = original.CustomerId, WorkOrderId = original.WorkOrderId, Kind = request.Kind, Status = InvoiceStatus.Draft, IssueDate = request.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow), DueDate = request.IssueDate ?? DateOnly.FromDateTime(DateTime.UtcNow), ServiceDate = request.ServiceDate, ServicePeriodStart = request.ServicePeriodStart, ServicePeriodEnd = request.ServicePeriodEnd, Currency = original.Currency ?? "EUR", TemplateKey = template, TemplateVersion = TemplateVersion(template), RenderVersion = RenderVersion(template), Notes = null, RowVersion = 1 };
            correction.RecipientSnapshotJson = original.RecipientSnapshotJson;
            ApplyLines(correction, request.Items);
            db.Invoices.Add(correction); await ReplaceTaxSummaries(db, correction, ct);
            db.InvoiceRelations.Add(new InvoiceRelation { TenantId = tid, SourceInvoiceId = correction.Id, TargetInvoiceId = original.Id, RelationType = request.Kind switch { "CreditNote" => "Credits", "DebitNote" => "Debits", _ => "Corrects" }, Reason = request.Reason.Trim() });
            AddAudit(db, tid, userId, "invoice.correction.created", "Invoice", correction.Id, null, InvoiceHash(correction), ["Kind", "OriginalInvoiceId", "Reason", "Items"]);
            await db.SaveChangesAsync(ct);
            return new IdemResult(201, await ReadInvoice(db, tid, correction.Id, ct) ?? ToBasicDto(correction, customer));
        }, ct);
    }

    private static async Task<IResult> CreateSettlement(Guid id, InvoiceSettlementRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.draft.manage", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (!TryMoney(request.Amount, out var requestedTotal) || requestedTotal <= 0 || request.AllocationsByTaxGroup is not { Count: > 0 and <= 30 }) return Problem(422, "ADVANCE_ALLOCATION_INVALID");
        var allocations = new List<(InvoiceTaxAllocation Source, decimal Gross, decimal Tax)>();
        foreach (var a in request.AllocationsByTaxGroup)
        {
            if (!TryMoney(a.AllocatedAmount, out var gross) || !TryMoney(a.AllocatedTaxAmount, out var tax) || gross <= 0 || tax < 0 || tax > gross) return Problem(422, "ADVANCE_ALLOCATION_INVALID");
            allocations.Add((a, gross, tax));
        }
        if (allocations.Sum(x => x.Gross) != requestedTotal) return Problem(422, "ADVANCE_ALLOCATION_INVALID");
        return await Idempotent(http, db, tid, userId, $"invoice.settlement:{id}:{request.AdvanceInvoiceId}", request, async () =>
        {
            var final = await LoadInvoice(db, tid, id, ct); var advance = await LoadInvoice(db, tid, request.AdvanceInvoiceId, ct);
            if (final is null || advance is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (final.Status != InvoiceStatus.Draft || final.Kind != "Final" || advance.Status != InvoiceStatus.Finalized || advance.Kind != "Advance" || final.CustomerId != advance.CustomerId || final.Currency != advance.Currency) return new IdemResult(422, new { code = "ADVANCE_ALLOCATION_INVALID" });
            foreach (var a in allocations)
            {
                var matching = advance.TaxSummaries.SingleOrDefault(x => x.TaxCategory == a.Source.TaxCategory && x.TaxRate == a.Source.TaxRate && x.TaxReason == a.Source.TaxReason);
                var finalGroup = final.TaxSummaries.SingleOrDefault(x => x.TaxCategory == a.Source.TaxCategory && x.TaxRate == a.Source.TaxRate && x.TaxReason == a.Source.TaxReason);
                if (matching is null || finalGroup is null) return new IdemResult(422, new { code = "ADVANCE_ALLOCATION_INVALID" });
                var advanceUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.AdvanceInvoiceId == advance.Id && x.TaxCategory == matching.TaxCategory && x.TaxRate == matching.TaxRate && x.TaxReason == matching.TaxReason).SumAsync(x => (decimal?)x.AllocatedAmount, ct) ?? 0;
                var advanceTaxUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.AdvanceInvoiceId == advance.Id && x.TaxCategory == matching.TaxCategory && x.TaxRate == matching.TaxRate && x.TaxReason == matching.TaxReason).SumAsync(x => (decimal?)x.AllocatedTaxAmount, ct) ?? 0;
                var advanceNetUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.AdvanceInvoiceId == advance.Id && x.TaxCategory == matching.TaxCategory && x.TaxRate == matching.TaxRate && x.TaxReason == matching.TaxReason).SumAsync(x => (decimal?)(x.AllocatedAmount - x.AllocatedTaxAmount), ct) ?? 0;
                var finalUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.FinalInvoiceId == final.Id && x.TaxCategory == finalGroup.TaxCategory && x.TaxRate == finalGroup.TaxRate && x.TaxReason == finalGroup.TaxReason).SumAsync(x => (decimal?)x.AllocatedAmount, ct) ?? 0;
                var finalTaxUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.FinalInvoiceId == final.Id && x.TaxCategory == finalGroup.TaxCategory && x.TaxRate == finalGroup.TaxRate && x.TaxReason == finalGroup.TaxReason).SumAsync(x => (decimal?)x.AllocatedTaxAmount, ct) ?? 0;
                var finalNetUsed = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.FinalInvoiceId == final.Id && x.TaxCategory == finalGroup.TaxCategory && x.TaxRate == finalGroup.TaxRate && x.TaxReason == finalGroup.TaxReason).SumAsync(x => (decimal?)(x.AllocatedAmount - x.AllocatedTaxAmount), ct) ?? 0;
                var net = a.Gross - a.Tax; var advanceNet = matching.TaxableBasis - matching.DiscountAmount; var finalNet = finalGroup.TaxableBasis - finalGroup.DiscountAmount;
                if (advanceUsed + a.Gross > matching.GrossAmount || advanceTaxUsed + a.Tax > matching.TaxAmount || advanceNetUsed + net > advanceNet || finalUsed + a.Gross > finalGroup.GrossAmount || finalTaxUsed + a.Tax > finalGroup.TaxAmount || finalNetUsed + net > finalNet) return new IdemResult(422, new { code = "ADVANCE_ALLOCATION_INVALID" });
                db.InvoiceSettlements.Add(new InvoiceSettlement { TenantId = tid, FinalInvoiceId = final.Id, AdvanceInvoiceId = advance.Id, TaxCategory = matching.TaxCategory, TaxRate = matching.TaxRate, TaxReason = matching.TaxReason, AllocatedAmount = a.Gross, AllocatedTaxAmount = a.Tax, CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = userId });
            }
            if (!await db.InvoiceRelations.AnyAsync(x => x.TenantId == tid && x.SourceInvoiceId == final.Id && x.TargetInvoiceId == advance.Id && x.RelationType == "SettlesAdvance", ct)) db.InvoiceRelations.Add(new InvoiceRelation { TenantId = tid, SourceInvoiceId = final.Id, TargetInvoiceId = advance.Id, RelationType = "SettlesAdvance", CreatedAt = DateTimeOffset.UtcNow });
            AddAudit(db, tid, userId, "invoice.advance.settled", "Invoice", final.Id, null, HashJson(new { advance.Id, request.Amount, allocations = allocations.Select(x => new { x.Source.TaxCategory, x.Source.TaxRate, x.Gross, x.Tax }) }), ["AdvanceInvoiceId", "AllocationsByTaxGroup"]);
            await db.SaveChangesAsync(ct);
            return new IdemResult(200, (object?)await ReadInvoice(db, tid, final.Id, ct) ?? new { code = "invoice_not_found" });
        }, ct);
    }

    private static async Task<IResult> RecordPayment(Guid id, InvoicePaymentRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.payment.record", "billing.manage")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (!TryMoney(request.Amount, out var amount) || amount <= 0 || amount > MaximumAmount || string.IsNullOrWhiteSpace(request.Method) || request.Method.Length > 40 || (request.ExternalReference?.Length ?? 0) > 240 || (request.Note?.Length ?? 0) > 1000) return Problem(422, "AMOUNT_PRECISION_EXCEEDED");
        return await Idempotent(http, db, tid, userId, $"invoice.payment:{id}", request, async () =>
        {
            var invoice = await LoadInvoice(db, tid, id, ct); if (invoice is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (invoice.Status != InvoiceStatus.Finalized) return new IdemResult(409, new { code = "INVOICE_NOT_FINALIZED" });
            var openingPaid = invoice.PaidTotal;
            var eventNet = await db.PaymentEvents.Where(x => x.TenantId == tid && x.InvoiceId == id).SumAsync(x => (decimal?)(x.EventType == "Receipt" ? x.Amount : -x.Amount), ct) ?? 0;
            var settled = await db.InvoiceSettlements.Where(x => x.TenantId == tid && x.FinalInvoiceId == id).SumAsync(x => (decimal?)x.AllocatedAmount, ct) ?? 0;
            if (openingPaid + eventNet + settled + amount > invoice.GrossTotal) return new IdemResult(409, new { code = "PAYMENT_OVERPAYMENT" });
            db.PaymentEvents.Add(new PaymentEvent { TenantId = tid, InvoiceId = id, EventType = "Receipt", Amount = amount, ReceivedAt = request.ReceivedAt.ToUniversalTime(), Method = request.Method.Trim(), ExternalReference = NullTrim(request.ExternalReference), Note = NullTrim(request.Note), ActorUserId = userId, IdempotencyKey = IdempotencyKey(http), CreatedAt = DateTimeOffset.UtcNow });
            AddAudit(db, tid, userId, "invoice.payment.received", "Invoice", id, null, HashJson(new { amount, request.ReceivedAt, method = request.Method }), ["PaymentEvent"]);
            return new IdemResult(201, new { eventType = "Receipt", invoiceId = id, amount, balance = Math.Max(0, invoice.GrossTotal - openingPaid - eventNet - settled - amount) });
        }, ct);
    }

    private static async Task<IResult> ReversePayment(Guid id, Guid eventId, InvoiceReversalRequest request, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.payment.reverse")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000) return Problem(422, "REVERSAL_REASON_REQUIRED");
        return await Idempotent(http, db, tid, userId, $"invoice.payment.reverse:{id}:{eventId}", request, async () =>
        {
            var original = await db.PaymentEvents.SingleOrDefaultAsync(x => x.TenantId == tid && x.InvoiceId == id && x.Id == eventId && x.EventType == "Receipt", ct);
            if (original is null) return new IdemResult(404, new { code = "invoice_not_found" });
            if (await db.PaymentEvents.AnyAsync(x => x.TenantId == tid && x.ReversesEventId == eventId, ct)) return new IdemResult(409, new { code = "PAYMENT_ALREADY_REVERSED" });
            db.PaymentEvents.Add(new PaymentEvent { TenantId = tid, InvoiceId = id, EventType = "Reversal", Amount = original.Amount, ReceivedAt = DateTimeOffset.UtcNow, Method = original.Method, ExternalReference = original.ExternalReference, ActorUserId = userId, Reason = request.Reason.Trim(), ReversesEventId = eventId, IdempotencyKey = IdempotencyKey(http), CreatedAt = DateTimeOffset.UtcNow });
            AddAudit(db, tid, userId, "invoice.payment.reversed", "PaymentEvent", eventId, null, HashJson(new { original.Amount, reason = "provided" }), ["ReversalEvent"]);
            return new IdemResult(201, new { type = "Reversal", reversalOfEventId = eventId, amount = original.Amount });
        }, ct);
    }

    private static async Task<IResult> GetPaymentEvents(Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await Can(tenant, db, "billing.read", ct)) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        if (!await db.Invoices.AnyAsync(x => x.TenantId == tid && x.Id == id, ct)) return Results.NotFound();
        var events = await db.PaymentEvents.AsNoTracking().Where(x => x.TenantId == tid && x.InvoiceId == id).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CreatedAt).ToListAsync(ct);
        var legacy = await db.Payments.AsNoTracking().Where(x => x.TenantId == tid && x.InvoiceId == id).Select(x => new { x.Amount, x.PaidOn, x.Method, x.Reference }).ToListAsync(ct);
        // Historic payments and PaidTotal are an opening balance, not mutable event records.
        var balance = await db.Invoices.AsNoTracking().Where(x => x.TenantId == tid && x.Id == id).Select(x => x.PaidTotal).SingleAsync(ct);
        var result = new List<InvoicePaymentEventDto>();
        foreach (var e in events) { balance += e.EventType == "Receipt" ? e.Amount : -e.Amount; result.Add(new(e.Id, e.EventType, e.Amount, e.ReceivedAt, e.Method, e.ExternalReference, e.Note, e.ReversesEventId, balance)); }
        return Results.Ok(result);
    }

    private static async Task<IResult> GetArtifact(Guid id, string format, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await Can(tenant, db, "billing.read", ct)) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var normalized = NormalizeFormat(format); if (normalized is null) return Results.NotFound();
        var artifact = await db.InvoiceArtifacts.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tid && x.InvoiceId == id && x.Format == normalized, ct);
        if (artifact is null) return Results.NotFound();
        if (artifact.ByteLength != artifact.ArtifactBytes.LongLength || artifact.ByteLength > 10485760 || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(artifact.Sha256), SHA256.HashData(artifact.ArtifactBytes))) return Problem(503, "ARTIFACT_INTEGRITY_FAILURE");
        if (tenant.UserId is Guid actor) { AddAudit(db, tid, actor, "invoice.artifact.downloaded", "InvoiceArtifact", artifact.Id, null, artifact.Sha256, ["Format", "Sha256", "ByteLength"]); await db.SaveChangesAsync(ct); }
        return Results.File(artifact.ArtifactBytes, artifact.MimeType, normalized == "Pdf" ? "rechnung.pdf" : "rechnung-cii.xml", enableRangeProcessing: false);
    }

    private static async Task<IResult> ValidateEInvoice(Guid id, HttpRequest http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.export")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        if (await db.InvoiceArtifacts.AnyAsync(x => x.TenantId == tid && x.InvoiceId == id && x.Format == "En16931CiiXml", ct))
        {
            var saved = await db.InvoiceArtifacts.AsNoTracking().SingleAsync(x => x.TenantId == tid && x.InvoiceId == id && x.Format == "En16931CiiXml", ct);
            return Results.Ok(new { status = saved.ValidationStatus == "Passed" ? "Valid" : "Failed", rulesetVersion = saved.RulesetVersion, errors = Array.Empty<object>() });
        }
        return await Idempotent(http, db, tid, userId, $"invoice.einvoice.validate:{id}", new { }, async () =>
        {
            var invoice = await LoadInvoice(db, tid, id, ct); if (invoice is null || invoice.Status != InvoiceStatus.Finalized || invoice.TaxProfileSnapshotJson is null) return new IdemResult(404, new { code = "invoice_not_found" });
            var originalRelation = await db.InvoiceRelations.AsNoTracking().Where(x => x.TenantId == tid && x.SourceInvoiceId == id && (x.RelationType == "Corrects" || x.RelationType == "Credits" || x.RelationType == "Debits")).Select(x => new { x.TargetInvoiceId }).SingleOrDefaultAsync(ct);
            string? originalNumber = originalRelation is null ? null : await db.Invoices.AsNoTracking().Where(x => x.TenantId == tid && x.Id == originalRelation.TargetInvoiceId).Select(x => x.InvoiceNumber).SingleOrDefaultAsync(ct);
            var settlementRows = await db.InvoiceSettlements.AsNoTracking().Where(x => x.TenantId == tid && x.FinalInvoiceId == id).ToListAsync(ct);
            var advanceIds = settlementRows.Select(x => x.AdvanceInvoiceId).Distinct().ToList();
            var advanceNumbers = await db.Invoices.AsNoTracking().Where(x => x.TenantId == tid && advanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.InvoiceNumber, ct);
            var settlements = settlementRows.Select(x => new { advanceInvoiceNumber = advanceNumbers.GetValueOrDefault(x.AdvanceInvoiceId), allocatedAmount = x.AllocatedAmount, allocatedNet = x.AllocatedAmount - x.AllocatedTaxAmount, allocatedTaxAmount = x.AllocatedTaxAmount, taxCategory = x.TaxCategory, taxRate = x.TaxRate, taxReason = x.TaxReason }).ToList();
            var remainingDue = Math.Max(0, invoice.GrossTotal - settlementRows.Sum(x => x.AllocatedAmount));
            var modelWithRelations = BuildCiiModel(invoice, originalNumber, settlements, remainingDue);
            var result = await MustangInvoiceTool.GenerateAndValidateAsync(modelWithRelations, ct);
            if (result.Bytes is null || !result.Valid) return new IdemResult(422, new { status = "Failed", rulesetVersion = result.RulesetVersion ?? XmlRulesetVersion, errors = result.RuleIds.Select(rule => new { ruleId = rule, message = "Die lokale EN16931-Validierung wurde nicht bestanden." }).ToArray() });
            if (result.Bytes.Length > 10485760) return new IdemResult(422, new { status = "Failed", rulesetVersion = XmlRulesetVersion, errors = new[] { new { ruleId = "ARTIFACT_TOO_LARGE", message = "Die erzeugte Datei überschreitet die zulässige Größe." } } });
            db.InvoiceArtifacts.Add(Artifact(tid, id, "En16931CiiXml", result.Bytes, "application/xml", XmlGeneratorVersion, invoice.TemplateVersion, "Passed", result.ToolVersion, result.RulesetVersion));
            AddAudit(db, tid, userId, "invoice.einvoice.validated", "Invoice", id, null, HashJson(new { sha256 = Sha(result.Bytes), valid = true, result.RulesetVersion }), ["En16931CiiXml"]);
            return new IdemResult(200, new { status = "Valid", rulesetVersion = result.RulesetVersion ?? XmlRulesetVersion, errors = Array.Empty<object>() });
        }, ct);
    }

    private static async Task<IResult> GetAudit(DateOnly? from, DateOnly? to, Guid? entityId, string? cursor, int? pageSize, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.audit.read")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid) return Results.Unauthorized();
        var q = db.InvoiceAuditEvents.AsNoTracking().Where(x => x.TenantId == tid);
        if (from is DateOnly f) q = q.Where(x => x.OccurredAt >= f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to is DateOnly t) q = q.Where(x => x.OccurredAt < t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (entityId is Guid rid) q = q.Where(x => x.ResourceId == rid);
        if (Guid.TryParse(cursor, out var cursorId)) { var time = await q.Where(x => x.Id == cursorId).Select(x => x.OccurredAt).SingleOrDefaultAsync(ct); if (time != default) q = q.Where(x => x.OccurredAt > time || x.OccurredAt == time && x.Id.CompareTo(cursorId) > 0); }
        var take = Math.Clamp(pageSize ?? 50, 1, 200); var events = await q.OrderBy(x => x.OccurredAt).ThenBy(x => x.Id).Take(take + 1).ToListAsync(ct); var more = events.Count > take; if (more) events.RemoveAt(take);
        return Results.Ok(new { items = events.Select(x => new { x.Id, x.ActorUserId, x.OccurredAt, x.CorrelationId, x.Action, x.ResourceType, x.ResourceId, x.BeforeHash, x.AfterHash, x.SafeDiffJson }), nextCursor = more ? events[^1].Id : (Guid?)null });
    }

    private static async Task<IResult> ExportInvoices(DateOnly? from, DateOnly? to, string? format, HttpContext http, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct)
    {
        if (!await CanAny(tenant, db, ct, "billing.export")) return Results.Forbid();
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid userId) return Results.Unauthorized();
        var csv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase); var jsonl = string.Equals(format, "jsonl", StringComparison.OrdinalIgnoreCase); if (!csv && !jsonl) return Problem(400, "EXPORT_FORMAT_UNSUPPORTED");
        var q = db.Invoices.AsNoTracking().Where(x => x.TenantId == tid && x.Status == InvoiceStatus.Finalized);
        if (from is not null) q = q.Where(x => x.IssueDate >= from); if (to is not null) q = q.Where(x => x.IssueDate <= to);
        var invoices = await q.Include(x => x.Items).Include(x => x.TaxSummaries).OrderBy(x => x.IssueDate).ThenBy(x => x.InvoiceNumber).Take(10000).ToListAsync(ct);
        var content = new StringBuilder();
        if (csv) content.AppendLine("invoiceNumber,issueDate,serviceDate,customerId,kind,currency,net,tax,gross,paidTotal,artifacts");
        foreach (var x in invoices)
        {
            var dto = await ReadInvoice(db, tid, x.Id, ct);
            if (dto is null) continue;
            if (jsonl) content.AppendLine(JsonSerializer.Serialize(dto, WebJson));
            else content.AppendLine(string.Join(',', new[] { x.InvoiceNumber, x.IssueDate.ToString("yyyy-MM-dd"), x.ServiceDate?.ToString("yyyy-MM-dd") ?? "", x.CustomerId.ToString(), x.Kind, x.Currency, x.NetTotal.ToString(CultureInfo.InvariantCulture), x.TaxTotal.ToString(CultureInfo.InvariantCulture), x.GrossTotal.ToString(CultureInfo.InvariantCulture), dto.PaidTotal.ToString(CultureInfo.InvariantCulture), string.Join('|', dto.Artifacts.Select(a => $"{a.Format}:{a.Sha256}")) }.Select(Csv)));
        }
        var bytes = new UTF8Encoding(true).GetBytes(content.ToString()); if (bytes.Length > 20 * 1024 * 1024) return Problem(413, "EXPORT_TOO_LARGE");
        var hash = Sha(bytes); db.InvoiceExportEvents.Add(new InvoiceExportEvent { TenantId = tid, ActorUserId = userId, OccurredAt = DateTimeOffset.UtcNow, CorrelationId = Guid.NewGuid(), Format = csv ? "Csv" : "Jsonl", FromDate = from, ToDate = to, RowCount = invoices.Count, ContentSha256 = hash });
        AddAudit(db, tid, userId, "invoice.export.created", "InvoiceExport", null, null, hash, ["Format", "FromDate", "ToDate", "RowCount", "ContentSha256"]);
        await db.SaveChangesAsync(ct);
        http.Response.Headers.ETag = $"\"{hash}\"";
        return Results.File(bytes, csv ? "text/csv; charset=utf-8" : "application/x-ndjson; charset=utf-8", $"invoices.{(csv ? "csv" : "jsonl")}");
    }

    private static async Task<IResult> Idempotent(HttpRequest http, WorkshopDbContext db, Guid tenantId, Guid principalId, string operation, object request, Func<Task<IdemResult>> execute, CancellationToken ct)
    {
        var key = IdempotencyKey(http); if (string.IsNullOrWhiteSpace(key) || key.Length > 200) return Problem(400, "IDEMPOTENCY_KEY_REQUIRED");
        var requestHash = Sha(JsonSerializer.SerializeToUtf8Bytes(request, WebJson));
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var prior = await db.BillingIdempotencies.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId && x.PrincipalId == principalId && x.Operation == operation && x.IdempotencyKey == key, ct);
        if (prior is not null)
        {
            if (prior.RequestSha256 != requestHash) return Problem(409, "IDEMPOTENCY_KEY_REUSED");
            await tx.RollbackAsync(ct); return Results.Content(prior.ResponseJson, "application/json", Encoding.UTF8, prior.HttpStatus);
        }
        var result = await execute();
        if (result.Status >= 400) { await tx.RollbackAsync(ct); return Results.Json(result.Body, statusCode: result.Status, options: WebJson); }
        var json = JsonSerializer.Serialize(result.Body, WebJson);
        db.BillingIdempotencies.Add(new BillingIdempotency { TenantId = tenantId, PrincipalId = principalId, Operation = operation, IdempotencyKey = key, RequestSha256 = requestHash, HttpStatus = result.Status, ResponseJson = json, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Content(json, "application/json", Encoding.UTF8, result.Status);
    }

    private static async Task<bool> Can(ITenantContext tenant, WorkshopDbContext db, string permission, CancellationToken ct) => await CanAny(tenant, db, ct, permission);
    private static async Task<bool> CanAny(ITenantContext tenant, WorkshopDbContext db, CancellationToken ct, params string[] permissions)
    {
        if (tenant.TenantId is not Guid tid || tenant.UserId is not Guid uid) return false;
        return await db.Memberships.AsNoTracking().Where(x => x.TenantId == tid && x.UserId == uid && x.IsActive).AnyAsync(x => x.Roles.Any(r => r.Name == "Owner / Administrator" || r.Permissions.Any(p => permissions.Contains(p.Code))), ct);
    }

    private static string? ValidateDraftRequest(string kind, string currency, string template, DateOnly? serviceDate, DateOnly? periodStart, DateOnly? periodEnd, IReadOnlyList<InvoiceLineRequest>? items, string? notes, string? reason)
    {
        if (kind is not ("Standard" or "Advance" or "Final" or "Correction" or "CreditNote" or "DebitNote")) return "INVOICE_KIND_UNSUPPORTED";
        if (currency != "EUR") return "CURRENCY_UNSUPPORTED";
        if (!Templates.Any(x => x.Key == template)) return "TEMPLATE_UNAVAILABLE";
        if ((serviceDate is null) == (periodStart is null || periodEnd is null) || periodStart > periodEnd) return "SERVICE_DATE_REQUIRED";
        if (items is not { Count: > 0 and <= 200 }) return "INVOICE_REQUIRED_FIELD_MISSING";
        if ((notes?.Length ?? 0) > 2000 || (reason?.Length ?? 0) > 1000) return "INVOICE_REQUIRED_FIELD_MISSING";
        foreach (var x in items)
        {
            if (string.IsNullOrWhiteSpace(x.Description) || x.Description.Length > 500 || string.IsNullOrWhiteSpace(x.Unit) || x.Unit.Length > 30 || x.Quantity <= 0 || x.Quantity > 1000000m || decimal.Round(x.Quantity, 3) != x.Quantity || !Enum.TryParse<InvoiceItemType>(x.Type, out _) || !TryMoney(x.UnitNet, out var unitNet) || unitNet < 0 || unitNet > MaximumAmount || x.DiscountKind is not ("None" or "Percent" or "Amount") || !TryMoney(x.DiscountValue, out var discountValue) || discountValue < 0 || x.TaxCategory is not ("StandardRate" or "ReducedRate" or "SmallBusiness19")) return "INVOICE_REQUIRED_FIELD_MISSING";
            if (x.DiscountKind == "Percent" && discountValue > 100 || x.DiscountKind == "Amount" && discountValue > unitNet * x.Quantity) return "INVALID_DISCOUNT";
            if (x.TaxCategory == "StandardRate" && (!decimal.TryParse(x.TaxRate, NumberStyles.Number, CultureInfo.InvariantCulture, out var rate) || rate != 19 || !string.IsNullOrWhiteSpace(x.TaxReason))) return "TAX_TREATMENT_UNSUPPORTED";
            if (x.TaxCategory == "ReducedRate" && (!decimal.TryParse(x.TaxRate, NumberStyles.Number, CultureInfo.InvariantCulture, out var reduced) || reduced != 7 || string.IsNullOrWhiteSpace(x.TaxReason))) return "TAX_TREATMENT_UNSUPPORTED";
            if (x.TaxCategory == "SmallBusiness19" && (!string.IsNullOrWhiteSpace(x.TaxRate) && x.TaxRate != "0" || string.IsNullOrWhiteSpace(x.TaxReason))) return "TAX_TREATMENT_UNSUPPORTED";
            var baseNet = Round(unitNet * x.Quantity); var discount = Discount(x.DiscountKind, discountValue, baseNet); if (discount > baseNet) return "INVALID_DISCOUNT";
            var net = baseNet - discount; var taxRate = x.TaxCategory == "StandardRate" ? 19m : x.TaxCategory == "ReducedRate" ? 7m : 0m;
            if (net > MaximumAmount || Round(net * taxRate / 100m) > MaximumAmount) return "AMOUNT_PRECISION_EXCEEDED";
        }
        return null;
    }

    private static string? ValidateLinesForProfile(IReadOnlyCollection<InvoiceItem> items, BillingProfile profile)
    {
        foreach (var x in items)
        {
            if (profile.TaxRegime == "Standard" && x.TaxCategory is not ("StandardRate" or "ReducedRate")) return "TAX_TREATMENT_UNSUPPORTED";
            if (profile.TaxRegime == "SmallBusiness19" && (x.TaxCategory != "SmallBusiness19" || string.IsNullOrWhiteSpace(profile.SmallBusinessWording))) return "TAX_TREATMENT_UNSUPPORTED";
        }
        return null;
    }

    private static void ApplyLines(Invoice invoice, IReadOnlyList<InvoiceLineRequest> inputs)
    {
        foreach (var x in inputs)
        {
            var quantity = x.Quantity; var unit = decimal.Parse(x.UnitNet, CultureInfo.InvariantCulture); var discountValue = decimal.Parse(x.DiscountValue, CultureInfo.InvariantCulture);
            var baseNet = Round(quantity * unit); var discount = Discount(x.DiscountKind, discountValue, baseNet); var net = baseNet - discount;
            var rate = x.TaxCategory == "StandardRate" ? 19m : x.TaxCategory == "ReducedRate" ? 7m : 0m; var tax = Round(net * rate / 100m);
            invoice.Items.Add(new InvoiceItem { TenantId = invoice.TenantId, InvoiceId = invoice.Id, ItemType = Enum.Parse<InvoiceItemType>(x.Type), Description = x.Description.Trim(), Quantity = quantity, Unit = x.Unit.Trim(), UnitPriceNet = unit, DiscountKind = x.DiscountKind, DiscountValue = discountValue, DiscountAmount = discount, TaxCategory = x.TaxCategory, TaxTreatment = x.TaxCategory == "SmallBusiness19" ? "SmallBusiness19" : "Standard", TaxRate = rate, TaxReason = NullTrim(x.TaxReason), NetTotal = net, TaxTotal = tax, GrossTotal = net + tax });
        }
        Recalculate(invoice);
    }

    private static async Task ReplaceTaxSummaries(WorkshopDbContext db, Invoice invoice, CancellationToken ct)
    {
        var groups = invoice.Items.GroupBy(x => new { x.TaxCategory, x.TaxRate, x.TaxReason });
        foreach (var group in groups)
        {
            var taxable = group.Sum(x => Round(x.Quantity * x.UnitPriceNet));
            var discount = group.Sum(x => x.DiscountAmount ?? 0);
            var tax = group.Sum(x => x.TaxTotal);
            var gross = group.Sum(x => x.GrossTotal);
            db.InvoiceTaxSummaries.Add(new InvoiceTaxSummary { TenantId = invoice.TenantId, InvoiceId = invoice.Id, TaxCategory = group.Key.TaxCategory!, TaxRate = group.Key.TaxRate ?? 0, TaxReason = group.Key.TaxReason, TaxableBasis = Round(taxable), DiscountAmount = discount, TaxAmount = tax, GrossAmount = gross, CreatedAt = DateTimeOffset.UtcNow });
        }
        await Task.CompletedTask;
    }

    private static void Recalculate(Invoice invoice)
    {
        invoice.NetTotal = invoice.Items.Sum(x => x.NetTotal); invoice.TaxTotal = invoice.Items.Sum(x => x.TaxTotal); invoice.GrossTotal = invoice.Items.Sum(x => x.GrossTotal);
    }

    private static decimal Discount(string kind, decimal value, decimal baseNet) => kind switch { "None" => 0, "Percent" => Round(baseNet * value / 100m), "Amount" => Round(value), _ => throw new InvalidOperationException("Invalid discount kind") };
    private static decimal Round(decimal x) => decimal.Round(x, 2, MidpointRounding.AwayFromZero);
    private static bool TryMoney(string? value, out decimal amount) => decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount) && decimal.Round(amount, 2) == amount;
    private static string? NullTrim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string IdempotencyKey(HttpRequest request) => request.Headers.TryGetValue("Idempotency-Key", out var key) ? key.ToString() : "";
    private static string? NormalizeFormat(string format) => format.Equals("Pdf", StringComparison.OrdinalIgnoreCase) ? "Pdf" : format.Equals("En16931CiiXml", StringComparison.OrdinalIgnoreCase) || format.Equals("en16931-cii-xml", StringComparison.OrdinalIgnoreCase) ? "En16931CiiXml" : null;
    private static string TemplateVersion(string? key) => Templates.Single(x => x.Key == key).RenderVersion;
    private static string RenderVersion(string? key) => $"QuestPDF-2025.7.4+masterdata-bank-v1/{TemplateVersion(key)}";
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static string HashJson(object value) => Sha(JsonSerializer.SerializeToUtf8Bytes(value, WebJson));
    private static string InvoiceHash(Invoice invoice) => HashJson(new { invoice.Id, invoice.Kind, invoice.CustomerId, invoice.WorkOrderId, invoice.ServiceDate, invoice.ServicePeriodStart, invoice.ServicePeriodEnd, invoice.TemplateKey, invoice.Notes, invoice.SellerSnapshotJson, invoice.RecipientSnapshotJson, invoice.TaxProfileSnapshotJson, invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal, lines = invoice.Items.Select(x => new { x.Description, x.Quantity, x.UnitPriceNet, x.DiscountKind, x.DiscountValue, x.DiscountAmount, x.TaxCategory, x.TaxRate, x.TaxReason }) });

    private static async Task<WorkshopLogoAsset?> LoadWorkshopLogo(WorkshopDbContext db, WorkshopBrandingStorageService storage, Guid tenantId, CancellationToken ct)
    {
        var metadata = await db.WorkshopBrandings.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        return metadata is null ? null : await storage.ReadAsync(metadata, ct);
    }

    private static string SellerSnapshotJson(BillingProfile profile, WorkshopLogoAsset? logo)
    {
        var seller = ToProfile(profile);
        return JsonSerializer.Serialize(new
        {
            seller.SellerName,
            seller.Street,
            seller.PostalCode,
            seller.City,
            seller.CountryCode,
            seller.TaxNumber,
            seller.VatId,
            seller.BankName,
            seller.Iban,
            seller.Bic,
            seller.Phone,
            seller.Email,
            seller.Website,
            seller.TaxRegime,
            seller.EffectiveDate,
            seller.TaxPolicyVersion,
            seller.SmallBusinessWording,
            workshopLogo = logo is null ? null : new
            {
                logo.ContentType,
                logo.Width,
                logo.Height,
                sha256 = logo.Sha256
            }
        }, WebJson);
    }
    private static string Csv(string? value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
    private static IResult Problem(int status, string code) => Results.Json(new { type = "about:blank", title = code, status, code, traceId = Activity.Current?.Id }, statusCode: status, options: WebJson);
    private static BillingProfileDto ToProfile(BillingProfile profile) => new(profile.SellerLegalName, profile.Street, profile.PostalCode, profile.City, profile.CountryCode, profile.TaxNumber, profile.VatId, profile.TaxRegime, profile.EffectiveFrom, profile.TaxPolicyVersion, profile.SmallBusinessWording, profile.BankName, profile.Iban, profile.Bic, profile.Phone, profile.Email, profile.Website);
    private static string? NormalizeIban(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Replace(" ", "").Trim().ToUpperInvariant();
    private static string? NormalizeBic(string? value) => NullTrim(value)?.ToUpperInvariant();
    private static bool ValidEmail(string? value) => string.IsNullOrWhiteSpace(value) || System.Net.Mail.MailAddress.TryCreate(value.Trim(), out _);
    private static bool ValidWebsite(string? value) => string.IsNullOrWhiteSpace(value) || Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo);
    private static string? NormalizeWebsite(string? value) => NullTrim(value);
    private sealed record RecipientSnapshot(string LegalName, string? FirstName, string? LastName, string? CompanyName, string Street, string PostalCode, string City, string CountryCode, string? Email, string? Phone, string? VatId);
    private static RecipientSnapshot Recipient(InvoiceRecipientRequest r) => new((r.LegalName ?? "").Trim(), null, null, null, (r.Street ?? "").Trim(), (r.PostalCode ?? "").Trim(), (r.City ?? "").Trim(), "DE", NullTrim(r.Email), NullTrim(r.Phone), NullTrim(r.VatId));
    private static RecipientSnapshot RecipientFrom(Invoice invoice, Customer customer)
    {
        if (!string.IsNullOrWhiteSpace(invoice.RecipientSnapshotJson))
        {
            try { return JsonSerializer.Deserialize<RecipientSnapshot>(invoice.RecipientSnapshotJson, WebJson)!; } catch { }
        }
        return new RecipientSnapshot(customer.CompanyName ?? $"{customer.FirstName} {customer.LastName}".Trim(), customer.FirstName, customer.LastName, customer.CompanyName, customer.Street ?? "", customer.PostalCode ?? "", customer.City ?? "", "DE", customer.Email, customer.Phone, customer.VatId);
    }

    private static InvoiceArtifact Artifact(Guid tenantId, Guid invoiceId, string format, byte[] bytes, string mime, string generator, string? template, string? validation, string? validator, string? ruleset) => new() { TenantId = tenantId, InvoiceId = invoiceId, Format = format, ArtifactBytes = bytes, Sha256 = Sha(bytes), ByteLength = bytes.LongLength, MimeType = mime, GeneratorVersion = generator, TemplateVersion = template, ValidationStatus = validation, ValidatorVersion = validator, RulesetVersion = ruleset, CreatedAt = DateTimeOffset.UtcNow };
    private static async Task<List<InvoicePdfSettlementLine>> LoadPdfSettlements(WorkshopDbContext db, Guid tenantId, Guid finalInvoiceId, CancellationToken ct)
    {
        var rows = await db.InvoiceSettlements.AsNoTracking().Where(x => x.TenantId == tenantId && x.FinalInvoiceId == finalInvoiceId).ToListAsync(ct);
        if (rows.Count == 0) return [];
        var advanceIds = rows.Select(x => x.AdvanceInvoiceId).Distinct().ToList();
        var numbers = await db.Invoices.AsNoTracking().Where(x => x.TenantId == tenantId && advanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.InvoiceNumber, ct);
        return rows.Select(x => new InvoicePdfSettlementLine(numbers.GetValueOrDefault(x.AdvanceInvoiceId) ?? "", x.TaxCategory, x.TaxRate, x.TaxReason, x.AllocatedAmount - x.AllocatedTaxAmount, x.AllocatedTaxAmount, x.AllocatedAmount)).ToList();
    }
    private sealed record IdemResult(int Status, object Body);
    private static void AddAudit(WorkshopDbContext db, Guid tenantId, Guid actor, string action, string type, Guid? resource, string? before, string? after, string[] fields) => db.InvoiceAuditEvents.Add(new InvoiceAuditEvent { TenantId = tenantId, ActorUserId = actor, OccurredAt = DateTimeOffset.UtcNow, CorrelationId = Guid.NewGuid(), Action = action, ResourceType = type, ResourceId = resource, BeforeHash = before, AfterHash = after, SafeDiffJson = JsonSerializer.Serialize(fields, WebJson) });

    private static async Task<Invoice?> LoadInvoice(WorkshopDbContext db, Guid tenantId, Guid id, CancellationToken ct) => await db.Invoices.Include(x => x.Customer).Include(x => x.WorkOrder).Include(x => x.Items).Include(x => x.TaxSummaries).SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id && x.Customer != null && x.Customer.TenantId == tenantId && (x.WorkOrderId == null || x.WorkOrder != null && x.WorkOrder.TenantId == tenantId), ct);

    private static async Task<InvoiceDto?> ReadInvoice(WorkshopDbContext db, Guid tenantId, Guid id, CancellationToken ct)
    {
        var invoice = await LoadInvoice(db, tenantId, id, ct); if (invoice is null) return null;
        var relations = await db.InvoiceRelations.AsNoTracking().Where(x => x.TenantId == tenantId && (x.SourceInvoiceId == id || x.TargetInvoiceId == id)).ToListAsync(ct);
        var otherIds = relations.Select(x => x.SourceInvoiceId == id ? x.TargetInvoiceId : x.SourceInvoiceId).Distinct().ToList();
        var numbers = await db.Invoices.AsNoTracking().Where(x => x.TenantId == tenantId && otherIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.InvoiceNumber, ct);
        var relationDtos = relations.Select(x => new InvoiceRelationDto(x.RelationType, x.SourceInvoiceId == id ? x.TargetInvoiceId : x.SourceInvoiceId, numbers.GetValueOrDefault(x.SourceInvoiceId == id ? x.TargetInvoiceId : x.SourceInvoiceId), null, x.Reason)).ToList();
        var settlementRows = await db.InvoiceSettlements.AsNoTracking().Where(x => x.TenantId == tenantId && x.FinalInvoiceId == id).ToListAsync(ct);
        var advanceIds = settlementRows.Select(x => x.AdvanceInvoiceId).Distinct().ToList(); var advanceNumbers = await db.Invoices.AsNoTracking().Where(x => x.TenantId == tenantId && advanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.InvoiceNumber, ct);
        var settlements = settlementRows.GroupBy(x => x.AdvanceInvoiceId).Select(g => new InvoiceSettlementDto(g.Key, advanceNumbers.GetValueOrDefault(g.Key), g.Sum(x => x.AllocatedAmount), g.Select(x => new InvoiceAllocationDto(x.TaxCategory, x.TaxRate, x.TaxReason, x.AllocatedAmount, x.AllocatedTaxAmount)).ToList())).ToList();
        var paymentEvents = await db.PaymentEvents.AsNoTracking().Where(x => x.TenantId == tenantId && x.InvoiceId == id).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CreatedAt).ToListAsync(ct);
        var legacyPayments = await db.Payments.AsNoTracking().Where(x => x.TenantId == tenantId && x.InvoiceId == id).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var eventNet = paymentEvents.Sum(x => x.EventType == "Receipt" ? x.Amount : -x.Amount); var paid = invoice.PaidTotal + eventNet; var allocated = settlementRows.Sum(x => x.AllocatedAmount);
        var linked = await db.InvoiceRelations.AsNoTracking().Where(x => x.TenantId == tenantId && x.TargetInvoiceId == id && (x.RelationType == "Credits" || x.RelationType == "Debits")).Join(db.Invoices.AsNoTracking(), r => r.SourceInvoiceId, c => c.Id, (r, c) => new { r.RelationType, c.GrossTotal, c.Status }).Where(x => x.Status == InvoiceStatus.Finalized).ToListAsync(ct);
        var creditAdjustment = linked.Where(x => x.RelationType == "Credits").Sum(x => x.GrossTotal); var debitAdjustment = linked.Where(x => x.RelationType == "Debits").Sum(x => x.GrossTotal);
        var outstanding = Math.Max(0, invoice.GrossTotal - paid - allocated - creditAdjustment + debitAdjustment);
        var running = invoice.PaidTotal; var eventDtos = new List<InvoicePaymentEventDto>();
        foreach (var ev in paymentEvents) { running += ev.EventType == "Receipt" ? ev.Amount : -ev.Amount; eventDtos.Add(new(ev.Id, ev.EventType, ev.Amount, ev.ReceivedAt, ev.Method, ev.ExternalReference, ev.Note, ev.ReversesEventId, running)); }
        var artifacts = await db.InvoiceArtifacts.AsNoTracking().Where(x => x.TenantId == tenantId && x.InvoiceId == id).Select(x => new InvoiceArtifactDto(x.Format, x.Sha256, x.ByteLength, x.MimeType, x.GeneratorVersion, x.ValidationStatus == "Passed" ? "Valid" : x.ValidationStatus, x.ValidatorVersion, x.RulesetVersion)).ToListAsync(ct);
        BillingProfileDto? seller = null;
        if (!string.IsNullOrWhiteSpace(invoice.SellerSnapshotJson)) { try { seller = JsonSerializer.Deserialize<BillingProfileDto>(invoice.SellerSnapshotJson, WebJson); } catch { } }
        IReadOnlyDictionary<string,string?>? recipient = null;
        if (!string.IsNullOrWhiteSpace(invoice.RecipientSnapshotJson)) { try { recipient = JsonSerializer.Deserialize<Dictionary<string,string?>>(invoice.RecipientSnapshotJson, WebJson); } catch { } }
        var original = relations.FirstOrDefault(x => x.SourceInvoiceId == id && (x.RelationType == "Corrects" || x.RelationType == "Credits" || x.RelationType == "Debits"));
        var kind = invoice.Kind ?? "Standard"; var paymentStatus = outstanding == 0 ? "Paid" : paid > 0 ? "PartiallyPaid" : "Open";
        var displayStatus = invoice.Status.ToString();
        if (invoice.Status == InvoiceStatus.Finalized && invoice.Kind is not ("CreditNote" or "DebitNote" or "Correction"))
        {
            if (creditAdjustment - debitAdjustment >= invoice.GrossTotal && invoice.GrossTotal > 0) displayStatus = nameof(InvoiceStatus.VoidByCorrection);
        }
        return new InvoiceDto(invoice.Id, invoice.InvoiceNumber, invoice.CustomerId, invoice.Customer!.CompanyName ?? $"{invoice.Customer.FirstName} {invoice.Customer.LastName}".Trim(), invoice.WorkOrderId, kind, displayStatus, paymentStatus, invoice.IssueDate, invoice.DueDate, invoice.ServiceDate, invoice.ServicePeriodStart, invoice.ServicePeriodEnd, invoice.Currency ?? "EUR", invoice.TemplateKey ?? "Classic", invoice.TemplateVersion, invoice.RenderVersion, invoice.Notes, invoice.Items.Select(x => new InvoiceLineDto(x.Id, x.ItemType.ToString(), x.Description, x.Quantity, x.Unit, x.UnitPriceNet, x.DiscountKind ?? "None", x.DiscountValue ?? 0, x.DiscountAmount ?? 0, x.TaxCategory ?? "StandardRate", x.TaxRate, x.TaxReason, x.NetTotal, x.TaxTotal, x.GrossTotal)).ToList(), invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal, paid, allocated, outstanding, invoice.TaxSummaries.Select(x => new InvoiceTaxGroupDto(x.TaxCategory, x.TaxRate, x.TaxReason, x.TaxableBasis, x.DiscountAmount, x.TaxAmount, x.GrossAmount)).ToList(), relationDtos, settlements, eventDtos, artifacts, seller, recipient, original?.TargetInvoiceId, original?.Reason, invoice.RowVersion.ToString(CultureInfo.InvariantCulture));
    }

    private static InvoiceDto ToBasicDto(Invoice invoice, Customer customer) => new(invoice.Id, invoice.InvoiceNumber, invoice.CustomerId, customer.CompanyName ?? $"{customer.FirstName} {customer.LastName}".Trim(), invoice.WorkOrderId, invoice.Kind ?? "Standard", invoice.Status.ToString(), "Open", invoice.IssueDate, invoice.DueDate, invoice.ServiceDate, invoice.ServicePeriodStart, invoice.ServicePeriodEnd, invoice.Currency ?? "EUR", invoice.TemplateKey ?? "Classic", invoice.TemplateVersion, invoice.RenderVersion, invoice.Notes, invoice.Items.Select(x => new InvoiceLineDto(x.Id, x.ItemType.ToString(), x.Description, x.Quantity, x.Unit, x.UnitPriceNet, x.DiscountKind ?? "None", x.DiscountValue ?? 0, x.DiscountAmount ?? 0, x.TaxCategory ?? "StandardRate", x.TaxRate, x.TaxReason, x.NetTotal, x.TaxTotal, x.GrossTotal)).ToList(), invoice.NetTotal, invoice.TaxTotal, invoice.GrossTotal, invoice.PaidTotal, 0, invoice.GrossTotal, [], [], [], [], [], null, null, null, null, invoice.RowVersion.ToString(CultureInfo.InvariantCulture));

    private static void SetRecipientDraft(Invoice invoice, InvoiceRecipientRequest? recipient, Customer customer)
    {
        if (recipient is not null) invoice.RecipientSnapshotJson = JsonSerializer.Serialize(Recipient(recipient), WebJson);
        else invoice.RecipientSnapshotJson = JsonSerializer.Serialize(new RecipientSnapshot(customer.CompanyName ?? $"{customer.FirstName} {customer.LastName}".Trim(), customer.FirstName, customer.LastName, customer.CompanyName, customer.Street ?? "", customer.PostalCode ?? "", customer.City ?? "", "DE", customer.Email, customer.Phone, customer.VatId), WebJson);
    }

    private static object BuildCiiModel(Invoice invoice, string? originalInvoiceNumber, IReadOnlyList<object> settlements, decimal remainingDue)
    {
        var seller = JsonSerializer.Deserialize<JsonElement>(invoice.SellerSnapshotJson!, WebJson); var recipient = JsonSerializer.Deserialize<JsonElement>(invoice.RecipientSnapshotJson!, WebJson);
        string Get(JsonElement e, params string[] keys)
        {
            foreach (var key in keys) if (e.TryGetProperty(key, out var p)) return p.ToString();
            return "";
        }
        // The adapter receives only invoice data in a private file, never in argv or logs.
        return new { invoiceNumber = invoice.InvoiceNumber, issueDate = invoice.IssueDate.ToString("yyyy-MM-dd"), dueDate = invoice.DueDate.ToString("yyyy-MM-dd"), serviceDate = invoice.ServiceDate?.ToString("yyyy-MM-dd"), servicePeriodStart = invoice.ServicePeriodStart?.ToString("yyyy-MM-dd"), servicePeriodEnd = invoice.ServicePeriodEnd?.ToString("yyyy-MM-dd"), kind = invoice.Kind, originalInvoiceNumber, remainingDue, notes = invoice.Notes, currency = "EUR", seller = new { legalName = Get(seller, "sellerName", "sellerLegalName", "SellerLegalName"), street = Get(seller, "street"), postalCode = Get(seller, "postalCode"), city = Get(seller, "city"), taxNumber = Get(seller, "taxNumber"), vatId = Get(seller, "vatId"), phone = Get(seller, "phone"), email = Get(seller, "email"), bankName = Get(seller, "bankName"), iban = Get(seller, "iban"), bic = Get(seller, "bic") }, recipient = new { legalName = Get(recipient, "legalName"), street = Get(recipient, "street"), postalCode = Get(recipient, "postalCode"), city = Get(recipient, "city"), taxNumber = "", vatId = Get(recipient, "vatId") }, items = invoice.Items.Select(x => new { description = x.Description, unit = x.Unit, quantity = x.Quantity, unitPriceNet = x.UnitPriceNet, discountAmount = x.DiscountAmount ?? 0, taxCategory = x.TaxCategory, taxRate = x.TaxRate, taxReason = x.TaxReason }), settlements };
    }
}
