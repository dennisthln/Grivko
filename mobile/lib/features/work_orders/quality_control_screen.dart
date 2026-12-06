import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'work_order_controller.dart';

class QualityControlScreen extends ConsumerStatefulWidget {
  const QualityControlScreen({required this.id, super.key});

  final String id;

  @override
  ConsumerState<QualityControlScreen> createState() =>
      _QualityControlScreenState();
}

class _QualityControlScreenState extends ConsumerState<QualityControlScreen> {
  List<Map<String, dynamic>> items = [];
  bool loading = true;
  String? error;
  String? busyItem;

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
      final result =
          await ref.read(workOrderRepositoryProvider).checklist(widget.id);
      if (mounted) {
        setState(() {
          items = result;
          loading = false;
        });
      }
    } catch (exception) {
      if (mounted) {
        setState(() {
          loading = false;
          error = exception.toString();
        });
      }
    }
  }

  Future<void> complete(Map<String, dynamic> item, String status) async {
    final id = item['id']?.toString();
    if (id == null) return;
    setState(() => busyItem = id);
    try {
      await ref.read(workOrderRepositoryProvider).completeChecklistItem(
            orderId: widget.id,
            itemId: id,
            status: status,
          );
      await load();
    } catch (exception) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content:
                Text('Prüfpunkt konnte nicht gespeichert werden: $exception')));
      }
    } finally {
      if (mounted) setState(() => busyItem = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Qualitätskontrolle'),
        actions: [IconButton(onPressed: load, icon: const Icon(Icons.refresh))],
      ),
      body: loading
          ? const Center(child: CircularProgressIndicator())
          : error != null
              ? Center(
                  child: TextButton(
                      onPressed: load,
                      child: const Text('Qualitätskontrolle erneut laden')))
              : RefreshIndicator(
                  onRefresh: load,
                  child: items.isEmpty
                      ? ListView(children: const [
                          Padding(
                            padding: EdgeInsets.fromLTRB(24, 100, 24, 24),
                            child: Column(
                              children: [
                                Icon(Icons.fact_check_outlined,
                                    size: 54, color: Colors.black26),
                                SizedBox(height: 12),
                                Text('Keine Prüfpunkte hinterlegt',
                                    style:
                                        TextStyle(fontWeight: FontWeight.w800)),
                                SizedBox(height: 4),
                                Text(
                                    'Die Qualitätscheckliste wird im Web angelegt.',
                                    textAlign: TextAlign.center),
                              ],
                            ),
                          ),
                        ])
                      : ListView.separated(
                          padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
                          itemCount: items.length,
                          separatorBuilder: (_, __) =>
                              const SizedBox(height: 10),
                          itemBuilder: (_, index) => _item(items[index]),
                        ),
                ),
    );
  }

  Widget _item(Map<String, dynamic> item) {
    final id = item['id']?.toString();
    final status = item['status']?.toString() ?? 'Open';
    final completed = status == 'Completed';
    final skipped = status == 'Skipped';
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            Icon(
              completed
                  ? Icons.check_circle
                  : skipped
                      ? Icons.remove_circle
                      : Icons.radio_button_unchecked,
              color: completed
                  ? Colors.green
                  : skipped
                      ? Colors.orange
                      : null,
            ),
            const SizedBox(width: 10),
            Expanded(
                child: Text(item['title']?.toString() ?? 'Prüfpunkt',
                    style: const TextStyle(fontWeight: FontWeight.w800))),
            if (item['isRequired'] == true) const Chip(label: Text('Pflicht')),
          ]),
          if (item['category'] != null)
            Padding(
              padding: const EdgeInsets.only(left: 34, top: 5),
              child: Text(item['category'].toString(),
                  style: const TextStyle(color: Colors.black54)),
            ),
          if (status == 'Open')
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Row(children: [
                Expanded(
                    child: OutlinedButton(
                  onPressed:
                      busyItem == id ? null : () => complete(item, 'Completed'),
                  child: const Text('Erledigt'),
                )),
                const SizedBox(width: 8),
                Expanded(
                    child: TextButton(
                  onPressed:
                      busyItem == id ? null : () => complete(item, 'Skipped'),
                  child: const Text('Überspringen'),
                )),
              ]),
            ),
        ]),
      ),
    );
  }
}
