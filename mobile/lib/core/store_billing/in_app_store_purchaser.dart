import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:in_app_purchase/in_app_purchase.dart';
import 'package:zuno/core/store_billing/store_purchaser.dart';

/// [StorePurchaser] on Android (Google Play Billing) and iOS (StoreKit 2), through `in_app_purchase`.
///
/// Every product is a one-time purchase that adds days, like a Razorpay payment. Nothing is consumed
/// or finished here until the server has confirmed it: on Android the server consumes it, and an
/// unconfirmed purchase comes back through [unfinished] the next time the app starts.
class InAppStorePurchaser implements StorePurchaser {
  InAppStorePurchaser({InAppPurchase? store})
    : _store = store ?? InAppPurchase.instance {
    _subscription = _store.purchaseStream.listen(
      _onUpdates,
      onError: (Object error) =>
          debugPrint('[StorePurchaser] Purchase stream error: $error'),
    );
    unawaited(_bringBackUnfinished());
  }

  /// Purchases paid but never applied (the app closed first) come back through the purchase stream:
  /// iOS sends them by itself, Google Play when asked. Consumed ones never come back.
  Future<void> _bringBackUnfinished() async {
    try {
      if (channel == StoreChannel.googlePlay && await _store.isAvailable()) {
        await _store.restorePurchases();
      }
    } on Object catch (error) {
      debugPrint('[StorePurchaser] Unfinished purchases not checked: $error');
    }
  }

  final InAppPurchase _store;
  late final StreamSubscription<List<PurchaseDetails>> _subscription;
  final _unfinished = StreamController<StoreReceipt>.broadcast();
  final _waiting = <String, Completer<StoreReceipt>>{};
  final _products = <String, ProductDetails>{};

  @override
  StoreChannel? get channel => switch (defaultTargetPlatform) {
    _ when kIsWeb => null,
    TargetPlatform.android => StoreChannel.googlePlay,
    TargetPlatform.iOS => StoreChannel.appStore,
    _ => null,
  };

  @override
  Stream<StoreReceipt> get unfinished => _unfinished.stream;

  @override
  Future<Map<String, StoreProduct>> loadProducts(Set<String> ids) async {
    if (ids.isEmpty || channel == null || !await _store.isAvailable()) {
      return {};
    }

    final response = await _store.queryProductDetails(ids);
    if (response.error != null) {
      debugPrint('[StorePurchaser] Products not loaded: ${response.error}');
    }

    final found = <String, StoreProduct>{};
    for (final product in response.productDetails) {
      _products[product.id] = product;
      found[product.id] = StoreProduct(id: product.id, price: product.price);
    }
    return found;
  }

  @override
  Future<StoreReceipt> buy(String productId) async {
    final product =
        _products[productId] ??
        (await _load(productId)) ??
        (throw const StorePurchaseFailed(StorePurchaseMessages.notAvailable));

    final completer = Completer<StoreReceipt>();
    _waiting[productId] = completer;

    // Not consumed by the plugin: the server consumes it once it has applied the days.
    final started = await _store.buyConsumable(
      purchaseParam: PurchaseParam(productDetails: product),
      autoConsume: false,
    );
    if (!started) {
      _waiting.remove(productId);
      throw const StorePurchaseFailed(StorePurchaseMessages.failed);
    }

    return completer.future;
  }

  @override
  Future<void> finish(StoreReceipt receipt) async {
    final details = receipt.handle;
    if (details is PurchaseDetails && details.pendingCompletePurchase) {
      await _store.completePurchase(details);
    }
  }

  Future<ProductDetails?> _load(String productId) async {
    await loadProducts({productId});
    return _products[productId];
  }

  void _onUpdates(List<PurchaseDetails> updates) {
    for (final details in updates) {
      final waiting = _waiting[details.productID];
      switch (details.status) {
        case PurchaseStatus.pending:
          // Still with the store (e.g. a UPI payment being approved). It comes back here when done.
          break;
        case PurchaseStatus.purchased || PurchaseStatus.restored:
          final receipt = StoreReceipt(
            productId: details.productID,
            token: details.verificationData.serverVerificationData,
            handle: details,
          );
          if (waiting != null && !waiting.isCompleted) {
            _waiting.remove(details.productID);
            waiting.complete(receipt);
          } else {
            // Paid before this run, or while nobody waited: applied by whoever listens.
            _unfinished.add(receipt);
          }
        case PurchaseStatus.canceled:
          _waiting
              .remove(details.productID)
              ?.completeError(const StorePurchaseCancelled());
          _finishQuietly(details);
        case PurchaseStatus.error:
          debugPrint('[StorePurchaser] Purchase failed: ${details.error}');
          _waiting
              .remove(details.productID)
              ?.completeError(
                const StorePurchaseFailed(StorePurchaseMessages.failed),
              );
          _finishQuietly(details);
      }
    }
  }

  /// A cancelled or failed purchase is closed off so the store doesn't keep offering it back.
  void _finishQuietly(PurchaseDetails details) {
    if (details.pendingCompletePurchase) {
      unawaited(_store.completePurchase(details));
    }
  }

  Future<void> dispose() async {
    await _subscription.cancel();
    await _unfinished.close();
  }
}
