import 'package:flutter/material.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/features/moderation/presentation/screens/blocked_users_screen.dart';

/// The way into Blocked users, on every role's Profile, shaped like the App permissions link.
class BlockedUsersLink extends StatelessWidget {
  const BlockedUsersLink({super.key});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Card(
      key: const ValueKey('blocked-users-link'),
      margin: EdgeInsets.zero,
      child: ListTile(
        leading: Icon(Icons.block, color: theme.colorScheme.onSurfaceVariant),
        title: const Text('Blocked users'),
        subtitle: const Text('People who can’t message you'),
        trailing: Icon(
          Icons.chevron_right,
          size: 18,
          color: theme.colorScheme.onSurfaceVariant,
        ),
        onTap: () => pushScreen(context, const BlockedUsersScreen()),
      ),
    );
  }
}
