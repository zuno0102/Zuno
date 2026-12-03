import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/business_plan/domain/business_plan.dart';
import 'package:zuno/features/business_plan/presentation/business_plan_providers.dart';
import 'package:zuno/features/business_plan/presentation/plan_lock.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/core/ui_config/ui_icons.dart';
import 'package:zuno/features/marketplace/data/marketplace_api.dart';
import 'package:zuno/features/marketplace/domain/entities/marketplace_post.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_order_providers.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_providers.dart';
import 'package:zuno/features/marketplace/presentation/screens/marketplace_variants_screen.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_payment_settings_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_post_form_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_quick_post_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_post_lines.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/confirm_dialog.dart';
import 'package:zuno/shared/widgets/empty_state.dart';
import 'package:zuno/shared/widgets/error_banner.dart';
import 'package:zuno/shared/widgets/category_square_row.dart';
import 'package:zuno/shared/widgets/media_list_card.dart';
import 'package:zuno/shared/widgets/status_pill.dart';

/// The status pill for [status], named and coloured from the server's status table.
StatusPill marketplaceStatusPill(MarketplaceOptions? options, String status) {
  final option = options?.status(status);
  return StatusPill(
    label: option?.name ?? status,
    tone: StatusTone.values.asNameMap()[option?.tone] ?? StatusTone.waiting,
    compact: true,
  );
}

/// What the business puts up on the Marketplace: its plan's room at the top, a square per main
/// category that starts a new post in it, then every post. Orders › Marketplace is where they are
/// counted and filtered.
///
/// With [status] set it shows only the posts in that state: what a Marketplace tile on the home
/// screen opens. That view lists and changes posts, but adds from the Marketplace tab.
class BusinessMarketplaceTab extends ConsumerStatefulWidget {
  const BusinessMarketplaceTab({
    this.status,
    this.kind,
    this.wholesale = false,
    this.products = false,
    this.inactive = false,
    super.key,
  });

  final String? status;

  /// One kind of post: the Food and Ads tiles.
  final String? kind;

  /// The B2B posts only: the B2B Live tile.
  final bool wholesale;

  /// The products only (not B2B, food or ads): the Products Live tile.
  final bool products;

  /// The Inactive tile's view: paused posts, live products with a colour / size switched off, and
  /// food offers whose time is over.
  final bool inactive;

  /// A home tile's list: it shows and changes posts, but adds from the Marketplace tab.
  bool get isFiltered =>
      status != null || kind != null || wholesale || products || inactive;

  /// The posts this list shows.
  BusinessMarketplacePostsProvider get posts =>
      businessMarketplacePostsProvider(
        status: status,
        kind: kind,
        wholesale: wholesale,
        products: products,
        inactive: inactive,
      );

  @override
  ConsumerState<BusinessMarketplaceTab> createState() =>
      _BusinessMarketplaceTabState();
}

