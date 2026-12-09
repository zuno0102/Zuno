import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/constants/app_constants.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/features/auth/data/datasources/auth_remote_datasource.dart';
import 'package:zuno/features/auth/data/models/login_request_model.dart';

/// A Dio whose every call is answered with [body], as the envelope interceptor leaves it.
Dio _answering(Map<String, dynamic> body) {
  final dio = Dio();
  dio.interceptors.add(
    InterceptorsWrapper(
      onRequest: (options, handler) => handler.resolve(
        Response<dynamic>(requestOptions: options, statusCode: 200, data: body),
      ),
    ),
  );
  return dio;
}

const _request = LoginRequestModel(
  emailOrPhone: 'admin@example.com',
  password: 'Strong@123',
);

void main() {
  group('Super Admin signing in to the app', () {
    for (final answer in [
      {'requiresTwoFactor': true, 'challengeToken': 'c'},
      {
        'requiresTwoFactorSetup': true,
        'challengeToken': 'c',
        'twoFactorSecret': 'ABCD EFGH',
        'otpauthUri': 'otpauth://totp/x',
      },
    ]) {
      test('is sent to the admin website (${answer.keys.first})', () async {
        final source = AuthRemoteDataSource(_answering(answer));
        await expectLater(
          source.login(_request),
          throwsA(
            isA<AppException>().having(
              (e) => e.message,
              'message',
              'This is a Super Admin account. Use the admin website: https://zuno-admin-three.vercel.app',
            ),
          ),
        );
      });
    }

    test('the message names the admin website', () {
      expect(
        AppConstants.superAdminUseWebsiteMessage,
        contains(AppConstants.adminWebsiteUrl),
      );
    });

    test('anyone else still signs in with tokens', () async {
      final source = AuthRemoteDataSource(
        _answering({
          'accessToken': 'a',
          'refreshToken': 'r',
          'accessTokenExpiresAt': '2030-01-01T00:00:00Z',
          'requiresTwoFactor': false,
          'requiresTwoFactorSetup': false,
          'user': {
            'id': 'u1',
            'firstName': 'Priya',
            'lastName': 'Nair',
            'role': 'Customer',
            'emailConfirmed': true,
            'phoneNumberConfirmed': false,
          },
        }),
      );
      final response = await source.login(_request);
      expect(response.accessToken, 'a');
      expect(response.user.role, 'Customer');
    });
  });
}
