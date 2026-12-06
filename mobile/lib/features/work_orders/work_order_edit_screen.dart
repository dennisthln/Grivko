import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'work_order_controller.dart';

class WorkOrderEditScreen extends ConsumerStatefulWidget {
  const WorkOrderEditScreen({required this.id, super.key});

  final String id;

  @override
  ConsumerState<WorkOrderEditScreen> createState() =>
      _WorkOrderEditScreenState();
}

class _WorkOrderEditScreenState extends ConsumerState<WorkOrderEditScreen> {
  final formKey = GlobalKey<FormState>();
  final title = TextEditingController();
  final description = TextEditingController();
  final complaint = TextEditingController();
  final diagnosis = TextEditingController();
  final internalNotes = TextEditingController();
  final estimatedMinutes = TextEditingController();
  String priority = 'Normal';
  DateTime? scheduledStart;
  DateTime? scheduledCompletion;
  bool loading = true;
  bool saving = false;
  String? error;

  @override
  void initState() {
    super.initState();
    load();
  }

  @override
  void dispose() {
    title.dispose();
    description.dispose();
    complaint.dispose();
    diagnosis.dispose();
    internalNotes.dispose();
    estimatedMinutes.dispose();
    super.dispose();
  }

  Future<void> load() async {
    try {
      final order =
          await ref.read(workOrderRepositoryProvider).detail(widget.id);
      if (!mounted) return;
      title.text = order['title']?.toString() ?? '';
      description.text = order['description']?.toString() ?? '';
      complaint.text = order['customerComplaint']?.toString() ?? '';
      diagnosis.text = order['diagnosis']?.toString() ?? '';
      internalNotes.text = order['internalNotes']?.toString() ?? '';
      estimatedMinutes.text =
          (order['estimatedMinutes'] as num?)?.toString() ?? '0';
      priority = order['priority']?.toString() ?? 'Normal';
      scheduledStart =
          DateTime.tryParse(order['scheduledStart']?.toString() ?? '');
      scheduledCompletion =
          DateTime.tryParse(order['scheduledCompletion']?.toString() ?? '');
      setState(() => loading = false);
    } catch (exception) {
      if (mounted) {
        setState(() {
          loading = false;
          error = exception.toString();
        });
      }
    }
  }

  Future<void> save() async {
    if (!formKey.currentState!.validate()) return;
    setState(() {
      saving = true;
      error = null;
    });
    try {
      await ref.read(workOrderRepositoryProvider).update(widget.id, {
        'title': title.text.trim(),
        'description': _nullable(description.text),
        'customerComplaint': _nullable(complaint.text),
        'diagnosis': _nullable(diagnosis.text),
        'internalNotes': _nullable(internalNotes.text),
        'priority': priority,
        'scheduledStart': scheduledStart?.toUtc().toIso8601String(),
        'scheduledCompletion': scheduledCompletion?.toUtc().toIso8601String(),
        'estimatedMinutes': int.tryParse(estimatedMinutes.text) ?? 0,
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (exception) {
      if (mounted) {
        setState(() {
          saving = false;
          error = exception.toString();
        });
      }
    }
  }

  String? _nullable(String value) => value.trim().isEmpty ? null : value.trim();

  @override
  Widget build(BuildContext context) {
    if (loading) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    return Scaffold(
      appBar: AppBar(title: const Text('Auftrag bearbeiten')),
      body: Form(
        key: formKey,
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 32),
          children: [
            if (error != null)
              Card(
                color: Theme.of(context).colorScheme.errorContainer,
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Text('Speichern fehlgeschlagen: $error'),
                ),
              ),
            TextFormField(
              controller: title,
              decoration: const InputDecoration(labelText: 'Titel'),
              validator: (value) => value == null || value.trim().isEmpty
                  ? 'Titel erforderlich'
                  : null,
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              initialValue:
                  const ['Low', 'Normal', 'High', 'Urgent'].contains(priority)
                      ? priority
                      : 'Normal',
              decoration: const InputDecoration(labelText: 'Priorität'),
              items: const [
                DropdownMenuItem(value: 'Low', child: Text('Niedrig')),
                DropdownMenuItem(value: 'Normal', child: Text('Normal')),
                DropdownMenuItem(value: 'High', child: Text('Hoch')),
                DropdownMenuItem(value: 'Urgent', child: Text('Dringend')),
              ],
              onChanged: saving
                  ? null
                  : (value) => setState(() => priority = value ?? 'Normal'),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: estimatedMinutes,
              decoration: const InputDecoration(
                  labelText: 'Geplante Arbeitszeit (Minuten)'),
              keyboardType: TextInputType.number,
              validator: (value) => int.tryParse(value ?? '') == null
                  ? 'Bitte eine Zahl eingeben'
                  : null,
            ),
            const SizedBox(height: 12),
            _multiline(description, 'Beschreibung'),
            _multiline(complaint, 'Kundenbeanstandung'),
            _multiline(diagnosis, 'Diagnose / Befund'),
            _multiline(internalNotes, 'Interne Notiz'),
            const SizedBox(height: 14),
            FilledButton.icon(
              onPressed: saving ? null : save,
              icon: saving
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.save_outlined),
              label: Text(saving ? 'Speichern…' : 'Änderungen speichern'),
            ),
          ],
        ),
      ),
    );
  }

  Widget _multiline(TextEditingController controller, String label) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: TextFormField(
        controller: controller,
        minLines: 2,
        maxLines: 5,
        decoration: InputDecoration(labelText: label),
      ),
    );
  }
}
