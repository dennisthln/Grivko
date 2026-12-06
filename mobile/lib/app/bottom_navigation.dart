import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

class WorkshopBottomNavigation extends StatelessWidget {
  const WorkshopBottomNavigation({required this.currentIndex, super.key});

  final int currentIndex;

  static const destinations = [
    (Icons.home_outlined, Icons.home_rounded, 'Heute', '/'),
    (
      Icons.calendar_month_outlined,
      Icons.calendar_month_rounded,
      'Kalender',
      '/calendar'
    ),
    (
      Icons.assignment_outlined,
      Icons.assignment_rounded,
      'Aufträge',
      '/work-orders'
    ),
    (Icons.grid_view_outlined, Icons.grid_view_rounded, 'Mehr', '/more'),
  ];

  void _openMore(BuildContext context) {
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      backgroundColor: Theme.of(context).colorScheme.surface,
      builder: (sheetContext) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(18, 0, 18, 18),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const ListTile(
                contentPadding: EdgeInsets.zero,
                title: Text('Weitere Bereiche',
                    style: TextStyle(fontWeight: FontWeight.w800)),
                subtitle: Text('Alles, was du nicht täglich brauchst'),
              ),
              _MoreAction(
                  icon: Icons.task_alt_outlined,
                  title: 'Aufgaben',
                  subtitle: 'To-dos verwalten und erledigen',
                  onTap: () => _go(sheetContext, '/tasks')),
              _MoreAction(
                  icon: Icons.groups_outlined,
                  title: 'Team',
                  subtitle: 'Mitarbeiter und Anwesenheit',
                  onTap: () => _go(sheetContext, '/team')),
              _MoreAction(
                  icon: Icons.inventory_2_outlined,
                  title: 'Lager',
                  subtitle: 'Bestand und Teile verwalten',
                  onTap: () => _go(sheetContext, '/inventory')),
              _MoreAction(
                  icon: Icons.notifications_none,
                  title: 'Benachrichtigungen',
                  subtitle: 'Neue Aufträge und Hinweise',
                  onTap: () => _go(sheetContext, '/notifications')),
            ],
          ),
        ),
      ),
    );
  }

  void _go(BuildContext context, String path) {
    Navigator.of(context).pop();
    context.push(path);
  }

  @override
  Widget build(BuildContext context) {
    final selectedIndex = currentIndex.clamp(0, destinations.length - 1);
    return NavigationBar(
      height: 76,
      elevation: 8,
      selectedIndex: selectedIndex,
      backgroundColor: Theme.of(context).colorScheme.surface,
      indicatorColor: const Color(0xffe8e5ff),
      labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
      onDestinationSelected: (index) {
        if (index == 3) {
          _openMore(context);
          return;
        }
        if (index != selectedIndex) context.go(destinations[index].$4);
      },
      destinations: destinations
          .map((item) => NavigationDestination(
                icon: Icon(item.$1),
                selectedIcon: Icon(item.$2),
                label: item.$3,
              ))
          .toList(),
    );
  }
}

class _MoreAction extends StatelessWidget {
  const _MoreAction(
      {required this.icon,
      required this.title,
      required this.subtitle,
      required this.onTap});

  final IconData icon;
  final String title;
  final String subtitle;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => ListTile(
        contentPadding: const EdgeInsets.symmetric(vertical: 2),
        leading: CircleAvatar(
          backgroundColor: const Color(0xfff0efff),
          foregroundColor: const Color(0xff6557e8),
          child: Icon(icon),
        ),
        title: Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
        subtitle: Text(subtitle),
        trailing: const Icon(Icons.chevron_right),
        onTap: onTap,
      );
}
