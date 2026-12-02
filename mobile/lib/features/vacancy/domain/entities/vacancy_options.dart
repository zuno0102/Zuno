import 'package:zuno/core/store_billing/store_purchaser.dart';

/// Everything the vacancy forms need from the server — job types and prices from its tables, and
/// the upload rules from its settings — so none of it is built into the app.
class VacancyOptions {
  const VacancyOptions({
    required this.jobTypes,
    required this.feePlans,
    required this.allowedFileExtensions,
    required this.maxFileSizeBytes,
    this.googlePlayBilling = false,
    this.appStoreBilling = false,
  });

  final List<VacancyJobType> jobTypes;
  final List<VacancyFeePlan> feePlans;

  /// "pdf", "jpg" … — what a File field's picker offers.
  final List<String> allowedFileExtensions;
  final int maxFileSizeBytes;

  /// Whether the server takes Google Play and App Store purchases (each store's billing is set up).
  final bool googlePlayBilling;
  final bool appStoreBilling;

  /// Whether the server takes purchases from [channel]'s store.
  bool sellsIn(StoreChannel channel) => switch (channel) {
    StoreChannel.googlePlay => googlePlayBilling,
    StoreChannel.appStore => appStoreBilling,
  };
}

class VacancyJobType {
  const VacancyJobType({
    required this.id,
    required this.name,
    required this.hasFixedLength,
  });

  final String id;
  final String name;

  /// A contract or internship: the form must ask how many months.
  final bool hasFixedLength;
}

class VacancyFeePlan {
  const VacancyFeePlan({
    required this.id,
    required this.name,
    required this.amount,
    required this.listingDays,
    this.playProductId,
    this.appStoreProductId,
    this.displayAppPrice,
  });

  final String id;
  final String name;
  final double amount;
  final int listingDays;

  /// The product it is sold as in the Android app (Google Play); null when not sold there.
  final String? playProductId;

  /// The product it is sold as in the iPhone app (App Store); null when not sold there.
  final String? appStoreProductId;

  /// The in-app price for the website to mention, e.g. "₹129"; text set by the Super Admin.
  final String? displayAppPrice;

  /// The product this is sold as in [channel]'s store.
  String? productFor(StoreChannel channel) => switch (channel) {
    StoreChannel.googlePlay => playProductId,
    StoreChannel.appStore => appStoreProductId,
  };
}
