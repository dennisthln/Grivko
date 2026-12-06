import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'calendar_screen.dart';

class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});
  @override
  ConsumerState<NotificationsScreen> createState() =>
      _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  List<Map<String, dynamic>> items = [];
  bool loading = true;

  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    setState(() => loading = true);
    try {
      final result =
          await ref.read(productivityRepositoryProvider).notifications();
      if (mounted) {
        setState(() {
          items = result;
          loading = false;
        });
      }
    } catch (_) {
      if (mounted) setState(() => loading = false);
    }
  }

  Future<void> read(Map<String, dynamic> item) async {
    if (item['readAt'] != null) return;
    await ref
        .read(productivityRepositoryProvider)
        .markNotificationRead(item['id'].toString());
    if (mounted) {
      setState(() => item['readAt'] = DateTime.now().toIso8601String());
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Benachrichtigungen'), actions: [
        IconButton(onPressed: load, icon: const Icon(Icons.refresh))
      ]),
      body: loading
          ? const Center(child: CircularProgressIndicator())
          : RefreshIndicator(
              onRefresh: load,
              child: items.isEmpty
                  ? const Center(child: Text('Keine neuen Benachrichtigungen'))
                  : ListView.separated(
                      padding: const EdgeInsets.all(16),
                      itemCount: items.length,
                      separatorBuilder: (_, __) => const SizedBox(height: 8),
                      itemBuilder: (_, index) {
                        final item = items[index];
                        final unread = item['readAt'] == null;
                        return Card(
                          color: unread ? const Color(0xffefedff) : null,
                          child: ListTile(
                            onTap: () => read(item),
                            leading: Icon(
                                unread
                                    ? Icons.notifications_active
                                    : Icons.notifications_none,
                                color: unread
                                    ? const Color(0xff6557e8)
                                    : Colors.black38),
                            title: Text(
                                item['title']?.toString() ?? 'Benachrichtigung',
                                style: TextStyle(
                                    fontWeight: unread
                                        ? FontWeight.w800
                                        : FontWeight.w500)),
                            subtitle: Text(
                                '${item['message'] ?? ''}\n${_date(item['createdAt'])}'),
                            isThreeLine: true,
                          ),
                        );
                      },
                    ),
            ),
    );
  }

  String _date(dynamic value) {
    final date = DateTime.tryParse(value?.toString() ?? '')?.toLocal();
    return date == null
        ? ''
        : '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.${date.year} ${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}';
  }
}
