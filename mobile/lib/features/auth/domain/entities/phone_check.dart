/// Who sends the code: the server by SMS, or Firebase, which the app asks itself.
enum PhoneCodeProvider {
  sms,
  firebase;

  /// A reply without the field comes from a server that only knows SMS.
  static PhoneCodeProvider parse(Object? value) =>
      value == 'firebase' ? firebase : sms;
}

/// What the server said after it was asked to send a code to a mobile number.
class PhoneCodeSent {
  const PhoneCodeSent({
    required this.required,
    this.phone = '',
    this.alreadyVerified = false,
    this.expiresInSeconds = 0,
    this.resendInSeconds = 0,
    this.testCode,
    this.provider = PhoneCodeProvider.sms,
  });

  /// The server's check is off (or it is an older server): nothing was sent, carry on without a code.
  const PhoneCodeSent.notRequired() : this(required: false);

  factory PhoneCodeSent.fromJson(Map<String, dynamic> json) => PhoneCodeSent(
    // An older reply without the field is treated as a check that is on: it was sent.
    required: json['required'] as bool? ?? true,
    phone: json['phone'] as String? ?? '',
    alreadyVerified: json['alreadyVerified'] as bool? ?? false,
    expiresInSeconds: (json['expiresInSeconds'] as num?)?.toInt() ?? 0,
    resendInSeconds: (json['resendInSeconds'] as num?)?.toInt() ?? 0,
    testCode: json['testCode'] as String?,
    provider: PhoneCodeProvider.parse(json['provider']),
  );

  final bool required;

  /// The 10 digits the code went to.
  final String phone;

  /// The number is already confirmed: no code was sent, and none is needed.
  final bool alreadyVerified;
  final int expiresInSeconds;
  final int resendInSeconds;

  /// The code itself, only while the server sends no real SMS (local runs) — shown so it can be typed.
  final String? testCode;

  /// Firebase: the server sent nothing, and the app asks Firebase for the code.
  final PhoneCodeProvider provider;

  bool get viaFirebase => provider == PhoneCodeProvider.firebase;

  /// The same reply with the Resend wait started again (a Firebase resend is the app's own).
  PhoneCodeSent restarted(int resendInSeconds) => PhoneCodeSent(
    required: required,
    phone: phone,
    alreadyVerified: alreadyVerified,
    expiresInSeconds: expiresInSeconds,
    resendInSeconds: resendInSeconds,
    testCode: testCode,
    provider: provider,
  );
}

/// The signed-in account's mobile and whether it has been confirmed with a code.
class AccountPhone {
  const AccountPhone({
    required this.confirmed,
    required this.checkOn,
    this.phone,
  });

  factory AccountPhone.fromJson(Map<String, dynamic> json) => AccountPhone(
    phone: json['phone'] as String?,
    confirmed: json['confirmed'] as bool? ?? false,
    checkOn: json['checkOn'] as bool? ?? false,
  );

  final String? phone;
  final bool confirmed;

  /// Whether the server sends codes at all. Off, nothing about confirming is shown.
  final bool checkOn;

  /// Asking to confirm makes sense: the check is on and there is an unconfirmed number to confirm.
  bool get needsConfirming => checkOn && !confirmed && phone != null;
}
