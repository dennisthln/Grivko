import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:record/record.dart';
import 'package:go_router/go_router.dart';
import 'package:path_provider/path_provider.dart';
import '../auth/auth_controller.dart';
import 'ai_vehicle_intake_repository.dart';

enum _IntakeState { idle, recording, transcribing, generating }

class AiVehicleIntakeScreen extends ConsumerStatefulWidget {
  const AiVehicleIntakeScreen({super.key});
  @override
  ConsumerState<AiVehicleIntakeScreen> createState() =>
      _AiVehicleIntakeScreenState();
}

class _AiVehicleIntakeScreenState extends ConsumerState<AiVehicleIntakeScreen> {
  final recorder = AudioRecorder();
  Timer? timer;
  DateTime? recordingStarted;
  String? recordingPath;
  Duration recordingDuration = Duration.zero;
  _IntakeState state = _IntakeState.idle;
  String? error;

  @override
  void dispose() {
    timer?.cancel();
    recorder.dispose();
    super.dispose();
  }

  Future<void> toggleRecording() async {
    if (state == _IntakeState.recording) {
      await stopRecording();
      return;
    }
    if (!await recorder.hasPermission()) {
      setState(() => error =
          'Bitte erlaube Grivko den Mikrofonzugriff in den Geräteeinstellungen.');
      return;
    }
    final directory = (await getTemporaryDirectory()).path;
    final path =
        '$directory/grivko-vehicle-intake-${DateTime.now().millisecondsSinceEpoch}.m4a';
    await recorder.start(const RecordConfig(encoder: AudioEncoder.aacLc),
        path: path);
    recordingStarted = DateTime.now();
    recordingPath = path;
    timer?.cancel();
    timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted && recordingStarted != null) {
        setState(() =>
            recordingDuration = DateTime.now().difference(recordingStarted!));
      }
    });
    setState(() {
      state = _IntakeState.recording;
      error = null;
    });
  }

  Future<void> stopRecording() async {
    timer?.cancel();
    final path = await recorder.stop();
    if (!mounted) return;
    setState(() => state = _IntakeState.transcribing);
    if (path == null || path.isEmpty) {
      setState(() {
        state = _IntakeState.idle;
        error = 'Die Aufnahme war leer.';
      });
      return;
    }
    try {
      final text =
          await ref.read(aiVehicleIntakeRepositoryProvider).transcribe(path);
      if (text.trim().isEmpty) {
        throw Exception('Die Aufnahme enthielt keinen verständlichen Text.');
      }
      if (!mounted) return;
      setState(() {
        state = _IntakeState.generating;
        recordingPath = path;
      });
      await createDraft(text);
    } catch (exception) {
      if (mounted) {
        setState(() {
          state = _IntakeState.idle;
          error = 'Sprache konnte nicht erkannt werden: $exception';
        });
      }
    }
  }

  Future<void> createDraft(String text) async {
    FocusManager.instance.primaryFocus?.unfocus();
    try {
      final draft =
          await ref.read(aiVehicleIntakeRepositoryProvider).generate(text);
      if (mounted) {
        await Navigator.of(context).push(MaterialPageRoute(
            builder: (_) => AiVehicleIntakeReviewScreen(draft: draft)));
        if (mounted) setState(() => state = _IntakeState.idle);
      }
    } catch (exception) {
      if (mounted) {
        setState(() {
          state = _IntakeState.idle;
          error = 'Die Anfrage konnte nicht analysiert werden: $exception';
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('AI-Fahrzeugannahme')),
        body: ListView(
          padding: const EdgeInsets.fromLTRB(18, 16, 18, 30),
          children: [
            const Text('Beschreibe die Kundenanfrage per Sprache oder Text.',
                style: TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
            const SizedBox(height: 6),
            const Text(
                'Grivko erstellt daraus automatisch einen bearbeitbaren Auftrag.',
                style: TextStyle(color: Colors.black54)),
            const SizedBox(height: 24),
            _recordCard(),
            if (error != null) ...[
              const SizedBox(height: 12),
              _Message(text: error!, color: Colors.red),
            ],
          ],
        ),
      );

  Widget _recordCard() {
    final recording = state == _IntakeState.recording;
    final processing = state == _IntakeState.transcribing;
    return Card(
      color: recording ? const Color(0xfffff0f0) : const Color(0xffeeedff),
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(children: [
          Icon(recording ? Icons.graphic_eq : Icons.mic_none,
              size: 42,
              color: recording ? Colors.redAccent : const Color(0xff6557e8)),
          const SizedBox(height: 10),
          Text(
              recording
                  ? 'Aufnahme läuft … ${_formatDuration(recordingDuration)}'
                  : processing
                      ? 'Sprache wird erkannt …'
                      : state == _IntakeState.generating
                          ? 'Auftrag wird vorbereitet …'
                          : 'Aufnahme starten',
              style: const TextStyle(fontWeight: FontWeight.w800)),
          const SizedBox(height: 4),
          Text(
              recording
                  ? 'Tippe zum Beenden der Aufnahme.'
                  : 'Einmal sprechen – Grivko erstellt danach automatisch den Auftragsentwurf.',
              textAlign: TextAlign.center,
              style: const TextStyle(color: Colors.black54, fontSize: 12)),
          const SizedBox(height: 14),
          OutlinedButton.icon(
              onPressed: processing || state == _IntakeState.generating
                  ? null
                  : toggleRecording,
              icon: Icon(recording ? Icons.stop : Icons.mic),
              label: Text(recording ? 'Aufnahme stoppen' : 'Aufnahme starten')),
        ]),
      ),
    );
  }

  String _formatDuration(Duration value) =>
      '${value.inMinutes.toString().padLeft(2, '0')}:${(value.inSeconds % 60).toString().padLeft(2, '0')}';
}

class AiVehicleIntakeReviewScreen extends ConsumerStatefulWidget {
  const AiVehicleIntakeReviewScreen({required this.draft, super.key});
  final VehicleIntakeDraft draft;
  @override
  ConsumerState<AiVehicleIntakeReviewScreen> createState() =>
      _AiVehicleIntakeReviewScreenState();
}

class _AiVehicleIntakeReviewScreenState
    extends ConsumerState<AiVehicleIntakeReviewScreen> {
  late final TextEditingController title;
  late final TextEditingController summary;
  late final TextEditingController complaint;
  late final TextEditingController notes;
  List<Map<String, dynamic>> customers = [];
  List<Map<String, dynamic>> vehicles = [];
  String? customerId;
  String? vehicleId;
  bool loading = true;
  bool saving = false;
  String? error;
  final followUpAnswers = <int, String>{};

  VehicleIntakeDraft get draft => widget.draft;

  @override
  void initState() {
    super.initState();
    title = TextEditingController(text: draft.title);
    summary = TextEditingController(text: draft.summary);
    complaint = TextEditingController(text: draft.customerComplaint);
    notes = TextEditingController(text: draft.additionalNotes.join('\n'));
    loadReferences();
  }

  @override
  void dispose() {
    title.dispose();
    summary.dispose();
    complaint.dispose();
    notes.dispose();
    super.dispose();
  }

  Future<void> loadReferences() async {
    try {
      final repo = ref.read(aiVehicleIntakeRepositoryProvider);
      final result = await Future.wait([repo.customers(), repo.vehicles()]);
      if (mounted) {
        setState(() {
          customers = result[0];
          vehicles = result[1];
          loading = false;
        });
      }
    } catch (exception) {
      if (mounted) {
        setState(() {
          loading = false;
          error =
              'Kunden und Fahrzeuge konnten nicht geladen werden: $exception';
        });
      }
    }
  }

  Future<void> save() async {
    if (customerId == null || vehicleId == null) {
      setState(() =>
          error = 'Bitte einen bestehenden Kunden und ein Fahrzeug auswählen.');
      return;
    }
    final services = draft.services
        .where(
            (service) => service.source != 'ai_suggestion' || service.approved)
        .map((service) => {
              'title': service.title,
              'description': service.description,
              'estimatedMinutes': 60
            })
        .toList();
    final followUpText = followUpAnswers.entries
        .where((entry) => entry.value.trim().isNotEmpty)
        .map((entry) =>
            '${draft.followUpQuestions[entry.key]}: ${entry.value.trim()}')
        .join('\n');
    final combinedNotes = [notes.text.trim(), followUpText]
        .where((value) => value.isNotEmpty)
        .join('\n');
    setState(() {
      saving = true;
      error = null;
    });
    try {
      await ref.read(aiVehicleIntakeRepositoryProvider).createWorkOrder(
          customerId: customerId!,
          vehicleId: vehicleId!,
          title: title.text.trim(),
          description: summary.text.trim(),
          complaint: complaint.text.trim(),
          notes: combinedNotes,
          priority: 'Normal',
          services: services);
      if (mounted) context.go('/work-orders');
    } catch (exception) {
      if (mounted) {
        setState(() {
          saving = false;
          error = 'Auftrag konnte nicht übernommen werden: $exception';
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Auftrag prüfen')),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : ListView(
                padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
                children: [
                    const _SectionTitle('Entwurf aus KI'),
                    _field(title, 'Auftragstitel'),
                    _field(summary, 'Zusammenfassung', lines: 4),
                    _field(complaint, 'Kundenbeanstandung', lines: 4),
                    const SizedBox(height: 18),
                    const _SectionTitle('Kunde & Fahrzeug'),
                    DropdownButtonFormField<String>(
                        initialValue: customerId,
                        decoration: const InputDecoration(
                            labelText: 'Bestehenden Kunden auswählen'),
                        items: customers
                            .map((item) => DropdownMenuItem(
                                value: item['id'].toString(),
                                child: Text(_customerName(item))))
                            .toList(),
                        onChanged: (value) =>
                            setState(() => customerId = value)),
                    const SizedBox(height: 12),
                    DropdownButtonFormField<String>(
                        initialValue: vehicleId,
                        decoration: const InputDecoration(
                            labelText: 'Bestehendes Fahrzeug auswählen'),
                        items: vehicles
                            .map((item) => DropdownMenuItem(
                                value: item['id'].toString(),
                                child: Text(_vehicleName(item))))
                            .toList(),
                        onChanged: (value) =>
                            setState(() => vehicleId = value)),
                    if (draft.vehicle.manufacturer.isNotEmpty ||
                        draft.vehicle.model.isNotEmpty)
                      Padding(
                          padding: const EdgeInsets.only(top: 8),
                          child: Text(
                              'KI erkannt: ${draft.vehicle.manufacturer} ${draft.vehicle.model} ${draft.vehicle.licensePlate}'
                                  .trim(),
                              style: const TextStyle(color: Colors.black54))),
                    const SizedBox(height: 18),
                    const _SectionTitle('Beanstandungen'),
                    ...draft.complaints.asMap().entries.map((entry) => Card(
                        child: Padding(
                            padding: const EdgeInsets.all(14),
                            child: Row(children: [
                              Expanded(
                                  child: TextFormField(
                                      initialValue: entry.value.description,
                                      maxLines: 3,
                                      decoration: const InputDecoration(
                                          labelText: 'Beanstandung'),
                                      onChanged: (value) =>
                                          entry.value.description = value)),
                              IconButton(
                                  onPressed: () => setState(() =>
                                      draft.complaints.removeAt(entry.key)),
                                  icon: const Icon(Icons.delete_outline))
                            ])))),
                    if (draft.complaints.isEmpty)
                      const Text('Keine strukturierten Beanstandungen erkannt.',
                          style: TextStyle(color: Colors.black54)),
                    const SizedBox(height: 18),
                    const _SectionTitle('Leistungen prüfen'),
                    ...draft.services
                        .asMap()
                        .entries
                        .map((entry) => _serviceCard(entry.key, entry.value)),
                    if (draft.existingDamages.isNotEmpty) ...[
                      const SizedBox(height: 18),
                      const _SectionTitle('Vorhandene Schäden'),
                      ...draft.existingDamages.map((damage) => Card(
                          child: ListTile(
                              leading: const Icon(Icons.warning_amber_outlined,
                                  color: Colors.orange),
                              title: Text(damage))))
                    ],
                    const SizedBox(height: 18),
                    const _SectionTitle('Notizen'),
                    _field(notes, 'Zusätzliche Notizen', lines: 4),
                    if (draft.followUpQuestions.isNotEmpty) ...[
                      const SizedBox(height: 18),
                      const _SectionTitle('Rückfragen'),
                      ...draft.followUpQuestions.asMap().entries.map((entry) =>
                          Card(
                              child: Padding(
                                  padding: const EdgeInsets.all(12),
                                  child: Column(
                                      crossAxisAlignment:
                                          CrossAxisAlignment.start,
                                      children: [
                                        Text(entry.value,
                                            style: const TextStyle(
                                                fontWeight: FontWeight.w700)),
                                        TextField(
                                            decoration: const InputDecoration(
                                                labelText:
                                                    'Antwort (optional)'),
                                            onChanged: (value) =>
                                                followUpAnswers[entry.key] =
                                                    value)
                                      ]))))
                    ],
                    if (error != null)
                      Padding(
                          padding: const EdgeInsets.only(top: 14),
                          child: _Message(text: error!, color: Colors.red)),
                    const SizedBox(height: 20),
                    FilledButton.icon(
                        onPressed: saving ? null : save,
                        icon: saving
                            ? const SizedBox(
                                width: 18,
                                height: 18,
                                child:
                                    CircularProgressIndicator(strokeWidth: 2))
                            : const Icon(Icons.assignment_turned_in),
                        label: Text(saving
                            ? 'Auftrag wird angelegt …'
                            : 'Auftrag übernehmen'),
                        style: FilledButton.styleFrom(
                            padding: const EdgeInsets.symmetric(vertical: 16))),
                  ]),
      );

  Widget _serviceCard(int index, VehicleIntakeService service) => Card(
      child: Padding(
          padding: const EdgeInsets.all(14),
          child:
              Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Expanded(
                  child: TextFormField(
                      initialValue: service.title,
                      decoration: const InputDecoration(labelText: 'Leistung'),
                      onChanged: (value) => service.title = value)),
              IconButton(
                  onPressed: () =>
                      setState(() => draft.services.removeAt(index)),
                  icon: const Icon(Icons.delete_outline)),
              if (service.source == 'ai_suggestion')
                Checkbox(
                    value: service.approved,
                    onChanged: (value) =>
                        setState(() => service.approved = value ?? false))
            ]),
            Text(
                service.source == 'ai_suggestion'
                    ? 'KI-Vorschlag – bitte bestätigen'
                    : 'Explizit genannte Leistung',
                style: TextStyle(
                    color:
                        service.source == 'ai_suggestion' && !service.approved
                            ? Colors.orange.shade800
                            : Colors.green.shade700,
                    fontSize: 11)),
            TextFormField(
                initialValue: service.description,
                decoration: const InputDecoration(labelText: 'Beschreibung'),
                onChanged: (value) => service.description = value)
          ])));
  Widget _field(TextEditingController controller, String label,
          {int lines = 1}) =>
      Padding(
          padding: const EdgeInsets.only(bottom: 12),
          child: TextField(
              controller: controller,
              maxLines: lines,
              decoration: InputDecoration(labelText: label)));
  String _customerName(Map<String, dynamic> item) => (item['companyName'] ??
          '${item['firstName'] ?? ''} ${item['lastName'] ?? ''}')
      .toString()
      .trim();
  String _vehicleName(Map<String, dynamic> item) =>
      [item['manufacturer'], item['model'], item['licensePlate']]
          .where((value) => value != null && value.toString().isNotEmpty)
          .join(' ');
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);
  final String text;
  @override
  Widget build(BuildContext context) => Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Text(text,
          style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800)));
}

class _Message extends StatelessWidget {
  const _Message({required this.text, required this.color});
  final String text;
  final Color color;
  @override
  Widget build(BuildContext context) =>
      Text(text, style: TextStyle(color: color));
}

final aiVehicleIntakeRepositoryProvider = Provider<AiVehicleIntakeRepository>(
    (ref) => AiVehicleIntakeRepository(ref.read(apiClientProvider)));
