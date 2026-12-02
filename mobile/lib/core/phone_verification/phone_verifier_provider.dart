import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:zuno/core/phone_verification/firebase_phone_verifier.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';

part 'phone_verifier_provider.g.dart';

/// The one Firebase phone check for the app; kept, so a code sent on one screen can be typed on it
/// after a rebuild.
@Riverpod(keepAlive: true)
PhoneVerifier phoneVerifier(Ref ref) => FirebasePhoneVerifier();
