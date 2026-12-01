import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/features/auth/presentation/providers/phone_check_providers.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_sheet.dart';

/// Whether the account's mobile is confirmed, on the Profile; tapping an unconfirmed one confirms it.
///
/// Shows nothing while the server's check is off, while it loads, or when there is no number — the
/// row beside it already says a number is missing.
class PhoneConfirmStatus extends ConsumerWidget {
  const PhoneConfirmStatus({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final phone = ref.watch(myPhoneProvider).value;
    if (phone == null || !phone.checkOn || phone.phone == null) {
      return const SizedBox.shrink();
    }

    final theme = Theme.of(context);
    final style = theme.textTheme.labelMedium?.copyWith(
      fontWeight: FontWeight.w700,
    );

    if (phone.confirmed) {
      final color = AppColors.status(StatusTone.success, theme.brightness);
      return Row(
        key: const ValueKey('phone-status-confirmed'),
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(Icons.verified_rounded, size: 15, color: color),
          const SizedBox(width: 4),
          Text('Mobile confirmed', style: style?.copyWith(color: color)),
        ],
      );
    }

    final color = AppColors.status(StatusTone.progress, theme.brightness);
    return InkWell(
      key: const ValueKey('phone-status-unconfirmed'),
      borderRadius: BorderRadius.circular(6),
      onTap: () => showPhoneConfirmSheet(context, phone: phone.phone),
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.error_outline, size: 15, color: color),
            const SizedBox(width: 4),
            Flexible(
              child: Text(
                'Mobile not confirmed · Confirm',
                style: style?.copyWith(color: color),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
