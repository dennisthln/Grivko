import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

class WorkshopApp extends StatelessWidget {
  const WorkshopApp({super.key});

  @override
  Widget build(BuildContext context) => MaterialApp.router(
        title: 'WerkstattOS',
        theme: ThemeData(useMaterial3: true, colorSchemeSeed: const Color(0xff146f73), scaffoldBackgroundColor: const Color(0xfff6f8f8)),
        routerConfig: GoRouter(routes: [GoRoute(path: '/', builder: (_, __) => const HomeScreen())]),
      );
}

class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key});

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('WerkstattOS'), actions: [IconButton(onPressed: () {}, icon: const Icon(Icons.notifications_none))]),
        body: ListView(padding: const EdgeInsets.all(20), children: [
          const Text('MONTAG, 13. OKTOBER 2026', style: TextStyle(fontSize: 11, letterSpacing: 1.5, fontWeight: FontWeight.bold, color: Colors.black45)),
          const SizedBox(height: 6), const Text('Guten Morgen, Max', style: TextStyle(fontSize: 26, fontWeight: FontWeight.w800)),
          const SizedBox(height: 24),
          Card(child: Padding(padding: const EdgeInsets.all(18), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            const Row(children: [Icon(Icons.circle, size: 12, color: Color(0xff4aa37a)), SizedBox(width: 8), Text('Arbeitszeit', style: TextStyle(fontWeight: FontWeight.bold)), Spacer(), Text('Heute', style: TextStyle(color: Colors.black45))]),
            const SizedBox(height: 12), const Text('02:14:36', style: TextStyle(fontSize: 35, fontWeight: FontWeight.w800)), const Text('Seit 07:30 Uhr eingestempelt', style: TextStyle(color: Colors.black54)),
            const SizedBox(height: 16), SizedBox(width: double.infinity, height: 50, child: FilledButton.icon(onPressed: null, icon: Icon(Icons.free_breakfast), label: Text('Pause starten'))),
          ]))),
          const SizedBox(height: 18), const Text('AKTUELLER ARBEITSAUFTRAG', style: TextStyle(fontSize: 11, letterSpacing: 1.5, fontWeight: FontWeight.bold, color: Colors.black45)), const SizedBox(height: 8),
          Card(child: ListTile(contentPadding: const EdgeInsets.all(16), leading: CircleAvatar(backgroundColor: const Color(0xffe5f1f1), child: const Icon(Icons.directions_car, color: Color(0xff146f73))), title: const Text('VW Golf VII · WA-2026-084', style: TextStyle(fontWeight: FontWeight.bold)), subtitle: const Text('Inspektion · Anna Weber\nJonas Krämer arbeitet mit dir'), trailing: const Icon(Icons.chevron_right))),
          const SizedBox(height: 18), Row(children: [const Text('MEINE AUFGABEN', style: TextStyle(fontSize: 11, letterSpacing: 1.5, fontWeight: FontWeight.bold, color: Colors.black45)), const Spacer(), TextButton(onPressed: () {}, child: const Text('Alle'))]),
          ...['Bremsen prüfen · BMW 3er', 'Werkzeugbestand kontrollieren', 'Qualitätscheck Yamaha MT-07'].map((title) => Card(child: CheckboxListTile(value: false, onChanged: (_) {}, title: Text(title), subtitle: const Text('Heute fällig')))),
        ]),
        bottomNavigationBar: NavigationBar(selectedIndex: 0, onDestinationSelected: (_) {}, destinations: const [NavigationDestination(icon: Icon(Icons.home_outlined), selectedIcon: Icon(Icons.home), label: 'Home'), NavigationDestination(icon: Icon(Icons.calendar_month_outlined), label: 'Kalender'), NavigationDestination(icon: Icon(Icons.assignment_outlined), label: 'Aufträge'), NavigationDestination(icon: Icon(Icons.task_outlined), label: 'Aufgaben'), NavigationDestination(icon: Icon(Icons.person_outline), label: 'Profil')]),
      );
}

