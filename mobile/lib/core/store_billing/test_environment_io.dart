import 'dart:io';

/// `flutter test` sets this for every test process.
bool runningUnderFlutterTest() => Platform.environment.containsKey('FLUTTER_TEST');
