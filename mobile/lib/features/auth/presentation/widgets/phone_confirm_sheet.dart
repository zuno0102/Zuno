import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';
import 'package:zuno/core/phone_verification/phone_verifier_provider.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/core/utils/formatting.dart';
import 'package:zuno/core/utils/validators.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/phone_check_providers.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_code_entry.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

/// Confirms the signed-in account's mobile with an SMS code; true once it is confirmed.
///
/// Says "Mobile number confirmed." itself when it is, so every caller reads the same.
Future<bool> showPhoneConfirmSheet(
  BuildContext context, {
  required String? phone,
}) async {
  final messenger = AppMessenger.of(context);
  final confirmed = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => PhoneConfirmSheet(phone: phone),
  );
  if (confirmed ?? false) messenger.showSuccess('Mobile number confirmed.');
  return confirmed ?? false;
}

class PhoneConfirmSheet extends ConsumerStatefulWidget {
  const PhoneConfirmSheet({required this.phone, super.key});

  /// The account's number as it stands; null when it has none, which goes straight to typing one.
  final String? phone;

  @override
  ConsumerState<PhoneConfirmSheet> createState() => _PhoneConfirmSheetState();
}

class _PhoneConfirmSheetState extends ConsumerState<PhoneConfirmSheet> {
  final _numberKey = GlobalKey<FormFieldState<String>>();
  final _number = TextEditingController();
  final _code = TextEditingController();

  /// Typing another number instead of the account's own.
  late bool _differentNumber = widget.phone == null;
  PhoneCodeSent? _sent;
  bool _isSending = false;
  bool _isVerifying = false;
  String? _message;

  /// Firebase sends the code itself when the server says so; this hears the phone read it.
  late final PhoneVerifier _verifier = ref.read(phoneVerifierProvider);
  StreamSubscription<String?>? _autoRead;

  @override
  void initState() {
    super.initState();
    _autoRead = _verifier.autoVerified.listen((code) {
      if (!mounted || !(_sent?.viaFirebase ?? false)) return;
      if (code != null) _code.text = code;
      _verify(readByPhone: true);
    });
  }

  @override
  void dispose() {
    _autoRead?.cancel();
    _verifier.reset();
    _number.dispose();
    _code.dispose();
    super.dispose();
  }

  String? get _target => _differentNumber
      ? Validators.indianMobileDigits(_number.text)
      : widget.phone;

