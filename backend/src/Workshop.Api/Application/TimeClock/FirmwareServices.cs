using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Workshop.Api.Application.TimeClock;

public sealed class FirmwareVersion : IComparable<FirmwareVersion>
{
    private static readonly Regex Pattern = new("^v?(?<major>0|[1-9]\\d*)\\.(?<minor>0|[1-9]\\d*)\\.(?<patch>0|[1-9]\\d*)(?:-(?<pre>[0-9A-Za-z.-]+))?(?:\\+[0-9A-Za-z.-]+)?$", RegexOptions.Compiled);
    private readonly IReadOnlyList<string> preRelease;
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public bool IsStable => preRelease.Count == 0;

    private FirmwareVersion(int major, int minor, int patch, IReadOnlyList<string> preRelease)
    { Major = major; Minor = minor; Patch = patch; this.preRelease = preRelease; }

    public static bool TryParse(string? value, out FirmwareVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var match = Pattern.Match(value.Trim());
        if (!match.Success || !int.TryParse(match.Groups["major"].Value, out var major) || !int.TryParse(match.Groups["minor"].Value, out var minor) || !int.TryParse(match.Groups["patch"].Value, out var patch)) return false;
        version = new FirmwareVersion(major, minor, patch, match.Groups["pre"].Success ? match.Groups["pre"].Value.Split('.').ToList() : []);
        return true;
    }

    public int CompareTo(FirmwareVersion? other)
    {
        if (other is null) return 1;
        var result = Major.CompareTo(other.Major); if (result != 0) return result;
        result = Minor.CompareTo(other.Minor); if (result != 0) return result;
        result = Patch.CompareTo(other.Patch); if (result != 0) return result;
        if (IsStable && other.IsStable) return 0;
        if (IsStable) return 1;
        if (other.IsStable) return -1;
        for (var index = 0; index < Math.Min(preRelease.Count, other.preRelease.Count); index++)
        {
            var left = preRelease[index]; var right = other.preRelease[index];
            var leftNumber = int.TryParse(left, out var leftValue); var rightNumber = int.TryParse(right, out var rightValue);
            if (leftNumber && rightNumber) { result = leftValue.CompareTo(rightValue); }
            else if (leftNumber != rightNumber) { result = leftNumber ? -1 : 1; }
            else { result = string.CompareOrdinal(left, right); }
            if (result != 0) return result;
        }
        return preRelease.Count.CompareTo(other.preRelease.Count);
    }

    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (IsStable ? "" : $"-{string.Join('.', preRelease)}");
}

public sealed record FirmwareFileResult(string RelativePath, long FileSize, string Sha256);

public sealed class FirmwareStorageService(IConfiguration configuration, IWebHostEnvironment environment)
{
    private const long DefaultMaxBytes = 8 * 1024 * 1024;
    private readonly string rootPath = ResolveRoot(configuration, environment);

    public long MaxBytes => long.TryParse(configuration["Firmware:MaxBytes"], out var value) && value > 0 ? value : DefaultMaxBytes;
    public string RootPath => rootPath;

    public async Task<FirmwareFileResult> SaveAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length <= 0) throw new FirmwareValidationException("firmware_file_empty");
        if (file.Length > MaxBytes) throw new FirmwareValidationException("firmware_file_too_large");
        if (!string.Equals(Path.GetExtension(file.FileName), ".bin", StringComparison.OrdinalIgnoreCase)) throw new FirmwareValidationException("firmware_file_must_be_bin");
        Directory.CreateDirectory(rootPath);
        var temporaryPath = Path.Combine(rootPath, $".{Guid.NewGuid():N}.upload");
        var finalName = $"{Guid.NewGuid():N}.bin";
        var finalPath = Path.Combine(rootPath, finalName);
        try
        {
            await using (var target = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await file.CopyToAsync(target, ct);
            }
            var info = new FileInfo(temporaryPath);
            if (info.Length <= 0 || info.Length > MaxBytes) throw new FirmwareValidationException("firmware_file_invalid_size");
            await using var stream = new FileStream(temporaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var firstByte = stream.ReadByte();
            if (firstByte != 0xE9) throw new FirmwareValidationException("firmware_file_invalid_esp32_image");
            stream.Position = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[64 * 1024]; int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0) hash.AppendData(buffer, 0, read);
            File.Move(temporaryPath, finalPath);
            return new($"{finalName}", info.Length, Convert.ToHexString(hash.GetHashAndReset()));
        }
        catch
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            if (File.Exists(finalPath)) File.Delete(finalPath);
            throw;
        }
    }

    public string ResolveFilePath(string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
        if (!fullPath.StartsWith(Path.GetFullPath(rootPath) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidOperationException("firmware_path_invalid");
        return fullPath;
    }

    public void Delete(string relativePath)
    {
        var path = ResolveFilePath(relativePath);
        if (File.Exists(path)) File.Delete(path);
    }

    private static string ResolveRoot(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["Firmware:StoragePath"];
        return string.IsNullOrWhiteSpace(configured) ? Path.Combine(environment.ContentRootPath, "storage", "firmware") : Path.GetFullPath(configured);
    }
}

public sealed class FirmwareValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
