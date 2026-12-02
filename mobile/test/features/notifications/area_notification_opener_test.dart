import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/features/notifications/domain/entities/app_notification.dart';
import 'package:zuno/features/notifications/presentation/area_notification_opener.dart';
import 'package:zuno/features/rental/domain/entities/rental_customer.dart';
import 'package:zuno/features/rental/domain/entities/rental_stock.dart';
import 'package:zuno/features/rental/domain/rental_orders_gateway.dart';
import 'package:zuno/features/rental/presentation/providers/rental_order_providers.dart';

/// Rent and Marketplace news in the bell: the server's names map onto the app's targets, and a tap
/// opens the order as whoever was told — the business's copy or the customer's.
void main() {
  group('the server names', () {
    test('map onto the Rent and Marketplace targets', () {
      expect(
        NotificationTarget.fromName('RentalOrder'),
        NotificationTarget.rentalOrder,
      );
      expect(
        NotificationTarget.fromName('RentalOrderChat'),
        NotificationTarget.rentalOrderChat,
      );
      expect(
        NotificationTarget.fromName('MarketplaceOrder'),
        NotificationTarget.marketplaceOrder,
      );
      expect(
        NotificationTarget.fromName('MarketplaceB2B'),
        NotificationTarget.marketplaceB2B,
      );
    });

    test('an order target needs its id; the B2B list does not', () {
      expect(NotificationTarget.rentalOrder.needsId, isTrue);
      expect(NotificationTarget.rentalOrderChat.needsId, isTrue);
      expect(NotificationTarget.marketplaceOrder.needsId, isTrue);
      expect(NotificationTarget.marketplaceB2B.needsId, isFalse);
    });
  });

  group('opening one', () {
    late _Gateway business;
    late _Gateway customer;

    setUp(() {
      business = _Gateway();
      customer = _Gateway();
    });

    Future<bool?> tapOpen(
      WidgetTester tester,
      NotificationTarget target, {
      required bool asBusiness,
      String? targetId = 'order-1',
    }) async {
      bool? opened;
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            rentalOrdersGatewayProvider(
              RentalAudience.business,
            ).overrideWithValue(business),
            rentalOrdersGatewayProvider(
              RentalAudience.customer,
            ).overrideWithValue(customer),
          ],
          child: MaterialApp(
            home: Consumer(
              builder: (context, ref, _) => Scaffold(
                body: TextButton(
                  onPressed: () => opened = openAreaNotification(
                    context,
                    ref,
                    _notification(target, targetId),
                    asBusiness: asBusiness,
                  ),
                  child: const Text('open'),
                ),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 400));
      return opened;
    }

    testWidgets('a rent order opens as the business, from the business side', (
      tester,
    ) async {
      expect(
        await tapOpen(tester, NotificationTarget.rentalOrder, asBusiness: true),
        isTrue,
      );

      expect(find.text('Rent order'), findsOneWidget);
      expect(business.asked, ['order-1']);
      expect(customer.asked, isEmpty);
    });

    testWidgets('a rent message opens the conversation, as the customer', (
      tester,
    ) async {
      expect(
        await tapOpen(
          tester,
          NotificationTarget.rentalOrderChat,
          asBusiness: false,
        ),
        isTrue,
      );

      expect(find.text('Messages'), findsOneWidget);
      expect(customer.asked, ['order-1']);
      expect(business.asked, isEmpty);
    });

    testWidgets('anything else is left to the shell', (tester) async {
      expect(
        await tapOpen(
          tester,
          NotificationTarget.marketplaceB2B,
          asBusiness: true,
        ),
        isFalse,
      );
      expect(
        await tapOpen(tester, NotificationTarget.booking, asBusiness: true),
        isFalse,
      );
      expect(
        await tapOpen(
          tester,
          NotificationTarget.rentalOrder,
          asBusiness: true,
          targetId: null,
        ),
        isFalse,
      );
      expect(business.asked, isEmpty);
    });
  });
}

AppNotification _notification(NotificationTarget target, String? targetId) =>
    AppNotification(
      id: 'n1',
      kind: 'RentalBooked',
      title: 'New rent booking',
      body: 'Priya booked 50 × Chair for 6–7 Dec.',
      target: target,
      targetId: targetId,
      isUnread: true,
      createdAt: DateTime(2026, 12, 2),
    );

/// Remembers which orders were asked for, and never answers: the loading page is enough to show
/// which side's order was opened.
class _Gateway implements RentalOrdersGateway {
  final asked = <String>[];
  final _never = Completer<RentalOrder>();

  @override
  Future<RentalOrder> order(String id) {
    asked.add(id);
    return _never.future;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
