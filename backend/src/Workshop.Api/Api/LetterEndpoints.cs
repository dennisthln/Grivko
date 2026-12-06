using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public static class LetterEndpoints
{
    public static void MapLetterEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/letters").RequireAuthorization();
        api.MapGet("/module", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var settings = await GetSettings(db, tenantId, ct);
            return Results.Ok(LetterSettingsDto.From(settings));
        });
        api.MapPut("/module", async (LetterSettingsRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var settings = await GetSettings(db, tenantId, ct);
            settings.Enabled = request.Enabled; settings.CompanyName = request.CompanyName?.Trim() ?? ""; settings.SenderLine = Clean(request.SenderLine); settings.Street = Clean(request.Street); settings.PostalCode = Clean(request.PostalCode); settings.City = Clean(request.City); settings.Phone = Clean(request.Phone); settings.Email = Clean(request.Email); settings.Website = Clean(request.Website); settings.TaxNumber = Clean(request.TaxNumber); settings.BankDetails = Clean(request.BankDetails); settings.FooterText = Clean(request.FooterText); settings.LogoDataUrl = request.LogoDataUrl;
            settings.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Ok(LetterSettingsDto.From(settings));
        });
        api.MapGet("", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var enabled = await db.LetterSettings.AsNoTracking().Where(x => x.TenantId == tenantId).Select(x => x.Enabled).SingleOrDefaultAsync(ct); if (!enabled) return Results.Ok(Array.Empty<LetterDto>());
            return Results.Ok(await db.Letters.AsNoTracking().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.CreatedAt).Take(100).Select(x => new LetterDto(x.Id, x.Title, x.RecipientCompany ?? x.RecipientName ?? "", x.Subject, x.CreatedAt, x.SentAt)).ToListAsync(ct));
        });
        api.MapPost("", async (LetterRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized();
            var settings = await GetSettings(db, tenantId, ct); if (!settings.Enabled) return Results.Conflict(new { code = "letters_module_disabled" });
            if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Body)) return Results.BadRequest(new { code = "letter_title_and_body_required" });
            var letter = new Letter { TenantId = tenantId, CreatedByUserId = userId, Title = request.Title.Trim(), RecipientName = Clean(request.RecipientName), RecipientCompany = Clean(request.RecipientCompany), RecipientStreet = Clean(request.RecipientStreet), RecipientPostalCode = Clean(request.RecipientPostalCode), RecipientCity = Clean(request.RecipientCity), RecipientEmail = Clean(request.RecipientEmail), Subject = Clean(request.Subject), Body = request.Body.Trim() };
            db.Letters.Add(letter); await db.SaveChangesAsync(ct); db.Documents.Add(new DocumentRecord { TenantId = tenantId, UploadedByUserId = userId, LetterId = letter.Id, FileName = $"{letter.Title}.pdf", Title = letter.Title, Category = "Brief", ContentType = "application/pdf" }); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/letters/{letter.Id}", LetterDetailDto.From(letter));
        });
        api.MapGet("/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var letter = await db.Letters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); return letter is null ? Results.NotFound() : Results.Ok(LetterDetailDto.From(letter)); });
        api.MapGet("/{id:guid}/pdf", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized(); var letter = await db.Letters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); var settings = await db.LetterSettings.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct); return letter is null || settings is null ? Results.NotFound() : Results.File(LetterPdfService.Render(letter, settings), "application/pdf", $"brief-{letter.Id:N}.pdf"); });
        api.MapDelete("/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var letter = await db.Letters.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (letter is null) return Results.NotFound(); db.Letters.Remove(letter); await db.SaveChangesAsync(ct); return Results.NoContent(); });
    }

    private static async Task<LetterSettings> GetSettings(WorkshopDbContext db, Guid tenantId, CancellationToken ct) { var settings = await db.LetterSettings.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct); if (settings is not null) return settings; settings = new LetterSettings { TenantId = tenantId, CompanyName = "" }; db.LetterSettings.Add(settings); await db.SaveChangesAsync(ct); return settings; }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record LetterSettingsRequest(bool Enabled, string? CompanyName, string? SenderLine, string? Street, string? PostalCode, string? City, string? Phone, string? Email, string? Website, string? TaxNumber, string? BankDetails, string? FooterText, string? LogoDataUrl);
public sealed record LetterRequest(string Title, string? RecipientName, string? RecipientCompany, string? RecipientStreet, string? RecipientPostalCode, string? RecipientCity, string? RecipientEmail, string? Subject, string Body);
public sealed record LetterSettingsDto(bool Enabled, string CompanyName, string? SenderLine, string? Street, string? PostalCode, string? City, string? Phone, string? Email, string? Website, string? TaxNumber, string? BankDetails, string? FooterText, string? LogoDataUrl) { public static LetterSettingsDto From(LetterSettings x) => new(x.Enabled, x.CompanyName, x.SenderLine, x.Street, x.PostalCode, x.City, x.Phone, x.Email, x.Website, x.TaxNumber, x.BankDetails, x.FooterText, x.LogoDataUrl); }
public sealed record LetterDto(Guid Id, string Title, string Recipient, string? Subject, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);
public sealed record LetterDetailDto(Guid Id, string Title, string? RecipientName, string? RecipientCompany, string? RecipientStreet, string? RecipientPostalCode, string? RecipientCity, string? RecipientEmail, string? Subject, string Body, DateTimeOffset CreatedAt, DateTimeOffset? SentAt) { public static LetterDetailDto From(Letter x) => new(x.Id, x.Title, x.RecipientName, x.RecipientCompany, x.RecipientStreet, x.RecipientPostalCode, x.RecipientCity, x.RecipientEmail, x.Subject, x.Body, x.CreatedAt, x.SentAt); }
