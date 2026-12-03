import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/payments/razorpay_checkout.dart';
import 'package:zuno/core/store_billing/store_purchaser.dart';
import 'package:zuno/core/store_billing/store_purchaser_provider.dart';
import 'package:zuno/core/utils/formatting.dart';
import 'package:zuno/features/business_plan/domain/business_plan.dart';
import 'package:zuno/features/business_plan/presentation/business_plan_providers.dart';
import 'package:zuno/features/business_plan/presentation/store_checkout.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/confirm_dialog.dart';
import 'package:zuno/shared/widgets/error_banner.dart';
import 'package:zuno/shared/widgets/section_header.dart';

/// The business's plan and the plans it can buy, monthly or yearly.
///
/// Where it is bought depends on where it is opened: in the Android and iPhone apps through Google
/// Play or the App Store, at the store's price (both stores require it for digital items); on the
/// website through Razorpay at the Super Admin's price. The apps never mention the website's price
/// or link to it, as both stores forbid.
class BusinessPlansScreen extends ConsumerStatefulWidget {
  const BusinessPlansScreen({this.pickedPlanCode, super.key});

  /// A plan to show picked, from a link (/plans?plan=all3-monthly).
  final String? pickedPlanCode;

  @override
  ConsumerState<BusinessPlansScreen> createState() =>
      _BusinessPlansScreenState();
}

class _BusinessPlansScreenState extends ConsumerState<BusinessPlansScreen> {
  late bool _annual = widget.pickedPlanCode?.endsWith('annual') ?? false;
  String? _buying;

  /// Where this build sells: a store in the apps, null on the website (Razorpay).
  late final StoreChannel? _channel = ref.read(storeChannelProvider);

  Future<Map<String, StoreProduct>>? _storeProducts;
  Set<String>? _storeProductIds;

