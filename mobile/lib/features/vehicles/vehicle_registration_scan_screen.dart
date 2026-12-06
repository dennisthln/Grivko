import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';
import '../auth/auth_controller.dart';
import 'vehicle_registration_scan_repository.dart';

final vehicleRegistrationScanRepositoryProvider = Provider(
    (ref) => VehicleRegistrationScanRepository(ref.read(apiClientProvider)));

class VehicleRegistrationScanScreen extends ConsumerStatefulWidget {
  const VehicleRegistrationScanScreen({this.orderId, super.key});
  final String? orderId;
  @override
  ConsumerState<VehicleRegistrationScanScreen> createState() =>
      _VehicleRegistrationScanScreenState();
}

class _VehicleRegistrationScanScreenState
    extends ConsumerState<VehicleRegistrationScanScreen> {
  final picker = ImagePicker();
  XFile? image;
  VehicleRegistrationScanResult? result;
  bool busy = false;
  String? error;
  final fields = <String, TextEditingController>{};

  @override
  void dispose() {
    for (final controller in fields.values) controller.dispose();
    super.dispose();
  }

  Future<void> takePhoto(ImageSource source) async {
    final selected = await picker.pickImage(
        source: source, imageQuality: 92, maxWidth: 2400);
    if (selected == null || !mounted) return;
    setState(() {
      image = selected;
      result = null;
      error = null;
    });
    await scan();
  }

  Future<void> scan() async {
    final selected = image;
    if (selected == null) return;
    setState(() {
      busy = true;
      error = null;
    });
    try {
      final value = await ref
          .read(vehicleRegistrationScanRepositoryProvider)
          .scan(selected.path);
      for (final controller in fields.values) controller.dispose();
      fields
        ..clear()
        ..addAll({
          for (final key in const [
            'licensePlate',
            'vin',
            'manufacturer',
            'model',
            'variant',
            'firstRegistrationDate'
          ])
            key: TextEditingController(text: value.fields[key] ?? '')
        });
      if (mounted)
        setState(() {
          result = value;
          busy = false;
        });
    } catch (exception) {
      if (mounted)
        setState(() {
          busy = false;
          error =
              'Dokument konnte nicht gelesen werden. Bitte scharf und vollständig fotografieren. ($exception)';
        });
    }
  }

  Future<void> save() async {
    final vin = fields['vin']!.text.trim().toUpperCase();
    if (vin.length != 17) {
      setState(() => error = 'Die FIN/VIN muss genau 17 Zeichen enthalten.');
      return;
    }
    setState(() {
      busy = true;
      error = null;
    });
    try {
      await ref.read(vehicleRegistrationScanRepositoryProvider).createVehicle(
            licensePlate: fields['licensePlate']!.text,
            vin: vin,
            manufacturer: fields['manufacturer']!.text,
            model: fields['model']!.text,
            variant: fields['variant']!.text,
            firstRegistrationDate: fields['firstRegistrationDate']!.text,
          );
      if (widget.orderId != null && result?.processedImage != null) {
        await ref
            .read(vehicleRegistrationScanRepositoryProvider)
            .attachToWorkOrder(widget.orderId!, result!.processedImage!);
      }
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(content: Text('Fahrzeug wurde angelegt.')));
        context.pop();
      }
    } catch (exception) {
      if (mounted)
        setState(() {
          busy = false;
          error =
              'Fahrzeug konnte nicht angelegt werden. Prüfe FIN und Kennzeichen. ($exception)';
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Fahrzeugschein scannen')),
        body: ListView(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 32),
            children: [
              const Text('Zulassungsbescheinigung Teil I',
                  style: TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
              const SizedBox(height: 16),
              if (image != null)
                ClipRRect(
                    borderRadius: BorderRadius.circular(18),
                    child: Image.file(File(image!.path),
                        height: 210, fit: BoxFit.cover)),
              if (image != null) const SizedBox(height: 12),
              Row(children: [
                Expanded(
                    child: FilledButton.icon(
                        onPressed:
                            busy ? null : () => takePhoto(ImageSource.camera),
                        icon: const Icon(Icons.camera_alt_outlined),
                        label: const Text('Fotografieren'))),
                const SizedBox(width: 10),
                Expanded(
                    child: OutlinedButton.icon(
                        onPressed:
                            busy ? null : () => takePhoto(ImageSource.gallery),
                        icon: const Icon(Icons.photo_library_outlined),
                        label: const Text('Aus Galerie')))
              ]),
              if (busy)
                const Padding(
                    padding: EdgeInsets.symmetric(vertical: 24),
                    child: Center(child: CircularProgressIndicator())),
              if (error != null)
                Padding(
                    padding: const EdgeInsets.only(top: 16),
                    child: Text(error!,
                        style: TextStyle(
                            color: Theme.of(context).colorScheme.error))),
              if (result != null && !busy) ...[
                const SizedBox(height: 24),
                Card(
                    child: Padding(
                        padding: const EdgeInsets.all(16),
                        child: Row(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Icon(
                                  result!.missingFields.isEmpty
                                      ? Icons.verified_outlined
                                      : Icons.fact_check_outlined,
                                  color: result!.missingFields.isEmpty
                                      ? Colors.green
                                      : Colors.orange),
                              const SizedBox(width: 12),
                              Expanded(
                                  child: Text(
                                      result!.missingFields.isEmpty
                                          ? 'OCR vollständig. Bitte die Werte trotzdem mit dem Dokument vergleichen.'
                                          : 'Einige Werte wurden nicht sicher erkannt. Ergänze sie manuell.',
                                      style: const TextStyle(
                                          fontWeight: FontWeight.w600)))
                            ]))),
                const SizedBox(height: 12),
                ..._field('Kennzeichen', 'licensePlate'),
                ..._field('FIN / VIN', 'vin'),
                ..._field('Hersteller (D.1)', 'manufacturer'),
                ..._field('Modell / Handelsbezeichnung (D.3)', 'model'),
                ..._field('Typ / Variante (D.2)', 'variant'),
                ..._field('Erstzulassung (B)', 'firstRegistrationDate'),
                const SizedBox(height: 10),
                FilledButton.icon(
                    onPressed: save,
                    icon: const Icon(Icons.save_outlined),
                    label: Text(widget.orderId == null
                        ? 'Geprüft speichern'
                        : 'Prüfen & im Auftrag ablegen')),
              ],
            ]),
      );

  List<Widget> _field(String label, String key) => [
        TextField(
            controller: fields[key],
            textCapitalization: TextCapitalization.characters,
            decoration: InputDecoration(labelText: label),
            enabled: !busy),
        const SizedBox(height: 10)
      ];
}
