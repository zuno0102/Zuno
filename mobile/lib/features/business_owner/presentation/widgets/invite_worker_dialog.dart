import 'package:zuno/core/utils/formatting.dart';
import 'package:flutter/material.dart';
import 'package:zuno/shared/widgets/detail_row.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:zuno/features/business_owner/domain/entities/business_worker.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_workers_notifier.dart';
import 'package:zuno/features/hiring_post/domain/entities/hiring_post.dart';
import 'package:zuno/features/hiring_post/presentation/providers/business_hiring_posts_notifier.dart';
import 'package:zuno/features/catalog/presentation/providers/catalog_providers.dart';
import 'package:zuno/features/business_owner/presentation/providers/business_services_notifier.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/core/utils/validators.dart';
import 'package:zuno/features/business_owner/presentation/widgets/service_form_message_banner.dart';
import 'package:zuno/shared/widgets/app_messages.dart';
import 'package:zuno/shared/widgets/select_field.dart';

/// Invites someone by email or phone, suggesting the business's own workers as they type.
///
/// [post] pins the invite to one job. Passing it is what the crew section on a hiring post
/// does — the job is already known there, so the picker would only be asking a question that
/// has already been answered.
/// A sheet rather than a dialog, because offering a date asks for four fields and two of them
/// open a keyboard. A centred dialog is squeezed from both ends by that keyboard and leaves a
/// couple of readable lines; a sheet rises with it and keeps the form reachable.
Future<void> showInviteWorkerDialog(BuildContext context, {HiringPost? post}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (context) => _InviteWorkerDialog(post: post),
  );
}

class _InviteWorkerDialog extends ConsumerStatefulWidget {
  const _InviteWorkerDialog({this.post});

  /// When set, the invite goes to this job and the job picker is hidden.
  final HiringPost? post;

  @override
  ConsumerState<_InviteWorkerDialog> createState() =>
      _InviteWorkerDialogState();
}

class _InviteWorkerDialogState extends ConsumerState<_InviteWorkerDialog> {
  final _formKey = GlobalKey<FormState>();
  String _identifier = '';

  /// Null means "just add them to my workers list". Otherwise the invite is for one
  /// specific job, which is what gives the worker a date, time, place and rate to judge.
  String? _selectedPostId;

  /// Sentinel for the "a new date" row, which is not a job id because the job does not exist
  /// yet — the server raises it from the date and pay given below.
  static const _newDateOption = '__new_date__';

  /// Set only while [_newDateOption] is chosen.
  DateTime? _newDate;
  String _newDatePay = '';

  /// What kind of work, and where. Both optional — the offer stands without them — but a worker
  /// deciding on a day wants to know what they are being asked to do and where to turn up.
  String? _newCategoryId;
  String _newArea = '';

  bool get _isNewDate => _selectedPostId == _newDateOption;

  bool _isSubmitting = false;
  String? _errorMessage;

  /// True when the dialog was opened from a job, so that job is fixed.
  bool get _isPinnedToPost => widget.post != null;

  @override
  void initState() {
    super.initState();
    _selectedPostId = widget.post?.id;
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) {
      return;
    }

    // The date comes from a picker rather than a field, so the form's own validation never sees
    // it. Checked here instead, or an unanswered picker would submit as a null date.
    if (_isNewDate && _newDate == null) {
      setState(() => _errorMessage = 'Pick the date you need them.');
      return;
    }

    setState(() {
      _isSubmitting = true;
      _errorMessage = null;
    });

    final identifier = _identifier.trim();
    final postId = _selectedPostId;
    // Taken before the await: the sheet is gone by the time the confirmation shows, and it shows
    // on the screen underneath.
    final messenger = AppMessenger.of(context);