class _BusinessMarketplaceTabState
    extends ConsumerState<BusinessMarketplaceTab> {
  @override
  Widget build(BuildContext context) {
    final postsAsync = ref.watch(widget.posts);
    final summary = ref.watch(marketplaceSummaryProvider).value;
    final options = ref.watch(marketplaceOptionsProvider).value;

    final planFull =
        ref
            .watch(businessPlanProvider)
            .value
            ?.usage(ListingArea.marketplace)
            ?.canAdd ==
        false;

    return Scaffold(
      floatingActionButton: widget.isFiltered
          ? null
          // Side by side where they fit; on a narrow phone Add post sits above Quick post rather
          // than running off the screen.
          : Wrap(
              alignment: WrapAlignment.end,
              spacing: 12,
              runSpacing: 12,
              children: [
                FloatingActionButton.extended(
                  key: const ValueKey('marketplace-add-post'),
                  heroTag: 'marketplace-add-post',
                  onPressed: _addPost,
                  icon: Icon(planFull ? Icons.lock_outline : Icons.add),
                  label: const Text('Add post'),
                ),
                // A product on one short form; the full form stays beside it.
                FloatingActionButton.extended(
                  key: const ValueKey('marketplace-quick-post'),
                  heroTag: 'marketplace-quick-post',
                  onPressed: _quickPost,
                  icon: Icon(planFull ? Icons.lock_outline : Icons.bolt),
                  label: const Text('Quick post'),
                ),
              ],
            ),
      body: postsAsync.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (error, _) => Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                ErrorBanner(message: error.toString()),
                const SizedBox(height: 12),
                TextButton.icon(
                  onPressed: () => ref.invalidate(widget.posts),
                  icon: const Icon(Icons.refresh),
                  label: const Text('Try again'),
                ),
              ],
            ),
          ),
        ),
        data: (posts) => _list(posts, summary, options),
      ),
    );
  }

  Widget _list(
    List<MarketplacePost> posts,
    MarketplaceSummary? summary,
    MarketplaceOptions? options,
  ) {
    final categories =
        ref.watch(marketplaceCategoriesProvider).value ??
        const <MarketplaceCategory>[];
    // "products, b2b wholesale, nearby food or advertisements" — from the category table.
    final names = [for (final c in categories) c.name.toLowerCase()];
    final what = names.length < 2
        ? names.join()
        : '${names.take(names.length - 1).join(', ')} or ${names.last}';

    return RefreshIndicator(
      onRefresh: () async {
        reloadMarketplace(ref);
        await ref.read(widget.posts.future);
      },
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        // Room under the last post for the add buttons, two rows of them on a narrow phone.
        padding: const EdgeInsets.only(bottom: 160),
        children: [
          // How customers may pay for the business's products: opens the payment choices.
          if (!widget.isFiltered)
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
              child: Card(
                margin: EdgeInsets.zero,
                child: ListTile(
                  key: const ValueKey('marketplace-payment-settings'),
                  leading: const Icon(Icons.payments_outlined),
                  title: const Text('How customers pay'),
                  subtitle: Text(
                    marketplacePaymentSummary(
                      ref.watch(marketplacePaymentSettingsProvider).value,
                    ),
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => showMarketplacePaymentSettingsSheet(context),
                ),
              ),
            ),
          // A square per main category starts a post already in it; the business then picks the
          // sub-category. Only where posts are added — not on a home tile's list.
          if (!widget.isFiltered && categories.isNotEmpty)
            CategorySquareRow<String>(
              squares: [
                for (final c in categories)
                  CategorySquare(
                    value: c.id,
                    label: c.shortName,
                    icon: UiIcons.byName(c.iconName),
                    count: null,
                  ),
              ],
              selected: null,
              onChanged: (id) => _addPost(categoryId: id),
            ),
          if (posts.isEmpty)
            EmptyState(
              icon: Icons.storefront_outlined,
              title: 'Nothing posted yet',
              message: widget.isFiltered
                  ? 'No posts here right now.'
                  : 'Tap a category above or "Add post" to list $what.',
            )
          else
            for (final post in posts)
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
                child: MarketplacePostCard(post: post),
              ),
        ],
      ),
    );
  }

  /// Opens the form, in [categoryId] when a square was tapped — unless the business's plan has no
  /// room for another live listing, when the lock says why and offers the plans.
  void _addPost({String? categoryId}) => openIfPlanAllows(
    context,
    ref,
    ListingArea.marketplace,
    () => showMarketplacePostFormSheet(context, categoryId: categoryId),
  );

  /// Opens Quick post behind the same plan check as Add post. Once the product is up, says so and
  /// offers the full form on it for colours, sizes, MRP and the rest — and names any photo that
  /// did not upload.
  void _quickPost() => openIfPlanAllows(
    context,
    ref,
    ListingArea.marketplace,
    () async {
      final messenger = ScaffoldMessenger.of(context);
      final result = await showMarketplaceQuickPostSheet(context);
      if (result == null || !mounted) return;
      final post = result.post;
      final failed = result.failedPhotos;
      messenger.showSnackBar(
        SnackBar(
          key: const ValueKey('marketplace-quick-posted'),
          content: Text(
            failed.isEmpty
                ? 'Posted "${post.title}".'
                : 'Posted "${post.title}", but photo ${failed.join(', ')} did not '
                      'upload. Add it again in Add details.',
          ),
          action: SnackBarAction(
            label: 'Add details',
            onPressed: () {
              if (mounted) {
                showMarketplacePostFormSheet(context, existing: post);
              }
            },
          ),
        ),
      );
    },
  );
}

/// The status moves a post's menu offers. No post is closed from the menu: it is switched off
/// (Edit › Active) or removed. A product or B2B post is not paused there either — one that runs out
/// of stock hides itself; a food offer or advert can be. A paused one can still be put back up, and
/// a used one marked sold.
List<MarketplacePostAction> marketplaceMenuActions(MarketplacePost post) => [
  for (final action in post.actions)
    if (action.toStatus != MarketplacePostStatus.closed &&
        (action.toStatus != MarketplacePostStatus.paused ||
            (post.condition == null && !post.isWholesale)))
      action,
];

/// The colours and sizes added under a product's main one (the first) that are still on sale —
/// while there are any, the product is not removed.
List<MarketplaceVariant> marketplaceActiveChildVariants(MarketplacePost post) =>
    [
      for (final v in post.variants.skip(1))
        if (v.isActive) v,
    ];

/// One post in the business's list: photo, title, the lines its kind needs, and a menu of the
/// moves the server allows from its status.
class MarketplacePostCard extends ConsumerWidget {
  const MarketplacePostCard({required this.post, super.key});

  final MarketplacePost post;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final options = ref.watch(marketplaceOptionsProvider).value;
    final categories =
        ref.watch(marketplaceCategoriesProvider).value ??
        const <MarketplaceCategory>[];
    final cover = post.imageUrlForSlot(0);
    final price = marketplacePriceLine(post);
    final quantity = marketplaceQuantityLine(post, options: options);
    final window = marketplaceWindowLine(post);
    final details = marketplaceDetailsLine(post, categories);

