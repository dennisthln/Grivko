import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:dio/dio.dart';
import '../../data/api_client.dart';

final apiClientProvider = Provider<ApiClient>((_) => ApiClient());

class AuthState {
  const AuthState(
      {this.initializing = true,
      this.authenticated = false,
      this.loading = false,
      this.error});
  final bool initializing;
  final bool authenticated;
  final bool loading;
  final String? error;
}

class AuthController extends StateNotifier<AuthState> {
  AuthController(this._api) : super(const AuthState()) {
    restore();
  }
  final ApiClient _api;

  Future<void> restore() async {
    try {
      state =
          AuthState(authenticated: await _api.hasToken(), initializing: false);
    } catch (_) {
      state = const AuthState(initializing: false);
    }
  }

  Future<void> login(String email, String password) async {
    state = const AuthState(initializing: false, loading: true);
    try {
      final response = await _api.post<Map<String, dynamic>>('/auth/login',
          data: {'email': email, 'password': password});
      final data = response.data!;
      await _api.saveTokens(
          data['accessToken'] as String, data['refreshToken'] as String);
      state = const AuthState(initializing: false, authenticated: true);
    } catch (error) {
      state = AuthState(
          initializing: false, loading: false, error: _loginError(error));
    }
  }

  String _loginError(Object error) {
    if (error is DioException) {
      if (error.response?.statusCode == 401) {
        return 'E-Mail-Adresse oder Passwort sind falsch.';
      }
      if (error.type == DioExceptionType.connectionTimeout ||
          error.type == DioExceptionType.connectionError ||
          error.type == DioExceptionType.receiveTimeout) {
        return 'Die Werkstatt-API ist nicht erreichbar. Prüfe die API-Adresse und ob dein iPhone im selben Netzwerk ist.';
      }
      final status = error.response?.statusCode;
      if (status != null && status >= 500) {
        return 'Die Werkstatt-API meldet einen Serverfehler ($status).';
      }
    }
    return 'Anmeldung konnte nicht abgeschlossen werden. Bitte versuche es erneut.';
  }

  Future<void> logout() async {
    await _api.clearToken();
    state = const AuthState(initializing: false);
  }
}

final authControllerProvider = StateNotifierProvider<AuthController, AuthState>(
    (ref) => AuthController(ref.read(apiClientProvider)));
