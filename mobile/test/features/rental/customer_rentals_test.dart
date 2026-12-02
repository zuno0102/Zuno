import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/shared/widgets/banner_carousel.dart';
import 'package:zuno/shared/widgets/primary_button.dart';
import 'package:zuno/core/payments/razorpay_checkout.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';
import 'package:zuno/core/phone_verification/phone_verifier_provider.dart';
import 'package:zuno/features/rental/presentation/widgets/rental_phone_verify_field.dart';

import '../../core/fake_phone_verifier.dart';
import 'package:zuno/core/utils/formatting.dart';
import 'package:zuno/features/auth/domain/entities/user.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';
import 'package:zuno/features/booking/domain/entities/booking_message.dart';
import 'package:zuno/features/booking/presentation/screens/booking_chat_screen.dart';
import 'package:zuno/features/catalog/domain/entities/district.dart';
import 'package:zuno/features/customer/domain/entities/customer_location.dart';
import 'package:zuno/features/customer/presentation/providers/customer_home_location_provider.dart';
import 'package:zuno/features/customer/presentation/providers/customer_search_filter_provider.dart';
import 'package:zuno/features/rental/presentation/widgets/rental_payment_card.dart';
import 'package:zuno/features/rental/presentation/widgets/rental_order_actions.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/features/rental/data/models/rental_customer_models.dart';
import 'package:zuno/features/rental/data/models/rental_models.dart';
import 'package:zuno/features/rental/data/models/rental_stock_models.dart';
import 'package:zuno/shared/domain/star_rating.dart';
import 'package:zuno/features/rental/domain/entities/rental_customer.dart';
import 'package:zuno/features/rental/domain/entities/rental_item.dart';
import 'package:zuno/features/rental/domain/entities/rental_payment.dart';
import 'package:zuno/features/rental/domain/entities/rental_stock.dart';
import 'package:zuno/features/rental/domain/rental_customer_repository.dart';
import 'package:zuno/features/rental/domain/rental_orders_gateway.dart';
import 'package:zuno/features/rental/presentation/providers/rental_customer_providers.dart';
import 'package:zuno/features/rental/presentation/providers/rental_order_providers.dart';
import 'package:zuno/features/rental/presentation/providers/rental_payment_providers.dart';
import 'package:zuno/features/rental/presentation/providers/rental_providers.dart';
import 'package:zuno/features/rental/presentation/screens/business_rent_orders_tab.dart';
import 'package:zuno/features/rental/presentation/screens/customer_app_shell.dart';
import 'package:zuno/features/rental/presentation/screens/rental_home_tab.dart';
import 'package:zuno/features/rental/presentation/screens/rental_item_screen.dart';
import 'package:zuno/features/rental/presentation/screens/rental_order_detail_screen.dart';
import 'package:zuno/features/rental/presentation/widgets/rental_booking_sheet.dart';
import 'package:zuno/features/rental/presentation/widgets/rental_item_card.dart';
import 'package:zuno/shared/widgets/section_header.dart';

const _ekm = RentalItemDistrict(
  id: 'd-ekm',
  name: 'Ernakulam',
  stateId: 's-kl',
  stateName: 'Kerala',
);

RentalCard _card(
  String id,
  String name, {
  String category = 'Furniture',
  StarRating rating = const StarRating(),
}) => RentalCard(
  rating: rating,
  id: id,
  name: name,
  categoryName: category,
  priceType: 'Daily',
  price: 12,
  unitSuffix: '/day',
  businessName: 'Joy Rentals',
  districtName: 'Ernakulam',
);

final _chairs = _card('chairs', 'Plastic chair');
final _tent = _card('tent', 'Shamiana', category: 'Tents');
final _cutter = _card('cutter', 'Cutting machine', category: 'Tools');

/// Stands in for the Rent server's customer side: a home that shuffles with the seed, search, one
/// item with a required question, and the stock rule — 2000 chairs, 1700 already booked.
class _FakeCustomerRepository implements RentalCustomerRepository {
  final seeds = <int>[];
  final searches = <String>[];
  RentalBookingInput? booked;
  int held = 1700;

  /// The featured items at the top of the home.
  List<RentalCard> bannerCards = [_chairs];

  /// The item's advance, as the business set it.
  String advanceType = RentalAdvanceType.none;
  double? advanceAmount;
  List<RentalCancelStep> cancelSteps = const [];
  String cancelChargeType = RentalCancelChargeType.byTimeLeft;
  double? cancelPercentPerDay;
  double maxCancelPercent = 0;

  /// The item's stars, as the server sends them.
  StarRating itemRating = const StarRating();

  /// Where the item goes. One district is chosen for the customer; two, neither theirs, are not.
  List<RentalItemDistrict> districts = const [_ekm];

  /// Development's simulated collection: no payment window.
  bool simulated = false;
  final payments = <String>[];

  @override
  Future<List<RentalHomeSection>> home(
    int seed,
    List<String> districtIds,
  ) async {
    seeds.add(seed);
    // A different seed, a different order — what the customer sees after a pull.
    final items = seed.isEven
        ? [_chairs, _tent, _cutter]
        : [_cutter, _tent, _chairs];
    return [
      RentalHomeSection(
        code: 'popular',
        title: 'Popular near you',
        layout: RentalHomeLayout.strip,
        items: items.take(2).toList(),
      ),
      RentalHomeSection(
        code: 'explore',
        title: 'Explore',
        layout: RentalHomeLayout.grid,
        items: items,
      ),
    ];
  }

  @override
  Future<List<RentalCard>> banners(List<String> districtIds) async =>
      bannerCards;

  @override
  Future<List<RentalCard>> search({
    String? categoryId,
    String? keyword,
    List<String> districtIds = const [],
  }) async {
    searches.add(
      '${categoryId ?? '-'}|${keyword ?? ''}|${districtIds.join(',')}',
    );
    return [
      for (final c in [_chairs, _tent, _cutter])
        if ((keyword == null ||
                keyword.isEmpty ||
                c.name.toLowerCase().contains(keyword.toLowerCase())) &&
            (categoryId == null || categoryId == 'cat-${c.categoryName}'))
          c,
    ];
  }

  @override
  Future<RentalItemDetail> item(String id) async => RentalItemDetail(
    card: _card('chairs', 'Plastic chair', rating: itemRating),
    priceTypeName: 'Per day',
    quantityOwned: 2000,
    description: 'White armless chairs.',
    advanceType: advanceType,
    advanceAmount: advanceAmount,
    cancelSteps: cancelSteps,
    cancelChargeType: cancelChargeType,
    cancelPercentPerDay: cancelPercentPerDay,
    maxCancelPercent: maxCancelPercent,
    districts: districts,
    questions: const [
      RentalItemQuestion(
        id: 'q1',
        prompt: 'Event date and venue',
        isRequired: true,
      ),
    ],
  );

  @override
  Future<RentalAvailability> availability(
    String id,
    DateTime start,
    DateTime end,
  ) async =>
      RentalAvailability(total: 2000, held: held, available: 2000 - held);

  /// The mobile this customer verified before; null for one who never has.
  String? verifiedNumber = '9876543210';
  final codesSent = <String>[];

  /// The server leaves sending to Firebase (provider firebase).
  bool viaFirebase = false;

  /// Firebase proofs the app handed over instead of a code.
  final proofs = <String>[];

  @override
  Future<String?> verifiedPhone() async => verifiedNumber;

  @override
  Future<RentalPhoneCodeSent> sendPhoneCode(String phone) async {
    if (phone == verifiedNumber) {
      return RentalPhoneCodeSent(phone: phone, alreadyVerified: true);
    }
    codesSent.add(phone);
    return RentalPhoneCodeSent(
      phone: phone,
      expiresInSeconds: 300,
      resendInSeconds: viaFirebase ? 0 : 30,
      testCode: viaFirebase ? null : '123456',
      viaFirebase: viaFirebase,
    );
  }

  @override
  Future<void> verifyPhoneCode(
    String phone, {
    String? code,
    String? firebaseIdToken,
  }) async {
    if (firebaseIdToken != null) {
      proofs.add(firebaseIdToken);
      verifiedNumber = phone;
      return;
    }
    if (code != '123456') {
      throw Exception('That code is not right. 2 tries left.');
    }
    verifiedNumber = phone;
  }

