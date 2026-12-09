class AppConstants {
  const AppConstants._();

  /// Where the marketplace operates. Used only when an address has no country of its own — a
  /// saved country is never overwritten with it.
  static const String defaultCountry = 'India';

  /// The Zuno logo (the stack with the name), the same picture as the launcher and web icons.
  static const String logoAsset = 'assets/brand/zuno_logo.png';

  /// Where Super Admin work is done: a separate website, never inside the app.
  static const String adminWebsiteUrl = 'https://zuno-admin-three.vercel.app';

  /// Shown when a Super Admin signs in to the app: their sign-in needs a two-step code, which only
  /// the admin website asks for.
  static const String superAdminUseWebsiteMessage =
      'This is a Super Admin account. Use the admin website: $adminWebsiteUrl';

  static const List<String> selfRegistrableRoles = [
    'Customer',
    'BusinessOwner',
    'Worker',
  ];
}
