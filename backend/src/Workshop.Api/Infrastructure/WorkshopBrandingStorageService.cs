using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Data;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Infrastructure;

public sealed record WorkshopLogoAsset(
    Guid TenantId,
    string RelativePath,
    string ContentType,
    long SizeBytes,
    string Sha256,
    int Width,
    int Height,
    byte[] Bytes);

public sealed class WorkshopLogoValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class WorkshopLogoStorageException(string code, Exception? innerException = null) : Exception(code, innerException)
{
    public string Code { get; } = code;
}

public static class WorkshopLogoValidation
{
    public const int MaximumBytes = 512 * 1024;
    private const int MaximumDimension = 4096;
    private const long MaximumPixels = 8_388_608;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static bool TryValidate(byte[]? bytes, string? contentType, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes is null || bytes.Length is 0 or > MaximumBytes) return false;

        var type = contentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
        var hasDimensions = type switch
        {
            "image/png" => TryPngDimensions(bytes, out width, out height),
            "image/jpeg" => TryJpegDimensions(bytes, out width, out height),
            _ => false
        };
        if (!hasDimensions || width is < 1 or > MaximumDimension || height is < 1 or > MaximumDimension || (long)width * height > MaximumPixels)
            return false;

        try
        {
            QuestPDF.Settings.License = LicenseType.Community;
            using var decoded = new MemoryStream();
            Document.Create(document => document.Page(page =>
                page.Content().Width(24).Height(24).Image(bytes).FitArea())).GeneratePdf(decoded);
            return decoded.Length > 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static bool TryPngDimensions(byte[] bytes, out int width, out int height)
    {
        width = height = 0;
        if (bytes.Length < 33 || !bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature)
            || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return false;
        var pngWidth = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var pngHeight = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        if (pngWidth > int.MaxValue || pngHeight > int.MaxValue) return false;
        width = (int)pngWidth;
        height = (int)pngHeight;
        return true;
    }

    private static bool TryJpegDimensions(byte[] bytes, out int width, out int height)
    {
        width = height = 0;
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8) return false;
        var index = 2;
        while (index < bytes.Length)
        {
            while (index < bytes.Length && bytes[index] != 0xff) index++;
            while (index < bytes.Length && bytes[index] == 0xff) index++;
            if (index >= bytes.Length) return false;
            var marker = bytes[index++];
            if (marker is 0xd8 or 0xd9 or 0x01 || marker is >= 0xd0 and <= 0xd7) continue;
            if (marker == 0xda || index + 2 > bytes.Length) return false;
            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index, 2));
            if (segmentLength < 2 || index + segmentLength > bytes.Length) return false;
            if (IsStartOfFrame(marker))
            {
                if (segmentLength < 7) return false;
                height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index + 3, 2));
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index + 5, 2));
                return true;
            }
            index += segmentLength;
        }
        return false;
    }

    private static bool IsStartOfFrame(byte marker) => marker is
        0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf;
}

