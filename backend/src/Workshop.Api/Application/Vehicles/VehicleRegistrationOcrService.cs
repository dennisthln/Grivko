using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Workshop.Api.Application.Vehicles;

public sealed class VehicleRegistrationOcrService
{
    private readonly HttpClient _paddleOcr;
    private readonly ILogger<VehicleRegistrationOcrService> _logger;

    public VehicleRegistrationOcrService(IHttpClientFactory httpClientFactory, ILogger<VehicleRegistrationOcrService> logger)
    {
        _paddleOcr = httpClientFactory.CreateClient("PaddleOcr");
        _logger = logger;
    }

    private static readonly Regex VinPattern = new(@"\b[A-HJ-NPR-Z0-9]{17}\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VinCandidatePattern = new(@"[A-Z0-9]{15,20}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DatePattern = new(@"\b(\d{1,2})[.\-/](\d{1,2})[.\-/](\d{2,4})\b", RegexOptions.Compiled);
    private static readonly Regex PartialDatePattern = new(@"\b(\d{1,2})[.\-/](\d{1,2})\.?\b", RegexOptions.Compiled);
    private static readonly Regex PlatePattern = new(@"\b[A-HJ-NP-ZÄÖÜ]{1,3}[ -]+[A-HJ-NP-ZÄÖÜ]{1,2}[ -]?\d{1,4}[A-HJ-NP-ZÄÖÜ]?(?:-?E)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<VehicleRegistrationOcrResult> ExtractAsync(Stream image, string extension, CancellationToken cancellationToken)
    {
        await using var inputBuffer = new MemoryStream();
        await image.CopyToAsync(inputBuffer, cancellationToken);
        var imageBytes = inputBuffer.ToArray();
        var remote = await TryPaddleOcrAsync(imageBytes, extension, cancellationToken);
        if (remote is not null)
        {
            var remoteResult = Parse(remote.RawText, string.Empty);
            if (remote.Candidates is not null)
            {
                foreach (var candidate in remote.Candidates)
                {
                    if (!string.IsNullOrWhiteSpace(candidate.Value)) remoteResult.Fields[candidate.Key] = candidate.Value;
                }
                remoteResult = remoteResult with
                {
                    MissingFields = remoteResult.Fields.Where(x => string.IsNullOrWhiteSpace(x.Value?.ToString())).Select(x => x.Key).ToArray()
                };
            }
            _logger.LogInformation("Registration OCR extracted plate={Plate}, vin={Vin}, firstRegistrationDate={Date}, missing={Missing}", remoteResult.Fields["licensePlate"], remoteResult.Fields["vin"], remoteResult.Fields["firstRegistrationDate"], string.Join(',', remoteResult.MissingFields));
            return remoteResult with { ProcessedImageDataUrl = remote.ProcessedImage };
        }
        var tempDirectory = Path.Combine(Path.GetTempPath(), "workshop-ocr");
        Directory.CreateDirectory(tempDirectory);
        var inputPath = Path.Combine(tempDirectory, $"{Guid.NewGuid():N}{extension}");
        var processedPath = $"{inputPath}.jpg";
        try
        {
            await File.WriteAllBytesAsync(inputPath, imageBytes, cancellationToken);
            await PreprocessImageAsync(inputPath, processedPath, cancellationToken);
            var ocrRuns = await Task.WhenAll(
                RunTesseractAsync(processedPath, 6, cancellationToken),
                RunTesseractAsync(processedPath, 11, cancellationToken));
            var result = Parse(ocrRuns[0], ocrRuns[1]);
            _logger.LogInformation("Registration OCR fallback extracted plate={Plate}, vin={Vin}, firstRegistrationDate={Date}, missing={Missing}", result.Fields["licensePlate"], result.Fields["vin"], result.Fields["firstRegistrationDate"], string.Join(',', result.MissingFields));
            var processedImage = Convert.ToBase64String(await File.ReadAllBytesAsync(processedPath, cancellationToken));
            return result with { ProcessedImageDataUrl = $"data:image/jpeg;base64,{processedImage}" };
        }
        finally
        {
            try { File.Delete(inputPath); } catch { /* best effort cleanup */ }
            try { File.Delete(processedPath); } catch { /* best effort cleanup */ }
        }
    }

    private async Task<PaddleOcrResponse?> TryPaddleOcrAsync(byte[] imageBytes, string extension, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            using var imageContent = new ByteArrayContent(imageBytes);
            imageContent.Headers.ContentType = new MediaTypeHeaderValue(extension == ".png" ? "image/png" : "image/jpeg");
            content.Add(imageContent, "file", $"registration{extension}");
            using var response = await _paddleOcr.PostAsync("/ocr", content, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await JsonSerializer.DeserializeAsync<PaddleOcrResponse>(await response.Content.ReadAsStreamAsync(cancellationToken), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task PreprocessImageAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "convert",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-resize");
        startInfo.ArgumentList.Add("1400x1400>");
        startInfo.ArgumentList.Add("-quality");
        startInfo.ArgumentList.Add("88");
        startInfo.ArgumentList.Add("-strip");
        startInfo.ArgumentList.Add(outputPath);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Bildvorverarbeitung konnte nicht gestartet werden.");
        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0) throw new InvalidOperationException($"Bildvorverarbeitung fehlgeschlagen: {error.Trim()}");
    }

    private static async Task<string> RunTesseractAsync(string inputPath, int pageSegmentationMode, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "tesseract",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("stdout");
        startInfo.ArgumentList.Add("-l");
        startInfo.ArgumentList.Add("deu+eng");
        startInfo.ArgumentList.Add("--psm");
        startInfo.ArgumentList.Add(pageSegmentationMode.ToString());
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("OCR konnte nicht gestartet werden.");
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0) throw new InvalidOperationException($"OCR fehlgeschlagen: {error.Trim()}");
        return output;
    }

    private static VehicleRegistrationOcrResult Parse(string text, string alternateText)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var plate = PhraseMatch(lines, "amtliches kennzeichen", PlatePattern)
            ?? LabeledMatch(lines, "A", PlatePattern)
            ?? PlatePattern.Match(text).Value;
        var date = Labeled(lines, "B") ?? FindRegistrationDate(lines, text);
        var normalizedDate = NormalizeDate(date);
        if (normalizedDate is not null)
        {
            var month = normalizedDate.Substring(5, 2);
            var alternateDay = LabeledPartialDate(
                    alternateText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), "B")
                ?.Groups[1].Value;
            if (alternateDay is not null && int.TryParse(alternateDay, out var day))
                normalizedDate = $"{normalizedDate[..8]}{day:D2}";
        }
        var manufacturer = Labeled(lines, "D.1");
        var variant = Labeled(lines, "D.2");
        var model = Labeled(lines, "D.3");
        var vin = ExtractVin(Labeled(lines, "E") ?? string.Empty)
            ?? ExtractVin(text);
        var fields = new Dictionary<string, object?>
        {
            ["licensePlate"] = CleanPlate(plate),
            ["firstRegistrationDate"] = normalizedDate,
            ["manufacturer"] = Clean(manufacturer),
            ["variant"] = Clean(variant),
            ["model"] = Clean(model),
            ["vin"] = vin
        };
        var missing = fields.Where(x => string.IsNullOrWhiteSpace(x.Value?.ToString())).Select(x => x.Key).ToArray();
        return new VehicleRegistrationOcrResult(fields, text, missing);
    }

