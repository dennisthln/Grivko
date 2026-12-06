import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../features/auth/auth_controller.dart';
import '../features/attendance/attendance_controller.dart';
import '../features/attendance/attendance_history_screen.dart';
import '../features/work_orders/work_order_detail_screen.dart';
import '../features/work_orders/work_order_controller.dart';
import '../features/work_orders/work_order_edit_screen.dart';
import '../features/work_orders/quality_control_screen.dart';
import '../features/work_orders/work_order_pdf_screen.dart';
import '../features/work_orders/vehicle_reception_screen.dart';
import '../features/work_orders/work_orders_screen.dart';
import '../features/productivity/calendar_screen.dart';
import '../features/productivity/notifications_screen.dart';
import '../features/productivity/tasks_screen.dart';
import '../features/app_update/app_update_banner.dart';
import '../features/app_update/app_update_controller.dart';
import '../features/employees/team_screen.dart';
import '../features/inventory/inventory_screen.dart';
import '../features/ai_vehicle_intake/ai_vehicle_intake_screen.dart';
import '../features/vehicles/vehicle_registration_scan_screen.dart';
import 'bottom_navigation.dart';

class WorkshopApp extends StatelessWidget {
  const WorkshopApp({super.key});
  @override
  Widget build(BuildContext context) => MaterialApp.router(
        title: 'WerkstattOS',
        theme: ThemeData(
            useMaterial3: true,
            colorSchemeSeed: const Color(0xff6557e8),
            scaffoldBackgroundColor: const Color(0xfff7f7ff),
            appBarTheme: const AppBarTheme(
                centerTitle: false,
                elevation: 0,
                backgroundColor: Color(0xfff7f7ff)),
            cardTheme: CardThemeData(
                elevation: 0,
                margin: EdgeInsets.zero,
                shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.all(Radius.circular(16)))),
            inputDecorationTheme: const InputDecorationTheme(
                filled: true,
                fillColor: Colors.white,
                border: OutlineInputBorder(
                    borderSide: BorderSide.none,
                    borderRadius: BorderRadius.all(Radius.circular(14))),
                enabledBorder: OutlineInputBorder(
                    borderSide: BorderSide.none,
                    borderRadius: BorderRadius.all(Radius.circular(14)))),
            navigationBarTheme: const NavigationBarThemeData(
                height: 76,
                backgroundColor: Colors.white,
                indicatorColor: Color(0xffe8e5ff))),
        routerConfig: GoRouter(routes: [
          GoRoute(
              path: '/work-orders/:id/pdf',
              builder: (_, state) => WorkOrderPdfScreen(
                  id: state.pathParameters['id']!,
                  title: state.uri.queryParameters['title'])),
          ShellRoute(
            builder: (_, state, child) =>
                AppShell(location: state.uri.path, child: child),
            routes: [
              GoRoute(path: '/', builder: (_, __) => const AuthGate()),
              GoRoute(
                  path: '/attendance/history',
                  builder: (_, __) => const AttendanceHistoryScreen()),
              GoRoute(
                  path: '/work-orders',
                  builder: (_, __) => const WorkOrdersScreen()),
              GoRoute(
                  path: '/ai-vehicle-intake',
                  builder: (_, __) => const AiVehicleIntakeScreen()),
              GoRoute(
                  path: '/vehicles/registration-scan',
                  builder: (_, state) => VehicleRegistrationScanScreen(
                      orderId: state.uri.queryParameters['orderId'])),
              GoRoute(
                  path: '/work-orders/:id/registration-scan',
                  builder: (_, state) => VehicleRegistrationScanScreen(
                      orderId: state.pathParameters['id'])),
              GoRoute(
                  path: '/work-orders/:id',
                  builder: (_, state) =>
                      WorkOrderDetailScreen(id: state.pathParameters['id']!)),
              GoRoute(
                  path: '/work-orders/:id/edit',
                  builder: (_, state) =>
                      WorkOrderEditScreen(id: state.pathParameters['id']!)),
              GoRoute(
                  path: '/work-orders/:id/reception',
                  builder: (_, state) =>
                      VehicleReceptionScreen(id: state.pathParameters['id']!)),
              GoRoute(
                  path: '/work-orders/:id/quality-control',
                  builder: (_, state) =>
                      QualityControlScreen(id: state.pathParameters['id']!)),
              GoRoute(
                  path: '/calendar',
                  builder: (_, __) => const CalendarScreen()),
              GoRoute(path: '/tasks', builder: (_, __) => const TasksScreen()),
              GoRoute(path: '/team', builder: (_, __) => const TeamScreen()),
              GoRoute(
                  path: '/inventory',
                  builder: (_, __) => const InventoryScreen()),
              GoRoute(
                  path: '/notifications',
                  builder: (_, __) => const NotificationsScreen()),
            ],
          ),
        ]),
      );
}

