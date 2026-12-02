import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/features/moderation/domain/moderation.dart';
import 'package:zuno/features/moderation/presentation/providers/moderation_providers.dart';
import 'package:zuno/features/moderation/presentation/screens/blocked_users_screen.dart';
import 'package:zuno/features/moderation/presentation/widgets/report_menu_button.dart';

class _FakeModeration implements ModerationRepository {
  final reports = <(ReportTarget, String, String?)>[];
  final blocked = <String, String>{};
  String? refuseWith;

  @override
  Future<List<ReportReason>> reasons() async => const [
    ReportReason(code: 'Spam', label: 'Spam'),
    ReportReason(code: 'ScamOrFraud', label: 'Scam or fraud'),
  ];

  @override
  Future<String> report(ReportTarget target, {required String reason, String? details}) async {
    if (refuseWith case final message?) throw Exception(message);
    reports.add((target, reason, details));
    return "Thanks. We'll review this within 24 hours.";
  }

  @override
  Future<List<BlockedUser>> blocks() async => [
    for (final e in blocked.entries) BlockedUser(userId: e.key, name: e.value, blockedAt: DateTime(2026, 12, 2)),
  ];

  @override
  Future<void> block(String userId) async => blocked[userId] = 'Ravi Kumar';

  @override
  Future<void> unblock(String userId) async => blocked.remove(userId);
}

const _post = ReportTarget(
  area: ReportArea.marketplace,
  contentType: ReportContentType.post,
  contentId: 'post-1',
  reportedUserId: 'seller-1',
  label: 'this post',
);

Future<void> _pump(WidgetTester tester, _FakeModeration fake, Widget child) async {
  tester.view.physicalSize = const Size(1080, 2400);
  tester.view.devicePixelRatio = 3;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [moderationRepositoryProvider.overrideWithValue(fake)],
      child: MaterialApp(home: child),
    ),
  );
  await tester.pumpAndSettle();
}

Widget _screenWithMenu({String? blockName = 'Ravi Kumar', VoidCallback? onBlocked}) => Scaffold(
  appBar: AppBar(actions: [ReportMenuButton(target: _post, blockName: blockName, onBlocked: onBlocked)]),
);

void main() {
  late _FakeModeration fake;

  setUp(() => fake = _FakeModeration());

  Future<void> openMenu(WidgetTester tester) async {
    await tester.tap(find.byKey(const ValueKey('report-menu-post-1')));
    await tester.pumpAndSettle();
  }

  testWidgets('the menu offers Report, and Block with the name', (tester) async {
    await _pump(tester, fake, _screenWithMenu());
    await openMenu(tester);

    expect(find.text('Report'), findsOneWidget);
    expect(find.text('Block Ravi Kumar'), findsOneWidget);
  });

  testWidgets('without a name there is nobody to block', (tester) async {
    await _pump(tester, fake, _screenWithMenu(blockName: null));
    await openMenu(tester);

    expect(find.text('Report'), findsOneWidget);
    expect(find.textContaining('Block'), findsNothing);
  });

  testWidgets('the sheet lists the reasons and asks for one before sending', (tester) async {
    await _pump(tester, fake, _screenWithMenu());
    await openMenu(tester);
    await tester.tap(find.text('Report'));
    await tester.pumpAndSettle();

    expect(find.text('Report this post'), findsOneWidget);
    expect(find.text('Scam or fraud'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('report-submit')));
    await tester.pumpAndSettle();

    expect(find.text('Choose a reason.'), findsOneWidget);
    expect(fake.reports, isEmpty);
  });

  testWidgets('a report is sent with the reason and details, then thanks the person', (tester) async {
    await _pump(tester, fake, _screenWithMenu());
    await openMenu(tester);
    await tester.tap(find.text('Report'));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('report-reason-ScamOrFraud')));
    await tester.enterText(find.byKey(const ValueKey('report-details')), 'Asks for money first');
    await tester.tap(find.byKey(const ValueKey('report-submit')));
    await tester.pumpAndSettle();

    final (target, reason, details) = fake.reports.single;
    expect(target.contentId, 'post-1');
    expect(target.reportedUserId, 'seller-1');
    expect(reason, 'ScamOrFraud');
    expect(details, 'Asks for money first');
    expect(find.text("Thanks. We'll review this within 24 hours."), findsOneWidget);
    expect(find.text('Report this post'), findsNothing);
  });

  testWidgets("the server's refusal stays in the sheet", (tester) async {
    fake.refuseWith = 'You already reported this.';
    await _pump(tester, fake, _screenWithMenu());
    await openMenu(tester);
    await tester.tap(find.text('Report'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('report-reason-Spam')));
    await tester.tap(find.byKey(const ValueKey('report-submit')));
    await tester.pumpAndSettle();

    expect(find.textContaining('You already reported this.'), findsOneWidget);
    expect(find.text('Report this post'), findsOneWidget);
  });

  testWidgets('block asks first, then blocks and tells the screen', (tester) async {
    var told = false;
    await _pump(tester, fake, _screenWithMenu(onBlocked: () => told = true));
    await openMenu(tester);
    await tester.tap(find.text('Block Ravi Kumar'));
    await tester.pumpAndSettle();

    expect(find.text('Block Ravi Kumar?'), findsOneWidget);
    expect(find.text("They won't be able to message you, and you won't see their posts."), findsOneWidget);

    await tester.tap(find.widgetWithText(FilledButton, 'Block'));
    await tester.pumpAndSettle();

    expect(fake.blocked.keys, ['seller-1']);
    expect(told, isTrue);
  });

  testWidgets('cancelling the block changes nothing', (tester) async {
    await _pump(tester, fake, _screenWithMenu());
    await openMenu(tester);
    await tester.tap(find.text('Block Ravi Kumar'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();

    expect(fake.blocked, isEmpty);
  });

  testWidgets('Blocked users lists them, and Unblock takes them off', (tester) async {
    fake.blocked['seller-1'] = 'Ravi Kumar';
    await _pump(tester, fake, const BlockedUsersScreen());

    expect(find.text('Ravi Kumar'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('unblock-seller-1')));
    await tester.pumpAndSettle();

    expect(fake.blocked, isEmpty);
    expect(find.text("You haven't blocked anyone"), findsOneWidget);
  });
}
