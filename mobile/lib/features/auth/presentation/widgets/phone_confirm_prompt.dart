import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';
import 'package:zuno/features/auth/presentation/providers/phone_check_providers.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_sheet.dart';

/// Asks an account whose mobile was never checked to confirm it — once, after sign-in.
///
/// Wraps a signed-in home screen and otherwise shows it untouched. Once asked, the account is never
/// asked again on this phone whatever the answer: Later means later, and Profile keeps the way back.
/// Nothing is asked while the server's check is off, so turning it on later still reaches everybody.
class PhoneConfirmPrompt extends ConsumerStatefulWidget {
  const PhoneConfirmPrompt({required this.child, super.key});

  final Widget child;

  /// Remembers, per account, that it has been asked.
  static String askedKey(String userId) => 'phone_confirm_asked_$userId';

  @override
  ConsumerState<PhoneConfirmPrompt> createState() => _PhoneConfirmPromptState();
}

class _PhoneConfirmPromptState extends ConsumerState<PhoneConfirmPrompt> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _maybeAsk());
  }

  Future<void> _maybeAsk() async {
    try {
      final user = switch (await ref.read(authProvider.future)) {
        AuthAuthenticated(:final user) => user,
        _ => null,
      };
      if (user == null || user.phoneNumberConfirmed || !mounted) return;

      final prefs = await SharedPreferences.getInstance();
      final key = PhoneConfirmPrompt.askedKey(user.id);
      if (prefs.getBool(key) ?? false) return;

      final phone = await ref.read(phoneCheckRepositoryProvider).getMyPhone();
      if (!phone.needsConfirming || !mounted) return;

      // Never on top of another sheet: a new account is also asked for its area at the same moment,
      // and two sheets stacked hide each other's buttons. Asked once the screen is clear.
      if (!await _waitUntilNothingOnTop() || !mounted) return;

      await prefs.setBool(key, true);
      if (!mounted) return;
      await showPhoneConfirmSheet(context, phone: phone.phone);
    } catch (_) {
      // A failed check asks nothing now; the next launch tries again, and Profile has the way in.
    }
  }

  /// How long the home must stay with nothing above it before the sheet opens, so a sheet another
  /// part of the home opens in the same moment is seen first and not covered.
  static const _settle = Duration(seconds: 1);
  static const _poll = Duration(milliseconds: 250);

  /// Waits until this home screen is the top route (no sheet or dialog above it) for [_settle].
  /// False when the screen goes away first.
  Future<bool> _waitUntilNothingOnTop() async {
    var clearFor = Duration.zero;
    while (true) {
      if (!mounted) return false;
      final onTop = ModalRoute.of(context)?.isCurrent ?? true;
      clearFor = onTop ? clearFor + _poll : Duration.zero;
      if (clearFor >= _settle) return true;
      await Future<void>.delayed(_poll);
    }
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
