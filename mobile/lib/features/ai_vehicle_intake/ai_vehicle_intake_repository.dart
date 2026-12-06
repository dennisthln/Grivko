import 'package:dio/dio.dart';
import '../../data/api_client.dart';

class AiVehicleIntakeRepository {
  AiVehicleIntakeRepository(this._api);
  final ApiClient _api;

  Future<String> transcribe(String path) async {
    final response = await _api.postMultipart<Map<String, dynamic>>(
      '/ai/vehicle-intake/transcribe',
      file: await MultipartFile.fromFile(path, filename: 'vehicle-intake.m4a'),
      fields: {'language': 'de'},
    );
    return response.data?['transcription']?.toString() ?? '';
  }

  Future<VehicleIntakeDraft> generate(String text) async {
    final response = await _api.post<Map<String, dynamic>>(
        '/ai/vehicle-intake/generate',
        data: {'text': text, 'language': 'de'});
    return VehicleIntakeDraft.fromJson(response.data!);
  }

  Future<List<Map<String, dynamic>>> customers() async {
    final response = await _api
        .get<dynamic>('/customers', queryParameters: {'pageSize': 100});
    final data = response.data;
    final values = data is Map ? data['items'] : data;
    return _maps(values);
  }

  Future<List<Map<String, dynamic>>> vehicles() async {
    final response = await _api.get<List<dynamic>>('/vehicles');
    return _maps(response.data);
  }

  Future<void> createWorkOrder({
    required String customerId,
    required String vehicleId,
    required String title,
    required String description,
    required String complaint,
    required String notes,
    required String priority,
    required List<Map<String, dynamic>> services,
  }) async {
    await _api.post('/work-orders', data: {
      'customerId': customerId,
      'vehicleId': vehicleId,
      'title': title,
      'description': description,
      'customerComplaint': complaint,
      'diagnosis': null,
      'internalNotes': notes,
      'priority': priority,
      'scheduledStart': null,
      'scheduledCompletion': null,
      'estimatedMinutes': services.fold<int>(
          0,
          (sum, item) =>
              sum + ((item['estimatedMinutes'] as num?)?.toInt() ?? 60)),
      'operations': services
          .map((item) => {
                'title': item['title'],
                'description': item['description'],
                'estimatedMinutes': item['estimatedMinutes'] ?? 60,
              })
          .toList(),
      'employeeIds': <String>[],
    });
  }

  static List<Map<String, dynamic>> _maps(dynamic values) => values is List
      ? values.whereType<Map>().map(Map<String, dynamic>.from).toList()
      : <Map<String, dynamic>>[];
}

class VehicleIntakeDraft {
  VehicleIntakeDraft({
    required this.title,
    required this.summary,
    required this.customerComplaint,
    required this.vehicle,
    required this.complaints,
    required this.services,
    required this.existingDamages,
    required this.additionalNotes,
    required this.followUpQuestions,
    required this.requiresClarification,
  });

  String title;
  String summary;
  String customerComplaint;
  VehicleIntakeVehicle vehicle;
  List<VehicleIntakeComplaint> complaints;
  List<VehicleIntakeService> services;
  List<String> existingDamages;
  List<String> additionalNotes;
  List<String> followUpQuestions;
  bool requiresClarification;

  factory VehicleIntakeDraft.fromJson(Map<String, dynamic> json) =>
      VehicleIntakeDraft(
        title: json['title']?.toString() ?? 'Fahrzeugannahme',
        summary: json['summary']?.toString() ?? '',
        customerComplaint: json['customerComplaint']?.toString() ?? '',
        vehicle:
            VehicleIntakeVehicle.fromJson(json['vehicle'] as Map? ?? const {}),
        complaints: _list(json['complaints'])
            .map(VehicleIntakeComplaint.fromJson)
            .toList(),
        services: _list(json['requestedServices'])
            .map(VehicleIntakeService.fromJson)
            .toList(),
        existingDamages: _strings(json['existingDamages']),
        additionalNotes: _strings(json['additionalNotes']),
        followUpQuestions: _strings(json['followUpQuestions']),
        requiresClarification: json['requiresClarification'] == true,
      );

  static List<Map<String, dynamic>> _list(dynamic value) => value is List
      ? value.whereType<Map>().map(Map<String, dynamic>.from).toList()
      : <Map<String, dynamic>>[];
  static List<String> _strings(dynamic value) => value is List
      ? value
          .map((item) => item.toString())
          .where((item) => item.isNotEmpty)
          .toList()
      : <String>[];
}

class VehicleIntakeVehicle {
  VehicleIntakeVehicle(
      {this.manufacturer = '',
      this.model = '',
      this.licensePlate = '',
      this.mileage});
  String manufacturer;
  String model;
  String licensePlate;
  int? mileage;
  factory VehicleIntakeVehicle.fromJson(Map json) => VehicleIntakeVehicle(
        manufacturer: json['manufacturer']?.toString() ?? '',
        model: json['model']?.toString() ?? '',
        licensePlate: json['licensePlate']?.toString() ?? '',
        mileage: (json['mileage'] as num?)?.toInt(),
      );
}

class VehicleIntakeComplaint {
  VehicleIntakeComplaint(
      {required this.description,
      this.location,
      this.suspectedCause,
      this.symptoms = const [],
      this.conditions = const []});
  String description;
  String? location;
  String? suspectedCause;
  List<String> symptoms;
  List<String> conditions;
  factory VehicleIntakeComplaint.fromJson(Map<String, dynamic> json) =>
      VehicleIntakeComplaint(
        description: json['description']?.toString() ?? '',
        location: json['location']?.toString(),
        suspectedCause: json['suspectedCause']?.toString(),
        symptoms: _strings(json['symptoms']),
        conditions: _strings(json['conditions']),
      );
  static List<String> _strings(dynamic value) => value is List
      ? value.map((item) => item.toString()).toList()
      : <String>[];
}

class VehicleIntakeService {
  VehicleIntakeService(
      {required this.title,
      required this.description,
      required this.category,
      required this.source});
  String title;
  String description;
  String category;
  String source;
  bool approved = false;
  factory VehicleIntakeService.fromJson(Map<String, dynamic> json) =>
      VehicleIntakeService(
        title: json['title']?.toString() ?? '',
        description: json['description']?.toString() ?? '',
        category: json['category']?.toString() ?? 'other',
        source: json['source']?.toString() ?? 'ai_suggestion',
      );
}
