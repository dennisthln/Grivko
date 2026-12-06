namespace Workshop.Api.Api;

public sealed record MobileVersionResponse(string LatestVersion, string UpdateUrl);

public static class MobileVersionEndpoints
{
    public static void MapMobileVersionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/mobile/version", (IConfiguration configuration) =>
        {
            var latestVersion = configuration["MobileApp:LatestVersion"] ?? "0.1.0";
            var updateUrl = configuration["MobileApp:UpdateUrl"]
                ?? "https://play.google.com/store/apps/details?id=de.grivko.grivko";
            return Results.Ok(new MobileVersionResponse(latestVersion, updateUrl));
        }).AllowAnonymous().WithTags("Mobile");
    }
}
