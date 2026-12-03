import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/catalog/domain/entities/district.dart';
import 'package:zuno/features/marketplace/presentation/providers/marketplace_providers.dart';

/// Said when the business's registered address does not tell its district.
const marketplaceNoAddressMessage =
    'Add your business address in your profile. Your posts are shown where your business is.';

/// What stops a post being placed where the business is, or null — shared by the full post form
/// and Quick post, so both say the same thing.
///
/// Waits while the business's place is still being worked out: posting early is not "no address".
/// A lookup that failed asks to try again; only an address that truly cannot be placed sends the
/// business to its profile. [keptDistrictId] is where an old post already is: it keeps that place
/// when the address cannot give one.
Future<String?> marketplaceBusinessPlaceProblem(
  WidgetRef ref, {
  String? keptDistrictId,
}) async {
  final District? district;
  try {
    // The answer waited for, not read again after: with no one watching, the lookup may already
    // have been let go, and a second read would start it over and say "no address".
    district = await ref.read(marketplaceBusinessDistrictProvider.future);
  } on Object catch (error) {
    if (keptDistrictId != null) return null;
    return error is BusinessPlaceUncheckedException
        ? error.toString()
        : const BusinessPlaceUncheckedException().toString();
  }
  return district == null && keptDistrictId == null
      ? marketplaceNoAddressMessage
      : null;
}
