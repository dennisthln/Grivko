import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'employee_repository.dart';
import '../../data/api_client.dart';

class EmployeeAttendanceScreen extends StatefulWidget {
  const EmployeeAttendanceScreen(
      {required this.id, required this.employeeName, super.key});

  final String id;
  final String employeeName;

  @override
  State<EmployeeAttendanceScreen> createState() =>
      _EmployeeAttendanceScreenState();
}

class _EmployeeAttendanceScreenState extends State<EmployeeAttendanceScreen> {
  late DateTime from;
  late DateTime to;
  Map<String, dynamic>? report;
  String? error;
  bool loading = true;

  @override
  void initState() {
    super.initState();
    final today = _day(DateTime.now());
    to = today;
    from = today.subtract(const Duration(days: 30));
    load();
  }

  Future<void> load() async {
    setState(() {
      loading = true;
      error = null;
    });
    try {
      final result = await EmployeeRepository(ApiClient())
          .attendanceDetails(widget.id, from: from, to: to);
      if (mounted) {
        setState(() {
          report = result;
          loading = false;
        });
      }
    } on DioException catch (exception) {
      if (mounted) {
        setState(() {
          error = exception.response?.statusCode == 403
              ? 'Die Arbeitszeitdaten sind für dein Konto nicht freigeschaltet.'
              : 'Anwesenheiten konnten nicht geladen werden.';
          loading = false;
        });
      }
    }
  }

