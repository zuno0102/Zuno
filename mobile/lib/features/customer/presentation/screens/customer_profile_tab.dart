import 'dart:async';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_status.dart';
import 'package:zuno/features/booking/presentation/providers/booking_message_providers.dart';
import 'package:zuno/features/booking/presentation/providers/customer_bookings_notifier.dart';
import 'package:zuno/features/customer/presentation/screens/app_permissions_screen.dart';
import 'package:zuno/features/customer/presentation/widgets/edit_account_sheet.dart';
import 'package:zuno/shared/widgets/change_password_sheet.dart';
import 'package:zuno/shared/widgets/help_and_legal_links.dart';
import 'package:zuno/shared/widgets/profile_avatar.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/avatar_crop_screen.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/shared/widgets/confirm_dialog.dart';
import 'package:zuno/features/auth/presentation/widgets/delete_account_sheet.dart';
import 'package:zuno/features/moderation/presentation/screens/blocked_users_screen.dart';

/// The customer's account page.
///
/// Only lists what the app can actually do. A settings row that opens nothing is worse than no row at
/// all — it teaches people the app is unfinished, and they stop trying the ones that work.
class CustomerProfileTab extends ConsumerWidget {
  const CustomerProfileTab({this.shortcuts, super.key});

  /// A band under the header for one side's own shortcuts, e.g. Marketplace's Orders · Wishlist ·
  /// Coupons · Help Center tiles. Null shows none.
  final Widget? shortcuts;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final authValue = ref.watch(authProvider).value;
    final user = authValue is AuthAuthenticated ? authValue.user : null;

    // Flat white sections on the page's grey, a thin gap between them: one title, then short rows
    // with an icon, a name and a chevron — read at a glance, like any shop app's account page.
    return ListView(
      padding: const EdgeInsets.only(bottom: 28),
      children: [
        _Section(
          key: const ValueKey('profile-header'),
          children: [
            _ProfileHeader(
              onEdit: user == null
                  ? null
                  : () async {
                      final saved = await showEditAccountSheet(
                        context,
                        user: user,
                      );
                      if (saved && context.mounted) {
                        context.showSuccessMessage('Your details are saved.');
                      }
                    },
            ),
            const _ActivitySummary(),
            // The one review prompt in the app. With no ratings at all, no business can clear the
            // rating bar that gates Level 3 — so this is where that unblocks.
            const _ReviewPrompt(),
            const SizedBox(height: 16),
          ],
        ),

        if (shortcuts case final band?)
          _Section(key: const ValueKey('profile-shortcuts'), children: [band]),

        _Section(
          title: 'Account settings',
          children: [
            _SettingsRow(
              icon: Icons.person_outline_rounded,
              title: 'Edit profile',
              onTap: user == null
                  ? null
                  : () => showEditAccountSheet(context, user: user),
            ),
            _SettingsRow(
              icon: Icons.lock_outline_rounded,
              title: 'Change password',
              onTap: () => showChangePasswordSheet(context),
            ),
            _SettingsRow(
              icon: Icons.shield_outlined,
              title: 'App permissions',
              onTap: () => pushScreen(context, const AppPermissionsScreen()),
            ),
            _SettingsRow(
              icon: Icons.block,
              title: 'Blocked users',
              onTap: () => pushScreen(context, const BlockedUsersScreen()),
            ),
            _SettingsRow(
              icon: Icons.badge_outlined,
              title: 'Account type',
              // Not a link: nobody can change their own role, and a row that looks tappable and
              // refuses is a worse answer than one that simply states the fact.
              trailingText: user?.role ?? 'Customer',
            ),
          ],
        ),

        _Section(
          title: 'Help and legal',
          children: [
            for (final link in helpAndLegalLinks)
              _SettingsRow(
                icon: link.icon,
                title: link.title,
                onTap: () => link.open(context),
              ),
          ],
        ),

        const _Section(
          title: 'About Zuno',
          children: [
            _AboutText(),
            Padding(
              padding: EdgeInsets.fromLTRB(8, 0, 8, 8),
              child: Align(
                alignment: Alignment.centerLeft,
                child: LicencesLink(),
              ),
            ),
          ],
        ),

        _Section(
          children: [
            _SettingsRow(
              icon: Icons.logout_rounded,
              title: 'Log out',
              isDestructive: true,
              onTap: () => _confirmLogout(context, ref),
            ),
            _SettingsRow(
              icon: Icons.delete_forever_outlined,
              title: 'Delete account',
              isDestructive: true,
              onTap: () => showDeleteAccountSheet(context),
            ),
          ],
        ),
      ],
    );
  }

  /// Asks first.
  ///
  /// Logging out is one tap from the bottom of a page people scroll through, and signing back in
  /// means finding a password. Cheap to confirm, annoying to undo.
  Future<void> _confirmLogout(BuildContext context, WidgetRef ref) async {
    final confirmed = await showConfirmDialog(
      context,
      title: 'Log out?',
      message: 'You will need your password to sign back in.',
      confirmLabel: 'Log out',
      cancelLabel: 'Stay',
      destructive: true,
    );

    if (confirmed) {
      await ref.read(authProvider.notifier).logout();
    }
  }
}

