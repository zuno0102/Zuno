import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/core/utils/formatting.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

/// Typing back the SMS code: where it went, the code box, the main button, Resend after a wait.
///
/// Used by sign-up and by confirming the signed-in account's number, so both read the same. The
/// parent owns [controller] and the server calls; this widget only counts down to Resend, which
/// starts again whenever a new [sent] arrives.
class PhoneCodeEntry extends StatefulWidget {
  const PhoneCodeEntry({
    required this.sent,
    required this.controller,
    required this.verifyLabel,
    required this.onVerify,
    required this.onResend,
    this.message,
    this.isVerifying = false,
    this.isResending = false,
    this.onChanged,
    super.key,
  });

  final PhoneCodeSent sent;
  final TextEditingController controller;
  final String verifyLabel;
  final VoidCallback onVerify;
  final VoidCallback onResend;

  /// The server's answer to show above the button (a wrong or expired code, too many asks).
  final String? message;
  final bool isVerifying;
  final bool isResending;

  /// Typing — the parent clears [message] with it.
  final VoidCallback? onChanged;

  @override
  State<PhoneCodeEntry> createState() => _PhoneCodeEntryState();
}

class _PhoneCodeEntryState extends State<PhoneCodeEntry> {
  int _resendIn = 0;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _startCountdown();
  }

  @override
  void didUpdateWidget(PhoneCodeEntry oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.sent, widget.sent)) _startCountdown();
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  void _startCountdown() {
    _timer?.cancel();
    _resendIn = widget.sent.resendInSeconds;
    if (_resendIn <= 0) return;
    _timer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (!mounted) return timer.cancel();
      setState(() => _resendIn--);
      if (_resendIn <= 0) timer.cancel();
    });
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodyMedium?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    final minutes = (widget.sent.expiresInSeconds / 60).ceil();

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text.rich(
          TextSpan(
            text: 'We sent a 6-digit code to ',
            children: [
              TextSpan(
                text: formatIndianMobile(widget.sent.phone),
                style: TextStyle(
                  fontWeight: FontWeight.w700,
                  color: theme.colorScheme.onSurface,
                ),
              ),
              const TextSpan(text: '.'),
            ],
          ),
          key: const ValueKey('phone-code-sent-to'),
          style: muted,
        ),
        const SizedBox(height: 14),
        TextField(
          key: const ValueKey('phone-code'),
          controller: widget.controller,
          autofocus: true,
          keyboardType: TextInputType.number,
          textAlign: TextAlign.center,
          autofillHints: const [AutofillHints.oneTimeCode],
          inputFormatters: [
            FilteringTextInputFormatter.digitsOnly,
            LengthLimitingTextInputFormatter(8),
          ],
          style: theme.textTheme.headlineSmall?.copyWith(letterSpacing: 8),
          onChanged: (_) => widget.onChanged?.call(),
          onSubmitted: (_) => widget.onVerify(),
          decoration: const InputDecoration(
            labelText: 'Code',
            border: OutlineInputBorder(),
            counterText: '',
          ),
        ),
        if (minutes > 0) ...[
          const SizedBox(height: 6),
          Text(
            'The code works for $minutes ${minutes == 1 ? 'minute' : 'minutes'}.',
            style: theme.textTheme.bodySmall?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
        ],
        // No SMS is sent on a local run: the server hands the code back so the step can be tried.
        if (widget.sent.testCode case final code?) ...[
          const SizedBox(height: 6),
          Text(
            'Test code: $code',
            key: const ValueKey('phone-test-code'),
            style: theme.textTheme.bodySmall?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
        ],
        if (widget.message case final message?) ...[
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
          label: widget.verifyLabel,
          onPressed: widget.onVerify,
          isLoading: widget.isVerifying,
        ),
        const SizedBox(height: 4),
        Center(
          child: TextButton(
            key: const ValueKey('phone-code-resend'),
            onPressed: _resendIn > 0 || widget.isResending
                ? null
                : widget.onResend,
            child: Text(_resendIn > 0 ? 'Resend in ${_resendIn}s' : 'Resend'),
          ),
        ),
      ],
    );
  }
}
