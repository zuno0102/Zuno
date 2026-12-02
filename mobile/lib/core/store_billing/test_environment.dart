/// Whether this is a `flutter test` run, where no store plugin exists. Never true on the web.
library;

export 'test_environment_stub.dart' if (dart.library.io) 'test_environment_io.dart';
