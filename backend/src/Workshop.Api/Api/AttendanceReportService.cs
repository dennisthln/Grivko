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
    IReadOnlyList<AttendanceReportEntry> Entries)
{
    // Export-only data; intentionally excluded from the public report JSON contract.
    internal IReadOnlyList<AttendanceExportMonth> ExportMonths { get; init; } = [];
}

internal sealed record AttendanceExportMonth(
    Guid EmployeeId, string EmployeeName, string EmployeeNumber, int Year, int Month,
    IReadOnlyList<AttendanceExportDay> Days, int TargetSeconds, int ActualSeconds,
    int CreditedLeaveSeconds, int MonthDeltaSeconds, DateOnly Cutoff,
    IReadOnlyList<AttendanceExportLeaveTotal> LeaveTotals);

internal sealed record AttendanceExportDay(
    DateOnly Date, string DayType, int TargetSeconds, DateTimeOffset? ActualStart,
    DateTimeOffset? ActualEnd, bool HasOpenAttendance, int BreakSeconds,
    int ActualNetSeconds, int? DeltaSeconds, int CreditedLeaveSeconds, bool IsCompletedPastDay);

internal sealed record AttendanceExportLeaveTotal(string Type, int Days, int Seconds);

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
    private static readonly string[] ExportHeaders = ["Tag", "Datum", "Tagestyp", "Soll", "Startzeit", "Endzeit", "Pause", "Ist netto", "Differenz"];

    public static async Task<AttendanceReport> BuildAsync(WorkshopDbContext db, Guid tenantId, DateOnly? from, DateOnly? to, Guid? employeeId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Berlin).DateTime);
        var reportFrom = from ?? localToday.AddDays(-30);
        var reportTo = to ?? localToday;
        if (reportTo < reportFrom) (reportFrom, reportTo) = (reportTo, reportFrom);

        var start = LocalBoundary(reportFrom);
        var endExclusive = LocalBoundary(reportTo.AddDays(1));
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

        var report = new AttendanceReport(reportFrom, reportTo, now, summaries, detailed);
        return report with { ExportMonths = BuildExportMonths(employees, leaves, detailed, reportFrom, reportTo, now) };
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
            if (report.ExportMonths.Count == 0)
            {
                var empty = workbook.Worksheets.Add("Arbeitszeitbericht");
                empty.Cell(1, 1).Value = "Arbeitszeitbericht";
                empty.Cell(2, 1).Value = "Keine Mitarbeitenden im ausgewählten Zeitraum.";
            }
            var sheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in report.ExportMonths)
            {
                var sheet = workbook.Worksheets.Add(UniqueSheetName(group, sheetNames));
                WriteExcelGroup(sheet, group);
            }
            workbook.SaveAs(stream);
        }
        return stream.ToArray();
    }

    public static byte[] ToPdf(AttendanceReport report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(document =>
        {
            if (report.ExportMonths.Count == 0)
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape()); page.Margin(24);
                    page.Content().Column(column =>
                    {
                        column.Item().Text("Arbeitszeitbericht").FontSize(16).Bold();
                        column.Item().Text($"Zeitraum: {report.From:dd.MM.yyyy} – {report.To:dd.MM.yyyy}");
                        column.Item().Text("Keine Mitarbeitenden im ausgewählten Zeitraum.");
                    });
                });
            }
            foreach (var group in report.ExportMonths)
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape()); page.Margin(24); page.DefaultTextStyle(x => x.FontSize(7));
                    page.Header().PaddingBottom(8).Column(column =>
                    {
                        column.Item().Text("Arbeitszeitbericht").FontSize(16).Bold();
                        column.Item().Text($"{MonthName(group.Month)} {group.Year} · {group.EmployeeName} · Personalnummer {group.EmployeeNumber}").FontSize(10).Bold();
                        column.Item().Text($"Zeitraum: {group.Days[0].Date:dd.MM.yyyy} – {group.Days[^1].Date:dd.MM.yyyy} · Erstellt: {Local(report.GeneratedAt):dd.MM.yyyy HH:mm}");
                    });
                    page.Content().Column(column =>
                    {
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(.8f); columns.RelativeColumn(1.05f); columns.RelativeColumn(2.3f);
                                columns.RelativeColumn(.75f); columns.RelativeColumn(1.05f); columns.RelativeColumn(1.05f);
                                columns.RelativeColumn(.8f); columns.RelativeColumn(.85f); columns.RelativeColumn(.85f);
                            });
                            table.Header(header =>
                            {
                                foreach (var label in ExportHeaders) header.Cell().Element(PdfHeaderCell).Text(label).FontColor(Colors.White).Bold().FontSize(6.5f);
                            });
                            for (var row = 0; row < group.Days.Count; row++)
                            {
                                var values = DayValues(group.Days[row]);
                                foreach (var value in values) table.Cell().Element(container => PdfBodyCell(container, row % 2 == 1)).Text(value);
                            }
                        });
                        column.Item().PaddingTop(8).Element(container => PdfSummary(container, group));
                    });
                    page.Footer().AlignCenter().Text(text => { text.Span("Arbeitszeitbericht · "); text.CurrentPageNumber(); text.Span(" / "); text.TotalPages(); });
                });
            }
        }).GeneratePdf();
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

    private static IReadOnlyList<AttendanceExportMonth> BuildExportMonths(
        IReadOnlyList<Employee> employees, IReadOnlyList<LeaveRequest> leaves,
        IReadOnlyList<AttendanceReportEntry> entries, DateOnly from, DateOnly to, DateTimeOffset generatedAt)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(generatedAt, Berlin).DateTime);
        var cutoff = to < today ? to : today;
        var months = new List<AttendanceExportMonth>();
        foreach (var employee in employees.OrderBy(x => x.LastName).ThenBy(x => x.FirstName))
        {
            var employeeLeaves = leaves.Where(x => x.EmployeeId == employee.Id).ToList();
            var employeeEntries = entries.Where(x => x.EmployeeId == employee.Id).ToList();
            var cursor = new DateOnly(from.Year, from.Month, 1);
            var lastMonth = new DateOnly(to.Year, to.Month, 1);
            while (cursor <= lastMonth)
            {
                var monthStart = cursor;
                var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
                var rangeStart = from > monthStart ? from : monthStart;
                var rangeEnd = to < monthEnd ? to : monthEnd;
                var days = new List<AttendanceExportDay>();
                for (var date = rangeStart; date <= rangeEnd; date = date.AddDays(1))
                {
                    var target = DailyTargetSeconds(employee, date);
                    var dayLeaves = employeeLeaves.Where(x => x.StartDate <= date && x.EndDate >= date).ToList();
                    var leaveSeconds = date <= cutoff ? dayLeaves.Sum(x => x.HoursPerDay is decimal hours ? (int)Math.Round(hours * 3600m) : target) : 0;
                    var dayType = dayLeaves.Count > 0
                        ? string.Join(" / ", dayLeaves.Select(x => LeaveLabel(x.Type)).Distinct())
                        : target > 0 ? "Arbeitstag" : "Frei";
                    var dayStart = LocalBoundary(date);
                    var dayEnd = LocalBoundary(date.AddDays(1));
                    var intervals = date <= today
                        ? employeeEntries.Select(x => ClipEntry(x, dayStart, dayEnd, generatedAt)).Where(x => x is not null).Select(x => x!).ToList()
                        : [];
                    var gross = intervals.Sum(x => x.GrossSeconds);
                    var breaks = intervals.Sum(x => x.BreakSeconds);
                    var net = Math.Max(0, gross - breaks);
                    if (dayLeaves.Count == 0 && target == 0 && intervals.Count > 0) dayType = "Arbeitstag";
                    DateTimeOffset? startAt = intervals.Count == 0 ? null : intervals.Min(x => x.StartedAt);
                    DateTimeOffset? endAt = intervals.Count == 0 ? null : intervals.Max(x => x.EndedAt);
                    var hasOpen = intervals.Any(x => x.HasOpenAttendance);
                    int? delta = date <= cutoff ? net + leaveSeconds - target : null;
                    days.Add(new AttendanceExportDay(date, dayType, target, startAt, endAt, hasOpen, breaks, net, delta, leaveSeconds, date < today));
                }

                var monthCutoff = rangeEnd < cutoff ? rangeEnd : cutoff;
                var eligibleDays = days.Where(x => x.Date <= monthCutoff).ToList();
                var leaveTotals = employeeLeaves
                    .SelectMany(request => days.Where(day => day.Date <= monthCutoff && request.StartDate <= day.Date && request.EndDate >= day.Date)
                        .Select(day => (request.Type, day.Date, Seconds: request.HoursPerDay is decimal hours ? (int)Math.Round(hours * 3600m) : day.TargetSeconds)))
                    .GroupBy(x => x.Type)
                    .Select(x => new AttendanceExportLeaveTotal(LeaveLabel(x.Key), x.Where(y => y.Seconds > 0).Select(y => y.Date).Distinct().Count(), x.Sum(y => y.Seconds)))
                    .OrderBy(x => x.Type, StringComparer.CurrentCulture)
                    .ToList();
                months.Add(new AttendanceExportMonth(employee.Id, $"{employee.FirstName} {employee.LastName}".Trim(), employee.EmployeeNumber,
                    cursor.Year, cursor.Month, days, eligibleDays.Sum(x => x.TargetSeconds), eligibleDays.Sum(x => x.ActualNetSeconds),
                    eligibleDays.Sum(x => x.CreditedLeaveSeconds), eligibleDays.Sum(x => x.DeltaSeconds ?? 0), monthCutoff, leaveTotals));
                cursor = cursor.AddMonths(1);
            }
        }
        return months;
    }

    private sealed record ClippedAttendance(DateTimeOffset StartedAt, DateTimeOffset EndedAt, bool HasOpenAttendance, int GrossSeconds, int BreakSeconds);

    private static ClippedAttendance? ClipEntry(AttendanceReportEntry entry, DateTimeOffset dayStart, DateTimeOffset dayEnd, DateTimeOffset now)
    {
        var start = entry.StartedAt > dayStart ? entry.StartedAt : dayStart;
        var end = entry.EndedAt ?? now;
        if (end > now) end = now;
        if (end > dayEnd) end = dayEnd;
        if (entry.StartedAt >= end || start >= end) return null;
        var gross = Math.Max(0, (int)(end - start).TotalSeconds);
        var breaks = entry.Breaks.Sum(item =>
        {
            var breakStart = item.StartedAt > start ? item.StartedAt : start;
            var breakEnd = item.EndedAt ?? now;
            if (breakEnd > end) breakEnd = end;
            return breakEnd > breakStart ? (int)(breakEnd - breakStart).TotalSeconds : 0;
        });
        var isCurrentLocalDay = dayStart <= now && now < dayEnd;
        return new ClippedAttendance(start, end, entry.EndedAt is null && isCurrentLocalDay && entry.StartedAt <= now, gross, breaks);
    }

    private static DateTimeOffset LocalBoundary(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, Berlin), TimeSpan.Zero);
    }

    private static string LeaveLabel(LeaveType type) => type switch
    {
        LeaveType.Vacation => "Urlaub",
        LeaveType.Sick => "Krankheit",
        _ => "Sonstige Abwesenheit"
    };

    private static string[] DayValues(AttendanceExportDay day) =>
    [
        DayName(day.Date.DayOfWeek), day.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), day.DayType,
        day.TargetSeconds > 0 ? Duration(day.TargetSeconds) : "—", day.ActualStart is DateTimeOffset start ? Local(start).ToString("HH:mm", CultureInfo.InvariantCulture) : "—",
        day.HasOpenAttendance ? "offen" : day.ActualEnd is DateTimeOffset end ? (end == LocalBoundary(day.Date.AddDays(1)) ? "24:00" : Local(end).ToString("HH:mm", CultureInfo.InvariantCulture)) : "—",
        day.ActualStart is null ? (day.IsCompletedPastDay ? "00:00" : "—") : Duration(day.BreakSeconds),
        day.ActualStart is null ? (day.IsCompletedPastDay ? "00:00" : "—") : Duration(day.ActualNetSeconds),
        day.DeltaSeconds is int delta ? SignedDuration(delta) : "—"
    ];

    private static void WriteExcelGroup(IXLWorksheet sheet, AttendanceExportMonth group)
    {
        sheet.Cell(1, 1).Value = "Arbeitszeitbericht";
        sheet.Cell(2, 1).Value = $"{MonthName(group.Month)} {group.Year}";
        sheet.Cell(3, 1).Value = group.EmployeeName;
        sheet.Cell(3, 4).Value = "Personalnummer"; sheet.Cell(3, 5).Value = group.EmployeeNumber;
        sheet.Cell(4, 1).Value = $"Auswahl {group.Days[0].Date:dd.MM.yyyy}–{group.Days[^1].Date:dd.MM.yyyy} · Monatssaldo bis {group.Cutoff:dd.MM.yyyy}: {SignedDuration(group.MonthDeltaSeconds)}";
        if (group.LeaveTotals.Count > 0) sheet.Cell(4, 4).Value = "Abwesenheit: " + string.Join(" · ", group.LeaveTotals.Select(x => $"{x.Type} {x.Days} T / {Duration(x.Seconds)}"));
        sheet.Cell(5, 1).Value = "Monatssumme";
        sheet.Cell(5, 4).Value = "Soll " + Duration(group.TargetSeconds); sheet.Cell(5, 6).Value = "Abwesenheit " + Duration(group.CreditedLeaveSeconds);
        sheet.Cell(5, 7).Value = "Ist netto " + Duration(group.ActualSeconds); sheet.Cell(5, 8).Value = "Saldo " + SignedDuration(group.MonthDeltaSeconds);
        sheet.Range(6, 1, 6, ExportHeaders.Length).Merge();
        sheet.Cell(6, 1).Value = "Legende: — bei Soll = kein Soll · — bei Ist-Zeiten = keine Buchung · Monatssaldo berücksichtigt genehmigte Abwesenheiten";
        for (var i = 0; i < ExportHeaders.Length; i++) sheet.Cell(7, i + 1).Value = ExportHeaders[i];
        for (var row = 0; row < group.Days.Count; row++)
        {
            var line = row + 8;
            var values = DayValues(group.Days[row]);
            for (var col = 0; col < values.Length; col++) sheet.Cell(line, col + 1).Value = values[col];
            if (row % 2 == 1) sheet.Range(line, 1, line, ExportHeaders.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("F2F2F2");
        }
        var header = sheet.Range(7, 1, 7, ExportHeaders.Length);
        header.Style.Font.Bold = true; header.Style.Fill.BackgroundColor = XLColor.FromHtml("303030"); header.Style.Font.FontColor = XLColor.White;
        sheet.Range(5, 1, 5, ExportHeaders.Length).Style.Font.Bold = true;
        sheet.Range(5, 1, 5, ExportHeaders.Length).Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        sheet.SheetView.FreezeRows(7);
        sheet.Range(7, 1, group.Days.Count + 7, ExportHeaders.Length).SetAutoFilter();
        sheet.Columns(1, ExportHeaders.Length).AdjustToContents();
        sheet.Column(3).Width = Math.Max(20, sheet.Column(3).Width);
    }

    private static string UniqueSheetName(AttendanceExportMonth group, ISet<string> used)
    {
        var raw = $"{group.EmployeeName} {group.Year}-{group.Month:00}";
        var cleaned = new string(raw.Select(c => "[]:*?/\\".Contains(c) ? '-' : c).ToArray()).Trim('\'', ' ');
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = $"Mitarbeiter {group.Year}-{group.Month:00}";
        var candidate = cleaned[..Math.Min(31, cleaned.Length)];
        var suffix = 2;
        while (!used.Add(candidate))
        {
            var tail = $" ({suffix++})";
            candidate = cleaned[..Math.Min(cleaned.Length, 31 - tail.Length)] + tail;
        }
        return candidate;
    }

    private static string DayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "Mo", DayOfWeek.Tuesday => "Di", DayOfWeek.Wednesday => "Mi", DayOfWeek.Thursday => "Do",
        DayOfWeek.Friday => "Fr", DayOfWeek.Saturday => "Sa", _ => "So"
    };

    private static string MonthName(int month) => CultureInfo.GetCultureInfo("de-DE").DateTimeFormat.GetMonthName(month);

    private static IContainer PdfHeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Darken3).PaddingVertical(4).PaddingHorizontal(3);
    private static IContainer PdfBodyCell(IContainer container, bool alternate) =>
        (alternate ? container.Background(Colors.Grey.Lighten3) : container).BorderBottom(.7f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(3).PaddingHorizontal(3);

    private static void PdfSummary(IContainer container, AttendanceExportMonth group)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem(1).Border(0.7f).BorderColor(Colors.Grey.Darken2).Padding(5).Column(block =>
                {
                    block.Item().Text("ARBEITSZEIT").Bold().FontSize(7);
                    block.Item().Text($"Soll {Duration(group.TargetSeconds)}");
                    block.Item().Text($"Ist netto {Duration(group.ActualSeconds)}");
                    block.Item().Text($"Monatssaldo {SignedDuration(group.MonthDeltaSeconds)}").Bold();
                });
                row.RelativeItem(1).Border(0.7f).BorderColor(Colors.Grey.Darken2).Padding(5).Column(block =>
                {
                    block.Item().Text("ABWESENHEITEN").Bold().FontSize(7);
                    block.Item().Text(group.LeaveTotals.Count == 0
                        ? "Keine genehmigten Abwesenheiten"
                        : string.Join(" · ", group.LeaveTotals.Select(x => $"{x.Type}: {x.Days} Tage / {Duration(x.Seconds)}")));
                });
                row.RelativeItem(1).Border(0.7f).BorderColor(Colors.Grey.Darken2).Padding(5).Column(block =>
                {
                    block.Item().Text("BERICHTSZEITRAUM").Bold().FontSize(7);
                    block.Item().Text($"Auswahl {group.Days[0].Date:dd.MM.yyyy} – {group.Days[^1].Date:dd.MM.yyyy}");
                    block.Item().Text($"Werte bis {group.Cutoff:dd.MM.yyyy}");
                });
            });
            column.Item().PaddingTop(3).Text("Legende: — bei Soll = kein Soll · — bei Ist-Zeiten = keine Buchung · Monatssaldo berücksichtigt genehmigte Abwesenheiten (z. B. Urlaub/Krankheit).").FontSize(6.5f);
        });
    }

    private static DateTime Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, Berlin).DateTime;
    private static string Duration(int seconds) { var duration = TimeSpan.FromSeconds(Math.Abs((long)seconds)); return $"{(int)duration.TotalHours:00}:{duration.Minutes:00}"; }
    private static string SignedDuration(int seconds) => $"{(seconds > 0 ? "+" : seconds < 0 ? "−" : "±")}{Duration(seconds)}";
    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
