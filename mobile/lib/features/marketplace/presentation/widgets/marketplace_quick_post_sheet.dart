import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_profile_notifier.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_media_slots.dart';
import 'package:zuno/features/business_plan/domain/business_plan.dart';
import 'package:zuno/features/business_plan/presentation/plan_lock.dart';
import 'package:zuno/features/marketplace/data/marketplace_api.dart';
import 'package:zuno/features/marketplace/domain/entities/marketplace_post.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_providers.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_business_place.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_category_fields_section.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_post_form_sheet.dart';
import 'package:zuno/features/marketplace/presentation/widgets/marketplace_product_sections.dart';
import 'package:zuno/shared/widgets/error_banner.dart';
import 'package:zuno/shared/widgets/primary_button.dart';
import 'package:zuno/shared/widgets/select_field.dart';
import 'package:zuno/shared/widgets/sheet_drag_handle.dart';
import 'package:zuno/shared/widgets/stock_count_stepper.dart';

/// A product put up by Quick post: the post as saved, and the photos (counted from 1) that did not
/// upload, to add again from the full form.
typedef MarketplaceQuickPostResult = ({
  MarketplacePost post,
  List<int> failedPhotos,
});

/// Opens Quick post. Resolves with the post once it is up, or null when the business left
/// without posting.
Future<MarketplaceQuickPostResult?> showMarketplaceQuickPostSheet(
  BuildContext context,
) => pushSheet<MarketplaceQuickPostResult>(
  context,
  const MarketplaceQuickPostSheet(),
);

/// One choice in the category dropdown: a product category and, when it has them, one of its
/// sub-categories — "Sarees", "Mobiles" — as the business thinks of them.
typedef _CategoryChoice = ({
  MarketplaceCategory category,
  MarketplaceSubCategory? sub,
});

/// Quick post: a shop product on one short form — category, photos, name, price and stock — with
/// colours and sizes only when the business adds them. Everything else a product can have (MRP,
/// description, where it ships, its own details) is added from the full form, which the "Posted"
/// message opens.
///
/// It sends what the server needs for a new product: the category and sub-category, a name, New,
/// a price and the stock — plus any detail the category marks as required. The post is placed
/// where the business is registered, like every product.
class MarketplaceQuickPostSheet extends ConsumerStatefulWidget {
  const MarketplaceQuickPostSheet({this.media, super.key});

  /// The photos, owned by the caller instead of the sheet. Only tests pass one, as the picker
  /// cannot run there.
  @visibleForTesting
  final ServiceMediaSelection? media;

  @override
  ConsumerState<MarketplaceQuickPostSheet> createState() =>
      _MarketplaceQuickPostSheetState();
}

