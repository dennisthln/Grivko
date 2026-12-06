import 'package:flutter_test/flutter_test.dart';
import 'package:werkstatt_os_mobile/features/auth/auth_controller.dart';

void main() {
  test('auth state starts in a safe initializing state', () {
    const state = AuthState();
    expect(state.initializing, isTrue);
    expect(state.authenticated, isFalse);
    expect(state.loading, isFalse);
  });
}