class AppShell extends ConsumerWidget {
  const AppShell({required this.location, required this.child, super.key});

  final String location;
  final Widget child;

  int get currentIndex {
    if (location.startsWith('/calendar')) return 1;
    if (location.startsWith('/work-orders')) return 2;
    if (location.startsWith('/tasks') ||
        location.startsWith('/team') ||
        location.startsWith('/inventory') ||
        location.startsWith('/notifications')) {
      return 3;
    }
    return 0;
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final authenticated = ref.watch(authControllerProvider).authenticated;
    return Scaffold(
      body: child,
      bottomNavigationBar: authenticated
          ? WorkshopBottomNavigation(currentIndex: currentIndex)
          : null,
    );
  }
}

class AuthGate extends ConsumerWidget {
  const AuthGate({super.key});
  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider);
    if (auth.initializing) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    return auth.authenticated
        ? const HomeScreen()
        : LoginScreen(error: auth.error);
  }
}

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key, this.error});
  final String? error;
  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final email = TextEditingController();
  final password = TextEditingController();
  @override
  void dispose() {
    email.dispose();
    password.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        body: Center(
            child: SingleChildScrollView(
                padding: const EdgeInsets.all(28),
                child: ConstrainedBox(
                    constraints: const BoxConstraints(maxWidth: 420),
                    child: Card(
                        child: Padding(
                            padding: const EdgeInsets.all(24),
                            child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  const Text('WerkstattOS',
                                      style: TextStyle(
                                          fontSize: 24,
                                          fontWeight: FontWeight.w800)),
                                  const SizedBox(height: 8),
                                  const Text('Für deine Arbeitszeit anmelden.'),
                                  const SizedBox(height: 24),
                                  TextField(
                                      controller: email,
                                      keyboardType: TextInputType.emailAddress,
                                      decoration: const InputDecoration(
                                          labelText: 'E-Mail-Adresse')),
                                  const SizedBox(height: 12),
                                  TextField(
                                      controller: password,
                                      obscureText: true,
                                      decoration: const InputDecoration(
                                          labelText: 'Passwort')),
                                  if (widget.error != null)
                                    Padding(
                                        padding: const EdgeInsets.only(top: 12),
                                        child: Text(widget.error!,
                                            style: const TextStyle(
                                                color: Colors.red))),
                                  const SizedBox(height: 20),
                                  SizedBox(
                                      width: double.infinity,
                                      child: FilledButton(
                                          onPressed: authLoading(ref)
                                              ? null
                                              : () => ref
                                                  .read(authControllerProvider
                                                      .notifier)
                                                  .login(email.text.trim(),
                                                      password.text),
                                          child: Text(authLoading(ref)
                                              ? 'Anmeldung…'
                                              : 'Anmelden'))),
                                ])))))),
      );

  bool authLoading(WidgetRef ref) => ref.read(authControllerProvider).loading;
}

