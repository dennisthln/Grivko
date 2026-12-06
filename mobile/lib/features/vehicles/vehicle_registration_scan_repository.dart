import 'package:dio/dio.dart';
import '../../data/api_client.dart';

class VehicleRegistrationScanRepository {
  VehicleRegistrationScanRepository(this._api);
  final ApiClient _api;

  Future<VehicleRegistrationScanResult> scan(String path) async {
    final response = await _api.postMultipart<Map<String, dynamic>>(
      '/vehicles/registration-ocr',
      file: await MultipartFile.fromFile(path, filename: 'zulassung.jpg'),
      receiveTimeout: const Duration(seconds: 60),
    );
    return VehicleRegistrationScanResult.fromJson(response.data ?? const {});
  }

  Future<void> createVehicle({
    required String licensePlate,
    required String vin,
    required String manufacturer,
    required String model,
    required String variant,
    required String firstRegistrationDate,
  }) async {
    await _api.post('/vehicles', data: {
      'vehicleType': 'PKW',
      'licensePlate': licensePlate.trim().toUpperCase(),
      'vin': vin.trim().toUpperCase(),
      'manufacturer': manufacturer.trim(),
      'model': model.trim(),
      'variant': variant.trim(),
      'firstRegistrationDate': firstRegistrationDate.trim().isEmpty
          ? null
          : firstRegistrationDate.trim(),
    });
  }

  Future<void> attachToWorkOrder(String orderId, String imageDataUrl) async {
    await _api.post('/work-orders/$orderId/registration-document', data: {
      'imageDataUrl': imageDataUrl,
    });
  }
}

class VehicleRegistrationScanResult {
  VehicleRegistrationScanResult(
      {required this.fields,
      required this.rawText,
      required this.missingFields,
      this.processedImage});
  final Map<String, String> fields;
  final String rawText;
  final List<String> missingFields;
  final String? processedImage;

  factory VehicleRegistrationScanResult.fromJson(Map<String, dynamic> json) {
    final source = json['fields'] is Map
        ? Map<String, dynamic>.from(json['fields'] as Map)
        : <String, dynamic>{};
    return VehicleRegistrationScanResult(
      fields:
          source.map((key, value) => MapEntry(key, value?.toString() ?? '')),
      rawText: json['rawText']?.toString() ?? '',
      processedImage: json['processedImage']?.toString(),
      missingFields: (json['missingFields'] as List? ?? const [])
          .map((value) => value.toString())
          .toList(),
    );
  }
}
