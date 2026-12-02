import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';
import 'package:zuno/features/moderation/data/moderation_repository_impl.dart';
import 'package:zuno/features/moderation/domain/moderation.dart';

part 'moderation_providers.g.dart';

@Riverpod(keepAlive: true)
ModerationRepository moderationRepository(Ref ref) =>
    ModerationRepositoryImpl(ref.watch(dioClientProvider));

/// The reasons the report sheet lists; asked once per launch.
@Riverpod(keepAlive: true)
Future<List<ReportReason>> reportReasons(Ref ref) =>
    ref.watch(moderationRepositoryProvider).reasons();

/// The people the signed-in user blocked. Lists filter their posts and items out with
/// [blockedUserIds], and Profile shows them under Blocked users. Not kept between screens, so the
/// next account to sign in on this phone never sees the last one's list.
@riverpod
class BlockedUsers extends _$BlockedUsers {
  @override
  Future<List<BlockedUser>> build() =>
      ref.watch(moderationRepositoryProvider).blocks();

  Future<void> block(String userId) async {
    await ref.read(moderationRepositoryProvider).block(userId);
    // Read again by whoever shows it next; not awaited, since nobody may be watching right now.
    ref.invalidateSelf();
  }

  Future<void> unblock(String userId) async {
    await ref.read(moderationRepositoryProvider).unblock(userId);
    final current = state.value ?? const [];
    state = AsyncData([
      for (final b in current)
        if (b.userId != userId) b,
    ]);
  }
}

/// Just the ids, for hiding a blocked person's posts and items. Empty while loading or on failure:
/// a list never waits on, or breaks over, the block list.
@riverpod
Set<String> blockedUserIds(Ref ref) => {
  for (final b
      in ref.watch(blockedUsersProvider).value ?? const <BlockedUser>[])
    b.userId,
};