  Future<void> chooseRange() async {
    final picked = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2020),
      lastDate: DateTime.now().add(const Duration(days: 365)),
      initialDateRange: DateTimeRange(start: from, end: to),
    );
    if (picked != null) {
      setState(() {
        from = picked.start;
        to = picked.end;
      });
      await load();
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          title: Text(widget.employeeName),
          actions: [
            IconButton(
                onPressed: chooseRange,
                icon: const Icon(Icons.filter_alt_outlined)),
            IconButton(onPressed: load, icon: const Icon(Icons.refresh)),
          ],
        ),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : error != null
                ? Center(child: Text(error!))
                : RefreshIndicator(
                    onRefresh: load,
                    child: ListView(
                      padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
                      children: [
                        _rangeCard(),
                        const SizedBox(height: 12),
                        _summaryCard(),
                        const SizedBox(height: 18),
                        const Text('TAGESVERLAUF',
                            style: TextStyle(
                                fontSize: 11,
                                letterSpacing: 1.3,
                                fontWeight: FontWeight.w800,
                                color: Colors.black45)),
                        const SizedBox(height: 8),
                        ..._days().map(_dayCard),
                      ],
                    ),
                  ),
      );

  Widget _rangeCard() => Card(
        child: ListTile(
          leading: const Icon(Icons.date_range_outlined),
          title: const Text('Ausgewählter Zeitraum',
              style: TextStyle(fontWeight: FontWeight.w800)),
          subtitle: Text('${_date(from)} – ${_date(to)}'),
          trailing: const Icon(Icons.tune),
          onTap: chooseRange,
        ),
      );

  Widget _summaryCard() {
    final summary = _summary();
    final net = _seconds(summary?['netSeconds']);
    final gross = _seconds(summary?['grossSeconds']);
    final breaks = _seconds(summary?['breakSeconds']);
    return Card(
      color: const Color(0xff6557e8),
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          const Text('Zusammenfassung',
              style: TextStyle(color: Colors.white70)),
          const SizedBox(height: 12),
          Text(_duration(net),
              style: const TextStyle(
                  color: Colors.white,
                  fontSize: 28,
                  fontWeight: FontWeight.w900)),
          const Text('Nettoarbeitszeit',
              style: TextStyle(color: Colors.white70)),
          const SizedBox(height: 16),
          Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: [
            _metric('Tage', '${summary?['days'] ?? 0}'),
            _metric('Brutto', _duration(gross)),
            _metric('Pausen', _duration(breaks)),
            _metric('Einträge', '${_entries().length}'),
          ]),
        ]),
      ),
    );
  }

  Widget _metric(String label, String value) => Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(value,
              style: const TextStyle(
                  color: Colors.white, fontWeight: FontWeight.w800)),
          Text(label,
              style: const TextStyle(color: Colors.white70, fontSize: 11)),
        ],
      );

  Widget _dayCard(_AttendanceDay day) {
    final net = day.entries
        .fold<int>(0, (total, entry) => total + _seconds(entry['netSeconds']));
    final open = day.entries.any((entry) => entry['endedAt'] == null);
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: ListTile(
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        leading: CircleAvatar(
          backgroundColor:
              day.entries.isEmpty ? Colors.black12 : const Color(0xffe5f8ed),
          foregroundColor:
              day.entries.isEmpty ? Colors.black45 : const Color(0xff16834b),
          child: Text('${day.date.day}'),
        ),
        title: Row(children: [
          Expanded(
              child: Text(_date(day.date),
                  style: const TextStyle(fontWeight: FontWeight.w800))),
          if (open) _statusBadge('Offen', true),
        ]),
        subtitle: Text(day.entries.isEmpty
            ? 'Keine Buchung'
            : '${day.entries.length} Buchung${day.entries.length == 1 ? '' : 'en'} · ${_duration(net)} netto'),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => Navigator.of(context).push(MaterialPageRoute(
            builder: (_) =>
                DailyAttendanceScreen(date: day.date, entries: day.entries))),
      ),
    );
  }

  Widget _statusBadge(String text, bool open) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
        decoration: BoxDecoration(
            color: (open ? Colors.orange : Colors.green).withAlpha(24),
            borderRadius: BorderRadius.circular(20)),
        child: Text(text,
            style: TextStyle(
                color: open ? Colors.orange.shade800 : Colors.green.shade700,
                fontSize: 11,
                fontWeight: FontWeight.w700)),
      );

  List<Map<String, dynamic>> _entries() =>
      (report?['entries'] as List?)
          ?.whereType<Map>()
          .map(Map<String, dynamic>.from)
          .toList() ??
      [];

  List<_AttendanceDay> _days() {
    final entries = _entries();
    final result = <_AttendanceDay>[];
    for (var date = _day(from);
        !date.isAfter(_day(to));
        date = date.add(const Duration(days: 1))) {
      result.add(_AttendanceDay(
          date,
          entries
              .where((entry) =>
                  _dateKey(_localDate(entry['startedAt'])) == _dateKey(date))
              .toList()));
    }
    return result.reversed.toList();
  }

  Map<String, dynamic>? _summary() {
    final values = report?['employees'] as List?;
    return values?.isNotEmpty == true
        ? Map<String, dynamic>.from(values!.first as Map)
        : null;
  }

  DateTime _localDate(dynamic value) =>
      DateTime.parse(value.toString()).toLocal();
  int _seconds(dynamic value) => (value as num?)?.toInt() ?? 0;
  DateTime _day(DateTime value) => DateTime(value.year, value.month, value.day);
  String _dateKey(DateTime value) =>
      '${value.year}-${value.month.toString().padLeft(2, '0')}-${value.day.toString().padLeft(2, '0')}';
  String _duration(int seconds) =>
      '${seconds ~/ 3600} h ${(seconds % 3600) ~/ 60} min';
  String _date(DateTime value) =>
      '${value.day.toString().padLeft(2, '0')}.${value.month.toString().padLeft(2, '0')}.${value.year}';
}

class _AttendanceDay {
  const _AttendanceDay(this.date, this.entries);
  final DateTime date;
  final List<Map<String, dynamic>> entries;
}

class DailyAttendanceScreen extends StatelessWidget {
  const DailyAttendanceScreen(
      {required this.date, required this.entries, super.key});

