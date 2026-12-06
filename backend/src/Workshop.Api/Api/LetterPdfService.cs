using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Api;

public static class LetterPdfService
{
    public static byte[] Render(Letter letter, LetterSettings settings)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        using var stream = new MemoryStream();
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4); page.Margin(42); page.DefaultTextStyle(x => x.FontSize(10));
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
                column.Item().AlignRight().Text($"{settings.City}, {DateTimeOffset.Now:dd.MM.yyyy}");
                column.Item().PaddingTop(12).Text(letter.Subject ?? letter.Title).FontSize(12).Bold();
                foreach (var paragraph in letter.Body.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.None)) column.Item().Text(paragraph.Trim()).LineHeight(1.35f);
                column.Item().PaddingTop(18).Text("Mit freundlichen Grüßen"); column.Item().PaddingTop(20).Text(settings.CompanyName).Bold();
            });
            page.Footer().AlignCenter().Column(c => { c.Item().LineHorizontal(.5f).LineColor(Colors.Grey.Lighten1); c.Item().PaddingTop(4).Text(string.Join(" · ", new[] { settings.CompanyName, settings.Street, $"{settings.PostalCode} {settings.City}", settings.Phone, settings.Email, settings.Website, settings.TaxNumber, settings.FooterText }.Where(x => !string.IsNullOrWhiteSpace(x)))).FontSize(7).FontColor(Colors.Grey.Medium); });
        })).GeneratePdf(stream);
        return stream.ToArray();
    }

    private static byte[]? TryLogo(string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var comma = dataUrl.IndexOf(','); if (comma < 0) return null;
        try { return Convert.FromBase64String(dataUrl[(comma + 1)..]); } catch { return null; }
    }
}