public sealed class WorkshopBrandingStorageService(
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<WorkshopBrandingStorageService> logger)
{
    private static readonly Regex RelativePathPattern = new("^[0-9a-f]{32}/[0-9a-f]{32}\\.(png|jpg)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly string rootPath = ResolveRoot(configuration, environment);
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> tenantLocks = new();

    // Serializes logo lifecycle operations within one API process. Database
    // transactions at Serializable isolation provide the cross-replica guard.
    public async ValueTask<IAsyncDisposable> AcquireTenantLockAsync(Guid tenantId, CancellationToken ct)
    {
        var semaphore = tenantLocks.GetOrAdd(tenantId, static _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(ct);
        return new TenantLock(semaphore);
    }

    public async Task<WorkshopLogoAsset> SaveAsync(Guid tenantId, ReadOnlyMemory<byte> uploadBytes, string contentType, CancellationToken ct)
    {
        var normalizedType = contentType.Trim().ToLowerInvariant();
        if (normalizedType is not ("image/png" or "image/jpeg") || uploadBytes.Length is 0 or > WorkshopLogoValidation.MaximumBytes)
            throw new WorkshopLogoValidationException("invalid_workshop_logo");

        var tenantDirectory = Path.Combine(rootPath, tenantId.ToString("N"));
        var relativePath = $"{tenantId:N}/{Guid.NewGuid():N}.{(normalizedType == "image/png" ? "png" : "jpg")}";
        var finalPath = ResolveFilePath(tenantId, relativePath);
        var temporaryPath = Path.Combine(tenantDirectory, $".{Guid.NewGuid():N}.upload");
        var moved = false;
        try
        {
            EnsureNoLinkedAncestors(rootPath);
            Directory.CreateDirectory(rootPath);
            EnsureNoLinkedAncestors(rootPath);
            EnsurePrivateDirectory(rootPath);
            Directory.CreateDirectory(tenantDirectory);
            EnsureNoLinkedAncestors(tenantDirectory);
            EnsurePrivateDirectory(tenantDirectory);

            await using (var target = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                RestrictFilePermissions(temporaryPath);
                await target.WriteAsync(uploadBytes, ct);
                await target.FlushAsync(ct);
                target.Flush(flushToDisk: true);
            }

            var info = new FileInfo(temporaryPath);
            if (info.Length is 0 or > WorkshopLogoValidation.MaximumBytes)
                throw new WorkshopLogoValidationException("invalid_workshop_logo");
            var actualBytes = await File.ReadAllBytesAsync(temporaryPath, ct);
            if (!WorkshopLogoValidation.TryValidate(actualBytes, normalizedType, out var width, out var height))
                throw new WorkshopLogoValidationException("invalid_workshop_logo");

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(actualBytes));
            // The UUID filename is immutable and unique. Replacements never
            // overwrite an asset that a concurrent request may still reference.
            File.Move(temporaryPath, finalPath);
            moved = true;
            return new WorkshopLogoAsset(tenantId, relativePath, normalizedType, actualBytes.LongLength, sha256, width, height, actualBytes);
        }
        catch (WorkshopLogoValidationException)
        {
            TryDeletePath(temporaryPath);
            if (moved) TryDeletePath(finalPath);
            throw;
        }
        catch (OperationCanceledException)
        {
            TryDeletePath(temporaryPath);
            if (moved) TryDeletePath(finalPath);
            throw;
        }
        catch (Exception exception)
        {
            TryDeletePath(temporaryPath);
            if (moved) TryDeletePath(finalPath);
            logger.LogError(exception, "Unable to store workshop logo for tenant {TenantId}", tenantId);
            throw new WorkshopLogoStorageException("workshop_logo_storage_unavailable", exception);
        }
    }

    public async Task<WorkshopLogoAsset> ReadAsync(WorkshopBranding metadata, CancellationToken ct)
    {
        var path = ResolveFilePath(metadata.TenantId, metadata.RelativePath);
        EnsureNoLinkedAncestors(Path.GetDirectoryName(path)!);
        EnsurePrivateDirectory(Path.GetDirectoryName(path)!);
        EnsureNotSymbolicLink(path);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != metadata.SizeBytes || info.Length is 0 or > WorkshopLogoValidation.MaximumBytes)
                throw new WorkshopLogoStorageException("workshop_logo_integrity_failure");
            var bytes = await File.ReadAllBytesAsync(path, ct);
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(hash, metadata.Sha256, StringComparison.Ordinal)
                || !WorkshopLogoValidation.TryValidate(bytes, metadata.ContentType, out var width, out var height)
                || width != metadata.Width || height != metadata.Height)
                throw new WorkshopLogoStorageException("workshop_logo_integrity_failure");
            return new WorkshopLogoAsset(metadata.TenantId, metadata.RelativePath, metadata.ContentType, metadata.SizeBytes, metadata.Sha256, width, height, bytes);
        }
        catch (WorkshopLogoStorageException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to read workshop logo for tenant {TenantId}", metadata.TenantId);
            throw new WorkshopLogoStorageException("workshop_logo_storage_unavailable", exception);
        }
    }

    public bool TryDelete(WorkshopBranding metadata)
        => TryDelete(metadata.TenantId, metadata.RelativePath);

    public bool TryDelete(Guid tenantId, string relativePath)
    {
        try
        {
            var path = ResolveFilePath(tenantId, relativePath);
            EnsureNoLinkedAncestors(Path.GetDirectoryName(path)!);
            EnsurePrivateDirectory(Path.GetDirectoryName(path)!);
            EnsureNotSymbolicLink(path);
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to remove unreferenced workshop logo for tenant {TenantId}", tenantId);
            return false;
        }
    }

    public bool TryDelete(WorkshopLogoAsset asset) =>
        TryDelete(new WorkshopBranding { TenantId = asset.TenantId, RelativePath = asset.RelativePath, ContentType = asset.ContentType, SizeBytes = asset.SizeBytes, Sha256 = asset.Sha256, Width = asset.Width, Height = asset.Height });

    private string ResolveFilePath(Guid tenantId, string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || relativePath.Contains('\\') || !RelativePathPattern.IsMatch(relativePath)
            || !relativePath.StartsWith($"{tenantId:N}/", StringComparison.Ordinal))
            throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
        var root = Path.GetFullPath(rootPath);
        var path = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootPrefix, StringComparison.Ordinal)) throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
        return path;
    }

    private static string ResolveRoot(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["WorkshopBranding:StoragePath"];
        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "storage", "workshop-branding")
            : configured);
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        var webRootPrefix = Path.EndsInDirectorySeparator(webRoot) ? webRoot : webRoot + Path.DirectorySeparatorChar;
        if (root.Equals(webRoot, StringComparison.Ordinal) || root.StartsWith(webRootPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Workshop branding storage must be outside the web root.");
        if (root == Path.GetPathRoot(root))
            throw new InvalidOperationException("Workshop branding storage cannot be a filesystem root.");
        return root;
    }

    private static void EnsureNotSymbolicLink(string path)
    {
        if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget is not null)
            throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
        if (File.Exists(path) && new FileInfo(path).LinkTarget is not null)
            throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
    }

    private static void EnsureNoLinkedAncestors(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var current = new DirectoryInfo(fullPath);
        while (current is not null)
        {
            if (current.Exists && current.LinkTarget is not null)
                throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
            current = current.Parent;
        }
    }

    private static void EnsurePrivateDirectory(string path)
    {
        RestrictDirectoryPermissions(path);
        if (OperatingSystem.IsWindows()) return;

        // All ancestors are checked as well: a writable parent could permit
        // replacing the private directory itself with a symlink.
        var current = new DirectoryInfo(Path.GetFullPath(path));
        while (current is not null)
        {
            if (current.Exists)
            {
                var mode = File.GetUnixFileMode(current.FullName);
                if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                    throw new WorkshopLogoStorageException("workshop_logo_path_invalid");
            }
            current = current.Parent;
        }
    }

    private static void RestrictDirectoryPermissions(string path)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void RestrictFilePermissions(string path)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private void TryDeletePath(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) { logger.LogError(exception, "Unable to clean up temporary workshop logo file"); }
    }

    private sealed class TenantLock(SemaphoreSlim semaphore) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            semaphore.Release();
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class WorkshopBrandingCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<WorkshopBrandingCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<WorkshopDbContext>();
                var storage = scope.ServiceProvider.GetRequiredService<WorkshopBrandingStorageService>();
                var candidates = await db.WorkshopBrandingCleanups.AsNoTracking()
                    .OrderBy(x => x.CreatedAt).Take(32).Select(x => x.Id).ToListAsync(stoppingToken);

                foreach (var id in candidates)
                {
                    await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, stoppingToken);
                    var candidate = await db.WorkshopBrandingCleanups.SingleOrDefaultAsync(x => x.Id == id, stoppingToken);
                    if (candidate is null) continue;

                    // A cleanup item is a durable post-commit intent. Recheck the
                    // authoritative row before unlinking, then acknowledge only
                    // after the unlink succeeds; retries are idempotent.
                    var referenced = await db.WorkshopBrandings.AnyAsync(
                        x => x.TenantId == candidate.TenantId && x.RelativePath == candidate.RelativePath,
                        stoppingToken);
                    if (referenced || !storage.TryDelete(candidate.TenantId, candidate.RelativePath))
                    {
                        if (referenced)
                        {
                            db.WorkshopBrandingCleanups.Remove(candidate);
                            await db.SaveChangesAsync(stoppingToken);
                            await transaction.CommitAsync(stoppingToken);
                        }
                        continue;
                    }

                    db.WorkshopBrandingCleanups.Remove(candidate);
                    await db.SaveChangesAsync(stoppingToken);
                    await transaction.CommitAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Workshop logo cleanup batch failed; pending items will be retried");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
