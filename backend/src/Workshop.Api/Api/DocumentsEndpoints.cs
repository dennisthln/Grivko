using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public static class DocumentsEndpoints
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase) { "application/pdf", "image/jpeg", "image/png", "image/webp", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" };

    public static void MapDocumentsEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/documents").RequireAuthorization();
        api.MapGet("", async (ITenantContext tenant, WorkshopDbContext db, string? search, string? category, bool? archived, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var query = db.Documents.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsArchived == (archived == true));
            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLowerInvariant(); query = query.Where(x => x.Title.ToLower().Contains(term) || x.FileName.ToLower().Contains(term) || (x.Tags != null && x.Tags.ToLower().Contains(term)) || (x.SourceSystem != null && x.SourceSystem.ToLower().Contains(term)) || (x.ExternalId != null && x.ExternalId.ToLower().Contains(term))); }
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
            return Results.Ok(await query.OrderByDescending(x => x.DocumentDate ?? DateOnly.FromDateTime(x.CreatedAt.DateTime)).ThenByDescending(x => x.CreatedAt).Take(250).Select(x => new DocumentDto(x.Id, x.Title, x.FileName, x.Category, x.Tags, x.SourceSystem, x.ExternalId, x.DocumentDate, x.ContentType, x.SizeBytes, x.LetterId, x.CustomerId, x.VehicleId, x.WorkOrderId, x.CreatedAt, x.IsArchived)).ToListAsync(ct));
        });
        api.MapPost("", async (HttpRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized();
            var form = await request.ReadFormAsync(ct); var file = form.Files.GetFile("file"); if (file is null || file.Length == 0) return Results.BadRequest(new { code = "document_file_required" }); if (file.Length > 15 * 1024 * 1024) return Results.BadRequest(new { code = "document_too_large" });
            var type = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType; if (!AllowedTypes.Contains(type)) return Results.BadRequest(new { code = "document_type_not_supported" });
            await using var stream = file.OpenReadStream(); using var memory = new MemoryStream(); await stream.CopyToAsync(memory, ct); var title = string.IsNullOrWhiteSpace(form["title"]) ? Path.GetFileNameWithoutExtension(file.FileName) : form["title"].ToString().Trim();
            var document = new DocumentRecord { TenantId = tenantId, UploadedByUserId = userId, FileName = Path.GetFileName(file.FileName), Title = title[..Math.Min(240, title.Length)], Category = string.IsNullOrWhiteSpace(form["category"]) ? "Sonstiges" : form["category"].ToString().Trim()[..Math.Min(80, form["category"].ToString().Trim().Length)], Tags = string.IsNullOrWhiteSpace(form["tags"]) ? null : form["tags"].ToString().Trim(), SourceSystem = "Web", DocumentDate = DateOnly.TryParse(form["documentDate"], out var documentDate) ? documentDate : DateOnly.FromDateTime(DateTime.UtcNow), ContentType = type, Content = memory.ToArray(), SizeBytes = memory.Length, CustomerId = Guid.TryParse(form["customerId"], out var customerId) ? customerId : null, VehicleId = Guid.TryParse(form["vehicleId"], out var vehicleId) ? vehicleId : null, WorkOrderId = Guid.TryParse(form["workOrderId"], out var workOrderId) ? workOrderId : null };
            db.Documents.Add(document); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/documents/{document.Id}", DocumentDto.From(document));
        });
        app.MapPost("/api/v1/integrations/documents", async (HttpRequest request, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (!request.Headers.TryGetValue("X-Documents-Api-Key", out var supplied) || string.IsNullOrWhiteSpace(supplied)) return Results.Unauthorized();
            var key = await db.DocumentIntegrationKeys.SingleOrDefaultAsync(x => x.KeyHash == HashKey(supplied.ToString()) && x.IsActive, ct); if (key is null) return Results.Unauthorized();
            var form = await request.ReadFormAsync(ct); var file = form.Files.GetFile("file"); if (file is null || file.Length == 0 || file.Length > 15 * 1024 * 1024) return Results.BadRequest(new { code = "document_file_required_or_too_large" }); var type = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType; if (!AllowedTypes.Contains(type)) return Results.BadRequest(new { code = "document_type_not_supported" });
            await using var stream = file.OpenReadStream(); using var memory = new MemoryStream(); await stream.CopyToAsync(memory, ct); var title = string.IsNullOrWhiteSpace(form["title"]) ? Path.GetFileNameWithoutExtension(file.FileName) : form["title"].ToString().Trim(); var externalId = string.IsNullOrWhiteSpace(form["externalId"]) ? null : form["externalId"].ToString().Trim(); var source = string.IsNullOrWhiteSpace(form["sourceSystem"]) ? key.Name : form["sourceSystem"].ToString().Trim();
            if (externalId is not null && await db.Documents.AnyAsync(x => x.TenantId == key.TenantId && x.SourceSystem == source && x.ExternalId == externalId && !x.IsArchived, ct)) return Results.Conflict(new { code = "document_external_id_exists" });
            var document = new DocumentRecord { TenantId = key.TenantId, UploadedByUserId = key.CreatedByUserId, FileName = Path.GetFileName(file.FileName), Title = title[..Math.Min(240, title.Length)], Category = string.IsNullOrWhiteSpace(form["category"]) ? "Sonstiges" : form["category"].ToString().Trim()[..Math.Min(80, form["category"].ToString().Trim().Length)], Tags = string.IsNullOrWhiteSpace(form["tags"]) ? null : form["tags"].ToString().Trim(), SourceSystem = source, ExternalId = externalId, DocumentDate = DateOnly.TryParse(form["documentDate"], out var documentDate) ? documentDate : DateOnly.FromDateTime(DateTime.UtcNow), ContentType = type, Content = memory.ToArray(), SizeBytes = memory.Length };
            db.Documents.Add(document); key.LastUsedAt = DateTimeOffset.UtcNow; key.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/documents/{document.Id}", DocumentDto.From(document));
        }).AllowAnonymous().WithTags("Document integrations");
        api.MapPost("/integration-keys", async (IntegrationKeyRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { if (tenant.TenantId is not Guid tenantId || tenant.UserId is not Guid userId) return Results.Unauthorized(); if (!await CanManageAsync(tenantId, userId, db, ct)) return Results.Forbid(); if (string.IsNullOrWhiteSpace(request.Name)) return Results.BadRequest(new { code = "integration_name_required" }); var raw = $"doc_{Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()}"; var key = new DocumentIntegrationKey { TenantId = tenantId, CreatedByUserId = userId, Name = request.Name.Trim(), KeyHash = HashKey(raw) }; db.DocumentIntegrationKeys.Add(key); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/documents/integration-keys/{key.Id}", new { id = key.Id, key.Name, apiKey = raw }); });
        api.MapGet("/integration-keys", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => Results.Ok(await db.DocumentIntegrationKeys.AsNoTracking().Where(x => x.TenantId == tenant.TenantId).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.IsActive, x.LastUsedAt, x.CreatedAt }).ToListAsync(ct)));
        api.MapDelete("/integration-keys/{id:guid}", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var key = await db.DocumentIntegrationKeys.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (key is null) return Results.NotFound(); key.IsActive = false; key.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.NoContent(); });
        api.MapGet("/{id:guid}/content", async (Guid id, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
        {
            if (tenant.TenantId is not Guid tenantId) return Results.Unauthorized();
            var document = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsArchived, ct); if (document is null) return Results.NotFound();
            if (document.LetterId is Guid letterId) { var letter = await db.Letters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == letterId && x.TenantId == tenantId, ct); var settings = await db.LetterSettings.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct); if (letter is null || settings is null) return Results.NotFound(); return Results.File(LetterPdfService.Render(letter, settings), "application/pdf", document.FileName); }
            return Results.File(document.Content ?? [], document.ContentType, document.FileName);
        });
        api.MapPatch("/{id:guid}", async (Guid id, DocumentUpdateRequest request, ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) => { var document = await db.Documents.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant.TenantId, ct); if (document is null) return Results.NotFound(); document.Title = string.IsNullOrWhiteSpace(request.Title) ? document.Title : request.Title.Trim()[..Math.Min(240, request.Title.Trim().Length)]; document.Category = string.IsNullOrWhiteSpace(request.Category) ? document.Category : request.Category.Trim()[..Math.Min(80, request.Category.Trim().Length)]; document.Tags = string.IsNullOrWhiteSpace(request.Tags) ? null : request.Tags.Trim(); document.IsArchived = request.IsArchived ?? document.IsArchived; document.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); return Results.Ok(DocumentDto.From(document)); });
    }

    private static string HashKey(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value.Trim())));
    private static Task<bool> CanManageAsync(Guid tenantId, Guid userId, WorkshopDbContext db, CancellationToken ct) => db.Memberships.AnyAsync(x => x.TenantId == tenantId && x.UserId == userId && x.IsActive && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(permission => permission.Code == "attendance.manage")), ct);
}

public sealed record IntegrationKeyRequest(string Name);
public sealed record DocumentUpdateRequest(string? Title, string? Category, string? Tags, bool? IsArchived);
public sealed record DocumentDto(Guid Id, string Title, string FileName, string Category, string? Tags, string? SourceSystem, string? ExternalId, DateOnly? DocumentDate, string ContentType, long SizeBytes, Guid? LetterId, Guid? CustomerId, Guid? VehicleId, Guid? WorkOrderId, DateTimeOffset CreatedAt, bool IsArchived) { public static DocumentDto From(DocumentRecord x) => new(x.Id, x.Title, x.FileName, x.Category, x.Tags, x.SourceSystem, x.ExternalId, x.DocumentDate, x.ContentType, x.SizeBytes, x.LetterId, x.CustomerId, x.VehicleId, x.WorkOrderId, x.CreatedAt, x.IsArchived); }
