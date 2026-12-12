using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Workshop.Api.Application.Common;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Application.WorkshopProfile;

public sealed record WorkshopLogoResponse(string ContentType, int Width, int Height, string DataUrl);
public sealed record GetWorkshopLogoQuery : IRequest<CommandResult<WorkshopLogoResponse>>;
public sealed record UploadWorkshopLogoCommand(byte[] Bytes, string ContentType) : IRequest<CommandResult<WorkshopLogoResponse>>;
public sealed record DeleteWorkshopLogoCommand : IRequest<CommandResult<bool>>;

public sealed class GetWorkshopLogoHandler(WorkshopDbContext db, ITenantContext tenant, WorkshopBrandingStorageService storage)
    : IRequestHandler<GetWorkshopLogoQuery, CommandResult<WorkshopLogoResponse>>
{
    public async Task<CommandResult<WorkshopLogoResponse>> Handle(GetWorkshopLogoQuery query, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is null) return new(401, default, "authentication_required");
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return new(403, default, "forbidden");
        // Hold a shared row lock through the file read so a replacement/deletion
        // on another API replica cannot unlink the immutable asset mid-response.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var metadata = await db.WorkshopBrandings.FromSqlInterpolated(
                $"SELECT * FROM workshop_branding WHERE \"TenantId\" = {tenantId} FOR SHARE")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (metadata is null) return CommandResult<WorkshopLogoResponse>.NotFound("workshop_logo_not_found");
        try
        {
            var response = ToResponse(await storage.ReadAsync(metadata, ct));
            await transaction.CommitAsync(ct);
            return CommandResult<WorkshopLogoResponse>.Success(response);
        }
        catch (WorkshopLogoStorageException ex) { return new(503, default, ex.Code); }
    }

    internal static WorkshopLogoResponse ToResponse(WorkshopLogoAsset logo) =>
        new(logo.ContentType, logo.Width, logo.Height, $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Bytes)}");
}

public sealed class UploadWorkshopLogoHandler(WorkshopDbContext db, ITenantContext tenant, WorkshopBrandingStorageService storage,
    ILogger<UploadWorkshopLogoHandler> logger)
    : IRequestHandler<UploadWorkshopLogoCommand, CommandResult<WorkshopLogoResponse>>
{
    public async Task<CommandResult<WorkshopLogoResponse>> Handle(UploadWorkshopLogoCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is null) return new(401, default, "authentication_required");
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return new(403, default, "forbidden");

        await using var tenantLock = await storage.AcquireTenantLockAsync(tenantId, ct);
        WorkshopLogoAsset saved;
        try { saved = await storage.SaveAsync(tenantId, command.Bytes, command.ContentType, ct); }
        catch (WorkshopLogoValidationException ex) { return CommandResult<WorkshopLogoResponse>.BadRequest(ex.Code); }
        catch (WorkshopLogoStorageException ex) { return new(503, default, ex.Code); }

        string? oldRelativePath;
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var previous = await db.WorkshopBrandings.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
            oldRelativePath = previous?.RelativePath;
            if (previous is null)
            {
                previous = new WorkshopBranding { TenantId = tenantId, RelativePath = saved.RelativePath, ContentType = saved.ContentType, SizeBytes = saved.SizeBytes, Sha256 = saved.Sha256, Width = saved.Width, Height = saved.Height };
                db.WorkshopBrandings.Add(previous);
            }
            else
            {
                previous.RelativePath = saved.RelativePath;
                previous.ContentType = saved.ContentType;
                previous.SizeBytes = saved.SizeBytes;
                previous.Sha256 = saved.Sha256;
                previous.Width = saved.Width;
                previous.Height = saved.Height;
                previous.UpdatedAt = DateTimeOffset.UtcNow;
            }
            if (oldRelativePath is not null && oldRelativePath != saved.RelativePath)
                db.WorkshopBrandingCleanups.Add(new WorkshopBrandingCleanup { TenantId = tenantId, RelativePath = oldRelativePath });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                // This transaction is known not to have committed, so the new
                // immutable file cannot be referenced by committed metadata.
                if (!storage.TryDelete(saved))
                {
                    db.ChangeTracker.Clear();
                    db.WorkshopBrandingCleanups.Add(new WorkshopBrandingCleanup { TenantId = tenantId, RelativePath = saved.RelativePath });
                    try { await db.SaveChangesAsync(CancellationToken.None); }
                    catch (Exception cleanupException)
                    {
                        logger.LogError(cleanupException, "Unable to queue cleanup for an unreferenced workshop logo for tenant {TenantId}", tenantId);
                    }
                }
                throw;
            }

            // If commit acknowledgement is lost, keep the immutable file: the
            // database may have committed and may now reference it.
            await transaction.CommitAsync(ct);
        }

        return CommandResult<WorkshopLogoResponse>.Success(GetWorkshopLogoHandler.ToResponse(saved));
    }
}

public sealed class DeleteWorkshopLogoHandler(WorkshopDbContext db, ITenantContext tenant, WorkshopBrandingStorageService storage)
    : IRequestHandler<DeleteWorkshopLogoCommand, CommandResult<bool>>
{
    public async Task<CommandResult<bool>> Handle(DeleteWorkshopLogoCommand command, CancellationToken ct)
    {
        if (tenant.TenantId is not Guid tenantId || tenant.UserId is null) return new(401, default, "authentication_required");
        if (!await WorkshopProfileAccess.IsAdministratorAsync(db, tenant, ct)) return new(403, default, "forbidden");
        await using var tenantLock = await storage.AcquireTenantLockAsync(tenantId, ct);
        WorkshopBranding? metadata;
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            metadata = await db.WorkshopBrandings.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
            if (metadata is null) return CommandResult<bool>.Success(true);
            db.WorkshopBrandings.Remove(metadata);
            db.WorkshopBrandingCleanups.Add(new WorkshopBrandingCleanup { TenantId = tenantId, RelativePath = metadata.RelativePath });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        // The durable cleanup row retries file removal after process crashes.
        return CommandResult<bool>.Success(true);
    }
}