class HomeScreen extends ConsumerStatefulWidget {
  const HomeScreen({super.key});
  @override
  ConsumerState<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends ConsumerState<HomeScreen> {
  Timer? timer;
  DateTime now = DateTime.now();
  List<Map<String, dynamic>> todayAppointments = [];
  List<Map<String, dynamic>> upcomingAppointments = [];
  List<Map<String, dynamic>> openTasks = [];
  List<Map<String, dynamic>> openOrders = [];
  Map<String, dynamic>? activeWorkSession;
  bool dashboardLoading = true;
  int dashboardFailures = 0;
  @override
  void initState() {
    super.initState();
    timer = Timer.periodic(const Duration(seconds: 1),
        (_) => setState(() => now = DateTime.now()));
    loadDashboard();
  }

  @override
  void dispose() {
    timer?.cancel();
    super.dispose();
  }

  String duration(int seconds) =>
      '${(seconds ~/ 3600).toString().padLeft(2, '0')}:${((seconds % 3600) ~/ 60).toString().padLeft(2, '0')}:${(seconds % 60).toString().padLeft(2, '0')}';
  String time(String value) {
    final date = DateTime.parse(value).toLocal();
    return '${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}';
  }

  Future<void> action(String path) async {
    await ref.read(attendanceProvider.notifier).action(path);
  }

  Future<void> loadDashboard() async {
    if (mounted) setState(() => dashboardLoading = true);
    final start = DateTime(now.year, now.month, now.day);
    var failures = 0;
    Future<List<Map<String, dynamic>>> safe(
        Future<List<Map<String, dynamic>>> Function() load) async {
      try {
        return await load();
      } catch (_) {
        failures++;
        return [];
      }
    }

    Future<Map<String, dynamic>?> safeSession() async {
      try {
        return await ref.read(workOrderRepositoryProvider).currentSession();
      } catch (_) {
        failures++;
        return null;
      }
    }

    final results = await Future.wait([
      safe(() => ref
          .read(productivityRepositoryProvider)
          .myAppointments(start, start.add(const Duration(days: 7)))),
      safe(() => ref.read(productivityRepositoryProvider).myTasks()),
      safe(() => ref.read(workOrderRepositoryProvider).assignedToMe()),
      safeSession(),
    ]);
    if (!mounted) return;
    final appointmentResult = results[0] as List<Map<String, dynamic>>;
    final taskResult = results[1] as List<Map<String, dynamic>>;
    final orderResult = results[2] as List<Map<String, dynamic>>;
    setState(() {
      upcomingAppointments = appointmentResult;
      todayAppointments = upcomingAppointments.where((appointment) {
        final value =
            DateTime.tryParse(appointment['startsAt']?.toString() ?? '');
        final local = value?.toLocal();
        return local != null &&
            local.year == start.year &&
            local.month == start.month &&
            local.day == start.day;
      }).toList();
      openTasks = taskResult
          .where((task) =>
              !['Completed', 'Cancelled'].contains(task['status']?.toString()))
          .toList();
      openOrders = orderResult
          .where((order) =>
              !['Completed', 'Cancelled'].contains(order['status']?.toString()))
          .toList();
      activeWorkSession = results[3] as Map<String, dynamic>?;
      dashboardFailures = failures;
      dashboardLoading = false;
    });
  }

  Future<void> refreshHome() async {
    await Future.wait([
      ref.read(attendanceProvider.notifier).load(),
      loadDashboard(),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final view = ref.watch(attendanceProvider);
    final update = ref.watch(appUpdateProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Meine Arbeit'), actions: [
        IconButton(
            onPressed: () => context.push('/notifications'),
            icon: const Icon(Icons.notifications_none)),
        IconButton(
            onPressed: () => ref.read(authControllerProvider.notifier).logout(),
            icon: const Icon(Icons.logout))
      ]),
      body: Column(
        children: [
          update.when(
            loading: () => const SizedBox.shrink(),
            error: (_, __) => const SizedBox.shrink(),
            data: (info) => info == null
                ? const SizedBox.shrink()
                : AppUpdateBanner(update: info),
          ),
          Expanded(
            child: view.when(
                loading: () => const Center(child: CircularProgressIndicator()),
                error: (_, __) => Center(
                    child: TextButton(
                        onPressed: () =>
                            ref.read(attendanceProvider.notifier).load(),
                        child: const Text('Arbeitszeit erneut laden'))),
                data: (data) => home(context, data)),
          ),
        ],
      ),
    );
  }

  Widget home(BuildContext context, AttendanceData data) {
    final state = data.state;
    var seconds = data.netSeconds;
    if (state == 'working') seconds += now.difference(data.fetchedAt).inSeconds;
    final start = data.status['clockInAt'] as String?;
    return RefreshIndicator(
        onRefresh: refreshHome,
        child: ListView(
            padding: const EdgeInsets.fromLTRB(20, 12, 20, 28),
            children: [
              Container(
                  padding: const EdgeInsets.fromLTRB(18, 17, 18, 18),
                  decoration: BoxDecoration(
                      color: Colors.white,
                      borderRadius: BorderRadius.circular(20),
                      border: Border.all(color: const Color(0xffe6e5f3))),
                  child: Row(children: [
                    Expanded(
                        child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                          Text('Guten Morgen',
                              style: const TextStyle(
                                  color: Colors.black54, fontSize: 12)),
                          const SizedBox(height: 5),
                          const Text('Meine Arbeit',
                              style: TextStyle(
                                  color: Color(0xff25253b),
                                  fontSize: 21,
                                  fontWeight: FontWeight.w800)),
                          const SizedBox(height: 9),
                          Text(
                              state == 'working'
                                  ? 'Du bist aktiv.'
                                  : 'Dein Überblick für heute.',
                              style: const TextStyle(color: Colors.black54)),
                        ])),
                    Container(
                        width: 48,
                        height: 48,
                        decoration: BoxDecoration(
                            color: const Color(0xffeeedff),
                            shape: BoxShape.circle),
                        child: const Icon(Icons.dashboard_customize_outlined,
                            color: Color(0xff6557e8), size: 24)),
                  ])),
              _CompactAttendance(
                state: state,
                duration: duration(seconds),
                start: start == null ? null : 'Seit ${time(start)} Uhr',
              ),
              const SizedBox(height: 22),
              _todayOverview(context),
              const SizedBox(height: 18),
              Row(children: [
                const Text('ARBEITSZEITVERLAUF',
                    style: TextStyle(
                        fontSize: 11,
                        letterSpacing: 1.5,
                        fontWeight: FontWeight.bold,
                        color: Colors.black45)),
                const Spacer(),
                TextButton(
                    onPressed: () => context.push('/attendance/history'),
                    child: const Text('Alle anzeigen'))
              ]),
              Card(
                  child: ListTile(
                      title: const Text('Diesen Monat'),
                      subtitle: Text(
                          'Heute: ${duration((data.summary['todayNetSeconds'] as num?)?.toInt() ?? 0)}'),
                      trailing: Text(
                          duration((data.summary['monthNetSeconds'] as num?)
                                  ?.toInt() ??
                              0),
                          style: const TextStyle(
                              fontWeight: FontWeight.bold,
                              color: Color(0xff6557e8))))),
              const SizedBox(height: 22),
              const Text('SCHNELLZUGRIFF',
                  style: TextStyle(
                      fontSize: 11,
                      letterSpacing: 1.5,
                      fontWeight: FontWeight.bold,
                      color: Colors.black45)),
              const SizedBox(height: 10),
              Row(children: [
                Expanded(
                    child: _QuickAction(
                        icon: Icons.calendar_month_outlined,
                        title: 'Kalender',
                        color: const Color(0xff6557e8),
                        onTap: () => context.push('/calendar'))),
                const SizedBox(width: 10),
                Expanded(
                    child: _QuickAction(
                        icon: Icons.task_alt,
                        title: 'Aufgaben',
                        color: const Color(0xff8b5e34),
                        onTap: () => context.push('/tasks'))),
                const SizedBox(width: 10),
                Expanded(
                    child: _QuickAction(
                        icon: Icons.assignment_outlined,
                        title: 'Aufträge',
                        color: const Color(0xff5f4b8b),
                        onTap: () => context.push('/work-orders'))),
                const SizedBox(width: 10),
                Expanded(
                    child: _QuickAction(
                        icon: Icons.inventory_2_outlined,
                        title: 'Lager',
                        color: const Color(0xff146f73),
                        onTap: () => context.push('/inventory'))),
              ]),
            ]));
  }

  Widget _todayOverview(BuildContext context) {
    final today = DateTime(now.year, now.month, now.day);
    final tomorrow = today.add(const Duration(days: 1));
    final overdueTasks = openTasks.where((task) {
      final due = DateTime.tryParse(task['dueAt']?.toString() ?? '')?.toLocal();
      return due != null && due.isBefore(today);
    }).toList();
    final dueTasks = openTasks.where((task) {
      final due = DateTime.tryParse(task['dueAt']?.toString() ?? '')?.toLocal();
      return due != null && !due.isBefore(today) && due.isBefore(tomorrow);
    }).toList();
    final visibleTasks = dueTasks.isNotEmpty ? dueTasks : openTasks;
    final nextAppointments = upcomingAppointments.where((appointment) {
      final value =
          DateTime.tryParse(appointment['startsAt']?.toString() ?? '');
      final local = value?.toLocal();
      return local != null &&
          (local.year != today.year ||
              local.month != today.month ||
              local.day != today.day);
    }).toList();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        const Text('HEUTE',
            style: TextStyle(
                fontSize: 11,
                letterSpacing: 1.5,
                fontWeight: FontWeight.bold,
                color: Colors.black45)),
        const Spacer(),
        if (dashboardFailures > 0 && !dashboardLoading)
          const Tooltip(
              message: 'Einige Daten konnten nicht geladen werden',
              child: Icon(Icons.warning_amber_rounded,
                  size: 18, color: Colors.orange)),
      ]),
      const SizedBox(height: 10),
      if (dashboardLoading)
        const Card(
            child: Padding(
                padding: EdgeInsets.all(22),
                child: Center(child: CircularProgressIndicator())))
      else ...[
        Row(children: [
          Expanded(
              child: _MetricTile(
                  icon: Icons.event_outlined,
                  value: '${todayAppointments.length}',
                  label: 'Termine',
                  color: const Color(0xff6557e8))),
          const SizedBox(width: 8),
          Expanded(
              child: _MetricTile(
                  icon: Icons.task_alt,
                  value: '${dueTasks.length}',
                  label: 'Fällig',
                  color: const Color(0xffad6b28))),
          const SizedBox(width: 8),
          Expanded(
              child: _MetricTile(
                  icon: Icons.assignment_outlined,
                  value: '${openOrders.length}',
                  label: 'Offene Aufträge',
                  color: const Color(0xff146f73))),
        ]),
        if (dashboardFailures > 0) ...[
          const SizedBox(height: 10),
          Card(
            color: const Color(0xfffff5e6),
            child: ListTile(
              dense: true,
              leading:
                  const Icon(Icons.warning_amber_rounded, color: Colors.orange),
              title: const Text('Nicht alles konnte geladen werden'),
              subtitle:
                  const Text('Ziehe nach unten, um es erneut zu versuchen.'),
            ),
          ),
        ],
        if (activeWorkSession != null) ...[
          const SizedBox(height: 14),
          _agendaSection(
            title: 'LAUFENDE ARBEIT',
            empty: '',
            icon: Icons.timer_outlined,
            items: [activeWorkSession!],
            onAll: () {},
            builder: (item) => _AgendaTile(
              icon: Icons.timer_outlined,
              color: Colors.green,
              title: item['description']?.toString() ?? 'Arbeitszeit läuft',
              subtitle: 'Arbeitsposition läuft gerade',
              onTap: item['workOrderId'] == null
                  ? null
                  : () => context.push('/work-orders/${item['workOrderId']}'),
            ),
          ),
        ],
        const SizedBox(height: 16),
        _agendaSection(
          title: 'DEINE TERMINE HEUTE',
          empty: 'Heute sind keine Termine für dich geplant.',
          icon: Icons.event_outlined,
          items: todayAppointments,
          onAll: () => context.push('/calendar'),
          builder: (item) => _AgendaTile(
            icon: Icons.event,
            color: const Color(0xff6557e8),
            title: item['title']?.toString() ?? 'Termin',
            subtitle:
                '${_clock(item['startsAt'])} – ${_clock(item['endsAt'])}${item['description'] == null ? '' : ' · ${item['description']}'}',
          ),
        ),
        if (nextAppointments.isNotEmpty) ...[
          const SizedBox(height: 14),
          _agendaSection(
            title: 'NÄCHSTE TERMINE',
            empty: 'Keine weiteren Termine in den nächsten Tagen.',
            icon: Icons.event_outlined,
            items: nextAppointments,
            onAll: () => context.push('/calendar'),
            builder: (item) => _AgendaTile(
              icon: Icons.event_available_outlined,
              color: const Color(0xff6557e8),
              title: item['title']?.toString() ?? 'Termin',
              subtitle:
                  '${_dateTime(item['startsAt'])} – ${_clock(item['endsAt'])}',
            ),
          ),
        ],
        const SizedBox(height: 14),
        if (overdueTasks.isNotEmpty) ...[
          _agendaSection(
            title: 'ÜBERFÄLLIG',
            empty: 'Keine überfälligen To-dos.',
            icon: Icons.priority_high_rounded,
            items: overdueTasks,
            onAll: () => context.push('/tasks'),
            builder: (item) => _AgendaTile(
              icon: Icons.priority_high_rounded,
              color: Colors.red,
              title: item['title']?.toString() ?? 'Aufgabe',
              subtitle: 'Überfällig seit ${_date(item['dueAt'])}',
              onTap: () => context.push('/tasks'),
            ),
          ),
          const SizedBox(height: 14),
        ],
        _agendaSection(
          title: dueTasks.isEmpty ? 'OFFENE TO-DOS' : 'FÄLLIGE TO-DOS',
          empty: 'Keine offenen To-dos für heute.',
          icon: Icons.task_alt,
          items: visibleTasks,
          onAll: () => context.push('/tasks'),
          builder: (item) => _AgendaTile(
            icon: Icons.checklist_outlined,
            color: const Color(0xffad6b28),
            title: item['title']?.toString() ?? 'Aufgabe',
            subtitle: item['dueAt'] == null
                ? 'Offen'
                : 'Fällig ${_date(item['dueAt'])}',
          ),
        ),
        const SizedBox(height: 14),
        _agendaSection(
          title: 'OFFENE AUFTRÄGE',
          empty: 'Keine offenen Aufträge für dich.',
          icon: Icons.assignment_outlined,
          items: openOrders,
          onAll: () => context.push('/work-orders'),
          builder: (item) => _AgendaTile(
            icon: Icons.build_outlined,
            color: const Color(0xff146f73),
            title: item['title']?.toString() ??
                item['orderNumber']?.toString() ??
                'Auftrag',
            subtitle:
                '${item['orderNumber'] ?? ''}${item['customerName'] == null ? '' : ' · ${item['customerName']}'}',
            onTap: item['id'] == null
                ? null
                : () => context.push('/work-orders/${item['id']}'),
          ),
        ),
      ],
    ]);
  }

  Widget _agendaSection({
    required String title,
    required String empty,
    required IconData icon,
    required List<Map<String, dynamic>> items,
    required Widget Function(Map<String, dynamic>) builder,
    required VoidCallback onAll,
  }) {
    final visible = items.take(3).toList();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Text(title,
            style: const TextStyle(
                fontSize: 10,
                letterSpacing: 1.2,
                fontWeight: FontWeight.bold,
                color: Colors.black45)),
        const Spacer(),
        if (items.length > 3)
          TextButton(onPressed: onAll, child: const Text('Alle')),
      ]),
      const SizedBox(height: 6),
      if (visible.isEmpty)
        Card(
            child: ListTile(
                leading: Icon(icon, color: Colors.black38),
                title:
                    Text(empty, style: const TextStyle(color: Colors.black54))))
      else
        ...visible.map(builder),
    ]);
  }

  String _clock(dynamic value) {
    final date = DateTime.tryParse(value?.toString() ?? '')?.toLocal();
    return date == null
        ? '—'
        : '${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}';
  }

  String _dateTime(dynamic value) {
    final date = DateTime.tryParse(value?.toString() ?? '')?.toLocal();
    return date == null
        ? '—'
        : '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}. ${_clock(value)}';
  }

  String _date(dynamic value) {
    final date = DateTime.tryParse(value?.toString() ?? '')?.toLocal();
    return date == null
        ? '—'
        : '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.';
  }
}

