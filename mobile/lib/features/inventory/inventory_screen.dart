import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../auth/auth_controller.dart';
import 'inventory_repository.dart';

final inventoryRepositoryProvider = Provider<InventoryRepository>(
    (ref) => InventoryRepository(ref.read(apiClientProvider)));

class InventoryScreen extends ConsumerStatefulWidget {
  const InventoryScreen({super.key});

  @override
  ConsumerState<InventoryScreen> createState() => _InventoryScreenState();
}

class _InventoryScreenState extends ConsumerState<InventoryScreen> {
  List<InventoryProduct> products = [];
  List<InventoryStock> stocks = [];
  List<InventoryLocation> locations = [];
  bool loading = true;
  bool onlyLow = false;
  String search = '';
  Object? error;

  InventoryRepository get repository => ref.read(inventoryRepositoryProvider);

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
      final result = await Future.wait([
        repository.products(),
        repository.stocks(),
        repository.locations(),
      ]);
      if (mounted) {
        setState(() {
          products = result[0] as List<InventoryProduct>;
          stocks = result[1] as List<InventoryStock>;
          locations = result[2] as List<InventoryLocation>;
          loading = false;
        });
      }
    } catch (exception) {
      if (mounted)
        setState(() {
          error = exception;
          loading = false;
        });
    }
  }

  List<InventoryStock> get filteredStocks {
    final term = search.trim().toLowerCase();
    final productById = {for (final product in products) product.id: product};
    return stockRows.where((stock) {
      final product = productById[stock.productId];
      final matchesSearch = term.isEmpty ||
          (product?.name.toLowerCase().contains(term) ?? false) ||
          (product?.partNumber.toLowerCase().contains(term) ?? false);
      return matchesSearch && (!onlyLow || stock.isLow);
    }).toList();
  }

  List<InventoryStock> get stockRows {
    final rows = [...stocks];
    final existing = {
      for (final stock in stocks) '${stock.productId}:${stock.locationId}'
    };
    for (final product in products) {
      for (final location in locations) {
        if (existing.contains('${product.id}:${location.id}')) continue;
        rows.add(InventoryStock(
          id: 'virtual-${product.id}-${location.id}',
          productId: product.id,
          locationId: location.id,
          locationName: location.name,
          quantity: 0,
          reservedQuantity: 0,
          availableQuantity: 0,
          minimumStock: product.minimumStock,
        ));
      }
    }
    return rows;
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          title: const Text('Lagerverwaltung'),
          actions: [
            IconButton(onPressed: load, icon: const Icon(Icons.refresh))
          ],
        ),
        body: loading
            ? const Center(child: CircularProgressIndicator())
            : error != null
                ? Center(
                    child: TextButton(
                        onPressed: load,
                        child: const Text('Lagerdaten erneut laden')))
                : RefreshIndicator(
                    onRefresh: load,
                    child: ListView(
                      padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
                      children: [
                        _summary(),
                        const SizedBox(height: 16),
                        TextField(
                          onChanged: (value) => setState(() => search = value),
                          decoration: InputDecoration(
                              hintText: 'Artikel oder Teilenummer suchen…',
                              prefixIcon: const Icon(Icons.search),
                              suffixIcon: search.isEmpty
                                  ? null
                                  : IconButton(
                                      onPressed: () =>
                                          setState(() => search = ''),
                                      icon: const Icon(Icons.clear))),
                        ),
                        const SizedBox(height: 10),
                        FilterChip(
                          label: Text('Nur Mindestbestand (${_lowCount})'),
                          selected: onlyLow,
                          onSelected: (value) =>
                              setState(() => onlyLow = value),
                        ),
                        const SizedBox(height: 8),
                        if (filteredStocks.isEmpty)
                          const Card(
                              child: Padding(
                                  padding: EdgeInsets.all(20),
                                  child: Text(
                                      'Keine passenden Bestände gefunden.')))
                        else
                          ...filteredStocks.map(_stockCard),
                      ],
                    ),
                  ),
      );

  int get _lowCount => stockRows.where((stock) => stock.isLow).length;

  Widget _summary() => Card(
        color:
            _lowCount == 0 ? const Color(0xff146f73) : const Color(0xffb45309),
        child: Padding(
          padding: const EdgeInsets.all(18),
          child: Row(
            children: [
              Icon(_lowCount == 0 ? Icons.inventory_2 : Icons.warning_amber,
                  color: Colors.white, size: 32),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                        '${products.length} Artikel · ${stockRows.length} Bestände',
                        style: const TextStyle(
                            color: Colors.white,
                            fontSize: 17,
                            fontWeight: FontWeight.w800)),
                    const SizedBox(height: 3),
                    Text(
                        _lowCount == 0
                            ? 'Alle Mindestbestände sind erfüllt.'
                            : '$_lowCount Bestände benötigen Aufmerksamkeit.',
                        style: const TextStyle(color: Colors.white70)),
                  ],
                ),
              ),
            ],
          ),
        ),
      );

  Widget _stockCard(InventoryStock stock) {
    final matches = products.where((item) => item.id == stock.productId);
    final product = matches.isEmpty ? null : matches.first;
    return Card(
      margin: const EdgeInsets.only(bottom: 9),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(14, 13, 10, 12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(children: [
              Expanded(
                child: Text(product?.name ?? 'Artikel',
                    style: const TextStyle(fontWeight: FontWeight.w800)),
              ),
              Icon(Icons.circle,
                  size: 11, color: stock.isLow ? Colors.orange : Colors.green),
            ]),
            const SizedBox(height: 4),
            Text('${product?.partNumber ?? '—'} · ${stock.locationName}',
                style: const TextStyle(color: Colors.black54, fontSize: 12)),
            const SizedBox(height: 10),
            Row(children: [
              _metric('Bestand', _number(stock.quantity), product?.unit),
              _metric(
                  'Reserviert', _number(stock.reservedQuantity), product?.unit),
              _metric(
                  'Mindestbestand', _number(stock.minimumStock), product?.unit),
            ]),
            const SizedBox(height: 10),
            Row(children: [
              Expanded(
                  child: OutlinedButton.icon(
                      onPressed: product == null
                          ? null
                          : () => _receive(product, stock),
                      icon: const Icon(Icons.add, size: 18),
                      label: const Text('Wareneingang'))),
              const SizedBox(width: 8),
              Expanded(
                  child: FilledButton.tonalIcon(
                      onPressed: product == null
                          ? null
                          : () => _adjust(product, stock),
                      icon: const Icon(Icons.tune, size: 18),
                      label: const Text('Korrigieren'))),
            ]),
          ],
        ),
      ),
    );
  }

  Widget _metric(String label, String value, String? unit) => Expanded(
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(label,
              style: const TextStyle(fontSize: 10, color: Colors.black45)),
          const SizedBox(height: 2),
          Text('$value ${unit ?? ''}',
              style: const TextStyle(fontWeight: FontWeight.w800)),
        ]),
      );

  Future<void> _receive(InventoryProduct product, InventoryStock stock) async {
    final result =
        await _quantityDialog(title: 'Wareneingang buchen', action: 'Buchen');
    if (result == null) return;
    try {
      await repository.receive(
          productId: product.id,
          locationId: stock.locationId,
          quantity: result.quantity,
          reference: result.reason);
      await load();
    } catch (exception) {
      if (mounted)
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content:
                Text('Wareneingang konnte nicht gebucht werden: $exception')));
    }
  }

  Future<void> _adjust(InventoryProduct product, InventoryStock stock) async {
    final result = await _quantityDialog(
        title: 'Bestand korrigieren',
        action: 'Korrigieren',
        allowNegative: true);
    if (result == null) return;
    try {
      await repository.adjust(
          productId: product.id,
          locationId: stock.locationId,
          delta: result.quantity,
          reason: result.reason);
      await load();
    } catch (exception) {
      if (mounted)
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text('Bestand konnte nicht geändert werden: $exception')));
    }
  }

  Future<({double quantity, String reason})?> _quantityDialog(
      {required String title,
      required String action,
      bool allowNegative = false}) async {
    final quantity = TextEditingController();
    final reason = TextEditingController();
    final result = await showDialog<({double quantity, String reason})>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text(title),
        content: Column(mainAxisSize: MainAxisSize.min, children: [
          TextField(
              controller: quantity,
              autofocus: true,
              keyboardType: const TextInputType.numberWithOptions(
                  decimal: true, signed: true),
              decoration: InputDecoration(
                  labelText: allowNegative ? 'Menge (+ / −)' : 'Menge')),
          const SizedBox(height: 12),
          TextField(
              controller: reason,
              decoration: const InputDecoration(labelText: 'Grund / Referenz'),
              maxLength: 120),
        ]),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(dialogContext),
              child: const Text('Abbrechen')),
          FilledButton(
              onPressed: () {
                final value =
                    double.tryParse(quantity.text.replaceAll(',', '.'));
                if (value == null ||
                    value == 0 ||
                    (!allowNegative && value < 0) ||
                    reason.text.trim().isEmpty) return;
                Navigator.pop(dialogContext,
                    (quantity: value, reason: reason.text.trim()));
              },
              child: Text(action)),
        ],
      ),
    );
    quantity.dispose();
    reason.dispose();
    return result;
  }

  String _number(double value) => value == value.roundToDouble()
      ? value.toInt().toString()
      : value.toStringAsFixed(3);
}
