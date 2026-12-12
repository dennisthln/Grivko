using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.WorkshopProfile;

public sealed record WorkshopProfileLocation(Guid Id, string Name, string? Street, string? PostalCode, string? City, string TimeZone);
public sealed record WorkshopProfileResponse(string Name, string Slug, string DefaultLocale, string TimeZone, IReadOnlyList<WorkshopProfileLocation> Locations);
public sealed record WorkshopLocationUpdate(Guid Id, string Name, string? Street, string? PostalCode, string? City, string TimeZone);
public sealed record UpdateWorkshopProfileCommand(string Name, string Slug, string DefaultLocale, string TimeZone, IReadOnlyList<WorkshopLocationUpdate> Locations) : IRequest<CommandResult<WorkshopProfileResponse>>;
public sealed record GetWorkshopProfileQuery : IRequest<CommandResult<WorkshopProfileResponse>>;

internal static class WorkshopProfileAccess
{
    public static Task<bool> IsAdministratorAsync(WorkshopDbContext db, ITenantContext tenant, CancellationToken ct) =>
        tenant.UserId is not Guid userId || tenant.TenantId is not Guid tenantId
            ? Task.FromResult(false)
            : db.Memberships.Include(x => x.Roles).ThenInclude(x => x.Permissions)
                .AnyAsync(x => x.UserId == userId && x.TenantId == tenantId && x.IsActive
                    && x.Roles.Any(role => role.Name == "Owner / Administrator" || role.Permissions.Any(permission => permission.Code == "admin.panel")), ct);

    public static bool IsTimeZone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 100) return false;
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(value.Trim()); return true; }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
        catch (ArgumentException) { return false; }
    }

    public static bool IsLocale(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 20) return false;
        try { _ = CultureInfo.GetCultureInfo(value.Trim()); return true; }
        catch (CultureNotFoundException) { return false; }
    }
}

public sealed class GetWorkshopProfileHandler(WorkshopDbContext db, ITenantContext tenant)
    : IRequestHandler<GetWorkshopProfileQuery, CommandResult<WorkshopProfileResponse>>
{
    public async Task<CommandResult<WorkshopProfileResponse>> Handle(GetWorkshopProfileQuery query, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is null) return new(401, default, "authentication_required");
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return new(403, default, "forbidden");
        var workshop = await db.Tenants.AsNoTracking().Where(x => x.Id == tenantId)
            .Select(x => new WorkshopProfileResponse(x.Name, x.Slug, x.DefaultLocale, x.TimeZone,
                db.Locations.AsNoTracking().Where(location => location.TenantId == tenantId).OrderBy(location => location.Name)
                    .Select(location => new WorkshopProfileLocation(location.Id, location.Name, location.Street, location.PostalCode, location.City, location.TimeZone)).ToList()))
            .SingleOrDefaultAsync(ct);
        return workshop is null ? CommandResult<WorkshopProfileResponse>.NotFound("workshop_not_found") : CommandResult<WorkshopProfileResponse>.Success(workshop);
    }
}

public sealed class UpdateWorkshopProfileHandler(WorkshopDbContext db, ITenantContext tenant)
    : IRequestHandler<UpdateWorkshopProfileCommand, CommandResult<WorkshopProfileResponse>>
{
    public async Task<CommandResult<WorkshopProfileResponse>> Handle(UpdateWorkshopProfileCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is null) return new(401, default, "authentication_required");
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return new(403, default, "forbidden");

        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Trim().Length > 200
            || string.IsNullOrWhiteSpace(command.Slug) || command.Slug.Trim().Length > 100
            || !System.Text.RegularExpressions.Regex.IsMatch(command.Slug.Trim(), "^[a-z0-9]+(?:-[a-z0-9]+)*$")
            || !WorkshopProfileAccess.IsLocale(command.DefaultLocale)
            || !WorkshopProfileAccess.IsTimeZone(command.TimeZone)
            || command.Locations is null
            || command.Locations.Any(location => location.Id == Guid.Empty || string.IsNullOrWhiteSpace(location.Name) || location.Name.Trim().Length > 200
                || location.Street?.Length > 200 || location.PostalCode?.Length > 30 || location.City?.Length > 100
                || !WorkshopProfileAccess.IsTimeZone(location.TimeZone))
            || command.Locations.Select(location => location.Id).Distinct().Count() != command.Locations.Count)
            return CommandResult<WorkshopProfileResponse>.BadRequest("invalid_workshop_profile");

        if (await db.Tenants.AnyAsync(x => x.Id != tenantId && x.Slug == command.Slug.Trim(), ct))
            return CommandResult<WorkshopProfileResponse>.Conflict("workshop_slug_exists");
        var workshop = await db.Tenants.SingleOrDefaultAsync(x => x.Id == tenantId, ct);
        if (workshop is null) return CommandResult<WorkshopProfileResponse>.NotFound("workshop_not_found");
        var locations = await db.Locations.Where(x => x.TenantId == tenantId).ToListAsync(ct);
        if (locations.Count != command.Locations.Count || locations.Any(location => command.Locations.All(update => update.Id != location.Id)))
            return CommandResult<WorkshopProfileResponse>.BadRequest("locations_changed_reload_required");

        workshop.Name = command.Name.Trim();
        workshop.Slug = command.Slug.Trim();
        workshop.DefaultLocale = command.DefaultLocale.Trim();
        workshop.TimeZone = command.TimeZone.Trim();
        foreach (var location in locations)
        {
            var update = command.Locations.Single(item => item.Id == location.Id);
            location.Name = update.Name.Trim();
            location.Street = Clean(update.Street);
            location.PostalCode = Clean(update.PostalCode);
            location.City = Clean(update.City);
            location.TimeZone = update.TimeZone.Trim();
        }

        await db.SaveChangesAsync(ct);
        return CommandResult<WorkshopProfileResponse>.Success(new(workshop.Name, workshop.Slug, workshop.DefaultLocale, workshop.TimeZone,
            locations.OrderBy(location => location.Name).Select(location => new WorkshopProfileLocation(location.Id, location.Name, location.Street, location.PostalCode, location.City, location.TimeZone)).ToList()));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
