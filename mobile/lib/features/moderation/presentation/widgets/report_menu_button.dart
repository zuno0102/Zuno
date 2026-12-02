import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/moderation/domain/moderation.dart';
import 'package:zuno/features/moderation/presentation/widgets/report_sheet.dart';

/// The ⋮ on anything people post: Report, and Block the person behind it when [blockName] is given.
/// Shown only for other people's content: never on your own.
class ReportMenuButton extends ConsumerWidget {
  const ReportMenuButton({
    required this.target,
    this.blockName,
    this.onBlocked,
    this.color,
    super.key,
  });

  final ReportTarget target;

  /// The person's name for "Block …"; null leaves Block out (there is nobody behind it to block).
  final String? blockName;

  /// Called once the person is blocked, so a screen can close or hide what it showed.
  final VoidCallback? onBlocked;

  final Color? color;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final ownerId = target.reportedUserId;
    final canBlock = blockName != null && ownerId != null && ownerId.isNotEmpty;

    return PopupMenuButton<String>(
      key: ValueKey('report-menu-${target.contentId}'),
      tooltip: 'More',
      icon: Icon(Icons.more_vert, color: color),
      onSelected: (choice) async {
        if (choice == 'report') {
          await showReportSheet(context, target);
        } else if (choice == 'block' && canBlock) {
          final blocked = await confirmAndBlock(
            context,
            ref,
            userId: ownerId,
            name: blockName!,
          );
          if (blocked) onBlocked?.call();
        }
      },
      itemBuilder: (_) => [
        const PopupMenuItem(
          value: 'report',
          child: ListTile(
            contentPadding: EdgeInsets.zero,
            leading: Icon(Icons.flag_outlined),
            title: Text('Report'),
          ),
        ),
        if (canBlock)
          PopupMenuItem(
            value: 'block',
            child: ListTile(
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.block),
              title: Text('Block $blockName'),
            ),
          ),
      ],
    );
  }
}
