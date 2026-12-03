import 'dart:async';
import 'dart:convert';

import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/core/utils/formatting.dart';
import 'package:zuno/features/business_owner/domain/entities/business_service.dart';
import 'package:zuno/features/business_owner/domain/entities/business_profile.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_profile_notifier.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_services_notifier.dart';
import 'package:zuno/features/catalog/domain/entities/app_options.dart';
import 'package:zuno/features/catalog/domain/entities/district.dart';
import 'package:zuno/features/catalog/domain/entities/location_state.dart';
import 'package:zuno/features/catalog/presentation/providers/catalog_providers.dart';
import 'package:zuno/features/marketplace/domain/entities/marketplace_post.dart';
import 'package:zuno/features/marketplace/domain/marketplace_repository.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_order_providers.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_providers.dart';
import 'package:zuno/features/marketplace/presentation/screens/admin_marketplace_categories_screen.dart';
import 'package:zuno/features/marketplace/presentation/screens/business_marketplace_tab.dart';
import 'package:zuno/features/marketplace/presentation/screens/business_marketplace_orders_tab.dart';
import 'package:zuno/features/marketplace/presentation/screens/marketplace_stock_screen.dart';
import 'package:zuno/features/marketplace/presentation/screens/marketplace_variants_screen.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_dashboard_tiles.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_post_form_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_post_lines.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_quick_post_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_business_place.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_media_slots.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/features/rental/presentation/screens/business_catalog_tab.dart';
import 'package:zuno/shared/widgets/counted_tab_label.dart';
import 'package:zuno/shared/widgets/stat_tile.dart';
import 'package:zuno/shared/widgets/stock_figure_row.dart';

import 'package:zuno/features/business_plan/domain/business_plan.dart';

import '../business_plan/business_plan_fakes.dart';
import 'marketplace_order_fakes.dart';

const _products = MarketplaceCategory(
  id: 'cat-products',
  tracksStock: true,
  name: 'Products',
  shortName: 'Products',
  description: 'Sarees, shirts, toys',
  slug: 'products',
  iconName: 'shopping_bag_outlined',
  kind: MarketplacePostKind.listing,
  tradeMode: MarketplaceTradeMode.retailOnly,
  displayOrder: 1,
  isActive: true,
  subCategories: [
    MarketplaceSubCategory(
      id: 's-sarees',
      name: 'Sarees',
      slug: 'sarees',
      displayOrder: 1,
      isActive: true,
    ),
    MarketplaceSubCategory(
      id: 's-vehicles',
      name: 'Vehicles',
      slug: 'vehicles',
      displayOrder: 2,
      isActive: true,
    ),
    MarketplaceSubCategory(
      id: 's-clothing',
      name: 'Clothing',
      slug: 'clothing',
      displayOrder: 3,
      isActive: true,
    ),
  ],
  fields: [
    MarketplaceCategoryField(
      id: 'f-condition',
      key: 'condition',
      label: 'Condition',
      fieldType: MarketplaceFieldType.select,
      options: ['New', 'Used'],
      isRequired: false,
      displayOrder: 1,
      isActive: true,
    ),
    MarketplaceCategoryField(
      id: 'f-km',
      subCategoryId: 's-vehicles',
      key: 'km_driven',
      label: 'KM driven',
      fieldType: MarketplaceFieldType.number,
      options: [],
      unit: 'km',
      isRequired: true,
      displayOrder: 2,
      isActive: true,
    ),
    MarketplaceCategoryField(
      id: 'f-fuel',
      subCategoryId: 's-vehicles',
      key: 'fuel',
      label: 'Fuel',
      fieldType: MarketplaceFieldType.select,
      options: ['Petrol', 'Diesel'],
      isRequired: true,
      displayOrder: 3,
      isActive: true,
    ),
    MarketplaceCategoryField(
      id: 'f-year',
      subCategoryId: 's-vehicles',
      key: 'model_year',
      label: 'Model year',
      fieldType: MarketplaceFieldType.number,
      options: [],
      isRequired: true,
      displayOrder: 1,
      isActive: true,
    ),
  ],
);

const _b2b = MarketplaceCategory(
  id: 'cat-b2b',
  name: 'B2B Wholesale',
  shortName: 'B2B',
  description: 'Banana, coconut, chicken in bulk',
  slug: 'b2b-wholesale',
  iconName: 'agriculture_outlined',
  kind: MarketplacePostKind.listing,
  tradeMode: MarketplaceTradeMode.wholesaleOnly,
  displayOrder: 2,
  isActive: true,
  subCategories: [
    MarketplaceSubCategory(
      id: 's-fruits',
      name: 'Fruits',
      slug: 'fruits',
      displayOrder: 1,
      isActive: true,
    ),
  ],
  fields: [],
);

const _food = MarketplaceCategory(
  id: 'cat-food',
  name: 'Nearby food',
  shortName: 'Food',
  slug: 'nearby-food',
  iconName: 'restaurant_outlined',
  kind: MarketplacePostKind.foodOffer,
  tradeMode: MarketplaceTradeMode.retailOnly,
  displayOrder: 3,
  isActive: true,
  subCategories: [
    MarketplaceSubCategory(
      id: 's-biryani',
      name: 'Biryani & meals',
      slug: 'biryani-meals',
      displayOrder: 1,
      isActive: true,
    ),
  ],
  fields: [],
);

const _ads = MarketplaceCategory(
  id: 'cat-ads',
  name: 'Advertisements',
  shortName: 'Ads',
  slug: 'advertisements',
  iconName: 'campaign_outlined',
  kind: MarketplacePostKind.advertisement,
  tradeMode: MarketplaceTradeMode.retailOnly,
  displayOrder: 4,
  isActive: true,
  subCategories: [
    MarketplaceSubCategory(
      id: 's-cricket',
      name: 'Cricket tournament',
      slug: 'cricket-tournament',
      displayOrder: 1,
      isActive: true,
    ),
  ],
  fields: [],
);

const _options = MarketplaceOptions(
  kinds: [
    MarketplaceOption(code: 'Listing', name: 'Listing'),
    MarketplaceOption(code: 'FoodOffer', name: 'Food offer'),
    MarketplaceOption(code: 'Advertisement', name: 'Advertisement'),
  ],
  statuses: [
    MarketplaceOption(code: 'Active', name: 'Active', tone: 'success'),
    MarketplaceOption(code: 'Paused', name: 'On hold', tone: 'waiting'),
    MarketplaceOption(code: 'Expired', name: 'Expired', tone: 'danger'),
    MarketplaceOption(code: 'Closed', name: 'Closed', tone: 'progress'),
    MarketplaceOption(code: 'Sold', name: 'Sold', tone: 'success'),
  ],
  conditions: [
    MarketplaceOption(
      code: 'New',
      name: 'New',
      detail: 'Brand new — keep a stock count',
    ),
    MarketplaceOption(
      code: 'Used',
      name: 'Used',
      detail: 'One piece — mark it sold when it goes',
    ),
  ],
  tradeModes: [
    MarketplaceOption(code: 'RetailOnly', name: 'Retail only'),
    MarketplaceOption(code: 'WholesaleOnly', name: 'Wholesale only (B2B)'),
    MarketplaceOption(code: 'Either', name: 'Either'),
  ],
  imageSlots: 3,
  maxFoodOfferHours: 24,
  maxAdDays: 60,
  orderStatuses: testOrderStatuses,
  b2bRequestStatuses: testB2BStatuses,
  paymentMethods: testPaymentMethods,
  couriers: testCouriers,
);

const _kanyakumari = District(
  id: 'd-kk',
  name: 'Kanyakumari',
  stateId: 's-tn',
  stateName: 'Tamil Nadu',
);

MarketplacePost _post({
  String id = 'p-1',
  String title = 'Swift VXi 2019',
  String kind = MarketplacePostKind.listing,
  String status = MarketplacePostStatus.active,
  String categoryId = 'cat-products',
  String categoryName = 'Products',
  String? subCategoryId = 's-vehicles',
  String? subCategoryName = 'Vehicles',
  double? price = 420000,
  double? originalPrice,
  String? priceUnit,
  int? quantity,
  int? minOrder,
  String tradeType = MarketplaceTradeType.retail,
  DateTime? startsAt,
  DateTime? endsAt,
  Map<String, String> attributes = const {
    'model_year': '2019',
    'km_driven': '48000',
    'fuel': 'Petrol',
  },
  String? condition,
  bool isOutOfStock = false,
  bool canUpdateStock = false,
  int? packQuantity,
  List<MarketplaceVariant> variants = const [],
  List<MarketplacePostAction> actions = const [
    MarketplacePostAction(
      toStatus: 'Paused',
      name: 'Pause',
      needsConfirm: false,
    ),
    MarketplacePostAction(
      toStatus: 'Closed',
      name: 'Close (sold / done)',
      needsConfirm: true,
    ),
  ],
}) => MarketplacePost(
  id: id,
  condition: condition,
  isOutOfStock: isOutOfStock,
  canUpdateStock: canUpdateStock,
  packQuantity: packQuantity,
  variants: variants,
  categoryId: categoryId,
  categoryName: categoryName,
  subCategoryId: subCategoryId,
  subCategoryName: subCategoryName,
  kind: kind,
  status: status,
  title: title,
  price: price,
  originalPrice: originalPrice,
  priceUnit: priceUnit,
  quantity: quantity,
  minOrderQuantity: minOrder,
  tradeType: tradeType,
  startsAt: startsAt,
  endsAt: endsAt,
  districtId: 'd-kk',
  districtName: 'Kanyakumari',
  stateId: 's-tn',
  stateName: 'Tamil Nadu',
  area: 'Marthandam',
  attributes: attributes,
  imageUrls: const {},
  actions: actions,
);

/// Answers like the Marketplace server, remembering what was sent.
class _FakeMarketplaceRepository implements MarketplaceRepository {
  _FakeMarketplaceRepository({
    this.posts = const [],
    this.categories = const [_products, _b2b, _food, _ads],
  });

  List<MarketplacePost> posts;
  List<MarketplaceCategory> categories;
  Object? failList;
  Object? failSummary;
  Object? failCreate;

  final created = <MarketplacePostInput>[];
  final updated = <(String, MarketplacePostInput)>[];
  final statusChanges = <(String, String)>[];
  final stockChanges = <(String, int)>[];
  final stockVariantIds = <String?>[];
  final replacedVariants = <(String, List<MarketplaceVariant>)>[];
  final deleted = <String>[];
  final uploads = <(String, int)>[];

  /// Photo slots whose upload fails, as on a dropped connection.
  Set<int> failUploadSlots = {};
  final variantUploads = <(String, int)>[];
  final savedCategories = <MarketplaceCategoryInput>[];
  final savedSubCategories = <(String, MarketplaceSubCategoryInput)>[];
  int syncs = 0;

  @override
  Future<List<MarketplaceCategory>> getCategories() async =>
      categories.where((c) => c.isActive).toList();

  @override
  Future<List<MarketplaceCategory>> getAllCategories() async => categories;

  @override
  Future<MarketplaceOptions> getOptions() async => _options;

  @override
  Future<MarketplaceSummary> getSummary() async {
    if (failSummary case final error?) throw error;
    return MarketplaceSummary(
      active: posts
          .where((p) => p.status == MarketplacePostStatus.active)
          .length,
      paused: posts.where((p) => p.status == 'Paused').length,
      // Products Live, item by item as the server counts: each live product's colours / sizes on
      // sale, or one.
      liveItems: posts
          .where(
            (p) => p.status == MarketplacePostStatus.active && _isProduct(p),
          )
          .fold<int>(0, (sum, p) {
            final onSale = p.variants.where((v) => v.isActive).length;
            return sum + (onSale == 0 ? 1 : onSale);
          }),
      // Item by item, as the server counts: a paused product's every colour / size (one for a
      // post with none) and each one switched off on a live product — products only.
      inactive: posts.fold<int>(
        0,
        (sum, p) =>
            sum +
            (!_isProduct(p)
                ? 0
                : p.status == MarketplacePostStatus.paused
                ? (p.variants.isEmpty ? 1 : p.variants.length)
                : p.status == MarketplacePostStatus.active
                ? p.variants.where((v) => !v.isActive).length
                : 0),
      ),
      liveWholesale: _live.where((p) => p.isWholesale).length,
      inactiveWholesale: posts
          .where(
            (p) => p.isWholesale && p.status == MarketplacePostStatus.paused,
          )
          .length,
      inactiveFood: posts
          .where(
            (p) =>
                p.kind == MarketplacePostKind.foodOffer &&
                (p.status == MarketplacePostStatus.paused || _expiredFood(p)),
          )
          .length,
      inactiveAds: posts
          .where(
            (p) =>
                p.kind == MarketplacePostKind.advertisement &&
                p.status == MarketplacePostStatus.paused,
          )
          .length,
      liveFood: _live
          .where((p) => p.kind == MarketplacePostKind.foodOffer)
          .length,
      liveAds: _live
          .where((p) => p.kind == MarketplacePostKind.advertisement)
          .length,
      foodPortionsLeft: _live
          .where((p) => p.kind == MarketplacePostKind.foodOffer)
          .fold<int>(0, (sum, p) => sum + (p.quantity ?? 0)),
      expiredAds: posts
          .where(
            (p) =>
                p.kind == MarketplacePostKind.advertisement &&
                p.status == MarketplacePostStatus.expired,
          )
          .length,
      expired: posts.where((p) => p.status == 'Expired').length,
      closed: posts
          .where((p) => p.status == MarketplacePostStatus.closed)
          .length,
      sold: posts.where((p) => p.status == MarketplacePostStatus.sold).length,
      categories: [
        for (final id in {for (final p in posts) p.categoryId})
          MarketplaceCategoryCount(
            categoryId: id,
            active: _countOf(id, MarketplacePostStatus.active),
            paused: _countOf(id, MarketplacePostStatus.paused),
            expired: _countOf(id, MarketplacePostStatus.expired),
            closed: _countOf(id, MarketplacePostStatus.closed),
            sold: _countOf(id, MarketplacePostStatus.sold),
          ),
      ],
    );
  }

  Iterable<MarketplacePost> get _live =>
      posts.where((p) => p.status == MarketplacePostStatus.active);

