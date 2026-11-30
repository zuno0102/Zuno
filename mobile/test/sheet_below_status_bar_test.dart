import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:zuno/core/router/push_screen.dart';

/// A full-height sheet (a form, a picker) starts below the phone's status bar and camera — its drag
/// handle, title and pinned messages are never under the clock, the battery or the camera hole.
void main() {
  void phoneWithStatusBar(WidgetTester tester) {
    tester.view.devicePixelRatio = 3;
    tester.view.physicalSize = const Size(1080, 2400);
    // 72 physical pixels at 3× is a 24 dp status bar.
    tester.view.viewPadding = const FakeViewPadding(top: 72);
    tester.view.padding = const FakeViewPadding(top: 72);
    addTearDown(tester.view.reset);
  }

  const sheetKey = ValueKey('sheet');
  const tallSheet = SizedBox(key: sheetKey, height: 5000);

  testWidgets('a sheet opened through the router', (tester) async {
    phoneWithStatusBar(tester);
    final router = GoRouter(
      routes: [
        GoRoute(
          path: '/',
          builder: (context, _) => TextButton(
            onPressed: () => pushSheet<void>(context, tallSheet),
            child: const Text('Open'),
          ),
        ),
        GoRoute(
          path: '/sheet',
          pageBuilder: (_, state) =>
              SheetPage<void>(child: state.extra! as Widget),
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(MaterialApp.router(routerConfig: router));

    await tester.tap(find.text('Open'));
    await tester.pumpAndSettle();

    expect(tester.getTopLeft(find.byKey(sheetKey)).dy, greaterThanOrEqualTo(24));
  });

  testWidgets('a sheet opened without a router', (tester) async {
    phoneWithStatusBar(tester);
    await tester.pumpWidget(
      MaterialApp(
        home: Builder(
          builder: (context) => TextButton(
            onPressed: () => pushSheet<void>(context, tallSheet),
            child: const Text('Open'),
          ),
        ),
      ),
    );

    await tester.tap(find.text('Open'));
    await tester.pumpAndSettle();

    expect(tester.getTopLeft(find.byKey(sheetKey)).dy, greaterThanOrEqualTo(24));
  });
}
