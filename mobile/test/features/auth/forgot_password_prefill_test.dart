import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';
import 'package:zuno/features/auth/presentation/screens/forgot_password_screen.dart';
import 'package:zuno/features/auth/presentation/screens/login_screen.dart';

/// "Forgot password?" takes the email already typed on the sign-in page along, so it is not asked
/// for twice. A mobile number stays behind: the reset link goes by email.
class _SignedOut extends AuthNotifier {
  @override
  Future<AuthState> build() async => const AuthState.unauthenticated();
}

void main() {
  Future<void> typeThenForgot(WidgetTester tester, String typed) async {
    tester.view.physicalSize = const Size(400, 900);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final router = GoRouter(
      initialLocation: '/login',
      routes: [
        GoRoute(path: '/login', builder: (_, _) => const LoginScreen()),
        GoRoute(
          path: '/forgot-password',
          builder: (_, state) => ForgotPasswordScreen(
            email: state.extra is String ? state.extra! as String : null,
          ),
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [authProvider.overrideWith(_SignedOut.new)],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();

    await tester.enterText(
      find.widgetWithText(TextFormField, 'Email or phone'),
      typed,
    );
    await tester.tap(find.text('Forgot password?'));
    await tester.pumpAndSettle();
    expect(find.byType(ForgotPasswordScreen), findsOneWidget);
  }

  String resetEmail(WidgetTester tester) => tester
      .widget<EditableText>(
        find.descendant(
          of: find.byType(ForgotPasswordScreen),
          matching: find.byType(EditableText),
        ),
      )
      .controller
      .text;

  testWidgets('an email typed at sign-in is already in the reset box', (
    tester,
  ) async {
    await typeThenForgot(tester, '  shajil.0102@gmail.com ');
    expect(resetEmail(tester), 'shajil.0102@gmail.com');
  });

  testWidgets('a mobile number is not carried over', (tester) async {
    await typeThenForgot(tester, '9876543210');
    expect(resetEmail(tester), isEmpty);
  });
}