    private static string? Labeled(string[] lines, string label)
    {
        var escaped = Regex.Escape(label).Replace("\\.", "[ .]?", StringComparison.Ordinal);
        var pattern = new Regex($@"^\s*{escaped}(?=\s|[:.)-]|$)\s*[:.)-]?\s*(.*)$", RegexOptions.IgnoreCase);
        for (var i = 0; i < lines.Length; i++)
        {
            var match = pattern.Match(lines[i]);
            if (!match.Success) continue;
            var value = match.Groups[1].Value.Trim();
            if (!string.IsNullOrWhiteSpace(value)) return value;
            if (i + 1 < lines.Length) return lines[i + 1];
        }
        return null;
    }

    private static string? LabeledMatch(string[] lines, string label, Regex valuePattern)
    {
        var escaped = Regex.Escape(label).Replace("\\.", "[ .]?", StringComparison.Ordinal);
        var labelPattern = new Regex($@"^\s*{escaped}(?=\s|[:.)-]|$)", RegexOptions.IgnoreCase);
        for (var i = 0; i < lines.Length; i++)
        {
            if (!labelPattern.IsMatch(lines[i])) continue;
            for (var offset = 0; offset <= 5 && i + offset < lines.Length; offset++)
            {
                var value = valuePattern.Match(lines[i + offset]).Value;
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
        }
        return null;
    }

    private static string? PhraseMatch(string[] lines, string phrase, Regex valuePattern)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains(phrase, StringComparison.OrdinalIgnoreCase)) continue;
            for (var offset = 0; offset <= 6 && i + offset < lines.Length; offset++)
            {
                var value = valuePattern.Match(lines[i + offset]).Value;
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
        }
        return null;
    }

    private static Match? LabeledPartialDate(string[] lines, string label)
    {
        var escaped = Regex.Escape(label);
        var labelPattern = new Regex($@"^\s*{escaped}(?=\s|[:.)-]|$)", RegexOptions.IgnoreCase);
        for (var i = 0; i < lines.Length; i++)
        {
            if (!labelPattern.IsMatch(lines[i])) continue;
            for (var offset = 0; offset <= 5 && i + offset < lines.Length; offset++)
            {
                var match = PartialDatePattern.Match(lines[i + offset]);
                if (match.Success) return match;
            }
        }
        return null;
    }

    private static string? Match(Regex pattern, string text) => pattern.Match(text).Value is { Length: > 0 } value ? value : null;

    private static string? FindRegistrationDate(string[] lines, string text)
    {
        // PaddleOCR returns the recognized text in reading order, but field labels
        // can be separated from their value on rotated registration certificates.
        // Prefer a date on the same line as the B-field, then use the document's
        // chronological date pattern: production date first, first registration
        // date next, inspection/document dates later.
        var fieldB = lines.FirstOrDefault(line => line.Contains(" B ", StringComparison.OrdinalIgnoreCase));
        var labeled = fieldB is null ? null : DatePattern.Match(fieldB).Value;
        if (!string.IsNullOrWhiteSpace(labeled)) return labeled;

        var dates = DatePattern.Matches(text)
            .Select(match => match.Value)
            .Select(value => (value, normalized: NormalizeDate(value)))
            .Where(item => item.normalized is not null)
            .DistinctBy(item => item.normalized)
            .OrderBy(item => item.normalized)
            .ToArray();
        if (dates.Length >= 2) return dates[1].value;
        return dates.FirstOrDefault().value;
    }

    private static string? ExtractVin(string text)
    {
        foreach (Match match in VinCandidatePattern.Matches(text.ToUpperInvariant()))
        {
            var compact = NormalizeVinCandidate(match.Value);
            if (IsVinCandidate(compact)) return compact;
        }
        var allCharacters = Regex.Replace(text.ToUpperInvariant(), "[^A-Z0-9]", string.Empty)
            .Replace('O', '0')
            .Replace('Q', '0')
            .Replace('I', '1');
        for (var index = 0; index <= allCharacters.Length - 17; index++)
        {
            var candidate = allCharacters.Substring(index, 17);
            if (IsVinCandidate(candidate)) return candidate;
        }
        return null;
    }

    private static string NormalizeVinCandidate(string value) => Regex.Replace(value.ToUpperInvariant(), "[^A-Z0-9]", string.Empty)
        .Replace('O', '0').Replace('Q', '0').Replace('I', '1');

    private static bool IsVinCandidate(string value) => value.Length == 17 && VinPattern.IsMatch(value);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : Regex.Replace(value.Trim(), @"\s{2,}", " ");
    private static string? CleanPlate(string? value) => Clean(value)?.Replace(" ", "").Replace("-", "-").ToUpperInvariant();

    private static string? NormalizeDate(string? value)
    {
        var match = value is null ? null : DatePattern.Match(value);
        if (match is not { Success: true }) return null;
        var year = match.Groups[3].Value;
        if (year.Length == 2) year = $"20{year}";
        return $"{year}-{int.Parse(match.Groups[2].Value):D2}-{int.Parse(match.Groups[1].Value):D2}";
    }
}

public sealed record VehicleRegistrationOcrResult(Dictionary<string, object?> Fields, string RawText, string[] MissingFields, string? ProcessedImageDataUrl = null);
public sealed record PaddleOcrResponse(string RawText, string ProcessedImage, Dictionary<string, string?>? Candidates = null);
