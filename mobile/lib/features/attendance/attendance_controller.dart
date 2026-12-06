import 'dart:async';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'attendance_repository.dart';
import '../auth/auth_controller.dart';

final attendanceRepositoryProvider = Provider<AttendanceRepository>(
    (ref) => AttendanceRepository(ref.read(apiClientProvider)));
final attendanceProvider =
    StateNotifierProvider<AttendanceController, AsyncValue<AttendanceData>>(
        (ref) => AttendanceController(ref.read(attendanceRepositoryProvider)));

class AttendanceData {
  AttendanceData(this.status, this.summary, this.history, this.fetchedAt);
  final Map<String, dynamic> status;
  final Map<String, dynamic> summary;
  final List<Map<String, dynamic>> history;
  final DateTime fetchedAt;
  String get state => status['state'] as String? ?? 'clocked_out';
  int get netSeconds => (status['netSeconds'] as num?)?.toInt() ?? 0;
}

class AttendanceController extends StateNotifier<AsyncValue<AttendanceData>> {
  AttendanceController(this._repository) : super(const AsyncLoading()) {
    load();
  }
  final AttendanceRepository _repository;
  bool _busy = false;

  Future<void> load() async {
    try {
      final results = await Future.wait(
          [_repository.status(), _repository.summary(), _repository.history()]);
      state = AsyncData(AttendanceData(
          results[0] as Map<String, dynamic>,
          results[1] as Map<String, dynamic>,
          results[2] as List<Map<String, dynamic>>,
          DateTime.now()));
    } catch (error, stack) {
      state = AsyncError(error, stack);
    }
  }

  Future<void> action(String path) async {
    if (_busy) return;
    _busy = true;
    try {
      await _repository.action(path);
      await load();
    } finally {
      _busy = false;
    }
  }
}
