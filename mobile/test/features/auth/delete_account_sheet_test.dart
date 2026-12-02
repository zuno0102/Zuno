import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/features/auth/domain/entities/user.dart';
import 'package:zuno/features/auth/domain/repositories/auth_repository.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';
import 'package:zuno/features/auth/presentation/widgets/delete_account_link.dart';

/// Deleting the account from the profile: what it says, what it refuses, and signing out after.
class _FakeAuth implements AuthRepository {
  String? deletedWith;
  int logouts = 0;

  /// What the server says instead of deleting, or null to delete.
  String? refusal;

  @override
  Future<void> deleteMyAccount({required String password}) async {
    if (refusal case final message?) throw _ServerSays(message);
    deletedWith = password;
  }

  @override
  Future<void> logout() async => logouts++;

  @override
  Future<User?> restoreSession() async => const User(
    id: 'u1',
    email: 'priya@zuno.local',
    phoneNumber: '9847043210',
    firstName: 'Priya',
    lastName: 'Nair',
    profileImageUrl: null,
    role: 'Customer',
    emailConfirmed: false,
    phoneNumberConfirmed: true,
  );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _ServerSays implements Exception {
  const _ServerSays(this.message);

  final String message;

  @override
  String toString() => message;
}

void main() {
  late _FakeAuth auth;

  setUp(() => auth = _FakeAuth());

  Future<void> openSheet(WidgetTester tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 2.6;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [authRepositoryProvider.overrideWithValue(auth)],
        child: const MaterialApp(
          home: Scaffold(body: Center(child: DeleteAccountLink())),
        ),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('profile-delete-account')));
    await tester.pumpAndSettle();
  }

  Future<void> tapDelete(WidgetTester tester) async {
    await tester.ensureVisible(find.byKey(const ValueKey('delete-account-confirm')));
    await tester.tap(find.byKey(const ValueKey('delete-account-confirm')));
    await tester.pumpAndSettle();
  }

  String? banner(WidgetTester tester) {
    final found = find.descendant(
      of: find.byKey(const ValueKey('delete-account-message')),
      matching: find.byType(Text),
    );
    return found.evaluate().isEmpty ? null : tester.widget<Text>(found.first).data;
  }

  testWidgets('says what is removed and what is kept', (tester) async {
    await openSheet(tester);

    expect(find.text('Delete your account'), findsOneWidget);
    expect(find.textContaining('Your name, email, mobile, photo'), findsOneWidget);
    expect(find.textContaining('Past bookings, orders, payments and wages'), findsOneWidget);
    expect(find.textContaining("It can't be undone"), findsOneWidget);
  });

  testWidgets('no password: asks for it, deletes nothing', (tester) async {
    await openSheet(tester);

    await tapDelete(tester);

    expect(banner(tester), 'Enter your password to delete your account.');
    expect(auth.deletedWith, isNull);
  });

  testWidgets('not ticked: asks to confirm, deletes nothing', (tester) async {
    await openSheet(tester);
    await tester.enterText(find.byKey(const ValueKey('delete-account-password')), 'Demo@12345');

    await tapDelete(tester);

    expect(banner(tester), 'Tick the box to confirm you want to delete your account.');
    expect(auth.deletedWith, isNull);
  });

  testWidgets("the server's refusal shows in the sheet, which stays open", (tester) async {
    auth.refusal = 'You have 2 open bookings. Finish or cancel them before deleting your account.';
    await openSheet(tester);
    await tester.enterText(find.byKey(const ValueKey('delete-account-password')), 'Demo@12345');
    await tester.tap(find.byKey(const ValueKey('delete-account-understood')));
    await tester.pump();

    await tapDelete(tester);

    expect(banner(tester), auth.refusal);
    expect(find.text('Delete your account'), findsOneWidget);
    expect(auth.logouts, 0);
  });

  testWidgets('typing clears the message', (tester) async {
    await openSheet(tester);
    await tapDelete(tester);
    expect(banner(tester), isNotNull);

    await tester.enterText(find.byKey(const ValueKey('delete-account-password')), 'D');
    await tester.pump();

    expect(banner(tester), isNull);
  });

  testWidgets('deleted: closes, signs out and says so', (tester) async {
    await openSheet(tester);
    await tester.enterText(find.byKey(const ValueKey('delete-account-password')), 'Demo@12345');
    await tester.tap(find.byKey(const ValueKey('delete-account-understood')));
    await tester.pump();

    await tapDelete(tester);

    expect(auth.deletedWith, 'Demo@12345');
    expect(auth.logouts, 1);
    expect(find.text('Delete your account'), findsNothing);
    expect(find.text('Your account is deleted.'), findsOneWidget);
  });

  testWidgets('Keep my account closes it without deleting', (tester) async {
    await openSheet(tester);

    await tester.ensureVisible(find.text('Keep my account'));
    await tester.tap(find.text('Keep my account'));
    await tester.pumpAndSettle();

    expect(find.text('Delete your account'), findsNothing);
    expect(auth.deletedWith, isNull);
  });
}
