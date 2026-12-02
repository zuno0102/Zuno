import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/domain/entities/user.dart';

/// Checking a mobile number with an SMS code: at sign-up, and for the signed-in account.
abstract interface class PhoneCheckRepository {
  /// Sends the code for a filled-in sign-up form. The server checks the form first, so a taken
  /// email or number is reported here, before any SMS goes out.
  Future<PhoneCodeSent> sendSignUpCode({
    String? email,
    required String phoneNumber,
    required String password,
    required String firstName,
    required String lastName,
    required String role,
  });

  Future<AccountPhone> getMyPhone();

  /// Sends a code to [phone] for the signed-in account.
  Future<PhoneCodeSent> sendMyCode(String phone);

  /// Confirms [phone] with the typed [code], or with Firebase's [firebaseIdToken] when Firebase sent
  /// the code; the account comes back with the number on it, confirmed.
  Future<User> verifyMyCode(
    String phone, {
    String? code,
    String? firebaseIdToken,
  });
}
