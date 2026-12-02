import 'dart:async';

import 'package:zuno/core/phone_verification/phone_verifier.dart';

/// Stands in for Firebase in tests: "sends" a code, accepts [rightCode], and hands back a proof
/// named after the code, so a test can see which proof reached the server.
class FakePhoneVerifier implements PhoneVerifier {
  FakePhoneVerifier({this.available = true, this.rightCode = '654321'});

  bool available;
  String rightCode;

  /// What Firebase says when asked to send; null sends.
  String? refuseSend;

  final sent = <String>[];
  final resent = <String>[];
  final confirmed = <String>[];
  int resets = 0;
  bool _readByPhone = false;
  final _auto = StreamController<String?>.broadcast();

  @override
  bool get isAvailable => available;

  @override
  Stream<String?> get autoVerified => _auto.stream;

  @override
  Future<void> send(String phone, {bool resend = false}) async {
    if (!available) {
      throw const PhoneVerificationException(
        PhoneVerificationMessages.notSetUp,
      );
    }
    if (refuseSend case final message?) {
      throw PhoneVerificationException(message);
    }
    (resend ? resent : sent).add(phone);
  }

  /// The phone reads the SMS by itself (Android), as Firebase reports it.
  void readByPhone([String? code]) {
    _readByPhone = true;
    _auto.add(code ?? rightCode);
  }

  @override
  Future<String> confirm(String code) async {
    confirmed.add(code);
    if (_readByPhone) {
      _readByPhone = false;
      return 'proof-$rightCode';
    }
    if (code != rightCode) {
      throw const PhoneVerificationException(
        PhoneVerificationMessages.wrongCode,
      );
    }
    return 'proof-$code';
  }

  @override
  void reset() => resets++;
}
