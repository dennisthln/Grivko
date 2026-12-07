using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Api;

public static class LetterPdfService
{
    public static byte[] Render(Letter letter, LetterSettings settings, DateTimeOffset documentDate, string layout = "CLASSIC", string template = "GENERAL_MESSAGE", RichTextDocumentDto? body = null, IReadOnlyDictionary<string,string?>? values = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        using var stream = new MemoryStream();
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4); page.Margin(layout == "COMPACT" ? 28 : layout == "SERVICE_REPORT" ? 50 : 42); page.DefaultTextStyle(x => x.FontSize(layout == "COMPACT" ? 9 : layout == "SERVICE_REPORT" ? 11 : 10));
            page.Header().Column(column =>
            {
                column.Item().Row(row =>
                {
                    if (TryLogo(settings.LogoDataUrl) is byte[] logo) row.ConstantItem(74).Height(42).Image(logo).FitArea();
                    row.RelativeItem().AlignRight().Column(c => { c.Item().Text(settings.CompanyName).FontSize(13).Bold().FontColor(Colors.Teal.Darken2); if (!string.IsNullOrWhiteSpace(settings.SenderLine)) c.Item().Text(settings.SenderLine!).FontSize(8).FontColor(Colors.Grey.Darken1); });
                });
                column.Item().PaddingTop(8).LineHorizontal(1).LineColor(Colors.Teal.Medium);
            });
            page.Content().PaddingTop(28).Column(column =>
            {
                column.Spacing(14);
                column.Item().Text(settings.SenderLine ?? string.Join(" · ", new[] { settings.CompanyName, settings.Street, $"{settings.PostalCode} {settings.City}" }.Where(x => !string.IsNullOrWhiteSpace(x)))).FontSize(7).FontColor(Colors.Grey.Medium);
                column.Item().PaddingTop(8).Column(c => { foreach (var line in new[] { letter.RecipientName, letter.RecipientCompany, letter.RecipientStreet, $"{letter.RecipientPostalCode} {letter.RecipientCity}" }.Where(x => !string.IsNullOrWhiteSpace(x))) c.Item().Text(line!); });
                column.Item().AlignRight().Text($"{settings.City}, {documentDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}");
                column.Item().PaddingTop(12).Text(letter.Subject ?? letter.Title).FontSize(layout == "SERVICE_REPORT" ? 14 : 12).Bold();
                if (layout == "SERVICE_REPORT") column.Item().Background(Colors.Teal.Lighten5).Padding(8).Text("Servicebericht").FontSize(12).Bold().FontColor(Colors.Teal.Darken2);
                if (template == "QUESTION_APPROVAL") column.Item().Text("Bitte um Freigabe").FontSize(9).Italic();
                if (template == "APPOINTMENT_HANDOVER") column.Item().Text("Terminübergabe").FontSize(9).Italic();
                if (template == "STATUS_PICKUP") column.Item().Text("Fertigstellung und Abholung").FontSize(9).Italic();
                if (body is null)
                {
                    foreach (var paragraph in letter.Body.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.None)) column.Item().Text(paragraph.Trim()).LineHeight(1.35f);
                }
                else
                {
                    foreach (var block in body.Blocks)
                    {
                        if (block is ParagraphBlockDto p)
                        {
                            var paragraph = p.Alignment == TextAlignmentValue.CENTER ? column.Item().AlignCenter() : p.Alignment == TextAlignmentValue.RIGHT ? column.Item().AlignRight() : column.Item();
                            paragraph.Text(text => RenderRuns(text, p.Runs, values));
                        }
                        else if (block is ListBlockDto list)
                        {
                            for (var index = 0; index < list.Items.Length; index++)
                            {
                                var marker = list.Ordered ? (index + 1).ToString(CultureInfo.InvariantCulture) + "." : "•";
                                column.Item().Row(row =>
                                {
                                    row.ConstantItem(20).Text(marker);
                                    row.RelativeItem().Text(text => RenderRuns(text, list.Items[index], values));
                                });
                            }
                        }
                    }
                }
                column.Item().PaddingTop(18).Text("Mit freundlichen Grüßen"); column.Item().PaddingTop(20).Text(settings.CompanyName).Bold();
            });
            page.Footer().AlignCenter().Column(c => { c.Item().LineHorizontal(.5f).LineColor(Colors.Grey.Lighten1); c.Item().PaddingTop(4).Text(string.Join(" · ", new[] { settings.CompanyName, settings.Street, $"{settings.PostalCode} {settings.City}", settings.Phone, settings.Email, settings.Website, settings.TaxNumber, settings.FooterText }.Where(x => !string.IsNullOrWhiteSpace(x)))).FontSize(7).FontColor(Colors.Grey.Medium); });
        })).WithMetadata(new DocumentMetadata
        {
            Title = letter.Title,
            Author = settings.CompanyName,
            Creator = "Grivko Letter Generator",
            Producer = "QuestPDF",
            Language = "de-DE",
            CreationDate = documentDate.UtcDateTime,
            ModifiedDate = documentDate.UtcDateTime
        }).GeneratePdf(stream);
        return stream.ToArray();
    }

    // Kept for the unrelated legacy document browser. Letter generator endpoints never call this overload.
    public static byte[] Render(Letter letter, LetterSettings settings) => Render(letter, settings, letter.FinalizedAt ?? letter.CreatedAt, letter.Layout ?? "CLASSIC", letter.Template ?? "GENERAL_MESSAGE");

    private static byte[]? TryLogo(string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var comma = dataUrl.IndexOf(','); if (comma < 0) return null;
        try { return Convert.FromBase64String(dataUrl[(comma + 1)..]); } catch { return null; }
    }

    private static string Resolve(string text, IReadOnlyDictionary<string,string?>? values) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\{\{[^{}]+\}\}", match => values is not null && values.TryGetValue(match.Value, out var value) ? value ?? "" : match.Value);

    private static void RenderRuns(QuestPDF.Fluent.TextDescriptor text, IEnumerable<RichTextRunDto> runs, IReadOnlyDictionary<string,string?>? values)
    {
        foreach (var run in runs)
        {
            var span = text.Span(Resolve(run.Text, values));
            if (run.Marks.Contains(TextMarkValue.BOLD)) span.Bold();
            if (run.Marks.Contains(TextMarkValue.ITALIC)) span.Italic();
            if (run.Marks.Contains(TextMarkValue.UNDERLINE)) span.Underline();
        }
    }
}
