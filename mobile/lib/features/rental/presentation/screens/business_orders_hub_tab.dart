import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/business_owner/presentation/screens/business_orders_tab.dart';
import 'package:zuno/features/marketplace/presentation/screens/business_marketplace_orders_tab.dart';
import 'package:zuno/features/rental/domain/entities/rental_stock.dart';
import 'package:zuno/features/rental/presentation/providers/rental_order_providers.dart';
import 'package:zuno/features/rental/presentation/screens/business_rent_orders_tab.dart';

/// The business's Orders, split by business line: **Service** — the orders screen exactly as it
/// was — **Rent**, the same three parts for rent orders, and **Marketplace**, the posts by status.
class BusinessOrdersHubTab extends ConsumerWidget {
  const BusinessOrdersHubTab({this.initialSection = serviceSection, super.key});

  static const serviceSection = 0;
  static const rentSection = 1;
  static const marketplaceSection = 2;

  /// Which of Service, Rent and Marketplace opens first; a notification can lead straight to one.
  final int initialSection;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    // Only the rent orders waiting on the business: new bookings to send out, rents to bring back,
    // unpaid bookings, money to give back. Messages are counted on Rent's own Messages tab.
    final rentToAct = rentalOrdersToAct(
      ref.watch(rentalOrderCountsProvider).value ?? const [],
    );

    return DefaultTabController(
      length: 3,
      initialIndex: initialSection,
      child: Column(
        children: [
          // The same bar as Services › Service | Rent, so both splits look alike.
          Material(
            color: Theme.of(context).colorScheme.surface,
            child: TabBar(
              tabs: [
                const Tab(text: 'Service'),
                Tab(
                  child: Badge(
                    key: const ValueKey('rent-orders-badge'),
                    isLabelVisible: rentToAct > 0,
                    label: Text('$rentToAct'),
                    offset: const Offset(14, -4),
                    child: const Text('Rent'),
                  ),
                ),
                const Tab(text: 'Marketplace'),
              ],
            ),
          ),
          const Expanded(
            child: TabBarView(
              children: [
                BusinessOrdersTab(),
                BusinessRentOrdersTab(),
                BusinessMarketplaceOrdersTab(),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
