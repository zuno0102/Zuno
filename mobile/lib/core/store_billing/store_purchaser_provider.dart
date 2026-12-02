import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:zuno/core/store_billing/in_app_store_purchaser.dart';
import 'package:zuno/core/store_billing/store_purchaser.dart';

part 'store_purchaser_provider.g.dart';

/// The store this build buys plans and fees through: Google Play on Android, the App Store on iOS,
/// none on the website (which uses Razorpay).
@Riverpod(keepAlive: true)
StorePurchaser storePurchaser(Ref ref) {
  if (ref.watch(storeChannelProvider) == null) {
    return const NoStorePurchaser();
  }

  final purchaser = InAppStorePurchaser();
  ref.onDispose(purchaser.dispose);
  return purchaser;
}

/// The store this build sells plans and fees through; null means the website (Razorpay). A provider
/// so tests can show either side.
@Riverpod(keepAlive: true)
StoreChannel? storeChannel(Ref ref) => storeChannelForPlatform();
