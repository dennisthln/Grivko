using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public static class LegacyInvoiceArchiveEndpoints
{
    private static readonly string[] PdfStatuses = ["matched_single_content", "matched_duplicate_content", "multiple_distinct_contents", "no_filename_match"];
    private static readonly string[] LineStatuses = ["matched", "mismatch", "no_numeric_positions"];
    private static readonly string[] SourceDocumentTypes = ["INVOICE", "INVOICE_REMINDER", "INVOICE_CANCELLATION"];

    public static void MapLegacyInvoiceArchiveEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/legacy-invoices").RequireAuthorization().WithTags("Legacy invoice archive");
        api.MapGet("", async (ITenantContext tenantContext, WorkshopDbContext db, string? search, string? sourceStatus, string? sourceDocumentType,
            DateOnly? dateFrom, DateOnly? dateTo, string? pdfMatchStatus, string? lineReconciliationStatus,
            int? page, int? pageSize, CancellationToken ct) =>
        {
            if (!TryContext(tenantContext, out var tenantId, out var userId)) return Results.Unauthorized();
            if (!await CanReadAsync(db, tenantId, userId, ct)) return Results.Forbid();

            var currentPage = page ?? 1;
            var size = pageSize ?? 50;
            if (currentPage is < 1 or > 100000 || size is < 1 or > 100
                || dateFrom > dateTo
                || sourceDocumentType is not null && !SourceDocumentTypes.Contains(sourceDocumentType, StringComparer.Ordinal)
                || pdfMatchStatus is not null && !PdfStatuses.Contains(pdfMatchStatus, StringComparer.Ordinal)
                || lineReconciliationStatus is not null && !LineStatuses.Contains(lineReconciliationStatus, StringComparer.Ordinal)
                || (search?.Trim().Length ?? 0) > 255)
                return Results.BadRequest(new { code = "validation_failed", message = "Invalid filter or pagination value." });

            IQueryable<LegacyInvoiceArchive> query = db.LegacyInvoiceArchives.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var prefix = search.Trim().ToLowerInvariant().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                query = db.LegacyInvoiceArchives.FromSqlInterpolated($@"
                    SELECT * FROM legacy_invoice_archive
                    WHERE ""TenantId"" = {tenantId}
                      AND (
                        lower(""InvoiceNumber"") LIKE {prefix} ESCAPE E'\\'
                        OR lower(COALESCE(""CustomerSnapshotJson"" ->> 'FirstName', ""CustomerSnapshotJson"" ->> 'firstName', '')) LIKE {prefix} ESCAPE E'\\'
                        OR lower(COALESCE(""CustomerSnapshotJson"" ->> 'LastName', ""CustomerSnapshotJson"" ->> 'lastName', '')) LIKE {prefix} ESCAPE E'\\'
                        OR lower(COALESCE(""CustomerSnapshotJson"" ->> 'CompanyName', ""CustomerSnapshotJson"" ->> 'company', '')) LIKE {prefix} ESCAPE E'\\'
                      )").AsNoTracking();
            }
            if (!string.IsNullOrWhiteSpace(sourceStatus)) query = query.Where(x => x.SourceStatus == sourceStatus);
            if (sourceDocumentType is not null) query = query.Where(x => x.SourceDocumentType == sourceDocumentType);
            if (dateFrom is DateOnly from) query = query.Where(x => x.InvoiceDate >= from.ToDateTime(TimeOnly.MinValue));
            if (dateTo is DateOnly to) query = query.Where(x => x.InvoiceDate <= to.ToDateTime(TimeOnly.MaxValue));
            if (pdfMatchStatus is not null) query = query.Where(x => x.PdfMatchStatus == pdfMatchStatus);
            if (lineReconciliationStatus is not null) query = query.Where(x => x.LineReconciliationStatus == lineReconciliationStatus);

            var total = await query.CountAsync(ct);
            var pageQuery = query.OrderByDescending(x => x.InvoiceDate).ThenBy(x => x.Id)
                .Skip((currentPage - 1) * size).Take(size);
            var rows = await ReadRows(pageQuery).ToListAsync(ct);
            var sourceStatusOptions = await db.LegacyInvoiceArchives.AsNoTracking().Where(x => x.TenantId == tenantId)
                .Select(x => x.SourceStatus).Distinct().OrderBy(x => x).ToArrayAsync(ct);
            var sourceDocumentTypeOptions = await db.LegacyInvoiceArchives.AsNoTracking().Where(x => x.TenantId == tenantId)
                .Select(x => x.SourceDocumentType).Distinct().OrderBy(x => x).ToArrayAsync(ct);
            return Results.Ok(new LegacyInvoiceListResponse(rows.Select(ListItem).ToArray(), total, currentPage, size, sourceStatusOptions, sourceDocumentTypeOptions));
        })
        .WithSummary("Listet Legacy-Rechnungen des aktiven Mandanten.")
        .WithDescription("Read-only Suche mit literalem, case-insensitivem Prefix; nutzt billing.read. sourceDocumentType filtert exakt nach Quelltyp. Datumsgrenzen sind inklusiv, Sortierung ist Rechnungsdatum absteigend und ID aufsteigend.")
        .Produces<LegacyInvoiceListResponse>().Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden);

        api.MapGet("/{id:guid}", async (Guid id, ITenantContext tenantContext, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!TryContext(tenantContext, out var tenantId, out var userId)) return Results.Unauthorized();
            if (!await CanReadAsync(db, tenantId, userId, ct)) return Results.Forbid();
            var item = await ReadRows(db.LegacyInvoiceArchives.AsNoTracking().Where(x => x.TenantId == tenantId && x.Id == id))
                .SingleOrDefaultAsync(ct);
            if (item is null) return Results.NotFound();
            return Results.Ok(Detail(item));
        })
        .WithSummary("Liest eine Legacy-Rechnung einschließlich Positionssnapshot.")
        .WithDescription("Read-only Detail mit billing.read; Tenant-ID wird ausschließlich aus dem authentifizierten Kontext bezogen.")
        .Produces<LegacyInvoiceDetailResponse>().Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);

        api.MapGet("/{id:guid}/pdf", async (Guid id, ITenantContext tenantContext, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!TryContext(tenantContext, out var tenantId, out var userId)) return Results.Unauthorized();
            if (!await CanReadAsync(db, tenantId, userId, ct)) return Results.Forbid();
            var item = await db.LegacyInvoiceArchives.AsNoTracking().Where(x => x.TenantId == tenantId && x.Id == id)
                .Select(x => new { x.PdfBytes, x.PdfSha256 }).SingleOrDefaultAsync(ct);
            if (item is null) return Results.NotFound();
            var bytes = item.PdfBytes;
            if (bytes is null || bytes.Length == 0 || string.IsNullOrEmpty(item.PdfSha256))
                return Results.Conflict(new { code = "legacy_pdf_unavailable" });
            byte[] expected;
            try { expected = Convert.FromHexString(item.PdfSha256); }
            catch (FormatException) { return Results.Conflict(new { code = "legacy_pdf_unavailable" }); }
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expected))
                return Results.Conflict(new { code = "legacy_pdf_unavailable" });
            return Results.File(bytes, "application/pdf", $"legacy-invoice-{id:N}.pdf");
        })
        .WithSummary("Liefert eine gespeicherte Legacy-PDF nach SHA-256-Prüfung.")
        .WithDescription("Nur vorhandene Bytes mit passendem SHA-256 werden ausgeliefert; nicht auflösbare oder inkonsistente PDFs liefern 409 ohne Bytes. Nutzt billing.read.")
        .Produces(StatusCodes.Status200OK, contentType: "application/pdf").Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound).Produces(StatusCodes.Status409Conflict);
    }

    private static bool TryContext(ITenantContext context, out Guid tenantId, out Guid userId)
    {
        tenantId = context.TenantId.GetValueOrDefault(); userId = context.UserId.GetValueOrDefault();
        return context.TenantId.HasValue && context.UserId.HasValue;
    }

    private static Task<bool> CanReadAsync(WorkshopDbContext db, Guid tenantId, Guid userId, CancellationToken ct) =>
        db.Memberships.AsNoTracking().AnyAsync(m => m.TenantId == tenantId && m.UserId == userId && m.IsActive
            && m.Roles.Any(r => r.Name == "Owner / Administrator" || r.Permissions.Any(p => p.Code == "billing.read")), ct);

    private static IQueryable<LegacyInvoiceArchiveReadRow> ReadRows(IQueryable<LegacyInvoiceArchive> query) => query.Select(row => new LegacyInvoiceArchiveReadRow(
        row.Id, row.InvoiceNumber, row.SourceDocumentType, row.InvoiceDate, row.SourceStatus, row.Currency, row.SourceTotalLexical,
        row.CustomerSnapshotJson, row.InvoiceLinesSnapshotJson, row.SourcePaymentSnapshotJson,
        row.LineReconciliationStatus, row.SourceValidationFlagsJson, row.PdfMatchStatus,
        row.PdfSha256 != null && (row.PdfMatchStatus == "matched_single_content" || row.PdfMatchStatus == "matched_duplicate_content")));

    private static LegacyInvoiceListItem ListItem(LegacyInvoiceArchiveReadRow row)
    {
        var customer = row.CustomerSnapshotJson.RootElement;
        var payment = row.SourcePaymentSnapshotJson?.RootElement;
        return new(row.Id, row.InvoiceNumber, row.SourceDocumentType, row.InvoiceDate, row.SourceStatus, row.Currency, row.SourceTotalLexical,
            Customer(customer), Payment(payment), row.PdfMatchStatus, row.LineReconciliationStatus,
            row.SourceValidationFlagsJson.RootElement, row.HasPdf);
    }

    private static LegacyInvoiceDetailResponse Detail(LegacyInvoiceArchiveReadRow row)
    {
        var item = ListItem(row);
        return new(item.Id, item.InvoiceNumber, item.SourceDocumentType, item.InvoiceDate, item.SourceStatus, item.Currency, item.TotalAmountRaw,
            item.CustomerSnapshot, item.SourcePaymentSnapshot, item.PdfMatchStatus, item.LineReconciliationStatus,
            item.SourceValidationFlags, item.HasPdf, row.InvoiceLinesSnapshotJson.RootElement);
    }

    private static LegacyInvoiceCustomerSnapshot Customer(JsonElement value) => new(
        GetString(value, "Salutation", "salutation"), GetString(value, "FirstName", "firstName"),
        GetString(value, "LastName", "lastName"), GetString(value, "CompanyName", "company"),
        GetString(value, "Street", "street"), GetString(value, "HouseNumber", "houseNumber") ?? GetString(value, "number", "number"),
        GetString(value, "Postcode", "postcode"), GetString(value, "City", "city"),
        GetString(value, "Country", "country"), GetString(value, "Email", "email"));

    private static LegacyInvoicePaymentSnapshot? Payment(JsonElement? value)
    {
        if (value is not JsonElement payment || payment.ValueKind != JsonValueKind.Object) return null;
        return new(GetBoolean(payment, "IsPaid"), GetString(payment, "PaymentType", "paymentType"),
            GetString(payment, "PaymentDeadline", "paymentDeadline") ?? GetString(payment, "payment_deadline", "payment_deadline"));
    }

    private static string? GetString(JsonElement value, string primary, string alternate)
    {
        if (value.TryGetProperty(primary, out var property) && property.ValueKind == JsonValueKind.String)
            return property.GetString();
        if (value.TryGetProperty(alternate, out property) && property.ValueKind == JsonValueKind.String)
            return property.GetString();
        return null;
    }

    private static bool? GetBoolean(JsonElement value, string key) =>
        value.TryGetProperty(key, out var property) && property.ValueKind is JsonValueKind.True or JsonValueKind.False ? property.GetBoolean() : null;
}

