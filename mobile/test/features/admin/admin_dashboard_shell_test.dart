import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/constants/app_constants.dart';
import 'package:zuno/features/admin/presentation/screens/admin_dashboard_shell.dart';

/// A Super Admin who signs in to the app is sent to the admin website: admin work is website-only.
void main() {
  Future<void> pumpShell(WidgetTester tester) async {
    await tester.pumpWidget(
      const ProviderScope(child: MaterialApp(home: AdminDashboardShell())),
    );
    await tester.pumpAndSettle();
  }

  testWidgets('shows the admin website address and a way to open it', (
    tester,
  ) async {
    await pumpShell(tester);

    expect(
      find.text(
        "Zuno's admin is on the website now. Open it in a browser on your computer or phone:",
      ),
      findsOneWidget,
    );
    expect(find.text(AppConstants.adminWebsiteUrl), findsOneWidget);
    expect(find.text('Open admin website'), findsOneWidget);
    expect(find.byTooltip('Log out'), findsOneWidget);
  });

  testWidgets('Copy puts the address on the clipboard and says so', (
    tester,
  ) async {
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      SystemChannels.platform,
      (call) async {
        if (call.method == 'Clipboard.setData') {
          copied = (call.arguments as Map)['text'] as String?;
        }
        return null;
      },
    );
    addTearDown(
      () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
        SystemChannels.platform,
        null,
      ),
    );
    await pumpShell(tester);

    await tester.tap(find.byKey(const ValueKey('admin-website-copy')));
    await tester.pumpAndSettle();

    expect(copied, AppConstants.adminWebsiteUrl);
    expect(find.text('Address copied.'), findsOneWidget);
  });
}
