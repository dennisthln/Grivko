using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Api;

public static class InvoicePdfService
{
    public static byte[] Render(Invoice invoice)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        using var stream = new MemoryStream();
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4); page.Margin(36); page.DefaultTextStyle(x => x.FontSize(9));
            page.Header().Column(column => { column.Item().Text("WERKSTATTVERWALTUNG").FontSize(10).Bold().FontColor(Colors.Grey.Darken2); column.Item().Row(row => { row.RelativeItem().Text($"RECHNUNG {invoice.InvoiceNumber}").FontSize(21).Bold(); row.ConstantItem(120).AlignRight().Text(invoice.Status == InvoiceStatus.Finalized ? "FINALISIERT" : "ENTWURF").Bold().FontColor(Colors.Teal.Darken2); }); column.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Teal.Medium); });
            page.Content().PaddingTop(20).Column(column =>
            {
                column.Spacing(12);
                column.Item().Row(row => { row.RelativeItem().Element(c => Card(c, "RECHNUNGSEMPFÄNGER", CustomerName(invoice.Customer), invoice.Customer?.Email, invoice.Customer?.Phone, Address(invoice.Customer))); row.RelativeItem().Element(c => Card(c, "RECHNUNGSDATEN", $"Rechnungsdatum: {invoice.IssueDate:dd.MM.yyyy}", $"Fällig am: {invoice.DueDate:dd.MM.yyyy}", invoice.WorkOrder is null ? null : $"Auftrag: {invoice.WorkOrder.OrderNumber}")); });
                column.Item().Text("LEISTUNGEN").Bold().FontColor(Colors.Grey.Darken2);
                foreach (var item in invoice.Items) column.Item().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(7).Row(row => { row.RelativeItem().Column(c => { c.Item().Text(item.Description).Bold(); c.Item().Text($"{item.Quantity:0.###} {item.Unit} · {item.UnitPriceNet:0.00} € netto · {item.TaxRate:0.##}% USt.").FontSize(8).FontColor(Colors.Grey.Darken1); }); row.ConstantItem(100).AlignRight().Text($"{item.NetTotal:0.00} €"); });
                column.Item().AlignRight().Column(c => { c.Item().Text($"Netto: {invoice.NetTotal:0.00} €"); c.Item().Text($"Umsatzsteuer: {invoice.TaxTotal:0.00} €"); c.Item().PaddingTop(4).Text($"Gesamtbetrag: {invoice.GrossTotal:0.00} €").Bold().FontSize(12); if (invoice.PaidTotal > 0) c.Item().Text($"Bezahlt: {invoice.PaidTotal:0.00} €"); });
                if (!string.IsNullOrWhiteSpace(invoice.Notes)) column.Item().Element(c => Card(c, "HINWEIS", invoice.Notes));
                column.Item().PaddingTop(22).Text("Vielen Dank für Ihren Auftrag.").FontColor(Colors.Grey.Darken1);
            });
            page.Footer().AlignCenter().Text(text => { text.Span($"Erstellt am {DateTimeOffset.Now:dd.MM.yyyy HH:mm} · {invoice.InvoiceNumber} · Seite ").FontSize(8).FontColor(Colors.Grey.Medium); text.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium); });
        })).GeneratePdf(stream);
        return stream.ToArray();
    }

    private static void Card(IContainer container, string heading, params string?[] lines) => container.Background(Colors.Grey.Lighten4).Padding(10).Column(c => { c.Item().Text(heading).FontSize(8).Bold().FontColor(Colors.Teal.Darken2); foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x))) c.Item().Text(line!); });
    private static string CustomerName(Customer? customer) => customer is null ? "—" : customer.CompanyName ?? $"{customer.FirstName} {customer.LastName}";
    private static string Address(Customer? customer) => customer is null ? "" : string.Join(", ", new[] { customer.Street, $"{customer.PostalCode} {customer.City}" }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim(' ', ',');
}