public sealed record LegacyInvoiceListResponse(LegacyInvoiceListItem[] Items, int Total, int Page, int PageSize, string[] SourceStatusOptions, string[] SourceDocumentTypeOptions);
internal sealed record LegacyInvoiceArchiveReadRow(Guid Id, string? InvoiceNumber, string SourceDocumentType, DateTime InvoiceDate, string SourceStatus,
    string? Currency, string SourceTotalLexical, JsonDocument CustomerSnapshotJson, JsonDocument InvoiceLinesSnapshotJson,
    JsonDocument? SourcePaymentSnapshotJson, string LineReconciliationStatus, JsonDocument SourceValidationFlagsJson,
    string PdfMatchStatus, bool HasPdf);
public sealed record LegacyInvoiceListItem(Guid Id, string? InvoiceNumber, string SourceDocumentType, DateTime InvoiceDate, string SourceStatus,
    string? Currency, string TotalAmountRaw, LegacyInvoiceCustomerSnapshot CustomerSnapshot,
    LegacyInvoicePaymentSnapshot? SourcePaymentSnapshot, string PdfMatchStatus, string LineReconciliationStatus,
    JsonElement SourceValidationFlags, bool HasPdf);
public sealed record LegacyInvoiceCustomerSnapshot(string? Salutation, string? FirstName, string? LastName,
    string? CompanyName, string? Street, string? HouseNumber, string? PostalCode, string? City, string? Country, string? Email);
public sealed record LegacyInvoicePaymentSnapshot(bool? IsPaid, string? PaymentType, string? PaymentDeadline);
public sealed record LegacyInvoiceDetailResponse(Guid Id, string? InvoiceNumber, string SourceDocumentType, DateTime InvoiceDate, string SourceStatus,
    string? Currency, string TotalAmountRaw, LegacyInvoiceCustomerSnapshot CustomerSnapshot,
    LegacyInvoicePaymentSnapshot? SourcePaymentSnapshot, string PdfMatchStatus, string LineReconciliationStatus,
    JsonElement SourceValidationFlags, bool HasPdf, JsonElement InvoiceLinesSnapshot);