  @override
  Widget build(BuildContext context) {
    final plan = ref.watch(businessPlanProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Plans')),
      body: plan.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (error, _) => Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            children: [
              ErrorBanner(message: error.toString()),
              TextButton.icon(
                onPressed: () => ref.invalidate(businessPlanProvider),
                icon: const Icon(Icons.refresh),
                label: const Text('Try again'),
              ),
            ],
          ),
        ),
        data: (plan) => FutureBuilder<Map<String, StoreProduct>>(
          future: _productsFor(plan),
          builder: (context, products) => RefreshIndicator(
            onRefresh: () => ref.refresh(businessPlanProvider.future),
            child: ListView(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
              children: [
                _CurrentPlanCard(plan: plan),
                const SizedBox(height: 16),
                SegmentedButton<bool>(
                  key: const ValueKey('plan-period'),
                  segments: const [
                    ButtonSegment(value: false, label: Text('Monthly')),
                    ButtonSegment(
                      value: true,
                      label: Text('Annual · save more'),
                    ),
                  ],
                  selected: {_annual},
                  onSelectionChanged: (s) => setState(() => _annual = s.first),
                ),
                const SectionHeader(title: 'Plans'),
                for (final offer in plan.offers.where(
                  (o) => o.isAnnual == _annual,
                ))
                  Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: _OfferCard(
                      offer: offer,
                      price: _priceOf(plan, offer, products),
                      // "₹749 in the apps" is a comparison for the website only; the APK is
                      // itself an app and pays the website's price through Razorpay.
                      appPriceNote: _channel == null && kIsWeb
                          ? offer.displayAppPrice
                          : null,
                      saving: _channel == null && offer.isAnnual
                          ? plan.annualSaving(offer)
                          : null,
                      best: offer.areas.length == ListingArea.values.length,
                      picked: offer.code == widget.pickedPlanCode,
                      busy: _buying == offer.id,
                      onBuy:
                          _buying == null &&
                              _priceOf(plan, offer, products) != null
                          ? () => _buy(plan, offer)
                          : null,
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  /// The store's prices for the offers it sells, loaded once per set of products.
  Future<Map<String, StoreProduct>>? _productsFor(BusinessPlan plan) {
    final channel = _channel;
    if (channel == null || !plan.sellsIn(channel)) return null;
    final ids = {for (final offer in plan.offers) ?offer.productFor(channel)};
    if (!setEquals(ids, _storeProductIds)) {
      _storeProductIds = ids;
      _storeProducts = ref.read(storePurchaserProvider).loadProducts(ids);
    }
    return _storeProducts;
  }

  /// What the card shows as the price, or null when it can't be bought here.
  String? _priceOf(
    BusinessPlan plan,
    PlanOffer offer,
    AsyncSnapshot<Map<String, StoreProduct>> products,
  ) {
    final channel = _channel;
    if (channel == null) return rupees(offer.price);
    if (!plan.sellsIn(channel)) return null;
    final productId = offer.productFor(channel);
    return productId == null ? null : products.data?[productId]?.price;
  }

  Future<void> _buy(BusinessPlan plan, PlanOffer offer) async {
    final channel = _channel;
    final messenger = AppMessenger.of(context);
    final price = _channel == null
        ? rupees(offer.price)
        : (await _storeProducts)?[offer.productFor(channel!)]?.price;
    if (!mounted || price == null) return;

    final agreed = await showConfirmDialog(
      context,
      title: 'Buy ${offer.name} · ${offer.period}?',
      message:
          'Unlimited ${_areasText(offer.areas)} listings for ${offer.durationDays} days'
          '${channel == null ? '' : ', paid through ${channel == StoreChannel.googlePlay ? 'Google Play' : 'the App Store'}'}. '
          'A plan is not refunded once paid.',
      confirmLabel: 'Pay $price',
      cancelLabel: 'Not now',
    );
    if (!agreed || !mounted) return;
    setState(() => _buying = offer.id);
    try {
      final updated = channel == null
          ? await _payOnWebsite(offer)
          : await ref
                .read(storeCheckoutProvider.notifier)
                .buyPlan(offer, channel);
      ref.invalidate(businessPlanProvider);
      messenger.showSuccess(
        '${updated.planName} is active till ${formatDate(updated.endsAt!)}.',
      );
    } on RazorpayCancelled catch (e) {
      messenger.showInfo(e.reason ?? StorePurchaseMessages.cancelled);
    } on StorePurchaseCancelled {
      messenger.showInfo(StorePurchaseMessages.cancelled);
    } on StorePurchaseNotApplied catch (e) {
      messenger.showInfo(e.toString());
    } catch (e) {
      messenger.showFailure(e.toString());
    } finally {
      if (mounted) setState(() => _buying = null);
    }
  }

  /// The website: Razorpay's window, then the server's signature check.
  Future<BusinessPlan> _payOnWebsite(PlanOffer offer) async {
    final repository = ref.read(businessPlanRepositoryProvider);
    final payment = await repository.startPurchase(offer.id);
    String? paymentId;
    String? signature;
    if (!payment.nothingToCollect) {
      final keyId = payment.razorpayKeyId;
      final orderId = payment.providerOrderId;
      if (keyId == null || orderId == null) {
        throw Exception('The payment could not be opened. Please try again.');
      }
      final result = await RazorpayCheckout.open(
        keyId: keyId,
        orderId: orderId,
        amount: payment.amount,
        description: 'Zuno plan: ${payment.planName}',
        businessName: 'Zuno',
      );
      paymentId = result.paymentId;
      signature = result.signature;
    }
    return repository.confirmPurchase(
      payment.subscriptionId,
      paymentId: paymentId,
      signature: signature,
    );
  }
}

String _areasText(Set<ListingArea> areas) => ListingArea.values
    .where(areas.contains)
    .map((a) => a.label.toLowerCase())
    .join(', ');

class _CurrentPlanCard extends StatelessWidget {
  const _CurrentPlanCard({required this.plan});

  final BusinessPlan plan;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Card(
      key: const ValueKey('current-plan'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Current plan', style: theme.textTheme.labelMedium),
            const SizedBox(height: 2),
            Text(
              plan.isBasic
                  ? '${plan.planName} (free)'
                  : '${plan.planName} · till ${formatDate(plan.endsAt!)}',
              style: theme.textTheme.titleLarge?.copyWith(
                fontWeight: FontWeight.w800,
              ),
            ),
            const SizedBox(height: 4),
            Text(
              plan.isBasic
                  ? '${plan.totalLive ?? '–'} of ${plan.basicLimit} live listing${plan.basicLimit == 1 ? '' : 's'} used, in any area.'
                  : 'Unlimited ${_areasText(plan.includes)} listings.',
              style: theme.textTheme.bodyMedium,
            ),
            if (plan.pausedCount > 0) ...[
              const SizedBox(height: 8),
              Text(
                '${plan.pausedCount} listing${plan.pausedCount == 1 ? ' is' : 's are'} paused because a plan ended. '
                'Renew to bring ${plan.pausedCount == 1 ? 'it' : 'them'} back.',
                style: theme.textTheme.bodyMedium?.copyWith(
                  fontWeight: FontWeight.w600,
                ),
              ),
            ],
            const SizedBox(height: 10),
            Wrap(
              spacing: 8,
              runSpacing: 6,
              children: [
                for (final usage in plan.areas)
                  Chip(
                    avatar: Icon(
                      usage.canAdd
                          ? Icons.lock_open_rounded
                          : Icons.lock_rounded,
                      size: 16,
                    ),
                    label: Text(
                      '${usage.area.label} · ${usage.liveCount ?? '–'} live',
                    ),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _OfferCard extends StatelessWidget {
  const _OfferCard({
    required this.offer,
    required this.price,
    required this.best,
    required this.picked,
    required this.busy,
    required this.onBuy,
    this.saving,
    this.appPriceNote,
  });

  final PlanOffer offer;

  /// The price to show, or null when it can't be bought here.
  final String? price;
  final bool best;

  /// Opened from a link naming this plan: drawn out so it is found at once.
  final bool picked;
  final bool busy;
  final double? saving;

  /// The website only: the in-app price, so a business can compare.
  final String? appPriceNote;
  final VoidCallback? onBuy;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final scheme = theme.colorScheme;
    return Card(
      key: ValueKey('plan-offer-${offer.code}'),
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: picked
            ? BorderSide(color: scheme.tertiary, width: 3)
            : best
            ? BorderSide(color: scheme.primary, width: 2)
            : BorderSide.none,
      ),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: [
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    best ? '${offer.name} · best value' : offer.name,
                    style: theme.textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                  const SizedBox(height: 6),
                  Wrap(
                    spacing: 6,
                    runSpacing: 4,
                    children: [
                      for (final area in ListingArea.values.where(
                        offer.includes,
                      ))
                        Chip(
                          label: Text(area.label),
                          visualDensity: VisualDensity.compact,
                        ),
                    ],
                  ),
                  if (saving != null)
                    Text(
                      'Save ${rupees(saving!)} a year',
                      style: theme.textTheme.labelMedium?.copyWith(
                        color: scheme.tertiary,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  if (appPriceNote != null)
                    Text(
                      '$appPriceNote in the Android and iPhone apps',
                      key: ValueKey('plan-app-price-${offer.code}'),
                      style: theme.textTheme.bodySmall,
                    ),
                ],
              ),
            ),
            const SizedBox(width: 10),
            Column(
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                if (price case final shown?) ...[
                  Text(
                    shown,
                    key: ValueKey('plan-price-${offer.code}'),
                    style: theme.textTheme.titleLarge?.copyWith(
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                  Text(
                    offer.isAnnual ? 'per year' : 'per month',
                    style: theme.textTheme.bodySmall,
                  ),
                  const SizedBox(height: 6),
                  FilledButton(
                    key: ValueKey('plan-buy-${offer.code}'),
                    onPressed: onBuy,
                    child: busy
                        ? const SizedBox.square(
                            dimension: 16,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : const Text('Buy'),
                  ),
                ] else
                  SizedBox(
                    width: 110,
                    child: Text(
                      StorePurchaseMessages.notAvailable,
                      key: ValueKey('plan-not-available-${offer.code}'),
                      textAlign: TextAlign.end,
                      style: theme.textTheme.bodySmall,
                    ),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