/// Who is signed in, with the way to correct it.
class _ProfileHeader extends ConsumerWidget {
  const _ProfileHeader({required this.onEdit});

  final VoidCallback? onEdit;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final authValue = ref.watch(authProvider).value;
    final user = authValue is AuthAuthenticated ? authValue.user : null;
    final name = user == null
        ? 'Signed in'
        : '${user.firstName} ${user.lastName}'.trim();

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 20, 16, 4),
      child: Row(
        children: [
          const _ProfilePhoto(),
          const SizedBox(width: 14),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  name,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.titleMedium?.copyWith(
                    fontWeight: FontWeight.w700,
                  ),
                ),
                if (user?.email case final email?)
                  Text(
                    email,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                // Said plainly when it is missing: without a number a business cannot ring about a
                // booking, and the customer is the only person who can fix that.
                Text(
                  user?.phoneNumber ??
                      'No mobile number — add one so businesses can call',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: user?.phoneNumber == null
                        ? theme.colorScheme.error
                        : theme.colorScheme.onSurfaceVariant,
                    fontWeight: user?.phoneNumber == null
                        ? FontWeight.w600
                        : null,
                  ),
                ),
                const PhoneConfirmStatus(),
              ],
            ),
          ),
          IconButton(
            onPressed: onEdit,
            icon: const Icon(Icons.edit_outlined, size: 20),
            tooltip: 'Edit your details',
          ),
        ],
      ),
    );
  }
}

/// A line of figures from what the customer has actually done here.
///
/// Counted from bookings and conversations the app has already loaded, so it costs no request. It
/// exists because a profile page with nothing but settings rows tells somebody nothing about
/// themselves.
class _ActivitySummary extends ConsumerWidget {
  const _ActivitySummary();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final bookings = ref.watch(customerBookingsProvider).value ?? const [];
    final threads = ref.watch(bookingThreadsProvider).value ?? const [];

    if (bookings.isEmpty) return const SizedBox.shrink();

    final completed = bookings.where((b) => b.isCompleted).length;
    final active = bookings
        .where((b) => !b.isCompleted && !b.isCancelled)
        .length;

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 14, 16, 0),
      child: Row(
        children: [
          _Stat(label: 'Bookings', value: '${bookings.length}'),
          _Stat(label: 'Under way', value: '$active'),
          _Stat(label: 'Finished', value: '$completed'),
          _Stat(label: 'Chats', value: '${threads.length}', last: true),
        ],
      ).withDividers(theme),
    );
  }
}

