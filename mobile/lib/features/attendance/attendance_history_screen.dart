import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'attendance_controller.dart';

class AttendanceHistoryScreen extends ConsumerStatefulWidget {
  const AttendanceHistoryScreen({super.key});

  @override
  ConsumerState<AttendanceHistoryScreen> createState() =>
      _AttendanceHistoryScreenState();
}

class _AttendanceHistoryScreenState
    extends ConsumerState<AttendanceHistoryScreen> {
  bool canManage = false;

  @override
  void initState() {
    super.initState();
    Future<void>(() async {
      try {
        final allowed =
            await ref.read(attendanceRepositoryProvider).canManage();
        if (mounted) setState(() => canManage = allowed);
      } catch (_) {}
    });
  }

  String duration(int seconds) =>
      '${seconds ~/ 3600}h ${((seconds % 3600) ~/ 60).toString().padLeft(2, '0')}m';

  String date(String value) {
    final d = DateTime.parse(value).toLocal();
    return '${d.day.toString().padLeft(2, '0')}.${d.month.toString().padLeft(2, '0')}.${d.year}';
  }

  String time(String value) {
    final d = DateTime.parse(value).toLocal();
    return '${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')}';
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Arbeitszeit')),
      body: ref.watch(attendanceProvider).when(
            loading: () => const Center(child: CircularProgressIndicator()),
            error: (error, _) => Center(
                child: Text('Arbeitszeit konnte nicht geladen werden.\n$error',
                    textAlign: TextAlign.center)),
            data: (data) => RefreshIndicator(
              onRefresh: () => ref.read(attendanceProvider.notifier).load(),
              child: ListView(padding: const EdgeInsets.all(20), children: [
                Card(
                    child: Padding(
                        padding: const EdgeInsets.all(18),
                        child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              const Text('DIESER MONAT',
                                  style: TextStyle(
                                      fontSize: 11,
                                      letterSpacing: 1.3,
                                      color: Colors.black45,
                                      fontWeight: FontWeight.bold)),
                              const SizedBox(height: 8),
                              Text(
                                  duration(
                                      (data.summary['monthNetSeconds'] as num?)
                                              ?.toInt() ??
                                          0),
                                  style: const TextStyle(
                                      fontSize: 30,
                                      fontWeight: FontWeight.w800)),
                              Text(
                                  'Heute: ${duration((data.summary['todayNetSeconds'] as num?)?.toInt() ?? 0)}',
                                  style: const TextStyle(color: Colors.black54))
                            ]))),
                const SizedBox(height: 24),
                const Text('VERLAUF',
                    style: TextStyle(
                        fontSize: 11,
                        letterSpacing: 1.5,
                        fontWeight: FontWeight.bold,
                        color: Colors.black45)),
                const SizedBox(height: 8),
                ...data.history.map((entry) => _entry(context, entry)),
              ]),
            ),
          ),
    );
  }

  Widget _entry(BuildContext context, Map<String, dynamic> entry) => Card(
        child: ListTile(
          title: Text(date(entry['startedAt'] as String),
              style: const TextStyle(fontWeight: FontWeight.bold)),
          subtitle: Text(
              '${time(entry['startedAt'] as String)} – ${entry['endedAt'] == null ? 'offen' : time(entry['endedAt'] as String)}\nPausen: ${duration((entry['breakSeconds'] as num).toInt())}'),
          trailing: canManage
              ? IconButton(
                  tooltip: 'Arbeitszeit bearbeiten',
                  icon: const Icon(Icons.edit_outlined),
                  onPressed: () => _editEntry(context, entry),
                )
              : Text(duration((entry['netSeconds'] as num).toInt()),
                  style: const TextStyle(
                      fontWeight: FontWeight.bold, color: Color(0xff146f73))),
        ),
      );

  Future<DateTime?> _pickDateTime(
      BuildContext context, DateTime initial) async {
    final pickedDate = await showDatePicker(
        context: context,
        initialDate: initial,
        firstDate: DateTime(2020),
        lastDate: DateTime.now().add(const Duration(days: 1)));
    if (pickedDate == null || !context.mounted) return null;
    final pickedTime = await showTimePicker(
        context: context, initialTime: TimeOfDay.fromDateTime(initial));
    if (pickedTime == null) return null;
    return DateTime(pickedDate.year, pickedDate.month, pickedDate.day,
        pickedTime.hour, pickedTime.minute);
  }

  Future<void> _editEntry(
      BuildContext context, Map<String, dynamic> entry) async {
    var started = DateTime.parse(entry['startedAt'] as String).toLocal();
    var ended = entry['endedAt'] == null
        ? null
        : DateTime.parse(entry['endedAt'] as String).toLocal();
    final reason = TextEditingController();
    final saved = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => StatefulBuilder(
        builder: (context, setDialogState) => AlertDialog(
          title: const Text('Arbeitszeit bearbeiten'),
          content: SingleChildScrollView(
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Beginn'),
                  subtitle: Text(
                      '${date(started.toIso8601String())} ${time(started.toIso8601String())}'),
                  trailing: const Icon(Icons.edit_calendar_outlined),
                  onTap: () async {
                    final value = await _pickDateTime(context, started);
                    if (value != null) setDialogState(() => started = value);
                  }),
              ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Ende'),
                  subtitle: Text(ended == null
                      ? 'Offen'
                      : '${date(ended!.toIso8601String())} ${time(ended!.toIso8601String())}'),
                  trailing: const Icon(Icons.edit_calendar_outlined),
                  onTap: () async {
                    final value =
                        await _pickDateTime(context, ended ?? started);
                    if (value != null) setDialogState(() => ended = value);
                  }),
              TextField(
                  controller: reason,
                  decoration: const InputDecoration(
                      labelText: 'Begründung',
                      hintText: 'z. B. Stempeluhr-Ausfall')),
            ]),
          ),
          actions: [
            TextButton(
                onPressed: () => Navigator.pop(dialogContext, false),
                child: const Text('Abbrechen')),
            FilledButton(
                onPressed: () => Navigator.pop(dialogContext, true),
                child: const Text('Speichern')),
          ],
        ),
      ),
    );
    if (saved != true || !mounted) {
      reason.dispose();
      return;
    }
    if (reason.text.trim().length < 3 ||
        (ended != null && !started.isBefore(ended!))) {
      reason.dispose();
      ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Bitte Zeiten und Begründung prüfen.')));
      return;
    }
    try {
      await ref.read(attendanceRepositoryProvider).correct(
            id: entry['id'].toString(),
            startedAt: started,
            endedAt: ended,
            reason: reason.text,
            breaks: (entry['breaks'] as List? ?? const []).map((item) {
              final value = Map<String, dynamic>.from(item as Map);
              return {
                'startedAt': DateTime.parse(value['startedAt'] as String)
                    .toUtc()
                    .toIso8601String(),
                'endedAt': DateTime.parse(value['endedAt'] as String)
                    .toUtc()
                    .toIso8601String(),
              };
            }).toList(),
          );
      await ref.read(attendanceProvider.notifier).load();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(content: Text('Arbeitszeit korrigiert.')));
      }
    } catch (error) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
            SnackBar(content: Text('Korrektur fehlgeschlagen: $error')));
      }
    } finally {
      reason.dispose();
    }
  }
}
