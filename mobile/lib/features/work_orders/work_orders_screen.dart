import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'work_order_controller.dart';

class WorkOrdersScreen extends ConsumerStatefulWidget {
  const WorkOrdersScreen({super.key});

  @override
  ConsumerState<WorkOrdersScreen> createState() => _WorkOrdersScreenState();
}

class _WorkOrdersScreenState extends ConsumerState<WorkOrdersScreen> {
  final search = TextEditingController();
  String filter = 'Alle';

  @override
  void dispose() {
    search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final orders = ref.watch(workOrdersProvider);
    return Scaffold(
      appBar: AppBar(
        title: const Text('Aufträge'),
        actions: [
          IconButton(
              tooltip: 'AI-Fahrzeugannahme',
              onPressed: () => context.push('/ai-vehicle-intake'),
              icon: const Icon(Icons.auto_awesome)),
          IconButton(
              tooltip: 'Fahrzeugschein scannen',
              onPressed: () => context.push('/vehicles/registration-scan'),
              icon: const Icon(Icons.document_scanner_outlined)),
          IconButton(
              onPressed: () => ref.read(workOrdersProvider.notifier).load(),
              icon: const Icon(Icons.refresh))
        ],
      ),
      body: orders.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (error, _) => _ErrorState(
            message: 'Aufträge konnten nicht geladen werden.',
            onRetry: () => ref.read(workOrdersProvider.notifier).load()),
        data: (items) => _content(context, items),
      ),
    );
  }

  Widget _content(BuildContext context, List<Map<String, dynamic>> items) {
    final query = search.text.trim().toLowerCase();
    final visible = items.where((item) {
      final status = label(item['status']);
      final text = [
        item['orderNumber'],
        item['title'],
        item['customerName'],
        item['vehicle']
      ].whereType<Object>().join(' ').toLowerCase();
      return (filter == 'Alle' || status == filter) &&
          (query.isEmpty || text.contains(query));
    }).toList();
    return RefreshIndicator(
      onRefresh: () => ref.read(workOrdersProvider.notifier).load(),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
        children: [
          TextField(
            controller: search,
            onChanged: (_) => setState(() {}),
            decoration: InputDecoration(
              hintText: 'Auftrag, Kunde oder Fahrzeug suchen',
              prefixIcon: const Icon(Icons.search),
              suffixIcon: search.text.isEmpty
                  ? null
                  : IconButton(
                      onPressed: () {
                        search.clear();
                        setState(() {});
                      },
                      icon: const Icon(Icons.clear)),
              border: const OutlineInputBorder(),
            ),
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<String>(
            initialValue: filter,
            decoration: const InputDecoration(
                labelText: 'Status', border: OutlineInputBorder()),
            items: const [
              'Alle',
              'Draft',
              'Scheduled',
              'InProgress',
              'ReadyForPickup',
              'Completed',
              'Cancelled'
            ]
                .map((value) =>
                    DropdownMenuItem(value: value, child: Text(value)))
                .toList(),
            onChanged: (value) => setState(() => filter = value ?? 'Alle'),
          ),
          const SizedBox(height: 18),
          if (visible.isEmpty)
            const Padding(
              padding: EdgeInsets.only(top: 72),
              child: Column(children: [
                Icon(Icons.assignment_turned_in_outlined,
                    size: 54, color: Colors.black26),
                SizedBox(height: 12),
                Text('Keine passenden Aufträge',
                    style: TextStyle(fontWeight: FontWeight.w700)),
                SizedBox(height: 4),
                Text('Dir sind aktuell keine Aufträge zugewiesen.',
                    textAlign: TextAlign.center,
                    style: TextStyle(color: Colors.black54)),
              ]),
            )
          else
            ...visible.map((item) => _OrderCard(item: item)),
        ],
      ),
    );
  }
}

class _OrderCard extends StatelessWidget {
  const _OrderCard({required this.item});
  final Map<String, dynamic> item;

  @override
  Widget build(BuildContext context) {
    final status = label(item['status']);
    final priority = label(item['priority']);
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: () => context.push('/work-orders/${item['id']}'),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child:
              Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Expanded(
                  child: Text(item['orderNumber']?.toString() ?? 'Auftrag',
                      style: const TextStyle(fontWeight: FontWeight.w800))),
              _Chip(text: status, color: statusColor(status)),
            ]),
            const SizedBox(height: 8),
            Text(item['title']?.toString() ?? 'Ohne Titel',
                style:
                    const TextStyle(fontSize: 17, fontWeight: FontWeight.w700)),
            if (item['customerName'] != null) ...[
              const SizedBox(height: 8),
              Text(item['customerName'].toString(),
                  style: const TextStyle(color: Colors.black54)),
            ],
            if (item['vehicle'] != null) ...[
              const SizedBox(height: 3),
              Text(item['vehicle'].toString(),
                  style: const TextStyle(color: Colors.black54)),
            ],
            const SizedBox(height: 12),
            Row(children: [
              _Chip(text: priority, color: priorityColor(priority)),
              const Spacer(),
              Text('${(item['operations'] as List?)?.length ?? 0} Vorgänge',
                  style: const TextStyle(color: Colors.black54)),
              const SizedBox(width: 4),
              const Icon(Icons.chevron_right, color: Colors.black38),
            ]),
          ]),
        ),
      ),
    );
  }
}

class _Chip extends StatelessWidget {
  const _Chip({required this.text, required this.color});
  final String text;
  final Color color;
  @override
  Widget build(BuildContext context) => Container(
      padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 5),
      decoration: BoxDecoration(
          color: color.withAlpha(28), borderRadius: BorderRadius.circular(20)),
      child: Text(text,
          style: TextStyle(
              color: color, fontSize: 12, fontWeight: FontWeight.w700)));
}

class _ErrorState extends StatelessWidget {
  const _ErrorState({required this.message, required this.onRetry});
  final String message;
  final VoidCallback onRetry;
  @override
  Widget build(BuildContext context) => Center(
          child: Column(mainAxisSize: MainAxisSize.min, children: [
        const Icon(Icons.cloud_off, size: 48, color: Colors.black38),
        const SizedBox(height: 12),
        Text(message),
        TextButton(onPressed: onRetry, child: const Text('Erneut versuchen')),
      ]));
}

String label(dynamic value) {
  if (value is String) return value;
  if (value is int) return value.toString();
  return 'Unbekannt';
}

Color statusColor(String status) => switch (status) {
      'InProgress' => Colors.blue,
      'Completed' => Colors.green,
      'Cancelled' => Colors.red,
      'ReadyForPickup' => Colors.teal,
      'WaitingForParts' => Colors.orange,
      _ => Colors.indigo,
    };

Color priorityColor(String priority) => switch (priority) {
      'Urgent' => Colors.red,
      'High' => Colors.orange,
      'Low' => Colors.grey,
      _ => Colors.blueGrey,
    };
