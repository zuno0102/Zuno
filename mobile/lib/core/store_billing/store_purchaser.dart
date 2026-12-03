/// Buying plans and fees in the Android app (Google Play) and the iPhone app (App Store).
///
/// Both stores require their own billing for digital items bought in their apps; the website keeps
/// Razorpay. Widgets use this rather than the store plugin, so tests stand in a fake.
library;

import 'package:flutter/foundation.dart';
import 'package:zuno/core/store_billing/test_environment.dart';

/// Which store this build sells through, by the name the server uses.
enum StoreChannel {
  googlePlay('GooglePlay'),
  appStore('AppStore');

  const StoreChannel(this.apiName);

  final String apiName;
}

/// A product as the store sells it here: its price in the store's own words (currency included).
class StoreProduct {
  const StoreProduct({required this.id, required this.price});

  final String id;

  /// e.g. "₹749.00", as the store shows it. The store sets it, not Zuno.
  final String price;
}

/// A paid store purchase, ready to send to the server. [token] is Google's purchase token or
/// Apple's signed transaction; [handle] is the plugin's own object, needed to finish it.
class StoreReceipt {
  const StoreReceipt({
    required this.productId,
    required this.token,
    this.handle,
  });

  final String productId;
  final String token;
  final Object? handle;
}

/// The person closed the store's sheet: nothing was charged.
class StorePurchaseCancelled implements Exception {
  const StorePurchaseCancelled();
}

/// The store refused or failed; [message] is in the person's words.
class StorePurchaseFailed implements Exception {
  const StorePurchaseFailed(this.message);

  final String message;

  @override
  String toString() => message;
}

/// The store took the payment but the server couldn't apply it yet (offline, the server waking up).
/// It is applied automatically the next time the app starts; nothing is lost.
class StorePurchaseNotApplied implements Exception {
  const StorePurchaseNotApplied();

  @override
  String toString() => StorePurchaseMessages.notApplied;
}

/// Whether this build sells plans and fees through the app store. Only the Google Play and App
/// Store builds set it (`--dart-define=STORE_BILLING=true`, see tools/build-play-bundle.ps1):
/// the stores require their own billing for digital goods. Every other build (the APK shared by
/// link, and the website) keeps Razorpay inside the business panel, which needs no store at all.
const storeBillingBuild = bool.fromEnvironment('STORE_BILLING');

/// The store this platform sells through, worked out without starting the store plugin; null on the
/// website, desktop and any build that is not a store build, and in tests unless a test asks for a
/// store (there is no plugin there). Null means plans and fees are paid with Razorpay.
StoreChannel? storeChannelForPlatform() {
  if (!storeBillingBuild || kIsWeb || runningUnderFlutterTest()) return null;
  return switch (defaultTargetPlatform) {
    TargetPlatform.android => StoreChannel.googlePlay,
    TargetPlatform.iOS => StoreChannel.appStore,
    _ => null,
  };
}

/// The person's words for store problems.
abstract final class StorePurchaseMessages {
  static const notAvailable = 'Not available in this app yet.';
  static const failed =
      "The purchase didn't go through. You weren't charged; try again.";
  static const pending =
      'Your payment is pending with the store. It will be applied as soon as it completes.';
  static const notApplied =
      "Your payment went through, but we couldn't apply it yet. It's applied automatically when you next open Zuno.";
  static const cancelled = 'Purchase cancelled. Nothing was charged.';
}

abstract interface class StorePurchaser {
  /// The store this build sells through; null on the website or where no store billing exists.
  StoreChannel? get channel;

  /// The store's price for each of [ids] it sells; ids it doesn't know are left out.
  Future<Map<String, StoreProduct>> loadProducts(Set<String> ids);

  /// Opens the store's payment sheet for [productId] and waits for it to be paid. Throws
  /// [StorePurchaseCancelled] or [StorePurchaseFailed].
  Future<StoreReceipt> buy(String productId);

  /// Purchases paid earlier but not yet applied (the app closed mid-way): each is sent to the
  /// server again, so a payment is never lost.
  Stream<StoreReceipt> get unfinished;

  /// Tells the store the purchase was delivered; only after the server confirmed it.
  Future<void> finish(StoreReceipt receipt);
}

/// The website (and any platform without a store): sells nothing through a store.
class NoStorePurchaser implements StorePurchaser {
  const NoStorePurchaser();

  @override
  StoreChannel? get channel => null;

  @override
  Future<Map<String, StoreProduct>> loadProducts(Set<String> ids) async => {};

  @override
  Future<StoreReceipt> buy(String productId) =>
      throw const StorePurchaseFailed(StorePurchaseMessages.notAvailable);

  @override
  Stream<StoreReceipt> get unfinished => const Stream.empty();

  @override
  Future<void> finish(StoreReceipt receipt) async {}
}
