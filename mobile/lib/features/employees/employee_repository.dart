import '../../data/api_client.dart';

class EmployeeSummary {
  const EmployeeSummary({
    required this.id,
    required this.employeeNumber,
    required this.firstName,
    required this.lastName,
    required this.jobTitle,
    required this.status,
  });

  final String id;
  final String employeeNumber;
  final String firstName;
  final String lastName;
  final String? jobTitle;
  final String status;

  String get fullName => '$firstName $lastName'.trim();

  factory EmployeeSummary.fromJson(Map<String, dynamic> json) =>
      EmployeeSummary(
        id: json['id'].toString(),
        employeeNumber: json['employeeNumber']?.toString() ?? '',
        firstName: json['firstName']?.toString() ?? '',
        lastName: json['lastName']?.toString() ?? '',
        jobTitle: json['jobTitle']?.toString(),
        status: json['status']?.toString() ?? 'Active',
      );
}

class EmployeeDetail extends EmployeeSummary {
  const EmployeeDetail({
    required super.id,
    required super.employeeNumber,
    required super.firstName,
    required super.lastName,
    required super.jobTitle,
    required super.status,
    required this.phone,
    required this.weeklyTargetHours,
  });

  final String? phone;
  final num weeklyTargetHours;

  factory EmployeeDetail.fromJson(Map<String, dynamic> json) => EmployeeDetail(
        id: json['id'].toString(),
        employeeNumber: json['employeeNumber']?.toString() ?? '',
        firstName: json['firstName']?.toString() ?? '',
        lastName: json['lastName']?.toString() ?? '',
        jobTitle: json['jobTitle']?.toString(),
        status: json['status']?.toString() ?? 'Active',
        phone: json['phone']?.toString(),
        weeklyTargetHours: (json['weeklyTargetHours'] as num?) ?? 0,
      );
}

class EmployeePresence {
  const EmployeePresence({required this.clockInAt, required this.state});

  final DateTime clockInAt;
  final String state;

  factory EmployeePresence.fromJson(Map<String, dynamic> json) =>
      EmployeePresence(
        clockInAt: DateTime.parse(json['startedAt'] as String).toLocal(),
        state: json['breaks'] is List &&
                (json['breaks'] as List).any((item) => item['status'] == 'Open')
            ? 'on_break'
            : 'working',
      );
}

class EmployeeRepository {
  EmployeeRepository(this._api);

  final ApiClient _api;

  Future<List<EmployeeSummary>> employees() async {
    final response = await _api.get<List<dynamic>>('/employees');
    return (response.data ?? const [])
        .map((item) => EmployeeSummary.fromJson(item as Map<String, dynamic>))
        .toList();
  }

  Future<EmployeeDetail> employee(String id) async {
    final response = await _api.get<Map<String, dynamic>>('/employees/$id');
    return EmployeeDetail.fromJson(response.data!);
  }

  Future<Map<String, dynamic>> attendanceDetails(String id,
      {DateTime? from, DateTime? to}) async {
    final response = await _api.get<Map<String, dynamic>>(
      '/attendance/report/details',
      queryParameters: {
        'employeeId': id,
        if (from != null) 'from': _date(from),
        if (to != null) 'to': _date(to),
      },
    );
    return response.data ?? const {};
  }

  static String _date(DateTime value) =>
      '${value.year.toString().padLeft(4, '0')}-${value.month.toString().padLeft(2, '0')}-${value.day.toString().padLeft(2, '0')}';

  Future<Map<String, EmployeePresence>> livePresence() async {
    final response = await _api.get<List<dynamic>>('/attendance/live');
    final presence = <String, EmployeePresence>{};
    for (final item in response.data ?? const []) {
      final entry = item as Map<String, dynamic>;
      final employee = entry['employee'] as Map<String, dynamic>;
      final attendance = entry['attendance'] as Map<String, dynamic>?;
      if (attendance != null) {
        presence[employee['id'].toString()] =
            EmployeePresence.fromJson(attendance);
      }
    }
    return presence;
  }
}
