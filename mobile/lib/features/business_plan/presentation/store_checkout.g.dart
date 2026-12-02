// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'store_checkout.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning
/// Buys plans and hiring fees in the Android and iPhone apps, and applies purchases left unfinished.

@ProviderFor(StoreCheckout)
final storeCheckoutProvider = StoreCheckoutProvider._();

/// Buys plans and hiring fees in the Android and iPhone apps, and applies purchases left unfinished.
final class StoreCheckoutProvider
    extends $NotifierProvider<StoreCheckout, void> {
  /// Buys plans and hiring fees in the Android and iPhone apps, and applies purchases left unfinished.
  StoreCheckoutProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'storeCheckoutProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$storeCheckoutHash();

  @$internal
  @override
  StoreCheckout create() => StoreCheckout();

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(void value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<void>(value),
    );
  }
}

String _$storeCheckoutHash() => r'f86a182bba7367e9ed07c40f7ba283a238a869f8';

/// Buys plans and hiring fees in the Android and iPhone apps, and applies purchases left unfinished.

abstract class _$StoreCheckout extends $Notifier<void> {
  void build();
  @$mustCallSuper
  @override
  WhenComplete runBuild() {
    final ref = this.ref as $Ref<void, void>;
    final element =
        ref.element
            as $ClassProviderElement<
              AnyNotifier<void, void>,
              void,
              Object?,
              Object?
            >;
    return element.handleCreate(ref, build);
  }
}
