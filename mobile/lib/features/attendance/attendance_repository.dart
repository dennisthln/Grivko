import '../../data/api_client.dart';

class AttendanceRepository {
  AttendanceRepository(this._api);
  final ApiClient _api;

  Future<Map<String, dynamic>> status() async =>
      (await _api.get<Map<String, dynamic>>('/attendance/me/status')).data!;
  Future<Map<String, dynamic>> summary() async =>
      (await _api.get<Map<String, dynamic>>('/attendance/me/summary')).data!;
  Future<List<Map<String, dynamic>>> history() async {
    final data =
        (await _api.get<Map<String, dynamic>>('/attendance/me/history')).data!;
    return ((data['items'] as List?) ?? const []).cast<Map<String, dynamic>>();
  }

  Future<bool> canManage() async {
    final response = await _api.get<Map<String, dynamic>>('/me');
    final roles = (response.data?['roles'] as List? ?? const [])
        .map((value) => value.toString().toLowerCase());
    final permissions = (response.data?['permissions'] as List? ?? const [])
        .map((value) => value.toString().toLowerCase());
    return roles.contains('owner / administrator') ||
        permissions.contains('attendance.manage');
  }

  Future<void> correct({
    required String id,
    required DateTime startedAt,
    DateTime? endedAt,
    required String reason,
    required List<Map<String, String>> breaks,
  }) async {
    await _api.put('/attendance/$id', data: {
      'startedAt': startedAt.toUtc().toIso8601String(),
      'endedAt': endedAt?.toUtc().toIso8601String(),
      'reason': reason.trim(),
      'breaks': breaks,
    });
  }

  Future<Map<String, dynamic>> action(String path) async =>
      (await _api.post<Map<String, dynamic>>(path, data: {
        'deviceTimestamp': DateTime.now().toUtc().toIso8601String()
      }))
          .data!;
}
