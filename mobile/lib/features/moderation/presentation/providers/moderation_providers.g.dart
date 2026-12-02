// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'moderation_providers.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning

@ProviderFor(moderationRepository)
final moderationRepositoryProvider = ModerationRepositoryProvider._();

final class ModerationRepositoryProvider
    extends
        $FunctionalProvider<
          ModerationRepository,
          ModerationRepository,
          ModerationRepository
        >
    with $Provider<ModerationRepository> {
  ModerationRepositoryProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'moderationRepositoryProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$moderationRepositoryHash();

  @$internal
  @override
  $ProviderElement<ModerationRepository> $createElement(
    $ProviderPointer pointer,
  ) => $ProviderElement(pointer);

  @override
  ModerationRepository create(Ref ref) {
    return moderationRepository(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(ModerationRepository value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<ModerationRepository>(value),
    );
  }
}

String _$moderationRepositoryHash() =>
    r'f19dafff2e399c1b891412458fe9b1fa8f5e1820';

/// The reasons the report sheet lists; asked once per launch.

@ProviderFor(reportReasons)
final reportReasonsProvider = ReportReasonsProvider._();

/// The reasons the report sheet lists; asked once per launch.

final class ReportReasonsProvider
    extends
        $FunctionalProvider<
          AsyncValue<List<ReportReason>>,
          List<ReportReason>,
          FutureOr<List<ReportReason>>
        >
    with
        $FutureModifier<List<ReportReason>>,
        $FutureProvider<List<ReportReason>> {
  /// The reasons the report sheet lists; asked once per launch.
  ReportReasonsProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'reportReasonsProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$reportReasonsHash();

  @$internal
  @override
  $FutureProviderElement<List<ReportReason>> $createElement(
    $ProviderPointer pointer,
  ) => $FutureProviderElement(pointer);

  @override
  FutureOr<List<ReportReason>> create(Ref ref) {
    return reportReasons(ref);
  }
}

String _$reportReasonsHash() => r'7f9d5409ca146fa6b2f3302bb8a01c6e194296c5';

/// The people the signed-in user blocked. Lists filter their posts and items out with
/// [blockedUserIds], and Profile shows them under Blocked users. Not kept between screens, so the
/// next account to sign in on this phone never sees the last one's list.

@ProviderFor(BlockedUsers)
final blockedUsersProvider = BlockedUsersProvider._();

/// The people the signed-in user blocked. Lists filter their posts and items out with
/// [blockedUserIds], and Profile shows them under Blocked users. Not kept between screens, so the
/// next account to sign in on this phone never sees the last one's list.
final class BlockedUsersProvider
    extends $AsyncNotifierProvider<BlockedUsers, List<BlockedUser>> {
  /// The people the signed-in user blocked. Lists filter their posts and items out with
  /// [blockedUserIds], and Profile shows them under Blocked users. Not kept between screens, so the
  /// next account to sign in on this phone never sees the last one's list.
  BlockedUsersProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'blockedUsersProvider',
        isAutoDispose: true,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$blockedUsersHash();

  @$internal
  @override
  BlockedUsers create() => BlockedUsers();
}

String _$blockedUsersHash() => r'e7e576d253294be48fbc288c47adeedd36199212';

/// The people the signed-in user blocked. Lists filter their posts and items out with
/// [blockedUserIds], and Profile shows them under Blocked users. Not kept between screens, so the
/// next account to sign in on this phone never sees the last one's list.

abstract class _$BlockedUsers extends $AsyncNotifier<List<BlockedUser>> {
  FutureOr<List<BlockedUser>> build();
  @$mustCallSuper
  @override
  WhenComplete runBuild() {
    final ref =
        this.ref as $Ref<AsyncValue<List<BlockedUser>>, List<BlockedUser>>;
    final element =
        ref.element
            as $ClassProviderElement<
              AnyNotifier<AsyncValue<List<BlockedUser>>, List<BlockedUser>>,
              AsyncValue<List<BlockedUser>>,
              Object?,
              Object?
            >;
    return element.handleCreate(ref, build);
  }
}

/// Just the ids, for hiding a blocked person's posts and items. Empty while loading or on failure:
/// a list never waits on, or breaks over, the block list.

@ProviderFor(blockedUserIds)
final blockedUserIdsProvider = BlockedUserIdsProvider._();

/// Just the ids, for hiding a blocked person's posts and items. Empty while loading or on failure:
/// a list never waits on, or breaks over, the block list.

final class BlockedUserIdsProvider
    extends $FunctionalProvider<Set<String>, Set<String>, Set<String>>
    with $Provider<Set<String>> {
  /// Just the ids, for hiding a blocked person's posts and items. Empty while loading or on failure:
  /// a list never waits on, or breaks over, the block list.
  BlockedUserIdsProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'blockedUserIdsProvider',
        isAutoDispose: true,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$blockedUserIdsHash();

  @$internal
  @override
  $ProviderElement<Set<String>> $createElement($ProviderPointer pointer) =>
      $ProviderElement(pointer);

  @override
  Set<String> create(Ref ref) {
    return blockedUserIds(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(Set<String> value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<Set<String>>(value),
    );
  }
}

String _$blockedUserIdsHash() => r'a2a6e8b588de042492888e20a40353ab286e2f98';
