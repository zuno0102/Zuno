import 'package:flutter/foundation.dart';

/// Proves a mobile number is the person's own through Firebase, which sends the SMS itself.
///
/// The server decides whether a number is checked this way (it answers a send-code request with
/// provider "firebase"). The app then asks Firebase for the code, and once the right code is typed
/// hands the server Firebase's signed proof (an ID token) instead of the code.
///
/// Widgets use this rather than Firebase directly, so tests can stand in a fake.
abstract interface class PhoneVerifier {
  /// Whether this build can check numbers at all (it was built with a Firebase project).
  bool get isAvailable;

  /// Sends the code to [phone] (10 digits, an Indian mobile). [resend] asks again for the same
  /// number. Throws [PhoneVerificationException] with words for the person.
  Future<void> send(String phone, {bool resend = false});

  /// Checks [code] and returns Firebase's proof for the server. When the phone already read the
  /// SMS by itself ([autoVerified] fired), the code is not needed and that proof is returned.
  /// Throws [PhoneVerificationException].
  Future<String> confirm(String code);

  /// Fires when the phone read the SMS by itself (Android), with the code when it is known, so the
  /// screen can fill it in and carry on as if it had been typed.
  Stream<String?> get autoVerified;

  /// Forgets the code in progress: the person went back or changed the number.
  void reset();
}

/// The wait before Resend when Firebase sent the code: Firebase gives none of its own, and asking
/// again at once only gets the phone told to slow down.
const firebaseResendSeconds = 30;

/// A failure the person can act on, in their words.
class PhoneVerificationException implements Exception {
  const PhoneVerificationException(this.message);

  final String message;

  @override
  String toString() => message;
}

/// The person's words for what went wrong, for each reason Firebase gives.
abstract final class PhoneVerificationMessages {
  static const notSetUp =
      "Mobile check isn't set up in this version of the app. Update Zuno and try again.";
  static const wrongCode = 'That code is wrong. Check it and try again.';
  static const expired = 'That code has expired. Tap Resend for a new one.';
  static const tooMany =
      'Too many tries from this phone. Try again in a while.';
  static const offline =
      "Couldn't reach the SMS service. Check your connection and try again.";
  static const notSent =
      "We couldn't send the SMS just now. Check the number, or try again in a few minutes.";
  static const badNumber = 'Enter a valid 10-digit mobile number.';
  static const askFirst = 'Tap Resend to get a code.';

  /// The message for a Firebase error code. The code itself goes to the log (the browser console
  /// on the web), since several different setup problems all reach the person as [notSent].
  static String forCode(String code) {
    debugPrint('[PhoneVerifier] Firebase refused: $code');
    return switch (code) {
      'invalid-verification-code' => wrongCode,
      'session-expired' || 'code-expired' => expired,
      'too-many-requests' => tooMany,
      'network-request-failed' => offline,
      'invalid-phone-number' => badNumber,
      'invalid-verification-id' || 'missing-verification-id' => askFirst,
      _ => notSent,
    };
  }
}
