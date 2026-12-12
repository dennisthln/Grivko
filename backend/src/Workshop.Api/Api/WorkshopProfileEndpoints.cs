using MediatR;
using Microsoft.AspNetCore.Mvc;
using Workshop.Api.Application.Common;
using Workshop.Api.Application.WorkshopProfile;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public static class WorkshopProfileEndpoints
{
    public static void MapWorkshopProfileEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/workshop-profile").RequireAuthorization().WithTags("Workshop Profile");
        api.MapPut("/billing", InvoiceControlEndpoints.PutProfile).WithTags("Billing Profile");
        api.MapGet("", async (ISender sender, CancellationToken ct) => ToHttpResult(await sender.Send(new GetWorkshopProfileQuery(), ct)));
        api.MapPut("", async (UpdateWorkshopProfileRequest request, ISender sender, CancellationToken ct) =>
        {
            if (request.Locations?.Any(location => location is null) == true)
                return Results.BadRequest(new { code = "invalid_workshop_profile" });
            var result = await sender.Send(new UpdateWorkshopProfileCommand(request.Name, request.Slug, request.DefaultLocale, request.TimeZone,
                request.Locations?.Select(location => location!).Select(location => new WorkshopLocationUpdate(location.Id, location.Name, location.Street, location.PostalCode, location.City, location.TimeZone)).ToArray()!), ct);
            return ToHttpResult(result);
        });
        api.MapGet("/logo", async (ISender sender, CancellationToken ct) =>
            ToLogoHttpResult(await sender.Send(new GetWorkshopLogoQuery(), ct)));
        api.MapPut("/logo", UploadLogo)
            .WithMetadata(new RequestSizeLimitAttribute(WorkshopLogoValidation.MaximumBytes + 1));
        api.MapDelete("/logo", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new DeleteWorkshopLogoCommand(), ct);
            return result.StatusCode == 200 ? Results.NoContent() : ToHttpResult(result);
        });
    }

    private static async Task<IResult> UploadLogo(HttpRequest request, ITenantContext tenant, WorkshopDbContext db, ISender sender, CancellationToken ct)
    {
        if (tenant.TenantId is null || tenant.UserId is null) return Results.Unauthorized();
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return Results.Forbid();
        if (request.ContentLength is > WorkshopLogoValidation.MaximumBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        var buffer = new byte[16 * 1024];
        await using var memory = new MemoryStream();
        while (true)
        {
            var read = await request.Body.ReadAsync(buffer, ct);
            if (read == 0) break;
            if (memory.Length + read > WorkshopLogoValidation.MaximumBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            await memory.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        var contentType = request.ContentType?.Split(';', 2)[0].Trim().ToLowerInvariant() ?? "";
        var result = await sender.Send(new UploadWorkshopLogoCommand(memory.ToArray(), contentType), ct);
        return ToHttpResult(result);
    }

    private static IResult ToLogoHttpResult(CommandResult<WorkshopLogoResponse> result) => result.StatusCode switch
    {
        200 => Results.Ok(result.Value),
        401 => Results.Unauthorized(),
        403 => Results.Forbid(),
        404 => Results.NoContent(),
        _ => Results.StatusCode(result.StatusCode)
    };

    private static IResult ToHttpResult(CommandResult<WorkshopProfileResponse> result) => result.StatusCode switch
    {
        200 => Results.Ok(result.Value),
        400 => Results.BadRequest(new { code = result.Code }),
        401 => Results.Unauthorized(),
        403 => Results.Forbid(),
        404 => Results.NotFound(new { code = result.Code }),
        409 => Results.Conflict(new { code = result.Code }),
        _ => Results.StatusCode(result.StatusCode)
    };

    private static IResult ToHttpResult(CommandResult<WorkshopLogoResponse> result) => result.StatusCode switch
    {
        200 => Results.Ok(result.Value),
        400 => Results.BadRequest(new { code = result.Code }),
        401 => Results.Unauthorized(),
        403 => Results.Forbid(),
        _ => Results.StatusCode(result.StatusCode)
    };

    private static IResult ToHttpResult(CommandResult<bool> result) => result.StatusCode switch
    {
        401 => Results.Unauthorized(),
        403 => Results.Forbid(),
        _ => Results.StatusCode(result.StatusCode)
    };
}

public sealed record UpdateWorkshopProfileRequest(string Name, string Slug, string DefaultLocale, string TimeZone, IReadOnlyList<UpdateWorkshopLocationRequest?>? Locations);
public sealed record UpdateWorkshopLocationRequest(Guid Id, string Name, string? Street, string? PostalCode, string? City, string TimeZone);
