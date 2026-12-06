import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../auth/auth_controller.dart';
import 'productivity_repository.dart';

final productivityRepositoryProvider = Provider<ProductivityRepository>(
    (ref) => ProductivityRepository(ref.read(apiClientProvider)));

class CalendarScreen extends ConsumerStatefulWidget {
  const CalendarScreen({super.key});
  @override
  ConsumerState<CalendarScreen> createState() => _CalendarScreenState();
}

class _CalendarScreenState extends ConsumerState<CalendarScreen> {
  DateTime selected = DateTime.now();
  List<Map<String, dynamic>> events = [];
  bool loading = true;
  Object? error;
  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    setState(() {
      loading = true;
      error = null;
    });
    try {
      final start = DateTime(selected.year, selected.month, 1);
      final end = DateTime(selected.year, selected.month + 1, 1);
      final repository = ref.read(productivityRepositoryProvider);
      final result = await Future.wait([
        repository.appointments(start, end),
        repository.workOrdersCalendar(start, end),
      ]);
      if (mounted) {
        setState(() {
          events = [
            ...result[0],
            ...result[1].map((order) => {
                  ...order,
                  'kind': 'work_order',
                  'startsAt': order['scheduledStart'] ?? order['dueAt'],
                  'endsAt': order['dueAt'] ?? order['scheduledStart'],
                  'eventType': 'Arbeitsauftrag',
                }),
          ];
          events.sort((a, b) =>
              (DateTime.tryParse(a['startsAt']?.toString() ?? '') ??
                      DateTime(2100))
                  .compareTo(
                      DateTime.tryParse(b['startsAt']?.toString() ?? '') ??
                          DateTime(2100)));
          loading = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          error = e;
          loading = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Kalender'), actions: [
          IconButton(onPressed: load, icon: const Icon(Icons.refresh))
        ]),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : error != null
                ? _Error(onRetry: load)
                : RefreshIndicator(onRefresh: load, child: _body()),
      );
  Widget _body() {
    final days = List.generate(
        DateUtils.getDaysInMonth(selected.year, selected.month),
        (index) => DateTime(selected.year, selected.month, index + 1));
    final selectedEvents = events.where((event) {
      final date =
          DateTime.tryParse(event['startsAt']?.toString() ?? '')?.toLocal();
      return date != null && DateUtils.isSameDay(date, selected);
    }).toList();
    return ListView(
        padding: const EdgeInsets.fromLTRB(16, 10, 16, 30),
        children: [
          Row(children: [
            IconButton(
                onPressed: () {
                  setState(() => selected =
                      DateTime(selected.year, selected.month - 1, 1));
                  load();
                },
                icon: const Icon(Icons.chevron_left)),
            Expanded(
                child: Text('${_month(selected.month)} ${selected.year}',
                    textAlign: TextAlign.center,
                    style: const TextStyle(
                        fontSize: 18, fontWeight: FontWeight.w800))),
            IconButton(
                onPressed: () {
                  setState(() => selected =
                      DateTime(selected.year, selected.month + 1, 1));
                  load();
                },
                icon: const Icon(Icons.chevron_right))
          ]),
          const SizedBox(height: 8),
          SizedBox(
              height: 78,
              child: ListView.separated(
                  scrollDirection: Axis.horizontal,
                  itemCount: days.length,
                  separatorBuilder: (_, __) => const SizedBox(width: 8),
                  itemBuilder: (_, index) {
                    final day = days[index];
                    final active = DateUtils.isSameDay(day, selected);
                    return GestureDetector(
                        onTap: () => setState(() => selected = day),
                        child: AnimatedContainer(
                            duration: const Duration(milliseconds: 180),
                            width: 52,
                            padding: const EdgeInsets.symmetric(vertical: 9),
                            decoration: BoxDecoration(
                                color: active
                                    ? const Color(0xff6557e8)
                                    : Colors.white,
                                borderRadius: BorderRadius.circular(16),
                                border: Border.all(
                                    color: active
                                        ? const Color(0xff6557e8)
                                        : const Color(0xffdde5e6))),
                            child: Column(
                                mainAxisAlignment: MainAxisAlignment.center,
                                children: [
                                  Text(_weekday(day.weekday),
                                      style: TextStyle(
                                          fontSize: 11,
                                          color: active
                                              ? Colors.white70
                                              : Colors.black45)),
                                  const SizedBox(height: 4),
                                  Text('${day.day}',
                                      style: TextStyle(
                                          fontWeight: FontWeight.w800,
                                          color: active
                                              ? Colors.white
                                              : Colors.black87))
                                ])));
                  })),
          const SizedBox(height: 24),
          Text('${selected.day}. ${_month(selected.month)}',
              style:
                  const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
          const SizedBox(height: 10),
          if (selectedEvents.isEmpty)
            const _Empty(
                icon: Icons.event_available,
                title: 'Keine Termine',
                subtitle: 'Für diesen Tag ist nichts geplant.')
          else
            ...selectedEvents.map(_eventCard),
        ]);
  }

  Widget _eventCard(Map<String, dynamic> event) {
    final start =
        DateTime.tryParse(event['startsAt']?.toString() ?? '')?.toLocal();
    final end = DateTime.tryParse(event['endsAt']?.toString() ?? '')?.toLocal();
    final details =
        '${_time(start)} – ${_time(end)}${event['description'] == null ? '' : '\n${event['description']}'}';
    return Card(
        margin: const EdgeInsets.only(bottom: 10),
        child: ListTile(
            contentPadding: const EdgeInsets.all(12),
            leading: Container(
                width: 48,
                height: 48,
                decoration: BoxDecoration(
                    color: const Color(0xffeceaff),
                    borderRadius: BorderRadius.circular(14)),
                child: const Icon(Icons.event, color: Color(0xff6557e8))),
            title: Text(event['title']?.toString() ?? 'Termin',
                style: const TextStyle(fontWeight: FontWeight.w800)),
            subtitle: Padding(
                padding: const EdgeInsets.only(top: 5),
                child: Text(
                    '${event['kind'] == 'work_order' ? 'Arbeitsauftrag' : event['eventType'] ?? 'Termin'}\n$details'))));
  }

  String _time(DateTime? date) => date == null
      ? '—'
      : '${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}';
  String _month(int value) => const [
        'Januar',
        'Februar',
        'März',
        'April',
        'Mai',
        'Juni',
        'Juli',
        'August',
        'September',
        'Oktober',
        'November',
        'Dezember'
      ][value - 1];
  String _weekday(int value) =>
      const ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'][value - 1];
}

class _Empty extends StatelessWidget {
  const _Empty(
      {required this.icon, required this.title, required this.subtitle});
  final IconData icon;
  final String title;
  final String subtitle;
  @override
  Widget build(BuildContext context) => Padding(
      padding: const EdgeInsets.only(top: 70),
      child: Column(children: [
        Icon(icon, size: 54, color: Colors.black26),
        const SizedBox(height: 12),
        Text(title, style: const TextStyle(fontWeight: FontWeight.w800)),
        const SizedBox(height: 4),
        Text(subtitle, style: const TextStyle(color: Colors.black54))
      ]));
}

class _Error extends StatelessWidget {
  const _Error({required this.onRetry});
  final VoidCallback onRetry;
  @override
  Widget build(BuildContext context) => Center(
      child: TextButton(
          onPressed: onRetry, child: const Text('Kalender erneut laden')));
}
