import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import 'work_order_controller.dart';

class VehicleReceptionScreen extends ConsumerStatefulWidget {
  const VehicleReceptionScreen({required this.id, super.key});

  final String id;

  @override
  ConsumerState<VehicleReceptionScreen> createState() =>
      _VehicleReceptionScreenState();
}

class _VehicleReceptionScreenState
    extends ConsumerState<VehicleReceptionScreen> {
  Map<String, dynamic>? order;
  Object? error;
  bool loading = true;
  bool busy = false;
  bool checkedIn = false;
  bool checkedOut = false;
  final mileageIn = TextEditingController();
  final mileageOut = TextEditingController();
  final fuelLevel = TextEditingController();
  final existingDamage = TextEditingController();
  final keysAndAccessories = TextEditingController();
  final customerComplaint = TextEditingController();
  final handoverNotes = TextEditingController();
  final customerSignature = TextEditingController();
  final picker = ImagePicker();
  final photos = <String>[];
  final checklist = <String, bool>{
    'keys': false,
    'damage': false,
    'mileage': false,
    'documents': false,
  };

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
          await ref.read(workOrderRepositoryProvider).detail(widget.id);
      if (!mounted) return;
      setState(() {
        order = result;
        loading = false;
      });
      _loadReception(result['reception']);
    } catch (e) {
      if (mounted) {
        setState(() {
          error = e;
          loading = false;
        });
      }
    }
  }

  void _loadReception(dynamic raw) {
    if (raw is! Map) return;
    checkedIn = raw['checkedInAt'] != null;
    checkedOut = raw['checkedOutAt'] != null;
    mileageIn.text = raw['mileageIn']?.toString() ?? '';
    mileageOut.text = raw['mileageOut']?.toString() ?? '';
    fuelLevel.text = raw['fuelOrBatteryLevel']?.toString() ?? '';
    existingDamage.text = raw['existingDamage']?.toString() ?? '';
    keysAndAccessories.text = raw['keysAndAccessories']?.toString() ?? '';
    customerComplaint.text = raw['customerComplaint']?.toString() ?? '';
    handoverNotes.text = raw['handoverNotes']?.toString() ?? '';
    customerSignature.text = raw['customerSignature']?.toString() ?? '';
    photos
      ..clear()
      ..addAll((raw['photos'] as List?)?.whereType<String>() ?? const []);
    final rawChecklist = raw['checklist'] as Map?;
    if (rawChecklist != null) {
      checklist.addAll(rawChecklist.map(
        (key, value) => MapEntry(key.toString(), value == true),
      ));
    }
  }

  Future<void> save() async {
    setState(() => busy = true);
    try {
      await ref.read(workOrderRepositoryProvider).saveReception(widget.id, {
        'checkedIn': checkedIn,
        'checkedOut': checkedOut,
        'mileageIn': int.tryParse(mileageIn.text.trim()),
        'mileageOut': int.tryParse(mileageOut.text.trim()),
        'fuelOrBatteryLevel':
            double.tryParse(fuelLevel.text.trim().replaceAll(',', '.')),
        'existingDamage': _textOrNull(existingDamage.text),
        'keysAndAccessories': _textOrNull(keysAndAccessories.text),
        'customerComplaint': _textOrNull(customerComplaint.text),
        'handoverNotes': _textOrNull(handoverNotes.text),
        'customerSignature': _textOrNull(customerSignature.text),
        'photos': photos,
        'checklist': checklist,
      });
      await load();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(content: Text('Fahrzeugannahme gespeichert.')));
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text('Annahme konnte nicht gespeichert werden: $e')));
      }
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  String? _textOrNull(String value) =>
      value.trim().isEmpty ? null : value.trim();

  Future<void> addPhoto() async {
    if (photos.length >= 5) return;
    final source = await showModalBottomSheet<ImageSource>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Wrap(children: [
          ListTile(
              leading: const Icon(Icons.camera_alt),
              title: const Text('Kamera'),
              onTap: () => Navigator.pop(sheetContext, ImageSource.camera)),
          ListTile(
              leading: const Icon(Icons.photo_library),
              title: const Text('Galerie'),
              onTap: () => Navigator.pop(sheetContext, ImageSource.gallery)),
        ]),
      ),
    );
    if (source == null) return;
    final image = await picker.pickImage(
        source: source, imageQuality: 70, maxWidth: 1600, maxHeight: 1600);
    if (image == null) return;
    final bytes = await image.readAsBytes();
    if (!mounted) return;
    setState(() => photos.add('data:image/jpeg;base64,${base64Encode(bytes)}'));
  }

  @override
  void dispose() {
    mileageIn.dispose();
    mileageOut.dispose();
    fuelLevel.dispose();
    existingDamage.dispose();
    keysAndAccessories.dispose();
    customerComplaint.dispose();
    handoverNotes.dispose();
    customerSignature.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    if (loading) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    if (error != null || order == null) {
      return Scaffold(
          appBar: AppBar(title: const Text('Fahrzeugannahme')),
          body: Center(
              child: TextButton(
                  onPressed: load,
                  child: const Text('Fahrzeugannahme erneut laden'))));
    }
    final item = order!;
    return Scaffold(
      appBar: AppBar(
        title: const Text('Fahrzeugannahme'),
        actions: [
          IconButton(
              onPressed: busy ? null : save,
              icon: const Icon(Icons.save_outlined),
              tooltip: 'Speichern'),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: load,
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 30),
          children: [
            Text(item['orderNumber']?.toString() ?? 'Auftrag',
                style:
                    const TextStyle(fontSize: 23, fontWeight: FontWeight.w800)),
            const SizedBox(height: 4),
            Text(
                '${item['customerName'] ?? 'Unbekannter Kunde'} · ${_vehicle(item['vehicle'])}',
                style: const TextStyle(color: Colors.black54)),
            const SizedBox(height: 16),
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const Text('Annahme und Übergabe',
                          style: TextStyle(
                              fontWeight: FontWeight.w800, fontSize: 18)),
                      const SizedBox(height: 4),
                      const Text(
                          'Zustand, Schäden und Übergabe direkt am Fahrzeug dokumentieren.',
                          style: TextStyle(color: Colors.black54)),
                      const SizedBox(height: 12),
                      SwitchListTile.adaptive(
                          contentPadding: EdgeInsets.zero,
                          title: const Text('Fahrzeug angenommen'),
                          value: checkedIn,
                          onChanged: busy
                              ? null
                              : (value) => setState(() => checkedIn = value)),
                      SwitchListTile.adaptive(
                          contentPadding: EdgeInsets.zero,
                          title: const Text('Fahrzeug übergeben'),
                          value: checkedOut,
                          onChanged: busy
                              ? null
                              : (value) => setState(() => checkedOut = value)),
                      Row(children: [
                        Expanded(
                            child: _field('Km bei Annahme', mileageIn,
                                number: true)),
                        const SizedBox(width: 10),
                        Expanded(
                            child: _field('Km bei Übergabe', mileageOut,
                                number: true)),
                      ]),
                      _field('Tank-/Batteriestand %', fuelLevel, number: true),
                      _field('Kundenbeanstandung', customerComplaint, lines: 4),
                      _field('Vorhandene Schäden', existingDamage, lines: 4),
                      _field('Schlüssel und Zubehör', keysAndAccessories,
                          lines: 3),
                      _field('Übergabenotiz', handoverNotes, lines: 3),
                      _field('Kundensignatur / Referenz', customerSignature),
                      const SizedBox(height: 12),
                      const Text('Prüfcheckliste',
                          style: TextStyle(fontWeight: FontWeight.w700)),
                      ...checklist.keys.map((key) => CheckboxListTile(
                          contentPadding: EdgeInsets.zero,
                          dense: true,
                          title: Text(_checklistLabel(key)),
                          value: checklist[key],
                          onChanged: busy
                              ? null
                              : (value) => setState(
                                  () => checklist[key] = value ?? false))),
                      OutlinedButton.icon(
                          onPressed:
                              busy || photos.length >= 5 ? null : addPhoto,
                          icon: const Icon(Icons.add_a_photo_outlined),
                          label: Text('Foto hinzufügen (${photos.length}/5)')),
                      if (photos.isNotEmpty) _photoStrip(),
                    ]),
              ),
            ),
            const SizedBox(height: 8),
            SizedBox(
                width: double.infinity,
                child: FilledButton.icon(
                    onPressed: busy ? null : save,
                    icon: const Icon(Icons.save_outlined),
                    label: Text(
                        busy ? 'Speichern…' : 'Fahrzeugannahme speichern'))),
          ],
        ),
      ),
    );
  }

  Widget _field(String label, TextEditingController controller,
          {bool number = false, int lines = 1}) =>
      Padding(
        padding: const EdgeInsets.only(top: 9),
        child: TextField(
            controller: controller,
            keyboardType: number
                ? const TextInputType.numberWithOptions(decimal: true)
                : TextInputType.text,
            maxLines: lines,
            decoration: InputDecoration(labelText: label)),
      );

  Widget _photoStrip() => Padding(
        padding: const EdgeInsets.only(top: 12),
        child: SizedBox(
          height: 82,
          child: ListView.separated(
              scrollDirection: Axis.horizontal,
              itemCount: photos.length,
              separatorBuilder: (_, __) => const SizedBox(width: 8),
              itemBuilder: (_, index) => Stack(children: [
                    ClipRRect(
                        borderRadius: BorderRadius.circular(8),
                        child: Image.memory(_photoBytes(photos[index]),
                            width: 82, height: 82, fit: BoxFit.cover)),
                    Positioned(
                        right: 0,
                        top: 0,
                        child: IconButton(
                            padding: EdgeInsets.zero,
                            constraints: const BoxConstraints(),
                            onPressed: () =>
                                setState(() => photos.removeAt(index)),
                            icon: const Icon(Icons.cancel,
                                color: Colors.white, size: 22))),
                  ])),
        ),
      );

  String _vehicle(dynamic raw) {
    if (raw is! Map) return 'Kein Fahrzeug hinterlegt';
    return [raw['make'], raw['model'], raw['licensePlate']]
        .where((value) => value != null && value.toString().isNotEmpty)
        .join(' · ');
  }

  String _checklistLabel(String key) =>
      {
        'keys': 'Schlüssel geprüft',
        'damage': 'Schäden dokumentiert',
        'mileage': 'Kilometerstand geprüft',
        'documents': 'Dokumente geprüft'
      }[key] ??
      key;

  Uint8List _photoBytes(String dataUrl) =>
      base64Decode(dataUrl.split(',').last);
}
