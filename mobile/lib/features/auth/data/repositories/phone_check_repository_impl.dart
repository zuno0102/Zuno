import 'package:zuno/features/auth/data/datasources/phone_check_remote_datasource.dart';
import 'package:zuno/features/auth/data/models/register_request_model.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/domain/entities/user.dart';
import 'package:zuno/features/auth/domain/repositories/phone_check_repository.dart';

class PhoneCheckRepositoryImpl implements PhoneCheckRepository {
  PhoneCheckRepositoryImpl(this._remote);

  final PhoneCheckRemoteDataSource _remote;

  @override
  Future<PhoneCodeSent> sendSignUpCode({
    String? email,
    required String phoneNumber,
    required String password,
    required String firstName,
    required String lastName,
    required String role,
  }) => _remote.sendSignUpCode(
    RegisterRequestModel(
      email: email,
      phoneNumber: phoneNumber,
      password: password,
      firstName: firstName,
      lastName: lastName,
      role: role,
    ),
  );

  @override
  Future<AccountPhone> getMyPhone() => _remote.getMyPhone();

  @override
  Future<PhoneCodeSent> sendMyCode(String phone) => _remote.sendMyCode(phone);

  @override
  Future<User> verifyMyCode(
    String phone, {
    String? code,
    String? firebaseIdToken,
  }) async => (await _remote.verifyMyCode(
    phone,
    code: code,
    firebaseIdToken: firebaseIdToken,
  )).toEntity();
}
