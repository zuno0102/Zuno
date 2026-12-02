import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/features/marketplace/presentation/screens/customer_marketplace_order_screen.dart';
import 'package:zuno/features/marketplace/presentation/screens/marketplace_order_detail_screen.dart';
import 'package:zuno/features/notifications/domain/entities/app_notification.dart';
import 'package:zuno/features/rental/domain/entities/rental_customer.dart';
import 'package:zuno/features/rental/domain/entities/rental_stock.dart';
import 'package:zuno/features/rental/presentation/providers/rental_order_providers.dart';
import 'package:zuno/features/rental/presentation/screens/rental_order_chat_screen.dart';
import 'package:zuno/features/rental/presentation/screens/rental_order_detail_screen.dart';
import 'package:zuno/shared/widgets/async_detail_screen.dart';

/// Opens a Rent or Marketplace notification on top of whatever the person is looking at: the order,
/// or its messages. The same for every shell, so a business and a customer reach the same page from
/// a tap in the bell or in the phone's shade.
///
/// Returns false for anything that is not a Rent or Marketplace order (the shell handles those), and
/// for a B2B request, which lives in a list each shell reaches its own way.
bool openAreaNotification(
  BuildContext context,
  WidgetRef ref,
  AppNotification notification, {
  required bool asBusiness,
}) {
  final id = notification.targetId;
  if (id == null) return false;
  final audience = asBusiness
      ? RentalAudience.business
      : RentalAudience.customer;

  switch (notification.target) {
    case NotificationTarget.rentalOrder:
    case NotificationTarget.rentalOrderChat:
      final chat = notification.target == NotificationTarget.rentalOrderChat;
      pushScreen(
        context,
        AsyncDetailScreen<RentalOrder>(
          title: chat ? 'Messages' : 'Rent order',
          fetch: () =>
              ref.read(rentalOrdersGatewayProvider(audience)).order(id),
          builder: (_, order) => chat
              ? RentalOrderChatScreen(order: order, audience: audience)
              : RentalOrderDetailScreen(order: order, audience: audience),
        ),
      );
      return true;

    case NotificationTarget.marketplaceOrder:
      pushScreen(
        context,
        asBusiness
            ? MarketplaceOrderDetailScreen(orderId: id)
            : CustomerMarketplaceOrderScreen(orderId: id),
      );
      return true;

    default:
      return false;
  }
}