  final DateTime date;
  final List<Map<String, dynamic>> entries;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(_date(date))),
        body: ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
          children: [
            Card(
              color: const Color(0xff6557e8),
              child: Padding(
                padding: const EdgeInsets.all(18),
                child: Row(
                  children: [
                    const Icon(Icons.today, color: Colors.white, size: 30),
                    const SizedBox(width: 14),
                    Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(_weekday(date),
                            style: const TextStyle(
                                color: Colors.white70, fontSize: 12)),
                        const SizedBox(height: 3),
                        Text(
                            '${entries.length} Zeitbuchung${entries.length == 1 ? '' : 'en'}',
                            style: const TextStyle(
                                color: Colors.white,
                                fontSize: 18,
                                fontWeight: FontWeight.w800)),
                      ],
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 16),
            if (entries.isEmpty)
              const Card(
                child: Padding(
                  padding: EdgeInsets.all(24),
                  child:
                      Center(child: Text('Keine Arbeitszeit an diesem Tag.')),
                ),
              )
            else
              ...entries.map((entry) => _DailyEntryCard(entry: entry)),
          ],
        ),
      );

  static String _date(DateTime value) =>
      '${value.day.toString().padLeft(2, '0')}.${value.month.toString().padLeft(2, '0')}.${value.year}';
  static String _weekday(DateTime value) {
    const names = [
      'Montag',
      'Dienstag',
      'Mittwoch',
      'Donnerstag',
      'Freitag',
      'Samstag',
      'Sonntag'
    ];
    return '${names[value.weekday - 1]}, ${_date(value)}';
  }
}

class _DailyEntryCard extends StatelessWidget {
  const _DailyEntryCard({required this.entry});
  final Map<String, dynamic> entry;

  @override
  Widget build(BuildContext context) {
    final started = DateTime.parse(entry['startedAt'].toString()).toLocal();
    final ended = entry['endedAt'] == null
        ? null
        : DateTime.parse(entry['endedAt'].toString()).toLocal();
    final breaks = (entry['breaks'] as List?)?.cast<Map>() ?? const [];
    final open = ended == null;
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: [
            Text(
                '${_time(started)} – ${ended == null ? 'läuft' : _time(ended)}',
                style:
                    const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
            _badge(open),
          ]),
          const SizedBox(height: 14),
          _line(Icons.timer_outlined, 'Nettozeit',
              _duration(entry['netSeconds'])),
          _line(Icons.hourglass_empty, 'Bruttozeit',
              _duration(entry['grossSeconds'])),
          _line(Icons.free_breakfast_outlined, 'Pausen',
              _duration(entry['breakSeconds'])),
          if (breaks.isNotEmpty) ...[
            const Divider(height: 22),
            Text('Pausenintervalle',
                style: TextStyle(fontWeight: FontWeight.w700)),
            const SizedBox(height: 6),
            ...breaks.map((item) => Text(
                '${_time(_local(item['startedAt']))} – ${item['endedAt'] == null ? 'offen' : _time(_local(item['endedAt']))}',
                style: const TextStyle(color: Colors.black54))),
          ],
          const SizedBox(height: 10),
          Text('Quelle: ${entry['source'] ?? 'Manuell'}',
              style: const TextStyle(color: Colors.black45, fontSize: 11)),
        ]),
      ),
    );
  }

  Widget _line(IconData icon, String label, String value) => Padding(
        padding: const EdgeInsets.only(bottom: 8),
        child: Row(children: [
          Icon(icon, size: 18, color: Colors.black45),
          const SizedBox(width: 8),
          Expanded(child: Text(label)),
          Text(value, style: const TextStyle(fontWeight: FontWeight.w700)),
        ]),
      );
  Widget _badge(bool open) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
        decoration: BoxDecoration(
            color: (open ? Colors.orange : Colors.green).withAlpha(24),
            borderRadius: BorderRadius.circular(20)),
        child: Text(open ? 'Offen' : 'Abgeschlossen',
            style: TextStyle(
                color: open ? Colors.orange.shade800 : Colors.green.shade700,
                fontSize: 11,
                fontWeight: FontWeight.w700)),
      );
  static DateTime _local(dynamic value) =>
      DateTime.parse(value.toString()).toLocal();
  static String _duration(dynamic value) {
    final seconds = (value as num?)?.toInt() ?? 0;
    return '${seconds ~/ 3600} h ${(seconds % 3600) ~/ 60} min';
  }

  static String _time(DateTime value) =>
      '${value.hour.toString().padLeft(2, '0')}:${value.minute.toString().padLeft(2, '0')}';
}
