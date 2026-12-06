import 'package:dio/dio.dart';
import 'dart:typed_data';
import '../../data/api_client.dart';

class WorkOrderRepository {
  WorkOrderRepository(this._api);
  final ApiClient _api;

  Future<List<Map<String, dynamic>>> mine() async {
    final profile = await _api.get<Map<String, dynamic>>('/me');
    final roles = (profile.data?['roles'] as List?)
            ?.map((role) => role.toString().toLowerCase())
            .toList() ??
        const <String>[];
    final permissions = (profile.data?['permissions'] as List?)
            ?.map((permission) => permission.toString().toLowerCase())
            .toList() ??
        const <String>[];
    final canSeeAll = roles.any((role) =>
            role == 'owner / administrator' ||
            role == 'admin' ||
            role == 'administrator') ||
        permissions.contains('admin.panel');
    final response = canSeeAll
        ? await _api.get<List<dynamic>>('/work-orders')
        : await _api.get<List<dynamic>>('/work-orders/me');
    return (response.data ?? const [])
        .whereType<Map>()
        .map((item) => Map<String, dynamic>.from(item))
        .toList();
  }

  Future<List<Map<String, dynamic>>> assignedToMe() async {
    final response = await _api.get<List<dynamic>>('/work-orders/me');
    return (response.data ?? const [])
        .whereType<Map>()
        .map((item) => Map<String, dynamic>.from(item))
        .toList();
  }

  Future<Map<String, dynamic>> detail(String id) async {
    final response = await _api.get<Map<String, dynamic>>('/work-orders/$id');
    return response.data ?? <String, dynamic>{};
  }

  Future<Uint8List> pdf(String id) => _api.getBytes('/work-orders/$id/pdf');

  Future<void> update(String id, Map<String, dynamic> data) async {
    await _api.put('/work-orders/$id', data: data);
  }

  Future<void> addOperation({
    required String orderId,
    required String title,
    String? description,
    required int estimatedMinutes,
  }) async {
    await _api.post('/work-orders/$orderId/operations', data: {
      'title': title,
      'description': description,
      'estimatedMinutes': estimatedMinutes,
    });
  }

  Future<void> addLineItem({
    required String orderId,
    required String lineType,
    required String description,
    required double quantity,
    required String unit,
    required double unitPriceNet,
    required double taxRate,
    required bool requiresApproval,
  }) async {
    await _api.post('/work-orders/$orderId/line-items', data: {
      'lineType': lineType,
      'description': description,
      'quantity': quantity,
      'unit': unit,
      'unitPriceNet': unitPriceNet,
      'taxRate': taxRate,
      'requiresApproval': requiresApproval,
    });
  }

  Future<List<Map<String, dynamic>>> checklist(String orderId) async {
    final response =
        await _api.get<List<dynamic>>('/work-orders/$orderId/checklist');
    return (response.data ?? const [])
        .whereType<Map>()
        .map((item) => Map<String, dynamic>.from(item))
        .toList();
  }

  Future<void> completeChecklistItem({
    required String orderId,
    required String itemId,
    required String status,
    String? notes,
  }) async {
    await _api.post('/work-orders/$orderId/checklist/$itemId', data: {
      'status': status,
      'notes': notes,
    });
  }

  Future<void> changeStatus(String id, String status) async {
    await _api.post('/work-orders/$id/status', data: {'status': status});
  }

  Future<void> changeOperationStatus(
      String orderId, String operationId, String status) async {
    await _api.post('/work-orders/$orderId/operations/$operationId/status',
        data: {'status': status});
  }

  Future<void> saveReception(String orderId, Map<String, dynamic> data) async {
    await _api.post('/work-orders/$orderId/reception', data: data);
  }

  Future<Map<String, dynamic>?> currentSession() async {
    try {
      final response =
          await _api.get<Map<String, dynamic>?>('/work-sessions/current');
      return response.data;
    } on DioException catch (error) {
      if (error.response?.statusCode == 403) return null;
      rethrow;
    }
  }

  Future<void> startSession({
    required String orderId,
    String? operationId,
    required String description,
  }) async {
    await _api.post('/work-sessions/start', data: {
      'workOrderId': orderId,
      'operationId': operationId,
      'billable': true,
      'description': description,
    });
  }

  Future<void> stopSession(String sessionId) async {
    await _api.post('/work-sessions/$sessionId/stop');
  }
}
