import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/moderation/presentation/providers/moderation_providers.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/empty_state.dart';

/// Profile › Blocked users: everybody this account blocked, each with Unblock.
class BlockedUsersScreen extends ConsumerWidget {
  const BlockedUsersScreen({super.key});

  static Route<void> route() =>
      MaterialPageRoute(builder: (_) => const BlockedUsersScreen());

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final blocked = ref.watch(blockedUsersProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Blocked users')),
      body: blocked.when(
        data: (people) => people.isEmpty
            ? const EmptyState(
                icon: Icons.block,
                title: "You haven't blocked anyone",
                message:
                    "Block somebody from the ⋮ on their post or in a chat. They can't message you, "
                    "and you won't see their posts.",
              )
            : ListView.separated(
                itemCount: people.length,
                separatorBuilder: (_, _) => const Divider(height: 1),
                itemBuilder: (context, i) {
                  final person = people[i];
                  return ListTile(
                    key: ValueKey('blocked-${person.userId}'),
                    leading: const Icon(Icons.person_off_outlined),
                    title: Text(
                      person.name.isEmpty ? 'Zuno user' : person.name,
                    ),
                    trailing: TextButton(
                      key: ValueKey('unblock-${person.userId}'),
                      onPressed: () async {
                        final messenger = AppMessenger.of(context);
                        try {
                          await ref
                              .read(blockedUsersProvider.notifier)
                              .unblock(person.userId);
                          messenger.showSuccess('${person.name} is unblocked.');
                        } catch (error) {
                          messenger.showFailure(error.toString());
                        }
                      },
                      child: const Text('Unblock'),
                    ),
                  );
                },
              ),
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (error, _) => EmptyState(
          icon: Icons.error_outline,
          title: "Couldn't load your blocked list",
          message: error.toString(),
          actionLabel: 'Try again',
          onAction: () => ref.invalidate(blockedUsersProvider),
        ),
      ),
    );
  }
}
