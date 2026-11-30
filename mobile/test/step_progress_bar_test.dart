import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:zuno/core/theme/app_colors.dart';
import 'package:zuno/shared/widgets/step_progress_bar.dart';

/// The order progress bar's dots: green while the order is on its way; red all the way to where it
/// stopped once cancelled — the steps it did reach too, not a green "Ordered" before a red end.
void main() {
  const stops = [
    ProgressStop(label: 'Ordered'),
    ProgressStop(label: 'Confirmed'),
    ProgressStop(label: 'Shipped'),
  ];

  Future<List<Color?>> dotColours(
    WidgetTester tester, {
    required int reached,
    int? stoppedAt,
  }) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: StepProgressBar(
            stops: stops,
            reached: reached,
            stoppedAt: stoppedAt,
          ),
        ),
      ),
    );
    return [
      for (final box in tester.widgetList<Container>(find.byType(Container)))
        if (box.decoration case BoxDecoration(
          shape: BoxShape.circle,
          :final color,
        ))
          color,
    ];
  }

  testWidgets('on its way: the steps reached are green', (tester) async {
    final success = AppColors.status(StatusTone.success, Brightness.light);
    final colours = await dotColours(tester, reached: 1);

    expect(colours.take(2), everyElement(success));
    expect(colours.last, isNot(success));
  });

  testWidgets('cancelled after Ordered: Ordered is red too', (tester) async {
    final danger = AppColors.status(StatusTone.danger, Brightness.light);
    final colours = await dotColours(tester, reached: 0, stoppedAt: 1);

    expect(colours.take(2), everyElement(danger));
    expect(colours.last, isNot(danger), reason: 'never reached');
  });
}
