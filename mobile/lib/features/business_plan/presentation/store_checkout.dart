import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/core/store_billing/store_purchaser.dart';
import 'package:zuno/core/store_billing/store_purchaser_provider.dart';
import 'package:zuno/features/business_plan/domain/business_plan.dart';
import 'package:zuno/features/business_plan/presentation/business_plan_providers.dart';
import 'package:zuno/features/vacancy/domain/entities/vacancy.dart';
import 'package:zuno/features/vacancy/presentation/providers/business_vacancies_notifier.dart';
import 'package:zuno/features/vacancy/presentation/providers/vacancy_providers.dart';

part 'store_checkout.g.dart';

/// What a store purchase is for, remembered before the store's sheet opens: a purchase interrupted
/// by the app closing is applied on the next start instead of being lost.
class StorePurchaseTarget {
  const StorePurchaseTarget.plan(String planId)
    : kind = _plan,
      id = planId,
      feePlanId = null;

  const StorePurchaseTarget.hiringFee(String vacancyId, String this.feePlanId)
    : kind = _hiring,
      id = vacancyId;

  const StorePurchaseTarget._(this.kind, this.id, this.feePlanId);

  static const _plan = 'plan';
  static const _hiring = 'hiring';

  final String kind;
  final String id;
  final String? feePlanId;

  bool get isPlan => kind == _plan;

  String toJson() =>
      jsonEncode({'kind': kind, 'id': id, 'feePlanId': feePlanId});

  static StorePurchaseTarget? fromJson(String? text) {
    if (text == null) return null;
    try {
      final map = jsonDecode(text) as Map<String, dynamic>;
      return StorePurchaseTarget._(
        map['kind'] as String,
        map['id'] as String,
        map['feePlanId'] as String?,
      );
    } on Object {
      return null;
    }
  }
}

/// Buys plans and hiring fees in the Android and iPhone apps, and applies purchases left unfinished.
@Riverpod(keepAlive: true)
class StoreCheckout extends _$StoreCheckout {
  static String _key(String productId) => 'store_purchase_target_$productId';

  StreamSubscription<StoreReceipt>? _resumed;

  @override
  void build() {
    final purchaser = ref.watch(storePurchaserProvider);
    _resumed = purchaser.unfinished.listen(
      (receipt) => unawaited(_resume(receipt)),
    );
    ref.onDispose(() => _resumed?.cancel());
  }

  /// Buys [productId] in the store, then has the server apply it. Returns the plan.
  Future<BusinessPlan> buyPlan(PlanOffer offer, StoreChannel channel) async {
    final productId =
        offer.productFor(channel) ??
        (throw const StorePurchaseFailed(StorePurchaseMessages.notAvailable));
    final token = await _buy(productId, StorePurchaseTarget.plan(offer.id));
    return _afterPaying(() => _applyPlan(offer.id, channel, productId, token));
  }

  /// Buys a hiring-post fee in the store, then has the server apply it. Returns the vacancy.
  Future<Vacancy> buyHiringFee({
    required String vacancyId,
    required String feePlanId,
    required String productId,
    required StoreChannel channel,
  }) async {
    final token = await _buy(
      productId,
      StorePurchaseTarget.hiringFee(vacancyId, feePlanId),
    );
    return _afterPaying(
      () => _applyHiringFee(vacancyId, feePlanId, channel, productId, token),
    );
  }

  StoreReceipt? _current;

  /// The store has taken the payment: if the server can't be reached now, it is applied on the next
  /// start instead (the purchase is left unfinished, so the store hands it back). A refusal from
  /// the server is shown as it is.
  Future<T> _afterPaying<T>(Future<T> Function() apply) async {
    try {
      return await apply();
    } on NetworkAppException {
      throw const StorePurchaseNotApplied();
    } on ServerAppException {
      throw const StorePurchaseNotApplied();
    }
  }

  Future<String> _buy(String productId, StorePurchaseTarget target) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(_key(productId), target.toJson());
    _current = await ref.read(storePurchaserProvider).buy(productId);
    return _current!.token;
  }

  Future<BusinessPlan> _applyPlan(
    String planId,
    StoreChannel channel,
    String productId,
    String token,
  ) async {
    final plan = await ref
        .read(businessPlanRepositoryProvider)
        .confirmStorePurchase(
          planId: planId,
          channel: channel,
          productId: productId,
          token: token,
        );
    await _done(productId);
    ref.invalidate(businessPlanProvider);
    return plan;
  }

  Future<Vacancy> _applyHiringFee(
    String vacancyId,
    String feePlanId,
    StoreChannel channel,
    String productId,
    String token,
  ) async {
    // Straight to the repository: the vacancies list may not be on screen (a purchase applied on
    // start), and it is refreshed afterwards either way.
    final vacancy = await ref
        .read(vacancyRepositoryProvider)
        .confirmStorePayment(
          vacancyId,
          feePlanId: feePlanId,
          channel: channel,
          productId: productId,
          token: token,
        );
    await _done(productId);
    ref
      ..invalidate(businessVacanciesProvider)
      ..invalidate(vacancySummaryProvider);
    return vacancy;
  }

  /// Only once the server applied it: the store is told it was delivered, and the note goes.
  Future<void> _done(String productId) async {
    final receipt = _current;
    if (receipt != null && receipt.productId == productId) {
      await ref.read(storePurchaserProvider).finish(receipt);
      _current = null;
    }
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(_key(productId));
  }

  /// A purchase paid before (the app closed before the server applied it): applied now.
  Future<void> _resume(StoreReceipt receipt) async {
    final channel = ref.read(storePurchaserProvider).channel;
    if (channel == null) return;
    try {
      final prefs = await SharedPreferences.getInstance();
      final target = StorePurchaseTarget.fromJson(
        prefs.getString(_key(receipt.productId)),
      );
      if (target == null) {
        debugPrint(
          '[StoreCheckout] An unfinished purchase of ${receipt.productId} has no target; left for the next start.',
        );
        return;
      }

      _current = receipt;
      if (target.isPlan) {
        await _applyPlan(target.id, channel, receipt.productId, receipt.token);
      } else {
        await _applyHiringFee(
          target.id,
          target.feePlanId!,
          channel,
          receipt.productId,
          receipt.token,
        );
      }
    } on Object catch (error) {
      // Not finished, so the store offers it again next time and nothing is lost.
      debugPrint(
        '[StoreCheckout] An unfinished purchase could not be applied yet: $error',
      );
    }
  }
}
