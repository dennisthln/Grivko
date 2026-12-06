import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'calendar_screen.dart';
import 'productivity_repository.dart';

class TasksScreen extends ConsumerStatefulWidget {
  const TasksScreen({super.key});
  @override
  ConsumerState<TasksScreen> createState() => _TasksScreenState();
}

class _TasksScreenState extends ConsumerState<TasksScreen> {
  static const columns = [
    ('Open', 'Offen'),
    ('Planned', 'Geplant'),
    ('InProgress', 'In Arbeit'),
    ('Blocked', 'Blockiert'),
    ('Completed', 'Erledigt'),
  ];
  List<Map<String, dynamic>> tasks = [];
  bool loading = true;
  Object? error;
  String? draggingTaskId;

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
      final data = await ref.read(productivityRepositoryProvider).tasks();
      if (mounted) {
        setState(() {
          tasks = data;
          loading = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          error = e;
          loading = false;
        });
      }
    }
  }

  Future<void> complete(Map<String, dynamic> task) async {
    await moveTask(task, task['status'] == 'Completed' ? 'Open' : 'Completed');
  }

  Future<void> moveTask(Map<String, dynamic> task, String status) async {
    try {
      await ref
          .read(productivityRepositoryProvider)
          .changeTaskStatus(task['id'].toString(), status);
      await load();
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text('Aufgabe konnte nicht aktualisiert werden: $e')));
      }
    }
  }

  Future<void> createTask() async {
    final result = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: Colors.transparent,
      builder: (_) => _CreateTaskSheet(
        repository: ref.read(productivityRepositoryProvider),
      ),
    );
    if (result == true) await load();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Aufgaben'), actions: [
          IconButton(onPressed: createTask, icon: const Icon(Icons.add_task)),
          IconButton(onPressed: load, icon: const Icon(Icons.refresh))
        ]),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : error != null
                ? Center(
                    child: TextButton(
                        onPressed: load,
                        child: const Text('Aufgaben erneut laden')))
                : RefreshIndicator(
                    onRefresh: load,
                    child: tasks.isEmpty
                        ? const _TaskEmpty()
                        : ListView(
                            padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
                            children: [
                                const Text('DEINE TO-DOS',
                                    style: TextStyle(
                                        fontSize: 11,
                                        letterSpacing: 1.4,
                                        fontWeight: FontWeight.w800,
                                        color: Colors.black45)),
                                const SizedBox(height: 10),
                                SizedBox(
                                  height: 520,
                                  child: SingleChildScrollView(
                                    scrollDirection: Axis.horizontal,
                                    child: Row(
                                      crossAxisAlignment:
                                          CrossAxisAlignment.start,
                                      children: columns
                                          .map((column) =>
                                              _column(column.$1, column.$2))
                                          .toList(),
                                    ),
                                  ),
                                ),
                              ])),
      );

  Widget _column(String status, String title) {
    final columnTasks = tasks
        .where((task) => (task['status']?.toString() ?? 'Open') == status)
        .toList();
    final highlighted = draggingTaskId != null;
    return DragTarget<Map<String, dynamic>>(
      onWillAcceptWithDetails: (_) => true,
      onAcceptWithDetails: (details) => moveTask(details.data, status),
      builder: (context, candidates, rejects) => Container(
        width: 320,
        margin: const EdgeInsets.only(right: 12),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: candidates.isNotEmpty
              ? const Color(0xffeceaff)
              : const Color(0xfff1f1f8),
          borderRadius: BorderRadius.circular(16),
          border: Border.all(
              color: candidates.isNotEmpty
                  ? const Color(0xff6557e8)
                  : Colors.transparent),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Text(title,
                    style: const TextStyle(fontWeight: FontWeight.w800)),
                CircleAvatar(
                    radius: 13,
                    backgroundColor: Colors.white,
                    child: Text('${columnTasks.length}',
                        style: const TextStyle(fontSize: 11))),
              ],
            ),
            const SizedBox(height: 12),
            if (columnTasks.isEmpty)
              Container(
                width: double.infinity,
                padding: const EdgeInsets.symmetric(vertical: 28),
                decoration: BoxDecoration(
                    border: Border.all(color: Colors.black12),
                    borderRadius: BorderRadius.circular(12)),
                child: Text(highlighted ? 'Hier ablegen' : 'Keine Aufgaben',
                    textAlign: TextAlign.center,
                    style: const TextStyle(color: Colors.black45)),
              )
            else
              ...columnTasks.map((task) => _draggableTask(task)),
          ],
        ),
      ),
    );
  }

  Widget _draggableTask(Map<String, dynamic> task) =>
      LongPressDraggable<Map<String, dynamic>>(
        data: task,
        onDragStarted: () =>
            setState(() => draggingTaskId = task['id'].toString()),
        onDragEnd: (_) => setState(() => draggingTaskId = null),
        feedback: Material(
            color: Colors.transparent,
            child: SizedBox(width: 300, child: _taskCard(task))),
        childWhenDragging: Opacity(opacity: .35, child: _taskCard(task)),
        child: _taskCard(task),
      );

  Widget _taskCard(Map<String, dynamic> task) {
    final status = task['status']?.toString() ?? 'Open';
    final done = status == 'Completed';
    final due = DateTime.tryParse(task['dueAt']?.toString() ?? '')?.toLocal();
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(14, 14, 14, 10),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Text(
                    task['title']?.toString() ?? 'Aufgabe',
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                        fontWeight: FontWeight.w800,
                        height: 1.2,
                        decoration: done ? TextDecoration.lineThrough : null),
                  ),
                ),
                const SizedBox(width: 8),
                _priority(task['priority']?.toString() ?? 'Normal'),
              ],
            ),
            if (task['description']?.toString().trim().isNotEmpty == true)
              Padding(
                padding: const EdgeInsets.only(top: 9),
                child: Text(task['description'].toString(),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(
                        color: Colors.black54, fontSize: 12, height: 1.3)),
              ),
            const SizedBox(height: 11),
            Text(
                [
                  _status(status),
                  if (due != null) 'Fällig ${_date(due)}',
                  if ((task['estimatedMinutes'] as num?)?.toInt() != null)
                    '${task['estimatedMinutes']} min'
                ].join(' · '),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(color: Colors.black54, fontSize: 11)),
            const SizedBox(height: 5),
            Align(
              alignment: Alignment.centerRight,
              child: IconButton(
                visualDensity: VisualDensity.compact,
                onPressed: () => complete(task),
                tooltip: done ? 'Wieder öffnen' : 'Erledigt markieren',
                icon: Icon(
                    done ? Icons.check_circle : Icons.radio_button_unchecked,
                    color: done ? Colors.green : const Color(0xff6557e8),
                    size: 25),
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _priority(String value) => Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 5),
      decoration: BoxDecoration(
          color: (value == 'Urgent' || value == 'High'
                  ? Colors.orange
                  : Colors.blueGrey)
              .withAlpha(25),
          borderRadius: BorderRadius.circular(20)),
      child: Text(
          value == 'Urgent'
              ? 'Dringend'
              : value == 'High'
                  ? 'Hoch'
                  : value == 'Low'
                      ? 'Niedrig'
                      : 'Normal',
          style: const TextStyle(fontSize: 11, fontWeight: FontWeight.w700)));
  String _status(String value) =>
      {
        'Open': 'Offen',
        'Planned': 'Geplant',
        'InProgress': 'In Bearbeitung',
        'Blocked': 'Blockiert',
        'Completed': 'Erledigt',
        'Cancelled': 'Storniert'
      }[value] ??
      value;
  String _date(DateTime date) =>
      '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.${date.year}';
}

