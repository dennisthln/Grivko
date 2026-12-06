using Microsoft.AspNetCore.Http.Features;
using Workshop.Api.Application.Ai;

namespace Workshop.Api.Api;

public static class VehicleIntakeAiEndpoints
{
    public static void MapVehicleIntakeAiEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ai/vehicle-intake").RequireAuthorization().WithTags("AI Vehicle Intake");
        api.MapPost("/transcribe", async (IFormFile? file, string? language, IGroqTranscriptionService transcription, CancellationToken ct) =>
        {
            if (file is null || file.Length == 0) return Results.BadRequest(new { code = "audio_required" });
            if (file.Length > 15 * 1024 * 1024) return Results.BadRequest(new { code = "audio_too_large" });
            var allowed = new[] { "audio/wav", "audio/x-wav", "audio/m4a", "audio/mp4", "audio/mpeg", "audio/webm", "application/octet-stream" };
            if (!allowed.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase)) return Results.BadRequest(new { code = "audio_format_not_supported" });
            try
            {
                await using var stream = file.OpenReadStream();
                var text = await transcription.TranscribeAsync(stream, file.FileName, language, ct);
                return Results.Ok(new VehicleIntakeTranscriptionResponse(true, text, language ?? "de"));
            }
            catch (AiProviderConfigurationException exception) { return Results.Problem(exception.Message, statusCode: 503, extensions: new Dictionary<string, object?> { ["code"] = "ai_not_configured" }); }
            catch (AiProviderException exception) { return Results.Problem(exception.Message, statusCode: 502, extensions: new Dictionary<string, object?> { ["code"] = "transcription_failed" }); }
        }).DisableAntiforgery();

        api.MapPost("/generate", async (VehicleIntakeGenerateRequest request, IDeepSeekService deepSeek, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Text)) return Results.BadRequest(new { code = "intake_text_required" });
            if (request.Text.Length > 30000) return Results.BadRequest(new { code = "intake_text_too_long" });
            try
            {
                return Results.Ok(await deepSeek.GenerateAsync(request.Text.Trim(), request.Language, ct));
            }
            catch (AiProviderConfigurationException exception) { return Results.Problem(exception.Message, statusCode: 503, extensions: new Dictionary<string, object?> { ["code"] = "ai_not_configured" }); }
            catch (AiProviderException exception) { return Results.Problem(exception.Message, statusCode: 502, extensions: new Dictionary<string, object?> { ["code"] = "generation_failed" }); }
        });
    }
}