  Future<void> _send() async {
    if (_differentNumber && !(_numberKey.currentState?.validate() ?? false)) {
      return;
    }
    final phone = _target;
    if (phone == null) return;
    FocusScope.of(context).unfocus();
    setState(() {
      _isSending = true;
      _message = null;
    });
    try {
      // Resend after Firebase sent it: Firebase is asked again, the server has nothing to add.
      final current = _sent;
      final resendingFirebase =
          current != null && current.viaFirebase && current.phone == phone;
      var sent = resendingFirebase
          ? current
          : await ref.read(phoneCheckRepositoryProvider).sendMyCode(phone);
      if (!mounted) return;
      if (sent.alreadyVerified) {
        await _finish();
        return;
      }
      if (sent.viaFirebase) {
        await _verifier.send(phone, resend: resendingFirebase);
        sent = sent.restarted(
          sent.resendInSeconds > 0 && !resendingFirebase
              ? sent.resendInSeconds
              : firebaseResendSeconds,
        );
        if (!mounted) return;
      }
      _code.clear();
      setState(() => _sent = sent);
    } catch (e) {
      if (mounted) setState(() => _message = e.toString());
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  Future<void> _verify({bool readByPhone = false}) async {
    if (_isVerifying) return;
    final phone = _sent?.phone;
    final code = _code.text.trim();
    if (phone == null) return;
    if (code.isEmpty && !readByPhone) {
      setState(() => _message = 'Enter the code we sent.');
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() {
      _isVerifying = true;
      _message = null;
    });
    try {
      // Firebase sent it: Firebase checks the code, and its proof goes to the server instead.
      final firebaseIdToken = (_sent?.viaFirebase ?? false)
          ? await _verifier.confirm(code)
          : null;
      await ref
          .read(phoneCheckRepositoryProvider)
          .verifyMyCode(
            phone,
            code: firebaseIdToken == null ? code : null,
            firebaseIdToken: firebaseIdToken,
          );
      if (!mounted) return;
      await _finish();
    } catch (e) {
      if (mounted) setState(() => _message = e.toString());
    } finally {
      if (mounted) setState(() => _isVerifying = false);
    }
  }

  /// The account is read again, so every screen shows the number (possibly a new one) as confirmed.
  Future<void> _finish() async {
    ref.invalidate(myPhoneProvider);
    try {
      await ref.read(authProvider.notifier).refreshUser();
    } catch (_) {
      // Confirmed on the server either way; the next read of the account picks it up.
    }
    if (mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodyMedium?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );

    return Padding(
      padding: EdgeInsets.only(
        bottom: MediaQuery.of(context).viewInsets.bottom,
      ),
      child: SingleChildScrollView(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 18, 20, 24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                'Confirm your mobile number',
                style: theme.textTheme.titleMedium?.copyWith(
                  fontWeight: FontWeight.w700,
                ),
              ),
              const SizedBox(height: 10),
              if (_sent case final sent?) ...[
                PhoneCodeEntry(
                  sent: sent,
                  controller: _code,
                  verifyLabel: 'Verify',
                  onVerify: _verify,
                  onResend: _send,
                  message: _message,
                  isVerifying: _isVerifying,
                  isResending: _isSending,
                  onChanged: () {
                    if (_message != null) setState(() => _message = null);
                  },
                ),
                Center(
                  child: TextButton(
                    key: const ValueKey('phone-change-number'),
                    onPressed: () {
                      _verifier.reset();
                      setState(() {
                        _sent = null;
                        _message = null;
                      });
                    },
                    child: const Text('Change number'),
                  ),
                ),
              ] else ...[
                if (_differentNumber)
                  TextFormField(
                    key: _numberKey,
                    controller: _number,
                    autofocus: true,
                    keyboardType: TextInputType.phone,
                    inputFormatters: [
                      FilteringTextInputFormatter.digitsOnly,
                      LengthLimitingTextInputFormatter(10),
                    ],
                    onChanged: (_) {
                      if (_message != null) setState(() => _message = null);
                    },
                    decoration: const InputDecoration(
                      labelText: 'Mobile number',
                      helperText:
                          'Customers and businesses reach you on this number.',
                      border: OutlineInputBorder(),
                      counterText: '',
                    ),
                    validator: (value) => Validators.requiredIndianMobile(
                      value,
                      missing: 'Enter your mobile number.',
                    ),
                  )
                else
                  Text.rich(
                    TextSpan(
                      text: "We'll send a code to ",
                      children: [
                        TextSpan(
                          text: formatIndianMobile(widget.phone!),
                          style: TextStyle(
                            fontWeight: FontWeight.w700,
                            color: theme.colorScheme.onSurface,
                          ),
                        ),
                        const TextSpan(
                          text:
                              '. Customers and businesses reach you on this number.',
                        ),
                      ],
                    ),
                    key: const ValueKey('phone-confirm-intro'),
                    style: muted,
                  ),
                if (_message case final message?) ...[
                  const SizedBox(height: 12),
                  ServiceFormMessageBanner(
                    key: const ValueKey('phone-code-message'),
                    message: message,
                    color: AppColors.error,
                    onColor: theme.colorScheme.onError,
                    icon: Icons.error_outline,
                  ),
                ],
                const SizedBox(height: 16),
                PrimaryButton(
                  label: 'Send code',
                  onPressed: _send,
                  isLoading: _isSending,
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  key: const ValueKey('phone-confirm-later'),
                  onPressed: () => Navigator.of(context).pop(false),
                  child: const Text('Later'),
                ),
                if (!_differentNumber)
                  Center(
                    child: TextButton(
                      key: const ValueKey('phone-confirm-different'),
                      onPressed: () => setState(() => _differentNumber = true),
                      child: const Text('Use a different number'),
                    ),
                  ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
