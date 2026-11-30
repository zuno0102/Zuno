class AppConstants {
  const AppConstants._();

  /// Where the marketplace operates. Used only when an address has no country of its own — a
  /// saved country is never overwritten with it.
  static const String defaultCountry = 'India';

  /// The Zuno logo (the stack with the name), the same picture as the launcher and web icons.
  static const String logoAsset = 'assets/brand/zuno_logo.png';

  static const List<String> selfRegistrableRoles = [
    'Customer',
    'BusinessOwner',
    'Worker',
  ];
}
