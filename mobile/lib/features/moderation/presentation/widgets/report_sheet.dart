import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/features/moderation/domain/moderation.dart';
import 'package:zuno/features/moderation/presentation/providers/moderation_providers.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/confirm_dialog.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

/// Reports [target]: a reason, optional details, then Submit. Thanks the person once it is sent.
Future<void> showReportSheet(BuildContext context, ReportTarget target) async {
  final messenger = AppMessenger.of(context);
  final thanks = await showModalBottomSheet<String>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => ReportSheet(target: target),
  );
  if (thanks != null) messenger.showSuccess(thanks);
}

/// Asks before blocking [name], then blocks. Returns whether they are now blocked.
Future<bool> confirmAndBlock(
  BuildContext context,
  WidgetRef ref, {
  required String userId,
  required String name,
}) async {
  final messenger = AppMessenger.of(context);
  final yes = await showConfirmDialog(
    context,
    title: 'Block $name?',
    message:
        "They won't be able to message you, and you won't see their posts.",
    confirmLabel: 'Block',
    destructive: true,
  );
  if (!yes) return false;
  try {
    await ref.read(moderationRepositoryProvider).block(userId);
    ref.invalidate(blockedUsersProvider);
    messenger.showSuccess(
      '$name is blocked. Unblock them in Profile, Blocked users.',
    );
    return true;
  } catch (error) {
    messenger.showFailure(error.toString());
    return false;
  }
}

class ReportSheet extends ConsumerStatefulWidget {
  const ReportSheet({required this.target, super.key});

  final ReportTarget target;

  @override
  ConsumerState<ReportSheet> createState() => _ReportSheetState();
}

class _ReportSheetState extends ConsumerState<ReportSheet> {
  final _details = TextEditingController();
  String? _reason;
  bool _sending = false;
  String? _message;

  @override
  void dispose() {
    _details.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final reason = _reason;
    if (reason == null) {
      setState(() => _message = 'Choose a reason.');
      return;
    }
    setState(() {
      _sending = true;
      _message = null;
    });
    final navigator = Navigator.of(context);
    try {
      final thanks = await ref
          .read(moderationRepositoryProvider)
          .report(widget.target, reason: reason, details: _details.text);
      navigator.pop(thanks);
    } catch (error) {
      // The server's own words: already reported, too many today, and so on.
      if (mounted) {
        setState(() {
          _sending = false;
          _message = error.toString();
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final reasons = ref.watch(reportReasonsProvider);

    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 8, 20, 24),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(
              'Report ${widget.target.label}',
              style: theme.textTheme.titleLarge,
            ),
            const SizedBox(height: 4),
            Text(
              "Tell us what's wrong. We review every report within 24 hours. "
              "The person isn't told who reported them.",
              style: theme.textTheme.bodyMedium?.copyWith(
                color: theme.colorScheme.onSurfaceVariant,
              ),
            ),
            const SizedBox(height: 8),
            reasons.when(
              data: (list) => RadioGroup<String>(
                groupValue: _reason,
                onChanged: (value) => setState(() {
                  _reason = value;
                  _message = null;
                }),
                child: Column(
                  children: [
                    for (final r in list)
                      RadioListTile<String>(
                        key: ValueKey('report-reason-${r.code}'),
                        contentPadding: EdgeInsets.zero,
                        value: r.code,
                        title: Text(r.label),
                      ),
                  ],
                ),
              ),
              loading: () => const Padding(
                padding: EdgeInsets.all(16),
                child: Center(child: CircularProgressIndicator()),
              ),
              error: (_, _) => Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: TextButton(
                  onPressed: () => ref.invalidate(reportReasonsProvider),
                  child: const Text(
                    "Couldn't load the reasons. Tap to try again.",
                  ),
                ),
              ),
            ),
            TextField(
              key: const ValueKey('report-details'),
              controller: _details,
              maxLength: 500,
              maxLines: 3,
              minLines: 2,
              decoration: const InputDecoration(
                labelText: 'More details (optional)',
              ),
            ),
            if (_message case final message?) ...[
              const SizedBox(height: 8),
              ServiceFormMessageBanner(
                key: const ValueKey('report-message'),
                message: message,
                color: AppColors.error,
                onColor: theme.colorScheme.onError,
                icon: Icons.error_outline,
              ),
            ],
            const SizedBox(height: 12),
            PrimaryButton(
              key: const ValueKey('report-submit'),
              label: 'Send report',
              isLoading: _sending,
              onPressed: _sending ? null : _send,
            ),
          ],
        ),
      ),
    );
  }
}