class _CreateTaskSheet extends StatefulWidget {
  const _CreateTaskSheet({required this.repository});

  final ProductivityRepository repository;

  @override
  State<_CreateTaskSheet> createState() => _CreateTaskSheetState();
}

class _CreateTaskSheetState extends State<_CreateTaskSheet> {
  final titleController = TextEditingController();
  final descriptionController = TextEditingController();
  final minutesController = TextEditingController(text: '15');
  String priority = 'Normal';
  DateTime? dueAt;
  bool saving = false;

  @override
  void dispose() {
    titleController.dispose();
    descriptionController.dispose();
    minutesController.dispose();
    super.dispose();
  }

  Future<void> save() async {
    final title = titleController.text.trim();
    if (title.isEmpty) return;
    setState(() => saving = true);
    try {
      await widget.repository.createTask(
        title: title,
        description: descriptionController.text.trim().isEmpty
            ? null
            : descriptionController.text.trim(),
        priority: priority,
        dueAt: dueAt,
        estimatedMinutes: int.tryParse(minutesController.text) ?? 15,
      );
      if (mounted) Navigator.pop(context, true);
    } catch (exception) {
      if (mounted) {
        setState(() => saving = false);
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text('Todo konnte nicht angelegt werden: $exception')));
      }
    }
  }

  @override
  Widget build(BuildContext context) => Container(
        padding: EdgeInsets.fromLTRB(
            20, 10, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
        decoration: const BoxDecoration(
          color: Color(0xfff8f8fd),
          borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
        ),
        child: SingleChildScrollView(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Center(
                child: Container(
                    width: 38,
                    height: 4,
                    decoration: BoxDecoration(
                        color: Colors.black12,
                        borderRadius: BorderRadius.circular(4))),
              ),
              const SizedBox(height: 20),
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  const Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text('Neues Todo',
                          style: TextStyle(
                              fontSize: 24, fontWeight: FontWeight.w800)),
                      SizedBox(height: 4),
                      Text('Was soll erledigt werden?',
                          style: TextStyle(color: Colors.black54)),
                    ],
                  ),
                  IconButton(
                      onPressed: () => Navigator.pop(context),
                      icon: const Icon(Icons.close)),
                ],
              ),
              const SizedBox(height: 22),
              const Text('TITEL',
                  style: TextStyle(
                      fontSize: 11,
                      letterSpacing: 1.2,
                      fontWeight: FontWeight.w800,
                      color: Colors.black45)),
              const SizedBox(height: 7),
              TextField(
                controller: titleController,
                autofocus: true,
                textInputAction: TextInputAction.next,
                onChanged: (_) => setState(() {}),
                decoration: const InputDecoration(
                    hintText: 'z. B. Hebebühne prüfen',
                    prefixIcon: Icon(Icons.check_circle_outline)),
              ),
              const SizedBox(height: 18),
              const Text('DETAILS',
                  style: TextStyle(
                      fontSize: 11,
                      letterSpacing: 1.2,
                      fontWeight: FontWeight.w800,
                      color: Colors.black45)),
              const SizedBox(height: 7),
              TextField(
                controller: descriptionController,
                maxLines: 3,
                decoration: const InputDecoration(
                    hintText: 'Optionale Notiz oder Arbeitsanweisung…'),
              ),
              const SizedBox(height: 18),
              const Text('PRIORITÄT',
                  style: TextStyle(
                      fontSize: 11,
                      letterSpacing: 1.2,
                      fontWeight: FontWeight.w800,
                      color: Colors.black45)),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                children: [
                  ('Low', 'Niedrig'),
                  ('Normal', 'Normal'),
                  ('High', 'Hoch'),
                  ('Urgent', 'Dringend'),
                ]
                    .map((item) => ChoiceChip(
                          label: Text(item.$2),
                          selected: priority == item.$1,
                          onSelected: (_) => setState(() => priority = item.$1),
                        ))
                    .toList(),
              ),
              const SizedBox(height: 18),
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: minutesController,
                      keyboardType: TextInputType.number,
                      decoration: const InputDecoration(
                          labelText: 'Aufwand', suffixText: 'Min.'),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () async {
                        final picked = await showDatePicker(
                            context: context,
                            firstDate: DateTime.now(),
                            lastDate:
                                DateTime.now().add(const Duration(days: 730)),
                            initialDate: dueAt ?? DateTime.now());
                        if (picked != null) setState(() => dueAt = picked);
                      },
                      icon: const Icon(Icons.event_outlined),
                      label: Text(dueAt == null ? 'Fälligkeit' : _date(dueAt!)),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 24),
              SizedBox(
                width: double.infinity,
                height: 52,
                child: FilledButton.icon(
                  onPressed: saving || titleController.text.trim().isEmpty
                      ? null
                      : save,
                  icon: saving
                      ? const SizedBox(
                          width: 18,
                          height: 18,
                          child: CircularProgressIndicator(strokeWidth: 2))
                      : const Icon(Icons.add),
                  label: Text(saving ? 'Wird angelegt…' : 'Todo anlegen'),
                ),
              ),
            ],
          ),
        ),
      );

  String _date(DateTime date) =>
      '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.';
}

class _TaskEmpty extends StatelessWidget {
  const _TaskEmpty();
  @override
  Widget build(BuildContext context) => ListView(children: const [
        Padding(
            padding: EdgeInsets.only(top: 120),
            child: Column(children: [
              Icon(Icons.task_alt, size: 56, color: Colors.black26),
              SizedBox(height: 14),
              Text('Alles erledigt',
                  style: TextStyle(fontWeight: FontWeight.w800)),
              SizedBox(height: 5),
              Text('Aktuell stehen keine offenen Aufgaben an.',
                  style: TextStyle(color: Colors.black54))
            ]))
      ]);
}