  static bool _isProduct(MarketplacePost p) =>
      p.kind == MarketplacePostKind.listing && !p.isWholesale;

  static bool _expiredFood(MarketplacePost p) =>
      p.kind == MarketplacePostKind.foodOffer &&
      p.status == MarketplacePostStatus.expired;

  int _countOf(String categoryId, String status) => posts
      .where((p) => p.categoryId == categoryId && p.status == status)
      .length;

  @override
  Future<List<MarketplacePost>> getMyPosts({
    String? categoryId,
    String? status,
    String? kind,
    bool keepsStock = false,
    bool inactive = false,
    bool wholesale = false,
    bool products = false,
  }) async {
    if (failList case final error?) throw error;
    return posts
        .where((p) => !wholesale || p.isWholesale)
        .where((p) => kind == null || p.kind == kind)
        .where((p) => !products || _isProduct(p))
        .where(
          (p) =>
              !inactive ||
              p.status == MarketplacePostStatus.paused ||
              p.variants.any((v) => !v.isActive) ||
              _expiredFood(p),
        )
        .where((p) => !keepsStock || (p.keepsStock && p.canUpdateStock))
        .where((p) => categoryId == null || p.categoryId == categoryId)
        .where((p) => status == null || p.status == status)
        .toList();
  }

  @override
  Future<MarketplacePost> create(MarketplacePostInput input) async {
    if (failCreate case final error?) throw error;
    created.add(input);
    return _post(id: 'new', title: input.title);
  }

  @override
  Future<MarketplacePost> update(String id, MarketplacePostInput input) async {
    updated.add((id, input));
    return _post(id: id, title: input.title);
  }

  @override
  Future<MarketplacePost> changeStatus(String id, String status) async {
    statusChanges.add((id, status));
    return _post(id: id, status: status);
  }

  @override
  Future<MarketplacePost> updateStock(
    String id,
    int quantity, {
    String? variantId,
  }) async {
    stockChanges.add((id, quantity));
    stockVariantIds.add(variantId);
    return _post(id: id, quantity: quantity);
  }

  @override
  Future<MarketplacePost> replaceVariants(
    String id,
    List<MarketplaceVariant> variants,
  ) async {
    replacedVariants.add((id, variants));
    // As the server answers: the colours and sizes saved, a new one with its id.
    return _post(
      id: id,
      condition: MarketplaceItemCondition.newItem,
      canUpdateStock: true,
      variants: [
        for (final (i, v) in variants.indexed)
          MarketplaceVariant(
            id: v.id ?? 'v-new-$i',
            colour: v.colour,
            size: v.size,
            price: v.price,
            stock: v.stock,
            isActive: v.isActive,
            customDetails: v.customDetails,
            imageUrls: v.imageUrls,
          ),
      ],
    );
  }

  @override
  Future<void> delete(String id) async => deleted.add(id);

  @override
  Future<MarketplacePost> uploadImage(
    String id,
    int slot,
    Uint8List bytes, {
    String? variantId,
  }) async {
    if (variantId != null) {
      variantUploads.add((variantId, slot));
      return _post(id: id);
    }
    if (failUploadSlots.contains(slot)) {
      throw const NetworkAppException('Upload failed');
    }
    uploads.add((id, slot));
    return _post(id: id);
  }

  @override
  Future<MarketplacePost> removeImage(
    String id,
    int slot, {
    String? variantId,
  }) async => _post(id: id);

  @override
  Future<MarketplaceBusiness> syncProfile() async {
    syncs++;
    return const MarketplaceBusiness(
      name: 'shajil',
      isVerified: true,
      isKnown: true,
    );
  }

  @override
  Future<MarketplaceCategory> createCategory(
    MarketplaceCategoryInput input,
  ) async {
    savedCategories.add(input);
    return _products;
  }

  @override
  Future<MarketplaceCategory> updateCategory(
    String id,
    MarketplaceCategoryInput input,
  ) async {
    savedCategories.add(input);
    return _products;
  }

  @override
  Future<MarketplaceCategory> createSubCategory(
    String categoryId,
    MarketplaceSubCategoryInput input,
  ) async {
    savedSubCategories.add((categoryId, input));
    return _products;
  }

  @override
  Future<MarketplaceCategory> updateSubCategory(
    String categoryId,
    String subId,
    MarketplaceSubCategoryInput input,
  ) async {
    savedSubCategories.add((categoryId, input));
    return _products;
  }

  @override
  Future<MarketplaceCategory> createField(
    String categoryId,
    MarketplaceFieldInput input,
  ) async => _products;

  @override
  Future<MarketplaceCategory> updateField(
    String categoryId,
    String fieldId,
    MarketplaceFieldInput input,
  ) async => _products;
}

/// The signed-in business — no address unless a test gives one.
const _profile = BusinessProfile(
  id: 'b-1',
  businessName: 'shajil shajil',
  verificationStatus: 'Verified',
);

class _Profile extends BusinessProfileNotifier {
  _Profile(this.profile);

  final BusinessProfile profile;

  @override
  Future<BusinessProfile> build() async => profile;
}

class _NoServices extends BusinessServicesNotifier {
  @override
  Future<List<BusinessService>> build() async => const [];
}

Future<_FakeMarketplaceRepository> _pump(
  WidgetTester tester,
  Widget child, {
  _FakeMarketplaceRepository? repository,
  FakeMarketplaceOrderRepository? orders,
  BusinessProfile profile = _profile,
  District? businessDistrict = _kanyakumari,
  Future<District?> Function()? businessDistrictLookup,
  BusinessPlan? businessPlan,
}) async {
  // A tall phone, so a long form needs no scrolling to reach a field.
  tester.view.physicalSize = const Size(1080, 4000);
  tester.view.devicePixelRatio = 2.5;
  addTearDown(tester.view.reset);
  final repo = repository ?? _FakeMarketplaceRepository();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        marketplaceRepositoryProvider.overrideWithValue(repo),
        businessPlanOverride(businessPlan),
        marketplaceOrderRepositoryProvider.overrideWithValue(
          orders ?? FakeMarketplaceOrderRepository(),
        ),
        businessServicesProvider.overrideWith(_NoServices.new),
        businessProfileProvider.overrideWith(() => _Profile(profile)),
        // Where the business is: Kanyakumari unless a test says its address cannot be placed.
        marketplaceBusinessDistrictProvider.overrideWith(
          (ref) =>
              businessDistrictLookup?.call() ?? Future.value(businessDistrict),
        ),
        currentAppOptionsProvider.overrideWithValue(AppOptions.defaults),
        locationStatesProvider.overrideWith(
          (ref) async => const [LocationState(id: 's-tn', name: 'Tamil Nadu')],
        ),
        districtsForStatesProvider.overrideWith(
          (ref, csv) => Future.value(const [_kanyakumari]),
        ),
      ],
      child: MaterialApp(home: Scaffold(body: child)),
    ),
  );
  await tester.pumpAndSettle();
  return repo;
}

/// Opens the add sheet from the Marketplace tab and picks [category], then [sub] — its first
/// sub-category unless said otherwise, none when [pickSub] is false. In a category that keeps stock it
/// also picks [condition] — Used unless said otherwise, so no stock is asked.
Future<void> _openFormFor(
  WidgetTester tester,
  MarketplaceCategory category, {
  String? sub,
  bool pickSub = true,
  String condition = MarketplaceItemCondition.used,
}) async {
  await tester.tap(find.byKey(const ValueKey('marketplace-add-post')));
  await tester.pumpAndSettle();
  await _choose(tester, 'marketplace-category', category.id);
  if (pickSub && category.subCategories.isNotEmpty) {
    await _choose(
      tester,
      'marketplace-sub-category',
      sub ?? category.subCategories.first.id,
    );
  }
  if (category.tracksStock) {
    await _choose(tester, 'marketplace-condition', condition);
  }
}

/// Fills what a B2B post needs beyond a title and price: what the price is per, and a smallest order.
Future<void> _fillWholesale(WidgetTester tester) async {
  await _choose(tester, 'marketplace-price-unit', 'kg');
  await _type(tester, 'marketplace-min-order', '100');
}

Future<void> _choose(WidgetTester tester, String field, String value) async {
  await tester.ensureVisible(find.byKey(ValueKey(field)));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(ValueKey(field)));
  await tester.pumpAndSettle();
  await tester.tap(find.byKey(ValueKey('select-option-$value')));
  await tester.pumpAndSettle();
}

Future<void> _type(WidgetTester tester, String field, String text) async {
  await tester.ensureVisible(find.byKey(ValueKey(field)));
  await tester.enterText(find.byKey(ValueKey(field)), text);
}

Future<void> _save(WidgetTester tester) async {
  final save = find.byKey(const ValueKey('primary-button'));
  await tester.ensureVisible(save);
  await tester.tap(save);
  await tester.pumpAndSettle();
}

