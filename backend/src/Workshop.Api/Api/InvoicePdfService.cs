using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Text.Json;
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
            var issuer=SnapshotIssuer(invoice);
            page.Header().Column(column => { column.Item().Text(issuer?[0]??"WERKSTATTVERWALTUNG").FontSize(10).Bold().FontColor(Colors.Grey.Darken2); if(issuer is not null) foreach(var line in issuer.Skip(1).Take(3).Where(x=>!string.IsNullOrWhiteSpace(x))) column.Item().Text(line!).FontSize(7).FontColor(Colors.Grey.Darken1); column.Item().Row(row => { row.RelativeItem().Text($"RECHNUNG {invoice.InvoiceNumber}").FontSize(21).Bold(); row.ConstantItem(120).AlignRight().Text(invoice.Status == InvoiceStatus.Finalized ? "FINALISIERT" : "ENTWURF").Bold().FontColor(Colors.Teal.Darken2); }); column.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Teal.Medium); });
            page.Content().PaddingTop(20).Column(column =>
            {
                column.Spacing(12);
                var recipient = SnapshotRecipient(invoice) ?? new[] { CustomerName(invoice.Customer), invoice.Customer?.Email, invoice.Customer?.Phone, Address(invoice.Customer) };
                column.Item().Row(row => { row.RelativeItem().Element(c => Card(c, "RECHNUNGSEMPFÄNGER", recipient)); row.RelativeItem().Element(c => Card(c, "RECHNUNGSDATEN", $"Rechnungsdatum: {invoice.IssueDate:dd.MM.yyyy}", $"Fällig am: {invoice.DueDate:dd.MM.yyyy}", invoice.WorkOrder is null ? null : $"Auftrag: {invoice.WorkOrder.OrderNumber}")); });
                column.Item().Text("LEISTUNGEN").Bold().FontColor(Colors.Grey.Darken2);
                foreach (var item in invoice.Items) column.Item().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(7).Row(row => { row.RelativeItem().Column(c => { c.Item().Text(item.Description).Bold(); c.Item().Text($"{item.Quantity:0.###} {item.Unit} · {item.UnitPriceNet:0.00} € netto · {item.TaxRate:0.##}% USt.").FontSize(8).FontColor(Colors.Grey.Darken1); }); row.ConstantItem(100).AlignRight().Text($"{item.NetTotal:0.00} €"); });
                column.Item().AlignRight().Column(c => { c.Item().Text($"Netto: {invoice.NetTotal:0.00} €"); c.Item().Text($"Umsatzsteuer: {invoice.TaxTotal:0.00} €"); c.Item().PaddingTop(4).Text($"Gesamtbetrag: {invoice.GrossTotal:0.00} €").Bold().FontSize(12); if (invoice.PaidTotal > 0) c.Item().Text($"Bezahlt: {invoice.PaidTotal:0.00} €"); });
                if (!string.IsNullOrWhiteSpace(invoice.Notes)) column.Item().Element(c => Card(c, "HINWEIS", invoice.Notes));
                column.Item().PaddingTop(22).Text(invoice.WorkOrderId is null ? "Vielen Dank für Ihr Vertrauen." : "Vielen Dank für Ihren Auftrag.").FontColor(Colors.Grey.Darken1);
            });
            page.Footer().AlignCenter().Column(footer => { if(issuer is not null && !string.IsNullOrWhiteSpace(issuer[4])) footer.Item().Text(issuer[4]!).FontSize(7).FontColor(Colors.Grey.Medium); footer.Item().Text(text => { text.Span($"Erstellt am {DateTimeOffset.Now:dd.MM.yyyy HH:mm} · {invoice.InvoiceNumber} · Seite ").FontSize(8).FontColor(Colors.Grey.Medium); text.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium); }); });
        })).GeneratePdf(stream);
        return stream.ToArray();
    }

    private static void Card(IContainer container, string heading, params string?[] lines) => container.Background(Colors.Grey.Lighten4).Padding(10).Column(c => { c.Item().Text(heading).FontSize(8).Bold().FontColor(Colors.Teal.Darken2); foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x))) c.Item().Text(line!); });
    private static string CustomerName(Customer? customer) => customer is null ? "—" : customer.CompanyName ?? $"{customer.FirstName} {customer.LastName}";
    private static string Address(Customer? customer) => customer is null ? "" : string.Join(", ", new[] { customer.Street, $"{customer.PostalCode} {customer.City}" }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim(' ', ',');
    private static string?[]? SnapshotRecipient(Invoice invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.RecipientSnapshotJson)) return null;
        try { using var d=JsonDocument.Parse(invoice.RecipientSnapshotJson); var r=d.RootElement; var company=r.TryGetProperty("CompanyName",out var c)?c.GetString():null; var first=r.TryGetProperty("FirstName",out var f)?f.GetString():null; var last=r.TryGetProperty("LastName",out var l)?l.GetString():null; var street=r.TryGetProperty("Street",out var s)?s.GetString():null; var postal=r.TryGetProperty("PostalCode",out var p)?p.GetString():null; var city=r.TryGetProperty("City",out var ci)?ci.GetString():null; return [company??$"{first} {last}".Trim(), r.TryGetProperty("Email",out var e)?e.GetString():null, r.TryGetProperty("Phone",out var ph)?ph.GetString():null, string.Join(", ",new[]{street,$"{postal} {city}"}.Where(x=>!string.IsNullOrWhiteSpace(x)))]; } catch(JsonException) { return null; }
    }
    private static string?[]? SnapshotIssuer(Invoice invoice)
    {
        if(string.IsNullOrWhiteSpace(invoice.SellerSnapshotJson)) return null;
        try { using var d=JsonDocument.Parse(invoice.SellerSnapshotJson); var r=d.RootElement; string? Get(string name)=>r.TryGetProperty(name,out var v)?v.GetString():null; var address=string.Join(", ",new[]{Get("Street"),$"{Get("PostalCode")} {Get("City")}"}.Where(x=>!string.IsNullOrWhiteSpace(x))); var contact=string.Join(" · ",new[]{Get("Phone"),Get("Email"),Get("Website"),Get("TaxNumber"),Get("BankDetails")}.Where(x=>!string.IsNullOrWhiteSpace(x))); return [Get("CompanyName"),Get("SenderLine"),address,contact,Get("FooterText")]; } catch(JsonException){return null;}
    }
}
