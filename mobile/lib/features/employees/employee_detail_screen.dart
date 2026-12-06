import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'employee_repository.dart';
import 'employee_attendance_screen.dart';
import '../auth/auth_controller.dart';

class EmployeeDetailScreen extends ConsumerStatefulWidget {
  const EmployeeDetailScreen({required this.id, super.key});

  final String id;

  @override
  ConsumerState<EmployeeDetailScreen> createState() =>
      _EmployeeDetailScreenState();
}

class _EmployeeDetailScreenState extends ConsumerState<EmployeeDetailScreen> {
  EmployeeDetail? employee;
  Map<String, dynamic>? report;
  String? error;
  bool loading = true;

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
    final repository = EmployeeRepository(ref.read(apiClientProvider));
    try {
      final result = await repository.employee(widget.id);
      Map<String, dynamic>? reportResult;
      try {
        reportResult = await repository.attendanceDetails(widget.id);
      } on DioException {
        // Stammdaten bleiben sichtbar, auch wenn Arbeitszeitdaten nicht
        // freigegeben sind.
      }
      if (mounted) {
        setState(() {
          employee = result;
          report = reportResult;
          loading = false;
        });
      }
    } on DioException catch (exception) {
      if (mounted) {
        setState(() {
          error = exception.response?.statusCode == 403
              ? 'Dir fehlt die Berechtigung für dieses Mitarbeiterprofil.'
              : 'Mitarbeiterprofil konnte nicht geladen werden.';
          loading = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final current = employee;
    return Scaffold(
      appBar: AppBar(title: const Text('Mitarbeiterdetails')),
      body: loading
          ? const Center(child: CircularProgressIndicator())
          : error != null
              ? Center(child: Text(error!))
              : RefreshIndicator(
                  onRefresh: load,
                  child: ListView(
                    padding: const EdgeInsets.all(16),
                    children: [
                      _profile(current!),
                      const SizedBox(height: 12),
                      _employment(current),
                      const SizedBox(height: 12),
                      _attendance(),
                      const SizedBox(height: 8),
                      Card(
                        child: ListTile(
                          leading: const Icon(Icons.schedule_outlined),
                          title: const Text('Alle Anwesenheiten'),
                          subtitle: const Text(
                              'Tage, Uhrzeiten, Pausen und Nettozeiten'),
                          trailing: const Icon(Icons.chevron_right),
                          onTap: () =>
                              Navigator.of(context).push(MaterialPageRoute(
                            builder: (_) => EmployeeAttendanceScreen(
                                id: current.id, employeeName: current.fullName),
                          )),
                        ),
                      ),
                    ],
                  ),
                ),
    );
  }

  Widget _profile(EmployeeDetail value) => Card(
        child: ListTile(
          contentPadding: const EdgeInsets.all(18),
          leading: CircleAvatar(
            radius: 27,
            child: Text(value.firstName.isEmpty
                ? '?'
                : value.firstName.substring(0, 1).toUpperCase()),
          ),
          title: Text(value.fullName,
              style: const TextStyle(fontWeight: FontWeight.w800)),
          subtitle: Text(value.jobTitle?.isNotEmpty == true
              ? value.jobTitle!
              : 'Mitarbeiter'),
        ),
      );

  Widget _employment(EmployeeDetail value) => Card(
        child: Padding(
          padding: const EdgeInsets.all(18),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Text('Beschäftigung',
                  style: TextStyle(fontWeight: FontWeight.w800)),
              const SizedBox(height: 14),
              _row('Personalnummer', value.employeeNumber),
              _row('Telefon',
                  value.phone?.isNotEmpty == true ? value.phone! : '—'),
              _row('Wochenstunden', '${value.weeklyTargetHours} h'),
              _row('Status', value.status),
            ],
          ),
        ),
      );

  Widget _attendance() {
    final entries = (report?['entries'] as List?)?.length ?? 0;
    final summaries = report?['employees'] as List?;
    final summary = summaries?.isNotEmpty == true
        ? summaries!.first as Map<String, dynamic>
        : null;
    final netSeconds = (summary?['netSeconds'] as num?)?.toInt() ?? 0;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Text('Arbeitszeiten',
                style: TextStyle(fontWeight: FontWeight.w800)),
            const SizedBox(height: 14),
            _row('Netto im Zeitraum',
                '${netSeconds ~/ 3600} h ${(netSeconds % 3600) ~/ 60} min'),
            _row('Arbeitstage', '${summary?['days'] ?? 0}'),
            _row('Einträge', '$entries'),
            if (report == null)
              const Padding(
                padding: EdgeInsets.only(top: 10),
                child: Text('Arbeitszeitdetails sind nicht freigeschaltet.'),
              ),
          ],
        ),
      ),
    );
  }

  Widget _row(String label, String value) => Padding(
        padding: const EdgeInsets.only(bottom: 10),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Text(label),
            Text(value, style: const TextStyle(fontWeight: FontWeight.w700))
          ],
        ),
      );
}