extension on Row {
  /// Hairlines between the figures, so they read as one strip rather than four loose numbers.
  Widget withDividers(ThemeData theme) => Container(
    padding: const EdgeInsets.symmetric(vertical: 12),
    decoration: BoxDecoration(
      color: theme.colorScheme.surfaceContainerHighest.withValues(alpha: 0.4),
      borderRadius: BorderRadius.circular(14),
    ),
    child: this,
  );
}

class _Stat extends StatelessWidget {
  const _Stat({required this.label, required this.value, this.last = false});

  final String label;
  final String value;
  final bool last;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Expanded(
      child: DecoratedBox(
        decoration: BoxDecoration(
          border: last
              ? null
              : Border(
                  right: BorderSide(
                    color: theme.colorScheme.outlineVariant.withValues(
                      alpha: 0.5,
                    ),
                  ),
                ),
        ),
        child: Column(
          children: [
            Text(
              value,
              style: theme.textTheme.titleMedium?.copyWith(
                fontWeight: FontWeight.w700,
              ),
            ),
            Text(
              label,
              style: theme.textTheme.labelSmall?.copyWith(
                color: theme.colorScheme.onSurfaceVariant,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// One full-width white band of the page, with an optional bold [title], and a thin gap of the
/// page's own grey above it to set it apart from the one before.
class _Section extends StatelessWidget {
  const _Section({required this.children, this.title, super.key});

  final String? title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final scheme = theme.colorScheme;
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      // A Material, not a coloured box, so the rows' tap ripple shows on it. Lighter than the page
      // in both modes, so each section reads as its own band.
      child: Material(
        color: theme.brightness == Brightness.light
            ? scheme.surfaceContainerLowest
            : scheme.surfaceContainer,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 4),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (title != null)
                Padding(
                  padding: const EdgeInsets.fromLTRB(20, 14, 20, 4),
                  child: Text(
                    title!,
                    style: theme.textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ...children,
            ],
          ),
        ),
      ),
    );
  }
}

/// A short row: an icon in the app's colour, a name, and a chevron where it leads somewhere.
class _SettingsRow extends StatelessWidget {
  const _SettingsRow({
    required this.icon,
    required this.title,
    this.trailingText,
    this.onTap,
    this.isDestructive = false,
  });

  final IconData icon;
  final String title;
  final String? trailingText;
  final VoidCallback? onTap;
  final bool isDestructive;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final scheme = theme.colorScheme;
    final tint = isDestructive ? scheme.error : scheme.primary;

    return ListTile(
      contentPadding: const EdgeInsets.symmetric(horizontal: 20),
      minVerticalPadding: 14,
      horizontalTitleGap: 18,
      leading: Icon(icon, color: tint, size: 24),
      title: Text(
        title,
        style: theme.textTheme.bodyLarge?.copyWith(
          color: isDestructive ? scheme.error : scheme.onSurface,
          fontWeight: FontWeight.w500,
        ),
      ),
      trailing: trailingText != null
          ? Text(
              trailingText!,
              style: theme.textTheme.bodyMedium?.copyWith(
                color: scheme.onSurfaceVariant,
              ),
            )
          // A chevron only where there is somewhere to go.
          : onTap == null || isDestructive
          ? null
          : Icon(Icons.chevron_right_rounded, color: scheme.onSurfaceVariant),
      onTap: onTap,
    );
  }
}

/// What Zuno is, in two lines, under its own title.
class _AboutText extends StatelessWidget {
  const _AboutText();

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 2, 20, 14),
      child: Text(
        'Local services and rentals, booked properly. Every business is verified before it can '
        'take an order, and workers are paid through the same booking.',
        style: theme.textTheme.bodyMedium?.copyWith(
          color: theme.colorScheme.onSurfaceVariant,
          height: 1.45,
        ),
      ),
    );
  }
}

/// Nudges a customer to rate a finished booking.
///
/// Deliberately quiet when they have nothing to rate: a prompt that appears before the customer
/// has ever booked is noise.
class _ReviewPrompt extends ConsumerWidget {
  const _ReviewPrompt();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final bookings = ref.watch(customerBookingsProvider);