  @override
  Future<RentalOrder> book(RentalBookingInput input) async {
    booked = input;
    final amount = rentalAmount(
      'Daily',
      12,
      input.quantity,
      input.startDate,
      input.endDate,
    );
    final advance = rentalAdvance(
      advanceType,
      advanceAmount,
      input.quantity,
      amount,
    );
    // An item asking an advance waits for it, holding the pieces, as the server does.
    return _order(
      'new',
      advance > 0 ? 'AwaitingAdvance' : 'Booked',
      quantity: input.quantity,
      amount: amount,
      advanceDue: advance,
    );
  }

  @override
  Future<RentalCheckout> checkout(String orderId) async {
    payments.add('checkout:$orderId');
    return RentalCheckout(
      providerOrderId: 'order_1',
      keyId: 'rzp_test_key',
      amount: 600,
      description: 'Advance for 300 Plastic chair',
      nothingToCollect: simulated,
    );
  }

  @override
  Future<RentalOrder> pay(
    String orderId, {
    required String providerOrderId,
    required String paymentId,
    required String signature,
  }) async {
    payments.add('pay:$orderId:$providerOrderId:$paymentId:$signature');
    return _order(orderId, 'Booked', amount: 3600, advanceDue: 600, paid: 600);
  }

  /// Every rating sent, as `id:score:comment`.
  final ratings = <String>[];

  /// What the server does with a rating: by default, the order comes back rated.
  RentalOrder Function(String orderId, int score, String? comment) onRate =
      (id, score, comment) => _order(
        id,
        'Returned',
        amount: 3600,
        paid: 3600,
        myRating: score,
        myRatingComment: comment,
        customerRating: score,
        customerRatingComment: comment,
      );

  @override
  Future<RentalOrder> rate(String orderId, int score, {String? comment}) async {
    ratings.add('$orderId:$score:${comment ?? ''}');
    return onRate(orderId, score, comment);
  }
}

RentalOrder _order(
  String id,
  String status, {
  int quantity = 300,
  double amount = 0,
  double advanceDue = 0,
  double paid = 0,
  String? cancelledBy,
  double cancellationCharge = 0,
  double refundOwed = 0,
  String? refundMode,
  String? refundModeName,
  String? refundModeText,
  String? paymentStatus,
  String? paymentStatusName,
  bool canRate = false,
  int? myRating,
  String? myRatingComment,
  int? customerRating,
  String? customerRatingComment,
}) => RentalOrder(
  canRate: canRate,
  myRating: myRating,
  myRatingComment: myRatingComment,
  customerRating: customerRating,
  customerRatingComment: customerRatingComment,
  cancelledBy: cancelledBy,
  cancellationCharge: cancellationCharge,
  refundOwed: refundOwed,
  refundMode: refundMode,
  refundModeName: refundModeName,
  refundModeText: refundModeText,
  amount: amount,
  advanceDue: advanceDue,
  paid: paid,
  balance: amount - paid,
  priceType: 'Daily',
  unitPrice: 12,
  payNowAmount: status == 'AwaitingAdvance' ? advanceDue - paid : amount - paid,
  canPayOnline: amount - paid > 0 && status != 'Cancelled',
  holdUntil: status == 'AwaitingAdvance' ? DateTime(2026, 11, 1, 15, 45) : null,
  paymentStatus:
      paymentStatus ??
      (status == 'AwaitingAdvance'
          ? 'AdvanceDue'
          : amount <= 0
          ? null
          : paid >= amount
          ? 'Paid'
          : paid > 0
          ? 'AdvancePaid'
          : 'Unpaid'),
  paymentStatusName:
      paymentStatusName ??
      (status == 'AwaitingAdvance'
          ? 'Advance due'
          : paid > 0
          ? 'Advance paid'
          : 'Unpaid'),
  paymentStatusTone: 'progress',
  id: id,
  rentalItemId: 'chairs',
  itemName: 'Plastic chair',
  businessName: 'Joy Rentals',
  customerName: 'Rahul Nair',
  quantity: quantity,
  startDate: DateTime(2026, 11, 1),
  endDate: DateTime(2026, 11, 3),
  deliveryAddress: 'Kakkanad',
  districtName: 'Ernakulam',
  status: status,
  statusName: status == 'OnRent' ? 'On rent' : status,
  statusTone: 'progress',
  isOut: status == 'OnRent',
  source: 'App',
  actions: status == 'Booked'
      ? const [
          RentalOrderAction(
            toStatus: 'Cancelled',
            label: 'Cancel order',
            confirmFirst: true,
          ),
        ]
      : const [],
  answers: const [
    RentalOrderAnswer(
      prompt: 'Event date and venue',
      answer: 'Sunday, St. Mary\'s',
    ),
  ],
);

/// The customer's own rentals and chats.
class _FakeCustomerGateway implements RentalOrdersGateway {
  final calls = <String>[];
  final list = [_order('o1', 'Booked'), _order('o2', 'OnRent', quantity: 150)];
  final chat = <BookingMessage>[
    BookingMessage(
      id: 'm1',
      bookingId: 'o1',
      senderRole: 'Business',
      isMine: false,
      senderName: 'Joy Rentals',
      body: 'We deliver at 8:30.',
      sentAt: DateTime(2026, 10, 30, 9),
    ),
  ];

  @override
  Future<List<RentalOrder>> orders({String? status}) async => [...list];

  @override
  Future<RentalOrder> order(String id) async =>
      list.firstWhere((o) => o.id == id);

  @override
  Future<List<RentalOrderEvent>> history(String id) async => [
    RentalOrderEvent(
      id: 'h1',
      at: DateTime(2026, 10, 29, 10, 5),
      title: 'Booked by customer',
      tone: 'progress',
      quantity: 300,
    ),
  ];

  /// What the server would quote for cancelling now; nothing paid unless a test sets it.
  RentalCancelQuote quote = const RentalCancelQuote(
    unitsBefore: 2,
    unit: RentalCancelUnit.day,
    percent: 0,
    charge: 0,
    paid: 0,
    refund: 0,
  );
  int quotes = 0;

  @override
  Future<RentalCancelQuote> cancelQuote(String id) async {
    quotes++;
    return quote;
  }

  @override
  Future<RentalOrder> takeStep(
    String id,
    String toStatus, {
    String? refundMode,
  }) async {
    calls.add('step:$id:$toStatus');
    final index = list.indexWhere((o) => o.id == id);
    list[index] = _order(id, toStatus);
    return list[index];
  }

  @override
  Future<List<RentalOrderThread>> threads() async => [
    RentalOrderThread(
      rentalOrderId: 'o1',
      customerName: 'Rahul Nair',
      businessName: 'Joy Rentals',
      itemName: 'Plastic chair',
      quantity: 300,
      lastMessage: 'We deliver at 8:30.',
      lastMessageAt: DateTime(2026, 10, 30, 9),
      lastFromCustomer: false,
      unreadCount: 1,
    ),
  ];

  @override
  Future<List<BookingMessage>> messages(String id) async => [...chat];

  @override
  Future<BookingMessage> send(String id, String body) async {
    calls.add('send:$id:$body');
    final sent = BookingMessage(
      id: 'm${chat.length + 1}',
      bookingId: id,
      senderRole: 'Customer',
      isMine: true,
      senderName: 'You',
      body: body,
      sentAt: DateTime(2026, 10, 30, 10),
    );
    chat.add(sent);
    return sent;
  }
}

class _SignedInCustomer extends AuthNotifier {
  @override
  Future<AuthState> build() async => const AuthAuthenticated(
    User(
      id: 'u1',
      firstName: 'Rahul',
      lastName: 'Nair',
      role: 'Customer',
      emailConfirmed: true,
      phoneNumberConfirmed: true,
    ),
  );
}

/// A login that the test can sign out of and into again.
class _SwitchableAuth extends AuthNotifier {
  @override
  Future<AuthState> build() async => _user('u1');

  static AuthState _user(String id) => AuthAuthenticated(
    User(
      id: id,
      firstName: 'Rahul',
      lastName: 'Nair',
      role: 'Customer',
      emailConfirmed: true,
      phoneNumberConfirmed: true,
    ),
  );

  void signIn(String id) => state = AsyncData(_user(id));

  void signOut() => state = const AsyncData(AuthState.unauthenticated());
}

