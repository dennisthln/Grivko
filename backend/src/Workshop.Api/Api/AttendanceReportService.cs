using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workshop.Api.Domain;
using Workshop.Api.Infrastructure;

namespace Workshop.Api.Api;

public sealed record AttendanceReport(
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AttendanceEmployeeReport> Employees,
    IReadOnlyList<AttendanceReportEntry> Entries);

public sealed record AttendanceEmployeeReport(
    Guid EmployeeId,
    string EmployeeName,
    string EmployeeNumber,
    decimal WeeklyTargetHours,
    int Days,
    int GrossSeconds,
    int BreakSeconds,
    int NetSeconds,
    int LeaveSeconds,
    int ScheduledSeconds,
    int OvertimeSeconds);

public sealed record AttendanceReportEntry(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string EmployeeNumber,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    AttendanceStatus Status,
    AttendanceType Type,
    int GrossSeconds,
    int BreakSeconds,
    int NetSeconds,
    IReadOnlyList<AttendanceReportBreak> Breaks,
    string Source,
    string? DeviceName,
    string? DeviceId);

public sealed record AttendanceReportBreak(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int Seconds);

public static class AttendanceReportService
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static async Task<AttendanceReport> BuildAsync(WorkshopDbContext db, Guid tenantId, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct)
    {
        var reportFrom = from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30));
        var reportTo = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        if (reportTo < reportFrom) (reportFrom, reportTo) = (reportTo, reportFrom);

        var start = new DateTimeOffset(reportFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var endExclusive = new DateTimeOffset(reportTo.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var now = DateTimeOffset.UtcNow;
        var employeesQuery = db.Employees.AsNoTracking().Where(x => x.TenantId == tenantId);
        if (employeeId is Guid selectedEmployee) employeesQuery = employeesQuery.Where(x => x.Id == selectedEmployee);
        var employees = await employeesQuery.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking().Where(x => x.TenantId == tenantId && x.Status == LeaveRequestStatus.Approved && x.StartDate <= reportTo && x.EndDate >= reportFrom && (employeeId == null || x.EmployeeId == employeeId)).ToListAsync(ct);
        var entries = await db.AttendanceEntries.AsNoTracking().Include(x => x.Employee).Include(x => x.Breaks).Include(x => x.TimeClockDevice)
            .Where(x => x.TenantId == tenantId && x.StartedAt < endExclusive && (x.EndedAt == null || x.EndedAt >= start) && (employeeId == null || x.EmployeeId == employeeId))
            .OrderBy(x => x.StartedAt).ToListAsync(ct);

        var detailed = entries.Select(x => ToEntry(x, now)).ToList();
        var summaries = employees.Select(employee =>
        {
            var employeeEntries = detailed.Where(x => x.EmployeeId == employee.Id).ToList();
            var scheduled = ScheduledSeconds(employee, reportFrom, reportTo, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Berlin).DateTime));
            var leaveSeconds = LeaveSeconds(employee, leaves.Where(x => x.EmployeeId == employee.Id), reportFrom, reportTo, now);
            var net = employeeEntries.Sum(x => x.NetSeconds);
            return new AttendanceEmployeeReport(employee.Id, $"{employee.FirstName} {employee.LastName}".Trim(), employee.EmployeeNumber, employee.WeeklyTargetHours, employeeEntries.Select(x => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.StartedAt, Berlin).DateTime)).Distinct().Count(), employeeEntries.Sum(x => x.GrossSeconds), employeeEntries.Sum(x => x.BreakSeconds), net, leaveSeconds, scheduled, net + leaveSeconds - scheduled);
        }).ToList();

        return new AttendanceReport(reportFrom, reportTo, now, summaries, detailed);
    }

    public static byte[] ToCsv(AttendanceReport report)
    {
        var csv = new StringBuilder();
        csv.AppendLine("Mitarbeiter;Personalnummer;Datum;Einstempelung;Ausstempelung;Zeitart;Status;Brutto;Pause;Netto;Quelle;Gerät;Pausenintervalle");
        foreach (var entry in report.Entries)
            csv.AppendLine(string.Join(';', Csv(entry.EmployeeName), Csv(entry.EmployeeNumber), Csv(Local(entry.StartedAt).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)), Csv(Local(entry.StartedAt).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)), Csv(entry.EndedAt is null ? "" : Local(entry.EndedAt.Value).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)), Csv(entry.Type == AttendanceType.Uebl ? "ÜBL" : "Werkstatt"), Csv(entry.Status.ToString()), Csv(Duration(entry.GrossSeconds)), Csv(Duration(entry.BreakSeconds)), Csv(Duration(entry.NetSeconds)), Csv(entry.Source), Csv(entry.DeviceName ?? ""), Csv(string.Join(" | ", entry.Breaks.Select(x => $"{Local(x.StartedAt):HH:mm}-{(x.EndedAt is null ? "offen" : Local(x.EndedAt.Value).ToString("HH:mm"))} ({Duration(x.Seconds)})")))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public static byte[] ToExcel(AttendanceReport report)
    {
        using var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var summary = workbook.Worksheets.Add("Übersicht");
            summary.Cell(1, 1).Value = "Anwesenheitsbericht"; summary.Cell(2, 1).Value = "Zeitraum"; summary.Cell(2, 2).Value = $"{report.From:dd.MM.yyyy} – {report.To:dd.MM.yyyy}";
            var headers = new[] { "Mitarbeiter", "Personalnummer", "Tage", "Soll", "Brutto", "Pausen", "Netto", "Über-/Unterzeit" };
            for (var i = 0; i < headers.Length; i++) summary.Cell(4, i + 1).Value = headers[i];
            for (var row = 0; row < report.Employees.Count; row++)
            {
                var item = report.Employees[row]; var line = row + 5;
                summary.Cell(line, 1).Value = item.EmployeeName; summary.Cell(line, 2).Value = item.EmployeeNumber; summary.Cell(line, 3).Value = item.Days; summary.Cell(line, 4).Value = Duration(item.ScheduledSeconds); summary.Cell(line, 5).Value = Duration(item.GrossSeconds); summary.Cell(line, 6).Value = Duration(item.BreakSeconds); summary.Cell(line, 7).Value = Duration(item.NetSeconds); summary.Cell(line, 8).Value = Duration(item.OvertimeSeconds);
            }
            StyleSheet(summary, headers.Length, report.Employees.Count + 4);

            var details = workbook.Worksheets.Add("Zeitverlauf");
            var detailHeaders = new[] { "Mitarbeiter", "Personalnummer", "Datum", "Einstempelung", "Ausstempelung", "Zeitart", "Status", "Brutto", "Pausen", "Netto", "Quelle", "Gerät" };
            for (var i = 0; i < detailHeaders.Length; i++) details.Cell(1, i + 1).Value = detailHeaders[i];
            for (var row = 0; row < report.Entries.Count; row++)
            {
                var item = report.Entries[row]; var line = row + 2; var started = Local(item.StartedAt);
                details.Cell(line, 1).Value = item.EmployeeName; details.Cell(line, 2).Value = item.EmployeeNumber; details.Cell(line, 3).Value = started.ToString("dd.MM.yyyy"); details.Cell(line, 4).Value = started.ToString("dd.MM.yyyy HH:mm"); details.Cell(line, 5).Value = item.EndedAt is null ? "" : Local(item.EndedAt.Value).ToString("dd.MM.yyyy HH:mm"); details.Cell(line, 6).Value = item.Type == AttendanceType.Uebl ? "ÜBL" : "Werkstatt"; details.Cell(line, 7).Value = item.Status.ToString(); details.Cell(line, 8).Value = Duration(item.GrossSeconds); details.Cell(line, 9).Value = Duration(item.BreakSeconds); details.Cell(line, 10).Value = Duration(item.NetSeconds); details.Cell(line, 11).Value = item.Source; details.Cell(line, 12).Value = item.DeviceName ?? "";
            }
            StyleSheet(details, detailHeaders.Length, report.Entries.Count + 1);
            workbook.SaveAs(stream);
        }
        return stream.ToArray();
    }

    public static byte[] ToPdf(AttendanceReport report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape()); page.Margin(28); page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(column => { column.Item().Text("Anwesenheitsbericht").FontSize(18).Bold().FontColor(Colors.Teal.Darken2); column.Item().Text($"Zeitraum: {report.From:dd.MM.yyyy} – {report.To:dd.MM.yyyy} · Erstellt: {Local(report.GeneratedAt):dd.MM.yyyy HH:mm}").FontSize(8); });
            page.Content().PaddingTop(15).Column(column =>
            {
                column.Item().Text("Mitarbeiterübersicht").FontSize(12).Bold();
                column.Item().PaddingTop(6).Table(table =>
                {
                    table.ColumnsDefinition(columns => { columns.RelativeColumn(2.4f); columns.RelativeColumn(1.1f); columns.RelativeColumn(.6f); columns.RelativeColumn(1f); columns.RelativeColumn(1f); columns.RelativeColumn(1f); columns.RelativeColumn(1f); columns.RelativeColumn(1.1f); });
                    Header(table, "Mitarbeiter", "Personalnr.", "Tage", "Soll", "Brutto", "Pausen", "Netto", "Über-/Unterzeit");
                    foreach (var item in report.Employees) Row(table, item.EmployeeName, item.EmployeeNumber, item.Days.ToString(CultureInfo.InvariantCulture), Duration(item.ScheduledSeconds), Duration(item.GrossSeconds), Duration(item.BreakSeconds), Duration(item.NetSeconds), Duration(item.OvertimeSeconds));
                });
                column.Item().PaddingTop(18).Text("Detaillierter Zeitverlauf").FontSize(12).Bold();
                column.Item().PaddingTop(6).Table(table =>
                {
                    table.ColumnsDefinition(columns => { columns.RelativeColumn(2.1f); columns.RelativeColumn(1f); columns.RelativeColumn(1.2f); columns.RelativeColumn(1.2f); columns.RelativeColumn(.8f); columns.RelativeColumn(1f); columns.RelativeColumn(1f); columns.RelativeColumn(1f); });
                    Header(table, "Mitarbeiter", "Datum", "Einstempelung", "Ausstempelung", "Zeitart", "Brutto", "Pausen", "Netto");
                    foreach (var item in report.Entries) { var started = Local(item.StartedAt); Row(table, item.EmployeeName, started.ToString("dd.MM.yyyy"), started.ToString("HH:mm"), item.EndedAt is null ? "offen" : Local(item.EndedAt.Value).ToString("HH:mm"), item.Type == AttendanceType.Uebl ? "ÜBL" : "Werkstatt", Duration(item.GrossSeconds), Duration(item.BreakSeconds), Duration(item.NetSeconds)); }
                });
            });
            page.Footer().AlignCenter().Text(text => { text.Span("Werkstattverwaltung · Anwesenheitsbericht · "); text.CurrentPageNumber(); text.Span(" / "); text.TotalPages(); });
        })).GeneratePdf();
    }

    private static AttendanceReportEntry ToEntry(AttendanceEntry entry, DateTimeOffset now)
    {
        var gross = Math.Max(0, (int)((entry.EndedAt ?? now) - entry.StartedAt).TotalSeconds);
        var breaks = entry.Breaks.Select(x => new AttendanceReportBreak(x.StartedAt, x.EndedAt, Math.Max(0, (int)((x.EndedAt ?? now) - x.StartedAt).TotalSeconds))).ToList();
        return new(entry.Id, entry.EmployeeId, $"{entry.Employee!.FirstName} {entry.Employee.LastName}".Trim(), entry.Employee.EmployeeNumber, entry.StartedAt, entry.EndedAt, entry.Status, entry.Type, gross, breaks.Sum(x => x.Seconds), Math.Max(0, gross - breaks.Sum(x => x.Seconds)), breaks, entry.Source ?? "Manuell", entry.TimeClockDevice?.Name, entry.TimeClockDevice?.DeviceId);
    }

    private static int ScheduledSeconds(Employee employee, DateOnly from, DateOnly to, DateOnly today)
    {
        if (to > today) to = today;
        if (employee.EmploymentStartDate > from) from = employee.EmploymentStartDate;
        if (employee.EmploymentEndDate is DateOnly end && end < to) to = end;
        if (to < from) return 0;
        var seconds = 0; for (var day = from; day <= to; day = day.AddDays(1)) seconds += DailyTargetSeconds(employee, day);
        return seconds;
    }

    private static int LeaveSeconds(Employee employee, IEnumerable<LeaveRequest> requests, DateOnly from, DateOnly to, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Berlin).DateTime); if (to > today) to = today;
        var seconds = 0; foreach (var request in requests) { var start = request.StartDate > from ? request.StartDate : from; var end = request.EndDate < to ? request.EndDate : to; for (var day = start; day <= end; day = day.AddDays(1)) seconds += request.HoursPerDay is decimal hours ? (int)Math.Round(hours * 3600m) : DailyTargetSeconds(employee, day); } return seconds;
    }

    private static int DailyTargetSeconds(Employee employee, DateOnly day)
    {
        if (employee.EmploymentStartDate > day || employee.EmploymentEndDate is DateOnly end && end < day || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return 0;
        var bit = 1 << ((int)day.DayOfWeek + 6) % 7; if ((employee.WorkingDaysMask & bit) == 0) return 0;
        var hours = employee.WorkScheduleType switch
        {
            WorkScheduleType.Daily => employee.WorkScheduleHours,
            WorkScheduleType.Monthly => employee.WorkScheduleHours / Math.Max(1, WorkingDayCountForMonth(day.Year, day.Month, employee.WorkingDaysMask)),
            _ => employee.WorkScheduleHours / Math.Max(1, WorkingDayCount(employee.WorkingDaysMask))
        };
        return (int)Math.Round(hours * 3600m);
    }

    private static int WorkingDayCount(int mask) { var count = 0; for (var i = 0; i < 5; i++) if ((mask & (1 << i)) != 0) count++; return count; }
    private static int WorkingDayCountForMonth(int year, int month, int mask) { var count = 0; for (var day = 1; day <= DateTime.DaysInMonth(year, month); day++) { var value = new DateOnly(year, month, day); var bit = 1 << ((int)value.DayOfWeek + 6) % 7; if ((mask & bit) != 0 && value.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) count++; } return count; }

    private static DateTime Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, Berlin).DateTime;
    private static string Duration(int seconds) { var duration = TimeSpan.FromSeconds(Math.Max(0, seconds)); var sign = seconds < 0 ? "-" : ""; return $"{sign}{(int)duration.TotalHours:00}:{duration.Minutes:00}"; }
    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
    private static void StyleSheet(IXLWorksheet sheet, int columns, int lastRow) { var header = sheet.Range(1, 1, 1, columns); header.Style.Font.Bold = true; header.Style.Fill.BackgroundColor = XLColor.Teal; header.Style.Font.FontColor = XLColor.White; sheet.SheetView.FreezeRows(1); sheet.Columns().AdjustToContents(); if (lastRow > 1) sheet.Range(1, 1, lastRow, columns).SetAutoFilter(); }
    private static void Header(TableDescriptor table, params string[] values) { foreach (var value in values) table.Cell().Background(Colors.Teal.Darken2).Padding(4).Text(value).FontColor(Colors.White).Bold(); }
    private static void Row(TableDescriptor table, params string[] values) { foreach (var value in values) table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(value); }
}
