// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'store_purchaser_provider.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning
/// The store this build buys plans and fees through: Google Play on Android, the App Store on iOS,
/// none on the website (which uses Razorpay).

@ProviderFor(storePurchaser)
final storePurchaserProvider = StorePurchaserProvider._();

/// The store this build buys plans and fees through: Google Play on Android, the App Store on iOS,
/// none on the website (which uses Razorpay).

final class StorePurchaserProvider
    extends $FunctionalProvider<StorePurchaser, StorePurchaser, StorePurchaser>
    with $Provider<StorePurchaser> {
  /// The store this build buys plans and fees through: Google Play on Android, the App Store on iOS,
  /// none on the website (which uses Razorpay).
  StorePurchaserProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'storePurchaserProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$storePurchaserHash();

  @$internal
  @override
  $ProviderElement<StorePurchaser> $createElement($ProviderPointer pointer) =>
      $ProviderElement(pointer);

  @override
  StorePurchaser create(Ref ref) {
    return storePurchaser(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(StorePurchaser value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<StorePurchaser>(value),
    );
  }
}

String _$storePurchaserHash() => r'184e1e763c13c5bfe83d467321b77ae988737f8f';

/// The store this build sells plans and fees through; null means the website (Razorpay). A provider
/// so tests can show either side.

@ProviderFor(storeChannel)
final storeChannelProvider = StoreChannelProvider._();

/// The store this build sells plans and fees through; null means the website (Razorpay). A provider
/// so tests can show either side.

final class StoreChannelProvider
    extends $FunctionalProvider<StoreChannel?, StoreChannel?, StoreChannel?>
    with $Provider<StoreChannel?> {
  /// The store this build sells plans and fees through; null means the website (Razorpay). A provider
  /// so tests can show either side.
  StoreChannelProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'storeChannelProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$storeChannelHash();

  @$internal
  @override
  $ProviderElement<StoreChannel?> $createElement($ProviderPointer pointer) =>
      $ProviderElement(pointer);

  @override
  StoreChannel? create(Ref ref) {
    return storeChannel(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(StoreChannel? value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<StoreChannel?>(value),
    );
  }
}

String _$storeChannelHash() => r'07d76fa0096b8ffc9562df40fc29e74b318965f5';
