import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';
import 'package:zuno/core/constants/app_constants.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

/// What a Super Admin sees after signing in to the app.
///
/// Admin work lives on its own website, never in the app: the app is for customers, businesses
/// and workers. This screen only says where to go and helps get there.
class AdminDashboardShell extends ConsumerWidget {
  const AdminDashboardShell({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Super Admin'),
        actions: [
          IconButton(
            icon: const Icon(Icons.logout),
            tooltip: 'Log out',
            onPressed: () => ref.read(authProvider.notifier).logout(),
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(20),
        children: [
          Text(
            "Zuno's admin is on the website now. Open it in a browser on your computer or phone:",
            style: theme.textTheme.bodyLarge,
          ),
          const SizedBox(height: 16),
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 8, 8),
              child: Row(
                children: [
                  Expanded(
                    child: SelectableText(
                      AppConstants.adminWebsiteUrl,
                      key: const ValueKey('admin-website-address'),
                      style: theme.textTheme.titleMedium,
                    ),
                  ),
                  TextButton.icon(
                    key: const ValueKey('admin-website-copy'),
                    icon: const Icon(Icons.copy_outlined),
                    label: const Text('Copy'),
                    onPressed: () async {
                      final messenger = AppMessenger.of(context);
                      await Clipboard.setData(
                        const ClipboardData(text: AppConstants.adminWebsiteUrl),
                      );
                      messenger.showSuccess('Address copied.');
                    },
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 20),
          PrimaryButton(
            key: const ValueKey('admin-website-open'),
            label: 'Open admin website',
            onPressed: () => launchUrl(
              Uri.parse(AppConstants.adminWebsiteUrl),
              mode: LaunchMode.externalApplication,
            ),
          ),
        ],
      ),
    );
  }
}
