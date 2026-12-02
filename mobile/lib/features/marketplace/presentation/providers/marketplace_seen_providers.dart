import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:riverpod_annotation/riverpod_annotation.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';

part 'marketplace_seen_providers.g.dart';

/// The customer's Marketplace order lists that carry a "new since you looked" count.
enum MarketplaceSeenList { products, b2bRequests }

/// How far the customer has looked down each list: the newest activity time they have had on
/// screen, per signed-in account, kept on this device.
///
/// The tab counts were every order the customer ever had, so "Products 2" stayed for good. Now a
/// tab counts only what was placed or moved after this mark; opening the tab moves the mark up.
/// No mark yet (first time on this phone) counts everything, as before.
@Riverpod(keepAlive: true)
class MarketplaceSeen extends _$MarketplaceSeen {
  static String _key(MarketplaceSeenList list, String userId) =>
      'marketplace_seen.${list.name}.$userId';

  String? get _userId => switch (ref.read(authProvider).value) {
    AuthAuthenticated(:final user) => user.id,
    _ => null,
  };

  @override
  Future<Map<MarketplaceSeenList, DateTime>> build() async {
    // Read again for whoever signs in next.
    final userId = ref.watch(
      authProvider.select(
        (auth) => switch (auth.value) {
          AuthAuthenticated(:final user) => user.id,
          _ => null,
        },
      ),
    );
    if (userId == null) return const {};
    try {
      final store = await SharedPreferences.getInstance();
      return {
        for (final list in MarketplaceSeenList.values)
          list: ?DateTime.tryParse(store.getString(_key(list, userId)) ?? ''),
      };
    } on Exception {
      // Unreadable storage: everything counts as new, as it did before this mark existed.
      return const {};
    }
  }

  /// Moves [list]'s mark up to [upTo]; never back, so an older page loading late changes nothing.
  Future<void> markSeen(MarketplaceSeenList list, DateTime upTo) async {
    final current = state.value;
    final userId = _userId;
    if (current == null || userId == null) return;
    final mark = current[list];
    if (mark != null && !upTo.isAfter(mark)) return;

    state = AsyncData({...current, list: upTo});
    try {
      final store = await SharedPreferences.getInstance();
      await store.setString(_key(list, userId), upTo.toIso8601String());
    } on Exception {
      // Kept for this session; the next start shows these as new once more.
    }
  }
}
