using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Workshop.Api.Api;

public sealed record MustangInvoiceResult(bool Valid, byte[]? Bytes, string? ToolVersion, string? RulesetVersion, IReadOnlyList<string> RuleIds);

public static class MustangInvoiceTool
{
    private const int MaxInputBytes = 1024 * 1024;
    private const int MaxOutputBytes = 10 * 1024 * 1024;
    private const string ExpectedSha256 = "23e9a985858e9926bd4d820634d7cf1dad418267fe3fa22df14ce2613c106057";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<MustangInvoiceResult> GenerateAndValidateAsync(object invoiceModel, CancellationToken cancellationToken)
    {
        var toolDirectory = Path.Combine(AppContext.BaseDirectory, "tools", "invoice-einvoice");
        var library = Path.Combine(toolDirectory, "mustang-validator-2.26.0-shaded.jar");
        var adapter = Path.Combine(toolDirectory, "invoice-einvoice-tool.jar");
        if (!File.Exists(library) || !File.Exists(adapter)) return Failed();
        await using (var stream = File.OpenRead(library))
        {
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(ExpectedSha256))) return Failed();
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(invoiceModel, JsonOptions);
        if (json.Length is 0 or > MaxInputBytes) return Failed();
        var directory = Path.Combine(Path.GetTempPath(), $"invoice-cii-{Guid.NewGuid():N}");
        string? input = null; string? output = null;
        try
        {
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            input = Path.Combine(directory, "request.json"); output = Path.Combine(directory, "result.xml");
            await using (var request = new FileStream(input, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough)) await request.WriteAsync(json, cancellationToken);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(input, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            var classPath = string.Join(Path.PathSeparator, library, adapter);
            var start = new ProcessStartInfo("java") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = directory };
            start.ArgumentList.Add("-Djava.io.tmpdir=" + directory); start.ArgumentList.Add("-cp"); start.ArgumentList.Add(classPath); start.ArgumentList.Add("workshop.invoice.InvoiceTool"); start.ArgumentList.Add(input); start.ArgumentList.Add(output);
            using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            if (!process.Start()) return Failed();
            process.StandardInput.Close();
            var stderrDrain = DrainDiscardAsync(process.StandardError);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(30));
            string? line;
            try
            {
                var readLine = process.StandardOutput.ReadLineAsync(timeout.Token).AsTask();
                await process.WaitForExitAsync(timeout.Token);
                line = await readLine;
                await stderrDrain;
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                try { await process.WaitForExitAsync(CancellationToken.None); } catch { }
                try { await stderrDrain; } catch { }
                return Failed();
            }
            if (line is null || line.Length > 8192) return Failed();
            ToolEnvelope? envelope;
            try { envelope = JsonSerializer.Deserialize<ToolEnvelope>(line, JsonOptions); } catch (JsonException) { return Failed(); }
            if (envelope is null || !Regex.IsMatch(envelope.ToolVersion ?? "", "^Mustangproject 2\\.26\\.0$") || !Regex.IsMatch(envelope.RulesetVersion ?? "", "^EN16931 CII 1\\.3\\.16$") || envelope.RuleIds is null || envelope.RuleIds.Count > 500 || envelope.RuleIds.Any(x => !Regex.IsMatch(x, "^[A-Z0-9][A-Z0-9._-]{0,79}$"))) return Failed();
            if (!envelope.Valid || process.ExitCode != 0 || !File.Exists(output)) return new(false, null, envelope.ToolVersion, envelope.RulesetVersion, envelope.RuleIds);
            var info = new FileInfo(output); if (info.Length is 0 or > MaxOutputBytes) return Failed();
            var bytes = await File.ReadAllBytesAsync(output, cancellationToken);
            return bytes.Length is > 0 and <= MaxOutputBytes ? new(true, bytes, envelope.ToolVersion, envelope.RulesetVersion, envelope.RuleIds) : Failed();
        }
        catch (OperationCanceledException) { return Failed(); }
        catch { return Failed(); }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
            try { if (input is not null && File.Exists(input)) File.Delete(input); } catch { }
            try { if (output is not null && File.Exists(output)) File.Delete(output); } catch { }
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    private static async Task DrainDiscardAsync(StreamReader reader)
    {
        var buffer = new char[1024];
        while (await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None) > 0) { }
    }

    private static MustangInvoiceResult Failed() => new(false, null, null, null, Array.Empty<string>());
    private sealed record ToolEnvelope(bool Valid, string? ToolVersion, string? RulesetVersion, IReadOnlyList<string>? RuleIds, string? ErrorCode);
}