class _CompactAttendance extends StatelessWidget {
  const _CompactAttendance(
      {required this.state, required this.duration, this.start});

  final String state;
  final String duration;
  final String? start;

  @override
  Widget build(BuildContext context) {
    final color = state == 'working'
        ? Colors.green
        : state == 'on_break'
            ? Colors.orange
            : Colors.black38;
    final label = state == 'working'
        ? 'Arbeitszeit läuft'
        : state == 'on_break'
            ? 'Pause'
            : 'Nicht eingestempelt';
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 4),
      child: Row(children: [
        Icon(Icons.circle, size: 8, color: color),
        const SizedBox(width: 7),
        Text(label,
            style: const TextStyle(fontSize: 12, color: Colors.black54)),
        const Spacer(),
        Text(duration,
            style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700)),
        if (start != null) ...[
          const SizedBox(width: 7),
          Text(start!,
              style: const TextStyle(fontSize: 11, color: Colors.black45)),
        ],
      ]),
    );
  }
}

class _MetricTile extends StatelessWidget {
  const _MetricTile(
      {required this.icon,
      required this.value,
      required this.label,
      required this.color});
  final IconData icon;
  final String value;
  final String label;
  final Color color;

  @override
  Widget build(BuildContext context) => Card(
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 13, horizontal: 8),
          child: Column(children: [
            Icon(icon, color: color, size: 20),
            const SizedBox(height: 5),
            Text(value,
                style:
                    const TextStyle(fontSize: 19, fontWeight: FontWeight.w800)),
            Text(label,
                textAlign: TextAlign.center,
                style: const TextStyle(fontSize: 10, color: Colors.black54)),
          ]),
        ),
      );
}

