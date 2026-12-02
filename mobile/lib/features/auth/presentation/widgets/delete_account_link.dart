import 'package:flutter/material.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/features/auth/presentation/widgets/delete_account_sheet.dart';

/// "Delete account", at the foot of a profile: the in-app way Google Play asks every app to offer.
class DeleteAccountLink extends StatelessWidget {
  const DeleteAccountLink({super.key});

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.centerLeft,
      child: TextButton.icon(
        key: const ValueKey('profile-delete-account'),
        style: TextButton.styleFrom(foregroundColor: AppColors.error),
        icon: const Icon(Icons.delete_forever_outlined),
        label: const Text('Delete account'),
        onPressed: () => showDeleteAccountSheet(context),
      ),
    );
  }
}
