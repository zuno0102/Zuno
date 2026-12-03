import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/core/store_billing/store_purchaser.dart';
import 'package:zuno/core/store_billing/store_purchaser_provider.dart';
import 'package:zuno/features/business_plan/domain/business_plan.dart';
import 'package:zuno/features/business_plan/presentation/business_plan_providers.dart';
import 'package:zuno/features/business_plan/presentation/business_plans_screen.dart';
import 'package:zuno/features/business_plan/presentation/store_checkout.dart';
import 'package:zuno/features/vacancy/domain/entities/vacancy_options.dart';
import 'package:zuno/features/vacancy/domain/entities/vacancy_payment.dart';
import 'package:zuno/features/vacancy/presentation/providers/vacancy_providers.dart';
import 'package:zuno/features/vacancy/presentation/widgets/vacancy_payment_flow.dart';

import '../vacancy/vacancy_fixtures.dart';

import 'business_plan_fakes.dart';

/// A store that sells whatever it is told to, at the prices it is told.
class FakeStorePurchaser implements StorePurchaser {
  FakeStorePurchaser({this.prices = const {}});

  Map<String, String> prices;

  /// What the next purchase does: a receipt by default, or throws this.
  Object? failNext;

  final bought = <String>[];
  final finished = <StoreReceipt>[];
  final _unfinished = StreamController<StoreReceipt>.broadcast();

  void handBack(StoreReceipt receipt) => _unfinished.add(receipt);

  @override
  StoreChannel? get channel => StoreChannel.googlePlay;

  @override
  Future<Map<String, StoreProduct>> loadProducts(Set<String> ids) async => {
    for (final id in ids)
      if (prices[id] case final price?) id: StoreProduct(id: id, price: price),
  };

  @override
  Future<StoreReceipt> buy(String productId) async {
    if (failNext case final error?) {
      failNext = null;
      throw error;
    }
    bought.add(productId);
    return StoreReceipt(productId: productId, token: 'token-$productId');
  }

  @override
  Stream<StoreReceipt> get unfinished => _unfinished.stream;

  @override
  Future<void> finish(StoreReceipt receipt) async => finished.add(receipt);
}

const _storePrices = {
  'zuno.plan.service_monthly': '₹229.00',
  'zuno.plan.all3_monthly': '₹749.00',
  'zuno.plan.all3_annual': '₹7,499.00',
};

