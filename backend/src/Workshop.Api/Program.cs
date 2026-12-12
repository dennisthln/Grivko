using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MediatR;
using Workshop.Api.Api;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;
using Workshop.Api.Application.TimeClock;
using Workshop.Api.Application.Ai;
using Workshop.Api.Application.Vehicles;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddDbContext<WorkshopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database") ?? "Host=localhost;Database=workshop;Username=workshop;Password=change-me-in-development"));
builder.Services.AddSingleton<FirmwareStorageService>();
builder.Services.AddSingleton<WorkshopBrandingStorageService>();
builder.Services.AddHostedService<WorkshopBrandingCleanupService>();
builder.Services.AddHttpClient<GroqTranscriptionService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["AI:Groq:BaseUrl"] ?? "https://api.groq.com");
    client.Timeout = TimeSpan.FromSeconds(90);
});
builder.Services.AddHttpClient<DeepSeekService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["AI:DeepSeek:BaseUrl"] ?? "https://api.deepseek.com");
    client.Timeout = TimeSpan.FromSeconds(90);
});
builder.Services.AddScoped<IGroqTranscriptionService>(sp => sp.GetRequiredService<GroqTranscriptionService>());
builder.Services.AddScoped<IDeepSeekService>(sp => sp.GetRequiredService<DeepSeekService>());
var dataProtectionPath = builder.Configuration["DataProtection:KeyRingPath"] ?? Path.Combine(builder.Environment.ContentRootPath, "storage", "timeclock-keys");
Directory.CreateDirectory(dataProtectionPath);
builder.Services.AddDataProtection().SetApplicationName("Workshop.Api").PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));
builder.Services.AddScoped<TimeClockCardKeyProtection>();
builder.Services.AddScoped<OfflineTimeClockSnapshotService>();
builder.Services.AddScoped<OfflineTimeClockSyncService>();
builder.Services.AddScoped<RfidAssignmentService>();
builder.Services.AddScoped<TimeClockDeviceAuthentication>();
builder.Services.AddSingleton<VehicleRegistrationOcrService>();
builder.Services.AddHttpClient("PaddleOcr", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["OCR:BaseUrl"] ?? "http://ocr:8081");
    client.Timeout = TimeSpan.FromSeconds(75);
});
builder.Services.AddScoped<TimeClockProvisioningService>();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("timeclock", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("workshop-registration", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "missing-remote-ip", _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1), QueueLimit = 0, AutoReplenishment = true }));
});

var jwt = builder.Configuration.GetSection("Jwt");
var signingKey = jwt["SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required");
if (signingKey.Length < 32) throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 characters");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt["Issuer"],
        ValidateAudience = true, ValidAudience = jwt["Audience"],
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(1)
    };
});
builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.MaxDepth = 16;
});
builder.Services.AddSignalR();
builder.Services.AddMediatR(configuration => configuration.RegisterServicesFromAssemblyContaining<Program>());
var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(options => options.AddPolicy("Web", policy => policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.CustomSchemaIds(type => type.FullName?.Replace('+', '.') ?? type.Name);
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "LETTER_GENERATOR_API.xml");
    if (File.Exists(xmlPath)) options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
});
builder.Services.AddProblemDetails();

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<WorkshopDbContext>();
    // Keep local development databases created by EF compatible with the SQL
    // migration history used by deployments.
    await db.Database.EnsureCreatedAsync();
    await SqlMigrationRunner.ApplyAsync(db, Environment.GetEnvironmentVariable("WORKSHOP_MIGRATIONS_PATH") ?? Path.Combine(app.Environment.ContentRootPath, "migrations"), app.Environment.IsDevelopment(), CancellationToken.None);
    await DevelopmentSeed.SeedAsync(db, app.Configuration, CancellationToken.None);
    await DevelopmentSeed.EnsurePermissionsAsync(db, CancellationToken.None);
}
app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.UseHttpsRedirection();
app.UseCors("Web");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapHub<WorkshopHub>("/hubs/workshop");

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok", timestamp = DateTimeOffset.UtcNow }))
    .WithTags("System").AllowAnonymous();