class _MarketplaceQuickPostSheetState
    extends ConsumerState<MarketplaceQuickPostSheet> {
  final _formKey = GlobalKey<FormState>();

  /// The dropdown's value: `<category id>` or `<category id>/<sub-category id>`.
  String? _choiceKey;

  late final ServiceMediaSelection _media =
      widget.media ??
      ServiceMediaSelection(
        slotCount:
            ref.read(marketplaceOptionsProvider).value?.imageSlots ??
            marketplaceDefaultImageSlots,
      );

  final _name = TextEditingController();

  /// The name filled in from the chosen sub-category. Choosing another replaces it — but never a
  /// name the business typed.
  String _suggestedName = '';
  final _price = TextEditingController();
  final _stock = TextEditingController(text: '1');

  /// The first colour / size, asked only once another is added so the two can be told apart.
  final _colour = TextEditingController();
  final _size = TextEditingController();
  final _attributes = MarketplaceAttributeValues();

  /// The business's own details — "Fabric: Silk" — anything the category does not ask.
  final _customDetails = MarketplaceCustomDetailRows(const []);
  late final _variants = MarketplaceVariantList(const [])
    ..addListener(_rebuild);

  bool _isPosting = false;

  /// Set by the first Post now: from then on fields are checked as they change.
  bool _submitted = false;
  String? _errorMessage;

  /// Posted, or the business chose Discard: closing asks nothing.
  bool _settled = false;

  @override
  void initState() {
    super.initState();
    _media.addListener(_rebuild);
    SheetLeaveGuard.watch(widget, _mayLeave);
  }

  @override
  void dispose() {
    SheetLeaveGuard.forget(widget);
    _media.removeListener(_rebuild);
    if (widget.media == null) _media.dispose();
    for (final c in [_name, _price, _stock, _colour, _size]) {
      c.dispose();
    }
    _variants.dispose();
    _customDetails.dispose();
    _attributes.dispose();
    super.dispose();
  }

  void _rebuild() {
    if (mounted) setState(() {});
  }

  static String _keyOf(_CategoryChoice choice) => choice.sub == null
      ? choice.category.id
      : '${choice.category.id}/${choice.sub!.id}';

  /// Every product category and sub-category Quick post lists, in the server's order.
  static List<_CategoryChoice> _choices(List<MarketplaceCategory> all) {
    final categories = [
      for (final c in all)
        if (c.takesQuickPost) c,
    ]..sort((a, b) => a.displayOrder.compareTo(b.displayOrder));
    return [
      for (final category in categories)
        if (category.subCategories.any((s) => s.isActive))
          for (final sub in [
            for (final s in category.subCategories)
              if (s.isActive) s,
          ]..sort((a, b) => a.displayOrder.compareTo(b.displayOrder)))
            (category: category, sub: sub)
        else
          (category: category, sub: null),
    ];
  }

  _CategoryChoice? _chosen(List<_CategoryChoice> choices) =>
      choices.where((c) => _keyOf(c) == _choiceKey).firstOrNull;

  /// The details this category and sub-category must have. Optional ones wait for the full form.
  static List<MarketplaceCategoryField> _requiredFields(
    _CategoryChoice choice,
  ) => [
    for (final f in choice.category.fieldsFor(choice.sub?.id))
      if (f.isActive && f.isRequired) f,
  ];

  static String? _clean(TextEditingController c) =>
      c.text.trim().isEmpty ? null : c.text.trim();

  int get _stockValue => int.tryParse(_stock.text.trim()) ?? 0;

  /// The product itself as the first colour / size, once others are added.
  MarketplaceVariant get _mainVariant => MarketplaceVariant(
    colour: _clean(_colour),
    size: _clean(_size),
    price: double.tryParse(_price.text.trim()),
    stock: _stockValue,
    isActive: true,
  );

  /// Anything that closing would lose: a photo, a name the business typed, a price, a colour /
  /// size added. Choosing a category alone is not.
  bool get _hasContent =>
      _media.pickedImages.isNotEmpty ||
      _price.text.trim().isNotEmpty ||
      !_variants.isEmpty ||
      _customDetails.values.isNotEmpty ||
      (_name.text.trim().isNotEmpty && _name.text.trim() != _suggestedName);

  /// Whether the sheet may close now. Something entered and not posted asks first: Save post, or
  /// Discard. Tapping outside the question goes back to the form.
  Future<bool> _mayLeave() async {
    if (_settled || !_hasContent) return true;
    final choice = await showDialog<String>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Post not saved yet'),
        content: const Text(
          'This product is not posted yet. Save it now, or discard it?',
        ),
        actions: [
          TextButton(
            key: const ValueKey('quick-post-leave-discard'),
            onPressed: () => Navigator.of(context).pop('discard'),
            child: const Text('Discard'),
          ),
          FilledButton(
            key: const ValueKey('quick-post-leave-save'),
            onPressed: () => Navigator.of(context).pop('save'),
            child: const Text('Save post'),
          ),
        ],
      ),
    );
    if (!mounted) return false;
    if (choice == 'discard') {
      _settled = true;
      return true;
    }
    if (choice == 'save') await _post();
    return false;
  }

  void _choose(_CategoryChoice choice) => setState(() {
    final old = _chosen(
      _choices(ref.read(marketplaceCategoriesProvider).value ?? const []),
    );
    _choiceKey = _keyOf(choice);
    // Another category's details do not fit this one; a sibling sub-category keeps the shared ones.
    if (old?.category.id != choice.category.id) {
      _attributes.clear();
    } else if (old?.sub?.id != choice.sub?.id) {
      _attributes.clearKeys([
        for (final f in choice.category.fieldsFor(old?.sub?.id))
          if (f.subCategoryId != null) f.key,
      ]);
    }
    final suggested = choice.sub?.name ?? '';
    // A name the business typed stays; one the sheet suggested follows the choice.
    if (_name.text.trim().isEmpty || _name.text.trim() == _suggestedName) {
      _name.text = suggested;
    }
    _suggestedName = suggested;
  });

  Future<void> _post() async {
    FocusScope.of(context).unfocus();
    setState(() => _submitted = true);
    final choice = _chosen(
      _choices(ref.read(marketplaceCategoriesProvider).value ?? const []),
    );
    final valid = _formKey.currentState!.validate();
    final photoMissing = _media.pickedImages.isEmpty;
    if (!valid || choice == null || photoMissing) {
      setState(
        () => _errorMessage = photoMissing && valid
            ? 'Add at least one photo of the product.'
            : null,
      );
      return;
    }

    setState(() {
      _isPosting = true;
      _errorMessage = null;
    });

    final problem = await marketplaceBusinessPlaceProblem(ref);
    if (!mounted) return;
    if (problem != null) {
      setState(() {
        _isPosting = false;
        _errorMessage = problem;
      });
      return;
    }

    // Kept loaded by build, and just checked above.
    final district = ref.read(marketplaceBusinessDistrictProvider).value!;
    final profile = ref.read(businessProfileProvider).value;
    // With colours and sizes, the server takes the price and stock from them.
    final variants = _variants.isEmpty
        ? const <MarketplaceVariant>[]
        : [_mainVariant, ..._variants.items];
    final input = MarketplacePostInput(
      categoryId: choice.category.id,
      subCategoryId: choice.sub?.id,
      title: _name.text.trim(),
      condition: MarketplaceItemCondition.newItem,
      price: variants.isEmpty ? double.tryParse(_price.text.trim()) : null,
      quantity: variants.isEmpty ? _stockValue : null,
      packQuantity: 1,
      variants: variants,
      tradeType: MarketplaceTradeType.retail,
      // Placed where the business is, with its pin so "near you" works — as the full form does.
      districtId: district.id,
      latitude: profile?.latitude,
      longitude: profile?.longitude,
      area: profile?.city,
      attributes: _attributes.valuesFor(_requiredFields(choice)),
      customDetails: _customDetails.values,
    );

    final repository = ref.read(marketplaceRepositoryProvider);
    final MarketplacePost created;
    try {
      created = await repository.create(input);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _isPosting = false;
        _errorMessage = e.toString();
      });
      // Refused by the plan: the lock offers the plans over the sheet.
      showLockIfPlanLimit(context, e, ListingArea.marketplace);
      return;
    }

    // The post is up; a photo that fails does not take it down. It is named in the "Posted"
    // message, to add again from the full form. Uploaded from slot 0 up, so the first photo picked
    // is the cover even when an earlier slot was emptied.
    var latest = created;
    final failed = <int>[];
    for (final (index, bytes) in _media.pickedImages.indexed) {
      try {
        latest = await repository.uploadImage(created.id, index, bytes);
      } catch (_) {
        failed.add(index + 1);
      }
    }
    try {
      latest = await uploadMarketplaceVariantPhotos(
        repository,
        created,
        _variants.pendingPhotos,
      );
    } catch (_) {
      // The colours and sizes are saved; their photos can be added from the full form.
    }

    reloadMarketplace(ref);
    _settled = true;
    if (mounted) {
      Navigator.of(
        context,
      ).pop<MarketplaceQuickPostResult>((post: latest, failedPhotos: failed));
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final categoriesAsync = ref.watch(marketplaceCategoriesProvider);
    final choices = _choices(categoriesAsync.value ?? const []);
    final chosen = _chosen(choices);
    final options = ref.watch(marketplaceOptionsProvider).value;
    // Where the business is, and its pin and town: looked up while the form is filled in, so
    // Post now does not wait for it — and kept, as the post reads them when it is sent.
    ref
      ..watch(marketplaceBusinessDistrictProvider)
      ..watch(businessProfileProvider);
    final limits = options?.textLimits ?? const MarketplaceTextLimits();
    final maxQuantity = options?.maxQuantity ?? marketplaceDefaultMaxQuantity;
    final hasVariants = !_variants.isEmpty;

    return PopScope(
      canPop: _settled || !_hasContent || _isPosting,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        final navigator = Navigator.of(context);
        if (await _mayLeave()) navigator.pop();
      },
      child: Padding(
        padding: EdgeInsets.only(
          left: 20,
          right: 20,
          bottom: MediaQuery.viewInsetsOf(context).bottom + 20,
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            SheetDragHandle(onDismiss: () => Navigator.maybePop(context)),
            Flexible(
              child: SingleChildScrollView(
                child: Form(
                  key: _formKey,
                  autovalidateMode: _submitted
                      ? AutovalidateMode.always
                      : AutovalidateMode.disabled,
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        'Quick post',
                        style: theme.textTheme.titleLarge?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                      const SizedBox(height: 16),
                      if (_errorMessage case final message?) ...[
                        ServiceFormMessageBanner(
                          key: const ValueKey('quick-post-error'),
                          message: message,
                          color: AppColors.error,
                          onColor: theme.colorScheme.onError,
                          icon: Icons.error_outline,
                        ),
                        const SizedBox(height: 16),
                      ],
                      if (categoriesAsync.hasError && choices.isEmpty)
                        ErrorBanner(
                          message:
                              'Failed to load categories: ${categoriesAsync.error}',
                        )
                      else
                        SelectField<String>(
                          key: const ValueKey('quick-post-category'),
                          label: 'Category *',
                          options: [
                            for (final c in choices)
                              SelectOption(
                                _keyOf(c),
                                c.sub?.name ?? c.category.name,
                                // Named by its main category only when there is more than one.
                                detail:
                                    c.sub != null &&
                                        choices
                                                .map((x) => x.category.id)
                                                .toSet()
                                                .length >
                                            1
                                    ? c.category.name
                                    : null,
                              ),
                          ],
                          initialValue: _choiceKey,
                          validator: (v) =>
                              v == null ? 'Choose a category.' : null,
                          onChanged: (key) => _choose(
                            choices.firstWhere((c) => _keyOf(c) == key),
                          ),
                        ),
                      if (chosen != null)
                        Padding(
                          padding: const EdgeInsets.only(top: 14),
                          child: MarketplaceCategoryFieldsSection(
                            fields: _requiredFields(chosen),
                            values: _attributes,
                            maxValueLength: limits.attributeValue,
                            onChanged: () => setState(() {}),
                          ),
                        ),
                      const SizedBox(height: 14),
                      ServiceMediaSlots(
                        media: _media,
                        mediaBaseUrl: MarketplaceApi.baseUrl,
                        allowVideo: false,
                        isRequired: true,
                        hint: 'The first photo is the cover customers see.',
                        onError: (message) =>
                            setState(() => _errorMessage = message),
                      ),
                      const SizedBox(height: 16),
                      TextFormField(
                        key: const ValueKey('quick-post-name'),
                        controller: _name,
                        maxLength: limits.title,
                        textCapitalization: TextCapitalization.sentences,
                        decoration: const InputDecoration(
                          labelText: 'Product name *',
                          hintText: 'e.g. Red silk saree',
                          border: OutlineInputBorder(),
                          counterText: '',
                        ),
                        onChanged: (_) => setState(() {}),
                        validator: (v) => (v ?? '').trim().isEmpty
                            ? 'Product name is required.'
                            : null,
                      ),
                      const SizedBox(height: 14),
                      MarketplaceMoneyField(
                        controller: _price,
                        fieldKey: const ValueKey('quick-post-price'),
                        label: 'Price *',
                        onChanged: (_) => setState(() {}),
                      ),
                      const SizedBox(height: 14),
                      Text('Stock *', style: theme.textTheme.titleSmall),
                      const SizedBox(height: 8),
                      StockCountStepper(
                        controller: _stock,
                        fieldKey: const ValueKey('quick-post-stock'),
                        jumps: const [],
                        canLess: _stockValue > 1,
                        canMore: _stockValue < maxQuantity,
                        errorText: _submitted && _stockValue < 1
                            ? 'At least 1.'
                            : null,
                        onTyped: (_) => setState(() {}),
                        onStep: (delta) => setState(
                          () => _stock.text =
                              '${(_stockValue + delta).clamp(1, maxQuantity)}',
                        ),
                      ),
                      const SizedBox(height: 16),
                      // Once another colour / size is added, this one needs its own name too.
                      if (hasVariants) ...[
                        Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Expanded(
                              child: _variantText(
                                _colour,
                                'Colour',
                                'e.g. Maroon',
                                limits.colour,
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              child: _variantText(
                                _size,
                                'Size',
                                'e.g. M',
                                limits.size,
                              ),
                            ),
                          ],
                        ),
                        const SizedBox(height: 14),
                      ],
                      MarketplaceVariantsSection(
                        key: const ValueKey('quick-post-variants'),
                        variants: _variants,
                        title: 'Colours and sizes (optional)',
                        hint:
                            'Sold in more than one colour or size? Add each with its own price and stock.',
                        addLabel: 'Add colour / size',
                        alsoTaken: () =>
                            hasVariants ? [_mainVariant] : const [],
                        mrp: () => null,
                        defaultPrice: () => double.tryParse(_price.text.trim()),
                        limits: limits,
                        maxQuantity: maxQuantity,
                        photoSlots:
                            options?.variantImageSlots ??
                            marketplaceDefaultVariantImageSlots,
                      ),
                      const SizedBox(height: 16),
                      MarketplaceCustomDetailsSection(
                        key: const ValueKey('quick-post-details'),
                        rows: _customDetails,
                        limits: limits,
                        hint:
                            'Anything else buyers should know, e.g. Fabric: Silk.',
                      ),
                      const SizedBox(height: 20),
                      PrimaryButton(
                        label: 'Post now',
                        isLoading: _isPosting,
                        onPressed: _isPosting ? null : _post,
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }

  /// The product's own colour or size, needed once another is added so they can be told apart.
  Widget _variantText(
    TextEditingController controller,
    String label,
    String hint,
    int maxLength,
  ) => TextFormField(
    key: ValueKey('quick-post-${label.toLowerCase()}'),
    controller: controller,
    maxLength: maxLength,
    textCapitalization: TextCapitalization.words,
    decoration: InputDecoration(
      labelText: label,
      hintText: hint,
      border: const OutlineInputBorder(),
      counterText: '',
    ),
    validator: (_) =>
        label == 'Colour' && _clean(_colour) == null && _clean(_size) == null
        ? 'Give this one a colour or size too.'
        : null,
  );
}
