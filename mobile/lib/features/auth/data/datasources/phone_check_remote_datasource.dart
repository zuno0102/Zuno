import 'package:dio/dio.dart';
import 'package:zuno/core/constants/api_constants.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/core/network/dio_error_mapper.dart';
import 'package:zuno/features/auth/data/models/register_request_model.dart';
import 'package:zuno/features/auth/data/models/user_model.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';

/// The mobile number check: the code sent before an account is created, and confirming the
/// signed-in account's own number.
class PhoneCheckRemoteDataSource {
  PhoneCheckRemoteDataSource(this._dio);

  final Dio _dio;

  /// Sends the sign-up code. A server without the endpoint (404) has no check: no code needed.
  Future<PhoneCodeSent> sendSignUpCode(RegisterRequestModel form) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiConstants.registerSendCodePath,
        data: form.toJson(),
      );
      return PhoneCodeSent.fromJson(response.data!);
    } on DioException catch (e) {
      final error = mapDioExceptionToAppException(e);
      if (error is NotFoundAppException) {
        return const PhoneCodeSent.notRequired();
      }
      throw error;
    }
  }

  Future<AccountPhone> getMyPhone() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiConstants.myPhonePath,
      );
      return AccountPhone.fromJson(response.data!);
    } on DioException catch (e) {
      throw mapDioExceptionToAppException(e);
    }
  }

  Future<PhoneCodeSent> sendMyCode(String phone) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiConstants.myPhoneSendCodePath,
        data: {'phone': phone},
      );
      return PhoneCodeSent.fromJson(response.data!);
    } on DioException catch (e) {
      throw mapDioExceptionToAppException(e);
    }
  }

  Future<UserModel> verifyMyCode(
    String phone, {
    String? code,
    String? firebaseIdToken,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiConstants.myPhoneVerifyPath,
        data: {
          'phone': phone,
          'code': ?code,
          'firebaseIdToken': ?firebaseIdToken,
        },
      );
      return UserModel.fromJson(response.data!);
    } on DioException catch (e) {
      throw mapDioExceptionToAppException(e);
    }
  }
}