    final unrated = bookings.maybeWhen(
      data: (list) => list.where((b) => b.canBeRated).length,
      orElse: () => 0,
    );

    if (unrated == 0) {
      return const SizedBox.shrink();
    }

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 14, 16, 0),
      child: Container(
        padding: const EdgeInsets.all(13),
        decoration: BoxDecoration(
          color: theme.colorScheme.primaryContainer.withValues(alpha: 0.45),
          borderRadius: BorderRadius.circular(12),
        ),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(
              Icons.star_border_rounded,
              size: 19,
              color: theme.colorScheme.primary,
            ),
            const SizedBox(width: 9),
            Expanded(
              child: Text(
                unrated == 1
                    ? 'Rate your finished booking. Your review sits on that event, so the '
                          'next customer knows what they are booking.'
                    : 'You have $unrated finished bookings to rate. Each review sits on its '
                          'own event, so the next customer knows what they are booking.',
                style: theme.textTheme.bodySmall?.copyWith(
                  color: theme.colorScheme.onSurface,
                  height: 1.35,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// The customer's own picture, and the way to change it.
///
/// Tapping it picks from the gallery and uploads. A camera option is deliberately not offered as a
/// second button: the picker already exposes the camera on every phone this targets.
///
/// It carries a camera badge because an avatar that can be changed and one that cannot look
/// identical otherwise — and somebody who cannot find where to add their picture concludes the app
/// has no such feature.
class _ProfilePhoto extends ConsumerStatefulWidget {
  const _ProfilePhoto();

  @override
  ConsumerState<_ProfilePhoto> createState() => _ProfilePhotoState();
}

class _ProfilePhotoState extends ConsumerState<_ProfilePhoto> {
  bool _isUploading = false;

  Future<void> _pick() async {
    final picked = await ImagePicker().pickImage(source: ImageSource.gallery);

    if (picked == null) return;

    // Bytes in, bytes out, exactly as the business logo does it. Reading the picked file is the
    // only approach that works everywhere: on the web `picked.path` is a blob URL rather than a
    // file, so anything path-based fails there. The framing step also does the re-encode that
    // keeps the upload under the server's 5MB cap and converts HEIC.
    final rawBytes = await picked.readAsBytes();
    if (!mounted) return;

    final compressed = await AvatarCropScreen.frame(context, rawBytes);
    if (compressed == null || !mounted) return;

    setState(() => _isUploading = true);
    final messenger = AppMessenger.of(context);

    try {
      final before = ref.read(authProvider).value;
      final previous = before is AuthAuthenticated ? before.user : null;

      await ref.read(authProvider.notifier).updateMyPhoto(bytes: compressed);

      // The new picture has its own address, so the avatar is already showing it by now. This only
      // releases the bytes of the one it replaced, which nothing will ask for again.
      unawaited(ProfileAvatar.evict(previous));

      messenger.showSuccess('Photo updated.');
    } catch (e) {
      if (!mounted) return;
      messenger.showFailure(e.toString().replaceFirst('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _isUploading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final authValue = ref.watch(authProvider).value;
    final user = authValue is AuthAuthenticated ? authValue.user : null;

    return GestureDetector(
      onTap: _isUploading ? null : _pick,
      child: Stack(
        children: [
          ProfileAvatar(user: user, radius: 30),
          Positioned(
            right: 0,
            bottom: 0,
            child: Container(
              padding: const EdgeInsets.all(3),
              decoration: BoxDecoration(
                color: theme.colorScheme.primary,
                shape: BoxShape.circle,
                border: Border.all(color: theme.colorScheme.surface, width: 2),
              ),
              child: _isUploading
                  ? SizedBox(
                      width: 11,
                      height: 11,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: theme.colorScheme.onPrimary,
                      ),
                    )
                  : Icon(
                      Icons.camera_alt,
                      size: 11,
                      color: theme.colorScheme.onPrimary,
                    ),
            ),
          ),
        ],
      ),
    );
  }
}
