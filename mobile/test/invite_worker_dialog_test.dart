import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/features/business_owner/domain/entities/business_worker.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_workers_notifier.dart';
import 'package:zuno/features/business_owner/presentation/widgets/invite_worker_dialog.dart';
import 'package:zuno/features/hiring_post/domain/entities/hiring_post.dart';
import 'package:zuno/features/hiring_post/presentation/providers/business_hiring_posts_notifier.dart';

class _Workers extends BusinessWorkersNotifier {
  _Workers({this.refuseWith});

  /// What the server answers, as the app receives it; null means the invite goes through.
  final String? refuseWith;
  final invited = <String>[];

  @override
  Future<List<BusinessWorker>> build() async => const [];

  @override
  Future<void> invite(String workerIdentifier) async {
    invited.add(workerIdentifier);
    if (refuseWith != null) throw ServerAppException(refuseWith!);
  }
}

class _NoPosts extends BusinessHiringPostsNotifier {
  @override
  Future<List<HiringPost>> build() async => const [];
}

void main() {
  late _Workers workers;

  Future<void> openSheet(WidgetTester tester, {String? refuseWith}) async {
    workers = _Workers(refuseWith: refuseWith);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          businessWorkersProvider.overrideWith(() => workers),
          businessHiringPostsProvider.overrideWith(_NoPosts.new),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: Builder(
              builder: (context) => TextButton(
                onPressed: () => showInviteWorkerDialog(context),
                child: const Text('open'),
              ),
            ),
          ),
        ),
      ),
    );
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
  }

  Finder field() => find.byType(TextFormField).first;

  Future<void> send(WidgetTester tester, String typed) async {
    await tester.enterText(field(), typed);
    // Typing drops the suggestions list over the form; leave the field before tapping send.
    FocusManager.instance.primaryFocus?.unfocus();
    await tester.pumpAndSettle();
    await tester.tap(find.text('Send invite'));
    await tester.pumpAndSettle();
  }

  Finder message() => find.byKey(const ValueKey('invite-worker-message'));

  testWidgets('nothing typed: asks for an email or mobile, sends nothing', (
    tester,
  ) async {
    await openSheet(tester);
    await send(tester, '   ');

    expect(find.text('Enter their email or mobile number.'), findsOneWidget);
    expect(workers.invited, isEmpty);
  });

  testWidgets(
    'a name, not an email or mobile: says what to enter, sends nothing',
    (tester) async {
      await openSheet(tester);
      await send(tester, 'ravi');

      expect(
        find.text('Enter an email or a 10-digit mobile number.'),
        findsOneWidget,
      );
      expect(workers.invited, isEmpty);
    },
  );

  testWidgets('a half-typed email: asks for a valid one, sends nothing', (
    tester,
  ) async {
    await openSheet(tester);
    await send(tester, 'ravi@');

    expect(
      find.text('Enter a valid email, like name@example.com.'),
      findsOneWidget,
    );
    expect(workers.invited, isEmpty);
  });

  testWidgets('a mobile typed with +91 and spaces is accepted and sent', (
    tester,
  ) async {
    await openSheet(tester);
    await send(tester, '+91 98765 43210');

    expect(workers.invited, ['+91 98765 43210']);
  });

  testWidgets(
    'the server refuses: its message shows in the sheet, which stays open',
    (tester) async {
      const answer =
          'No one has signed up on Zuno with shajil.0102@gmail.com. Check it, or ask them to sign '
          'up as a worker and then invite them again.';
      await openSheet(tester, refuseWith: answer);
      await send(tester, 'shajil.0102@gmail.com');

      expect(message(), findsOneWidget);
      expect(find.text(answer), findsOneWidget);
      expect(find.text('Invite a worker'), findsOneWidget);
      // The button is usable again for a corrected address.
      expect(
        tester.widget<FilledButton>(find.byType(FilledButton)).onPressed,
        isNotNull,
      );
    },
  );

  testWidgets('typing again clears the old answer', (tester) async {
    await openSheet(tester, refuseWith: 'That is your own account.');
    await send(tester, 'owner@shop.in');
    expect(message(), findsOneWidget);

    await tester.enterText(field(), 'ravi@example.com');
    await tester.pump();

    expect(message(), findsNothing);
  });

  testWidgets('sent: the sheet closes and the screen confirms it', (
    tester,
  ) async {
    await openSheet(tester);
    await send(tester, 'ravi@example.com');

    expect(workers.invited, ['ravi@example.com']);
    expect(find.text('Invite a worker'), findsNothing);
    expect(
      find.text(
        'Invite sent to ravi@example.com. They join your workers list when they accept.',
      ),
      findsOneWidget,
    );
  });
}
