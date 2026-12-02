// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'phone_verifier_provider.dart';

// **************************************************************************
// RiverpodGenerator
// **************************************************************************

// GENERATED CODE - DO NOT MODIFY BY HAND
// ignore_for_file: type=lint, type=warning
/// The one Firebase phone check for the app; kept, so a code sent on one screen can be typed on it
/// after a rebuild.

@ProviderFor(phoneVerifier)
final phoneVerifierProvider = PhoneVerifierProvider._();

/// The one Firebase phone check for the app; kept, so a code sent on one screen can be typed on it
/// after a rebuild.

final class PhoneVerifierProvider
    extends $FunctionalProvider<PhoneVerifier, PhoneVerifier, PhoneVerifier>
    with $Provider<PhoneVerifier> {
  /// The one Firebase phone check for the app; kept, so a code sent on one screen can be typed on it
  /// after a rebuild.
  PhoneVerifierProvider._()
    : super(
        from: null,
        argument: null,
        retry: null,
        name: r'phoneVerifierProvider',
        isAutoDispose: false,
        dependencies: null,
        $allTransitiveDependencies: null,
      );

  @override
  String debugGetCreateSourceHash() => _$phoneVerifierHash();

  @$internal
  @override
  $ProviderElement<PhoneVerifier> $createElement($ProviderPointer pointer) =>
      $ProviderElement(pointer);

  @override
  PhoneVerifier create(Ref ref) {
    return phoneVerifier(ref);
  }

  /// {@macro riverpod.override_with_value}
  Override overrideWithValue(PhoneVerifier value) {
    return $ProviderOverride(
      origin: this,
      providerOverride: $SyncValueProvider<PhoneVerifier>(value),
    );
  }
}

String _$phoneVerifierHash() => r'7004c94a6abbd0bf6152c97847494b8bbf93836f';