Future<(_FakeCustomerRepository, _FakeCustomerGateway, ProviderContainer)>
_pump(
  WidgetTester tester,
  Widget child, {
  Size size = const Size(400, 900),
  RentalPaymentWindow? window,
  void Function(_FakeCustomerRepository repository)? setUp,
  void Function(_FakeCustomerGateway gateway)? setUpGateway,
  PhoneVerifier? verifier,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  SharedPreferences.setMockInitialValues({});

  final repository = _FakeCustomerRepository();
  setUp?.call(repository);
  final gateway = _FakeCustomerGateway();
  setUpGateway?.call(gateway);
  // A scope that closes with the widget tree, so the chat polls stop before the test ends.
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        authProvider.overrideWith(_SignedInCustomer.new),
        rentalCustomerRepositoryProvider.overrideWithValue(repository),
        if (verifier != null) phoneVerifierProvider.overrideWithValue(verifier),
        rentalPaymentWindowProvider.overrideWithValue(
          window ??
              (checkout, payee) async =>
                  throw StateError('The payment window should not open here.'),
        ),
        rentalOrdersGatewayProvider(
          RentalAudience.customer,
        ).overrideWithValue(gateway),
        // The business's view of the same orders, for what each side is shown.
        rentalOrdersGatewayProvider(
          RentalAudience.business,
        ).overrideWithValue(gateway),
        rentalCategoriesProvider.overrideWith(
          (ref) async => const [
            RentalCategory(id: 'cat-Furniture', name: 'Furniture'),
            RentalCategory(id: 'cat-Tents', name: 'Tents'),
            RentalCategory(id: 'cat-Tools', name: 'Tools'),
          ],
        ),
      ],
      child: MaterialApp(home: Scaffold(body: child)),
    ),
  );
  final container = ProviderScope.containerOf(
    tester.element(find.byType(MaterialApp)),
  );
  await tester.pumpAndSettle();
  return (repository, gateway, container);
}

