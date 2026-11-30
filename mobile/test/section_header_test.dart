import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/shared/widgets/section_header.dart';

/// A section header's action ("Clear", "See all") sits at the far right of the row, not mid-row.
void main() {
  testWidgets('the action sits at the end of the row', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: SectionHeader(
            title: 'Matching',
            count: 117,
            actionLabel: 'Clear',
            onAction: () {},
          ),
        ),
      ),
    );

    final screenWidth = tester.getSize(find.byType(Scaffold)).width;
    final action = tester.getRect(find.byType(TextButton));

    // Only the header's own 16 px padding to its right.
    expect(action.right, closeTo(screenWidth - 16, 0.5));
    expect(
      tester.getTopLeft(find.text('117')).dx,
      lessThan(tester.getTopLeft(find.text('Clear')).dx),
    );
  });

  testWidgets('a long title shortens instead of pushing the action off', (
    tester,
  ) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: SizedBox(
            width: 240,
            child: SectionHeader(
              title: 'A very long section title that cannot fit on one line',
              count: 9,
              actionLabel: 'See all',
              onAction: () {},
            ),
          ),
        ),
      ),
    );

    expect(tester.takeException(), isNull);
    expect(find.text('See all'), findsOneWidget);
  });
}
