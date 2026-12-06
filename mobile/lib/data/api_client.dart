import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

String _defaultApiBaseUrl() {
  const configured = String.fromEnvironment('API_BASE_URL');
  if (configured.isNotEmpty) return configured;
  return 'https://werkstatt-api.kleverweb.de/api/v1';
}

class ApiClient {
  ApiClient({String? baseUrl})
      : _dio = Dio(BaseOptions(
            baseUrl: baseUrl ?? _defaultApiBaseUrl(),
            connectTimeout: const Duration(seconds: 8),
            sendTimeout: const Duration(seconds: 8),
            receiveTimeout: const Duration(seconds: 12))) {
    _dio.interceptors.add(InterceptorsWrapper(
      onRequest: (options, handler) async {
        final token = await _storage.read(key: 'accessToken');
        if (token != null) {
          options.headers['Authorization'] = 'Bearer $token';
        }
        handler.next(options);
      },
      onError: (error, handler) {
        if (error.response?.statusCode == 401 &&
            !_isAuthRequest(error.requestOptions.path) &&
            error.requestOptions.extra['retriedAfterRefresh'] != true) {
          _retryAfterRefresh(error, handler);
          return;
        }
        _logApiError(error);
        handler.next(error);
      },
    ));
  }

  final Dio _dio;
  static const _storage = FlutterSecureStorage();
  Future<bool>? _refreshInProgress;

  bool _isAuthRequest(String path) =>
      path.endsWith('/auth/login') || path.endsWith('/auth/refresh');

  Future<void> _retryAfterRefresh(
      DioException error, ErrorInterceptorHandler handler) async {
    try {
      final refreshed = await (_refreshInProgress ??=
          _refreshAccessToken().whenComplete(() => _refreshInProgress = null));
      if (!refreshed) {
        _logApiError(error);
        handler.next(error);
        return;
      }
      final request = error.requestOptions;
      request.extra['retriedAfterRefresh'] = true;
      final response = await _dio.fetch<dynamic>(request);
      handler.resolve(response);
    } on DioException catch (refreshError) {
      _logApiError(refreshError);
      handler.next(error);
    } catch (_) {
      _logApiError(error);
      handler.next(error);
    }
  }

  Future<bool> _refreshAccessToken() async {
    final refreshToken = await _storage.read(key: 'refreshToken');
    if (refreshToken == null || refreshToken.isEmpty) return false;
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        '/auth/refresh',
        data: {'refreshToken': refreshToken},
      );
      final data = response.data;
      final accessToken = data?['accessToken'] as String?;
      final replacement = data?['refreshToken'] as String?;
      if (accessToken == null || replacement == null) return false;
      await saveTokens(accessToken, replacement);
      return true;
    } on DioException {
      await clearToken();
      return false;
    }
  }

  void _logApiError(DioException error) {
    if (!kDebugMode) return;
    final status = error.response?.statusCode?.toString() ?? '-';
    debugPrint(
      '[API] ${error.requestOptions.method} ${error.requestOptions.uri} '
      'failed (status: $status, type: ${error.type}, '
      'message: ${error.message ?? 'unknown'})',
    );
  }

  Future<Response<T>> get<T>(String path,
          {Map<String, dynamic>? queryParameters}) =>
      _dio.get<T>(path, queryParameters: queryParameters);
  Future<Uint8List> getBytes(String path) async {
    final response = await _dio.get<List<int>>(
      path,
      options: Options(responseType: ResponseType.bytes),
    );
    return Uint8List.fromList(response.data ?? const <int>[]);
  }

  Future<Response<T>> post<T>(String path, {Object? data}) =>
      _dio.post<T>(path, data: data);

  Future<Response<T>> put<T>(String path, {Object? data}) =>
      _dio.put<T>(path, data: data);
  Future<Response<T>> postMultipart<T>(String path,
          {required MultipartFile file,
          Map<String, dynamic>? fields,
          Duration? receiveTimeout}) =>
      _dio.post<T>(path,
          data: FormData.fromMap({'file': file, ...?fields}),
          options: Options(receiveTimeout: receiveTimeout));

  Future<void> saveTokens(String accessToken, String refreshToken) async {
    await _storage.write(key: 'accessToken', value: accessToken);
    await _storage.write(key: 'refreshToken', value: refreshToken);
  }

  Future<void> saveToken(String token) => _storage
      .write(key: 'accessToken', value: token)
      .timeout(const Duration(seconds: 5));

  Future<void> clearToken() async {
    await _storage
        .delete(key: 'accessToken')
        .timeout(const Duration(seconds: 5));
    await _storage
        .delete(key: 'refreshToken')
        .timeout(const Duration(seconds: 5));
  }

  Future<bool> hasToken() async =>
      (await _storage
          .read(key: 'accessToken')
          .timeout(const Duration(seconds: 5))) !=
      null;
}
