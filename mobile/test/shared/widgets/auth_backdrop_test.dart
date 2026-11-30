import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/constants/app_constants.dart';
import 'package:zuno/shared/widgets/auth_backdrop.dart';

void main() {
  testWidgets('the sign-in band shows the Zuno logo beside the name', (tester) async {
    await tester.pumpWidget(
      const MaterialApp(home: Scaffold(body: AuthBackdrop(child: SizedBox()))),
    );

    final logo = tester.widget<Image>(find.byKey(const ValueKey('auth-logo')));
    expect((logo.image as AssetImage).assetName, AppConstants.logoAsset);
    expect(find.text('Zuno'), findsOneWidget);
  });

  test('the logo is bundled with the app', () async {
    TestWidgetsFlutterBinding.ensureInitialized();
    final bytes = await rootBundle.load(AppConstants.logoAsset);
    expect(bytes.lengthInBytes, greaterThan(0));
  });
}