void main() {
  group('Rent home', () {
    testWidgets('sections come as a strip, then a grid, from the server', (
      tester,
    ) async {
      await _pump(tester, const RentalHomeTab());

      expect(find.text('Popular near you'), findsOneWidget);
      expect(find.byKey(const ValueKey('rent-strip-popular')), findsOneWidget);
      await tester.scrollUntilVisible(
        find.byKey(const ValueKey('rent-grid-explore')),
        300,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.text('Explore'), findsOneWidget);
      expect(find.byType(RentalItemCard), findsWidgets);
    });

    testWidgets('the banners move on by themselves, round to the first', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentalHomeTab(),
        setUp: (repository) =>
            repository.bannerCards = [_chairs, _card('tent', 'Canopy')],
      );
      double page() => tester
          .widget<PageView>(find.byKey(const ValueKey('rent-banners')))
          .controller!
          .page!;

      expect(page(), 0);
      await tester.pump(BannerCarousel.slideEvery);
      await tester.pumpAndSettle();
      expect(page(), 1);
      await tester.pump(BannerCarousel.slideEvery);
      await tester.pumpAndSettle();
      expect(page(), 0, reason: 'after the last comes the first');
    });

    testWidgets('pulling down brings a new shuffle', (tester) async {
      final (repository, _, _) = await _pump(tester, const RentalHomeTab());
      final first = repository.seeds.last;

      await tester.fling(
        find.byType(CustomScrollView),
        const Offset(0, 400),
        1000,
      );
      await tester.pumpAndSettle();

      expect(repository.seeds.last, isNot(first));
    });

    testWidgets('a card shows the rate, the place and the business', (
      tester,
    ) async {
      await _pump(tester, const RentalHomeTab());

      // Whichever card the shuffle puts first: every card carries the same three things.
      final card = find.byType(RentalItemCard).first;
      expect(
        find.descendant(of: card, matching: find.textContaining('/day')),
        findsOneWidget,
      );
      expect(
        find.descendant(of: card, matching: find.text('Joy Rentals')),
        findsOneWidget,
      );
    });

    testWidgets('words typed show matching rentals above the home', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(tester, const RentalHomeTab());

      await tester.enterText(find.byKey(const ValueKey('rent-search')), 'tent');
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();

      expect(find.text('Matching rentals'), findsOneWidget);
      expect(repository.searches.last, startsWith('-|tent|'));
      await tester.tap(find.text('Clear'));
      await tester.pumpAndSettle();
      expect(find.text('Matching rentals'), findsNothing);
    });

    testWidgets('a category narrows the results', (tester) async {
      final (repository, _, _) = await _pump(tester, const RentalHomeTab());

      await tester.tap(find.text('Tools').first);
      await tester.pumpAndSettle();

      expect(repository.searches.last, startsWith('cat-Tools|'));
      expect(find.text('Matching rentals'), findsOneWidget);
    });

    testWidgets(
      'the pin filter is shared with Service and narrows the search',
      (tester) async {
        final (repository, _, container) = await _pump(
          tester,
          const RentalHomeTab(),
        );

        container
            .read(customerSearchFilterProvider.notifier)
            .setLocation(
              stateIds: {'s-kl'},
              districtIds: {'d-ekm'},
              primaryDistrictName: 'Ernakulam',
            );
        await tester.pumpAndSettle();

        expect(find.text('Matching rentals near you'), findsOneWidget);
        await tester.enterText(
          find.byKey(const ValueKey('rent-search')),
          'chair',
        );
        await tester.testTextInput.receiveAction(TextInputAction.search);
        await tester.pumpAndSettle();
        expect(repository.searches.last, endsWith('|d-ekm'));

        // Clear takes the whole search away, the district filter included.
        await tester.tap(find.text('Clear'));
        await tester.pumpAndSettle();
        expect(
          container.read(customerSearchFilterProvider).hasLocation,
          isFalse,
        );
        expect(find.textContaining('Matching rentals'), findsNothing);
      },
    );

    testWidgets('fits a 360dp phone', (tester) async {
      await _pump(tester, const RentalHomeTab(), size: const Size(360, 740));
      expect(tester.takeException(), isNull);
    });

    testWidgets(
      'their location: "Recommended rentals near you" below the categories',
      (tester) async {
        final (repository, _, container) = await _pump(
          tester,
          const RentalHomeTab(),
          size: const Size(400, 1600),
        );
        expect(find.text(recommendedRentalsTitle), findsNothing);

        await container
            .read(customerHomeLocationProvider.notifier)
            .set(
              const District(
                id: 'd-ekm',
                name: 'Ernakulam',
                stateId: 's-kl',
                stateName: 'Kerala',
              ),
              CustomerLocationSource.gps,
            );
        await tester.pumpAndSettle();

        expect(
          find.text('Ernakulam'),
          findsWidgets,
          reason: 'under the greeting',
        );
        expect(find.text(recommendedRentalsTitle), findsOneWidget);
        expect(
          find.byKey(const ValueKey('rent-recommended-strip')),
          findsOneWidget,
        );
        expect(
          find.descendant(
            of: find.ancestor(
              of: find.text(recommendedRentalsTitle),
              matching: find.byType(SectionHeader),
            ),
            matching: find.textContaining(RegExp(r'^\d+$')),
          ),
          findsNothing,
          reason: 'the heading on its own, no number beside it',
        );
        expect(
          repository.searches.last,
          '-||d-ekm',
          reason: 'no words, no category',
        );
        expect(
          tester.getTopLeft(find.text(recommendedRentalsTitle)).dy,
          greaterThan(tester.getTopLeft(find.text('Popular categories')).dy),
        );
        // Not a filter: the listings are not narrowed.
        expect(
          container.read(customerSearchFilterProvider).hasLocation,
          isFalse,
        );
        expect(find.textContaining('Matching rentals'), findsNothing);
        expect(tester.takeException(), isNull);
      },
    );

    testWidgets(
      'a search under a filter location: "Matching rentals near you"',
      (tester) async {
        final (_, _, container) = await _pump(tester, const RentalHomeTab());
        container
            .read(customerSearchFilterProvider.notifier)
            .setLocation(
              stateIds: {'s-kl'},
              districtIds: {'d-ekm'},
              primaryDistrictName: 'Ernakulam',
            );
        await tester.pumpAndSettle();

        await tester.enterText(
          find.byKey(const ValueKey('rent-search')),
          'tent',
        );
        await tester.testTextInput.receiveAction(TextInputAction.search);
        await tester.pumpAndSettle();

        expect(find.text('Matching rentals near you'), findsOneWidget);
        expect(find.text(recommendedRentalsTitle), findsNothing);
      },
    );
  });

  group('Item and booking', () {
    Future<void> openBooking(WidgetTester tester) async {
      await tester.tap(find.byKey(const ValueKey('rent-book')));
      await tester.pumpAndSettle();
    }

    testWidgets('the item page shows rate, area and a verified business', (
      tester,
    ) async {
      await _pump(tester, const RentalItemScreen(itemId: 'chairs'));

      expect(find.text('White armless chairs.'), findsOneWidget);
      expect(find.text('Ernakulam'), findsOneWidget);
      expect(find.text('Verified business'), findsOneWidget);
      expect(find.byKey(const ValueKey('rent-book')), findsOneWidget);
    });

    testWidgets('500 when 300 are left shows "Only 300" and cannot be booked', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
      );
      await openBooking(tester);

      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '500',
      );
      await tester.pumpAndSettle();

      expect(find.textContaining('Only 300 available'), findsOneWidget);
      final book = find.widgetWithText(PrimaryButton, 'Book');
      await tester.ensureVisible(book);
      expect(tester.widget<PrimaryButton>(book).onPressed, isNull);
      expect(repository.booked, isNull);
    });

    testWidgets('the business\'s required question must be answered', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
      );
      await openBooking(tester);
      await tester.enterText(
        find.byKey(const ValueKey('booking-address')),
        'Kakkanad',
      );

      final book = find.widgetWithText(PrimaryButton, 'Book');
      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();

      expect(find.text('Please answer this.'), findsOneWidget);
      expect(repository.booked, isNull);
    });

    testWidgets('a full booking is sent and opens My rental', (tester) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
      );
      await openBooking(tester);

      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '300',
      );
      await tester.enterText(
        find.byKey(const ValueKey('booking-address')),
        'Kakkanad',
      );
      await tester.enterText(
        find.byKey(const ValueKey('booking-answer-q1')),
        'Sunday, St. Mary\'s',
      );
      await tester.pumpAndSettle();
      final book = find.widgetWithText(PrimaryButton, 'Book');
      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();

      expect(repository.booked!.quantity, 300);
      expect(
        repository.booked!.districtId,
        'd-ekm',
        reason: 'the only district',
      );
      expect(repository.booked!.answers['q1'], 'Sunday, St. Mary\'s');
      expect(find.byType(RentalOrderDetailScreen), findsOneWidget);
      expect(find.text('My rental'), findsOneWidget);
    });

    testWidgets(
      'a number verified before shows a tick and books without a code',
      (tester) async {
        final (repository, _, _) = await _pump(
          tester,
          const RentalItemScreen(itemId: 'chairs'),
        );
        await openBooking(tester);

        expect(find.text('9876543210'), findsOneWidget);
        expect(
          find.byKey(const ValueKey('booking-phone-verified')),
          findsOneWidget,
        );
        expect(find.byKey(const ValueKey('booking-send-code')), findsNothing);

        await tester.enterText(
          find.byKey(const ValueKey('booking-address')),
          'Kakkanad',
        );
        await tester.enterText(
          find.byKey(const ValueKey('booking-answer-q1')),
          'Sunday',
        );
        final book = find.widgetWithText(PrimaryButton, 'Book');
        await tester.ensureVisible(book);
        await tester.tap(book);
        await tester.pumpAndSettle();

        expect(repository.codesSent, isEmpty);
        expect(repository.booked!.customerPhone, '9876543210');
      },
    );

    testWidgets(
      'a code Firebase sent is checked by Firebase, and its proof verifies',
      (tester) async {
        final firebase = FakePhoneVerifier();
        final controller = TextEditingController(text: '9123456789');
        addTearDown(controller.dispose);
        String? verified;
        final (repository, _, _) = await _pump(
          tester,
          StatefulBuilder(
            builder: (context, setState) => RentalPhoneVerifyField(
              controller: controller,
              verifiedPhone: verified,
              onVerified: (phone) => setState(() => verified = phone),
            ),
          ),
          setUp: (repository) => repository
            ..verifiedNumber = null
            ..viaFirebase = true,
          verifier: firebase,
        );

        await tester.tap(find.byKey(const ValueKey('booking-send-code')));
        await tester.pumpAndSettle();
        expect(repository.codesSent, ['9123456789']);
        expect(firebase.sent, ['9123456789']);
        expect(find.text('Resend in 30s'), findsOneWidget);
        expect(find.byKey(const ValueKey('booking-test-code')), findsNothing);

        await tester.enterText(
          find.byKey(const ValueKey('booking-otp')),
          '111111',
        );
        await tester.tap(find.byKey(const ValueKey('booking-verify')));
        await tester.pumpAndSettle();
        expect(find.text(PhoneVerificationMessages.wrongCode), findsOneWidget);
        expect(repository.proofs, isEmpty);

        await tester.enterText(
          find.byKey(const ValueKey('booking-otp')),
          '654321',
        );
        await tester.tap(find.byKey(const ValueKey('booking-verify')));
        await tester.pumpAndSettle();
        expect(repository.proofs, ['proof-654321']);
        expect(verified, '9123456789');
        expect(
          find.byKey(const ValueKey('booking-phone-verified')),
          findsOneWidget,
        );
      },
    );

    testWidgets('a new number is verified with the code before it books', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (repository) => repository.verifiedNumber = null,
      );
      await openBooking(tester);
      await tester.enterText(
        find.byKey(const ValueKey('booking-address')),
        'Kakkanad',
      );
      await tester.enterText(
        find.byKey(const ValueKey('booking-answer-q1')),
        'Sunday',
      );

      // No number: Book says so, and nothing is booked.
      final book = find.widgetWithText(PrimaryButton, 'Book');
      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();
      expect(find.text('Enter your mobile number.'), findsOneWidget);
      expect(repository.booked, isNull);

      // A number not yet verified: still not booked.
      await tester.enterText(
        find.byKey(const ValueKey('booking-phone')),
        '9123456789',
      );
      await tester.pumpAndSettle();
      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();
      expect(
        find.text('Tap Send code and enter the code to verify this number.'),
        findsOneWidget,
      );
      expect(repository.booked, isNull);

      final send = find.byKey(const ValueKey('booking-send-code'));
      await tester.ensureVisible(send);
      await tester.tap(send);
      await tester.pumpAndSettle();
      expect(repository.codesSent, ['9123456789']);
      expect(find.text('Test code: 123456'), findsOneWidget);
      expect(find.text('Resend in 30s'), findsOneWidget);

      // A wrong code is said under the box.
      await tester.enterText(
        find.byKey(const ValueKey('booking-otp')),
        '999999',
      );
      await tester.tap(find.byKey(const ValueKey('booking-verify')));
      await tester.pumpAndSettle();
      expect(find.textContaining('That code is not right'), findsOneWidget);

      await tester.enterText(
        find.byKey(const ValueKey('booking-otp')),
        '123456',
      );
      await tester.tap(find.byKey(const ValueKey('booking-verify')));
      await tester.pumpAndSettle();
      expect(
        find.byKey(const ValueKey('booking-phone-verified')),
        findsOneWidget,
      );
      expect(find.byKey(const ValueKey('booking-otp')), findsNothing);
      expect(
        find.text('Tap Send code and enter the code to verify this number.'),
        findsNothing,
        reason: 'the message goes once the number is verified',
      );

      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();
      expect(repository.booked!.customerPhone, '9123456789');
    });

    testWidgets('changing a verified number asks for a code again', (
      tester,
    ) async {
      await _pump(tester, const RentalItemScreen(itemId: 'chairs'));
      await openBooking(tester);

      await tester.enterText(
        find.byKey(const ValueKey('booking-phone')),
        '9000000001',
      );
      await tester.pumpAndSettle();

      expect(
        find.byKey(const ValueKey('booking-phone-verified')),
        findsNothing,
      );
      expect(find.byKey(const ValueKey('booking-send-code')), findsOneWidget);
    });

    // The report: after Book with no district and no address, choosing the district and typing
    // the address left "Choose the district it goes to." and "Say where the pieces go." showing.
    testWidgets('messages go as soon as each one is put right', (tester) async {
      await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (repository) => repository.districts = const [
          _ekm,
          RentalItemDistrict(
            id: 'd-tvm',
            name: 'Thiruvananthapuram',
            stateId: 's-kl',
            stateName: 'Kerala',
          ),
        ],
      );
      await openBooking(tester);

      final book = find.widgetWithText(PrimaryButton, 'Book');
      await tester.ensureVisible(book);
      await tester.tap(book);
      await tester.pumpAndSettle();
      expect(find.text('Choose the district it goes to.'), findsOneWidget);
      expect(find.text('Say where the pieces go.'), findsOneWidget);

      await tester.tap(find.text('Choose where it goes'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Ernakulam').last);
      await tester.pumpAndSettle();
      expect(find.text('Choose the district it goes to.'), findsNothing);

      await tester.enterText(
        find.byKey(const ValueKey('booking-address')),
        'Kakkanad',
      );
      await tester.pumpAndSettle();
      expect(find.text('Say where the pieces go.'), findsNothing);
    });
  });

  group('My rents', () {
    testWidgets('Rentals and Messages, with the business named', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentOrdersTabs(audience: RentalAudience.customer),
      );

      expect(find.widgetWithText(Tab, 'Rentals'), findsOneWidget);
      expect(find.text('Status management'), findsNothing);
      expect(find.text('Offline order'), findsNothing);
      expect(find.text('Joy Rentals'), findsNWidgets(2));
    });

    testWidgets('a rental shows its total, history and answers', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentOrdersTabs(audience: RentalAudience.customer),
      );

      await tester.tap(find.text('Joy Rentals').first);
      await tester.pumpAndSettle();

      expect(find.text('My rental'), findsOneWidget);
      expect(find.text('Rented from'), findsOneWidget);
      expect(find.text('Booked by customer · 300'), findsOneWidget);
      expect(find.text('Event date and venue'), findsOneWidget);
      expect(find.text('Add more pieces'), findsNothing);
    });

    testWidgets('a booked rental can be cancelled, after asking', (
      tester,
    ) async {
      final (_, gateway, _) = await _pump(
        tester,
        const RentOrdersTabs(audience: RentalAudience.customer),
      );
      await tester.tap(find.text('Joy Rentals').first);
      await tester.pumpAndSettle();

      await tester.ensureVisible(find.text('Cancel order'));
      await tester.tap(find.text('Cancel order'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Cancel order'));
      await tester.pumpAndSettle();

      expect(gateway.calls, ['step:o1:Cancelled']);
    });

    testWidgets('an unread reply is counted, and the customer answers', (
      tester,
    ) async {
      final (_, gateway, _) = await _pump(
        tester,
        const RentOrdersTabs(audience: RentalAudience.customer),
      );
      expect(
        find.descendant(
          of: find.widgetWithText(Tab, 'Messages'),
          matching: find.text('1'),
        ),
        findsOneWidget,
      );

      await tester.tap(find.text('Messages'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const ValueKey('rent-thread-o1')));
      await tester.pumpAndSettle();

      expect(find.byType(ChatScreen), findsOneWidget);
      expect(find.text('We deliver at 8:30.'), findsOneWidget);
      await tester.enterText(find.byType(TextField).last, 'Thank you');
      await tester.testTextInput.receiveAction(TextInputAction.send);
      await tester.pumpAndSettle();
      if (gateway.calls.isEmpty) {
        await tester.tap(find.byIcon(Icons.send_rounded).last);
        await tester.pumpAndSettle();
      }
      expect(gateway.calls, ['send:o1:Thank you']);
    });
  });

  group('Advance: paid online while booking', () {
    void perChairAdvance(_FakeCustomerRepository repository) => repository
      ..advanceType = RentalAdvanceType.perPiece
      ..advanceAmount = 2;

    Future<void> fillBooking(WidgetTester tester) async {
      await tester.tap(find.byKey(const ValueKey('rent-book')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '300',
      );
      await tester.enterText(
        find.byKey(const ValueKey('booking-address')),
        'Kakkanad',
      );
      await tester.enterText(
        find.byKey(const ValueKey('booking-answer-q1')),
        'Sunday',
      );
      await tester.pumpAndSettle();
    }

    final payButton = find.widgetWithText(
      FilledButton,
      'Book & pay ${rupees(600)}',
    );

    testWidgets('the sheet shows the total and the advance paid now', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: perChairAdvance,
      );
      await fillBooking(tester);

      // 300 chairs × ₹12 × 1 day; ₹2 a chair now.
      expect(find.text('Total ${rupees(3600)}'), findsOneWidget);
      expect(
        find.text(
          'Advance ${rupees(600)} now, online · ${rupees(3000)} before the return',
        ),
        findsOneWidget,
      );
      expect(payButton, findsOneWidget);
    });

    testWidgets('no advance says it is all paid before the return', (
      tester,
    ) async {
      await _pump(tester, const RentalItemScreen(itemId: 'chairs'));
      await fillBooking(tester);

      expect(
        find.text('Paid to Joy Rentals before the return'),
        findsOneWidget,
      );
      expect(find.widgetWithText(PrimaryButton, 'Book'), findsOneWidget);
    });

    testWidgets('booking opens the payment window and the server confirms it', (
      tester,
    ) async {
      final opened = <String>[];
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: perChairAdvance,
        window: (checkout, payee) async {
          opened.add('${checkout.keyId}:${checkout.providerOrderId}:$payee');
          return const RazorpayResult(
            paymentId: 'pay_1',
            orderId: 'order_1',
            signature: 'sig',
          );
        },
      );
      await fillBooking(tester);

      await tester.ensureVisible(payButton);
      await tester.tap(payButton);
      await tester.pumpAndSettle();

      expect(opened, ['rzp_test_key:order_1:Joy Rentals']);
      expect(repository.payments, [
        'checkout:new',
        'pay:new:order_1:pay_1:sig',
      ]);
      expect(find.textContaining('booking confirmed'), findsOneWidget);
      expect(find.byType(RentalOrderDetailScreen), findsOneWidget);
    });

    // The report: the sheet behind the payment window closed while the customer paid, and the
    // reload after the payment used the closed sheet's ref — "Bad state: Using ref…" over a
    // payment that had been saved.
    testWidgets(
      'the sheet closing while paying still confirms, with no error',
      (tester) async {
        final paying = Completer<RazorpayResult>();
        final (repository, _, container) = await _pump(
          tester,
          const RentalItemScreen(itemId: 'chairs'),
          setUp: perChairAdvance,
          window: (checkout, payee) => paying.future,
        );
        await fillBooking(tester);

        await tester.ensureVisible(payButton);
        await tester.tap(payButton);
        await tester.pump();
        await tester.pump(const Duration(milliseconds: 100));

        // The sheet goes while the payment window is still open.
        Navigator.of(tester.element(find.byType(RentalBookingSheet))).pop();
        await tester.pumpAndSettle();
        expect(find.byType(RentalBookingSheet), findsNothing);
        paying.complete(
          const RazorpayResult(
            paymentId: 'pay_1',
            orderId: 'order_1',
            signature: 'sig',
          ),
        );
        await tester.pumpAndSettle();

        expect(tester.takeException(), isNull);
        expect(find.textContaining('Bad state'), findsNothing);
        expect(repository.payments, [
          'checkout:new',
          'pay:new:order_1:pay_1:sig',
        ]);
        expect(find.textContaining('booking confirmed'), findsOneWidget);
        // The page under the sheet stays: only the sheet was closed.
        expect(find.byType(RentalItemScreen), findsOneWidget);
      },
    );

    testWidgets('closing the window charges nothing and keeps the booking', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: perChairAdvance,
        window: (checkout, payee) async => throw const RazorpayCancelled(),
      );
      await fillBooking(tester);

      await tester.ensureVisible(payButton);
      await tester.tap(payButton);
      await tester.pumpAndSettle();

      expect(repository.payments, ['checkout:new']);
      expect(find.textContaining('Payment not finished'), findsOneWidget);
      expect(
        find.textContaining('confirmed by itself within a few minutes'),
        findsOneWidget,
      );
      // The booking waits for its advance, with a way to pay it.
      expect(find.byKey(const ValueKey('pay-online')), findsOneWidget);
      expect(find.byKey(const ValueKey('advance-hold-note')), findsOneWidget);
    });

    testWidgets('simulated collection confirms without opening a window', (
      tester,
    ) async {
      final (repository, _, _) = await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (r) => perChairAdvance(r..simulated = true),
      );
      await fillBooking(tester);

      await tester.ensureVisible(payButton);
      await tester.tap(payButton);
      await tester.pumpAndSettle();

      expect(repository.payments.last, 'pay:new:order_1:sim_order_1:simulated');
      // Says plainly that no money moved, never a bare "Paid".
      expect(find.textContaining('Test mode'), findsOneWidget);
      expect(find.textContaining('no money was taken'), findsOneWidget);
    });
  });

  group('Service | Rent choice', () {
    testWidgets(
      'shows the sides as one segmented switch; tapping another chooses it',
      (tester) async {
        tester.view.physicalSize = const Size(360, 640);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.reset);
        final chosen = <CustomerPanel>[];
        await tester.pumpWidget(
          MaterialApp(
            home: Scaffold(
              body: CustomerPanelSwitch(
                value: CustomerPanel.service,
                onChanged: chosen.add,
              ),
            ),
          ),
        );

        final service = find.byKey(const ValueKey('customer-panel-service'));
        final rent = find.byKey(const ValueKey('customer-panel-rent'));
        expect(find.text('Service'), findsOneWidget);
        expect(find.text('Rent'), findsOneWidget);
        // Segments of one control: side by side on one line, never overlapping.
        expect(
          tester.getTopLeft(rent).dx - tester.getTopRight(service).dx,
          greaterThanOrEqualTo(0),
        );
        expect(tester.getCenter(rent).dy, tester.getCenter(service).dy);

        await tester.tap(service);
        await tester.tap(rent);
        expect(chosen, [CustomerPanel.rent]);
        expect(tester.takeException(), isNull);
      },
    );

    test('opens on Service, even when Rent was open the last time', () async {
      // What the earlier build saved on the phone is no longer read.
      SharedPreferences.setMockInitialValues({'customer.panel': 'rent'});
      final container = ProviderContainer(
        overrides: [authProvider.overrideWith(_SwitchableAuth.new)],
      );
      addTearDown(container.dispose);
      await container.read(authProvider.future);

      container.read(customerPanelChoiceProvider);
      await Future<void>.delayed(Duration.zero);
      expect(
        container.read(customerPanelChoiceProvider),
        CustomerPanel.service,
      );
    });

    test('Rent holds until the next login, then it is Service again', () async {
      final container = ProviderContainer(
        overrides: [authProvider.overrideWith(_SwitchableAuth.new)],
      );
      addTearDown(container.dispose);
      final listen = container.listen(customerPanelChoiceProvider, (_, _) {});
      addTearDown(listen.close);
      await container.read(authProvider.future);

      container
          .read(customerPanelChoiceProvider.notifier)
          .choose(CustomerPanel.rent);
      expect(container.read(customerPanelChoiceProvider), CustomerPanel.rent);

      final auth = container.read(authProvider.notifier) as _SwitchableAuth;
      auth.signOut();
      auth.signIn('u2');
      expect(
        container.read(customerPanelChoiceProvider),
        CustomerPanel.service,
      );

      // The same person logging in again opens on Service too.
      container
          .read(customerPanelChoiceProvider.notifier)
          .choose(CustomerPanel.rent);
      auth.signOut();
      auth.signIn('u2');
      expect(
        container.read(customerPanelChoiceProvider),
        CustomerPanel.service,
      );
    });

    test('a refresh of the signed-in user keeps Rent open', () async {
      final container = ProviderContainer(
        overrides: [authProvider.overrideWith(_SwitchableAuth.new)],
      );
      addTearDown(container.dispose);
      final listen = container.listen(customerPanelChoiceProvider, (_, _) {});
      addTearDown(listen.close);
      await container.read(authProvider.future);

      container
          .read(customerPanelChoiceProvider.notifier)
          .choose(CustomerPanel.rent);
      (container.read(authProvider.notifier) as _SwitchableAuth).signIn('u1');
      expect(container.read(customerPanelChoiceProvider), CustomerPanel.rent);
    });

    testWidgets('the customer app shows the Service side after login', (
      tester,
    ) async {
      SharedPreferences.setMockInitialValues({'customer.panel': 'rent'});
      final container = ProviderContainer(
        overrides: [authProvider.overrideWith(_SwitchableAuth.new)],
      );
      addTearDown(container.dispose);
      await tester.runAsync(() => container.read(authProvider.future));

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: MaterialApp(
            home: Consumer(
              builder: (context, ref, _) => CustomerPanelSwitch(
                value: ref.watch(customerPanelChoiceProvider),
                onChanged: (p) =>
                    ref.read(customerPanelChoiceProvider.notifier).choose(p),
              ),
            ),
          ),
        ),
      );
      await tester.pump();

      bool selected(String panel) => tester
          .widget<Semantics>(
            find
                .descendant(
                  of: find.byKey(ValueKey('customer-panel-$panel')),
                  matching: find.byType(Semantics),
                )
                .first,
          )
          .properties
          .selected!;
      expect(selected('service'), isTrue);
      expect(selected('rent'), isFalse);

      await tester.tap(find.byKey(const ValueKey('customer-panel-rent')));
      await tester.pump();
      expect(selected('rent'), isTrue);
    });
  });
  group('Cancelling a paid rental: charge by time left, refund', () {
    /// ₹3,600 paid online, then the customer cancelled: ₹72 (2%) kept, ₹3,528 owed back.
    RentalOrder cancelled({String? mode, String? text}) => _order(
      'o1',
      'Cancelled',
      amount: 3600,
      paid: 3600,
      cancelledBy: 'Customer',
      cancellationCharge: 72,
      refundOwed: 3528,
      refundMode: mode,
      refundModeName: mode == null
          ? null
          : mode == RentalRefundMode.online
          ? 'Online'
          : 'In hand',
      refundModeText: text,
      paymentStatus: 'RefundDue',
      paymentStatusName: 'Refund due',
    );

    Future<void> openCancelled(WidgetTester tester, RentalOrder order) async {
      await _pump(
        tester,
        RentalOrderDetailScreen(
          order: order,
          audience: RentalAudience.customer,
        ),
        size: const Size(400, 1400),
        setUpGateway: (gateway) => gateway.list[0] = order,
      );
    }

    testWidgets('the cancel dialog says what is kept and what comes back', (
      tester,
    ) async {
      final (_, gateway, _) = await _pump(
        tester,
        const RentOrdersTabs(audience: RentalAudience.customer),
        setUpGateway: (gateway) => gateway.quote = const RentalCancelQuote(
          unitsBefore: 1,
          unit: RentalCancelUnit.day,
          percent: 2,
          charge: 72,
          paid: 3600,
          refund: 3528,
        ),
      );
      await tester.tap(find.text('Joy Rentals').first);
      await tester.pumpAndSettle();

      await tester.ensureVisible(find.text('Cancel order'));
      await tester.tap(find.text('Cancel order'));
      await tester.pumpAndSettle();

      expect(gateway.quotes, 1);
      expect(
        find.textContaining(
          'Cancelling now, 1 day before the start, keeps ${rupees(72)} (2%) '
          'as the cancellation charge. ${rupees(3528)} of the ${rupees(3600)} '
          'you paid comes back.',
        ),
        findsOneWidget,
      );
      await tester.tap(find.text('Keep order'));
      await tester.pumpAndSettle();
      expect(gateway.calls, isEmpty, reason: 'backing out cancels nothing');
    });

    testWidgets('an online refund: back in 1 to 5 working days', (
      tester,
    ) async {
      await openCancelled(
        tester,
        cancelled(
          mode: RentalRefundMode.online,
          text:
              'Your refund goes back to the card or UPI you paid with, '
              'in 1 to 5 working days.',
        ),
      );

      expect(
        tester
            .widget<Text>(find.byKey(const ValueKey('payment-refund-owed')))
            .data,
        rupees(3528),
      );
      expect(find.text('Refund due to you'), findsOneWidget);
      expect(
        find.text(
          'You cancelled: ${rupees(72)} is kept as the cancellation charge.',
        ),
        findsOneWidget,
      );
      expect(
        find.textContaining('in 1 to 5 working days', findRichText: true),
        findsOneWidget,
      );
      expect(find.byKey(const ValueKey('refund-mode-Online')), findsNothing);
      expect(find.byKey(const ValueKey('record-refund')), findsNothing);
    });

    testWidgets('an in-hand refund: collect it from the business', (
      tester,
    ) async {
      await openCancelled(
        tester,
        cancelled(
          mode: RentalRefundMode.inHand,
          text: 'Collect your refund directly from the business.',
        ),
      );

      expect(
        find.textContaining(
          'Collect your refund directly from the business.',
          findRichText: true,
        ),
        findsOneWidget,
      );
    });

    testWidgets('before the business chooses, the customer is told so', (
      tester,
    ) async {
      await openCancelled(tester, cancelled());

      expect(
        find.text(
          'The business will choose how your ${rupees(3528)} comes back: '
          'online or in hand.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('the business cancelling gives everything back', (
      tester,
    ) async {
      await openCancelled(
        tester,
        _order(
          'o1',
          'Cancelled',
          amount: 3600,
          paid: 3600,
          cancelledBy: 'Business',
          refundOwed: 3600,
          paymentStatus: 'RefundDue',
          paymentStatusName: 'Refund due',
        ),
      );

      expect(
        find.text('The business cancelled, so all you paid comes back to you.'),
        findsOneWidget,
      );
      expect(find.byKey(const ValueKey('payment-cancel-charge')), findsNothing);
    });

    testWidgets('the booking sheet shows the cancellation policy', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (repository) => repository.cancelSteps = const [
          RentalCancelStep(unitsBefore: 0, percent: 2),
          RentalCancelStep(unitsBefore: 2, percent: 1),
          RentalCancelStep(unitsBefore: 5, percent: 0.5),
        ],
      );
      await tester.tap(find.byKey(const ValueKey('rent-book')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '300',
      );
      await tester.pumpAndSettle();

      expect(
        tester
            .widget<Text>(find.byKey(const ValueKey('booking-cancel-policy')))
            .data,
        'If you cancel: 5+ days before: 0.5% · 2+ days before: 1% · '
        'On the day: 2% of the order',
      );
    });

    testWidgets('an item with no steps books with free cancellation', (
      tester,
    ) async {
      await _pump(tester, const RentalItemScreen(itemId: 'chairs'));
      await tester.tap(find.byKey(const ValueKey('rent-book')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '300',
      );
      await tester.pumpAndSettle();

      expect(
        tester
            .widget<Text>(find.byKey(const ValueKey('booking-cancel-policy')))
            .data,
        'Free cancellation',
      );
    });

    testWidgets('the booking sheet works out a per-day charge for the dates', (
      tester,
    ) async {
      await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (repository) => repository
          ..cancelChargeType = RentalCancelChargeType.perRentalDay
          ..cancelPercentPerDay = 1
          ..maxCancelPercent = 2,
      );
      await tester.tap(find.byKey(const ValueKey('rent-book')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('order-quantity')),
        '300',
      );
      await tester.pumpAndSettle();

      expect(
        tester
            .widget<Text>(find.byKey(const ValueKey('booking-cancel-policy')))
            .data,
        'If you cancel: 1% for each rental day, 1% for this 1 day of the order',
      );
    });

    test('a per-day charge reads by the days rented', () {
      RentalItemDetail perDay() => RentalItemDetail(
        card: _chairs,
        priceTypeName: 'Per day',
        quantityOwned: 2000,
        cancelChargeType: RentalCancelChargeType.perRentalDay,
        cancelPercentPerDay: 1,
        maxCancelPercent: 2,
      );

      expect(
        rentalBookingCancelLine(perDay(), 2),
        'If you cancel: 1% for each rental day, 2% for these 2 days of the order',
      );
      expect(
        rentalBookingCancelLine(perDay(), 5),
        'If you cancel: 1% for each rental day, 2% for these 5 days '
        '(the most for this item) of the order',
      );
      expect(
        rentalCancelMoneyLine(
          const RentalCancelQuote(
            unitsBefore: 9,
            unit: RentalCancelUnit.day,
            percent: 2,
            charge: 100,
            paid: 5000,
            refund: 4900,
            basis: RentalCancelChargeType.perRentalDay,
            rentalUnits: 2,
          ),
          RentalAudience.customer,
        ),
        'Cancelling keeps ${rupees(100)} (2% for 2 rental days) as the '
        'cancellation charge. ${rupees(4900)} of the ${rupees(5000)} you paid '
        'comes back.',
      );
    });

    test('the policy, the percent and the dialog line read right', () {
      expect(rentalPercent(2), '2%');
      expect(rentalPercent(0.5), '0.5%');
      expect(rentalPercent(1.25), '1.25%');
      expect(rentalPercent(10), '10%');
      expect(
        rentalCancelPolicy(const [], RentalCancelUnit.day),
        'Free cancellation',
      );
      expect(
        rentalCancelPolicy(const [
          RentalCancelStep(unitsBefore: 0, percent: 2),
          RentalCancelStep(unitsBefore: 1, percent: 1),
        ], RentalCancelUnit.hour),
        '1+ hour before: 1% · In the last hour: 2%',
      );
      expect(
        rentalCancelMoneyLine(
          const RentalCancelQuote(
            unitsBefore: 0,
            unit: RentalCancelUnit.day,
            percent: 2,
            charge: 100,
            paid: 5000,
            refund: 4900,
          ),
          RentalAudience.customer,
        ),
        'Cancelling now, on the start day, keeps ${rupees(100)} (2%) as the '
        'cancellation charge. ${rupees(4900)} of the ${rupees(5000)} you paid '
        'comes back.',
      );
      expect(
        rentalCancelMoneyLine(
          const RentalCancelQuote(
            unitsBefore: 9,
            unit: RentalCancelUnit.day,
            percent: 0,
            charge: 0,
            paid: 5000,
            refund: 5000,
          ),
          RentalAudience.customer,
        ),
        'No cancellation charge now: all ${rupees(5000)} you paid comes back.',
      );
      expect(
        rentalCancelMoneyLine(
          const RentalCancelQuote(
            unitsBefore: 1,
            unit: RentalCancelUnit.day,
            percent: 0,
            charge: 0,
            paid: 0,
            refund: 0,
          ),
          RentalAudience.customer,
        ),
        isNull,
        reason: 'nothing paid, nothing to say',
      );
    });

    test('the server order reads with its charge, refund and choices', () {
      final order = RentalOrderModel.fromJson({
        'id': 'o1',
        'customerName': 'Rahul',
        'quantity': 250,
        'startDate': '2026-11-11T00:00:00Z',
        'endDate': '2026-11-12T23:59:00Z',
        'deliveryAddress': 'Hall',
        'status': 'Cancelled',
        'statusName': 'Cancelled',
        'statusTone': 'waiting',
        'isOut': false,
        'paymentStatus': 'RefundDue',
        'cancelSteps': [
          {'unitsBefore': 0, 'percent': 2},
          {'unitsBefore': 5, 'percent': 0.5},
        ],
        'cancelUnit': 'Day',
        'cancelledBy': 'Customer',
        'cancellationCharge': 100,
        'refundOwed': 4900,
        'refundMode': 'Online',
        'refundModeName': 'Online',
        'refundModeText': 'in 1 to 5 working days',
        'canChooseRefundMode': true,
        'refundModes': [
          {'code': 'Online', 'name': 'Online', 'text': 'Zuno sends it'},
          {
            'code': 'InHand',
            'name': 'In hand',
            'text': 'You give it back',
            'disabledReason': null,
          },
        ],
      }).toEntity();

      expect(order.cancelledByCustomer, isTrue);
      expect(order.cancellationCharge, 100);
      expect(order.refundOwed, 4900);
      expect(order.cancelSteps.map((s) => s.percent), [2, 0.5]);
      expect(order.refundModes.map((m) => m.code), ['Online', 'InHand']);
      expect(rentalMoneyLine(order), 'Refund due ${rupees(4900)}');

      final quote = RentalCancelQuoteModel.fromJson({
        'unitsBefore': 3,
        'unit': 'Day',
        'percent': 1,
        'charge': 50,
        'paid': 5000,
        'refund': 4950,
      }).toEntity();
      expect(quote.refund, 4950);
    });
  });

  group('Rating a rental', () {
    final returned = _order(
      'o1',
      'Returned',
      amount: 3600,
      paid: 3600,
      canRate: true,
    );

    Future<(_FakeCustomerRepository, _FakeCustomerGateway)> openRental(
      WidgetTester tester,
      RentalOrder order, {
      RentalAudience audience = RentalAudience.customer,
      void Function(_FakeCustomerRepository repository)? setUp,
    }) async {
      final (repository, gateway, _) = await _pump(
        tester,
        RentalOrderDetailScreen(order: order, audience: audience),
        setUp: setUp,
        setUpGateway: (gateway) => gateway.list[0] = order,
      );
      return (repository, gateway);
    }

    Future<void> openDialog(WidgetTester tester) async {
      await tester.ensureVisible(find.byKey(const ValueKey('rate-rental')));
      await tester.tap(find.byKey(const ValueKey('rate-rental')));
      await tester.pumpAndSettle();
    }

    testWidgets('"Rate this rental" shows when the server allows it', (
      tester,
    ) async {
      await openRental(tester, returned);
      expect(find.text('Rate this rental'), findsOneWidget);
    });

    testWidgets('no rate button on a rental that cannot be rated yet', (
      tester,
    ) async {
      await openRental(tester, _order('o1', 'OnRent'));
      expect(find.text('Rate this rental'), findsNothing);
      expect(find.byKey(const ValueKey('rental-my-rating')), findsNothing);
    });

    testWidgets('a star is required before submitting', (tester) async {
      final (repository, _) = await openRental(tester, returned);
      await openDialog(tester);

      final submit = find.byKey(const ValueKey('rating-submit'));
      expect(tester.widget<FilledButton>(submit).onPressed, isNull);
      expect(find.text('Tap a star to rate.'), findsOneWidget);
      await tester.tap(submit);
      await tester.pumpAndSettle();
      expect(repository.ratings, isEmpty);

      await tester.tap(find.byKey(const ValueKey('rating-star-3')));
      await tester.pump();
      expect(tester.widget<FilledButton>(submit).onPressed, isNotNull);
    });

    testWidgets('submitting sends the stars and comment, then shows them', (
      tester,
    ) async {
      final (repository, gateway) = await openRental(tester, returned);
      // The server keeps the rating; the reload brings the rated order back.
      repository.onRate = (id, score, comment) => gateway.list[0] = _order(
        id,
        'Returned',
        amount: 3600,
        paid: 3600,
        myRating: score,
        myRatingComment: comment,
      );

      await openDialog(tester);
      await tester.tap(find.byKey(const ValueKey('rating-star-4')));
      await tester.enterText(
        find.byKey(const ValueKey('rating-comment')),
        '  Clean chairs, on time.  ',
      );
      await tester.tap(find.byKey(const ValueKey('rating-submit')));
      await tester.pumpAndSettle();

      expect(repository.ratings, ['o1:4:Clean chairs, on time.']);
      expect(find.text('Thanks — your rating is saved.'), findsOneWidget);
      final mine = find.byKey(const ValueKey('rental-my-rating'));
      expect(mine, findsOneWidget);
      expect(
        find.descendant(of: mine, matching: find.text('You rated ')),
        findsOneWidget,
      );
      expect(
        find.descendant(of: mine, matching: find.text('4')),
        findsOneWidget,
      );
      expect(find.text('Clean chairs, on time.'), findsOneWidget);
      expect(find.text('Rate this rental'), findsNothing);
    });

    testWidgets('an empty comment is sent as none', (tester) async {
      final (repository, _) = await openRental(tester, returned);
      await openDialog(tester);
      await tester.tap(find.byKey(const ValueKey('rating-star-5')));
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('rating-submit')));
      await tester.pumpAndSettle();

      expect(repository.ratings, ['o1:5:']);
    });

    testWidgets('the server refusing shows its words and keeps the button', (
      tester,
    ) async {
      final (repository, _) = await openRental(
        tester,
        returned,
        setUp: (r) => r.onRate = (_, _, _) => throw const ServerAppException(
          'You have already rated this rental.',
        ),
      );
      await openDialog(tester);
      await tester.tap(find.byKey(const ValueKey('rating-star-2')));
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('rating-submit')));
      await tester.pumpAndSettle();

      expect(repository.ratings, ['o1:2:']);
      expect(find.text('You have already rated this rental.'), findsOneWidget);
      expect(find.text('Rate this rental'), findsOneWidget);
    });

    testWidgets('closing the dialog sends nothing', (tester) async {
      final (repository, _) = await openRental(tester, returned);
      await openDialog(tester);
      await tester.tap(find.byKey(const ValueKey('rating-star-5')));
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();

      expect(repository.ratings, isEmpty);
    });

    testWidgets('an already rated rental shows the stars, not the button', (
      tester,
    ) async {
      await openRental(
        tester,
        _order(
          'o1',
          'Returned',
          amount: 3600,
          paid: 3600,
          myRating: 5,
          myRatingComment: 'Great',
        ),
      );
      expect(find.byKey(const ValueKey('rental-my-rating')), findsOneWidget);
      expect(find.text('Great'), findsOneWidget);
      expect(find.text('Rate this rental'), findsNothing);
    });

    testWidgets('the business sees what the customer rated', (tester) async {
      await openRental(
        tester,
        _order(
          'o1',
          'Returned',
          amount: 3600,
          paid: 3600,
          customerRating: 3,
          customerRatingComment: 'One chair was broken.',
        ),
        audience: RentalAudience.business,
      );
      final given = find.byKey(const ValueKey('rental-customer-rating'));
      expect(given, findsOneWidget);
      expect(
        find.descendant(of: given, matching: find.text('Customer rated ')),
        findsOneWidget,
      );
      expect(
        find.descendant(of: given, matching: find.text('3')),
        findsOneWidget,
      );
      expect(find.text('One chair was broken.'), findsOneWidget);
      expect(find.text('Rate this rental'), findsNothing);
    });

    testWidgets('the business sees nothing before the customer rates', (
      tester,
    ) async {
      await openRental(tester, returned, audience: RentalAudience.business);
      expect(
        find.byKey(const ValueKey('rental-customer-rating')),
        findsNothing,
      );
      expect(find.text('Rate this rental'), findsNothing);
    });
  });

  group('Item stars', () {
    testWidgets('a card with too few ratings says New, never 0.0', (
      tester,
    ) async {
      await _pump(tester, const RentalHomeTab());
      final card = find.byType(RentalItemCard).first;
      expect(
        find.descendant(of: card, matching: find.text('New')),
        findsOneWidget,
      );
      expect(find.textContaining('0.0'), findsNothing);
    });

    testWidgets('a rated card shows its stars with one decimal', (
      tester,
    ) async {
      const rated = RentalCard(
        id: 'rated',
        name: 'Plastic chair',
        categoryName: 'Furniture',
        priceType: 'Daily',
        price: 12,
        unitSuffix: '/day',
        businessName: 'Joy Rentals',
        rating: StarRating(average: 4.56, count: 12),
      );
      await _pump(
        tester,
        SizedBox(
          width: 200,
          child: RentalItemCard(card: rated, onTap: () {}),
        ),
      );
      expect(find.text('4.6 (12)'), findsOneWidget);
    });

    testWidgets('the item page shows the item stars', (tester) async {
      await _pump(
        tester,
        const RentalItemScreen(itemId: 'chairs'),
        setUp: (r) => r.itemRating = const StarRating(average: 4.8, count: 6),
      );
      final line = find.byKey(const ValueKey('rental-item-rating'));
      expect(
        find.descendant(of: line, matching: find.text('4.8 (6)')),
        findsOneWidget,
      );
    });

    test(
      'the server card and item read their stars; old JSON reads as new',
      () {
        final card = RentalCardModel.fromJson({
          'id': 'c1',
          'name': 'Chair',
          'categoryName': 'Furniture',
          'priceType': 'Daily',
          'price': 12,
          'ratingAverage': 4.5,
          'ratingCount': 7,
        }).toEntity();
        expect(card.rating.average, 4.5);
        expect(card.rating.count, 7);

        final old = RentalCardModel.fromJson({
          'id': 'c1',
          'name': 'Chair',
          'categoryName': 'Furniture',
          'priceType': 'Daily',
          'price': 12,
        }).toEntity();
        expect(old.rating.average, isNull);
        expect(old.rating.count, 0);

        Map<String, dynamic> item([Map<String, dynamic> extra = const {}]) => {
          'id': 'i1',
          'rentalCategoryId': 'cat',
          'rentalCategoryName': 'Furniture',
          'name': 'Chair',
          'priceType': 'Daily',
          'price': 12,
          'quantityOwned': 10,
          'isAvailable': true,
          ...extra,
        };
        final fewRatings = RentalItemModel.fromJson(
          item({'ratingAverage': null, 'ratingCount': 2}),
        ).toEntity();
        expect(fewRatings.rating.average, isNull);
        expect(fewRatings.rating.count, 2);
        expect(RentalItemModel.fromJson(item()).toEntity().rating.count, 0);
      },
    );

    test('the server order reads its rating; old JSON reads as unrated', () {
      Map<String, dynamic> order([Map<String, dynamic> extra = const {}]) => {
        'id': 'o1',
        'customerName': 'Rahul',
        'quantity': 250,
        'startDate': '2026-11-11T00:00:00Z',
        'endDate': '2026-11-12T23:59:00Z',
        'deliveryAddress': 'Hall',
        'status': 'Returned',
        'statusName': 'Returned',
        'statusTone': 'success',
        'isOut': false,
        ...extra,
      };

      final rated = RentalOrderModel.fromJson(
        order({
          'canRate': false,
          'myRating': 4,
          'myRatingComment': 'Good',
          'customerRating': 4,
          'customerRatingComment': 'Good',
        }),
      ).toEntity();
      expect(rated.canRate, isFalse);
      expect(rated.myRating, 4);
      expect(rated.myRatingComment, 'Good');
      expect(rated.customerRating, 4);
      expect(rated.customerRatingComment, 'Good');

      final ready = RentalOrderModel.fromJson(
        order({'canRate': true}),
      ).toEntity();
      expect(ready.canRate, isTrue);
      expect(ready.myRating, isNull);

      final old = RentalOrderModel.fromJson(order()).toEntity();
      expect(old.canRate, isFalse);
      expect(old.myRating, isNull);
      expect(old.customerRating, isNull);
    });
  });
}
