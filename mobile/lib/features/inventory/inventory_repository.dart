import '../../data/api_client.dart';

class InventoryProduct {
  const InventoryProduct({
    required this.id,
    required this.partNumber,
    required this.name,
    required this.unit,
    required this.minimumStock,
  });

  final String id;
  final String partNumber;
  final String name;
  final String unit;
  final double minimumStock;

  factory InventoryProduct.fromJson(Map<String, dynamic> json) =>
      InventoryProduct(
        id: json['id'].toString(),
        partNumber: json['partNumber']?.toString() ?? '',
        name: json['name']?.toString() ?? '',
        unit: json['unit']?.toString() ?? 'Stk.',
        minimumStock: (json['minimumStock'] as num?)?.toDouble() ?? 0,
      );
}

class InventoryLocation {
  const InventoryLocation({required this.id, required this.name});

  final String id;
  final String name;

  factory InventoryLocation.fromJson(Map<String, dynamic> json) =>
      InventoryLocation(
          id: json['id'].toString(), name: json['name'].toString());
}

class InventoryStock {
  const InventoryStock({
    required this.id,
    required this.productId,
    required this.locationId,
    required this.locationName,
    required this.quantity,
    required this.reservedQuantity,
    required this.availableQuantity,
    required this.minimumStock,
  });

  final String id;
  final String productId;
  final String locationId;
  final String locationName;
  final double quantity;
  final double reservedQuantity;
  final double availableQuantity;
  final double minimumStock;

  factory InventoryStock.fromJson(Map<String, dynamic> json) => InventoryStock(
        id: json['id'].toString(),
        productId: json['productId'].toString(),
        locationId: json['locationId'].toString(),
        locationName: json['locationName']?.toString() ?? '',
        quantity: (json['quantity'] as num?)?.toDouble() ?? 0,
        reservedQuantity: (json['reservedQuantity'] as num?)?.toDouble() ?? 0,
        availableQuantity: (json['availableQuantity'] as num?)?.toDouble() ?? 0,
        minimumStock: (json['minimumStock'] as num?)?.toDouble() ?? 0,
      );

  bool get isLow => availableQuantity <= minimumStock;
}

class InventoryRepository {
  InventoryRepository(this._api);

  final ApiClient _api;

  Future<List<InventoryProduct>> products() async {
    final response = await _api.get<List<dynamic>>('/inventory/products');
    return (response.data ?? const [])
        .map((item) => InventoryProduct.fromJson(item as Map<String, dynamic>))
        .toList();
  }

  Future<List<InventoryStock>> stocks() async {
    final response = await _api.get<List<dynamic>>('/inventory/stocks');
    return (response.data ?? const [])
        .map((item) => InventoryStock.fromJson(item as Map<String, dynamic>))
        .toList();
  }

  Future<List<InventoryLocation>> locations() async {
    final response = await _api.get<List<dynamic>>('/locations');
    return (response.data ?? const [])
        .map((item) => InventoryLocation.fromJson(item as Map<String, dynamic>))
        .toList();
  }

  Future<void> receive({
    required String productId,
    required String locationId,
    required double quantity,
    String? reference,
  }) async {
    await _api.post('/inventory/receipts', data: {
      'productId': productId,
      'locationId': locationId,
      'quantity': quantity,
      'reference': reference,
    });
  }

  Future<void> adjust({
    required String productId,
    required String locationId,
    required double delta,
    required String reason,
  }) async {
    await _api.post('/inventory/adjustments', data: {
      'productId': productId,
      'locationId': locationId,
      'delta': delta,
      'reason': reason,
    });
  }
}
