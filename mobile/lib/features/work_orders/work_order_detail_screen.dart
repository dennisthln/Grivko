import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'work_order_controller.dart';
import 'work_orders_screen.dart';

class WorkOrderDetailScreen extends ConsumerStatefulWidget {
  const WorkOrderDetailScreen({required this.id, super.key});
  final String id;
  @override
  ConsumerState<WorkOrderDetailScreen> createState() =>
      _WorkOrderDetailScreenState();
}

class _WorkOrderDetailScreenState extends ConsumerState<WorkOrderDetailScreen> {
  Map<String, dynamic>? order;
  Map<String, dynamic>? session;
  Object? error;
  bool loading = true;
  bool busy = false;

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
      final repository = ref.read(workOrderRepositoryProvider);
      final result = await Future.wait(
          [repository.detail(widget.id), repository.currentSession()]);
      if (!mounted) return;
      setState(() {
        order = result[0] as Map<String, dynamic>;
        session = result[1];
        loading = false;
      });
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
  void dispose() {
    super.dispose();
  }

  Future<void> run(Future<void> Function() action) async {
    setState(() => busy = true);
    try {
      await action();
      await load();
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text('Aktion fehlgeschlagen: $e')));
      }
    } finally {
      if (mounted) {
        setState(() => busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    if (loading) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    if (error != null || order == null) {
      return Scaffold(
          appBar: AppBar(title: const Text('Auftrag')),
          body: Center(
              child: TextButton(
                  onPressed: load, child: const Text('Auftrag erneut laden'))));
    }
    final item = order!;
    final status = label(item['status']);
    final operations =
        (item['operations'] as List? ?? const []).whereType<Map>().toList();
    final sessions =
        (item['workSessions'] as List? ?? const []).whereType<Map>().toList();
    return Scaffold(
      appBar: AppBar(
        title: Text(item['orderNumber']?.toString() ?? 'Auftrag'),
        actions: [
          IconButton(
            tooltip: 'Auftrag bearbeiten',
            icon: const Icon(Icons.edit_outlined),
            onPressed: () async {
              final changed =
                  await context.push<bool>('/work-orders/${widget.id}/edit');
              if (changed == true && mounted) await load();
            },
          ),
          IconButton(
            tooltip: 'Werkstattauftrag als PDF anzeigen',
            icon: const Icon(Icons.picture_as_pdf_outlined),
            onPressed: () => context.push(
              '/work-orders/${widget.id}/pdf?title=${Uri.encodeComponent(item['orderNumber']?.toString() ?? 'Werkstattauftrag')}',
            ),
          ),
          IconButton(
            tooltip: 'Fahrzeugschein scannen',
            icon: const Icon(Icons.document_scanner_outlined),
            onPressed: () =>
                context.push('/work-orders/${widget.id}/registration-scan'),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: load,
        child: ListView(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
            children: [
              Row(children: [
                Expanded(
                    child: Text(item['title']?.toString() ?? 'Ohne Titel',
                        style: const TextStyle(
                            fontSize: 23, fontWeight: FontWeight.w800))),
                _DetailChip(text: status, color: statusColor(status)),
              ]),
              const SizedBox(height: 14),
              _InfoCard(title: 'Kunde & Fahrzeug', children: [
                _line(Icons.person_outline, item['customerName']),
                _line(Icons.directions_car_outlined, _vehicle(item['vehicle'])),
                if (item['locationName'] != null)
                  _line(Icons.place_outlined, item['locationName']),
              ]),
              Card(
                  margin: const EdgeInsets.only(bottom: 12),
                  child: ListTile(
                    leading: const Icon(Icons.assignment_turned_in_outlined),
                    title: const Text('Fahrzeugannahme'),
                    subtitle: const Text(
                        'Annahme, Schäden, Checkliste und Fotos dokumentieren'),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () =>
                        context.push('/work-orders/${widget.id}/reception'),
                  )),
              Card(
                  margin: const EdgeInsets.only(bottom: 12),
                  child: ListTile(
                    leading: const Icon(Icons.fact_check_outlined),
                    title: const Text('Qualitätskontrolle'),
                    subtitle: const Text(
                        'Prüfpunkte vor der Fahrzeugübergabe abschließen'),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () => context
                        .push('/work-orders/${widget.id}/quality-control'),
                  )),
              _workflowCard(status),
              if (item['description'] != null ||
                  item['customerComplaint'] != null ||
                  item['diagnosis'] != null ||
                  item['internalNotes'] != null)
                _InfoCard(title: 'Auftragsinformationen', children: [
                  if (item['description'] != null)
                    _textBlock('Beschreibung', item['description']),
                  if (item['customerComplaint'] != null)
                    _textBlock('Kundenbeanstandung', item['customerComplaint']),
                  if (item['diagnosis'] != null)
                    _textBlock('Diagnose', item['diagnosis']),
                  if (item['internalNotes'] != null)
                    _textBlock('Interne Notiz', item['internalNotes']),
                ]),
              _statusActions(status),
              Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: Row(
                  children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: busy ? null : _addOperationDialog,
                        icon: const Icon(Icons.build_outlined),
                        label: const Text('Arbeitsposition'),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: busy ? null : _addLineItemDialog,
                        icon: const Icon(Icons.euro_outlined),
                        label: const Text('Kostenposition'),
                      ),
                    ),
                  ],
                ),
              ),
              _InfoCard(
                  title: 'Arbeitspositionen',
                  children: operations.isEmpty
                      ? [
                          const Text('Keine Arbeitspositionen hinterlegt.',
                              style: TextStyle(color: Colors.black54))
                        ]
                      : operations
                          .map((raw) => _operation(raw, item['id'].toString()))
                          .toList()),
              if (session != null)
                Card(
                    color: Colors.teal.withAlpha(18),
                    child: ListTile(
                      leading: const Icon(Icons.timer, color: Colors.teal),
                      title: const Text('Arbeitszeit läuft'),
                      subtitle: Text(session!['description']?.toString() ??
                          'Aktiver Auftrag'),
                      trailing: FilledButton(
                          onPressed: busy
                              ? null
                              : () => run(() => ref
                                  .read(workOrderRepositoryProvider)
                                  .stopSession(session!['id'].toString())),
                          child: const Text('Stoppen')),
                    )),
              _InfoCard(
                  title: 'Arbeitszeitverlauf',
                  children: sessions.isEmpty
                      ? [
                          const Text('Noch keine Arbeitszeit erfasst.',
                              style: TextStyle(color: Colors.black54))
                        ]
                      : sessions.map(_session).toList()),
              _InfoCard(
                  title: 'Aktivität',
                  children: _activities(item['activities'])),
            ]),
      ),
    );
  }

  Widget _statusActions(String status) {
    final next = <String, String>{
      'Draft': 'Scheduled',
      'Scheduled': 'VehicleExpected',
      'VehicleExpected': 'VehicleReceived',
      'VehicleReceived': 'WaitingForDiagnosis',
      'WaitingForDiagnosis': 'WaitingForCustomerApproval',
      'WaitingForCustomerApproval': 'ReadyForWork',
      'ReadyForWork': 'InProgress',
      'InProgress': 'QualityControl',
      'WaitingForParts': 'ReadyForWork',
      'QualityControl': 'ReadyForPickup',
      'ReadyForPickup': 'Completed'
    }[status];
    if (next == null) return const SizedBox.shrink();
    return Padding(
        padding: const EdgeInsets.only(bottom: 12),
        child: SizedBox(
            width: double.infinity,
            child: FilledButton.icon(
                onPressed: busy
                    ? null
                    : () => run(() => ref
                        .read(workOrderRepositoryProvider)
                        .changeStatus(widget.id, next)),
                icon: const Icon(Icons.arrow_forward),
                label: Text('Status: ${_statusText(next)}'))));
  }

  Future<void> _addOperationDialog() async {
    final title = TextEditingController();
    final description = TextEditingController();
    final minutes = TextEditingController(text: '60');
    final result = await showDialog<Map<String, dynamic>>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Arbeitsposition hinzufügen'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: title,
                autofocus: true,
                decoration: const InputDecoration(labelText: 'Bezeichnung'),
              ),
              TextField(
                controller: description,
                decoration: const InputDecoration(labelText: 'Beschreibung'),
                maxLines: 2,
              ),
              TextField(
                controller: minutes,
                decoration: const InputDecoration(labelText: 'Minuten'),
                keyboardType: TextInputType.number,
              ),
            ],
          ),
        ),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(context),
              child: const Text('Abbrechen')),
          FilledButton(
            onPressed: () {
              final value = int.tryParse(minutes.text);
              if (title.text.trim().isEmpty || value == null || value <= 0) {
                return;
              }
              Navigator.pop(context, {
                'title': title.text.trim(),
                'description': description.text.trim(),
                'minutes': value,
              });
            },
            child: const Text('Hinzufügen'),
          ),
        ],
      ),
    );
    title.dispose();
    description.dispose();
    minutes.dispose();
    if (result == null || !mounted) return;
    await run(() => ref.read(workOrderRepositoryProvider).addOperation(
          orderId: widget.id,
          title: result['title'] as String,
          description: (result['description'] as String).isEmpty
              ? null
              : result['description'] as String,
          estimatedMinutes: result['minutes'] as int,
        ));
  }

  Future<void> _addLineItemDialog() async {
    final description = TextEditingController();
    final quantity = TextEditingController(text: '1');
    final unitPrice = TextEditingController(text: '0');
    final result = await showDialog<Map<String, dynamic>>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Kostenposition hinzufügen'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: description,
                autofocus: true,
                decoration: const InputDecoration(labelText: 'Beschreibung'),
              ),
              TextField(
                controller: quantity,
                decoration: const InputDecoration(labelText: 'Menge'),
                keyboardType:
                    const TextInputType.numberWithOptions(decimal: true),
              ),
              TextField(
                controller: unitPrice,
                decoration:
                    const InputDecoration(labelText: 'Nettopreis pro Einheit'),
                keyboardType:
                    const TextInputType.numberWithOptions(decimal: true),
              ),
            ],
          ),
        ),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(context),
              child: const Text('Abbrechen')),
          FilledButton(
            onPressed: () {
              final parsedQuantity =
                  double.tryParse(quantity.text.replaceAll(',', '.'));
              final parsedPrice =
                  double.tryParse(unitPrice.text.replaceAll(',', '.'));
              if (description.text.trim().isEmpty ||
                  parsedQuantity == null ||
                  parsedQuantity <= 0 ||
                  parsedPrice == null ||
                  parsedPrice < 0) {
                return;
              }
              Navigator.pop(context, {
                'description': description.text.trim(),
                'quantity': parsedQuantity,
                'price': parsedPrice,
              });
            },
            child: const Text('Hinzufügen'),
          ),
        ],
      ),
    );
    description.dispose();
    quantity.dispose();
    unitPrice.dispose();
    if (result == null || !mounted) return;
    await run(() => ref.read(workOrderRepositoryProvider).addLineItem(
          orderId: widget.id,
          lineType: 'Labor',
          description: result['description'] as String,
          quantity: result['quantity'] as double,
          unit: 'Stk.',
          unitPriceNet: result['price'] as double,
          taxRate: 19,
          requiresApproval: false,
        ));
  }

  Widget _workflowCard(String status) {
    const steps = [
      'VehicleReceived',
      'WaitingForDiagnosis',
      'WaitingForCustomerApproval',
      'InProgress',
      'QualityControl',
      'ReadyForPickup',
    ];
    final current = steps.indexOf(status);
    return _InfoCard(title: 'Arbeitsworkflow', children: [
      SizedBox(
        height: 86,
        child: ListView.separated(
          scrollDirection: Axis.horizontal,
          itemCount: steps.length,
          separatorBuilder: (_, __) => const SizedBox(width: 8),
          itemBuilder: (_, index) {
            final done = current >= index && current >= 0;
            final active = current == index;
            return Container(
              width: 142,
              padding: const EdgeInsets.all(10),
              decoration: BoxDecoration(
                color: active
                    ? const Color(0xffe8e5ff)
                    : done
                        ? const Color(0xffe9f5ee)
                        : Colors.white,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(
                    color: active ? const Color(0xff6557e8) : Colors.black12),
              ),
              child: Row(children: [
                Icon(done ? Icons.check_circle : Icons.radio_button_unchecked,
                    size: 18,
                    color: active
                        ? const Color(0xff6557e8)
                        : done
                            ? Colors.green
                            : Colors.black26),
                const SizedBox(width: 7),
                Expanded(
                    child: Text(_statusText(steps[index]),
                        style: const TextStyle(
                            fontSize: 12, fontWeight: FontWeight.w700))),
              ]),
            );
          },
        ),
      ),
    ]);
  }

  Widget _operation(Map raw, String orderId) {
    final id = raw['id'].toString();
    final title = raw['title']?.toString() ?? 'Arbeitsposition';
    final status = label(raw['status']);
    return ListTile(
        contentPadding: EdgeInsets.zero,
        leading: Icon(
            status == 'Completed' ? Icons.check_circle : Icons.build_outlined,
            color: status == 'Completed' ? Colors.green : null),
        title: Text(title),
        subtitle: Text(
            '${raw['estimatedMinutes'] ?? 0} Minuten · ${_statusText(status)}'),
        trailing: status == 'Completed'
            ? null
            : OutlinedButton(
                onPressed: busy
                    ? null
                    : () => run(() => ref
                        .read(workOrderRepositoryProvider)
                        .changeOperationStatus(
                            orderId,
                            id,
                            status == 'InProgress'
                                ? 'Completed'
                                : 'InProgress')),
                child: Text(status == 'InProgress' ? 'Fertig' : 'Start')));
  }

  Widget _session(Map raw) => ListTile(
      contentPadding: EdgeInsets.zero,
      leading: const Icon(Icons.timer_outlined),
      title: Text(raw['operationName']?.toString() ?? 'Arbeitszeit'),
      subtitle: Text(
          '${_date(raw['startedAt'])} · ${_duration(raw['elapsedSeconds'])}'),
      trailing: Text(_statusText(label(raw['status']))));
  List<Widget> _activities(dynamic value) => (value as List? ?? const [])
      .whereType<Map>()
      .take(10)
      .map((raw) => ListTile(
          contentPadding: EdgeInsets.zero,
          dense: true,
          leading: const Icon(Icons.history, size: 19),
          title: Text(raw['message']?.toString() ?? ''),
          subtitle: Text(_date(raw['createdAt']))))
      .toList();
  Widget _line(IconData icon, dynamic value) => ListTile(
      contentPadding: EdgeInsets.zero,
      leading: Icon(icon),
      title: Text(value?.toString().trim().isNotEmpty == true
          ? value.toString()
          : 'Nicht angegeben'));
  Widget _textBlock(String title, dynamic value) => Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
        const SizedBox(height: 3),
        Text(value.toString())
      ]));
  String _vehicle(dynamic value) => value is Map
      ? [value['manufacturer'], value['model'], value['licensePlate']]
          .whereType<Object>()
          .join(' ')
      : value?.toString() ?? '';
  String _date(dynamic value) {
    if (value == null) return '—';
    final date = DateTime.tryParse(value.toString())?.toLocal();
    return date == null
        ? value.toString()
        : '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.${date.year} ${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}';
  }

  String _duration(dynamic seconds) {
    final value = (seconds as num?)?.toInt() ?? 0;
    return '${value ~/ 3600}h ${((value % 3600) ~/ 60)}m';
  }

  String _statusText(String value) =>
      {
        'Draft': 'Entwurf',
        'Scheduled': 'Geplant',
        'VehicleExpected': 'Fahrzeug erwartet',
        'VehicleReceived': 'Fahrzeug angenommen',
        'WaitingForDiagnosis': 'Diagnose',
        'WaitingForCustomerApproval': 'Warten auf Freigabe',
        'WaitingForParts': 'Warten auf Teile',
        'ReadyForWork': 'Bereit zur Arbeit',
        'InProgress': 'In Bearbeitung',
        'QualityControl': 'Qualitätskontrolle',
        'ReadyForPickup': 'Abholbereit',
        'Completed': 'Abgeschlossen',
        'Cancelled': 'Storniert',
        'Planned': 'Geplant',
        'Paused': 'Pausiert',
        'Active': 'Aktiv',
        'Stopped': 'Beendet'
      }[value] ??
      value;
}

class _InfoCard extends StatelessWidget {
  const _InfoCard({required this.title, required this.children});
  final String title;
  final List<Widget> children;
  @override
  Widget build(BuildContext context) => Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
          padding: const EdgeInsets.all(16),
          child:
              Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(title,
                style:
                    const TextStyle(fontWeight: FontWeight.w800, fontSize: 16)),
            const SizedBox(height: 10),
            ...children
          ])));
}

class _DetailChip extends StatelessWidget {
  const _DetailChip({required this.text, required this.color});
  final String text;
  final Color color;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 5),
        decoration: BoxDecoration(
            color: color.withAlpha(28),
            borderRadius: BorderRadius.circular(20)),
        child: Text(text,
            style: TextStyle(
                color: color, fontSize: 12, fontWeight: FontWeight.w700)),
      );
}
