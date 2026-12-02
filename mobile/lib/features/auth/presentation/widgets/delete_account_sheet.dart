import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

/// Deletes the signed-in account, after saying what goes and what is kept and asking for the
/// password again. Signs out and says so once it is done.
Future<void> showDeleteAccountSheet(BuildContext context) async {
  final messenger = AppMessenger.of(context);
  final deleted = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => const DeleteAccountSheet(),
  );
  if (deleted ?? false) messenger.showSuccess('Your account is deleted.');
}

class DeleteAccountSheet extends ConsumerStatefulWidget {
  const DeleteAccountSheet({super.key});

  @override
  ConsumerState<DeleteAccountSheet> createState() => _DeleteAccountSheetState();
}

class _DeleteAccountSheetState extends ConsumerState<DeleteAccountSheet> {
  final _password = TextEditingController();
  bool _understood = false;
  bool _hidden = true;
  bool _isDeleting = false;
  String? _message;

  @override
  void dispose() {
    _password.dispose();
    super.dispose();
  }

  Future<void> _delete() async {
    if (_password.text.isEmpty) {
      setState(() => _message = 'Enter your password to delete your account.');
      return;
    }
    if (!_understood) {
      setState(
        () => _message = 'Tick the box to confirm you want to delete your account.',
      );
      return;
    }

    setState(() {
      _isDeleting = true;
      _message = null;
    });

    final navigator = Navigator.of(context);
    final auth = ref.read(authProvider.notifier);
    try {
      await ref
          .read(authRepositoryProvider)
          .deleteMyAccount(password: _password.text);
    } catch (error) {
      // The server's own words: what to finish first, or that the password is wrong.
      if (mounted) {
        setState(() {
          _isDeleting = false;
          _message = error.toString();
        });
      }
      return;
    }

    navigator.pop(true);
    // Already signed out on the server; this clears the phone's copy of the session.
    await auth.logout();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodyMedium?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );

    return Padding(
      padding: EdgeInsets.only(
        bottom: MediaQuery.viewInsetsOf(context).bottom,
      ),
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 8, 20, 24),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          mainAxisSize: MainAxisSize.min,
          children: [
            Text('Delete your account', style: theme.textTheme.titleLarge),
            const SizedBox(height: 12),
            Text('This removes:', style: theme.textTheme.titleSmall),
            const SizedBox(height: 4),
            Text(
              '• Your name, email, mobile, photo and saved addresses\n'
              '• Your services, rent items, Marketplace posts and job posts, which go offline\n'
              '• Your bank and UPI details, and your notifications',
              style: muted,
            ),
            const SizedBox(height: 12),
            Text('This is kept, with no name on it:', style: theme.textTheme.titleSmall),
            const SizedBox(height: 4),
            Text(
              'Past bookings, orders, payments and wages, because the law asks us to keep them. '
              'Reviews you wrote show as "Deleted user".',
              style: muted,
            ),
            const SizedBox(height: 12),
            Text(
              "It can't be undone. You can sign up again later with the same email or mobile, "
              'as a new account.',
              style: muted,
            ),
            const SizedBox(height: 16),
            TextField(
              key: const ValueKey('delete-account-password'),
              controller: _password,
              obscureText: _hidden,
              autofillHints: const [AutofillHints.password],
              onChanged: (_) {
                if (_message != null) setState(() => _message = null);
              },
              decoration: InputDecoration(
                labelText: 'Your password',
                suffixIcon: IconButton(
                  tooltip: _hidden ? 'Show password' : 'Hide password',
                  icon: Icon(
                    _hidden ? Icons.visibility_outlined : Icons.visibility_off_outlined,
                  ),
                  onPressed: () => setState(() => _hidden = !_hidden),
                ),
              ),
            ),
            const SizedBox(height: 8),
            CheckboxListTile(
              key: const ValueKey('delete-account-understood'),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              value: _understood,
              onChanged: (value) => setState(() {
                _understood = value ?? false;
                _message = null;
              }),
              title: const Text(
                "I understand my account is deleted for good and can't be brought back.",
              ),
            ),
            if (_message case final message?) ...[
              const SizedBox(height: 8),
              ServiceFormMessageBanner(
                key: const ValueKey('delete-account-message'),
                message: message,
                color: AppColors.error,
                onColor: theme.colorScheme.onError,
                icon: Icons.error_outline,
              ),
            ],
            const SizedBox(height: 16),
            FilledButton(
              key: const ValueKey('delete-account-confirm'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.error,
                foregroundColor: theme.colorScheme.onError,
              ),
              onPressed: _isDeleting ? null : _delete,
              child: _isDeleting
                  ? const ButtonSpinner()
                  : const Text('Delete my account'),
            ),
            const SizedBox(height: 8),
            TextButton(
              onPressed: _isDeleting ? null : () => Navigator.of(context).pop(false),
              child: const Text('Keep my account'),
            ),
          ],
        ),
      ),
    );
  }
}