Future<(FakeBusinessPlanRepository, FakeStorePurchaser, ProviderContainer)> _pump(
  WidgetTester tester, {
  StoreChannel? channel = StoreChannel.googlePlay,
  BusinessPlan? plan,
  FakeStorePurchaser? store,
  String? pickedPlanCode,
}) async {
  tester.view.physicalSize = const Size(1080, 2600);
  tester.view.devicePixelRatio = 2.5;
  addTearDown(tester.view.reset);
  SharedPreferences.setMockInitialValues({});
  final repo = FakeBusinessPlanRepository(
    plan ?? testBusinessPlan(googlePlayBilling: true, appStoreBilling: true),
  );
  final purchaser = store ?? FakeStorePurchaser(prices: _storePrices);
  final container = ProviderContainer(
    overrides: [
      businessPlanRepositoryProvider.overrideWithValue(repo),
      storeChannelProvider.overrideWithValue(channel),
      storePurchaserProvider.overrideWithValue(purchaser),
    ],
  );
  addTearDown(container.dispose);
  await tester.pumpWidget(
    UncontrolledProviderScope(
      container: container,
      child: MaterialApp(
        home: BusinessPlansScreen(pickedPlanCode: pickedPlanCode),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return (repo, purchaser, container);
}

BusinessPlan _running() => testBusinessPlan(
  planName: 'All 3',
  isBasic: false,
  endsAt: DateTime(2026, 12, 21),
  includes: ListingArea.values.toSet(),
  googlePlayBilling: true,
);

void main() {
  group('In the Android and iPhone apps', () {
    testWidgets('a plan shows the store\'s price, never the website\'s', (
      tester,
    ) async {
      await _pump(tester);

      expect(find.text('₹749.00'), findsOneWidget);
      expect(find.text('₹699'), findsNothing);
      expect(
        find.textContaining('in the Android and iPhone apps'),
        findsNothing,
        reason: 'the apps never compare with the website',
      );
      expect(find.textContaining('Save'), findsNothing);
    });

    testWidgets('a product the store doesn\'t sell says so, with no Buy', (
      tester,
    ) async {
      await _pump(tester);

      expect(
        find.byKey(const ValueKey('plan-not-available-rent-monthly')),
        findsOneWidget,
      );
      expect(
        find.byKey(const ValueKey('plan-buy-rent-monthly')),
        findsNothing,
      );
      expect(find.text(StorePurchaseMessages.notAvailable), findsOneWidget);
    });

    testWidgets('with the store not set up on the server, nothing is sold', (
      tester,
    ) async {
      await _pump(tester, plan: testBusinessPlan());

      expect(find.byType(FilledButton), findsNothing);
      expect(find.text(StorePurchaseMessages.notAvailable), findsNWidgets(3));
    });

    testWidgets('Buy pays in the store, then the server applies it', (
      tester,
    ) async {
      final (repo, store, _) = await _pump(tester);
      repo.afterPurchase = _running();

      await tester.tap(find.byKey(const ValueKey('plan-buy-all3-monthly')));
      await tester.pumpAndSettle();
      expect(find.textContaining('paid through Google Play'), findsOneWidget);
      await tester.tap(find.text('Pay ₹749.00'));
      await tester.pumpAndSettle();

      expect(store.bought, ['zuno.plan.all3_monthly']);
      expect(repo.storeConfirmed.single, (
        'p-a-m',
        StoreChannel.googlePlay,
        'zuno.plan.all3_monthly',
        'token-zuno.plan.all3_monthly',
      ));
      expect(repo.started, isEmpty, reason: 'no Razorpay in the apps');
      expect(
        store.finished.single.productId,
        'zuno.plan.all3_monthly',
        reason: 'the store is told only after the server applied it',
      );
      expect(find.textContaining('All 3 is active till'), findsOneWidget);
    });

    testWidgets('closing the store\'s sheet charges nothing', (tester) async {
      final (repo, store, _) = await _pump(tester);
      store.failNext = const StorePurchaseCancelled();

      await tester.tap(find.byKey(const ValueKey('plan-buy-all3-monthly')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Pay ₹749.00'));
      await tester.pumpAndSettle();

      expect(repo.storeConfirmed, isEmpty);
      expect(find.text(StorePurchaseMessages.cancelled), findsOneWidget);
    });

    testWidgets(
      'paid but the server unreachable: kept for the next start, not lost',
      (tester) async {
        final (repo, store, _) = await _pump(tester);
        repo.storeError = const NetworkAppException('offline');

        await tester.tap(find.byKey(const ValueKey('plan-buy-all3-monthly')));
        await tester.pumpAndSettle();
        await tester.tap(find.text('Pay ₹749.00'));
        await tester.pumpAndSettle();

        expect(find.text(StorePurchaseMessages.notApplied), findsOneWidget);
        expect(store.finished, isEmpty, reason: 'unfinished, so the store hands it back');
        final prefs = await SharedPreferences.getInstance();
        expect(
          prefs.getString('store_purchase_target_zuno.plan.all3_monthly'),
          isNotNull,
          reason: 'what it was for is remembered',
        );
      },
    );

    testWidgets('a purchase handed back on start is applied and finished', (
      tester,
    ) async {
      final (repo, store, container) = await _pump(tester);
      final prefs = await SharedPreferences.getInstance();
      await prefs.setString(
        'store_purchase_target_zuno.plan.all3_monthly',
        const StorePurchaseTarget.plan('p-a-m').toJson(),
      );
      container.read(storeCheckoutProvider);

      store.handBack(
        const StoreReceipt(productId: 'zuno.plan.all3_monthly', token: 'late-token'),
      );
      await tester.pumpAndSettle();

      expect(repo.storeConfirmed.single.$4, 'late-token');
      expect(store.finished.single.token, 'late-token');
      expect(
        prefs.getString('store_purchase_target_zuno.plan.all3_monthly'),
        isNull,
      );
    });
  });

  // Not a store build: the APK shared by link, and the website. Plans are paid with Razorpay.
  // (Tests run as an app, not a browser, so this is the APK's view.)
  group('Not a store build (APK and website)', () {
    testWidgets('the plan shows the Razorpay price; the app comparison is only on the website', (
      tester,
    ) async {
      await _pump(tester, channel: null);

      expect(find.text('₹699'), findsOneWidget);
      // "₹749 in the apps" would be wrong inside the APK, which is itself an app.
      expect(find.text('₹749 in the Android and iPhone apps'), findsNothing);
    });

    test('only a store build asks the store; any other build uses Razorpay', () {
      // This test run is not built with STORE_BILLING, like the APK.
      expect(storeBillingBuild, isFalse);
      expect(storeChannelForPlatform(), isNull);
    });

    testWidgets('Buy pays with Razorpay, never a store', (tester) async {
      final (repo, store, _) = await _pump(tester, channel: null);
      repo.afterPurchase = _running();

      await tester.tap(find.byKey(const ValueKey('plan-buy-all3-monthly')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Pay ₹699'));
      await tester.pumpAndSettle();

      expect(repo.started, ['p-a-m']);
      expect(store.bought, isEmpty);
    });

    testWidgets('a link naming a plan opens with that plan picked', (
      tester,
    ) async {
      await _pump(tester, channel: null, pickedPlanCode: 'all3-annual');

      expect(
        find.byKey(const ValueKey('plan-offer-all3-annual')),
        findsOneWidget,
        reason: 'an annual plan opens the Annual list',
      );
      final card = tester.widget<Card>(
        find.byKey(const ValueKey('plan-offer-all3-annual')),
      );
      expect(
        (card.shape! as RoundedRectangleBorder).side.width,
        3,
        reason: 'the picked plan is drawn out',
      );
    });
  });

  group('Hiring-post fee in the apps', () {
    Future<(FakeVacancyRepository, FakeStorePurchaser)> pumpFee(
      WidgetTester tester, {
      bool storeOn = true,
    }) async {
      SharedPreferences.setMockInitialValues({});
      final repo = FakeVacancyRepository()
        ..options = VacancyOptions(
          jobTypes: const [],
          feePlans: const [
            VacancyFeePlan(
              id: 'f-30',
              name: '1 month',
              amount: 99,
              listingDays: 30,
              playProductId: 'zuno.hiring.30d',
              appStoreProductId: 'zuno.hiring.30d',
            ),
          ],
          allowedFileExtensions: const ['pdf'],
          maxFileSizeBytes: 1,
          googlePlayBilling: storeOn,
        )
        ..afterStoreFee = ((id) async => vacancy(id: id))
        ..myVacancies = (() async => VacancyPage(items: [vacancy()]));
      final store = FakeStorePurchaser(prices: {'zuno.hiring.30d': '₹129.00'});
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            vacancyRepositoryProvider.overrideWithValue(repo),
            storeChannelProvider.overrideWithValue(StoreChannel.googlePlay),
            storePurchaserProvider.overrideWithValue(store),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: Consumer(
                builder: (context, ref, _) => TextButton(
                  onPressed: () => payVacancyFee(context, ref, vacancy()),
                  child: const Text('Post'),
                ),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('Post'));
      await tester.pumpAndSettle();
      return (repo, store);
    }

    testWidgets('the fee is paid in the store at its price, then applied', (
      tester,
    ) async {
      final (repo, store) = await pumpFee(tester);

      expect(find.text('Pay ₹129.00 to post?'), findsOneWidget);
      expect(find.text('Pay ₹99'), findsNothing, reason: 'never the website price');
      await tester.tap(find.text('Pay ₹129.00'));
      await tester.pumpAndSettle();

      expect(store.bought, ['zuno.hiring.30d']);
      expect(repo.storeFees.single.$2, 'f-30');
      expect(repo.storeFees.single.$5, 'token-zuno.hiring.30d');
      expect(find.text('Your job is live for 30 days.'), findsOneWidget);
    });

    testWidgets('with the store not set up, it says so and charges nothing', (
      tester,
    ) async {
      final (repo, store) = await pumpFee(tester, storeOn: false);

      expect(find.text(StorePurchaseMessages.notAvailable), findsOneWidget);
      expect(store.bought, isEmpty);
      expect(repo.storeFees, isEmpty);
    });
  });
}