class _AgendaTile extends StatelessWidget {
  const _AgendaTile(
      {required this.icon,
      required this.color,
      required this.title,
      required this.subtitle,
      this.onTap});
  final IconData icon;
  final Color color;
  final String title;
  final String subtitle;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.only(bottom: 7),
        child: ListTile(
          onTap: onTap,
          leading: CircleAvatar(
              backgroundColor: color.withAlpha(25),
              foregroundColor: color,
              child: Icon(icon, size: 19)),
          title: Text(title,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontWeight: FontWeight.w700)),
          subtitle:
              Text(subtitle, maxLines: 2, overflow: TextOverflow.ellipsis),
          trailing:
              onTap == null ? null : const Icon(Icons.chevron_right, size: 20),
        ),
      );
}

class _QuickAction extends StatelessWidget {
  const _QuickAction(
      {required this.icon,
      required this.title,
      required this.color,
      required this.onTap});
  final IconData icon;
  final String title;
  final Color color;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
      child: InkWell(
          borderRadius: BorderRadius.circular(16),
          onTap: onTap,
          child: Padding(
              padding: const EdgeInsets.symmetric(vertical: 15, horizontal: 8),
              child: Column(children: [
                Icon(icon, color: color),
                const SizedBox(height: 7),
                Text(title,
                    style: const TextStyle(
                        fontSize: 12, fontWeight: FontWeight.w700))
              ]))));
}