app.MapMobileVersionEndpoints();
app.MapVehicleIntakeAiEndpoints();
app.MapWorkshopRegistrationEndpoints();
app.MapPost("/api/v1/auth/login", async (LoginRequest request, WorkshopDbContext db, IConfiguration configuration, CancellationToken ct) =>
{
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Email == request.Email.Trim().ToLowerInvariant() && x.IsActive, ct);
    if (user is null || !PasswordService.Verify(request.Password, user.PasswordHash))
        return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Login failed", detail: "The email or password is incorrect.", extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });
    var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user.Id && x.IsActive, ct);
    if (membership is null) return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "No active membership");
    var access = AuthTokenService.CreateAccessToken(user, membership.TenantId, configuration);
    var refreshToken = AuthTokenService.CreateRefreshToken();
    db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TenantId = membership.TenantId, TokenHash = AuthTokenService.HashRefreshToken(refreshToken), ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) });
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { accessToken = access.AccessToken, expiresAt = access.ExpiresAt, refreshToken, refreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(7) });
}).AllowAnonymous().WithTags("Identity");
app.MapPost("/api/v1/auth/refresh", async (RefreshRequest request, WorkshopDbContext db, IConfiguration configuration, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.RefreshToken)) return Results.Unauthorized();
    var tokenHash = AuthTokenService.HashRefreshToken(request.RefreshToken);
    var stored = await db.RefreshTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == tokenHash, ct);
    if (stored?.User is null || !stored.User.IsActive || stored.RevokedAt is not null || stored.ExpiresAt <= DateTimeOffset.UtcNow)
        return Results.Unauthorized();
    var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == stored.UserId && x.TenantId == stored.TenantId && x.IsActive, ct);
    if (membership is null) return Results.Unauthorized();
    stored.RevokedAt = DateTimeOffset.UtcNow;
    var replacement = AuthTokenService.CreateRefreshToken();
    db.RefreshTokens.Add(new RefreshToken { UserId = stored.UserId, TenantId = stored.TenantId, TokenHash = AuthTokenService.HashRefreshToken(replacement), ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) });
    var access = AuthTokenService.CreateAccessToken(stored.User, stored.TenantId, configuration);
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { accessToken = access.AccessToken, expiresAt = access.ExpiresAt, refreshToken = replacement, refreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(7) });
}).AllowAnonymous().WithTags("Identity");
app.MapGet("/api/v1/me", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
{
    if (tenant.UserId is null || tenant.TenantId is null) return Results.Unauthorized();
    var membership = await db.Memberships.AsNoTracking().Include(x => x.User).Include(x => x.Roles).ThenInclude(x => x.Permissions)
        .SingleOrDefaultAsync(x => x.UserId == tenant.UserId && x.TenantId == tenant.TenantId && x.IsActive, ct);
    return membership is null ? Results.Forbid() : Results.Ok(new
    {
        userId = membership.UserId, tenantId = membership.TenantId,
        email = membership.User!.Email,
        displayName = membership.User!.DisplayName,
        roles = membership.Roles.Select(x => x.Name).Distinct().Order().ToArray(),
        permissions = membership.Roles.SelectMany(x => x.Permissions).Select(x => x.Code).Distinct().Order().ToArray()
    });
}).RequireAuthorization().WithTags("Identity");
app.MapPut("/api/v1/account/email", async (ChangeEmailRequest request, HttpContext http, WorkshopDbContext db, CancellationToken ct) =>
{
    var user = await CurrentUserAsync(http, db, ct);
    if (user is null) return Results.Unauthorized();
    if (!PasswordService.Verify(request.CurrentPassword, user.PasswordHash))
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Current password is incorrect", extensions: new Dictionary<string, object?> { ["code"] = "current_password_invalid" });

    var email = request.Email.Trim().ToLowerInvariant();
    try
    {
        var parsed = new System.Net.Mail.MailAddress(email);
        if (parsed.Address != email) throw new FormatException();
    }
    catch (FormatException)
    {
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid email address", extensions: new Dictionary<string, object?> { ["code"] = "invalid_email" });
    }

    if (await db.Users.AnyAsync(x => x.Email == email && x.Id != user.Id, ct))
        return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Email address is already in use", extensions: new Dictionary<string, object?> { ["code"] = "email_in_use" });

    user.Email = email;
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { email = user.Email });
}).RequireAuthorization().WithTags("Identity");
app.MapPut("/api/v1/account/password", async (ChangePasswordRequest request, HttpContext http, WorkshopDbContext db, CancellationToken ct) =>
{
    var user = await CurrentUserAsync(http, db, ct);
    if (user is null) return Results.Unauthorized();
    if (!PasswordService.Verify(request.CurrentPassword, user.PasswordHash))
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Current password is incorrect", extensions: new Dictionary<string, object?> { ["code"] = "current_password_invalid" });
    if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 12)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "New password must contain at least 12 characters", extensions: new Dictionary<string, object?> { ["code"] = "password_too_short" });
    if (request.CurrentPassword == request.NewPassword)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "New password must be different", extensions: new Dictionary<string, object?> { ["code"] = "password_unchanged" });

    user.PasswordHash = PasswordService.Hash(request.NewPassword);
    await db.SaveChangesAsync(ct);
    return Results.NoContent();
}).RequireAuthorization().WithTags("Identity");
app.MapCoreEndpoints();
app.MapWorkshopProfileEndpoints();
app.MapLetterEndpoints();
app.MapLegacyInvoiceArchiveEndpoints();
app.MapDocumentsEndpoints();
app.MapServiceJobEndpoints();

static async Task<Workshop.Api.Domain.User?> CurrentUserAsync(HttpContext http, WorkshopDbContext db, CancellationToken ct)
{
    var id = http.User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
    return Guid.TryParse(id, out var userId)
        ? await db.Users.SingleOrDefaultAsync(x => x.Id == userId && x.IsActive, ct)
        : null;
}

