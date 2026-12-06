using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;

namespace Workshop.Api.Api;

public static class WorkOrderPdfService
{
    public static byte[] Render(WorkOrder order)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var detail = WorkOrderDetailDto.From(order);
        using var stream = new MemoryStream();
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(x => x.FontSize(9));
            page.Header().Column(column => { column.Item().Text("WERKSTATTVERWALTUNG").FontSize(10).Bold().FontColor(Colors.Grey.Darken2); column.Item().Row(row => { row.RelativeItem().Text($"Werkstattauftrag {detail.OrderNumber}").FontSize(20).Bold(); row.ConstantItem(150).AlignRight().Text(Status(detail.Status)).Bold().FontColor(Colors.Teal.Darken2); }); column.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Teal.Medium); });
            page.Content().PaddingTop(16).Column(column =>
            {
                column.Spacing(12);
                column.Item().Row(row => { row.RelativeItem().Element(c => Card(c, "KUNDE", detail.CustomerName, detail.Customer.Email, detail.Customer.Phone ?? detail.Customer.MobilePhone, Address(detail.Customer))); row.RelativeItem().Element(c => Card(c, "FAHRZEUG", VehicleName(detail.Vehicle), $"Kennzeichen: {detail.Vehicle.LicensePlate ?? "—"}", $"VIN: {detail.Vehicle.Vin ?? "—"}", $"Kilometerstand: {detail.Vehicle.Mileage?.ToString() ?? "—"} km")); });
                column.Item().Element(c => Card(c, "AUFTRAG", detail.Title, $"Priorität: {detail.Priority}", $"Standort: {detail.LocationName}", $"Geplant: {Date(detail.ScheduledStart)} – {Date(detail.ScheduledCompletion)}"));
                TextBlock(column, "KUNDENBEANSTANDUNG", detail.CustomerComplaint);
                TextBlock(column, "DIAGNOSE / BEFUND", detail.Diagnosis);
                column.Item().Text("ARBEITSPOSITIONEN").Bold().FontColor(Colors.Grey.Darken2);
                if (detail.Operations.Count == 0) column.Item().Text("Keine Arbeitspositionen erfasst.").Italic();
                foreach (var operation in detail.Operations) column.Item().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(7).Row(row => { row.RelativeItem().Column(c => { c.Item().Text(operation.Title).Bold(); if (!string.IsNullOrWhiteSpace(operation.Description)) c.Item().Text(operation.Description!); c.Item().Text($"Zustand: {Status(operation.Status)} · Zugeordnet: {string.Join(", ", operation.Assignments.Select(x => x.Name))}").FontSize(8).FontColor(Colors.Grey.Darken1); }); row.ConstantItem(90).AlignRight().Text($"{operation.EstimatedMinutes / 60m:0.##} Std."); });
                if (detail.LineItems.Count > 0)
                {
                    column.Item().Text("KOSTENPOSITIONEN").Bold().FontColor(Colors.Grey.Darken2);
                    foreach (var item in detail.LineItems) column.Item().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).Row(row => { row.RelativeItem().Text($"{item.Description} ({item.Quantity:0.###} {item.Unit})"); row.ConstantItem(110).AlignRight().Text($"{item.TotalNet:0.00} € netto"); });
                    column.Item().AlignRight().Text($"Zwischensumme netto: {detail.LineItems.Sum(x => x.TotalNet):0.00} €").Bold();
                }
                if (detail.Reception is not null) column.Item().Element(c => Card(c, "FAHRZEUGANNAHME / ÜBERGABE", $"Annahme: {Date(detail.Reception.CheckedInAt)}", $"Übergabe: {Date(detail.Reception.CheckedOutAt)}", $"Kilometerstand bei Annahme: {detail.Reception.MileageIn?.ToString() ?? "—"} km", $"Kilometerstand bei Übergabe: {detail.Reception.MileageOut?.ToString() ?? "—"} km", $"Tank-/Ladestand: {detail.Reception.FuelOrBatteryLevel?.ToString("0.#") ?? "—"}%", $"Schäden: {detail.Reception.ExistingDamage ?? "Keine Angabe"}", $"Schlüssel/Zubehör: {detail.Reception.KeysAndAccessories ?? "Keine Angabe"}", $"Testfahrt: {detail.Reception.TestDriveNotes ?? "Keine Angabe"}", $"Endzustand: {detail.Reception.FinalCondition ?? "Keine Angabe"}"));
                TextBlock(column, "INTERNER HINWEIS", detail.InternalNotes);
                column.Item().Row(row => { row.RelativeItem().Element(c => Signature(c, "Kunde / Auftraggeber")); row.RelativeItem().Element(c => Signature(c, "Werkstatt")); });
            });
            page.Footer().AlignCenter().Text(text => { text.Span($"Erstellt am {DateTimeOffset.Now:dd.MM.yyyy HH:mm} · {detail.OrderNumber} · Seite ").FontSize(8).FontColor(Colors.Grey.Medium); text.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium); });
        })).GeneratePdf(stream);
        return stream.ToArray();
    }

    private static void Card(IContainer container, string heading, params string?[] lines) => container.Background(Colors.Grey.Lighten4).Padding(10).Column(c => { c.Item().Text(heading).FontSize(8).Bold().FontColor(Colors.Teal.Darken2); foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x))) c.Item().Text(line!); });
    private static void Signature(IContainer container, string label) => container.PaddingTop(24).Column(c => { c.Item().BorderBottom(1).BorderColor(Colors.Grey.Medium).Height(24); c.Item().PaddingTop(4).Text(label).FontSize(8).FontColor(Colors.Grey.Darken1); });
    private static void TextBlock(ColumnDescriptor column, string heading, string? value) { if (string.IsNullOrWhiteSpace(value)) return; column.Item().Column(c => { c.Item().Text(heading).Bold().FontColor(Colors.Grey.Darken2); c.Item().Text(value); }); }
    private static string VehicleName(VehiclePrintDto vehicle) => string.Join(" ", new[] { vehicle.Manufacturer, vehicle.Model, vehicle.Variant }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim() is var name && name.Length > 0 ? name : vehicle.VehicleType;
    private static string Address(CustomerContactPrintDto customer) => string.Join(", ", new[] { customer.Street, $"{customer.PostalCode} {customer.City}" }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim(' ', ',');
    private static string Date(DateTimeOffset? value) => value?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "—";
    private static string Status(Enum status) => status switch { WorkOrderStatus.Draft => "Entwurf", WorkOrderStatus.Scheduled => "Geplant", WorkOrderStatus.VehicleExpected => "Fahrzeug erwartet", WorkOrderStatus.VehicleReceived => "Fahrzeug angenommen", WorkOrderStatus.WaitingForDiagnosis => "Diagnose ausstehend", WorkOrderStatus.WaitingForCustomerApproval => "Kundenfreigabe ausstehend", WorkOrderStatus.WaitingForParts => "Warten auf Teile", WorkOrderStatus.ReadyForWork => "Arbeitsbereit", WorkOrderStatus.InProgress => "In Arbeit", WorkOrderStatus.QualityControl => "Qualitätskontrolle", WorkOrderStatus.ReadyForPickup => "Abholbereit", WorkOrderStatus.Completed => "Abgeschlossen", WorkOrderStatus.Cancelled => "Storniert", OperationStatus.Planned => "Geplant", OperationStatus.InProgress => "In Arbeit", OperationStatus.Paused => "Pausiert", OperationStatus.Completed => "Erledigt", OperationStatus.Cancelled => "Storniert", _ => status.ToString() };
}
