import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/foundation.dart';

/// The Firebase project the app uses to check a mobile number, given at build time.
///
/// Read from `--dart-define` like the API addresses, so no Firebase file is kept in the repo and
/// every build names its own project:
///
/// ```
/// --dart-define=FIREBASE_API_KEY=...        --dart-define=FIREBASE_PROJECT_ID=...
/// --dart-define=FIREBASE_SENDER_ID=...      --dart-define=FIREBASE_AUTH_DOMAIN=...
/// --dart-define=FIREBASE_APP_ID_ANDROID=... --dart-define=FIREBASE_APP_ID_IOS=...
/// --dart-define=FIREBASE_APP_ID_WEB=...     --dart-define=FIREBASE_IOS_BUNDLE_ID=...
/// ```
///
/// None of these is a secret: Firebase identifies the app with them, and only Google can sign the
/// proof the server accepts. A build without them simply has no Firebase.
abstract final class FirebaseSettings {
  static const String apiKey = String.fromEnvironment('FIREBASE_API_KEY');
  static const String projectId = String.fromEnvironment('FIREBASE_PROJECT_ID');
  static const String senderId = String.fromEnvironment('FIREBASE_SENDER_ID');
  static const String authDomain = String.fromEnvironment(
    'FIREBASE_AUTH_DOMAIN',
  );
  static const String androidAppId = String.fromEnvironment(
    'FIREBASE_APP_ID_ANDROID',
  );
  static const String iosAppId = String.fromEnvironment('FIREBASE_APP_ID_IOS');
  static const String webAppId = String.fromEnvironment('FIREBASE_APP_ID_WEB');
  static const String iosBundleId = String.fromEnvironment(
    'FIREBASE_IOS_BUNDLE_ID',
  );

  /// The app id for the platform this build runs on; empty when that platform was not given one.
  static String get _appId {
    if (kIsWeb) return webAppId;
    return switch (defaultTargetPlatform) {
      TargetPlatform.android => androidAppId,
      TargetPlatform.iOS => iosAppId,
      _ => '',
    };
  }

  /// Whether this build can use Firebase on this platform.
  static bool get isConfigured =>
      apiKey.isNotEmpty &&
      projectId.isNotEmpty &&
      senderId.isNotEmpty &&
      _appId.isNotEmpty;

  /// The options to start Firebase with; only call when [isConfigured].
  static FirebaseOptions get options => FirebaseOptions(
    apiKey: apiKey,
    appId: _appId,
    messagingSenderId: senderId,
    projectId: projectId,
    authDomain: authDomain.isEmpty ? '$projectId.firebaseapp.com' : authDomain,
    iosBundleId: iosBundleId.isEmpty ? null : iosBundleId,
  );
}
