using MediatR;
using Microsoft.AspNetCore.Mvc;
using Workshop.Api.Application.Common;
using Workshop.Api.Application.Registration;

namespace Workshop.Api.Api;

public static class WorkshopRegistrationEndpoints
{
    public static void MapWorkshopRegistrationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/public/workshops", async (
                WorkshopRegistrationRequest request,
                HttpContext context,
                ISender sender,
                CancellationToken ct) =>
            {
                // The limiter uses only Connection.RemoteIpAddress; forwarded headers are
                // intentionally not enabled as a source of client identity.
                if (context.Connection.RemoteIpAddress is null)
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Client address unavailable", extensions: new Dictionary<string, object?> { ["code"] = "client_address_unavailable" });

                var result = await sender.Send(new RegisterWorkshopCommand(
                    request.Name,
                    request.Slug,
                    request.DefaultLocale,
                    request.TimeZone,
                    request.Address is null ? null : new WorkshopRegistrationAddress(request.Address.Street, request.Address.PostalCode, request.Address.City),
                    request.OwnerFirstName,
                    request.OwnerLastName,
                    request.OwnerEmail,
                    request.OwnerPassword), ct);
                return ToHttpResult(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("workshop-registration")
            .WithTags("Public Registration")
            .WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
    }

    private static IResult ToHttpResult(CommandResult<WorkshopRegistrationResponse> result) => result.StatusCode switch
    {
        StatusCodes.Status201Created => Results.Created("/api/v1/me", result.Value),
        StatusCodes.Status400BadRequest => Results.BadRequest(new { code = result.Code }),
        StatusCodes.Status409Conflict => Results.Conflict(new { code = result.Code }),
        StatusCodes.Status503ServiceUnavailable => Results.Problem(statusCode: result.StatusCode, title: "Registration temporarily unavailable", extensions: new Dictionary<string, object?> { ["code"] = result.Code }),
        _ => Results.StatusCode(result.StatusCode)
    };
}

public sealed record WorkshopRegistrationRequest(
    string Name,
    string Slug,
    string DefaultLocale,
    string TimeZone,
    WorkshopRegistrationAddressRequest? Address,
    string OwnerFirstName,
    string OwnerLastName,
    string OwnerEmail,
    string OwnerPassword);

public sealed record WorkshopRegistrationAddressRequest(string? Street, string? PostalCode, string? City);