void main() {
  final now = DateTime(2026, 11, 11, 12);

  group('card lines', () {
    test('a product in a pack says so; a single piece goes unsaid', () {
      MarketplacePost saree({int? pack}) => _post(
        condition: MarketplaceItemCondition.newItem,
        quantity: 12,
        packQuantity: pack,
        canUpdateStock: true,
      );

      expect(
        marketplaceQuantityLine(saree(pack: 3)),
        'New · Pack of 3 · 12 in stock',
      );
      expect(marketplaceQuantityLine(saree(pack: 1)), 'New · 12 in stock');
      expect(marketplaceQuantityLine(saree()), 'New · 12 in stock');
    });

    test('a listing shows its price, and a unit when it has one', () {
      expect(marketplacePriceLine(_post()), rupees(420000));
      expect(
        marketplacePriceLine(_post(price: 45, priceUnit: 'kg')),
        '${rupees(45)}/kg',
      );
      expect(marketplacePriceLine(_post(price: null)), isNull);
    });

    test('a food offer shows the usual price, then the offer', () {
      final food = _post(
        kind: MarketplacePostKind.foodOffer,
        price: 99,
        originalPrice: 180,
        priceUnit: 'plate',
      );

      expect(
        marketplacePriceLine(food),
        '${rupees(180)} → ${rupees(99)}/plate',
      );
    });

    test('quantity reads by kind: portions, or wholesale terms', () {
      expect(marketplaceQuantityLine(_post()), isNull);
      expect(
        marketplaceQuantityLine(
          _post(kind: MarketplacePostKind.foodOffer, quantity: 20),
        ),
        '20 portions',
      );
      expect(
        marketplaceQuantityLine(
          _post(
            tradeType: MarketplaceTradeType.wholesale,
            minOrder: 100,
            quantity: 2000,
            priceUnit: 'kg',
          ),
        ),
        'Wholesale · min 100 kg · 2000 kg for sale',
      );
    });

    test('a food offer runs hours on one day; an advert runs dates', () {
      final food = _post(
        kind: MarketplacePostKind.foodOffer,
        startsAt: DateTime(2026, 11, 11, 20),
        endsAt: DateTime(2026, 11, 11, 22),
      );
      final ad = _post(
        kind: MarketplacePostKind.advertisement,
        startsAt: DateTime(2026, 7, 17),
        endsAt: DateTime(2026, 8, 16, 23, 59),
      );

      expect(marketplaceWindowLine(food, now: now), 'Today 20:00 – 22:00');
      expect(marketplaceWindowLine(ad, now: now), '17 Jul – 16 Aug');
      expect(marketplaceWindowLine(_post(), now: now), isNull);
    });

    test('details follow the category order, with units', () {
      expect(
        marketplaceDetailsLine(_post(), const [_products]),
        '2019 · 48000 km · Petrol',
      );
      expect(
        marketplaceDetailsLine(_post(attributes: const {}), const [_products]),
        isNull,
      );
    });

    test('before the categories load, details show as they came', () {
      expect(
        marketplaceDetailsLine(_post(), const []),
        '2019 · 48000 · Petrol',
      );
    });
  });

  group('Service | Rent | Marketplace tabs', () {
    testWidgets('Marketplace is the third tab and shows the posts', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessCatalogTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
      );

      expect(find.text('Service'), findsOneWidget);
      expect(find.text('Rent'), findsOneWidget);
      await tester.tap(find.text('Marketplace'));
      await tester.pumpAndSettle();

      expect(find.text('Swift VXi 2019'), findsOneWidget);
      expect(find.text('Add post'), findsOneWidget);
      expect(
        repo.syncs,
        1,
        reason: 'opening the list refreshes how customers see the business',
      );
    });
  });

  group('Marketplace list', () {
    testWidgets('a card shows category, place, price, status and details', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
      );

      expect(
        find.text('Products › Vehicles · Marthandam, Kanyakumari'),
        findsOneWidget,
      );
      expect(find.text(rupees(420000)), findsOneWidget);
      expect(find.text('Active'), findsOneWidget);
      expect(find.text('2019 · 48000 km · Petrol'), findsOneWidget);
    });

    testWidgets('status names come from the server table', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(status: 'Paused', actions: const [])],
        ),
      );

      expect(find.text('On hold'), findsOneWidget);
    });

    testWidgets('empty: says what to post', (tester) async {
      await _pump(tester, const BusinessMarketplaceTab());

      expect(find.text('Nothing posted yet'), findsOneWidget);
      expect(
        find.textContaining(
          'products, b2b wholesale, nearby food or advertisements',
        ),
        findsOneWidget,
        reason: 'named from the category table',
      );
    });

    testWidgets('a failed load says why and tries again', (tester) async {
      final repo = _FakeMarketplaceRepository(posts: [_post()])
        ..failList = const NetworkAppException('Marketplace is down');
      await _pump(tester, const BusinessMarketplaceTab(), repository: repo);
      expect(find.textContaining('Marketplace is down'), findsOneWidget);

      repo.failList = null;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(find.text('Swift VXi 2019'), findsOneWidget);
    });

    testWidgets(
      'a square per main category, without counts, starts a post in it',
      (tester) async {
        final handle = tester.ensureSemantics();
        await _pump(
          tester,
          const BusinessMarketplaceTab(),
          repository: _FakeMarketplaceRepository(posts: [_post()]),
        );

        // Names only: counting and filtering live on Orders › Marketplace.
        for (final c in [_products, _b2b, _food, _ads]) {
          expect(find.bySemanticsLabel(c.shortName), findsOneWidget);
        }
        expect(find.bySemanticsLabel('Products, 1'), findsNothing);

        await tester.tap(find.byKey(ValueKey('category-square-${_food.id}')));
        await tester.pumpAndSettle();

        expect(find.byType(MarketplacePostFormSheet), findsOneWidget);
        final category = find.byKey(const ValueKey('marketplace-category'));
        expect(
          find.descendant(of: category, matching: find.text(_food.name)),
          findsOneWidget,
          reason: 'the tapped category is already picked',
        );
        // Next comes its sub-category.
        expect(
          find.byKey(const ValueKey('marketplace-sub-category')),
          findsOneWidget,
        );
        handle.dispose();
      },
    );

    testWidgets('a square saves straight into its category', (tester) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());

      await tester.tap(find.byKey(ValueKey('category-square-${_b2b.id}')));
      await tester.pumpAndSettle();
      await _choose(
        tester,
        'marketplace-sub-category',
        _b2b.subCategories.first.id,
      );
      await _type(tester, 'marketplace-title', 'Nendran banana');
      await _type(tester, 'marketplace-price', '45');
      await _fillWholesale(tester);
      await _save(tester);

      expect(repo.created.single.categoryId, _b2b.id);
      expect(repo.created.single.tradeType, MarketplaceTradeType.wholesale);
    });

    testWidgets('a locked plan: a square shows the lock instead of the form', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
        businessPlan: testBusinessPlan(
          live: {ListingArea.marketplace: 1},
          locked: ListingArea.values.toSet(),
        ),
      );

      await tester.tap(find.byKey(ValueKey('category-square-${_food.id}')));
      await tester.pumpAndSettle();

      expect(find.byType(MarketplacePostFormSheet), findsNothing);
      expect(find.byKey(const ValueKey('plan-lock-sheet')), findsOneWidget);
      expect(find.text('Marketplace is locked'), findsOneWidget);
    });

    testWidgets('a home tile list has no squares — it does not add', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(status: MarketplacePostStatus.paused),
        repository: _FakeMarketplaceRepository(
          posts: [_post(status: MarketplacePostStatus.paused)],
        ),
      );

      expect(
        find.byKey(ValueKey('category-square-${_products.id}')),
        findsNothing,
      );
      expect(find.text('Swift VXi 2019'), findsOneWidget);
    });

    testWidgets('the four squares fit a 360 dp phone', (tester) async {
      await _pump(tester, const BusinessMarketplaceTab());
      tester.view.physicalSize = const Size(360, 800);
      tester.view.devicePixelRatio = 1;
      await tester.pumpAndSettle();

      for (final c in [_products, _b2b, _food, _ads]) {
        final rect = tester.getRect(
          find.byKey(ValueKey('category-square-${c.id}')),
        );
        expect(rect.right, lessThanOrEqualTo(360 - 16));
        expect(rect.height, lessThan(90));
      }
      // The two add buttons stay on the screen too, one above the other if need be.
      for (final button in ['marketplace-add-post', 'marketplace-quick-post']) {
        final rect = tester.getRect(find.byKey(ValueKey(button)));
        expect(rect.left, greaterThanOrEqualTo(0));
        expect(rect.right, lessThanOrEqualTo(360));
      }
      expect(tester.takeException(), isNull);
    });

    testWidgets(
      'a locked plan: Add post shows the lock, its reason and the cheapest plan',
      (tester) async {
        await _pump(
          tester,
          const BusinessMarketplaceTab(),
          repository: _FakeMarketplaceRepository(posts: [_post()]),
          businessPlan: testBusinessPlan(
            live: {ListingArea.service: 1},
            locked: ListingArea.values.toSet(),
          ),
        );

        // Both add buttons show it: Add post and Quick post alike.
        for (final button in [
          'marketplace-add-post',
          'marketplace-quick-post',
        ]) {
          expect(
            find.descendant(
              of: find.byKey(ValueKey(button)),
              matching: find.byIcon(Icons.lock_outline),
            ),
            findsOneWidget,
          );
        }
        await tester.tap(find.byKey(const ValueKey('marketplace-add-post')));
        await tester.pumpAndSettle();

        expect(find.byType(MarketplacePostFormSheet), findsNothing);
        expect(
          find.textContaining('The Basic plan allows 1 live listing'),
          findsOneWidget,
        );
        expect(
          find.text('All 3'),
          findsOneWidget,
          reason: 'the cheapest monthly plan with Marketplace',
        );
        expect(
          find.byKey(const ValueKey('plan-lock-see-plans')),
          findsOneWidget,
        );
      },
    );

    testWidgets('Pause is sent straight away', (tester) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Pause'));
      await tester.pumpAndSettle();

      expect(repo.statusChanges, [('p-1', 'Paused')]);
    });

    testWidgets('no menu offers Close, though the server allows it', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      expect(find.text('Pause'), findsOneWidget);
      expect(find.text('Close (sold / done)'), findsNothing);
    });

    testWidgets('Remove asks first, then takes the post off', (tester) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Remove'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Remove'));
      await tester.pumpAndSettle();

      expect(repo.deleted, ['p-1']);
    });

    testWidgets('a closed post cannot be edited', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(status: 'Closed', actions: const [])],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();

      expect(find.text('Edit'), findsNothing);
      expect(find.text('Remove'), findsOneWidget);
    });
  });

  group('Post form', () {
    testWidgets('a vehicle asks its own details, in the category order', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-vehicles');

      final year = tester.getTopLeft(
        find.byKey(const ValueKey('marketplace-field-model_year')),
      );
      final km = tester.getTopLeft(
        find.byKey(const ValueKey('marketplace-field-km_driven')),
      );
      expect(year.dy, lessThan(km.dy));
      expect(
        find.byKey(const ValueKey('marketplace-field-fuel')),
        findsOneWidget,
      );
      expect(
        find.byKey(const ValueKey('marketplace-trade-type')),
        findsNothing,
      );
      expect(find.byKey(const ValueKey('marketplace-starts-at')), findsNothing);
    });

    testWidgets('saving empty names every missing thing and sends nothing', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-vehicles');

      await _save(tester);

      expect(find.text('Product name is required.'), findsOneWidget);
      expect(find.text('KM driven is required.'), findsOneWidget);
      expect(find.text('Choose Fuel.'), findsOneWidget);
      expect(repo.created, isEmpty);
    });

    testWidgets('a vehicle is saved with its details and district', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-vehicles');

      await _type(tester, 'marketplace-title', 'Swift VXi 2019');
      await _type(tester, 'marketplace-price', '420000');
      await _type(tester, 'marketplace-field-model_year', '2019');
      await _type(tester, 'marketplace-field-km_driven', '48000');
      await _choose(tester, 'marketplace-field-fuel', 'Petrol');
      await _save(tester);

      final input = repo.created.single;
      expect(input.categoryId, 'cat-products');
      expect(input.subCategoryId, 's-vehicles');
      expect(input.price, 420000);
      expect(input.districtId, 'd-kk');
      expect(input.tradeType, MarketplaceTradeType.retail);
      expect(input.startsAt, isNull);
      expect(input.attributes, {
        'model_year': '2019',
        'km_driven': '48000',
        'fuel': 'Petrol',
      });
    });

    testWidgets('changing the category drops the details of the old one', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-vehicles');
      await _type(tester, 'marketplace-field-km_driven', '48000');

      await _choose(tester, 'marketplace-category', _b2b.id);
      await _choose(tester, 'marketplace-sub-category', 's-fruits');
      await _type(tester, 'marketplace-title', 'Nendran banana');
      await _type(tester, 'marketplace-price', '45');
      await _fillWholesale(tester);
      await _save(tester);

      expect(repo.created.single.attributes, isEmpty);
    });

    testWidgets(
      'B2B is always wholesale: no "Sell as", and the unit and smallest order are asked',
      (tester) async {
        final repo = await _pump(tester, const BusinessMarketplaceTab());
        await _openFormFor(tester, _b2b);

        expect(
          find.byKey(const ValueKey('marketplace-trade-type')),
          findsNothing,
        );
        // Plain words: what it is sold in, the price for one, the least a buyer orders, the stock.
        expect(find.text('Sold in'), findsOneWidget);
        expect(find.text('Price per unit'), findsOneWidget);
        expect(find.text('Minimum order (unit)'), findsOneWidget);
        expect(find.text('Stock available (unit, optional)'), findsOneWidget);
        await _type(tester, 'marketplace-title', 'Nendran banana');
        await _type(tester, 'marketplace-price', '45');
        await _save(tester);
        expect(find.text('Choose what it is sold in.'), findsOneWidget);
        expect(find.text('Required.'), findsOneWidget);
        expect(repo.created, isEmpty);

        await _fillWholesale(tester);
        await _type(tester, 'marketplace-quantity', '2000');
        await tester.pump();
        // The labels follow the unit, and one line says it as a buyer reads it.
        expect(find.text('Price per kg'), findsOneWidget);
        expect(find.text('Minimum order (kg)'), findsOneWidget);
        expect(
          find.text(
            '${rupees(45)} per kg · buyers order at least 100 kg · 2000 kg available',
          ),
          findsOneWidget,
        );
        await _save(tester);

        final input = repo.created.single;
        expect(input.categoryId, _b2b.id);
        expect(input.subCategoryId, 's-fruits');
        expect(input.tradeType, MarketplaceTradeType.wholesale);
        expect(input.minOrderQuantity, 100);
        expect(input.priceUnit, 'kg');
      },
    );

    testWidgets('a retail-only category never offers wholesale', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products);

      expect(
        find.byKey(const ValueKey('marketplace-trade-type')),
        findsNothing,
      );
      expect(find.byKey(const ValueKey('marketplace-min-order')), findsNothing);
      expect(
        find.text('Per (optional)'),
        findsNothing,
        reason: 'a product sells by the piece',
      );
    });

    testWidgets(
      'the sub-category is asked, and the category says what goes in it',
      (tester) async {
        final repo = await _pump(tester, const BusinessMarketplaceTab());
        await tester.tap(find.byKey(const ValueKey('marketplace-add-post')));
        await tester.pumpAndSettle();
        await tester.tap(find.byKey(const ValueKey('marketplace-category')));
        await tester.pumpAndSettle();

        expect(find.text('Sarees, shirts, toys'), findsOneWidget);
        await tester.tap(find.byKey(ValueKey('select-option-${_products.id}')));
        await tester.pumpAndSettle();
        await _save(tester);

        expect(find.text('Choose what kind it is.'), findsOneWidget);
        expect(repo.created, isEmpty);
      },
    );

    testWidgets("a sarees post is not asked a vehicle's details", (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-sarees');

      expect(
        find.byKey(const ValueKey('marketplace-field-km_driven')),
        findsNothing,
      );
      expect(
        find.byKey(const ValueKey('marketplace-field-condition')),
        findsOneWidget,
        reason: 'asked in every Products sub-category',
      );
    });

    testWidgets("changing the sub-category drops only the old one's details", (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-vehicles');
      await _choose(tester, 'marketplace-field-condition', 'Used');
      await _type(tester, 'marketplace-field-km_driven', '48000');

      await _choose(tester, 'marketplace-sub-category', 's-sarees');
      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '2400');
      await _save(tester);

      expect(repo.created.single.subCategoryId, 's-sarees');
      expect(repo.created.single.attributes, {'condition': 'Used'});
    });

    testWidgets('a food offer asks usual and offer price, portions and hours', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _food);

      expect(
        find.byKey(const ValueKey('marketplace-original-price')),
        findsOneWidget,
      );
      expect(
        find.byKey(const ValueKey('marketplace-quantity')),
        findsOneWidget,
      );
      expect(
        find.byKey(const ValueKey('marketplace-starts-at')),
        findsOneWidget,
      );
      expect(find.textContaining('Up to 24 hours'), findsOneWidget);

      await _type(tester, 'marketplace-original-price', '180');
      await _type(tester, 'marketplace-price', '180');
      await _save(tester);

      expect(find.text('Must be less than the usual price.'), findsOneWidget);
      expect(find.text('Choose when it starts.'), findsOneWidget);
      expect(find.text('Required.'), findsOneWidget);
    });

    testWidgets(
      'a food offer or advert has its own location; a product has none',
      (tester) async {
        await _pump(tester, const BusinessMarketplaceTab());
        await _openFormFor(tester, _food);
        expect(find.byKey(const ValueKey('marketplace-place')), findsOneWidget);
        expect(
          find.text('Your business address, unless you pin another place.'),
          findsOneWidget,
        );
        expect(
          find.byKey(const ValueKey('marketplace-place-pin')),
          findsOneWidget,
        );
        expect(find.textContaining('come to your shop'), findsOneWidget);
        Navigator.of(
          tester.element(find.byType(MarketplacePostFormSheet)),
        ).pop();
        await tester.pumpAndSettle();

        await _openFormFor(tester, _ads);
        expect(find.byKey(const ValueKey('marketplace-place')), findsOneWidget);
        expect(find.textContaining('framed wide (3 : 1)'), findsOneWidget);
        Navigator.of(
          tester.element(find.byType(MarketplacePostFormSheet)),
        ).pop();
        await tester.pumpAndSettle();

        await _openFormFor(tester, _products);
        expect(find.byKey(const ValueKey('marketplace-place')), findsNothing);
      },
    );

    testWidgets('the location typed on a food offer is saved as its place', (
      tester,
    ) async {
      final now = DateTime.now();
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Veg biryani',
              kind: MarketplacePostKind.foodOffer,
              categoryId: _food.id,
              categoryName: _food.name,
              subCategoryId: 's-biryani',
              subCategoryName: 'Biryani & meals',
              price: 99,
              originalPrice: 180,
              quantity: 20,
              startsAt: now.add(const Duration(hours: 1)),
              endsAt: now.add(const Duration(hours: 3)),
              attributes: const {'food_type': 'Veg'},
            ),
          ],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      await _type(tester, 'marketplace-place', 'Anna Bus Stand, Nagercoil');
      final save = find.byKey(const ValueKey('primary-button'));
      await tester.ensureVisible(save);
      await tester.tap(save);
      await tester.pumpAndSettle();

      final (_, input) = repo.updated.single;
      expect(input.area, 'Anna Bus Stand, Nagercoil');
      expect(
        input.districtId,
        _kanyakumari.id,
        reason: 'no pin: where the business is',
      );
    });

    testWidgets('an advertisement asks dates and a phone, not a price', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _ads);

      expect(find.byKey(const ValueKey('marketplace-price')), findsNothing);
      expect(find.byKey(const ValueKey('marketplace-ends-at')), findsOneWidget);
      expect(find.textContaining('Up to 60 days'), findsOneWidget);

      await _type(tester, 'marketplace-contact-phone', '12ab');
      await _save(tester);
      expect(find.text('Enter 10 to 15 digits.'), findsOneWidget);
    });

    testWidgets('the server refusing says why, in the form', (tester) async {
      final repo = _FakeMarketplaceRepository()
        ..failCreate = const ValidationAppException(
          'One or more validation errors occurred.',
          {
            'Attributes.km_driven': ['KM driven must be a number.'],
          },
        );
      await _pump(tester, const BusinessMarketplaceTab(), repository: repo);
      await _openFormFor(tester, _b2b);

      await _type(tester, 'marketplace-title', 'Nendran banana');
      await _type(tester, 'marketplace-price', '45');
      await _fillWholesale(tester);
      await _save(tester);

      expect(find.text('KM driven must be a number.'), findsOneWidget);
      expect(find.byType(MarketplacePostFormSheet), findsOneWidget);
    });

    testWidgets('editing starts from the saved post and updates it', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      expect(find.text('Edit post'), findsOneWidget);
      await _type(tester, 'marketplace-price', '400000');
      final save = find.byKey(const ValueKey('primary-button'));
      await tester.ensureVisible(save);
      await tester.tap(save);
      await tester.pumpAndSettle();

      final (id, input) = repo.updated.single;
      expect(id, 'p-1');
      expect(input.price, 400000);
      expect(input.districtId, 'd-kk');
      expect(input.attributes['fuel'], 'Petrol');
    });
  });

  group('Saving shows it worked', () {
    testWidgets(
      '"Post added." shows over the form after saving from the bottom',
      (tester) async {
        await _pump(tester, const BusinessMarketplaceTab());
        await _openFormFor(tester, _b2b);
        await _type(tester, 'marketplace-title', 'Nendran banana');
        await _type(tester, 'marketplace-price', '45');
        await _fillWholesale(tester);

        final save = find.byKey(const ValueKey('primary-button'));
        await tester.ensureVisible(save);
        await tester.tap(save);
        await tester.pump();
        await tester.pump(const Duration(milliseconds: 100));

        final banner = find.byKey(const ValueKey('marketplace-post-saved'));
        expect(banner, findsOneWidget);
        expect(
          find.descendant(of: banner, matching: find.text('Post added.')),
          findsOneWidget,
        );
        final sheetTop = tester
            .getTopLeft(find.byType(MarketplacePostFormSheet))
            .dy;
        expect(
          tester.getTopLeft(banner).dy - sheetTop,
          lessThan(60),
          reason: 'pinned to the top of the sheet',
        );

        await tester.pumpAndSettle();
        expect(find.byType(MarketplacePostFormSheet), findsNothing);
      },
    );

    testWidgets('a refused save scrolls up to the reason', (tester) async {
      final repo = _FakeMarketplaceRepository()
        ..failCreate = const UnknownAppException(
          'Your Free plan allows 1 active post. Switch one off or remove one to put up another.',
        );
      await _pump(tester, const BusinessMarketplaceTab(), repository: repo);
      await _openFormFor(tester, _b2b);
      await _type(tester, 'marketplace-title', 'Nendran banana');
      await _type(tester, 'marketplace-price', '45');
      await _fillWholesale(tester);
      await _save(tester);

      final reason = find.textContaining('Free plan allows 1 active post');
      expect(reason, findsOneWidget);
      final sheet = tester.getRect(find.byType(MarketplacePostFormSheet));
      final at = tester.getTopLeft(reason).dy;
      expect(at, greaterThanOrEqualTo(sheet.top));
      expect(at - sheet.top, lessThan(200));
    });
  });

  group('Product details like a shopping site', () {
    Future<void> fillSaree(WidgetTester tester) async {
      await _type(tester, 'marketplace-title', 'Cotton saree');
      await _type(tester, 'marketplace-price', '499');
    }

    Future<void> tap(WidgetTester tester, Finder target) async {
      await tester.ensureVisible(target);
      await tester.pumpAndSettle();
      await tester.tap(target);
      await tester.pumpAndSettle();
    }

    Future<void> openNew(WidgetTester tester) => _openFormFor(
      tester,
      _products,
      sub: 's-sarees',
      condition: MarketplaceItemCondition.newItem,
    );

    /// Opens "Add variant" (or a card's Edit) and fills what is given.
    Future<void> fillVariant(
      WidgetTester tester, {
      String? colour,
      String? size,
      String? price,
      String? stock,
    }) async {
      for (final (key, text) in [
        ('colour', colour),
        ('size', size),
        ('price', price),
        ('stock', stock),
      ]) {
        if (text != null) {
          await tester.enterText(
            find.byKey(ValueKey('marketplace-variant-$key')),
            text,
          );
        }
      }
      await tap(tester, find.byKey(const ValueKey('marketplace-variant-save')));
    }

    testWidgets('a new product shows every basic field at once', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);

      for (final label in [
        'Product name',
        'Product description (optional)',
        'Price',
        'MRP (optional)',
        'Offer (optional)',
        'Quantity',
        'Colour',
        'Size',
        'Stock',
      ]) {
        expect(find.text(label), findsWidgets, reason: label);
      }
      expect(
        find.byKey(const ValueKey('marketplace-price-unit')),
        findsNothing,
        reason: 'a product sells by the piece',
      );
      await _type(tester, 'marketplace-title', 'Cotton saree');
      await _type(tester, 'marketplace-price', '200');
      await _type(tester, 'marketplace-mrp', '350');
      await tester.pump();
      expect(
        find.descendant(
          of: find.byKey(const ValueKey('marketplace-offer')),
          matching: find.text('43'),
        ),
        findsOneWidget,
        reason: 'the offer is worked out from the MRP',
      );
      expect(
        find.descendant(
          of: find.byKey(const ValueKey('marketplace-pack-quantity')),
          matching: find.text('1'),
        ),
        findsOneWidget,
        reason: 'one piece unless the business says a pack',
      );
      await _type(tester, 'marketplace-pack-quantity', '3');
      await _type(tester, 'marketplace-stock', '500');
      await _save(tester);

      final input = repo.created.single;
      expect(
        (input.price, input.originalPrice, input.priceUnit),
        (200, 350, null),
      );
      expect(
        (input.packQuantity, input.quantity),
        (3, 500),
        reason: 'Quantity is a pack of 3; the stock is its own figure',
      );
      expect(
        input.variants,
        isEmpty,
        reason: 'no colour or size: one stock count',
      );
    });

    testWidgets(
      'after a Save, an error goes as soon as the value is put right',
      (tester) async {
        final repo = await _pump(tester, const BusinessMarketplaceTab());
        await openNew(tester);
        await _type(tester, 'marketplace-title', 'Cotton saree');
        await _type(tester, 'marketplace-mrp', '650');
        await _type(tester, 'marketplace-offer', '100');
        await _save(tester);

        expect(find.text('Between 1 and 99.'), findsOneWidget);
        expect(find.text('Required.'), findsWidgets, reason: 'stock is empty');
        expect(repo.created, isEmpty);

        // Put right — no second Save — and the errors go.
        await _type(tester, 'marketplace-offer', '44');
        await _type(tester, 'marketplace-stock', '50');
        await tester.pumpAndSettle();

        expect(find.text('Between 1 and 99.'), findsNothing);
        expect(
          find.descendant(
            of: find.byKey(const ValueKey('marketplace-stock')),
            matching: find.text('Required.'),
          ),
          findsNothing,
        );
        expect(
          find.descendant(
            of: find.byKey(const ValueKey('marketplace-price')),
            matching: find.text('364'),
          ),
          findsOneWidget,
          reason: '44% off ₹650 worked out into the price',
        );

        await _save(tester);
        expect(repo.created.single.quantity, 50);
      },
    );

    testWidgets('a colour / size: its error goes once the stock is typed', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);
      await _type(tester, 'marketplace-price', '400');
      await tap(tester, find.byKey(const ValueKey('marketplace-add-variant')));
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-colour')),
        'Green',
      );
      await tap(tester, find.byKey(const ValueKey('marketplace-variant-save')));

      final stockError = find.descendant(
        of: find.byKey(const ValueKey('marketplace-variant-stock')),
        matching: find.text('Required.'),
      );
      expect(stockError, findsOneWidget);

      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-stock')),
        '25',
      );
      await tester.pumpAndSettle();
      expect(stockError, findsNothing);
    });

    testWidgets('before any Save, typing shows no errors', (tester) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);
      await _type(tester, 'marketplace-mrp', '650');
      await _type(tester, 'marketplace-offer', '100');
      await tester.pump();

      expect(find.text('Between 1 and 99.'), findsNothing);
      expect(find.text('Required.'), findsNothing);
    });

    testWidgets('typing an offer works the price out from the MRP', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);
      await _type(tester, 'marketplace-mrp', '600');
      await _type(tester, 'marketplace-offer', '25');
      await tester.pump();

      expect(
        find.descendant(
          of: find.byKey(const ValueKey('marketplace-price')),
          matching: find.text('450'),
        ),
        findsOneWidget,
      );
    });

    testWidgets('a new post with a colour added asks before it closes: Discard '
        'posts nothing', (tester) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);
      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '499');
      await _type(tester, 'marketplace-colour', 'Red');
      await _type(tester, 'marketplace-stock', '10');
      await tap(tester, find.byKey(const ValueKey('marketplace-add-variant')));
      await fillVariant(tester, colour: 'Green', price: '449', stock: '5');
      expect(
        find.text('Green added — tap Save post to post it with the product.'),
        findsOneWidget,
        reason: 'not "saved": the colour goes up with the post',
      );

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('Post not saved yet'), findsOneWidget);
      expect(
        find.text(
          'This product and its colours / sizes are not posted yet. Save it now, '
          'or discard it?',
        ),
        findsOneWidget,
      );

      await tester.tap(find.byKey(const ValueKey('marketplace-leave-discard')));
      await tester.pumpAndSettle();
      expect(find.byType(MarketplacePostFormSheet), findsNothing);
      expect(repo.created, isEmpty);
    });

    testWidgets(
      '…or Save post right from the question posts it with its colour',
      (tester) async {
        final repo = await _pump(tester, const BusinessMarketplaceTab());
        await openNew(tester);
        await _type(tester, 'marketplace-title', 'Silk saree');
        await _type(tester, 'marketplace-price', '499');
        await _type(tester, 'marketplace-colour', 'Red');
        await _type(tester, 'marketplace-stock', '10');
        await tap(
          tester,
          find.byKey(const ValueKey('marketplace-add-variant')),
        );
        await fillVariant(tester, colour: 'Green', price: '449', stock: '5');

        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        await tester.tap(find.byKey(const ValueKey('marketplace-leave-save')));
        await tester.pumpAndSettle();

        expect(
          [for (final v in repo.created.single.variants) v.name],
          ['Red', 'Green'],
        );
        expect(find.byType(MarketplacePostFormSheet), findsNothing);
      },
    );

    testWidgets('a new post left untouched closes without asking', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      expect(find.text('Post not saved yet'), findsNothing);
      expect(find.byType(MarketplacePostFormSheet), findsNothing);
    });

    testWidgets('a colour and size typed on the form, and more added like a '
        'service items: add, edit, remove', (tester) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await openNew(tester);
      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '499');
      await _type(tester, 'marketplace-mrp', '599');
      await _type(tester, 'marketplace-colour', 'Red');
      await _type(tester, 'marketplace-size', 'M');
      await _type(tester, 'marketplace-stock', '30');

      await tap(tester, find.byKey(const ValueKey('marketplace-add-variant')));
      expect(
        find.descendant(
          of: find.byKey(const ValueKey('marketplace-variant-price')),
          matching: find.text('499'),
        ),
        findsOneWidget,
        reason: 'another one starts at the product price',
      );
      await fillVariant(tester, colour: 'Green', price: '449', stock: '25');
      expect(
        find.text('Green added — tap Save post to post it with the product.'),
        findsOneWidget,
        reason: 'said inside the form, where it can be seen',
      );
      expect(find.text('₹449 · 25 in stock · 25% off'), findsOneWidget);
      await tap(
        tester,
        find.byKey(const ValueKey('marketplace-variant-menu-0')),
      );
      await tap(tester, find.text('Edit'));
      await fillVariant(tester, stock: '26');
      await tap(tester, find.byKey(const ValueKey('marketplace-add-variant')));
      await fillVariant(tester, colour: 'Blue', price: '479', stock: '1');
      await tap(
        tester,
        find.byKey(const ValueKey('marketplace-variant-menu-1')),
      );
      await tap(tester, find.text('Remove').last);
      await tap(tester, find.widgetWithText(FilledButton, 'Remove'));
      await _save(tester);

      final input = repo.created.single;
      expect((input.price, input.quantity), (null, null));
      expect(
        [for (final v in input.variants) (v.name, v.stock, v.price)],
        [('Red · M', 30, 499.0), ('Green', 26, 449.0)],
      );
    });

    testWidgets(
      'another colour / size needs one on the form too, and none twice',
      (tester) async {
        final repo = await _pump(tester, const BusinessMarketplaceTab());
        await openNew(tester);
        await _type(tester, 'marketplace-title', 'Silk saree');
        await _type(tester, 'marketplace-price', '899');
        await _type(tester, 'marketplace-stock', '2');

        await tap(
          tester,
          find.byKey(const ValueKey('marketplace-add-variant')),
        );
        await fillVariant(tester, price: '');
        expect(find.text('Give a colour, a size, or both.'), findsOneWidget);
        expect(find.text('Enter a valid price.'), findsOneWidget);
        expect(find.text('Required.'), findsOneWidget);
        await fillVariant(tester, colour: 'Green', price: '899', stock: '1');

        await _save(tester);
        expect(repo.created, isEmpty);
        expect(
          find.text('Give this one a colour or size too.'),
          findsOneWidget,
        );

        await _type(tester, 'marketplace-colour', 'Red');
        await tap(
          tester,
          find.byKey(const ValueKey('marketplace-add-variant')),
        );
        await fillVariant(tester, colour: ' red ', price: '899', stock: '2');
        expect(
          find.text('This colour and size is already a variant.'),
          findsOneWidget,
        );
        await tester.tapAt(const Offset(10, 10));
        await tester.pumpAndSettle();
        await _save(tester);

        expect(
          [for (final v in repo.created.single.variants) v.colour],
          ['Red', 'Green'],
        );
      },
    );

    testWidgets('MRP below the price is refused; own details are sent', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-sarees');
      await _type(tester, 'marketplace-mrp', '300');
      final add = find.byKey(const ValueKey('marketplace-add-detail'));
      await tester.ensureVisible(add);
      await tester.tap(add);
      await tester.pumpAndSettle();
      await _type(tester, 'marketplace-detail-name-0', 'Leather type');
      await _type(tester, 'marketplace-detail-value-0', 'Genuine');
      await fillSaree(tester);
      await _save(tester);
      expect(repo.created, isEmpty);
      expect(find.text('Cannot be less than the price.'), findsOneWidget);

      await _type(tester, 'marketplace-mrp', '799');
      await _save(tester);

      final input = repo.created.single;
      expect(input.originalPrice, 799);
      expect(
        [for (final d in input.customDetails) (d.name, d.value)],
        [('Leather type', 'Genuine')],
      );
    });

    /// A business registered in Marthandam, Kanyakumari.
    Future<_FakeMarketplaceRepository> pumpRegistered(WidgetTester tester) =>
        _pump(
          tester,
          const BusinessMarketplaceTab(),
          profile: const BusinessProfile(
            id: 'b-1',
            businessName: 'shajil shajil',
            verificationStatus: 'Verified',
            addressLine1: '12 Main Road',
            city: 'Marthandam',
            state: 'Tamil Nadu',
            latitude: 8.3,
            longitude: 77.2,
          ),
        );

    testWidgets('a post is where the business is registered — no place asked', (
      tester,
    ) async {
      final repo = await pumpRegistered(tester);
      await _openFormFor(tester, _products, sub: 's-sarees');

      expect(find.text('Where it is'), findsNothing);
      expect(find.byKey(const ValueKey('marketplace-state')), findsNothing);
      expect(find.text('Town or area (optional)'), findsNothing);
      expect(
        find.byKey(const ValueKey('marketplace-no-business-address')),
        findsNothing,
      );
      await fillSaree(tester);
      await _save(tester);

      final input = repo.created.single;
      expect(input.districtId, 'd-kk');
      expect(input.area, 'Marthandam');
      expect((input.latitude, input.longitude), (8.3, 77.2));
      expect(input.deliversEverywhere, isTrue, reason: 'All India at first');
      expect(input.deliveryStateId, isNull);
    });

    testWidgets(
      'an address that cannot be placed: the form says so and does not save',
      (tester) async {
        final repo = await _pump(
          tester,
          const BusinessMarketplaceTab(),
          businessDistrict: null,
        );
        await _openFormFor(tester, _food);

        expect(
          find.byKey(const ValueKey('marketplace-no-business-address')),
          findsOneWidget,
        );
        expect(find.byKey(const ValueKey('marketplace-state')), findsNothing);
        await _save(tester);

        expect(repo.created, isEmpty);
      },
    );

    testWidgets(
      'a place lookup that failed is not a missing address: it offers to try again, then saves',
      (tester) async {
        var lookups = 0;
        final repo = await _pump(
          tester,
          const BusinessMarketplaceTab(),
          // Offline the first time, Kanyakumari once asked again.
          businessDistrictLookup: () async {
            lookups++;
            if (lookups == 1) throw const BusinessPlaceUncheckedException();
            return _kanyakumari;
          },
        );
        await _openFormFor(tester, _products, sub: 's-sarees');

        expect(
          find.byKey(const ValueKey('marketplace-place-unchecked')),
          findsOneWidget,
        );
        expect(
          find.byKey(const ValueKey('marketplace-no-business-address')),
          findsNothing,
          reason: 'the business has an address; it just could not be checked',
        );

        await tester.ensureVisible(
          find.byKey(const ValueKey('marketplace-place-retry')),
        );
        await tester.tap(find.byKey(const ValueKey('marketplace-place-retry')));
        await tester.pumpAndSettle();

        expect(
          find.byKey(const ValueKey('marketplace-place-unchecked')),
          findsNothing,
        );
        await fillSaree(tester);
        await _save(tester);

        expect(repo.created.single.districtId, 'd-kk');
      },
    );

    testWidgets(
      'saved while the lookup still fails: says to try again, never "add your address"',
      (tester) async {
        final repo = await _pump(
          tester,
          const BusinessMarketplaceTab(),
          businessDistrictLookup: () async =>
              throw const BusinessPlaceUncheckedException(),
        );
        await _openFormFor(tester, _products, sub: 's-sarees');
        await fillSaree(tester);
        await _save(tester);

        expect(repo.created, isEmpty);
        expect(
          find.textContaining("Couldn't check where your business is"),
          findsWidgets,
        );
        expect(find.textContaining('Add your business address'), findsNothing);
      },
    );

    testWidgets(
      'Save pressed while the place is still being worked out waits for it',
      (tester) async {
        final place = Completer<District?>();
        final repo = await _pump(
          tester,
          const BusinessMarketplaceTab(),
          businessDistrictLookup: () => place.future,
        );
        await _openFormFor(tester, _products, sub: 's-sarees');
        await fillSaree(tester);
        await _save(tester);

        expect(repo.created, isEmpty, reason: 'still waiting for the place');
        expect(find.textContaining('Add your business address'), findsNothing);

        place.complete(_kanyakumari);
        await tester.pumpAndSettle();

        expect(repo.created.single.districtId, 'd-kk');
      },
    );

    testWidgets('it can ship to one whole state', (tester) async {
      final repo = await pumpRegistered(tester);
      await _openFormFor(tester, _products, sub: 's-sarees');
      await fillSaree(tester);
      await _choose(
        tester,
        'marketplace-ships-to',
        '${MarketplaceShipsTo.state}',
      );

      expect(
        find.descendant(
          of: find.byKey(const ValueKey('marketplace-ships-state')),
          matching: find.text('Tamil Nadu'),
        ),
        findsNothing,
        reason: 'no state is picked for the business',
      );
      await _save(tester);
      expect(repo.created, isEmpty);
      expect(find.text('Choose the state it ships in.'), findsOneWidget);
      await _choose(tester, 'marketplace-ships-state', 's-tn');
      expect(
        find.byKey(const ValueKey('marketplace-delivery-districts-s-tn')),
        findsNothing,
      );
      await _save(tester);

      final input = repo.created.single;
      expect(input.deliversEverywhere, isFalse);
      expect(input.deliveryStateId, 's-tn');
      expect(input.deliveryDistrictIds, isEmpty);
    });

    testWidgets('State + districts needs at least one district', (
      tester,
    ) async {
      final repo = await pumpRegistered(tester);
      await _openFormFor(tester, _products, sub: 's-sarees');
      await fillSaree(tester);
      await _choose(
        tester,
        'marketplace-ships-to',
        '${MarketplaceShipsTo.districts}',
      );
      await _choose(tester, 'marketplace-ships-state', 's-tn');
      await _save(tester);
      expect(repo.created, isEmpty);
      expect(find.text('Choose at least one district.'), findsOneWidget);

      final field = find.byKey(
        const ValueKey('marketplace-delivery-districts-s-tn'),
      );
      await tester.ensureVisible(field);
      await tester.tap(field);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Kanyakumari').last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Done'));
      await tester.pumpAndSettle();
      await _save(tester);

      final input = repo.created.single;
      expect(input.deliversEverywhere, isFalse);
      expect(input.deliveryStateId, 's-tn');
      expect(input.deliveryDistrictIds, ['d-kk']);
    });

    testWidgets('the Stock page counts each colour / size, like Rent', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const MarketplaceStockScreen(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Cotton shirt',
              condition: MarketplaceItemCondition.newItem,
              quantity: 4,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(id: 'v-red', colour: 'Red', stock: 4),
                MarketplaceVariant(id: 'v-blue', colour: 'Blue', stock: 0),
              ],
            ),
            _post(
              id: 'p-2',
              title: 'Old bike',
              condition: MarketplaceItemCondition.used,
            ),
          ],
        ),
      );
      expect(find.text('Cotton shirt'), findsOneWidget);
      expect(
        find.text('Old bike'),
        findsNothing,
        reason: 'a used item keeps no stock',
      );
      String figure(String label) => tester
          .widget<StockFigureRow>(
            find.widgetWithText(StockFigureRow, label).first,
          )
          .value
          .toString();
      expect(
        (figure('In stock'), figure('Colours / sizes'), figure('Run out')),
        ('4', '2', '1'),
      );

      await tester.tap(find.byKey(const ValueKey('marketplace-stock-p-1')));
      await tester.pumpAndSettle();
      await tester.tap(
        find.byKey(const ValueKey('marketplace-stock-variant-1')),
      );
      await tester.pumpAndSettle();
      expect(find.text('Stock of Blue'), findsOneWidget);
      await tester.tap(find.text('+10'));
      await tester.pump();
      await tester.tap(find.byTooltip('One more'));
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('marketplace-stock-save')));
      await tester.pumpAndSettle();

      expect(repo.stockChanges, [('p-1', 11)]);
      expect(repo.stockVariantIds, ['v-blue']);
      expect(find.text('Cotton shirt · Blue: 11 in stock.'), findsOneWidget);

      await tester.tap(find.text('Orders'));
      await tester.pumpAndSettle();
      expect(find.text('No orders yet'), findsOneWidget);
    });

    testWidgets('a product with one stock count sells some and buys more', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const MarketplaceStockScreen(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 12,
              canUpdateStock: true,
            ),
          ],
        ),
      );

      await tester.tap(find.byKey(const ValueKey('marketplace-stock-p-1')));
      await tester.pumpAndSettle();
      expect(find.text('Stock you have'), findsOneWidget);
      await tester.tap(find.byTooltip('One less'));
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('marketplace-stock-save')));
      await tester.pumpAndSettle();

      expect(repo.stockChanges, [('p-1', 11)]);
      expect(repo.stockVariantIds, [null]);
      expect(find.text('Silk saree: 11 in stock.'), findsOneWidget);
    });
  });

  group('Products: stock for new, Sold for used', () {
    testWidgets('a new item asks its stock, and 0 is allowed', (tester) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(
        tester,
        _products,
        sub: 's-sarees',
        condition: MarketplaceItemCondition.newItem,
      );

      expect(find.byKey(const ValueKey('marketplace-stock')), findsOneWidget);
      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '2400');
      await _save(tester);
      expect(repo.created, isEmpty, reason: 'stock is required');
      expect(find.text('Required.'), findsOneWidget);

      await _type(tester, 'marketplace-stock', '0');
      await _save(tester);

      final input = repo.created.single;
      expect(input.condition, MarketplaceItemCondition.newItem);
      expect(input.quantity, 0);
    });

    testWidgets('a used item is one piece: no stock asked or sent', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _products, sub: 's-sarees');

      expect(find.byKey(const ValueKey('marketplace-stock')), findsNothing);
      expect(find.text('One piece — mark it sold when it goes'), findsNothing);
      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '900');
      await _save(tester);

      final input = repo.created.single;
      expect(input.condition, MarketplaceItemCondition.used);
      expect(input.quantity, isNull);
    });

    testWidgets('a new product starts as New, so its stock is asked at once', (
      tester,
    ) async {
      final repo = await _pump(tester, const BusinessMarketplaceTab());
      // By hand, not _openFormFor: that one picks a condition.
      await tester.tap(find.byKey(const ValueKey('marketplace-add-post')));
      await tester.pumpAndSettle();
      await _choose(tester, 'marketplace-category', _products.id);
      await _choose(tester, 'marketplace-sub-category', 's-sarees');

      await _type(tester, 'marketplace-title', 'Silk saree');
      await _type(tester, 'marketplace-price', '900');
      await _type(tester, 'marketplace-stock', '4');
      await _save(tester);

      final input = repo.created.single;
      expect(
        (input.condition, input.quantity),
        (MarketplaceItemCondition.newItem, 4),
      );
    });

    testWidgets('the card says New with its stock, Used as one piece', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 12,
              canUpdateStock: true,
            ),
            _post(
              id: 'p-2',
              title: 'Cotton saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 0,
              isOutOfStock: true,
              canUpdateStock: true,
            ),
            _post(
              id: 'p-3',
              title: 'Swift VXi 2019',
              condition: MarketplaceItemCondition.used,
            ),
          ],
        ),
      );

      expect(find.text('New · 12 in stock'), findsOneWidget);
      expect(find.text('New'), findsOneWidget, reason: 'the empty one');
      expect(
        find.byKey(const ValueKey('marketplace-out-of-stock')),
        findsOneWidget,
      );
      expect(find.text('Used · one piece'), findsOneWidget);
    });

    testWidgets('a product menu is Edit, Manage variants and Remove — no '
        'Update stock, Pause or Close', (tester) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              price: 2400,
              originalPrice: 3000,
              quantity: 12,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(
                  id: 'v-red',
                  colour: 'Red',
                  price: 2400,
                  stock: 12,
                ),
              ],
            ),
          ],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      for (final shown in ['Edit', 'Manage variants', 'Remove']) {
        expect(find.text(shown), findsOneWidget, reason: shown);
      }
      for (final gone in ['Update stock', 'Pause', 'Close (sold / done)']) {
        expect(find.text(gone), findsNothing, reason: gone);
      }

      await tester.tap(find.text('Manage variants'));
      await tester.pumpAndSettle();
      expect(find.byType(MarketplaceVariantsScreen), findsOneWidget);
      expect(find.text('Colours and sizes'), findsOneWidget);
      // The main product sits on its own line above the colours and sizes added under it.
      expect(find.text('Main product · Red'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('marketplace-add-variant')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-colour')),
        'Green',
      );
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-price')),
        '2200',
      );
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-stock')),
        '5',
      );
      await tester.tap(find.byKey(const ValueKey('marketplace-variant-save')));
      await tester.pumpAndSettle();

      // Saved by Save variant itself: no second Save on the screen.
      final (id, variants) = repo.replacedVariants.single;
      expect(id, 'p-1');
      expect(
        [for (final v in variants) (v.id, v.name, v.price, v.stock)],
        [('v-red', 'Red', 2400.0, 12), (null, 'Green', 2200.0, 5)],
      );
      expect(find.text('Green added — saved.'), findsOneWidget);
      expect(
        find.byKey(const ValueKey('marketplace-variants-save')),
        findsNothing,
      );
    });

    testWidgets('a colour / size can be switched Inactive, like a service', (
      tester,
    ) async {
      final post = _post(
        title: 'Silk saree',
        condition: MarketplaceItemCondition.newItem,
        price: 2400,
        quantity: 17,
        canUpdateStock: true,
        variants: const [
          MarketplaceVariant(
            id: 'v-red',
            colour: 'Red',
            price: 2400,
            stock: 12,
          ),
          MarketplaceVariant(
            id: 'v-blue',
            colour: 'Blue',
            price: 2400,
            stock: 5,
          ),
        ],
      );
      final repo = await _pump(
        tester,
        MarketplaceVariantsScreen(post: post),
        repository: _FakeMarketplaceRepository(posts: [post]),
      );

      // Blue is the first one listed: Red is the main product, on a line of its own.
      await tester.tap(
        find.byKey(const ValueKey('marketplace-variant-menu-0')),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      expect(
        tester
            .widget<SwitchListTile>(
              find.byKey(const ValueKey('marketplace-variant-active')),
            )
            .value,
        isTrue,
        reason: 'on sale until switched off',
      );
      expect(
        find.text('Inactive colours and sizes are hidden from customers.'),
        findsOneWidget,
      );
      await tester.tap(
        find.byKey(const ValueKey('marketplace-variant-active')),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const ValueKey('marketplace-variant-save')));
      await tester.pumpAndSettle();

      expect(
        find.text('Inactive · ${rupees(2400)} · 5 in stock'),
        findsOneWidget,
      );

      final (_, variants) = repo.replacedVariants.single;
      expect(
        [for (final v in variants) (v.name, v.isActive)],
        [('Red', true), ('Blue', false)],
        reason: 'the main goes back first, on sale',
      );
    });

    // The report: switching off the colours on Manage variants (the main listed among them) left
    // an active product "Out of stock". The main is now a line of its own: no switch, its stock.
    testWidgets(
      'the main product is shown with its stock and cannot be switched off',
      (tester) async {
        final post = _post(
          title: 'Silk saree',
          condition: MarketplaceItemCondition.newItem,
          price: 2400,
          quantity: 50,
          canUpdateStock: true,
          variants: const [
            MarketplaceVariant(
              id: 'v-red',
              colour: 'Red',
              price: 2400,
              stock: 50,
            ),
            MarketplaceVariant(
              id: 'v-blue',
              colour: 'Blue',
              price: 2400,
              stock: 25,
            ),
          ],
        );
        await _pump(
          tester,
          MarketplaceVariantsScreen(post: post),
          repository: _FakeMarketplaceRepository(posts: [post]),
        );

        final main = find.byKey(const ValueKey('marketplace-variants-main'));
        expect(
          find.descendant(of: main, matching: find.text('Main product · Red')),
          findsOneWidget,
        );
        expect(
          find.descendant(
            of: main,
            matching: find.textContaining('50 in stock'),
          ),
          findsOneWidget,
        );
        expect(
          find.byKey(const ValueKey('marketplace-variant-menu-0')),
          findsOneWidget,
        );
        expect(
          find.byKey(const ValueKey('marketplace-variant-menu-1')),
          findsNothing,
          reason: 'only Blue has a menu — the main has no switch here',
        );
      },
    );

    testWidgets(
      'a colour / size has More details of its own, like the product',
      (tester) async {
        final post = _post(
          title: 'Silk saree',
          condition: MarketplaceItemCondition.newItem,
          price: 2400,
          quantity: 17,
          canUpdateStock: true,
          variants: const [
            MarketplaceVariant(
              id: 'v-red',
              colour: 'Red',
              price: 2400,
              stock: 5,
            ),
            MarketplaceVariant(
              id: 'v-blue',
              colour: 'Blue',
              price: 2400,
              stock: 12,
            ),
          ],
        );
        final repo = await _pump(
          tester,
          MarketplaceVariantsScreen(post: post),
          repository: _FakeMarketplaceRepository(posts: [post]),
        );

        // Blue: the main's own details are kept on the product form.
        await tester.tap(
          find.byKey(const ValueKey('marketplace-variant-menu-0')),
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text('Edit'));
        await tester.pumpAndSettle();
        expect(
          find.text('Anything only this colour / size has, e.g. Border: Zari.'),
          findsOneWidget,
        );
        await tester.tap(
          find.byKey(const ValueKey('marketplace-variant-add-detail')),
        );
        await tester.pumpAndSettle();
        await tester.enterText(
          find.byKey(const ValueKey('marketplace-variant-detail-name-0')),
          'Border',
        );
        await tester.enterText(
          find.byKey(const ValueKey('marketplace-variant-detail-value-0')),
          'Zari',
        );
        await tester.tap(
          find.byKey(const ValueKey('marketplace-variant-save')),
        );
        await tester.pumpAndSettle();

        expect(
          find.text('${rupees(2400)} · 12 in stock\nBorder: Zari'),
          findsOneWidget,
        );

        final (_, variants) = repo.replacedVariants.single;
        expect(
          [for (final d in variants.last.customDetails) (d.name, d.value)],
          [('Border', 'Zari')],
        );
      },
    );

    testWidgets('the Stock page fills the chosen colour / size, with no tick', (
      tester,
    ) async {
      await _pump(
        tester,
        const MarketplaceStockScreen(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Cotton shirt',
              condition: MarketplaceItemCondition.newItem,
              quantity: 4,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(id: 'v-red', colour: 'Red', stock: 4),
              ],
            ),
          ],
        ),
      );
      await tester.tap(find.byKey(const ValueKey('marketplace-stock-p-1')));
      await tester.pumpAndSettle();

      final chip = tester.widget<ChoiceChip>(
        find.byKey(const ValueKey('marketplace-stock-variant-0')),
      );
      expect((chip.selected, chip.showCheckmark), (true, false));
    });

    testWidgets(
      'the product form has an Active switch: off pauses the product',
      (tester) async {
        final repo = await _pump(
          tester,
          const BusinessMarketplaceTab(),
          repository: _FakeMarketplaceRepository(
            posts: [_post(condition: MarketplaceItemCondition.used)],
          ),
        );

        await tester.tap(find.byType(PopupMenuButton<String>));
        await tester.pumpAndSettle();
        await tester.tap(find.text('Edit'));
        await tester.pumpAndSettle();
        final active = find.byKey(const ValueKey('marketplace-active'));
        await tester.ensureVisible(active);
        expect(tester.widget<SwitchListTile>(active).value, isTrue);
        expect(
          find.text('Inactive products are hidden from customers.'),
          findsOneWidget,
        );
        await tester.tap(active);
        await tester.pumpAndSettle();
        await _save(tester);

        expect(repo.updated.single.$1, 'p-1');
        expect(repo.statusChanges, [('p-1', MarketplacePostStatus.paused)]);
      },
    );

    testWidgets('Back closes the form at once, without a Discard question', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      await _type(tester, 'marketplace-title', 'Swift VXi 2020');
      await tester.pump();

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      expect(find.text('Discard changes?'), findsNothing);
      expect(find.byType(MarketplacePostFormSheet), findsNothing);
      expect(repo.updated, isEmpty);
    });

    testWidgets('an emptied Product name shows its error on Save', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      await _type(tester, 'marketplace-title', '');
      await _save(tester);

      expect(repo.updated, isEmpty);
      expect(find.text('Product name is required.'), findsOneWidget);
    });

    testWidgets('an untouched form closes without asking', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      expect(find.text('Discard changes?'), findsNothing);
      expect(find.byType(MarketplacePostFormSheet), findsNothing);
    });

    testWidgets('an untouched Active switch changes no status', (tester) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      await _save(tester);

      expect(repo.updated, hasLength(1));
      expect(repo.statusChanges, isEmpty);
    });

    testWidgets('a product with other colours on sale is not removed until '
        'they go first', (tester) async {
      MarketplacePost saree({bool othersOn = true}) => _post(
        title: 'Silk saree',
        condition: MarketplaceItemCondition.newItem,
        quantity: 17,
        canUpdateStock: true,
        variants: [
          const MarketplaceVariant(id: 'v-red', colour: 'Red', stock: 10),
          MarketplaceVariant(
            id: 'v-green',
            colour: 'Green',
            stock: 3,
            isActive: othersOn,
          ),
          const MarketplaceVariant(
            id: 'v-blue',
            colour: 'Blue',
            stock: 4,
            isActive: false,
          ),
        ],
      );
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [saree()]),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Remove'));
      await tester.pumpAndSettle();
      expect(
        find.text(
          'Remove or switch off its other colours and sizes first: Green.',
        ),
        findsOneWidget,
        reason: 'Blue is off already; Red is the main one',
      );
      expect(find.text('Remove post?'), findsNothing);
      expect(repo.deleted, isEmpty);

      repo.posts = [saree(othersOn: false)];
      ProviderScope.containerOf(
        tester.element(find.byType(BusinessMarketplaceTab)),
      ).invalidate(businessMarketplacePostsProvider);
      await tester.pumpAndSettle();
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Remove'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Remove'));
      await tester.pumpAndSettle();

      expect(repo.deleted, ['p-1']);
    });

    testWidgets('switching a colour off in the product form saves it inactive', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              subCategoryId: 's-sarees',
              subCategoryName: 'Sarees',
              attributes: const {},
              price: 449,
              originalPrice: 999,
              quantity: 15,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(
                  id: 'v-red',
                  colour: 'Red',
                  price: 499,
                  stock: 10,
                ),
                MarketplaceVariant(
                  id: 'v-green',
                  colour: 'Green',
                  price: 449,
                  stock: 5,
                ),
              ],
            ),
          ],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>).first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit'));
      await tester.pumpAndSettle();
      final menu = find.byKey(const ValueKey('marketplace-variant-menu-0'));
      await tester.ensureVisible(menu);
      await tester.pumpAndSettle();
      await tester.tap(menu);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Edit').last);
      await tester.pumpAndSettle();
      final active = find.byKey(const ValueKey('marketplace-variant-active'));
      await tester.ensureVisible(active);
      await tester.pumpAndSettle();
      await tester.tap(active);
      await tester.pumpAndSettle();
      expect(tester.widget<SwitchListTile>(active).value, isFalse);
      final saveVariant = find.byKey(
        const ValueKey('marketplace-variant-save'),
      );
      await tester.ensureVisible(saveVariant);
      await tester.tap(saveVariant);
      await tester.pumpAndSettle();
      expect(find.textContaining('Inactive'), findsWidgets);

      // Saved by Save variant itself — the main product's Save changes is not needed for it.
      final (id, variants) = repo.replacedVariants.single;
      expect(id, 'p-1');
      expect(
        [for (final v in variants) (v.colour, v.isActive)],
        [('Red', true), ('Green', false)],
      );
      expect(find.text('Green changed to inactive — saved.'), findsOneWidget);
      expect(repo.updated, isEmpty);

      // Back closes at once: nothing is left unsaved.
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('Discard changes?'), findsNothing);
      expect(find.byType(MarketplacePostFormSheet), findsNothing);
    });

    testWidgets('a used item has no stock or variants on its menu', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [_post(condition: MarketplaceItemCondition.used)],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();

      expect(find.text('Update stock'), findsNothing);
      expect(find.text('Manage variants'), findsNothing);
      expect(find.text('Pause'), findsNothing);
    });

    testWidgets('a B2B post menu is Edit and Remove only — no variants, Pause or '
        'Close', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Nendran banana',
              categoryId: _b2b.id,
              categoryName: _b2b.name,
              subCategoryId: 's-fruits',
              subCategoryName: 'Fruits',
              tradeType: MarketplaceTradeType.wholesale,
              price: 45,
              priceUnit: 'kg',
              minOrder: 100,
              quantity: 2000,
              // The server offers B2B stock on its own page; still no colours / sizes.
              canUpdateStock: true,
              attributes: const {},
            ),
          ],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      expect(find.text('Edit'), findsOneWidget);
      expect(find.text('Remove'), findsOneWidget);
      expect(find.text('Pause'), findsNothing);
      expect(find.text('Close (sold / done)'), findsNothing);
      expect(find.text('Manage variants'), findsNothing);
    });

    testWidgets('the B2B form has an Active switch, as a product does', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceTab());
      await _openFormFor(tester, _b2b);

      final active = find.byKey(const ValueKey('marketplace-active'));
      await tester.ensureVisible(active);
      expect(tester.widget<SwitchListTile>(active).value, isTrue);
      expect(
        find.text('Inactive B2B posts are hidden from buyers.'),
        findsOneWidget,
      );
    });

    for (final (category, hint) in [
      (_food, 'Inactive food offers are hidden from customers.'),
      (_ads, 'Inactive adverts are hidden from customers.'),
    ]) {
      testWidgets('the ${category.name} form has an Active switch too', (
        tester,
      ) async {
        await _pump(tester, const BusinessMarketplaceTab());
        await _openFormFor(tester, category);

        final active = find.byKey(const ValueKey('marketplace-active'));
        await tester.ensureVisible(active);
        expect(tester.widget<SwitchListTile>(active).value, isTrue);
        expect(find.text(hint), findsOneWidget);
      });
    }

    for (final (kind, category) in [
      (MarketplacePostKind.foodOffer, _food),
      (MarketplacePostKind.advertisement, _ads),
    ]) {
      testWidgets('a ${category.name} menu is Edit, Pause and Remove — no '
          'Close', (tester) async {
        await _pump(
          tester,
          const BusinessMarketplaceTab(),
          repository: _FakeMarketplaceRepository(
            posts: [
              _post(
                title: 'Biryani for two',
                kind: kind,
                categoryId: category.id,
                categoryName: category.name,
              ),
            ],
          ),
        );

        await tester.tap(find.byType(PopupMenuButton<String>));
        await tester.pumpAndSettle();

        for (final shown in ['Edit', 'Pause', 'Remove']) {
          expect(find.text(shown), findsOneWidget, reason: shown);
        }
        expect(find.text('Close (sold / done)'), findsNothing);
      });
    }

    testWidgets('Mark as sold asks first, then moves the post to Sold', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              condition: MarketplaceItemCondition.used,
              actions: const [
                MarketplacePostAction(
                  toStatus: MarketplacePostStatus.sold,
                  name: 'Mark as sold',
                  needsConfirm: true,
                ),
              ],
            ),
          ],
        ),
      );

      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Mark as sold'));
      await tester.pumpAndSettle();
      expect(find.text('Mark as sold?'), findsOneWidget);
      await tester.tap(find.widgetWithText(FilledButton, 'Mark as sold'));
      await tester.pumpAndSettle();

      expect(repo.statusChanges, [('p-1', MarketplacePostStatus.sold)]);
    });

    testWidgets('a sold post cannot be edited', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              status: MarketplacePostStatus.sold,
              condition: MarketplaceItemCondition.used,
              actions: const [],
            ),
          ],
        ),
      );

      expect(find.text('Sold'), findsOneWidget);
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      expect(find.text('Edit'), findsNothing);
    });

    testWidgets('the super admin turns stock on for a category', (
      tester,
    ) async {
      final repo = await _pump(
        tester,
        const AdminMarketplaceCategoriesScreen(),
      );

      await tester.tap(
        find.byKey(const ValueKey('admin-marketplace-add-category')),
      );
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('admin-marketplace-category-name')),
        'Mobiles',
      );
      final toggle = find.byKey(
        const ValueKey('admin-marketplace-tracks-stock'),
      );
      await tester.ensureVisible(toggle);
      await tester.tap(toggle);
      await tester.tap(find.byKey(const ValueKey('primary-button')));
      await tester.pumpAndSettle();

      expect(repo.savedCategories.single.tracksStock, isTrue);
    });
  });

  group('Orders › Marketplace', () {
    Finder tab(String id) =>
        find.byKey(ValueKey('marketplace-orders-category-$id'));

    testWidgets(
      'a tab per group: orders, B2B requests, then food and ads posts',
      (tester) async {
        await _pump(
          tester,
          const BusinessMarketplaceOrdersTab(),
          repository: _FakeMarketplaceRepository(
            posts: [
              _post(
                id: 'p-2',
                title: 'Veg biryani',
                kind: MarketplacePostKind.foodOffer,
                categoryId: _food.id,
                categoryName: _food.name,
                subCategoryId: 's-biryani',
                subCategoryName: 'Biryani & meals',
              ),
            ],
          ),
          orders: FakeMarketplaceOrderRepository(
            orders: [
              testOrder(),
              testOrder(
                id: 'o-2',
                status: 'Shipped',
                courierName: 'DTDC',
                trackingNumber: 'D451',
              ),
              // Nothing left for the business on these: not counted on the tab.
              testOrder(id: 'o-3', status: 'Delivered'),
              testOrder(id: 'o-4', status: 'Cancelled'),
            ],
            requests: [testRequest()],
          ),
        );
        int countOf(String id) => tester.widget<CountedTabLabel>(tab(id)).count;

        // The same tab bar as Service's, short names from the category table, no "All".
        expect(find.byType(ListTabBar), findsOneWidget);
        expect(
          [
            for (final c in [_products, _b2b, _food, _ads]) countOf(c.id),
          ],
          [2, 1, 0, 0],
          reason:
              'orders and requests waiting on the business; food and ads take no orders',
        );
        expect(tab('all'), findsNothing);

        // Products: the orders, with the next step on each card.
        expect(find.text('2 × Silk saree · Red'), findsNWidgets(4));
        expect(
          find.byKey(const ValueKey('marketplace-order-action-o-1-Confirmed')),
          findsOneWidget,
        );
        expect(find.text('DTDC · D451'), findsOneWidget);

        // Food keeps its posts and their status chips.
        await tester.tap(tab(_food.id));
        await tester.pumpAndSettle();
        expect(find.text('Veg biryani'), findsOneWidget);
        expect(
          find.byKey(const ValueKey('marketplace-orders-Paused')),
          findsOneWidget,
        );
      },
    );

    testWidgets(
      'order chips are the server\'s statuses, counted across every order',
      (tester) async {
        await _pump(
          tester,
          const BusinessMarketplaceOrdersTab(),
          orders: FakeMarketplaceOrderRepository(
            orders: [
              testOrder(),
              testOrder(id: 'o-2'),
              testOrder(
                id: 'o-3',
                status: 'Delivered',
                closesAt: DateTime(2026, 11, 28),
              ),
            ],
          ),
        );
        String chipLabel(String key) => tester
            .widget<Text>(
              find.descendant(
                of: find.byKey(ValueKey(key)),
                matching: find.byType(Text),
              ),
            )
            .data!;

        expect(chipLabel('marketplace-order-chip-all'), 'All 3');
        expect(chipLabel('marketplace-order-chip-Placed'), 'New 2');
        expect(chipLabel('marketplace-order-chip-Delivered'), 'Delivered 1');

        final delivered = find.byKey(
          const ValueKey('marketplace-order-chip-Delivered'),
        );
        await tester.ensureVisible(delivered);
        await tester.tap(delivered);
        await tester.pumpAndSettle();
        expect(
          find.byKey(const ValueKey('marketplace-order-o-3')),
          findsOneWidget,
        );
        expect(
          find.byKey(const ValueKey('marketplace-order-o-1')),
          findsNothing,
        );
        expect(
          find.textContaining(
            "Waiting for the customer's review · closes on 28 Nov",
          ),
          findsOneWidget,
        );
      },
    );

    testWidgets('no orders yet says where they come from', (tester) async {
      await _pump(tester, const BusinessMarketplaceOrdersTab());
      expect(find.text('No orders yet'), findsOneWidget);
      expect(
        find.textContaining('When customers order your products'),
        findsOneWidget,
      );
    });

    testWidgets('an empty food status says where posts come from', (
      tester,
    ) async {
      await _pump(tester, const BusinessMarketplaceOrdersTab());
      await tester.tap(tab(_food.id));
      await tester.pumpAndSettle();

      final expired = find.byKey(const ValueKey('marketplace-orders-Expired'));
      await tester.ensureVisible(expired);
      await tester.tap(expired);
      await tester.pumpAndSettle();

      expect(find.text('No expired posts in Nearby food'), findsOneWidget);
      expect(find.textContaining('Services › Marketplace'), findsOneWidget);
    });

    testWidgets('Orders has Service, Rent and Marketplace', (tester) async {
      await _pump(tester, const BusinessCatalogTab());
      expect(find.text('Marketplace'), findsOneWidget);
    });
  });

  group('Marketplace tiles on the business home screen', () {
    testWidgets('the B2B stock tile lists B2B posts; one changes its available '
        'quantity in big steps', (tester) async {
      final repo = await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Nendran banana',
              categoryId: _b2b.id,
              categoryName: _b2b.name,
              subCategoryId: 's-fruits',
              subCategoryName: 'Fruits',
              tradeType: MarketplaceTradeType.wholesale,
              price: 45,
              priceUnit: 'kg',
              minOrder: 100,
              quantity: 2000,
              canUpdateStock: true,
              attributes: const {},
            ),
            _post(
              id: 'p-2',
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 4,
              canUpdateStock: true,
            ),
          ],
        ),
      );

      await tester.tap(
        find.byKey(const ValueKey('marketplace-tile-b2b-stock')),
      );
      await tester.pumpAndSettle();
      expect(find.text('B2B stock'), findsOneWidget);
      expect(find.text('Nendran banana'), findsOneWidget);
      expect(
        find.text('Silk saree'),
        findsNothing,
        reason: 'products have their own Stock',
      );
      expect(find.text('Available (kg)'), findsOneWidget);
      expect(find.text('Min order (kg)'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('marketplace-stock-p-1')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('-100'));
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('marketplace-stock-save')));
      await tester.pumpAndSettle();

      expect(repo.stockChanges, [('p-1', 1900)]);
      expect(find.text('Nendran banana: 1900 kg available.'), findsOneWidget);
    });

    testWidgets('the Stock tile opens the stock of every product', (
      tester,
    ) async {
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 3,
              canUpdateStock: true,
            ),
          ],
        ),
      );

      await tester.tap(find.byKey(const ValueKey('marketplace-tile-stock')));
      await tester.pumpAndSettle();

      expect(find.byType(MarketplaceStockScreen), findsOneWidget);
      expect(find.text('Silk saree'), findsOneWidget);
    });

    testWidgets('show Products, B2B, Food and Ads groups — no plan tile', (
      tester,
    ) async {
      const mainOnSale = MarketplaceVariant(id: 'v-1', colour: 'Red', stock: 5);
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            // A product, its main and 3 colours on sale: 4.
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              canUpdateStock: true,
              variants: [
                mainOnSale,
                for (final c in ['Green', 'Blue', 'Yellow'])
                  MarketplaceVariant(id: 'v-$c', colour: c, stock: 2),
              ],
            ),
            for (final name in ['Nendran banana', 'Cabbage'])
              _post(
                id: 'b-$name',
                title: name,
                categoryId: _b2b.id,
                tradeType: MarketplaceTradeType.wholesale,
                quantity: 500,
              ),
            for (final (i, left) in [(1, 20), (2, 5)])
              _post(
                id: 'f-$i',
                kind: MarketplacePostKind.foodOffer,
                categoryId: _food.id,
                quantity: left,
              ),
            _post(
              id: 'f-old',
              kind: MarketplacePostKind.foodOffer,
              categoryId: _food.id,
              status: MarketplacePostStatus.expired,
              quantity: 7,
            ),
            _post(
              id: 'a-1',
              kind: MarketplacePostKind.advertisement,
              categoryId: _ads.id,
            ),
            _post(
              id: 'a-old',
              kind: MarketplacePostKind.advertisement,
              categoryId: _ads.id,
              status: MarketplacePostStatus.expired,
            ),
            _post(id: 'p-2', status: 'Paused'),
            _post(
              id: 'b-paused',
              title: 'Onion',
              categoryId: _b2b.id,
              tradeType: MarketplaceTradeType.wholesale,
              status: MarketplacePostStatus.paused,
            ),
          ],
        ),
      );

      String valueOf(String key) => tester
          .widget<StatTile>(find.byKey(ValueKey('marketplace-tile-$key')))
          .value;
      expect(valueOf('active'), '4', reason: 'the saree and its colours only');
      expect(
        valueOf('inactive'),
        '1',
        reason: 'the paused product; food counts in its own group',
      );
      expect(valueOf('b2b-live'), '2');
      expect(valueOf('b2b-inactive'), '1', reason: 'not in Products Inactive');
      expect(valueOf('food-inactive'), '1', reason: 'the expired food offer');
      expect(
        valueOf('ads-inactive'),
        '0',
        reason: 'the expired advert has its own tile',
      );
      expect(valueOf('food-live'), '2');
      expect(valueOf('food-left'), '25', reason: 'not the expired offer');
      expect(valueOf('ads-live'), '1');
      expect(valueOf('ads-expired'), '1');
      for (final group in ['Products', 'B2B', 'Food', 'Ads']) {
        expect(find.text(group), findsOneWidget, reason: group);
      }
      expect(find.text('Product stock'), findsOneWidget);
      expect(
        find.byKey(const ValueKey('marketplace-tile-expired')),
        findsNothing,
      );
      expect(find.byKey(const ValueKey('marketplace-tile-plan')), findsNothing);
      expect(find.text('Free plan'), findsNothing);
      expect(
        find.byKey(const ValueKey('marketplace-tile-stock')),
        findsOneWidget,
      );
    });

    testWidgets('Live counts items: a main and its 2 colours on sale is 3', (
      tester,
    ) async {
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 15,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(id: 'v-1', colour: 'Red', stock: 10),
                MarketplaceVariant(id: 'v-2', colour: 'Green', stock: 3),
                MarketplaceVariant(id: 'v-3', colour: 'Blue', stock: 2),
              ],
            ),
          ],
        ),
      );

      expect(
        tester
            .widget<StatTile>(
              find.byKey(const ValueKey('marketplace-tile-active')),
            )
            .value,
        '3',
      );
    });

    testWidgets('Inactive counts items: a paused main and its 3 colours is 4', (
      tester,
    ) async {
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              status: MarketplacePostStatus.paused,
              condition: MarketplaceItemCondition.newItem,
              quantity: 22,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(id: 'v-1', colour: 'Red', stock: 10),
                MarketplaceVariant(id: 'v-2', colour: 'Green', stock: 3),
                MarketplaceVariant(id: 'v-3', colour: 'Blue', stock: 4),
                MarketplaceVariant(id: 'v-4', colour: 'Yellow', stock: 5),
              ],
            ),
          ],
        ),
      );

      expect(
        tester
            .widget<StatTile>(
              find.byKey(const ValueKey('marketplace-tile-inactive')),
            )
            .value,
        '4',
      );
    });

    testWidgets('Inactive counts and lists a live product with a colour off', (
      tester,
    ) async {
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(
              title: 'Silk saree',
              condition: MarketplaceItemCondition.newItem,
              quantity: 10,
              canUpdateStock: true,
              variants: const [
                MarketplaceVariant(id: 'v-red', colour: 'Red', stock: 10),
                MarketplaceVariant(
                  id: 'v-green',
                  colour: 'Green',
                  stock: 3,
                  isActive: false,
                ),
              ],
            ),
            _post(id: 'p-2', title: 'Held one', status: 'Paused'),
            _post(id: 'p-3', title: 'All on'),
          ],
        ),
      );

      expect(
        tester
            .widget<StatTile>(
              find.byKey(const ValueKey('marketplace-tile-inactive')),
            )
            .value,
        '2',
      );
      await tester.tap(find.byKey(const ValueKey('marketplace-tile-inactive')));
      await tester.pumpAndSettle();

      expect(find.text('Silk saree'), findsOneWidget);
      expect(find.text('Held one'), findsOneWidget);
      expect(find.text('All on'), findsNothing);
      expect(
        find.textContaining('2 colours / sizes · 1 inactive'),
        findsOneWidget,
      );
    });

    testWidgets('a tile opens its posts', (tester) async {
      await _pump(
        tester,
        const MarketplaceDashboardTiles(),
        repository: _FakeMarketplaceRepository(
          posts: [
            _post(title: 'Live one'),
            _post(id: 'p-2', title: 'Held one', status: 'Paused'),
          ],
        ),
      );

      await tester.tap(find.byKey(const ValueKey('marketplace-tile-inactive')));
      await tester.pumpAndSettle();

      expect(find.byType(MarketplacePostListScreen), findsOneWidget);
      expect(find.text('Held one'), findsOneWidget);
      expect(find.text('Live one'), findsNothing);
      expect(find.text('Add post'), findsNothing);
    });

    testWidgets(
      'a server that cannot be reached shows only this section failing',
      (tester) async {
        await _pump(
          tester,
          const MarketplaceDashboardTiles(),
          repository: _FakeMarketplaceRepository()
            ..failSummary = const NetworkAppException('Marketplace is down'),
        );

        expect(find.textContaining('Marketplace is down'), findsOneWidget);
        expect(find.byType(StatTile), findsNothing);
      },
    );
  });

  group('Super admin categories', () {
    testWidgets('lists every category, hidden ones marked', (tester) async {
      await _pump(
        tester,
        const AdminMarketplaceCategoriesScreen(),
        repository: _FakeMarketplaceRepository(
          categories: const [
            _products,
            MarketplaceCategory(
              id: 'cat-old',
              name: 'Old stuff',
              slug: 'old-stuff',
              kind: MarketplacePostKind.listing,
              shortName: 'Old stuff',
              tradeMode: MarketplaceTradeMode.retailOnly,
              displayOrder: 9,
              isActive: false,
              subCategories: [],
              fields: [],
            ),
          ],
        ),
      );

      expect(find.text('Products'), findsOneWidget);
      expect(
        find.text(
          'Listing · Retail only · New / used, with stock · 3 sub-categories',
        ),
        findsOneWidget,
      );
      expect(find.text('Hidden'), findsOneWidget);
    });

    testWidgets('a new category is saved', (tester) async {
      final repo = await _pump(
        tester,
        const AdminMarketplaceCategoriesScreen(),
      );

      await tester.tap(
        find.byKey(const ValueKey('admin-marketplace-add-category')),
      );
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('admin-marketplace-category-name')),
        'Mobiles',
      );
      await tester.tap(find.byKey(const ValueKey('primary-button')));
      await tester.pumpAndSettle();

      expect(repo.savedCategories.single.name, 'Mobiles');
      expect(repo.savedCategories.single.kind, MarketplacePostKind.listing);
    });

    testWidgets('a category needs a name', (tester) async {
      final repo = await _pump(
        tester,
        const AdminMarketplaceCategoriesScreen(),
      );

      await tester.tap(
        find.byKey(const ValueKey('admin-marketplace-add-category')),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const ValueKey('primary-button')));
      await tester.pumpAndSettle();

      expect(find.text('Name is required.'), findsOneWidget);
      expect(repo.savedCategories, isEmpty);
    });
  });
  group('Quick post', () {
    /// A photo the picker would have given: a real 1 × 1 PNG, so its slot can draw it.
    ServiceMediaSelection withPhotoIn(int slot) =>
        ServiceMediaSelection(slotCount: 5)..setImage(slot, _onePixelPng);

    /// Opens Quick post over a page, as the Marketplace tab does, and keeps what it resolves with.
    Future<List<MarketplaceQuickPostResult?>> open(
      WidgetTester tester, {
      required _FakeMarketplaceRepository repo,
      ServiceMediaSelection? media,
      District? businessDistrict = _kanyakumari,
    }) async {
      final results = <MarketplaceQuickPostResult?>[];
      await _pump(
        tester,
        Builder(
          builder: (context) => TextButton(
            onPressed: () async => results.add(
              await pushSheet<MarketplaceQuickPostResult>(
                context,
                MarketplaceQuickPostSheet(media: media),
              ),
            ),
            child: const Text('open'),
          ),
        ),
        repository: repo,
        businessDistrict: businessDistrict,
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();
      return results;
    }

    Future<void> post(WidgetTester tester) async {
      final button = find.byKey(const ValueKey('primary-button'));
      await tester.ensureVisible(button);
      await tester.pumpAndSettle();
      await tester.tap(button);
      await tester.pumpAndSettle();
    }

    String nameTyped(WidgetTester tester) => tester
        .widget<TextFormField>(find.byKey(const ValueKey('quick-post-name')))
        .controller!
        .text;

    void close(WidgetTester tester) => unawaited(
      Navigator.of(
        tester.element(find.byType(MarketplaceQuickPostSheet)),
      ).maybePop(),
    );

    testWidgets(
      'posts a new product: sub-category, name, price, stock, the photo as cover',
      (tester) async {
        final repo = _FakeMarketplaceRepository();
        // The photo sits in the second slot: it still goes up as the cover.
        final results = await open(tester, repo: repo, media: withPhotoIn(1));

        await _choose(tester, 'quick-post-category', 'cat-products/s-sarees');
        expect(nameTyped(tester), 'Sarees', reason: 'filled from the choice');
        await _type(tester, 'quick-post-name', 'Red silk saree');
        await _type(tester, 'quick-post-price', '650');
        await tester.ensureVisible(find.byTooltip('One more'));
        await tester.tap(find.byTooltip('One more'));
        await tester.tap(find.byTooltip('One more'));
        await tester.pump();
        await post(tester);

        final input = repo.created.single;
        expect(input.categoryId, _products.id);
        expect(input.subCategoryId, 's-sarees');
        expect(input.title, 'Red silk saree');
        expect(input.condition, MarketplaceItemCondition.newItem);
        expect(
          (input.price, input.quantity, input.packQuantity),
          (650.0, 3, 1),
        );
        expect(input.tradeType, MarketplaceTradeType.retail);
        expect(input.variants, isEmpty);
        expect(input.districtId, _kanyakumari.id);
        expect(repo.uploads, [('new', 0)]);
        expect(results.single?.failedPhotos, isEmpty);
        expect(find.byType(MarketplaceQuickPostSheet), findsNothing);
      },
    );

    testWidgets(
      'lists only shop products, not B2B lots, food offers or adverts',
      (tester) async {
        await open(tester, repo: _FakeMarketplaceRepository());
        await tester.tap(find.byKey(const ValueKey('quick-post-category')));
        await tester.pumpAndSettle();

        for (final sub in _products.subCategories) {
          expect(
            find.byKey(ValueKey('select-option-${_products.id}/${sub.id}')),
            findsOneWidget,
          );
        }
        for (final other in [_b2b, _food, _ads]) {
          expect(
            find.byWidgetPredicate(
              (w) =>
                  w.key is ValueKey<String> &&
                  (w.key! as ValueKey<String>).value.startsWith(
                    'select-option-${other.id}',
                  ),
            ),
            findsNothing,
            reason: '${other.name} keeps the full form',
          );
        }
      },
    );

    testWidgets(
      'nothing is sent until category, name, price and a photo are given',
      (tester) async {
        final repo = _FakeMarketplaceRepository();
        await open(tester, repo: repo);

        await post(tester);
        expect(find.text('Choose a category.'), findsOneWidget);
        expect(find.text('Enter a valid price.'), findsOneWidget);

        await _choose(tester, 'quick-post-category', 'cat-products/s-sarees');
        await _type(tester, 'quick-post-name', ' ');
        await post(tester);
        expect(find.text('Product name is required.'), findsOneWidget);

        await _type(tester, 'quick-post-name', 'Red silk saree');
        await _type(tester, 'quick-post-price', '650');
        await post(tester);
        expect(
          find.text('Add at least one photo of the product.'),
          findsOneWidget,
        );
        expect(repo.created, isEmpty);
      },
    );

    testWidgets('asks the details the category must have, and sends them', (
      tester,
    ) async {
      final repo = _FakeMarketplaceRepository();
      await open(tester, repo: repo, media: withPhotoIn(0));

      await _choose(tester, 'quick-post-category', 'cat-products/s-vehicles');
      expect(find.text('KM driven'), findsOneWidget);
      expect(
        find.text('Condition (optional)'),
        findsNothing,
        reason: 'optional details wait for the full form',
      );
      await _type(tester, 'quick-post-name', 'Swift VXi 2019');
      await _type(tester, 'quick-post-price', '450000');
      await post(tester);
      expect(repo.created, isEmpty);

      await _type(tester, 'marketplace-field-km_driven', '42000');
      await _type(tester, 'marketplace-field-model_year', '2019');
      await _choose(tester, 'marketplace-field-fuel', 'Petrol');
      await post(tester);

      expect(repo.created.single.attributes, {
        'km_driven': '42000',
        'model_year': '2019',
        'fuel': 'Petrol',
      });
    });

    testWidgets('a colour / size added sends the product and it as variants', (
      tester,
    ) async {
      final repo = _FakeMarketplaceRepository();
      await open(tester, repo: repo, media: withPhotoIn(0));
      await _choose(tester, 'quick-post-category', 'cat-products/s-sarees');
      await _type(tester, 'quick-post-price', '499');
      expect(find.byKey(const ValueKey('quick-post-colour')), findsNothing);

      final add = find.byKey(const ValueKey('marketplace-add-variant'));
      await tester.ensureVisible(add);
      await tester.pumpAndSettle();
      await tester.tap(add);
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-colour')),
        'Green',
      );
      await tester.enterText(
        find.byKey(const ValueKey('marketplace-variant-stock')),
        '4',
      );
      await tester.tap(find.byKey(const ValueKey('marketplace-variant-save')));
      await tester.pumpAndSettle();

      await post(tester);
      expect(
        find.text('Give this one a colour or size too.'),
        findsOneWidget,
        reason: 'two colours / sizes must be told apart',
      );
      expect(repo.created, isEmpty);

      await _type(tester, 'quick-post-colour', 'Red');
      await post(tester);

      final input = repo.created.single;
      expect((input.price, input.quantity), (null, null));
      expect(
        [for (final v in input.variants) (v.name, v.stock, v.price)],
        [('Red', 1, 499.0), ('Green', 4, 499.0)],
      );
    });

    testWidgets('a photo that fails to upload still posts, and is named', (
      tester,
    ) async {
      final repo = _FakeMarketplaceRepository()..failUploadSlots = {0};
      final results = await open(tester, repo: repo, media: withPhotoIn(0));
      await _choose(tester, 'quick-post-category', 'cat-products/s-sarees');
      await _type(tester, 'quick-post-price', '650');
      await post(tester);

      expect(repo.created, hasLength(1));
      expect(results.single?.failedPhotos, [1]);
    });

    testWidgets(
      'no business address: says so, keeps everything, sends nothing',
      (tester) async {
        final repo = _FakeMarketplaceRepository();
        await open(
          tester,
          repo: repo,
          media: withPhotoIn(0),
          businessDistrict: null,
        );
        await _choose(tester, 'quick-post-category', 'cat-products/s-sarees');
        await _type(tester, 'quick-post-price', '650');
        await post(tester);

        expect(find.text(marketplaceNoAddressMessage), findsOneWidget);
        expect(find.byType(MarketplaceQuickPostSheet), findsOneWidget);
        expect(repo.created, isEmpty);
      },
    );

    testWidgets(
      'closing with something entered asks; Discard closes, sends nothing',
      (tester) async {
        final repo = _FakeMarketplaceRepository();
        final results = await open(tester, repo: repo);
        await _type(tester, 'quick-post-price', '650');
        await tester.pump();

        close(tester);
        await tester.pumpAndSettle();
        expect(find.text('Post not saved yet'), findsOneWidget);
        await tester.tap(
          find.byKey(const ValueKey('quick-post-leave-discard')),
        );
        await tester.pumpAndSettle();

        expect(find.byType(MarketplaceQuickPostSheet), findsNothing);
        expect(results.single, isNull);
        expect(repo.created, isEmpty);
      },
    );

    testWidgets('closing with nothing entered asks nothing', (tester) async {
      await open(tester, repo: _FakeMarketplaceRepository());
      close(tester);
      await tester.pumpAndSettle();

      expect(find.text('Post not saved yet'), findsNothing);
      expect(find.byType(MarketplaceQuickPostSheet), findsNothing);
    });

    testWidgets(
      'the tab: Quick post beside Add post, which still opens the full form',
      (tester) async {
        await _pump(
          tester,
          const BusinessMarketplaceTab(),
          repository: _FakeMarketplaceRepository(posts: [_post()]),
        );
        expect(find.text('Quick post'), findsOneWidget);
        expect(find.text('Add post'), findsOneWidget);

        await tester.tap(find.byKey(const ValueKey('marketplace-quick-post')));
        await tester.pumpAndSettle();
        expect(find.byType(MarketplaceQuickPostSheet), findsOneWidget);
        close(tester);
        await tester.pumpAndSettle();

        await tester.tap(find.byKey(const ValueKey('marketplace-add-post')));
        await tester.pumpAndSettle();
        expect(find.byType(MarketplacePostFormSheet), findsOneWidget);
      },
    );

    testWidgets('the tab: a full plan shows the lock, not Quick post', (
      tester,
    ) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(),
        repository: _FakeMarketplaceRepository(posts: [_post()]),
        businessPlan: testBusinessPlan(
          live: {ListingArea.marketplace: 1},
          locked: ListingArea.values.toSet(),
        ),
      );
      await tester.tap(find.byKey(const ValueKey('marketplace-quick-post')));
      await tester.pumpAndSettle();

      expect(find.byType(MarketplaceQuickPostSheet), findsNothing);
      expect(find.byKey(const ValueKey('plan-lock-sheet')), findsOneWidget);
    });

    testWidgets('a home tile list has neither button', (tester) async {
      await _pump(
        tester,
        const BusinessMarketplaceTab(status: MarketplacePostStatus.paused),
        repository: _FakeMarketplaceRepository(
          posts: [_post(status: MarketplacePostStatus.paused)],
        ),
      );
      expect(
        find.byKey(const ValueKey('marketplace-quick-post')),
        findsNothing,
      );
      expect(find.byKey(const ValueKey('marketplace-add-post')), findsNothing);
    });
  });
}

/// A 1 × 1 transparent PNG.
final _onePixelPng = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=',
);
