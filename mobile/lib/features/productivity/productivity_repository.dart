import '../../data/api_client.dart';

class ProductivityRepository {
  ProductivityRepository(this._api);
  final ApiClient _api;

  Future<bool> isAdmin() async {
    final response = await _api.get<Map<String, dynamic>>('/me');
    final roles = (response.data?['roles'] as List? ?? const [])
        .map((value) => value.toString().toLowerCase());
    final permissions = (response.data?['permissions'] as List? ?? const [])
        .map((value) => value.toString().toLowerCase());
    return roles.any((role) =>
            role == 'owner / administrator' ||
            role == 'admin' ||
            role == 'administrator') ||
        permissions.contains('admin.panel');
  }

  Future<List<Map<String, dynamic>>> appointments(
      DateTime from, DateTime to) async {
    final response =
        await _api.get<List<dynamic>>('/appointments', queryParameters: {
      'from': from.toUtc().toIso8601String(),
      'to': to.toUtc().toIso8601String(),
    });
    return _maps(response.data);
  }

  Future<List<Map<String, dynamic>>> myAppointments(
      DateTime from, DateTime to) async {
    final response =
        await _api.get<List<dynamic>>('/appointments/me', queryParameters: {
      'from': from.toUtc().toIso8601String(),
      'to': to.toUtc().toIso8601String(),
    });
    return _maps(response.data);
  }

  Future<List<Map<String, dynamic>>> workOrdersCalendar(
      DateTime from, DateTime to) async {
    final response = await _api
        .get<List<dynamic>>('/work-orders/calendar', queryParameters: {
      'from': from.toUtc().toIso8601String(),
      'to': to.toUtc().toIso8601String(),
    });
    return _maps(response.data);
  }

  Future<List<Map<String, dynamic>>> tasks() async {
    final admin = await isAdmin();
    final response = await _api.get<List<dynamic>>('/tasks', queryParameters: {
      if (!admin) 'assignedToMe': true,
    });
    return _maps(response.data);
  }

  Future<List<Map<String, dynamic>>> myTasks() async {
    final response = await _api.get<List<dynamic>>('/tasks', queryParameters: {
      'assignedToMe': true,
    });
    return _maps(response.data);
  }

  Future<void> changeTaskStatus(String id, String status) async {
    await _api.post('/tasks/$id/status', data: {'status': status});
  }

  Future<void> createTask({
    required String title,
    String? description,
    required String priority,
    DateTime? dueAt,
    required int estimatedMinutes,
  }) async {
    await _api.post('/tasks', data: {
      'title': title,
      'description': description,
      'priority': priority,
      'dueAt': dueAt?.toUtc().toIso8601String(),
      'estimatedMinutes': estimatedMinutes,
      'employeeId': null,
      'customerId': null,
      'vehicleId': null,
      'workOrderId': null,
    });
  }

  Future<List<Map<String, dynamic>>> notifications() async {
    final response = await _api
        .get<List<dynamic>>('/notifications', queryParameters: {'limit': 50});
    return _maps(response.data);
  }

  Future<void> markNotificationRead(String id) async {
    await _api.post('/notifications/$id/read');
  }

  static List<Map<String, dynamic>> _maps(List<dynamic>? values) =>
      (values ?? const [])
          .whereType<Map>()
          .map((item) => Map<String, dynamic>.from(item))
          .toList();
}
