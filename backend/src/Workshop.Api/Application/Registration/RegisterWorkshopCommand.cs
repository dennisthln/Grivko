using System.Net.Mail;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Workshop.Api.Api;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.Registration;

public sealed record WorkshopRegistrationAddress(string? Street, string? PostalCode, string? City);

public sealed record RegisterWorkshopCommand(
    string Name,
    string Slug,
    string DefaultLocale,
    string TimeZone,
    WorkshopRegistrationAddress? Address,
    string OwnerFirstName,
    string OwnerLastName,
    string OwnerEmail,
    string OwnerPassword) : IRequest<CommandResult<WorkshopRegistrationResponse>>;

public sealed record WorkshopRegistrationResponse(
    Guid TenantId,
    Guid LocationId,
    Guid UserId,
    string AccessToken,
    DateTime ExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

public sealed class RegisterWorkshopHandler(WorkshopDbContext db, IConfiguration configuration)
    : IRequestHandler<RegisterWorkshopCommand, CommandResult<WorkshopRegistrationResponse>>
{
    private static readonly string[] RequiredAdminPermissions = ["admin.panel", "employees.read", "employees.manage"];

    public async Task<CommandResult<WorkshopRegistrationResponse>> Handle(RegisterWorkshopCommand command, CancellationToken ct)
    {
        var name = command.Name?.Trim();
        // Slugs are case-insensitive identifiers at the registration boundary;
        // persist one canonical lowercase form so the unique index is authoritative.
        var slug = command.Slug?.Trim().ToLowerInvariant();
        var locale = command.DefaultLocale?.Trim();
        var timeZone = command.TimeZone?.Trim();
        var firstName = command.OwnerFirstName?.Trim();
        var lastName = command.OwnerLastName?.Trim();
        var email = command.OwnerEmail?.Trim().ToLowerInvariant();
        if (!IsValid(command, name, slug, locale, timeZone, firstName, lastName, email))
            return CommandResult<WorkshopRegistrationResponse>.BadRequest("invalid_registration");

        // A uniform conflict response prevents account and slug enumeration.
        if (await db.Users.AnyAsync(x => x.Email == email, ct)
            || await db.Tenants.AnyAsync(x => x.Slug == slug, ct))
            return CommandResult<WorkshopRegistrationResponse>.Conflict("registration_unavailable");

        var permissions = await db.Permissions.ToListAsync(ct);
        if (RequiredAdminPermissions.Any(code => permissions.All(permission => permission.Code != code)))
            return new CommandResult<WorkshopRegistrationResponse>(503, default, "registration_temporarily_unavailable");

        var tenant = new Tenant { Name = name!, Slug = slug!, DefaultLocale = locale!, TimeZone = timeZone! };
        var location = new Location
        {
            TenantId = tenant.Id,
            Name = "Hauptstandort",
            TimeZone = timeZone!,
            Street = NormalizeOptional(command.Address?.Street),
            PostalCode = NormalizeOptional(command.Address?.PostalCode),
            City = NormalizeOptional(command.Address?.City)
        };
        var user = new User
        {
            Email = email!,
            DisplayName = $"{firstName} {lastName}",
            PasswordHash = PasswordService.Hash(command.OwnerPassword)
        };
        var membership = new Membership
        {
            TenantId = tenant.Id,
            UserId = user.Id,
            LocationId = location.Id,
            EmployeeNumber = "ADMIN-001",
            IsActive = true
        };
        var role = new Role { TenantId = tenant.Id, Name = "Owner / Administrator" };
        // The new role receives only permissions present in the shared catalog; no catalog or
        // existing tenant role is changed by signup.
        role.Permissions = permissions;
        membership.Roles.Add(role);
        var employee = new Employee
        {
            TenantId = tenant.Id,
            UserId = user.Id,
            LocationId = location.Id,
            EmployeeNumber = "ADMIN-001",
            FirstName = firstName!,
            LastName = lastName!,
            JobTitle = "Werkstattinhaber",
            Status = EmploymentStatus.Active,
            EmploymentStartDate = DateOnly.FromDateTime(DateTime.UtcNow)
        };

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.AddRange(tenant, location, user, membership, role, employee);
            await db.SaveChangesAsync(ct);

            var access = AuthTokenService.CreateAccessToken(user, tenant.Id, configuration);
            var refreshToken = AuthTokenService.CreateRefreshToken();
            var refreshExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = user.Id,
                TenantId = tenant.Id,
                TokenHash = AuthTokenService.HashRefreshToken(refreshToken),
                ExpiresAt = refreshExpiresAt
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return CommandResult<WorkshopRegistrationResponse>.Success(new(
                tenant.Id, location.Id, user.Id, access.AccessToken, access.ExpiresAt,
                refreshToken, refreshExpiresAt), StatusCodes.Status201Created);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return CommandResult<WorkshopRegistrationResponse>.Conflict("registration_unavailable");
        }
    }

    private static bool IsValid(RegisterWorkshopCommand command, string? name, string? slug, string? locale,
        string? timeZone, string? firstName, string? lastName, string? email)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200
            || slug is null || slug.Length is < 1 or > 100 || !Regex.IsMatch(slug, "^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)
            || string.IsNullOrWhiteSpace(locale) || locale.Length > 16
            || !WorkshopProfile.WorkshopProfileAccess.IsLocale(locale)
            || string.IsNullOrWhiteSpace(timeZone) || timeZone.Length > 64
            || !WorkshopProfile.WorkshopProfileAccess.IsTimeZone(timeZone)
            || string.IsNullOrWhiteSpace(firstName) || firstName.Length > 160
            || string.IsNullOrWhiteSpace(lastName) || lastName.Length > 160
            || firstName.Length + 1 + lastName.Length > 200
            || string.IsNullOrWhiteSpace(email) || email.Length > 320
            || string.IsNullOrWhiteSpace(command.OwnerPassword) || command.OwnerPassword.Length is < 12 or > 128)
            return false;

        try
        {
            var parsed = new MailAddress(email);
            if (!string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch (FormatException) { return false; }

        var address = command.Address;
        return address is null
            || ((NormalizeOptional(address.Street) is not { Length: > 200 })
                && (NormalizeOptional(address.PostalCode) is not { Length: > 20 })
                && (NormalizeOptional(address.City) is not { Length: > 100 }));
    }

    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) return true;
        return false;
    }
}
