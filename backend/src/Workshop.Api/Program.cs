using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Workshop.Api.Api;
using Workshop.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddDbContext<WorkshopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database") ?? "Host=localhost;Database=workshop;Username=workshop;Password=change-me-in-development"));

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
builder.Services.AddSignalR();
var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(options => options.AddPolicy("Web", policy => policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<WorkshopDbContext>();
    await db.Database.EnsureCreatedAsync();
    await DevelopmentSeed.SeedAsync(db, app.Configuration, CancellationToken.None);
}
app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.UseHttpsRedirection();
app.UseCors("Web");
app.UseAuthentication();
app.UseAuthorization();
app.MapHub<WorkshopHub>("/hubs/workshop");

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok", timestamp = DateTimeOffset.UtcNow }))
    .WithTags("System").AllowAnonymous();
app.MapPost("/api/v1/auth/login", async (LoginRequest request, WorkshopDbContext db, IConfiguration configuration, CancellationToken ct) =>
{
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Email == request.Email.Trim().ToLowerInvariant() && x.IsActive, ct);
    if (user is null || !PasswordService.Verify(request.Password, user.PasswordHash))
        return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Login failed", detail: "The email or password is incorrect.", extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });
    var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user.Id && x.IsActive, ct);
    if (membership is null) return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "No active membership");
    var claims = new[] { new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim("tenant_id", membership.TenantId.ToString()), new Claim(ClaimTypes.Email, user.Email), new Claim(ClaimTypes.Name, user.DisplayName) };
    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:SigningKey"]!));
    var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    var token = new JwtSecurityToken(configuration["Jwt:Issuer"], configuration["Jwt:Audience"], claims, expires: DateTime.UtcNow.AddHours(8), signingCredentials: credentials);
    return Results.Ok(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token), expiresAt = token.ValidTo });
}).AllowAnonymous().WithTags("Identity");
app.MapGet("/api/v1/me", async (ITenantContext tenant, WorkshopDbContext db, CancellationToken ct) =>
{
    if (tenant.UserId is null || tenant.TenantId is null) return Results.Unauthorized();
    var membership = await db.Memberships.AsNoTracking().Include(x => x.User).Include(x => x.Roles).ThenInclude(x => x.Permissions)
        .SingleOrDefaultAsync(x => x.UserId == tenant.UserId && x.TenantId == tenant.TenantId && x.IsActive, ct);
    return membership is null ? Results.Forbid() : Results.Ok(new
    {
        userId = membership.UserId, tenantId = membership.TenantId,
        displayName = membership.User!.DisplayName,
        permissions = membership.Roles.SelectMany(x => x.Permissions).Select(x => x.Code).Distinct().Order().ToArray()
    });
}).RequireAuthorization().WithTags("Identity");
app.MapCoreEndpoints();

app.Run();

public partial class Program { }

internal static class DevelopmentSeed
{
    public static async Task SeedAsync(WorkshopDbContext db, IConfiguration configuration, CancellationToken ct)
    {
        var email = configuration["Seed:OwnerEmail"]?.Trim().ToLowerInvariant();
        var password = configuration["Seed:OwnerPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || await db.Users.AnyAsync(x => x.Email == email, ct)) return;
        var tenant = new Workshop.Api.Domain.Tenant { Name = "Demo Werkstatt", Slug = "demo-werkstatt" };
        var location = new Workshop.Api.Domain.Location { TenantId = tenant.Id, Name = "Hauptstandort", City = "Berlin" };
        var user = new Workshop.Api.Domain.User { Email = email, DisplayName = "Demo Administrator", PasswordHash = PasswordService.Hash(password) };
        var membership = new Workshop.Api.Domain.Membership { TenantId = tenant.Id, UserId = user.Id, LocationId = location.Id, EmployeeNumber = "ADMIN-001" };
        var role = new Workshop.Api.Domain.Role { TenantId = tenant.Id, Name = "Owner / Administrator" };
        db.AddRange(tenant, location, user, membership, role);
        membership.Roles.Add(role);
        db.Employees.Add(new Workshop.Api.Domain.Employee { TenantId = tenant.Id, UserId = user.Id, LocationId = location.Id, EmployeeNumber = "ADMIN-001", FirstName = "Demo", LastName = "Administrator", JobTitle = "Werkstattmanager", EmploymentStartDate = DateOnly.FromDateTime(DateTime.UtcNow) });
        await db.SaveChangesAsync(ct);
    }
}

public sealed record LoginRequest(string Email, string Password);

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
