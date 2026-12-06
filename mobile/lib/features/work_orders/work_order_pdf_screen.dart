import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:pdfx/pdfx.dart';

import 'work_order_controller.dart';

class WorkOrderPdfScreen extends ConsumerStatefulWidget {
  const WorkOrderPdfScreen({required this.id, this.title, super.key});

  final String id;
  final String? title;

  @override
  ConsumerState<WorkOrderPdfScreen> createState() => _WorkOrderPdfScreenState();
}

class _WorkOrderPdfScreenState extends ConsumerState<WorkOrderPdfScreen> {
  Uint8List? bytes;
  PdfControllerPinch? controller;
  Object? error;

  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    try {
      final data = await ref.read(workOrderRepositoryProvider).pdf(widget.id);
      if (!mounted) return;
      setState(() {
        bytes = data;
        controller = PdfControllerPinch(document: PdfDocument.openData(data));
      });
    } catch (exception) {
      if (mounted) setState(() => error = exception);
    }
  }

  @override
  void dispose() {
    controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final pdfController = controller;
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.title ?? 'Werkstattauftrag PDF'),
        actions: [
          if (pdfController != null)
            IconButton(
              tooltip: 'Seite zurück',
              icon: const Icon(Icons.chevron_left),
              onPressed: () => pdfController.previousPage(
                duration: const Duration(milliseconds: 250),
                curve: Curves.easeInOut,
              ),
            ),
          if (pdfController != null)
            IconButton(
              tooltip: 'Seite vor',
              icon: const Icon(Icons.chevron_right),
              onPressed: () => pdfController.nextPage(
                duration: const Duration(milliseconds: 250),
                curve: Curves.easeInOut,
              ),
            ),
        ],
      ),
      body: error != null
          ? _ErrorState(error: error!, onRetry: load)
          : pdfController == null || bytes == null
              ? const Center(child: CircularProgressIndicator())
              : PdfViewPinch(controller: pdfController),
    );
  }
}

class _ErrorState extends StatelessWidget {
  const _ErrorState({required this.error, required this.onRetry});

  final Object error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.picture_as_pdf_outlined, size: 48),
              const SizedBox(height: 12),
              const Text('Werkstattauftrag konnte nicht geladen werden.'),
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: onRetry,
                icon: const Icon(Icons.refresh),
                label: const Text('Erneut versuchen'),
              ),
            ],
          ),
        ),
      );
}
