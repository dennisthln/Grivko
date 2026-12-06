import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../auth/auth_controller.dart';

class AppUpdateInfo {
  const AppUpdateInfo({required this.version, required this.updateUrl});

  final String version;
  final String updateUrl;
}

final appUpdateProvider = FutureProvider<AppUpdateInfo?>((ref) async {
  const currentVersion =
      String.fromEnvironment('APP_VERSION', defaultValue: '0.1.0');
  final response = await ref
      .read(apiClientProvider)
      .get<Map<String, dynamic>>('/mobile/version');
  final payload = response.data;
  if (payload == null) return null;

  final latestVersion = payload['latestVersion'] as String?;
  final updateUrl = payload['updateUrl'] as String?;
  if (latestVersion == null || updateUrl == null) return null;
  if (_compareVersions(latestVersion, currentVersion) <= 0) return null;

  return AppUpdateInfo(version: latestVersion, updateUrl: updateUrl);
});

int _compareVersions(String left, String right) {
  final leftParts = _versionParts(left);
  final rightParts = _versionParts(right);
  for (var index = 0; index < 3; index++) {
    final comparison = leftParts[index].compareTo(rightParts[index]);
    if (comparison != 0) return comparison;
  }
  return 0;
}

List<int> _versionParts(String value) {
  final core = value.split('+').first.split('-').first;
  final parts = core.split('.').map(int.tryParse).toList();
  return List.generate(
      3, (index) => index < parts.length ? parts[index] ?? 0 : 0);
}
