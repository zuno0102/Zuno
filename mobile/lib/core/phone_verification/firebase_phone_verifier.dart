import 'dart:async';

import 'package:firebase_auth/firebase_auth.dart';
import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/foundation.dart';
import 'package:zuno/core/phone_verification/firebase_settings.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';

/// [PhoneVerifier] on Firebase Authentication.
///
/// Firebase is started on first use, not at launch: most sessions never check a number, and a
/// Firebase that cannot start must not stop the app. No Firebase session is kept: once the proof is
/// read, the user Firebase made for the check is deleted, because the person signs in to Zuno, not
/// Firebase.
class FirebasePhoneVerifier implements PhoneVerifier {
  /// India only: every Zuno mobile is an Indian one.
  static const _countryCode = '+91';

  static const _autoRetrievalWait = Duration(seconds: 30);

  final _auto = StreamController<String?>.broadcast();

  Future<FirebaseAuth>? _starting;

  /// Mobile: the id Firebase gave the code just sent, and the token that lets Resend skip checks.
  String? _verificationId;
  int? _resendToken;

  /// Web: the code just sent, waiting for the person to type it.
  ConfirmationResult? _webConfirmation;

  /// The proof read when the phone picked up the SMS by itself.
  String? _autoProof;

  @override
  bool get isAvailable => FirebaseSettings.isConfigured;

  @override
  Stream<String?> get autoVerified => _auto.stream;

  Future<FirebaseAuth> _auth() => _starting ??= () async {
    if (Firebase.apps.isEmpty) {
      await Firebase.initializeApp(options: FirebaseSettings.options);
    }
    return FirebaseAuth.instance;
  }();

  @override
  Future<void> send(String phone, {bool resend = false}) async {
    if (!isAvailable) {
      throw const PhoneVerificationException(
        PhoneVerificationMessages.notSetUp,
      );
    }
    final FirebaseAuth auth;
    try {
      auth = await _auth();
    } catch (error) {
      _starting = null;
      debugPrint('[PhoneVerifier] Firebase did not start: $error');
      throw const PhoneVerificationException(
        PhoneVerificationMessages.notSetUp,
      );
    }

    _autoProof = null;
    final number = '$_countryCode$phone';

    if (kIsWeb) {
      // The browser has no SMS reader: Firebase shows its invisible "not a robot" check instead.
      try {
        _webConfirmation = await auth.signInWithPhoneNumber(number);
      } on FirebaseAuthException catch (error) {
        throw PhoneVerificationException(
          PhoneVerificationMessages.forCode(error.code),
        );
      }
      return;
    }

    final sent = Completer<void>();
    if (!resend) _resendToken = null;
    try {
      await auth.verifyPhoneNumber(
        phoneNumber: number,
        timeout: _autoRetrievalWait,
        forceResendingToken: resend ? _resendToken : null,
        codeSent: (verificationId, resendToken) {
          _verificationId = verificationId;
          _resendToken = resendToken;
          if (!sent.isCompleted) sent.complete();
        },
        // Android read the SMS by itself: proven without typing. The screen fills the code in.
        verificationCompleted: (credential) async {
          try {
            _autoProof = await _proofFrom(auth, credential);
            if (!sent.isCompleted) sent.complete();
            _auto.add(credential.smsCode);
          } on PhoneVerificationException catch (error) {
            debugPrint('[PhoneVerifier] Automatic check failed: $error');
          }
        },
        verificationFailed: (error) {
          final failure = PhoneVerificationException(
            PhoneVerificationMessages.forCode(error.code),
          );
          if (!sent.isCompleted) sent.completeError(failure);
        },
        codeAutoRetrievalTimeout: (verificationId) =>
            _verificationId = verificationId,
      );
    } on FirebaseAuthException catch (error) {
      throw PhoneVerificationException(
        PhoneVerificationMessages.forCode(error.code),
      );
    }
    return sent.future;
  }

  @override
  Future<String> confirm(String code) async {
    if (_autoProof case final proof?) {
      _autoProof = null;
      return proof;
    }
    final auth = await _auth();

    if (kIsWeb) {
      final confirmation = _webConfirmation;
      if (confirmation == null) {
        throw const PhoneVerificationException(
          PhoneVerificationMessages.askFirst,
        );
      }
      try {
        final result = await confirmation.confirm(code);
        return await _tokenOf(auth, result.user);
      } on FirebaseAuthException catch (error) {
        throw PhoneVerificationException(
          PhoneVerificationMessages.forCode(error.code),
        );
      }
    }

    final verificationId = _verificationId;
    if (verificationId == null) {
      throw const PhoneVerificationException(
        PhoneVerificationMessages.askFirst,
      );
    }
    return _proofFrom(
      auth,
      PhoneAuthProvider.credential(
        verificationId: verificationId,
        smsCode: code,
      ),
    );
  }

  Future<String> _proofFrom(
    FirebaseAuth auth,
    PhoneAuthCredential credential,
  ) async {
    try {
      final result = await auth.signInWithCredential(credential);
      return await _tokenOf(auth, result.user);
    } on FirebaseAuthException catch (error) {
      throw PhoneVerificationException(
        PhoneVerificationMessages.forCode(error.code),
      );
    }
  }

  /// Reads the proof, then forgets the Firebase user straight away: only the proof is kept.
  Future<String> _tokenOf(FirebaseAuth auth, User? user) async {
    try {
      final token = await user?.getIdToken(true);
      if (token == null || token.isEmpty) {
        throw const PhoneVerificationException(
          PhoneVerificationMessages.notSent,
        );
      }
      _verificationId = null;
      _webConfirmation = null;
      return token;
    } on FirebaseAuthException catch (error) {
      throw PhoneVerificationException(
        PhoneVerificationMessages.forCode(error.code),
      );
    } finally {
      await _forget(auth, user);
    }
  }

  /// Leaves Firebase holding nothing for the number: the user Firebase made for the check is
  /// deleted (the proof is already read), or at least signed out if it can't be. Never fails the
  /// check: the person has proven the number either way.
  Future<void> _forget(FirebaseAuth auth, User? user) async {
    try {
      await user?.delete();
    } catch (error) {
      debugPrint('[PhoneVerifier] Could not delete the Firebase user: $error');
    }
    try {
      await auth.signOut();
    } catch (error) {
      debugPrint('[PhoneVerifier] Could not sign out of Firebase: $error');
    }
  }

  @override
  void reset() {
    _verificationId = null;
    _resendToken = null;
    _webConfirmation = null;
    _autoProof = null;
  }
}
