using System.Globalization;
using System.Text.Json;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Api;

public sealed record InvoicePdfSettlementLine(string AdvanceInvoiceNumber, string TaxCategory, decimal TaxRate, string? TaxReason, decimal Net, decimal Tax, decimal Gross);

public static class InvoicePdfService
{
    private const string RendererVersion = "QuestPDF-2025.7.4+masterdata-bank-v1";

    public static byte[] Render(Invoice invoice) => Render(invoice, invoice.TemplateKey ?? "Classic", invoice.Status == InvoiceStatus.Draft);

    public static byte[] Render(Invoice invoice, string templateKey, bool preview, IReadOnlyList<InvoicePdfSettlementLine>? settlements = null, decimal? remainingDue = null, byte[]? workshopLogoBytes = null)
    {
        if (templateKey is not ("Classic" or "Compact" or "Workshop")) throw new ArgumentOutOfRangeException(nameof(templateKey));
        QuestPDF.Settings.License = LicenseType.Community;
        var seller = ReadObject(invoice.SellerSnapshotJson);
        var recipient = ReadObject(invoice.RecipientSnapshotJson);
        var profile = ReadObject(invoice.TaxProfileSnapshotJson);
        var margin = templateKey == "Compact" ? 26 : 38;
        var primary = templateKey == "Workshop" ? Colors.BlueGrey.Darken2 : templateKey == "Compact" ? Colors.Indigo.Darken2 : Colors.Teal.Darken2;
        using var stream = new MemoryStream();
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4); page.Margin(margin); page.DefaultTextStyle(x => x.FontSize(templateKey == "Compact" ? 8 : 9));
            page.Header().Column(header =>
            {
                header.Item().Row(row =>
                {
                    if (workshopLogoBytes is { Length: > 0 })
                        row.ConstantItem(110).Height(46).AlignMiddle().Image(workshopLogoBytes).FitArea();
                    row.RelativeItem().Column(sellerHeader =>
                    {
                        sellerHeader.Item().Text(SellerLegalName(seller) ?? "").FontSize(11).Bold().FontColor(primary);
                        sellerHeader.Item().Text(JoinAddress(seller)).FontSize(8);
                    });
                });
                header.Item().PaddingTop(10).Row(row =>
                {
                    row.RelativeItem().Column(c => { c.Item().Text(DocumentTitle(invoice.Kind)).FontSize(templateKey == "Compact" ? 17 : 21).Bold(); c.Item().Text(preview ? "ENTWURF / NICHT FINAL" : invoice.InvoiceNumber ?? "").Bold().FontColor(preview ? Colors.Red.Medium : primary); });
                    row.ConstantItem(170).AlignRight().Column(c => { c.Item().Text($"Rechnungsdatum: {invoice.IssueDate:dd.MM.yyyy}"); c.Item().Text($"Fällig am: {invoice.DueDate:dd.MM.yyyy}"); c.Item().Text(ServiceLabel(invoice)); if (invoice.WorkOrder is not null) c.Item().Text($"Auftrag: {invoice.WorkOrder.OrderNumber}"); });
                });
                header.Item().PaddingTop(5).LineHorizontal(1).LineColor(primary);
            });
            page.Content().PaddingTop(18).Column(column =>
            {
                column.Spacing(templateKey == "Compact" ? 7 : 11);
                column.Item().Row(row => { row.RelativeItem().Element(c => Card(c, "RECHNUNGSAUSSTELLER", SellerLegalName(seller), JoinAddress(seller), TaxIdLine(seller), Text(seller, "phone", "Phone"), Text(seller, "email", "Email"), Text(seller, "website", "Website"), Text(seller, "bankName", "BankName"), Prefixed(seller, "IBAN: ", "iban", "Iban"), Prefixed(seller, "BIC: ", "bic", "Bic"))); row.RelativeItem().Element(c => Card(c, "RECHNUNGSEMPFÄNGER", Text(recipient, "legalName", "LegalName") ?? RecipientName(recipient), JoinAddress(recipient), Text(recipient, "email", "Email"), Text(recipient, "phone", "Phone"))); });
                column.Item().Text("LEISTUNGEN UND POSITIONEN").Bold().FontColor(primary);
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols => { cols.RelativeColumn(4); cols.RelativeColumn(1); cols.RelativeColumn(1.25f); cols.RelativeColumn(1.3f); cols.RelativeColumn(1.2f); });
                    table.Header(h => { h.Cell().Element(HeaderCell).Text("Beschreibung"); h.Cell().Element(HeaderCell).AlignRight().Text("Menge"); h.Cell().Element(HeaderCell).AlignRight().Text("Einzelpreis"); h.Cell().Element(HeaderCell).AlignRight().Text("Rabatt"); h.Cell().Element(HeaderCell).AlignRight().Text("Netto"); });
                    foreach (var item in invoice.Items)
                    {
                        table.Cell().Element(BodyCell).Column(c => { c.Item().Text(item.Description).Bold(); c.Item().Text($"{item.ItemType} · {TaxLabel(item)}").FontSize(7).FontColor(Colors.Grey.Darken1); });
                        table.Cell().Element(BodyCell).AlignRight().Text($"{item.Quantity:0.###} {item.Unit}");
                        table.Cell().Element(BodyCell).AlignRight().Text(Money(item.UnitPriceNet));
                        table.Cell().Element(BodyCell).AlignRight().Text(Money(item.DiscountAmount ?? 0));
                        table.Cell().Element(BodyCell).AlignRight().Text(Money(item.NetTotal));
                    }
                });
                column.Item().Text("STEUERÜBERSICHT").Bold().FontColor(primary);
                if (invoice.TaxSummaries.Count > 0)
                    foreach (var summary in invoice.TaxSummaries.OrderBy(x => x.TaxCategory).ThenBy(x => x.TaxRate))
                        column.Item().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).Row(r => { r.RelativeItem().Text($"{summary.TaxCategory} {summary.TaxRate:0.##}%{(string.IsNullOrWhiteSpace(summary.TaxReason) ? "" : $" · {summary.TaxReason}")}"); r.RelativeItem().AlignRight().Text($"Basis {Money(summary.TaxableBasis)} · Rabatt {Money(summary.DiscountAmount)} · Steuer {Money(summary.TaxAmount)} · Brutto {Money(summary.GrossAmount)}"); });
                else
                    foreach (var group in invoice.Items.GroupBy(x => new { x.TaxCategory, x.TaxRate, x.TaxReason })) column.Item().Text($"{group.Key.TaxCategory} {group.Key.TaxRate:0.##}% · Basis {Money(group.Sum(i => i.NetTotal + (i.DiscountAmount ?? 0)))} · Rabatt {Money(group.Sum(i => i.DiscountAmount ?? 0))} · Steuer {Money(group.Sum(i => i.TaxTotal))} · Brutto {Money(group.Sum(i => i.GrossTotal))}");
                if (settlements is { Count: > 0 })
                {
                    column.Item().PaddingTop(8).Text("VERRECHNUNG VORAUSRECHNUNGEN NACH STEUERGRUPPE").Bold().FontColor(primary);
                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols => { cols.RelativeColumn(2.1f); cols.RelativeColumn(2.3f); cols.RelativeColumn(1); cols.RelativeColumn(1); cols.RelativeColumn(1); });
                        table.Header(h => { h.Cell().Element(HeaderCell).Text("Vorausrechnung"); h.Cell().Element(HeaderCell).Text("Steuergruppe"); h.Cell().Element(HeaderCell).AlignRight().Text("Netto"); h.Cell().Element(HeaderCell).AlignRight().Text("Steuer"); h.Cell().Element(HeaderCell).AlignRight().Text("Brutto"); });
                        foreach (var allocation in settlements)
                        {
                            var group = $"{allocation.TaxCategory} {allocation.TaxRate:0.##}%" + (string.IsNullOrWhiteSpace(allocation.TaxReason) ? "" : $" · {allocation.TaxReason}");
                            table.Cell().Element(BodyCell).Text(allocation.AdvanceInvoiceNumber);
                            table.Cell().Element(BodyCell).Text(group);
                            table.Cell().Element(BodyCell).AlignRight().Text(Money(allocation.Net));
                            table.Cell().Element(BodyCell).AlignRight().Text(Money(allocation.Tax));
                            table.Cell().Element(BodyCell).AlignRight().Text(Money(allocation.Gross));
                        }
                    });
                    column.Item().AlignRight().Text($"Verrechnete Vorauszahlungen: {Money(settlements.Sum(x => x.Gross))} EUR").Bold();
                }
                column.Item().AlignRight().Column(totals =>
                {
                    totals.Item().Text($"Nettobetrag: {Money(invoice.NetTotal)}"); totals.Item().Text($"Umsatzsteuer: {Money(invoice.TaxTotal)}");
                    totals.Item().PaddingTop(4).Text($"Rechnungsbetrag: {Direction(invoice.Kind)}{Money(invoice.GrossTotal)} EUR").Bold().FontSize(12);
                    if (settlements is { Count: > 0 }) totals.Item().Text($"Restforderung nach Verrechnung: {Money(remainingDue ?? Math.Max(0, invoice.GrossTotal - settlements.Sum(x => x.Gross)))} EUR").Bold().FontSize(12);
                });
                if (!string.IsNullOrWhiteSpace(invoice.Notes)) column.Item().Element(c => Card(c, "HINWEIS", invoice.Notes));
                var bankName = Text(seller, "bankName", "BankName"); var iban = Text(seller, "iban", "Iban"); var bic = Text(seller, "bic", "Bic");
                if (!string.IsNullOrWhiteSpace(bankName) || !string.IsNullOrWhiteSpace(iban) || !string.IsNullOrWhiteSpace(bic))
                    column.Item().Element(c => Card(c, "BANKVERBINDUNG", bankName, iban is null ? null : $"IBAN: {iban}", bic is null ? null : $"BIC: {bic}"));
                var wording = Text(profile, "smallBusinessWording", "SmallBusinessWording"); if (!string.IsNullOrWhiteSpace(wording)) column.Item().Text(wording).FontColor(primary).Bold();
                column.Item().PaddingTop(12).Text("Zahlungen, Anzahlungen und Verrechnungen sind in ihrer jeweiligen Steuergruppe gesondert ausgewiesen.").FontSize(8).FontColor(Colors.Grey.Darken1);
            });
            page.Footer().AlignCenter().Column(footer =>
            {
                footer.Item().Text(SellerLegalName(seller) ?? "").FontSize(7).FontColor(Colors.Grey.Medium);
                footer.Item().Text(t => { t.Span(preview ? "VORSCHAU · NICHT FINAL · " : "").Bold().FontColor(preview ? Colors.Red.Medium : Colors.Grey.Medium); t.Span($"{RendererVersion} · Seite ").FontSize(7).FontColor(Colors.Grey.Medium); t.CurrentPageNumber().FontSize(7).FontColor(Colors.Grey.Medium); });
            });
        })).GeneratePdf(stream);
        return stream.ToArray();
    }

    private static IContainer HeaderCell(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(5).DefaultTextStyle(x => x.SemiBold());
    private static IContainer BodyCell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).PaddingHorizontal(3);
    private static void Card(IContainer container, string heading, params string?[] lines) => container.Background(Colors.Grey.Lighten4).Padding(9).Column(c => { c.Item().Text(heading).FontSize(8).Bold(); foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x))) c.Item().Text(line!); });
    private static string DocumentTitle(string? kind) => kind switch { "Advance" => "ANZAHLUNGSRECHNUNG", "Final" => "SCHLUSSRECHNUNG", "Correction" => "RECHNUNGSBERICHTIGUNG", "CreditNote" => "GUTSCHRIFT / PREISMINDERUNG", "DebitNote" => "NACHBELASTUNG", _ => "RECHNUNG" };
    private static string? SellerLegalName(JsonElement? seller) => Text(seller, "sellerLegalName", "SellerLegalName", "sellerName", "SellerName");
    private static string Direction(string? kind) => kind == "CreditNote" ? "−" : kind == "DebitNote" ? "+" : "";
    private static string TaxLabel(InvoiceItem item) => item.TaxRate is null ? item.TaxCategory ?? "" : $"{item.TaxCategory} {item.TaxRate:0.##}%";
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.GetCultureInfo("de-DE"));
    private static string ServiceLabel(Invoice invoice) => invoice.ServiceDate is DateOnly date ? $"Leistung: {date:dd.MM.yyyy}" : invoice.ServicePeriodStart is DateOnly start && invoice.ServicePeriodEnd is DateOnly end ? $"Leistungszeitraum: {start:dd.MM.yyyy}–{end:dd.MM.yyyy}" : "Leistungsdatum: fehlt";
    private static string? TaxIdLine(JsonElement? e) => e is null ? null : Text(e, "taxNumber", "TaxNumber") is { Length: > 0 } number ? $"Steuernummer: {number}" : Text(e, "vatId", "VatId") is { Length: > 0 } vat ? $"USt-IdNr.: {vat}" : null;
    private static string? Prefixed(JsonElement? e, string prefix, params string[] names) => Text(e, names) is { Length: > 0 } value ? prefix + value : null;
    private static string JoinAddress(JsonElement? e)
    {
        if (e is null) return "";
        var parts = new[] { Text(e, "street", "Street"), string.Join(" ", new[] { Text(e, "postalCode", "PostalCode"), Text(e, "city", "City") }.Where(x => !string.IsNullOrWhiteSpace(x))), Text(e, "countryCode", "CountryCode") };
        return string.Join(", ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    }
    private static string? RecipientName(JsonElement? e) => e is null ? null : Text(e, "companyName", "CompanyName") ?? string.Join(" ", new[] { Text(e, "firstName", "FirstName"), Text(e, "lastName", "LastName") }.Where(x => !string.IsNullOrWhiteSpace(x)));
    private static string? Text(JsonElement? e, params string[] names)
    {
        if (e is null || e.Value.ValueKind != JsonValueKind.Object) return null;
        foreach (var name in names) if (e.Value.TryGetProperty(name, out var value)) return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        return null;
    }
    private static JsonElement? ReadObject(string? json) { if (string.IsNullOrWhiteSpace(json)) return null; try { return JsonDocument.Parse(json).RootElement.Clone(); } catch (JsonException) { return null; } }
}
