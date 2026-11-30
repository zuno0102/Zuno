import 'package:flutter/material.dart';
import 'package:zuno/core/router/push_screen.dart';
import 'package:zuno/shared/legal/help_screen.dart';
import 'package:zuno/shared/legal/legal_document.dart';

/// One way into Help, the Privacy policy and the Terms of use.
typedef HelpAndLegalLink = ({
  IconData icon,
  String title,
  void Function(BuildContext context) open,
});

/// The rows every profile shows — customer, business and worker alike — in this order. A store
/// requires the privacy policy to be reachable inside the app, whoever is signed in.
final List<HelpAndLegalLink> helpAndLegalLinks = [
  for (final doc in LegalDoc.values)
    (
      icon: doc.icon,
      title: doc.title,
      open: (context) => pushScreen(
        context,
        doc == LegalDoc.help
            ? const HelpScreen()
            : LegalDocumentScreen(doc: doc),
      ),
    ),
];

/// A small "Licences" text link to the open-source licences page.
///
/// Not a row among Help and legal — few people look for it — but still in the app: the free
/// libraries Zuno is built from (MIT, BSD, Apache) ask for their notices to be shown somewhere.
class LicencesLink extends StatelessWidget {
  const LicencesLink({super.key});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return TextButton(
      key: const ValueKey('licences-link'),
      style: TextButton.styleFrom(
        foregroundColor: theme.colorScheme.onSurfaceVariant,
        textStyle: theme.textTheme.bodySmall,
        visualDensity: VisualDensity.compact,
      ),
      onPressed: () =>
          showLicensePage(context: context, applicationName: 'Zuno'),
      child: const Text('Licences'),
    );
  }
}

/// [helpAndLegalLinks] as a card, for the business and worker profiles, with the small
/// [LicencesLink] under it.
class HelpAndLegalLinks extends StatelessWidget {
  const HelpAndLegalLinks({super.key});

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [_card(context, scheme), const LicencesLink()],
    );
  }

  Widget _card(BuildContext context, ColorScheme scheme) {
    return Card(
      key: const ValueKey('help-and-legal'),
      margin: EdgeInsets.zero,
      child: Column(
        children: [
          for (var i = 0; i < helpAndLegalLinks.length; i++) ...[
            if (i > 0) const Divider(height: 1, indent: 56),
            ListTile(
              leading: Icon(
                helpAndLegalLinks[i].icon,
                color: scheme.onSurfaceVariant,
              ),
              title: Text(helpAndLegalLinks[i].title),
              trailing: Icon(
                Icons.chevron_right,
                size: 18,
                color: scheme.onSurfaceVariant,
              ),
              onTap: () => helpAndLegalLinks[i].open(context),
            ),
          ],
        ],
      ),
    );
  }
}