    try {
      if (postId == _newDateOption) {
        await ref
            .read(businessHiringPostsProvider.notifier)
            .inviteWorkerForDate(
              workerIdentifier: identifier,
              eventDate: _newDate!,
              salaryAmount: double.parse(_newDatePay.trim()),
              serviceSubCategoryId: _newCategoryId,
              location: _newArea.trim().isEmpty ? null : _newArea.trim(),
            );
      } else if (postId == null) {
        await ref.read(businessWorkersProvider.notifier).invite(identifier);
      } else {
        await ref
            .read(businessHiringPostsProvider.notifier)
            .inviteWorker(postId: postId, workerIdentifier: identifier);
      }
      // Closing is the last thing done on success: calling setState afterwards would touch a
      // widget that is already on its way out.
      if (mounted) {
        Navigator.of(context).pop();
      }
      messenger.showSuccess(
        postId == null
            ? 'Invite sent to $identifier. They join your workers list when they accept.'
            : 'Job offer sent to $identifier.',
      );
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorMessage = e.toString();
          _isSubmitting = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final postsAsync = ref.watch(businessHiringPostsProvider);

    // Every job someone can still be sent to, of both kinds: crew for a customer's order, and
    // crew for work the business took on outside the app. See HiringPost.isInvitable.
    final invitable = postsAsync.maybeWhen(
      data: (posts) => posts.where((p) => p.isInvitable()).toList(),
      orElse: () => const <HiringPost>[],
    );

    // The list refreshes under us after a successful invite, and the job just used can drop out
    // of it once its pending count rises, so fall back to null rather than pointing at a job no
    // longer listed.
    final selectedId =
        _isNewDate || invitable.any((p) => p.id == _selectedPostId)
        ? _selectedPostId
        : null;

    final selected = invitable
        .where((p) => p.id == selectedId)
        .cast<HiringPost?>()
        .firstWhere((p) => true, orElse: () => null);

    final pinned = widget.post;

    return Padding(
      // Lifts the whole sheet clear of the keyboard, so the field being typed into stays in
      // sight instead of sitting behind it.
      padding: EdgeInsets.only(
        left: 20,
        right: 20,
        top: 20,
        bottom: MediaQuery.of(context).viewInsets.bottom + 20,
      ),
      child: Form(
        key: _formKey,
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                pinned == null
                    ? 'Invite a worker'
                    : 'Invite to ${pinned.title}',
                style: theme.textTheme.titleLarge?.copyWith(
                  fontWeight: FontWeight.bold,
                ),
              ),
              const SizedBox(height: 16),
              // The same message the other business forms answer with (rent item, service).
              if (_errorMessage != null) ...[
                ServiceFormMessageBanner(
                  key: const ValueKey('invite-worker-message'),
                  message: _errorMessage!,
                  color: AppColors.error,
                  onColor: theme.colorScheme.onError,
                  icon: Icons.error_outline,
                ),
                const SizedBox(height: 12),
              ],
              _WorkerIdentifierField(
                onChanged: (value) {
                  _identifier = value;
                  // The answer was about what was typed before; once it changes it no longer
                  // applies.
                  if (_errorMessage != null) {
                    setState(() => _errorMessage = null);
                  }
                },
              ),
              const SizedBox(height: 16),
              if (pinned != null)
                _JobSummary(post: pinned)
              else ...[
                SelectField<String?>(
                  label: 'Invite them to',
                  initialValue: selectedId,
                  options: [
                    const SelectOption<String?>(
                      null,
                      'My workers list (no specific job)',
                    ),
                    // Sits with the jobs rather than beside the workers list, because that is
                    // what choosing it makes: a job, on a date, that this worker is offered.
                    const SelectOption<String?>(_newDateOption, 'A new date…'),
                    // A job for a customer's order is named by that order, the way it reads in
                    // the bookings tab, so the two can be matched at a glance. The business's
                    // own work has no order to name and goes by its title.
                    for (final p in invitable)
                      SelectOption<String?>(
                        p.id,
                        p.bookingReference ??
                            '${p.title} · ${formatDate(p.eventDate.toLocal())}',
                      ),
                  ],
                  onChanged: (value) => setState(() => _selectedPostId = value),
                ),
                const SizedBox(height: 12),
                if (_isNewDate) ...[
                  // Above the fields, not below them. Typing the pay opens the number pad, which
                  // takes half the screen: anything under that field is then pinned behind the
                  // dialog's buttons, and the field being typed into is what gets clipped.
                  Text(
                    'They can accept or turn this day down, and nobody is assigned '
                    'until they accept.',
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                  const SizedBox(height: 12),
                  _WorkKindField(
                    value: _newCategoryId,
                    onChanged: (id) => setState(() => _newCategoryId = id),
                  ),
                  const SizedBox(height: 12),
                  _NewDateField(
                    value: _newDate,
                    onChanged: (picked) => setState(() => _newDate = picked),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(
                    initialValue: _newArea,
                    textCapitalization: TextCapitalization.words,
                    decoration: const InputDecoration(
                      labelText: 'Area',
                      hintText: 'Where they should turn up',
                      border: OutlineInputBorder(),
                    ),
                    maxLength: 300,
                    // The counter is noise on a field nobody will fill to 300 characters; the
                    // limit is there to match the column, not to be counted down to.
                    buildCounter:
                        (
                          _, {
                          required currentLength,
                          required isFocused,
                          required maxLength,
                        }) => null,
                    onChanged: (value) => _newArea = value,
                  ),
                  const SizedBox(height: 12),
                  TextFormField(
                    initialValue: _newDatePay,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                    ),
                    // Done closes the keyboard and nothing more. It used to send the offer, which
                    // meant the pay field's own tick fired a job offer at a worker before the
                    // business had read back the date or the area it had just typed. Sending is
                    // the button's job alone.
                    textInputAction: TextInputAction.done,
                    decoration: const InputDecoration(
                      labelText: 'Pay for the day',
                      prefixText: '₹ ',
                      border: OutlineInputBorder(),
                    ),
                    onChanged: (value) => _newDatePay = value,
                    validator: (value) {
                      final amount = double.tryParse((value ?? '').trim());
                      if (amount == null || amount <= 0) {
                        return 'Enter what they will be paid';
                      }
                      return null;
                    },
                  ),
                ] else if (selected != null)
                  _JobSummary(post: selected)
                else
                  Text(
                    invitable.isEmpty
                        ? 'You have no open jobs to invite them to right now. They will '
                              'just be added to your workers list.'
                        : 'Pick a job and they will see its date, time, place and pay, '
                              'and can accept or turn it down.',
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
              ],
              const SizedBox(height: 20),
              Row(
                mainAxisAlignment: MainAxisAlignment.end,
                children: [
                  TextButton(
                    onPressed: _isSubmitting
                        ? null
                        : () => Navigator.of(context).pop(),
                    child: const Text('Cancel'),
                  ),
                  const SizedBox(width: 8),
                  FilledButton(
                    onPressed: _isSubmitting ? null : _submit,
                    child: _isSubmitting
                        ? const SizedBox(
                            width: 18,
                            height: 18,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : Text(
                            _isPinnedToPost || selectedId != null
                                ? 'Send job offer'
                                : 'Send invite',
                          ),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Email/phone entry that suggests the business's own workers as you type.
///
/// The field still accepts free text, because the whole point of inviting by identifier is to
/// reach someone who is not on the roster yet. The suggestions just spare the business from
/// retyping — and from guessing — the address of people they already work with.
class _WorkerIdentifierField extends ConsumerWidget {
  const _WorkerIdentifierField({required this.onChanged});

  final ValueChanged<String> onChanged;

  /// Caught here before asking the server: an email, or an Indian mobile however it is typed.
  /// The server reads both the same way (WorkerInviteLookup).
  static String? _identifierProblem(String? value) {
    final typed = (value ?? '').trim();
    if (typed.isEmpty) return 'Enter their email or mobile number.';
    if (typed.contains('@')) {
      return Validators.email(typed) == null
          ? null
          : 'Enter a valid email, like name@example.com.';
    }
    return Validators.indianMobileDigits(typed) == null
        ? 'Enter an email or a 10-digit mobile number.'
        : null;
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final workers = ref
        .watch(businessWorkersProvider)
        .maybeWhen(
          data: (list) => list
              .where(
                (w) => w.isActive && (w.workerEmail ?? w.workerPhone) != null,
              )
              .toList(),
          orElse: () => const <BusinessWorker>[],
        );

    return Autocomplete<BusinessWorker>(
      optionsBuilder: (value) {
        final query = value.text.trim().toLowerCase();
        if (query.isEmpty) return workers;
        return workers.where((w) {
          final haystack = [
            w.workerName,
            w.workerEmail ?? '',
            w.workerPhone ?? '',
          ].join(' ').toLowerCase();
          return haystack.contains(query);
        });
      },
      displayStringForOption: (w) => w.workerEmail ?? w.workerPhone ?? '',
      onSelected: (w) => onChanged(w.workerEmail ?? w.workerPhone ?? ''),
      fieldViewBuilder: (context, textController, focusNode, onSubmitted) {
        // Reported through onChanged rather than by attaching a listener here: this builder
        // runs on every rebuild, and a listener added here would stack up on each one.
        return TextFormField(
          controller: textController,
          focusNode: focusNode,
          // Deliberately not autofocused.
          //
          // Autocomplete drops its list whenever the field holds focus and the builder returns
          // anything — and on an empty query that is every worker. Taking focus on open therefore
          // meant the dialog appeared with the whole roster already hanging over it, covering the
          // "Invite them to" dropdown underneath and raising the keyboard before anybody had
          // asked for either. Without it the dialog opens quiet, and the list arrives when the
          // field is tapped, which is when somebody is actually choosing.
          onChanged: onChanged,
          decoration: InputDecoration(
            labelText: 'Email or phone',
            hintText: workers.isEmpty
                ? 'The one they registered with'
                : 'Type a name, or the email they registered with',
            prefixIcon: const Icon(Icons.person_search_outlined),
            border: const OutlineInputBorder(),
          ),
          validator: _identifierProblem,
        );
      },
      optionsViewBuilder: (context, onSelected, options) => Align(
        alignment: Alignment.topLeft,
        child: Material(
          elevation: 4,
          borderRadius: BorderRadius.circular(8),
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxHeight: 220, maxWidth: 340),
            child: ListView.builder(
              shrinkWrap: true,
              padding: EdgeInsets.zero,
              itemCount: options.length,
              itemBuilder: (context, index) {
                final w = options.elementAt(index);
                return ListTile(
                  dense: true,
                  leading: CircleAvatar(
                    radius: 14,
                    backgroundColor: theme.colorScheme.primaryContainer,
                    child: Text(
                      w.workerName.isEmpty
                          ? '?'
                          : w.workerName[0].toUpperCase(),
                      style: theme.textTheme.labelMedium,
                    ),
                  ),
                  title: Text(w.workerName),
                  subtitle: Text(w.workerEmail ?? w.workerPhone ?? ''),
                  // Flags people already on another job, so the business can avoid an
                  // invite the clash check would only refuse.
                  trailing: w.isAtWork || w.isBooked
                      ? Text(
                          'busy',
                          style: theme.textTheme.labelSmall?.copyWith(
                            color: theme.colorScheme.error,
                          ),
                        )
                      : null,
                  onTap: () => onSelected(w),
                );
              },
            ),
          ),
        ),
      ),
    );
  }
}

/// The details the worker will be shown, echoed back to the business before sending — so it
/// is obvious what is being offered, and to whose diary the clash check will be applied.
class _JobSummary extends StatelessWidget {
  const _JobSummary({required this.post});

  final HiringPost post;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final where = post.location?.trim() ?? '';

    // Primary icons and plain text, top-aligned: these lines describe the offer being made, so
    // they read a little louder than the muted summary lines elsewhere.
    Widget line({required IconData icon, required String text}) =>
        DetailRow.iconText(
          icon: icon,
          text: text,
          iconColor: theme.colorScheme.primary,
          muted: false,
          iconSize: 15,
          iconGap: 8,
          padding: const EdgeInsets.only(bottom: 4),
          alignment: CrossAxisAlignment.start,
        );

    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: theme.colorScheme.secondaryContainer.withValues(alpha: 0.35),
        borderRadius: BorderRadius.circular(8),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          line(
            icon: Icons.event_outlined,
            text:
                '${formatDate(post.eventDate.toLocal())}'
                ' · ${post.scheduleLabel}',
          ),
          if (where.isNotEmpty) line(icon: Icons.place_outlined, text: where),
          line(icon: Icons.payments_outlined, text: post.salaryLabel),
          line(
            icon: Icons.groups_outlined,
            text:
                '${post.workersNeeded - post.filledCount} of '
                '${post.workersNeeded} place(s) still open',
          ),
        ],
      ),
    );
  }
}

/// Picks the day the worker is wanted, and the time it starts.
///
/// Reads as a field rather than a button so it sits with the pay box above it, but it opens the
/// platform pickers: a date, then a time. Both are needed — a worker judging an offer wants to
/// know whether it is a morning or an evening, and the clash check needs a real start.
class _NewDateField extends StatelessWidget {
  const _NewDateField({required this.value, required this.onChanged});

  final DateTime? value;
  final ValueChanged<DateTime> onChanged;

  Future<void> _pick(BuildContext context) async {
    final now = DateTime.now();
    final date = await showDatePicker(
      context: context,
      initialDate: value ?? now.add(const Duration(days: 1)),
      // No past dates: the server refuses them, and offering one is never meant.
      firstDate: now,
      lastDate: ProviderScope.containerOf(
        context,
        listen: false,
      ).read(currentAppOptionsProvider).lastPickableDate(now),
    );
    if (date == null || !context.mounted) return;

    final time = await showTimePicker(
      context: context,
      initialTime: value == null
          ? const TimeOfDay(hour: 9, minute: 0)
          : TimeOfDay.fromDateTime(value!),
    );
    if (time == null) return;

    onChanged(
      DateTime(date.year, date.month, date.day, time.hour, time.minute),
    );
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return InkWell(
      onTap: () => _pick(context),
      borderRadius: BorderRadius.circular(4),
      child: InputDecorator(
        decoration: const InputDecoration(
          labelText: 'Date needed',
          border: OutlineInputBorder(),
          suffixIcon: Icon(Icons.event_outlined),
        ),
        child: Text(
          value == null
              ? 'Pick a date and time'
              : '${formatDate(value!)} · ${TimeOfDay.fromDateTime(value!).format(context)}',
          style: value == null
              ? theme.textTheme.bodyMedium?.copyWith(
                  color: theme.colorScheme.onSurfaceVariant,
                )
              : theme.textTheme.bodyMedium,
        ),
      ),
    );
  }
}

/// Picks what kind of work the day is for.
///
/// Narrowed to the categories this business actually works in, taken from its own services, so a
/// plumber is not offered "Catering" alongside "Tap & mixer repair". Nothing is listed by name
/// here: the categories come from the catalogue and the filter from the business's own services,
/// so adding a service changes this list with no change to this file.
///
/// Flattened to one list of sub-categories with their parent named alongside, rather than two
/// chained dropdowns. A business offering someone a day knows the trade it wants and should not
/// have to pick "Home services" before it can reach "Painting".
class _WorkKindField extends ConsumerWidget {
  const _WorkKindField({required this.value, required this.onChanged});

  final String? value;
  final ValueChanged<String?> onChanged;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final categoriesAsync = ref.watch(serviceCategoriesProvider);
    final servicesAsync = ref.watch(businessServicesProvider);

    // Waiting on either list, not just the catalogue. The services decide which categories
    // survive, and treating "not arrived yet" as "none" is what put the whole catalogue on
    // screen: a business opening this from the Workers tab has never loaded its services, so
    // the field was built, and could be opened, before they came back.
    if (categoriesAsync.isLoading || servicesAsync.isLoading) {
      return const InputDecorator(
        decoration: InputDecoration(
          labelText: 'Kind of work',
          border: OutlineInputBorder(),
        ),
        child: Row(
          children: [
            SizedBox(
              width: 16,
              height: 16,
              child: CircularProgressIndicator(strokeWidth: 2),
            ),
            SizedBox(width: 10),
            Text('Loading…'),
          ],
        ),
      );
    }

    return categoriesAsync.when(
      loading: () => const InputDecorator(
        decoration: InputDecoration(
          labelText: 'Kind of work',
          border: OutlineInputBorder(),
        ),
        child: Row(
          children: [
            SizedBox(
              width: 16,
              height: 16,
              child: CircularProgressIndicator(strokeWidth: 2),
            ),
            SizedBox(width: 10),
            Text('Loading…'),
          ],
        ),
      ),
      // The offer stands without it, so a catalogue that will not load must not block the
      // invite. The field simply steps aside.
      error: (_, _) => const SizedBox.shrink(),
      data: (categories) {
        // Both lists are in by now. The services that failed to load are the only ones treated
        // as "no opinion"; an empty list that really did arrive means a business with nothing
        // set up yet, and it still needs something to pick from.
        final ownCategoryIds =
            servicesAsync.value?.map((s) => s.serviceCategoryId).toSet() ??
            const <String>{};

        final inScope = ownCategoryIds.isEmpty
            ? categories
            : categories.where((c) => ownCategoryIds.contains(c.id)).toList();

        final kinds = [
          for (final category in inScope)
            for (final sub in category.subCategories) (category, sub),
        ];

        if (kinds.isEmpty) return const SizedBox.shrink();

        return SelectField<String?>(
          label: 'Kind of work',
          initialValue: kinds.any((k) => k.$2.id == value) ? value : null,
          options: [
            const SelectOption<String?>(null, 'Not saying'),
            for (final (category, sub) in kinds)
              SelectOption<String?>(sub.id, '${sub.name} · ${category.name}'),
          ],
          onChanged: onChanged,
        );
      },
    );
  }
}
