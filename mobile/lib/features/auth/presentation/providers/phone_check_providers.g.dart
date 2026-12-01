// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'phone_check_providers.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning

@ProviderFor(phoneCheckRepository)
final phoneCheckRepositoryProvider = PhoneCheckRepositoryProvider._();

final class PhoneCheckRepositoryProvider
    extends
        $FunctionalProvider<
          PhoneCheckRepository,
          PhoneCheckRepository,
          PhoneCheckRepository
        >
    with $Provider<PhoneCheckRepository> {
  PhoneCheckRepositoryProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'phoneCheckRepositoryProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$phoneCheckRepositoryHash();

  @$internal
  @override
  $ProviderElement<PhoneCheckRepository> $createElement(
    $ProviderPointer pointer,
  ) => $ProviderElement(pointer);

  @override
  PhoneCheckRepository create(Ref ref) {
    return phoneCheckRepository(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(PhoneCheckRepository value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<PhoneCheckRepository>(value),
    );
  }
}

String _$phoneCheckRepositoryHash() =>
    r'a26f39d3e4f8718f23b2e94a081da58a1a76775b';

/// The signed-in account's mobile and whether it is confirmed — for the Profile row.

@ProviderFor(myPhone)
final myPhoneProvider = MyPhoneProvider._();

/// The signed-in account's mobile and whether it is confirmed — for the Profile row.

final class MyPhoneProvider
    extends
        $FunctionalProvider<
          AsyncValue<AccountPhone>,
          AccountPhone,
          FutureOr<AccountPhone>
        >
    with $FutureModifier<AccountPhone>, $FutureProvider<AccountPhone> {
  /// The signed-in account's mobile and whether it is confirmed — for the Profile row.
  MyPhoneProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'myPhoneProvider',
        isAutoDispose: true,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$myPhoneHash();

  @$internal
  @override
  $FutureProviderElement<AccountPhone> $createElement(
    $ProviderPointer pointer,
  ) => $FutureProviderElement(pointer);

  @override
  FutureOr<AccountPhone> create(Ref ref) {
    return myPhone(ref);
  }
}

String _$myPhoneHash() => r'a8eda0d7700f5442935ea09fb32dc6dc8adb76ec';
