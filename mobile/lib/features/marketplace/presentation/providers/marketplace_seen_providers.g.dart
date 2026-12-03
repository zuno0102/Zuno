// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'marketplace_seen_providers.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning
/// How far the customer has looked down each list: the newest activity time they have had on
/// screen, per signed-in account, kept on this device.
///
/// The tab counts were every order the customer ever had, so "Products 2" stayed for good. Now a
/// tab counts only what was placed or moved after this mark; opening the tab moves the mark up.
/// No mark yet (first time on this phone) counts everything, as before.

@ProviderFor(MarketplaceSeen)
final marketplaceSeenProvider = MarketplaceSeenProvider._();

/// How far the customer has looked down each list: the newest activity time they have had on
/// screen, per signed-in account, kept on this device.
///
/// The tab counts were every order the customer ever had, so "Products 2" stayed for good. Now a
/// tab counts only what was placed or moved after this mark; opening the tab moves the mark up.
/// No mark yet (first time on this phone) counts everything, as before.
final class MarketplaceSeenProvider
    extends
        $AsyncNotifierProvider<
          MarketplaceSeen,
          Map<MarketplaceSeenList, DateTime>
        > {
  /// How far the customer has looked down each list: the newest activity time they have had on
  /// screen, per signed-in account, kept on this device.
  ///
  /// The tab counts were every order the customer ever had, so "Products 2" stayed for good. Now a
  /// tab counts only what was placed or moved after this mark; opening the tab moves the mark up.
  /// No mark yet (first time on this phone) counts everything, as before.
  MarketplaceSeenProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'marketplaceSeenProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$marketplaceSeenHash();

  @$internal
  @override
  MarketplaceSeen create() => MarketplaceSeen();
}

String _$marketplaceSeenHash() => r'ee47ccf1b566baaafe3a2945ea35cfca7cfda8ac';

/// How far the customer has looked down each list: the newest activity time they have had on
/// screen, per signed-in account, kept on this device.
///
/// The tab counts were every order the customer ever had, so "Products 2" stayed for good. Now a
/// tab counts only what was placed or moved after this mark; opening the tab moves the mark up.
/// No mark yet (first time on this phone) counts everything, as before.

abstract class _$MarketplaceSeen
    extends $AsyncNotifier<Map<MarketplaceSeenList, DateTime>> {
  FutureOr<Map<MarketplaceSeenList, DateTime>> build();
  @$mustCallSuper
  @override
  WhenComplete runBuild() {
    final ref =
        this.ref
            as $Ref<
              AsyncValue<Map<MarketplaceSeenList, DateTime>>,
              Map<MarketplaceSeenList, DateTime>
            >;
    final element =
        ref.element
            as $ClassProviderElement<
              AnyNotifier<
                AsyncValue<Map<MarketplaceSeenList, DateTime>>,
                Map<MarketplaceSeenList, DateTime>
              >,
              AsyncValue<Map<MarketplaceSeenList, DateTime>>,
              Object?,
              Object?
            >;
    return element.handleCreate(ref, build);
  }
}