app.Run();

public partial class Program { }

internal static class DevelopmentSeed
{
    private static readonly (string Code, string Description)[] PermissionCatalog =
    [
        ("admin.panel", "Access the workshop administration panel"),
        ("employees.read", "View employee administration"),
        ("employees.attendance.read.all", "View attendance and work time of all employees"),
        ("employees.attendance.read.self", "View own attendance and work time"),
        ("employees.manage", "Manage employee accounts"),
        ("attendance.manage", "View and correct team attendance"),
        ("reports.read", "View management reports"),
        ("work-orders.manage", "Manage workshop orders"),
        ("work-orders.read.all", "View all workshop orders"),
        ("work-orders.read.self", "View assigned workshop orders"),
        ("work-orders.workflow.manage", "Change workshop order workflow"),
        ("work-orders.notes.manage", "Add internal workshop order notes"),
        ("customers.manage", "Manage customers and vehicles"),
        ("billing.read", "View invoices, payments and invoice PDFs"),
        ("billing.manage", "Create, edit, finalize invoices and record payments"),
        ("billing.draft.manage", "Create and edit invoice drafts"),
        ("billing.finalize", "Finalize invoices"),
        ("billing.payment.record", "Record invoice receipts"),
        ("billing.payment.reverse", "Reverse new invoice receipt events"),
        ("billing.profile.manage", "Manage billing profile and tax settings"),
        ("billing.export", "Export invoice data"),
        ("billing.audit.read", "Read invoice audit events"),
        ("letters.read", "Read letters, catalog and final PDFs"),
        ("letters.manage", "Create, edit, finalize and cancel letters"),
        ("tasks.manage", "Manage team tasks"),
        ("calendar.manage", "Manage workshop calendar"),
        ("calendar.read", "View workshop calendar"),
        ("attendance.self", "Use personal attendance clock"),
        ("work-orders.self", "View assigned workshop orders"),
        ("tasks.self", "View assigned tasks"),
        ("work-sessions.self", "Track personal work sessions"),
        ("service-jobs.read", "View customer service jobs and service sites"),
        ("service-jobs.manage", "Manage customer service jobs, service sites, tasks and assignments")
    ];

    public static async Task EnsurePermissionsAsync(WorkshopDbContext db, CancellationToken ct)
    {
        var permissions = await db.Permissions.ToListAsync(ct);
        foreach (var item in PermissionCatalog.Where(item => permissions.All(permission => permission.Code != item.Code)))
        {
            var permission = new Permission { Code = item.Code, Description = item.Description };
            db.Permissions.Add(permission); permissions.Add(permission);
        }
        var ownerRoles = await db.Roles.Include(x => x.Permissions).Where(x => x.Name == "Owner / Administrator").ToListAsync(ct);
        foreach (var role in ownerRoles) foreach (var permission in permissions) if (!role.Permissions.Any(x => x.Code == permission.Code)) role.Permissions.Add(permission);
        await db.SaveChangesAsync(ct);
    }

    public static async Task SeedAsync(WorkshopDbContext db, IConfiguration configuration, CancellationToken ct)
    {
        var email = configuration["Seed:OwnerEmail"]?.Trim().ToLowerInvariant();
        var password = configuration["Seed:OwnerPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || await db.Users.AnyAsync(x => x.Email == email, ct) || await db.Tenants.AnyAsync(x => x.Slug == "demo-werkstatt", ct)) return;
        var tenant = new Workshop.Api.Domain.Tenant { Name = "Demo Werkstatt", Slug = "demo-werkstatt" };
        var location = new Workshop.Api.Domain.Location { TenantId = tenant.Id, Name = "Hauptstandort", City = "Berlin" };
        var user = new Workshop.Api.Domain.User { Email = email, DisplayName = "Lukas", PasswordHash = PasswordService.Hash(password) };
        var membership = new Workshop.Api.Domain.Membership { TenantId = tenant.Id, UserId = user.Id, LocationId = location.Id, EmployeeNumber = "ADMIN-001" };
        var role = new Workshop.Api.Domain.Role { TenantId = tenant.Id, Name = "Owner / Administrator" };
        db.AddRange(tenant, location, user, membership, role);
        membership.Roles.Add(role);
        db.Employees.Add(new Workshop.Api.Domain.Employee { TenantId = tenant.Id, UserId = user.Id, LocationId = location.Id, EmployeeNumber = "ADMIN-001", FirstName = "Lukas", LastName = "", JobTitle = "Werkstattmanager", EmploymentStartDate = DateOnly.FromDateTime(DateTime.UtcNow) });
        await db.SaveChangesAsync(ct);
    }
}

public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ChangeEmailRequest(string Email, string CurrentPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

internal static class PasswordService
{
    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256$120000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string encoded)
    {
        var parts = encoded.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out var iterations)) return false;
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[2]), iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
