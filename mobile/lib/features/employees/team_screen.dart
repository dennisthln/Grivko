import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:dio/dio.dart';
import '../auth/auth_controller.dart';
import 'employee_repository.dart';
import 'employee_detail_screen.dart';

final employeeRepositoryProvider = Provider<EmployeeRepository>(
    (ref) => EmployeeRepository(ref.read(apiClientProvider)));

class TeamScreen extends ConsumerStatefulWidget {
  const TeamScreen({super.key});

  @override
  ConsumerState<TeamScreen> createState() => _TeamScreenState();
}

class _TeamScreenState extends ConsumerState<TeamScreen> {
  List<EmployeeSummary> employees = [];
  Map<String, EmployeePresence> presence = {};
  bool loading = true;
  bool onlyPresent = false;
  String search = '';
  Object? error;
  String? presenceMessage;

  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    setState(() {
      loading = true;
      error = null;
      presenceMessage = null;
    });

    final repository = ref.read(employeeRepositoryProvider);
    try {
      // Die Mitarbeiterliste und die Live-Anwesenheit haben getrennte
      // Berechtigungen. Ein fehlender Anwesenheitszugriff darf die Liste
      // nicht unbrauchbar machen.
      final employeeResult = await repository.employees();
      Map<String, EmployeePresence> presenceResult = {};
      String? presenceError;
      try {
        presenceResult = await repository.livePresence();
      } on DioException catch (exception) {
        if (exception.response?.statusCode == 403) {
          presenceError =
              'Live-Anwesenheit ist für dein Konto nicht freigeschaltet.';
        } else {
          presenceError = 'Live-Anwesenheit konnte nicht geladen werden.';
        }
      }
      if (mounted) {
        setState(() {
          employees = employeeResult;
          presence = presenceResult;
          presenceMessage = presenceError;
          loading = false;
        });
      }
    } on DioException catch (exception) {
      if (mounted) {
        setState(() {
          error = exception.response?.statusCode == 403
              ? 'Dir fehlt die Berechtigung zum Anzeigen der Mitarbeiter.'
              : 'Mitarbeiter konnten nicht geladen werden.';
          loading = false;
        });
      }
    } catch (exception) {
      if (mounted) {
        setState(() {
          error = 'Mitarbeiter konnten nicht geladen werden.';
          loading = false;
        });
      }
    }
  }

  List<EmployeeSummary> get filtered {
    final term = search.trim().toLowerCase();
    return employees.where((employee) {
      final matchesSearch = term.isEmpty ||
          employee.fullName.toLowerCase().contains(term) ||
          employee.employeeNumber.toLowerCase().contains(term) ||
          (employee.jobTitle ?? '').toLowerCase().contains(term);
      final matchesPresence = !onlyPresent || presence.containsKey(employee.id);
      return matchesSearch && matchesPresence;
    }).toList();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          title: const Text('Mitarbeiter'),
          actions: [
            IconButton(onPressed: load, icon: const Icon(Icons.refresh)),
          ],
        ),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : error != null
                ? Center(
                    child: TextButton(
                        onPressed: load,
                        child: const Text('Mitarbeiter erneut laden')))
                : RefreshIndicator(
                    onRefresh: load,
                    child: ListView(
                      padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
                      children: [
                        _summaryCard(),
                        if (presenceMessage != null) ...[
                          const SizedBox(height: 8),
                          Card(
                            color: Colors.orange.shade50,
                            child: Padding(
                              padding: const EdgeInsets.all(14),
                              child: Text(presenceMessage!),
                            ),
                          ),
                        ],
                        const SizedBox(height: 16),
                        TextField(
                          onChanged: (value) => setState(() => search = value),
                          decoration: InputDecoration(
                            hintText: 'Mitarbeiter suchen…',
                            prefixIcon: const Icon(Icons.search),
                            suffixIcon: search.isEmpty
                                ? null
                                : IconButton(
                                    onPressed: () =>
                                        setState(() => search = ''),
                                    icon: const Icon(Icons.clear)),
                          ),
                        ),
                        const SizedBox(height: 10),
                        Row(
                          children: [
                            FilterChip(
                              label: const Text('Alle'),
                              selected: !onlyPresent,
                              onSelected: (_) =>
                                  setState(() => onlyPresent = false),
                            ),
                            const SizedBox(width: 8),
                            FilterChip(
                              label: Text('Anwesend (${presence.length})'),
                              selected: onlyPresent,
                              onSelected: (_) =>
                                  setState(() => onlyPresent = true),
                            ),
                          ],
                        ),
                        const SizedBox(height: 8),
                        if (filtered.isEmpty)
                          const Card(
                              child: Padding(
                                  padding: EdgeInsets.all(20),
                                  child: Text('Keine Mitarbeiter gefunden.')))
                        else
                          ...filtered.map(_employeeCard),
                      ],
                    ),
                  ),
      );

  Widget _summaryCard() => Card(
        color: const Color(0xff6557e8),
        child: Padding(
          padding: const EdgeInsets.all(18),
          child: Row(
            children: [
              const Icon(Icons.groups_rounded, color: Colors.white, size: 34),
              const SizedBox(width: 14),
              Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text('${presence.length} von ${employees.length} anwesend',
                      style: const TextStyle(
                          color: Colors.white,
                          fontSize: 18,
                          fontWeight: FontWeight.w800)),
                  const SizedBox(height: 3),
                  const Text('Live-Status der Werkstatt',
                      style: TextStyle(color: Colors.white70)),
                ],
              ),
            ],
          ),
        ),
      );

  Widget _employeeCard(EmployeeSummary employee) {
    final current = presence[employee.id];
    final isOnBreak = current?.state == 'on_break';
    return Card(
      margin: const EdgeInsets.only(bottom: 9),
      child: ListTile(
        onTap: () => Navigator.of(context).push(MaterialPageRoute(
          builder: (_) => EmployeeDetailScreen(id: employee.id),
        )),
        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 5),
        leading: CircleAvatar(
          backgroundColor:
              current == null ? Colors.grey.shade200 : const Color(0xffe5f8ed),
          foregroundColor:
              current == null ? Colors.grey.shade600 : const Color(0xff16834b),
          child: Text(employee.firstName.isNotEmpty
              ? employee.firstName.substring(0, 1).toUpperCase()
              : '?'),
        ),
        title: Text(employee.fullName,
            style: const TextStyle(fontWeight: FontWeight.w800)),
        subtitle: Text([
          if (employee.jobTitle?.isNotEmpty == true) employee.jobTitle!,
          employee.employeeNumber,
          current == null
              ? 'Nicht eingestempelt'
              : isOnBreak
                  ? 'In Pause'
                  : 'Anwesend seit ${_time(current.clockInAt)}',
        ].join(' · ')),
        trailing: Icon(Icons.circle,
            size: 12,
            color: current == null
                ? Colors.grey
                : isOnBreak
                    ? Colors.orange
                    : Colors.green),
      ),
    );
  }

  String _time(DateTime value) =>
      '${value.hour.toString().padLeft(2, '0')}:${value.minute.toString().padLeft(2, '0')}';
}
