import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';
import 'app_update_controller.dart';

class AppUpdateBanner extends StatelessWidget {
  const AppUpdateBanner({required this.update, super.key});

  final AppUpdateInfo update;

  Future<void> _openStore(BuildContext context) async {
    final opened = await launchUrl(Uri.parse(update.updateUrl),
        mode: LaunchMode.externalApplication);
    if (!opened && context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
            content: Text('Play Store konnte nicht geöffnet werden.')),
      );
    }
  }

  @override
  Widget build(BuildContext context) => Material(
        color: const Color(0xffff6d00),
        child: SafeArea(
          top: false,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 8, 12),
            child: Row(
              children: [
                const Icon(Icons.warning_amber_rounded,
                    color: Colors.white, size: 30),
                const SizedBox(width: 12),
                const Expanded(
                  child: Text(
                    'Neue Grivko-Version verfügbar. Bitte jetzt aktualisieren.',
                    style: TextStyle(
                        color: Colors.white, fontWeight: FontWeight.w800),
                  ),
                ),
                TextButton(
                  onPressed: () => _openStore(context),
                  style: TextButton.styleFrom(foregroundColor: Colors.white),
                  child: const Text('UPDATE'),
                ),
              ],
            ),
          ),
        ),
      );
}