    return MediaListCard(
      key: ValueKey('marketplace-post-${post.id}'),
      thumbnailUrl: cover == null ? null : MarketplaceApi.mediaUrl(cover),
      placeholderIcon: Icons.storefront_outlined,
      title: post.title,
      lines: [
        Text(
          '${post.categoryLine} · ${post.placeLine}',
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        Wrap(
          spacing: 10,
          runSpacing: 4,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            if (price != null)
              Text(price, style: const TextStyle(fontWeight: FontWeight.w600)),
            marketplaceStatusPill(options, post.status),
            // Still listed and counted on the plan, but customers do not see it until restocked.
            if (post.isOutOfStock)
              const StatusPill(
                key: ValueKey('marketplace-out-of-stock'),
                label: 'Out of stock',
                tone: StatusTone.danger,
                compact: true,
              ),
          ],
        ),
        if (quantity != null) Text(quantity),
        if (window != null) Text(window),
        if (details != null)
          Text(details, maxLines: 1, overflow: TextOverflow.ellipsis),
      ],
      menu: [
        if (post.status != MarketplacePostStatus.closed &&
            post.status != MarketplacePostStatus.sold)
          ('edit', 'Edit'),
        // A new product's colours and sizes; its stock is counted on the Stock page. B2B lots
        // (bananas, cabbage) are sold by the unit and have none.
        if (post.keepsStock && post.canUpdateStock)
          ('variants', 'Manage variants'),
        for (final action in marketplaceMenuActions(post))
          ('status:${action.toStatus}', action.name),
        ('delete', 'Remove'),
      ],
      onMenuSelected: (value) => _onMenu(context, ref, value),
    );
  }

  Future<void> _onMenu(BuildContext context, WidgetRef ref, String value) {
    if (value == 'edit') {
      return showMarketplacePostFormSheet(context, existing: post);
    }
    if (value == 'delete') return _remove(context, ref);
    if (value == 'variants') {
      return pushScreen(context, MarketplaceVariantsScreen(post: post));
    }
    final action = post.actions.firstWhere(
      (a) => 'status:${a.toStatus}' == value,
    );
    return _move(context, ref, action);
  }

  Future<void> _move(
    BuildContext context,
    WidgetRef ref,
    MarketplacePostAction action,
  ) async {
    if (action.needsConfirm) {
      final confirmed = await showConfirmDialog(
        context,
        title: '${action.name}?',
        message:
            '"${post.title}" will no longer be shown, and cannot be put up again.',
        confirmLabel: action.name,
        destructive: true,
      );
      if (!confirmed || !context.mounted) return;
    }

    // Before the await, as the app's messages need: the screen's colours and its messenger.
    final messenger = AppMessenger.of(context);
    try {
      await ref
          .read(marketplaceRepositoryProvider)
          .changeStatus(post.id, action.toStatus);
      reloadMarketplace(ref);
      messenger.showSuccess(
        '${post.title}: ${action.name.toLowerCase()} done.',
      );
    } catch (e) {
      messenger.showFailure(e.toString());
    }
  }

  Future<void> _remove(BuildContext context, WidgetRef ref) async {
    // The main colour / size goes last: the others on sale are removed or switched off first.
    final children = marketplaceActiveChildVariants(post);
    if (children.isNotEmpty) {
      AppMessenger.of(context).showInfo(
        'Remove or switch off its other colours and sizes first: '
        '${children.map((v) => v.name).join(', ')}.',
      );
      return;
    }

    final confirmed = await showConfirmDialog(
      context,
      title: 'Remove post?',
      message: '"${post.title}" will be taken off your Marketplace list.',
      confirmLabel: 'Remove',
      destructive: true,
    );
    if (!confirmed || !context.mounted) return;

    final messenger = AppMessenger.of(context);
    try {
      await ref.read(marketplaceRepositoryProvider).delete(post.id);
      reloadMarketplace(ref);
      messenger.showSuccess('${post.title} removed.');
    } catch (e) {
      messenger.showFailure(e.toString());
    }
  }
}

/// The posts behind a home-screen tile, on a page of their own.
class MarketplacePostListScreen extends StatelessWidget {
  const MarketplacePostListScreen({
    required this.title,
    this.status,
    this.kind,
    this.wholesale = false,
    this.products = false,
    this.inactive = false,
    super.key,
  });

  final String title;

  /// Null for every post.
  final String? status;

  /// One kind of post (food offers, adverts); null for every kind.
  final String? kind;

  /// The B2B posts only.
  final bool wholesale;

  /// The products only.
  final bool products;

  /// The Inactive tile's posts.
  final bool inactive;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(title)),
    body: BusinessMarketplaceTab(
      status: status,
      kind: kind,
      wholesale: wholesale,
      products: products,
      inactive: inactive,
    ),
  );
}
